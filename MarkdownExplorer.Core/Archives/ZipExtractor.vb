Imports System.IO
Imports System.IO.Compression
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Archives

    ''' <summary>zip の項目を取り出せないわけ（<see cref="ZipExtractor.CheckEntry"/>。02 §5.6 の「取り出しの決まり」）。</summary>
    Public Enum ZipExtractProblem
        ''' <summary>取り出せる。</summary>
        None
        ''' <summary>zip の外へ出るパス（<c>..</c>・絶対パス・ドライブ名）。</summary>
        OutsidePath
        ''' <summary>Windows で使えない名前（使えない文字・Windows が使う名前・末尾のピリオドや空白）。</summary>
        InvalidName
        ''' <summary>パスワード付き（暗号化）。</summary>
        Encrypted
        ''' <summary>対応していない圧縮方式（Deflate64・BZip2・LZMA など）。</summary>
        UnsupportedMethod
    End Enum

    ''' <summary>zip の項目を、わけ（<see cref="Problem"/>）があって取り出さなかった。</summary>
    Public NotInheritable Class ZipExtractException
        Inherits IOException

        Public Sub New(problem As ZipExtractProblem, entryName As String)
            MyBase.New("zip の項目を取り出せません（" & ZipExtractor.ReasonOf(problem) & "）: " & entryName)
            Me.Problem = problem
            Me.EntryName = entryName
        End Sub

        ''' <summary>取り出さなかったわけ。</summary>
        Public ReadOnly Property Problem As ZipExtractProblem

        ''' <summary>項目の名前（目録の名前）。</summary>
        Public ReadOnly Property EntryName As String

    End Class

    ''' <summary>
    ''' zip の 1 つの項目を取り出す（02 §5.6。04 §15。M4-107）。ローカルヘッダーを読んで中身の位置を求め、そのまま（Stored）か Deflate で書く。書いた大きさが
    ''' 目録の展開後の大きさを超えたら止め（zip 爆弾）、終えたら大きさと CRC-32 を確かめる。書くのは <c>&lt;名前&gt;.partial</c> で、確かめてから名前を替える
    ''' （ほかの読み手に書きかけを見せない）。更新日時は zip の中のものにする。ファイルに触れるので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class ZipExtractor

        Private Const LocalSignature As UInteger = &H4034B50UI
        Private Const LocalFixedSize As Integer = 30
        Private Const BufferSize As Integer = 81920
        ''' <summary>書きかけのファイルの名前の後ろに付ける文字。</summary>
        Public Const PartialSuffix As String = ".partial"
        ''' <summary>1 つの名前の長さの上限（NTFS）。</summary>
        Private Const MaxNameLength As Integer = 255

        Private Sub New()
        End Sub

        ''' <summary>entry を取り出せるか（名前・暗号化・圧縮方式）。フォルダの項目も名前だけを見る。</summary>
        Public Shared Function CheckEntry(entry As ZipEntryInfo) As ZipExtractProblem
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            Select Case ArchivePath.CheckExtractable(entry.Name)
                Case ArchiveNameProblem.OutsidePath
                    Return ZipExtractProblem.OutsidePath
                Case ArchiveNameProblem.InvalidName
                    Return ZipExtractProblem.InvalidName
            End Select
            If entry.IsDirectory Then Return ZipExtractProblem.None
            If entry.IsEncrypted Then Return ZipExtractProblem.Encrypted
            If Not entry.IsSupportedMethod Then Return ZipExtractProblem.UnsupportedMethod
            Return ZipExtractProblem.None
        End Function

        ''' <summary>わけの短い言い方（「n 個の項目は取り出せませんでした（わけ）」などに使う）。</summary>
        Public Shared Function ReasonOf(problem As ZipExtractProblem) As String
            Select Case problem
                Case ZipExtractProblem.OutsidePath
                    Return "zip の外を指すパス"
                Case ZipExtractProblem.InvalidName
                    Return "Windows で使えない名前"
                Case ZipExtractProblem.Encrypted
                    Return "パスワード付き"
                Case ZipExtractProblem.UnsupportedMethod
                    Return "対応していない圧縮方式"
                Case Else
                    Return "取り出せる"
            End Select
        End Function

        ''' <summary>zipPath の zip を、取り出すために開く（<c>\\?\</c> を付ける。書き直しの置き換えを妨げない。04 §15）。</summary>
        Public Shared Function OpenZip(zipPath As String) As FileStream
            Return New FileStream(LongPath.ToExtended(zipPath), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 4096, FileOptions.SequentialScan)
        End Function

        ''' <summary>zipPath の zip から entry を取り出して destinationPath に置く（<see cref="Extract(Stream, ZipEntryInfo, String, CancellationToken, Action(Of Long), Action(Of String))"/>）。</summary>
        Public Shared Sub Extract(zipPath As String, entry As ZipEntryInfo, destinationPath As String, token As CancellationToken, Optional written As Action(Of Long) = Nothing,
                                  Optional beforePlace As Action(Of String) = Nothing)
            Using zip As FileStream = OpenZip(zipPath)
                Extract(zip, entry, destinationPath, token, written, beforePlace)
            End Using
        End Sub

        ''' <summary>
        ''' zip（位置を変えられるもの）から entry（ファイルの項目）を取り出して destinationPath に置く（フォルダがなければ作る。同じ名前のファイルがあれば
        ''' 書き終えてから置き換える）。written は書いたバイト数（増えた分）を受ける。取り出さない項目は <see cref="ZipExtractException"/>、中身が目録と合わない・
        ''' 壊れているときは <see cref="InvalidDataException"/>。取り消し・失敗では、書きかけ（<c>.partial</c>）を消す。beforePlace は、書き終えた書きかけのパスを
        ''' 受けて、名前を替える前に呼ぶ（印を付ける口）。
        ''' </summary>
        Public Shared Sub Extract(zip As Stream, entry As ZipEntryInfo, destinationPath As String, token As CancellationToken, Optional written As Action(Of Long) = Nothing,
                                  Optional beforePlace As Action(Of String) = Nothing)
            If zip Is Nothing Then Throw New ArgumentNullException(NameOf(zip))
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            If String.IsNullOrEmpty(destinationPath) Then Throw New ArgumentException("取り出す先が空です。", NameOf(destinationPath))
            If Not zip.CanSeek Then Throw New ArgumentException("位置を変えられるストリームが要ります。", NameOf(zip))
            If entry.IsDirectory Then Throw New ArgumentException("フォルダの項目は取り出せません: " & entry.Name, NameOf(entry))
            Dim problem As ZipExtractProblem = CheckEntry(entry)
            If problem <> ZipExtractProblem.None Then Throw New ZipExtractException(problem, entry.Name)
            token.ThrowIfCancellationRequested()
            Using reader As Stream = OpenEntry(zip, entry)
                Directory.CreateDirectory(LongPath.ToExtended(Path.GetDirectoryName(destinationPath)))
                Dim partialPath As String = PartialPathOf(destinationPath)
                Dim completed As Boolean = False
                Try
                    Using output As New FileStream(LongPath.ToExtended(partialPath), FileMode.Create, FileAccess.Write, FileShare.None, BufferSize)
                        Copy(reader, output, token, written)
                    End Using
                    ' 印（「インターネットから来た」。代替データストリーム）は、名前を替える前に書きかけのファイルへ付ける（印のない完成品を見せない。B-ZP-08）。
                    ' 書くと更新日時が変わるので、日時はその後に zip の中のものにする。投げたら失敗として、書きかけを消す
                    beforePlace?.Invoke(partialPath)
                    File.SetLastWriteTimeUtc(LongPath.ToExtended(partialPath), entry.LastWriteTime.ToUniversalTime())
                    Replace(partialPath, destinationPath)
                    completed = True
                Finally
                    If Not completed Then DeleteQuietly(partialPath)
                End Try
            End Using
        End Sub

        ''' <summary>
        ''' zip（位置を変えられるもの）の entry（ファイルの項目）の中身を、展開しながら読むストリームを開く（取り出しと、zip の写しの変換〔<see cref="ZipRewriter.WriteCopy"/>〕。
        ''' M4-247）。読んだ大きさが目録の展開後の大きさを超えたら <see cref="InvalidDataException"/>（zip 爆弾。超えた分は返さない）、読み終えたら（Read が 0 を
        ''' 返すとき）大きさと CRC-32 を目録と比べ、合わなければ <see cref="InvalidDataException"/>。読む間は zip の位置を動かす。閉じても zip は閉じない。
        ''' パスワード付き・ほかの圧縮方式の項目は <see cref="ZipExtractException"/>。
        ''' </summary>
        Friend Shared Function OpenEntry(zip As Stream, entry As ZipEntryInfo) As Stream
            If entry.IsEncrypted Then Throw New ZipExtractException(ZipExtractProblem.Encrypted, entry.Name)
            If Not entry.IsSupportedMethod Then Throw New ZipExtractException(ZipExtractProblem.UnsupportedMethod, entry.Name)
            Dim dataStart As Long = DataOffsetOf(zip, entry)
            If entry.CompressedSize < 0 OrElse entry.UncompressedSize < 0 OrElse dataStart + entry.CompressedSize > zip.Length Then
                Throw New InvalidDataException("zip の項目が壊れています（中身が zip の終わりを越えます）: " & entry.Name)
            End If
            If entry.Method = ZipEntryInfo.MethodStored AndAlso entry.CompressedSize <> entry.UncompressedSize Then
                Throw New InvalidDataException("zip の項目が壊れています（圧縮していない項目の大きさが合いません）: " & entry.Name)
            End If
            zip.Position = dataStart
            Dim limited As New BoundedReadStream(zip, entry.CompressedSize)
            Dim source As Stream = If(entry.Method = ZipEntryInfo.MethodDeflate, New DeflateStream(limited, CompressionMode.Decompress, True), CType(limited, Stream))
            Return New EntryReadStream(source, entry)
        End Function

        ''' <summary>
        ''' destinationPath の書きかけのファイルのパス（同じフォルダの <c>&lt;名前&gt;.partial</c>）。名前が長すぎるときは、切り詰めて元の名前のハッシュを添える。
        ''' </summary>
        Public Shared Function PartialPathOf(destinationPath As String) As String
            Dim name As String = Path.GetFileName(destinationPath)
            Dim folder As String = Path.GetDirectoryName(destinationPath)
            If name.Length + PartialSuffix.Length <= MaxNameLength Then Return Path.Combine(folder, name & PartialSuffix)
            Dim hash As String
            Using sha As SHA256 = SHA256.Create()
                hash = String.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(name)).Take(4).Select(Function(b) b.ToString("x2", Globalization.CultureInfo.InvariantCulture)))
            End Using
            Dim keep As Integer = MaxNameLength - PartialSuffix.Length - hash.Length - 1
            Return Path.Combine(folder, name.Substring(0, keep) & "~" & hash & PartialSuffix)
        End Function

        ''' <summary>entry の中身の位置（ローカルヘッダーの名前・拡張の長さは、ローカルヘッダーの値で飛ばす）。</summary>
        Private Shared Function DataOffsetOf(zip As Stream, entry As ZipEntryInfo) As Long
            If entry.LocalHeaderOffset < 0 OrElse entry.LocalHeaderOffset + LocalFixedSize > zip.Length Then
                Throw New InvalidDataException("zip の項目が壊れています（ローカルヘッダーの位置が範囲の外です）: " & entry.Name)
            End If
            zip.Position = entry.LocalHeaderOffset
            Dim header(LocalFixedSize - 1) As Byte
            Dim offset As Integer = 0
            While offset < header.Length
                Dim read As Integer = zip.Read(header, offset, header.Length - offset)
                If read = 0 Then Throw New InvalidDataException("zip の項目が壊れています（ローカルヘッダーが途中で切れています）: " & entry.Name)
                offset += read
            End While
            Dim signature As UInteger = CUInt(header(0)) Or (CUInt(header(1)) << 8) Or (CUInt(header(2)) << 16) Or (CUInt(header(3)) << 24)
            If signature <> LocalSignature Then Throw New InvalidDataException("zip の項目が壊れています（ローカルヘッダーの印がありません）: " & entry.Name)
            Dim nameLength As Integer = header(26) Or (CInt(header(27)) << 8)
            Dim extraLength As Integer = header(28) Or (CInt(header(29)) << 8)
            Return entry.LocalHeaderOffset + LocalFixedSize + nameLength + extraLength
        End Function

        ''' <summary>source（<see cref="OpenEntry"/> のストリーム。読み終えたときに大きさと CRC-32 を確かめる）を output へ写す。</summary>
        Private Shared Sub Copy(source As Stream, output As Stream, token As CancellationToken, written As Action(Of Long))
            Dim buffer(BufferSize - 1) As Byte
            Do
                token.ThrowIfCancellationRequested()
                Dim read As Integer = source.Read(buffer, 0, buffer.Length)
                If read = 0 Then Exit Do
                output.Write(buffer, 0, read)
                If written IsNot Nothing Then written(read)
            Loop
        End Sub

        ''' <summary>
        ''' 書き終えた partialPath を destinationPath にする。あれば、読み取り専用を外して置き換える（<see cref="File.Replace(String, String, String)"/>。消してから
        ''' 移すと、その間にほかの読み手がファイルのない状態を見る。置き換えに失敗しても、元のファイルは残る）。
        ''' </summary>
        Private Shared Sub Replace(partialPath As String, destinationPath As String)
            Dim target As String = LongPath.ToExtended(destinationPath)
            If File.Exists(target) Then
                Dim attributes As FileAttributes = File.GetAttributes(target)
                If (attributes And FileAttributes.ReadOnly) <> 0 Then File.SetAttributes(target, attributes And Not FileAttributes.ReadOnly)
                File.Replace(LongPath.ToExtended(partialPath), target, Nothing)
            Else
                File.Move(LongPath.ToExtended(partialPath), target)
            End If
        End Sub

        ''' <summary>書きかけを消す（消せなくても、元の例外を隠さない）。</summary>
        Private Shared Sub DeleteQuietly(path As String)
            Try
                File.Delete(LongPath.ToExtended(path))
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 次に同じ項目を取り出すときに上書きする（起動ごとの一時フォルダは、次の起動で消える）
            End Try
        End Sub

        ''' <summary>基のストリームの今の位置から、決まった長さだけを読むストリーム（DeflateStream に zip の後ろを読ませない）。</summary>
        Private NotInheritable Class BoundedReadStream
            Inherits Stream

            Private ReadOnly _inner As Stream
            Private _remaining As Long

            Public Sub New(inner As Stream, length As Long)
                _inner = inner
                _remaining = length
            End Sub

            Public Overrides ReadOnly Property CanRead As Boolean
                Get
                    Return True
                End Get
            End Property

            Public Overrides ReadOnly Property CanSeek As Boolean
                Get
                    Return False
                End Get
            End Property

            Public Overrides ReadOnly Property CanWrite As Boolean
                Get
                    Return False
                End Get
            End Property

            Public Overrides ReadOnly Property Length As Long
                Get
                    Throw New NotSupportedException()
                End Get
            End Property

            Public Overrides Property Position As Long
                Get
                    Throw New NotSupportedException()
                End Get
                Set(value As Long)
                    Throw New NotSupportedException()
                End Set
            End Property

            Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
                If _remaining <= 0 Then Return 0
                Dim received As Integer = _inner.Read(buffer, offset, CInt(Math.Min(count, _remaining)))
                _remaining -= received
                Return received
            End Function

            Public Overrides Sub Flush()
            End Sub

            Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
                Throw New NotSupportedException()
            End Function

            Public Overrides Sub SetLength(value As Long)
                Throw New NotSupportedException()
            End Sub

            Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
                Throw New NotSupportedException()
            End Sub

        End Class

        ''' <summary>
        ''' 項目の展開した中身を読むストリーム（<see cref="OpenEntry"/>）。読んだ大きさが目録の展開後の大きさを超えたら止め、読み終えたら大きさと CRC-32 を
        ''' 目録と比べる。閉じると展開のストリームを閉じる（zip は閉じない）。
        ''' </summary>
        Private NotInheritable Class EntryReadStream
            Inherits Stream

            Private ReadOnly _source As Stream
            Private ReadOnly _entry As ZipEntryInfo
            Private ReadOnly _crc As New Crc32()
            Private _total As Long
            Private _verified As Boolean

            Public Sub New(source As Stream, entry As ZipEntryInfo)
                _source = source
                _entry = entry
            End Sub

            Public Overrides ReadOnly Property CanRead As Boolean
                Get
                    Return True
                End Get
            End Property

            Public Overrides ReadOnly Property CanSeek As Boolean
                Get
                    Return False
                End Get
            End Property

            Public Overrides ReadOnly Property CanWrite As Boolean
                Get
                    Return False
                End Get
            End Property

            Public Overrides ReadOnly Property Length As Long
                Get
                    Throw New NotSupportedException()
                End Get
            End Property

            Public Overrides Property Position As Long
                Get
                    Throw New NotSupportedException()
                End Get
                Set(value As Long)
                    Throw New NotSupportedException()
                End Set
            End Property

            Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
                If count = 0 Then Return 0
                Dim received As Integer = _source.Read(buffer, offset, count)
                If received = 0 Then
                    If Not _verified Then
                        If _total <> _entry.UncompressedSize Then Throw New InvalidDataException("zip の項目が壊れています（展開した大きさが目録と合いません）: " & _entry.Name)
                        If _crc.Value <> _entry.Crc32 Then Throw New InvalidDataException("zip の項目が壊れています（CRC が目録と合いません）: " & _entry.Name)
                        _verified = True
                    End If
                    Return 0
                End If
                _total += received
                If _total > _entry.UncompressedSize Then
                    Throw New InvalidDataException("zip の項目が、目録の大きさより大きく展開されます（壊れているか、細工された zip です）: " & _entry.Name)
                End If
                _crc.Append(buffer, offset, received)
                Return received
            End Function

            Public Overrides Sub Flush()
            End Sub

            Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
                Throw New NotSupportedException()
            End Function

            Public Overrides Sub SetLength(value As Long)
                Throw New NotSupportedException()
            End Sub

            Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
                Throw New NotSupportedException()
            End Sub

            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing Then _source.Dispose()
                MyBase.Dispose(disposing)
            End Sub

        End Class

    End Class

End Namespace
