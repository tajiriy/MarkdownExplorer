Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search

Namespace Archives

    ''' <summary>
    ''' zip の目録（中央ディレクトリ）を自前で読んだもの（02 §5.6。04 §15。M4-104）。.NET の <c>ZipArchive</c> は一般目的フラグ（暗号化・データ記述子）・
    ''' 圧縮方式・ローカルヘッダーの位置を出さないので使わない（07 §1 の 344）。一覧（<see cref="ListFolder"/>）は、目録に項目のないフォルダを補い、
    ''' 大文字小文字だけが違う名前は先に出てきたものにまとめる。作った後は変えない（ほかのスレッドから読んでよい）。
    ''' </summary>
    Public NotInheritable Class ZipCatalog

        Private Const EndSignature As UInteger = &H6054B50UI
        Private Const Zip64EndSignature As UInteger = &H6064B50UI
        Private Const Zip64LocatorSignature As UInteger = &H7064B50UI
        Private Const CentralSignature As UInteger = &H2014B50UI
        Private Const EndSize As Integer = 22
        Private Const Zip64LocatorSize As Integer = 20
        Private Const Zip64EndFixedSize As Integer = 56
        Private Const CentralFixedSize As Integer = 46
        Private Const LocalFixedSize As Integer = 30
        Private Const MaxCommentLength As Integer = 65535
        Private Const Zip64ExtraId As Integer = 1

        ''' <summary>読む項目の数の上限（これを超える目録は読まない）。</summary>
        Friend Const MaxEntries As Long = 1000000
        ''' <summary>読む中央ディレクトリの大きさの上限（バイト）。</summary>
        Friend Const MaxCentralDirectorySize As Long = 256L * 1024 * 1024

        ''' <summary>一覧に出す中のパスの長さの上限（文字）。</summary>
        Friend Const MaxInnerPathLength As Integer = 32000
        ''' <summary>一覧に出す中のパスの深さの上限（要素の数）。</summary>
        Friend Const MaxDepth As Integer = 256
        ''' <summary>一覧の木の節（フォルダ・ファイル）の数の上限。超える項目は一覧に出さない。</summary>
        Friend Const MaxNodes As Integer = 4000000

        Private ReadOnly _root As Node

        Private Sub New(entries As IReadOnlyList(Of ZipEntryInfo), length As Long, centralDirectoryOffset As Long, centralDirectorySize As Long,
                        comment As Byte(), isZip64 As Boolean, fingerprint As String)
            Me.Entries = New ObjectModel.ReadOnlyCollection(Of ZipEntryInfo)(entries.ToArray())
            Me.Fingerprint = fingerprint
            Me.Length = length
            Me.CentralDirectoryOffset = centralDirectoryOffset
            Me.CentralDirectorySize = centralDirectorySize
            Me.Comment = comment
            Me.IsZip64 = isZip64
            Dim unlisted As Integer
            _root = BuildTree(entries, unlisted)
            UnlistedCount = unlisted
        End Sub

        ''' <summary>目録の項目（目録の順）。</summary>
        Public ReadOnly Property Entries As IReadOnlyList(Of ZipEntryInfo)

        ''' <summary>読んだときのファイルの大きさ（バイト）。</summary>
        Public ReadOnly Property Length As Long

        ''' <summary>中央ディレクトリの位置。</summary>
        Public ReadOnly Property CentralDirectoryOffset As Long

        ''' <summary>中央ディレクトリの大きさ（バイト）。</summary>
        Public ReadOnly Property CentralDirectorySize As Long

        ''' <summary>zip のコメント（元のバイト列）。</summary>
        Friend ReadOnly Property Comment As Byte()

        ''' <summary>
        ''' 目録の指紋（中央ディレクトリ・zip64 の終わりの印の固定部・zip64 の位置の印・終わりの印〔コメントを含む〕のバイト列の SHA-256。16 進）。一覧を出してから zip が変わっていないかを、
        ''' 書き直しの前と置き換えの直前に確かめる（大きさと更新日時だけでは、SMB の属性のキャッシュ・FAT の 2 秒刻みで見落とす。07 §1 の 348）。
        ''' </summary>
        Public ReadOnly Property Fingerprint As String

        ''' <summary>zip64 の終わりの印を使っているか（中の変更は断る。07 §1 の 348）。</summary>
        Public ReadOnly Property IsZip64 As Boolean

        ''' <summary>
        ''' 一覧に出さない項目の数（zip の外へ出るパス・Windows で使えない文字の名前・同じパスの 2 つ目以降・同じ名前のフォルダとファイルのファイル）。
        ''' </summary>
        Public ReadOnly Property UnlistedCount As Integer

        ''' <summary>path の zip の目録を読む（<c>\\?\</c> を付けて開く。ほかのアプリが書いていても読む）。形の違う zip は <see cref="InvalidDataException"/>。</summary>
        Public Shared Function Read(path As String, legacyEncoding As Encoding) As ZipCatalog
            Using stream As New FileStream(LongPath.ToExtended(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 4096, FileOptions.RandomAccess)
                Return Read(stream, legacyEncoding)
            End Using
        End Function

        ''' <summary>
        ''' stream（位置を変えられるもの）の目録を読む。名前は、UTF-8 の印（ビット 11）があれば UTF-8 で、なければ legacyEncoding で読む（本体は OS の
        ''' OEM コードページを渡す。標準エクスプローラと同じ）。形の違う zip は <see cref="InvalidDataException"/>。
        ''' </summary>
        Public Shared Function Read(stream As Stream, legacyEncoding As Encoding) As ZipCatalog
            If stream Is Nothing Then Throw New ArgumentNullException(NameOf(stream))
            If legacyEncoding Is Nothing Then Throw New ArgumentNullException(NameOf(legacyEncoding))
            If Not stream.CanSeek Then Throw New ArgumentException("位置を変えられるストリームが要ります。", NameOf(stream))
            Dim length As Long = stream.Length
            If length < EndSize Then Throw New InvalidDataException("zip として読めません（短すぎます）。")

            ' 終わりの印を後ろから探す（コメントは 65,535 バイトまで。その前に zip64 の印があることもある）
            Dim tailLength As Integer = CInt(Math.Min(length, CLng(EndSize + MaxCommentLength + Zip64LocatorSize)))
            Dim tailStart As Long = length - tailLength
            Dim tail As Byte() = ReadAt(stream, tailStart, tailLength)
            Dim endIndex As Integer = FindEnd(tail)
            If endIndex < 0 Then Throw New InvalidDataException("zip として読めません（終わりの印がありません）。")
            Dim endOffset As Long = tailStart + endIndex

            Dim disk As Long = UInt16At(tail, endIndex + 4)
            Dim centralDisk As Long = UInt16At(tail, endIndex + 6)
            Dim entriesOnDisk As Long = UInt16At(tail, endIndex + 8)
            Dim totalEntries As Long = UInt16At(tail, endIndex + 10)
            Dim centralSize As Long = UInt32At(tail, endIndex + 12)
            Dim centralOffset As Long = UInt32At(tail, endIndex + 16)
            Dim commentLength As Integer = UInt16At(tail, endIndex + 20)
            Dim commentAvailable As Integer = Math.Min(commentLength, tail.Length - (endIndex + EndSize))
            Dim comment(commentAvailable - 1) As Byte
            Buffer.BlockCopy(tail, endIndex + EndSize, comment, 0, commentAvailable)

            Dim isZip64 As Boolean = False
            Dim centralLimit As Long = endOffset
            Dim endRecords As Byte() = Nothing
            Dim fingerprintStart As Integer = endIndex
            Dim locatorIndex As Integer = endIndex - Zip64LocatorSize
            If locatorIndex >= 0 AndAlso UInt32At(tail, locatorIndex) = Zip64LocatorSignature Then
                isZip64 = True
                fingerprintStart = locatorIndex
                Dim zip64EndOffset As Long = Int64At(tail, locatorIndex + 8)
                If zip64EndOffset < 0 OrElse zip64EndOffset > endOffset - Zip64LocatorSize - Zip64EndFixedSize Then Throw New InvalidDataException("zip として読めません（zip64 の終わりの印の位置が違います）。")
                Dim zip64End As Byte() = ReadAt(stream, zip64EndOffset, Zip64EndFixedSize)
                endRecords = zip64End
                If UInt32At(zip64End, 0) <> Zip64EndSignature Then Throw New InvalidDataException("zip として読めません（zip64 の終わりの印が違います）。")
                disk = UInt32At(zip64End, 16)
                centralDisk = UInt32At(zip64End, 20)
                entriesOnDisk = Int64At(zip64End, 24)
                totalEntries = Int64At(zip64End, 32)
                centralSize = Int64At(zip64End, 40)
                centralOffset = Int64At(zip64End, 48)
                centralLimit = zip64EndOffset
            ElseIf totalEntries = &HFFFF OrElse centralSize = &HFFFFFFFFL OrElse centralOffset = &HFFFFFFFFL Then
                Throw New InvalidDataException("zip として読めません（zip64 の印がありません）。")
            End If

            If disk <> 0 OrElse centralDisk <> 0 OrElse entriesOnDisk <> totalEntries Then Throw New InvalidDataException("分割された zip には対応していません。")
            If totalEntries < 0 OrElse totalEntries > MaxEntries Then Throw New InvalidDataException("zip の項目が多すぎます。")
            If centralSize < 0 OrElse centralSize > MaxCentralDirectorySize Then Throw New InvalidDataException("zip の目録が大きすぎます。")
            If centralOffset < 0 OrElse centralOffset > centralLimit - centralSize Then Throw New InvalidDataException("zip として読めません（目録の位置が違います）。")

            Dim central As Byte() = ReadAt(stream, centralOffset, CInt(centralSize))
            Dim entries As New List(Of ZipEntryInfo)(CInt(Math.Min(totalEntries, 65536L)))
            Dim position As Integer = 0
            Dim utf8 As New UTF8Encoding(False, False)
            Dim offsets As New HashSet(Of Long)()
            ' 件数の欄（16 ビット）より多く書かれた zip（65,536 個以上を zip64 なしで書いたもの・細工したもの）は、中央ディレクトリの終わりまで読む。
            ' 件数の分だけ読んで止めると、一覧と展開が黙って欠け、中を変えると残りの項目が消える（B-ZP-01）。zip64 の件数は信じるので、余りがあれば断る
            Dim index As Integer = 0
            Do While index < totalEntries OrElse (position <= central.Length - 4 AndAlso UInt32At(central, position) = CentralSignature)
                If index >= totalEntries AndAlso isZip64 Then Throw New InvalidDataException("zip として読めません（目録の件数より多く項目があります）。")
                If index >= MaxEntries Then Throw New InvalidDataException("zip の項目が多すぎます。")
                If position > central.Length - CentralFixedSize OrElse UInt32At(central, position) <> CentralSignature Then Throw New InvalidDataException("zip として読めません（目録の項目が壊れています）。")
                Dim flags As Integer = UInt16At(central, position + 8)
                Dim method As Integer = UInt16At(central, position + 10)
                Dim dosTime As Integer = UInt16At(central, position + 12)
                Dim dosDate As Integer = UInt16At(central, position + 14)
                Dim crc As UInteger = UInt32At(central, position + 16)
                Dim compressedSize As Long = UInt32At(central, position + 20)
                Dim uncompressedSize As Long = UInt32At(central, position + 24)
                Dim nameLength As Integer = UInt16At(central, position + 28)
                Dim extraLength As Integer = UInt16At(central, position + 30)
                Dim entryCommentLength As Integer = UInt16At(central, position + 32)
                Dim diskStart As Long = UInt16At(central, position + 34)
                Dim externalAttributes As UInteger = UInt32At(central, position + 38)
                Dim localOffset As Long = UInt32At(central, position + 42)
                Dim recordLength As Integer = CentralFixedSize + nameLength + extraLength + entryCommentLength
                If position > central.Length - recordLength Then Throw New InvalidDataException("zip として読めません（目録の項目が壊れています）。")

                Dim usesZip64 As Boolean = False
                If uncompressedSize = &HFFFFFFFFL OrElse compressedSize = &HFFFFFFFFL OrElse localOffset = &HFFFFFFFFL OrElse diskStart = &HFFFF Then
                    usesZip64 = True
                    ReadZip64Extra(central, position + CentralFixedSize + nameLength, extraLength, uncompressedSize, compressedSize, localOffset, diskStart)
                End If
                If diskStart <> 0 Then Throw New InvalidDataException("分割された zip には対応していません。")
                If localOffset < 0 OrElse localOffset > centralOffset - LocalFixedSize OrElse compressedSize < 0 OrElse compressedSize > centralOffset - localOffset OrElse uncompressedSize < 0 Then
                    Throw New InvalidDataException("zip として読めません（項目の位置が違います）。")
                End If
                If Not IsPlausibleSize(method, compressedSize, uncompressedSize) Then Throw New InvalidDataException("zip として読めません（項目の大きさがあり得ない値です）。")
                ' 2 つの項目が同じデータを指す zip（重なった項目による zip 爆弾）は読まない
                If Not offsets.Add(localOffset) Then Throw New InvalidDataException("zip として読めません（同じ位置を指す項目があります）。")

                Dim rawName(nameLength - 1) As Byte
                Buffer.BlockCopy(central, position + CentralFixedSize, rawName, 0, nameLength)
                Dim name As String = If((flags And ZipEntryInfo.FlagUtf8) <> 0, utf8.GetString(rawName), legacyEncoding.GetString(rawName)).Replace("\"c, "/"c)
                Dim record(recordLength - 1) As Byte
                Buffer.BlockCopy(central, position, record, 0, recordLength)
                entries.Add(New ZipEntryInfo(index, rawName, name, flags, method, crc, compressedSize, uncompressedSize, localOffset,
                                             DosToDateTime(dosTime, dosDate), externalAttributes, record, usesZip64))
                position += recordLength
                index += 1
            Loop
            Return New ZipCatalog(entries, length, centralOffset, centralSize, comment, isZip64, ComputeFingerprint(central, endRecords, tail, fingerprintStart))
        End Function

        ''' <summary>
        ''' folder（zip の中のフォルダ）の中身を、一覧に出す形（フォルダが先で名前の順。パスは <see cref="ArchivePath.FullPath"/>）で返す。フォルダがなければ
        ''' （ファイルなら）Nothing。大きさは展開後の大きさ、目録に項目のないフォルダの更新日時は、配下の項目の新しいもの。
        ''' </summary>
        Public Function ListFolder(folder As ArchivePath) As FolderContents
            If folder Is Nothing Then Throw New ArgumentNullException(NameOf(folder))
            Dim node As Node = FindNode(folder.InnerPath)
            If node Is Nothing OrElse Not node.IsDirectory Then Return Nothing
            Dim items As New List(Of FileEntry)(node.Children.Count)
            For Each child As Node In node.Children.Values
                Dim attributes As FileAttributes = If(child.IsDirectory, FileAttributes.Directory, FileAttributes.Normal)
                Dim size As Long = If(child.IsDirectory, 0L, child.Entry.UncompressedSize)
                items.Add(New FileEntry(child.Name, attributes, size, child.LastWriteTime.ToUniversalTime()))
            Next
            items.Sort(FolderSort.CreateComparison(SortColumn.Name, False))
            Return New FolderContents(folder.FullPath, items)
        End Function

        ''' <summary>
        ''' folder（zip の中のフォルダ）の直下のフォルダのうち、配下（どの深さでも）に、名前が extensions（「.md」の形。大文字小文字は区別しない）で終わる
        ''' ファイルがあるものの名前（一覧に出す名前。大文字小文字は区別しない集合。ビューワのファイルパネル。02 §5.6。M4-108a）。フォルダがなければ空。
        ''' </summary>
        Public Function ChildFoldersContaining(folder As ArchivePath, extensions As IEnumerable(Of String)) As HashSet(Of String)
            If folder Is Nothing Then Throw New ArgumentNullException(NameOf(folder))
            Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim suffixes As String() = If(extensions, Enumerable.Empty(Of String)()).Where(Function(extension) Not String.IsNullOrEmpty(extension)).ToArray()
            Dim node As Node = FindNode(folder.InnerPath)
            If node Is Nothing OrElse Not node.IsDirectory OrElse suffixes.Length = 0 Then Return result
            For Each child As Node In node.Children.Values
                If child.IsDirectory AndAlso ContainsFileEndingWith(child, suffixes) Then result.Add(child.Name)
            Next
            Return result
        End Function

        ''' <summary>folder の配下に、名前が suffixes のどれかで終わるファイルがあるか（深い zip でスタックをあふれさせないように、再帰しない）。</summary>
        Private Shared Function ContainsFileEndingWith(folder As Node, suffixes As String()) As Boolean
            Dim pending As New Stack(Of Node)()
            pending.Push(folder)
            While pending.Count > 0
                For Each child As Node In pending.Pop().Children.Values
                    If child.IsDirectory Then
                        pending.Push(child)
                    ElseIf suffixes.Any(Function(suffix) child.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) Then
                        Return True
                    End If
                Next
            End While
            Return False
        End Function

        ''' <summary>
        ''' 一覧に出す項目のすべてを、zip のパス（zipPath。<see cref="RootPath.Normalize"/> でそろえる）を根にした名前索引にする（zip の中で範囲「このフォルダ
        ''' 以下」「このフォルダ直下」で名前を探すとき。02 §5.6。M4-112）。名前検索（<see cref="NameSearcher"/>）にそのままかけ、範囲は zip の中のパス
        ''' （<c>C:\work\a.zip\docs</c>）で絞る。パスを含む語・フルパスの照合は zip の中のパスに当たり、浅い順は zip の根からの深さになる。大きさは展開後の
        ''' 大きさ、更新日時は一覧と同じ（目録に項目のないフォルダは配下の新しいもの）。属性は付けない（zip の中では隠し・システムの表示の切り替えは効かない）。
        ''' normalizer は名前索引と同じ正規化（かなの同一視の設定）にする。zipPath がルートの形にできなければ Nothing。cancellationToken で取り消せる
        ''' （<see cref="OperationCanceledException"/>。項目の多い zip で、打ち直した前の検索を待たせないため）。
        ''' </summary>
        Public Function CreateNameIndex(zipPath As String, normalizer As TextNormalizer, Optional cancellationToken As CancellationToken = Nothing) As NameIndex
            If zipPath Is Nothing Then Throw New ArgumentNullException(NameOf(zipPath))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            Dim rootName As String = RootPath.Normalize(zipPath)
            If rootName Is Nothing Then Return Nothing
            Dim result As New NameIndex(normalizer)
            ' 親を先に足す（名前索引の決まり）。深い zip でスタックをあふれさせないように、再帰しない
            Dim pending As New Queue(Of Tuple(Of Node, Integer))()
            pending.Enqueue(Tuple.Create(_root, result.Add(-1, rootName, EntryFlags.Directory, 0US, 0, 0)))
            While pending.Count > 0
                Dim folder As Tuple(Of Node, Integer) = pending.Dequeue()
                For Each child As Node In folder.Item1.Children.Values
                    cancellationToken.ThrowIfCancellationRequested()
                    Dim size As Long = If(child.IsDirectory, 0L, child.Entry.UncompressedSize)
                    Dim added As Integer = result.Add(folder.Item2, child.Name, If(child.IsDirectory, EntryFlags.Directory, EntryFlags.None), 0US, size,
                                                      RootScanner.FileTimeOf(child.LastWriteTime.ToUniversalTime()))
                    If child.IsDirectory Then pending.Enqueue(Tuple.Create(child, added))
                Next
            End While
            Return result
        End Function

        ''' <summary>中のパスがフォルダ（目録に項目のないフォルダ・根を含む）か。大文字小文字は区別しない。</summary>
        Public Function FolderExists(innerPath As String) As Boolean
            Dim node As Node = FindNode(innerPath)
            Return node IsNot Nothing AndAlso node.IsDirectory
        End Function

        ''' <summary>中のパスのファイルの項目（一覧に出すもの。なければ・フォルダなら Nothing）。大文字小文字は区別しない。</summary>
        Public Function FindFile(innerPath As String) As ZipEntryInfo
            Dim node As Node = FindNode(innerPath)
            If node Is Nothing OrElse node.IsDirectory Then Return Nothing
            Return node.Entry
        End Function

        ''' <summary>
        ''' 中のパスそのものと、その配下（大文字小文字は区別しない）の目録の項目（目録の順。一覧に出さない項目も含む）。根（空）ならすべて。削除・名前の変更・
        ''' すべて展開に使う。
        ''' </summary>
        Public Function EntriesUnder(innerPath As String) As IReadOnlyList(Of ZipEntryInfo)
            Dim prefix As String = ArchivePath.NormalizeInner(innerPath)
            If prefix.Length = 0 Then Return Entries
            Dim result As New List(Of ZipEntryInfo)()
            For Each entry As ZipEntryInfo In Entries
                Dim path As String = entry.InnerPath
                If String.Equals(path, prefix, StringComparison.OrdinalIgnoreCase) OrElse
                   (path.Length > prefix.Length AndAlso path(prefix.Length) = "/"c AndAlso path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) Then
                    result.Add(entry)
                End If
            Next
            Return result
        End Function

        ''' <summary>展開後の大きさの上限（Deflate・Stored 以外の方式。合計があふれないための歯止め。1 TiB）。</summary>
        Private Const MaxUncompressedSize As Long = 1L << 40

        ''' <summary>
        ''' 圧縮後の大きさと展開後の大きさの組があり得るか。Deflate は圧縮後の約 1032 倍までしか伸びない（巨大な値の欄で、合計の計算があふれるのを防ぐ。B-ZP-06）。
        ''' Stored は同じ大きさ。ほかの方式は、方式ごとの比を知らないので 1 TiB までにとどめる。
        ''' </summary>
        Friend Shared Function IsPlausibleSize(method As Integer, compressedSize As Long, uncompressedSize As Long) As Boolean
            If uncompressedSize > MaxUncompressedSize Then Return False
            If method = 8 Then Return uncompressedSize <= compressedSize * 1032L + 1024L
            If method = 0 Then Return uncompressedSize <= compressedSize
            Return True
        End Function

        ''' <summary>中のパスが一覧に出せる形か（zip の外へ出るパスでなく、要素に Windows で使えない文字がなく、長すぎず深すぎない）。</summary>
        Friend Shared Function IsListable(rawName As String) As Boolean
            Dim text As String = rawName.Replace("\"c, "/"c)
            ' 深い階層・長い名前を並べた zip で、中を見るだけで大量のメモリを使うのを防ぐ（S-30）
            If text.Length > MaxInnerPathLength Then Return False
            If text.StartsWith("/", StringComparison.Ordinal) Then Return False
            If text.Length >= 2 AndAlso text(1) = ":"c Then Return False
            Dim parts As String() = text.Split("/"c)
            If parts.Length > MaxDepth Then Return False
            For Each segment As String In parts
                If segment.Length > FileNameRules.MaxLength Then Return False
                If segment.Length = 0 OrElse segment = "." Then Continue For
                If segment = ".." Then Return False
                If FileNameRules.Check(segment) = FileNameProblem.InvalidCharacters Then Return False
            Next
            Return True
        End Function

        Private Function FindNode(innerPath As String) As Node
            Dim node As Node = _root
            Dim path As String = ArchivePath.NormalizeInner(innerPath)
            If path.Length = 0 Then Return node
            For Each segment As String In path.Split("/"c)
                If Not node.IsDirectory Then Return Nothing
                Dim child As Node = Nothing
                If Not node.Children.TryGetValue(segment, child) Then Return Nothing
                node = child
            Next
            Return node
        End Function

        Private Shared Function BuildTree(entries As IReadOnlyList(Of ZipEntryInfo), ByRef unlisted As Integer) As Node
            Dim root As New Node("", True)
            unlisted = 0
            Dim nodeCount As Integer = 0
            For Each entry As ZipEntryInfo In entries
                Dim path As String = entry.InnerPath
                If path.Length = 0 Then Continue For
                If Not IsListable(entry.Name) Then
                    unlisted += 1
                    Continue For
                End If
                Dim segments As String() = path.Split("/"c)
                If nodeCount + segments.Length > MaxNodes Then
                    unlisted += 1
                    Continue For
                End If
                nodeCount += segments.Length
                Dim parent As Node = root
                Dim ancestors As New List(Of Node)()
                Dim blocked As Boolean = False
                For index As Integer = 0 To segments.Length - 2
                    Dim child As Node = Nothing
                    If parent.Children.TryGetValue(segments(index), child) Then
                        If Not child.IsDirectory Then
                            ' 同じ名前のファイルがあればフォルダにする（ファイルは出さない）
                            Dim folder As New Node(child.Name, True)
                            parent.Children(segments(index)) = folder
                            child = folder
                            unlisted += 1
                        End If
                    Else
                        child = New Node(segments(index), True)
                        parent.Children.Add(segments(index), child)
                    End If
                    ancestors.Add(child)
                    parent = child
                Next
                Dim lastName As String = segments(segments.Length - 1)
                Dim existing As Node = Nothing
                If parent.Children.TryGetValue(lastName, existing) Then
                    If entry.IsDirectory AndAlso existing.IsDirectory AndAlso existing.Entry Is Nothing Then
                        existing.Entry = entry
                        existing.LastWriteTime = entry.LastWriteTime
                    ElseIf entry.IsDirectory AndAlso Not existing.IsDirectory Then
                        ' 先に同じ名前のファイルがあれば、フォルダに替える（ファイルは出さない）
                        parent.Children(lastName) = New Node(existing.Name, True) With {.Entry = entry, .LastWriteTime = entry.LastWriteTime}
                        unlisted += 1
                    Else
                        ' 同じパスの 2 つ目以降、フォルダと同じ名前のファイル
                        unlisted += 1
                        blocked = True
                    End If
                Else
                    Dim node As New Node(lastName, entry.IsDirectory) With {.Entry = entry, .LastWriteTime = entry.LastWriteTime}
                    parent.Children.Add(lastName, node)
                End If
                If blocked Then Continue For
                For Each ancestor As Node In ancestors
                    If ancestor.Entry Is Nothing AndAlso entry.LastWriteTime > ancestor.LastWriteTime Then ancestor.LastWriteTime = entry.LastWriteTime
                Next
            Next
            Return root
        End Function

        ''' <summary>中央ディレクトリ・zip64 の終わりの印の固定部（なければ Nothing）・tail の start（zip64 の位置の印か終わりの印）から末尾までの SHA-256（16 進）。</summary>
        Private Shared Function ComputeFingerprint(central As Byte(), zip64End As Byte(), tail As Byte(), start As Integer) As String
            Using sha As SHA256 = SHA256.Create()
                sha.TransformBlock(central, 0, central.Length, Nothing, 0)
                If zip64End IsNot Nothing Then sha.TransformBlock(zip64End, 0, zip64End.Length, Nothing, 0)
                sha.TransformFinalBlock(tail, start, tail.Length - start)
                Return BitConverter.ToString(sha.Hash).Replace("-", "")
            End Using
        End Function

        ''' <summary>DOS の日時（ローカルの時刻）。形の違う値は 1980-01-01 にする。</summary>
        Friend Shared Function DosToDateTime(dosTime As Integer, dosDate As Integer) As DateTime
            Dim year As Integer = ((dosDate >> 9) And &H7F) + 1980
            Dim month As Integer = (dosDate >> 5) And &HF
            Dim day As Integer = dosDate And &H1F
            Dim hour As Integer = (dosTime >> 11) And &H1F
            Dim minute As Integer = (dosTime >> 5) And &H3F
            Dim second As Integer = (dosTime And &H1F) * 2
            If month < 1 OrElse month > 12 OrElse day < 1 OrElse day > DateTime.DaysInMonth(year, month) OrElse hour > 23 OrElse minute > 59 OrElse second > 59 Then
                Return New DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Local)
            End If
            Return New DateTime(year, month, day, hour, minute, second, DateTimeKind.Local)
        End Function

        ''' <summary>終わりの印の位置（tail の中。なければ -1）。コメントの長さがちょうど合うものを先に選ぶ。</summary>
        Private Shared Function FindEnd(tail As Byte()) As Integer
            Dim fallback As Integer = -1
            For index As Integer = tail.Length - EndSize To 0 Step -1
                If UInt32At(tail, index) <> EndSignature Then Continue For
                Dim commentLength As Integer = UInt16At(tail, index + 20)
                If index + EndSize + commentLength = tail.Length Then Return index
                If fallback < 0 AndAlso index + EndSize + commentLength <= tail.Length Then fallback = index
            Next
            Return fallback
        End Function

        Private Shared Sub ReadZip64Extra(central As Byte(), start As Integer, length As Integer, ByRef uncompressedSize As Long, ByRef compressedSize As Long,
                                          ByRef localOffset As Long, ByRef diskStart As Long)
            Dim position As Integer = start
            Dim finish As Integer = start + length
            Do While position <= finish - 4
                Dim id As Integer = UInt16At(central, position)
                Dim size As Integer = UInt16At(central, position + 2)
                Dim data As Integer = position + 4
                If data + size > finish Then Exit Do
                If id = Zip64ExtraId Then
                    Dim cursor As Integer = data
                    Dim available As Integer = data + size
                    If uncompressedSize = &HFFFFFFFFL Then uncompressedSize = TakeInt64(central, cursor, available)
                    If compressedSize = &HFFFFFFFFL Then compressedSize = TakeInt64(central, cursor, available)
                    If localOffset = &HFFFFFFFFL Then localOffset = TakeInt64(central, cursor, available)
                    If diskStart = &HFFFF Then
                        If cursor + 4 > available Then Throw New InvalidDataException("zip として読めません（zip64 の拡張が短すぎます）。")
                        diskStart = UInt32At(central, cursor)
                    End If
                    Return
                End If
                position = data + size
            Loop
            Throw New InvalidDataException("zip として読めません（zip64 の拡張がありません）。")
        End Sub

        Private Shared Function TakeInt64(buffer As Byte(), ByRef cursor As Integer, available As Integer) As Long
            If cursor + 8 > available Then Throw New InvalidDataException("zip として読めません（zip64 の拡張が短すぎます）。")
            Dim value As Long = Int64At(buffer, cursor)
            cursor += 8
            Return value
        End Function

        Private Shared Function ReadAt(stream As Stream, offset As Long, count As Integer) As Byte()
            Dim buffer(count - 1) As Byte
            stream.Position = offset
            Dim total As Integer = 0
            Do While total < count
                Dim read As Integer = stream.Read(buffer, total, count - total)
                If read <= 0 Then Throw New InvalidDataException("zip として読めません（途中で切れています）。")
                total += read
            Loop
            Return buffer
        End Function

        Friend Shared Function UInt16At(buffer As Byte(), offset As Integer) As Integer
            Return buffer(offset) Or (CInt(buffer(offset + 1)) << 8)
        End Function

        Friend Shared Function UInt32At(buffer As Byte(), offset As Integer) As UInteger
            Return CUInt(buffer(offset)) Or (CUInt(buffer(offset + 1)) << 8) Or (CUInt(buffer(offset + 2)) << 16) Or (CUInt(buffer(offset + 3)) << 24)
        End Function

        Friend Shared Function Int64At(buffer As Byte(), offset As Integer) As Long
            Dim low As ULong = UInt32At(buffer, offset)
            Dim high As ULong = UInt32At(buffer, offset + 4)
            Dim value As ULong = low Or (high << 32)
            If value > CULng(Long.MaxValue) Then Return -1
            Return CLng(value)
        End Function

        ''' <summary>一覧の木の 1 つ（フォルダ・ファイル）。</summary>
        Private NotInheritable Class Node

            Public Sub New(name As String, isDirectory As Boolean)
                Me.Name = name
                Me.IsDirectory = isDirectory
                If isDirectory Then Children = New Dictionary(Of String, Node)(StringComparer.OrdinalIgnoreCase)
                LastWriteTime = New DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Local)
            End Sub

            Public ReadOnly Property Name As String
            Public ReadOnly Property IsDirectory As Boolean
            Public ReadOnly Property Children As Dictionary(Of String, Node)
            Public Property Entry As ZipEntryInfo
            Public Property LastWriteTime As DateTime

        End Class

    End Class

End Namespace
