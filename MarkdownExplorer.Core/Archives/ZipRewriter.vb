Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Archives

    ''' <summary>zip の中を書き直さないわけ（<see cref="ZipRewriteException"/>。02 §5.6。07 §1 の 348）。</summary>
    Public Enum ZipRewriteProblem
        ''' <summary>zip64 の zip（zip64 の終わりの印がある・項目が zip64 の拡張を使う）。</summary>
        Zip64
        ''' <summary>書き直すと zip64 が要る（大きさ・位置が 4GB 以上、項目が 65,535 個以上）。</summary>
        NeedsZip64
        ''' <summary>読み取り専用の zip。</summary>
        ReadOnlyZip
        ''' <summary>ほかのアプリが使っている（書き込むために開いている・置き換えを妨げる）zip。</summary>
        InUse
        ''' <summary>一覧を出した後に、zip がほかで変わった（目録の指紋が違う）。</summary>
        Changed
        ''' <summary>消す・名前を変える項目がない。</summary>
        NotFound
        ''' <summary>名前の変更・足す先に、同じ名前（Windows のパスとして同じ）の項目がある。</summary>
        NameExists
        ''' <summary>名前を変えるフォルダの配下に、名前を元のバイト列に戻せない項目がある（書き直すと文字化けが確定する。B-ZP-05）。</summary>
        NameNotPreserved
    End Enum

    ''' <summary>zip の中を、わけ（<see cref="Problem"/>）があって書き直さなかった（元の zip は変えていない）。</summary>
    Public NotInheritable Class ZipRewriteException
        Inherits IOException

        Public Sub New(problem As ZipRewriteProblem, itemPath As String, Optional innerException As Exception = Nothing)
            MyBase.New(ReasonOf(problem) & If(String.IsNullOrEmpty(itemPath), "", ": " & itemPath), innerException)
            Me.Problem = problem
            Me.ItemPath = itemPath
        End Sub

        ''' <summary>書き直さなかったわけ。</summary>
        Public ReadOnly Property Problem As ZipRewriteProblem

        ''' <summary>わけにかかわる zip のパスか、zip の中のパス（なければ Nothing）。</summary>
        Public ReadOnly Property ItemPath As String

        ''' <summary>わけの言い方（知らせに使う）。</summary>
        Public Shared Function ReasonOf(problem As ZipRewriteProblem) As String
            Select Case problem
                Case ZipRewriteProblem.Zip64
                    Return "zip64 の zip の中は変えられません"
                Case ZipRewriteProblem.NeedsZip64
                    Return "変えると zip が 4GB 以上か 65,535 個以上になるので、変えられません"
                Case ZipRewriteProblem.ReadOnlyZip
                    Return "読み取り専用の zip です"
                Case ZipRewriteProblem.InUse
                    Return "ほかのアプリが zip を使っています"
                Case ZipRewriteProblem.Changed
                    Return "一覧を出した後に、zip がほかで変わりました"
                Case ZipRewriteProblem.NotFound
                    Return "項目が見つかりません"
                Case ZipRewriteProblem.NameNotPreserved
                    Return "名前を元の文字コードのまま保てない項目があるので、名前を変えられません"
                Case Else
                    Return "同じ名前の項目があります"
            End Select
        End Function

    End Class

    ''' <summary>
    ''' zip の中の変更の一覧（<see cref="ZipRewriter.Rewrite"/> が、足した順に当てる。02 §5.6。M4-110）。パスは zip の中のパス（区切りは <c>/</c> か <c>\</c>）で、
    ''' 大文字小文字は区別しない（Windows のパスとして同じになる項目は、まとめて扱う。07 §1 の 348 の (7)）。
    ''' </summary>
    Public NotInheritable Class ZipChanges

        Private ReadOnly _items As New List(Of ZipChange)()

        ''' <summary>項目（ファイル・フォルダ。フォルダは配下ごと）を消す。</summary>
        Public Sub Delete(innerPath As String)
            _items.Add(New ZipChange(ZipChangeKind.Delete, RequirePath(innerPath), Nothing, Nothing))
        End Sub

        ''' <summary>項目の名前（最後の要素）を newName にする。フォルダは配下の項目の名前もまとめて変える。名前は UTF-8 で書く。</summary>
        Public Sub Rename(innerPath As String, newName As String)
            _items.Add(New ZipChange(ZipChangeKind.Rename, RequirePath(innerPath), RequireName(newName), Nothing))
        End Sub

        ''' <summary>空のフォルダを足す（同じパスのフォルダがあれば何もしない）。</summary>
        Public Sub AddFolder(innerPath As String)
            _items.Add(New ZipChange(ZipChangeKind.AddFolder, RequireNewPath(innerPath), Nothing, Nothing))
        End Sub

        ''' <summary>sourcePath（ふだんの形のパス）のファイルを、Deflate で圧縮して足す。同じパスのファイルがあれば置き換える。</summary>
        Public Sub AddFile(innerPath As String, sourcePath As String)
            If String.IsNullOrEmpty(sourcePath) Then Throw New ArgumentException("足すファイルのパスが空です。", NameOf(sourcePath))
            _items.Add(New ZipChange(ZipChangeKind.AddFile, RequireNewPath(innerPath), Nothing, sourcePath))
        End Sub

        ''' <summary>空のファイルを足す。同じパスのファイルがあれば置き換える。</summary>
        Public Sub AddEmptyFile(innerPath As String)
            _items.Add(New ZipChange(ZipChangeKind.AddFile, RequireNewPath(innerPath), Nothing, Nothing))
        End Sub

        ''' <summary>変更の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _items.Count
            End Get
        End Property

        Friend ReadOnly Property Items As IReadOnlyList(Of ZipChange)
            Get
                Return _items
            End Get
        End Property

        Private Shared Function RequirePath(innerPath As String) As String
            Dim normalized As String = ArchivePath.NormalizeInner(innerPath)
            If normalized.Length = 0 Then Throw New ArgumentException("zip の中のパスが空です。", NameOf(innerPath))
            Return normalized
        End Function

        ''' <summary>足す項目のパス（どの要素も、名前として付けられるもの。「..」・Windows が使う名前・末尾のピリオドなどを途中にも書かない）。</summary>
        Private Shared Function RequireNewPath(innerPath As String) As String
            Dim normalized As String = RequirePath(innerPath)
            For Each segment As String In normalized.Split("/"c)
                RequireName(segment)
            Next
            Return normalized
        End Function

        ''' <summary>名前として付けられるか（区切り・使えない文字・Windows が使う名前・前後の空白と末尾のピリオドがない。02 §5.4 の確かめと同じ）。</summary>
        Private Shared Function RequireName(name As String) As String
            If name Is Nothing OrElse FileNameRules.Check(name) <> FileNameProblem.None OrElse Not String.Equals(name, FileNameRules.Clean(name), StringComparison.Ordinal) Then
                Throw New ArgumentException("名前に使えません: " & name, NameOf(name))
            End If
            Return name
        End Function

    End Class

    ''' <summary>zip の中の変更の種類。</summary>
    Friend Enum ZipChangeKind
        Delete
        Rename
        AddFolder
        AddFile
    End Enum

    ''' <summary>zip の中の変更 1 つ（<see cref="ZipChanges"/>）。</summary>
    Friend NotInheritable Class ZipChange

        Public Sub New(kind As ZipChangeKind, innerPath As String, newName As String, sourcePath As String)
            Me.Kind = kind
            Me.InnerPath = innerPath
            Me.NewName = newName
            Me.SourcePath = sourcePath
        End Sub

        Public ReadOnly Property Kind As ZipChangeKind

        ''' <summary>そろえた中のパス（<see cref="ArchivePath.NormalizeInner"/>）。</summary>
        Public ReadOnly Property InnerPath As String

        ''' <summary>名前の変更の新しい名前。</summary>
        Public ReadOnly Property NewName As String

        ''' <summary>足すファイル（空のファイル・フォルダは Nothing）。</summary>
        Public ReadOnly Property SourcePath As String

    End Class

    ''' <summary>
    ''' zip の中を書き直す（削除・名前の変更・足す・置き換え・空のフォルダとファイル。02 §5.6。04 §15。07 §1 の 348。M4-110）。変えない項目は、ローカルヘッダー・
    ''' 拡張・圧縮したデータ・データ記述子をバイト列のまま写し（圧縮し直さない）、名前を変えた項目は、名前と UTF-8 の印（ビット 11）だけを組み直す
    ''' （Info-ZIP Unicode Path の拡張〔0x7075〕は外す）。同じフォルダの隠しの一時ファイルに書き、読み直して確かめ、置き換える直前に zip が一覧を
    ''' 出したときのままかをもう一度確かめてから、退避先を付けて置き換える。途中の失敗・取り消しでは、元の zip を変えない。呼び出し側が
    ''' <see cref="ZipLocks"/> の書き込みを取ってから、UI スレッドの外で呼ぶ。
    ''' </summary>
    Public NotInheritable Class ZipRewriter

        Private Const LocalSignature As UInteger = &H4034B50UI
        Private Const CentralSignature As UInteger = &H2014B50UI
        Private Const EndSignature As UInteger = &H6054B50UI
        Private Const DescriptorSignature As UInteger = &H8074B50UI
        Private Const LocalFixedSize As Integer = 30
        Private Const CentralFixedSize As Integer = 46
        Private Const EndSize As Integer = 22
        Private Const BufferSize As Integer = 81920
        Private Const Zip64ExtraId As Integer = &H1
        Private Const UnicodePathExtraId As Integer = &H7075
        ''' <summary>作る項目の「作った版」と「要る版」（MS-DOS・2.0。Deflate とフォルダ）。</summary>
        Private Const VersionDeflate As Integer = 20
        ''' <summary>圧縮しない空のファイルの「要る版」（1.0）。</summary>
        Private Const VersionStored As Integer = 10
        Private Const DosDirectoryAttribute As UInteger = &H10UI
        Private Const DosArchiveAttribute As UInteger = &H20UI
        ''' <summary>書き直しの退避先の拡張子（04 §15）。</summary>
        Private Const BackupExtension As String = ".bak"
        ''' <summary>進み具合を知らせる間隔（ミリ秒）。</summary>
        Private Const ReportIntervalMilliseconds As Long = 100

        ''' <summary>zip64 なしで書ける項目の数の上限（終わりの印の 65,535 は zip64 の印になる）。</summary>
        Friend Const MaxEntries As Integer = 65534

        ''' <summary>zip64 なしで書ける大きさ・位置の上限（&amp;HFFFFFFFF は zip64 の印になる）。</summary>
        Private Const MaxSize As Long = &HFFFFFFFEL

        ''' <summary>空の中身の Deflate（最後の固定ハフマンのブロックに、終わりの印だけ）。</summary>
        Private Shared ReadOnly EmptyDeflate As Byte() = {&H3, &H0}

        Private ReadOnly _log As ILog
        Private ReadOnly _legacyEncoding As Encoding
        Private ReadOnly _replace As Action(Of String, String, String)

        ''' <param name="log">置き換えの失敗・片付けられなかったファイルを記録する。</param>
        ''' <param name="legacyEncoding">UTF-8 の印のない名前を読むエンコーディング（一覧と同じもの。本体は OS の OEM コードページ）。</param>
        Public Sub New(log As ILog, legacyEncoding As Encoding)
            Me.New(log, legacyEncoding, Sub(source, destination, backup) File.Replace(source, destination, backup, True))
        End Sub

        ''' <summary>テスト用: 置き換え（一時ファイル → zip、退避先。<c>\\?\</c> の付いたパス）を差し替える。</summary>
        Friend Sub New(log As ILog, legacyEncoding As Encoding, replace As Action(Of String, String, String))
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            If legacyEncoding Is Nothing Then Throw New ArgumentNullException(NameOf(legacyEncoding))
            If replace Is Nothing Then Throw New ArgumentNullException(NameOf(replace))
            _log = log
            _legacyEncoding = legacyEncoding
            _replace = replace
        End Sub

        ''' <summary>
        ''' zipPath の zip の中を changes のとおりに書き直す。expectedFingerprint は、一覧を出したときの目録の指紋（<see cref="ZipCatalog.Fingerprint"/>）。
        ''' 書き直さないときは <see cref="ZipRewriteException"/>（わけつき）、zip が壊れているときは <see cref="InvalidDataException"/>、足すファイルを読めない
        ''' ときは <see cref="ZipSourceException"/>。取り消しは、置き換えを始める前まで受ける。replacing は、取り消しを受けなくなったとき（置き換えの直前の
        ''' 確かめに入るとき）に 1 回だけ呼ぶ（作業のスレッドで。画面がキャンセルを押せなくする。02 §5.6）。
        ''' </summary>
        Public Sub Rewrite(zipPath As String, expectedFingerprint As String, changes As ZipChanges, progress As IProgress(Of ZipProgress), token As CancellationToken,
                           Optional replacing As Action = Nothing)
            If String.IsNullOrEmpty(zipPath) Then Throw New ArgumentException("zip のパスが空です。", NameOf(zipPath))
            If String.IsNullOrEmpty(expectedFingerprint) Then Throw New ArgumentException("目録の指紋が空です。", NameOf(expectedFingerprint))
            If changes Is Nothing Then Throw New ArgumentNullException(NameOf(changes))
            token.ThrowIfCancellationRequested()
            Dim folder As String = Path.GetDirectoryName(zipPath)
            Dim zipName As String = Path.GetFileName(zipPath)
            Dim attributes As FileAttributes = File.GetAttributes(LongPath.ToExtended(zipPath))
            If (attributes And FileAttributes.ReadOnly) <> 0 Then Throw New ZipRewriteException(ZipRewriteProblem.ReadOnlyZip, zipPath)
            Dim temporary As String = Nothing
            Dim handedOver As Boolean = False
            Try
                ' (1) 元の zip を、ほかのアプリの書き込みを拒んで開き、一覧を出したときのままかを確かめる
                Using original As FileStream = OpenOriginal(zipPath)
                    Dim catalog As ZipCatalog = ZipCatalog.Read(original, _legacyEncoding)
                    If Not String.Equals(catalog.Fingerprint, expectedFingerprint, StringComparison.Ordinal) Then Throw New ZipRewriteException(ZipRewriteProblem.Changed, zipPath)
                    If catalog.IsZip64 OrElse catalog.Entries.Any(Function(entry) entry.UsesZip64) Then Throw New ZipRewriteException(ZipRewriteProblem.Zip64, zipPath)
                    Dim items As List(Of RewriteItem) = Apply(catalog, changes, _legacyEncoding, token)
                    If items.Count > MaxEntries Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, zipPath)
                    ' (2) 同じフォルダの隠しの一時ファイルに書く
                    DeleteStaleFiles(folder, zipName)
                    temporary = Path.Combine(folder, ZipCreator.TemporaryName(zipName))
                    Using output As New FileStream(LongPath.ToExtended(temporary), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize)
                        File.SetAttributes(LongPath.ToExtended(temporary), FileAttributes.Hidden)
                        Write(original, catalog, items, output, progress, token)
                        output.Flush(True)
                    End Using
                    ' (3) 読み直して確かめる
                    Verify(temporary, items)
                    token.ThrowIfCancellationRequested()
                    replacing?.Invoke()
                    ' (4) 置き換える直前に、zip が一覧を出したときのままかをもう一度確かめる（名前を替えて置き換えられたなど。ここから先は取り消さない）
                    If Not String.Equals(ZipCatalog.Read(zipPath, _legacyEncoding).Fingerprint, expectedFingerprint, StringComparison.Ordinal) Then
                        Throw New ZipRewriteException(ZipRewriteProblem.Changed, zipPath)
                    End If
                End Using
                ' (5)(6) 元の zip のハンドルを閉じてから置き換える
                handedOver = True
                Install(temporary, zipPath, folder, zipName, attributes)
            Finally
                If Not handedOver AndAlso temporary IsNot Nothing Then DeleteQuietly(temporary, "zip の一時ファイル")
            End Try
        End Sub

        ''' <summary>
        ''' source（読める・位置を変えられる zip のストリーム）の zip を、catalog（source から読んだ目録）の項目の順に、新しく作る destinationPath へ書く（元の zip は
        ''' 変えない。Excel のブックの倍率の写し。04 §8。M4-247）。transforms に入れた項目は、展開した中身（目録の大きさを超えたら止め、読み終えたら大きさと
        ''' CRC-32 を確かめる。<see cref="ZipExtractor.OpenEntry"/>）を変換（読む側と書く側のストリームを受け、読む側を読み切って書く側に書く）に通し、書いたものを
        ''' Deflate（速さ優先）で書く（名前・拡張・更新日時は元のまま。データ記述子は使わない）。ほかの項目は、<see cref="Rewrite"/> と同じくバイト列のまま写す。
        ''' 書き終えたら読み直して確かめる。zip64 の zip は <see cref="ZipRewriteException"/>、変換する項目がパスワード付き・ほかの圧縮方式なら
        ''' <see cref="ZipExtractException"/>、中身が目録と合わない・壊れているときは <see cref="InvalidDataException"/>、変換が中身を読み切らなかったら
        ''' <see cref="InvalidOperationException"/>。destinationPath がすでにあれば <see cref="IOException"/>（そのファイルは変えない）。取り消し・失敗では、
        ''' 書きかけを消す。UI スレッドの外で呼ぶ。
        ''' </summary>
        Public Sub WriteCopy(source As Stream, catalog As ZipCatalog, destinationPath As String, transforms As IReadOnlyDictionary(Of ZipEntryInfo, Action(Of Stream, Stream)),
                             token As CancellationToken)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If Not source.CanSeek Then Throw New ArgumentException("位置を変えられるストリームが要ります。", NameOf(source))
            If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
            If String.IsNullOrEmpty(destinationPath) Then Throw New ArgumentException("書く先が空です。", NameOf(destinationPath))
            If transforms Is Nothing Then Throw New ArgumentNullException(NameOf(transforms))
            token.ThrowIfCancellationRequested()
            If catalog.IsZip64 OrElse catalog.Entries.Any(Function(entry) entry.UsesZip64) Then Throw New ZipRewriteException(ZipRewriteProblem.Zip64, Nothing)
            If catalog.Entries.Count > MaxEntries Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, Nothing)
            Dim items As New List(Of RewriteItem)(catalog.Entries.Count)
            For Each entry As ZipEntryInfo In catalog.Entries
                Dim item As New RewriteItem(entry, entry.InnerPath, entry.IsDirectory, Nothing)
                Dim transform As Action(Of Stream, Stream) = Nothing
                If transforms.TryGetValue(entry, transform) AndAlso transform IsNot Nothing Then
                    If entry.IsDirectory Then Throw New ArgumentException("フォルダの項目は変換できません: " & entry.Name, NameOf(transforms))
                    If entry.IsEncrypted Then Throw New ZipExtractException(ZipExtractProblem.Encrypted, entry.Name)
                    If Not entry.IsSupportedMethod Then Throw New ZipExtractException(ZipExtractProblem.UnsupportedMethod, entry.Name)
                    item.Transform = transform
                End If
                items.Add(item)
            Next
            Directory.CreateDirectory(LongPath.ToExtended(Path.GetDirectoryName(destinationPath)))
            Dim created As Boolean = False
            Dim completed As Boolean = False
            Try
                Using output As New FileStream(LongPath.ToExtended(destinationPath), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize)
                    created = True
                    Write(source, catalog, items, output, Nothing, token)
                End Using
                Verify(destinationPath, items)
                completed = True
            Finally
                If created AndAlso Not completed Then DeleteQuietly(destinationPath, "zip の写しの書きかけ")
            End Try
        End Sub

        ''' <summary>元の zip を、読むために開く（ほかのアプリの書き込みは拒み、置き換え〔消す・名前を替える〕は妨げない）。</summary>
        Private Shared Function OpenOriginal(zipPath As String) As FileStream
            Try
                Return New FileStream(LongPath.ToExtended(zipPath), FileMode.Open, FileAccess.Read, FileShare.Read Or FileShare.Delete, BufferSize, FileOptions.RandomAccess)
            Catch ex As IOException When IsSharingViolation(ex)
                Throw New ZipRewriteException(ZipRewriteProblem.InUse, zipPath, ex)
            End Try
        End Function

        ''' <summary>共有違反・ロック違反（ほかのアプリが使っている）か。</summary>
        Private Shared Function IsSharingViolation(ex As Exception) As Boolean
            Dim code As Integer = ex.HResult And &HFFFF
            Return TypeOf ex Is IOException AndAlso (code = 32 OrElse code = 33)
        End Function

        ''' <summary>目録の項目に changes を順に当て、書く項目（元の項目は目録の順、足した項目はその後に足した順）を返す。</summary>
        Private Shared Function Apply(catalog As ZipCatalog, changes As ZipChanges, legacyEncoding As Encoding, token As CancellationToken) As List(Of RewriteItem)
            Dim items As New ItemSet()
            For Each entry As ZipEntryInfo In catalog.Entries
                items.Add(New RewriteItem(entry, entry.InnerPath, entry.IsDirectory, Nothing))
            Next
            For Each change As ZipChange In changes.Items
                ' 変更の数 × 項目の数の処理なので、1 つ当てるごとに取り消しを見る（B-ZP-10）
                token.ThrowIfCancellationRequested()
                Select Case change.Kind
                    Case ZipChangeKind.Delete
                        If items.RemoveUnder(change.InnerPath) = 0 Then Throw New ZipRewriteException(ZipRewriteProblem.NotFound, change.InnerPath)
                    Case ZipChangeKind.Rename
                        Rename(items, change.InnerPath, change.NewName, legacyEncoding)
                    Case ZipChangeKind.AddFolder
                        RequireNoFileAbove(items, change.InnerPath)
                        If items.IsFile(change.InnerPath) Then Throw New ZipRewriteException(ZipRewriteProblem.NameExists, change.InnerPath)
                        If Not items.IsFolder(change.InnerPath) Then items.Add(New RewriteItem(Nothing, change.InnerPath, True, Nothing))
                    Case Else
                        RequireNoFileAbove(items, change.InnerPath)
                        If items.IsFolder(change.InnerPath) Then Throw New ZipRewriteException(ZipRewriteProblem.NameExists, change.InnerPath)
                        items.RemoveFiles(change.InnerPath)
                        items.Add(New RewriteItem(Nothing, change.InnerPath, False, change.SourcePath))
                End Select
            Next
            Return items.Items
        End Function

        ''' <summary>innerPath とその配下の項目の名前を、最後の要素を newName にした名前に変える（大文字小文字だけの変更もできる）。</summary>
        Private Shared Sub Rename(items As ItemSet, innerPath As String, newName As String, legacyEncoding As Encoding)
            Dim slash As Integer = innerPath.LastIndexOf("/"c)
            Dim target As String = If(slash < 0, newName, innerPath.Substring(0, slash + 1) & newName)
            Dim affected As List(Of RewriteItem) = items.Under(innerPath)
            If affected.Count = 0 Then Throw New ZipRewriteException(ZipRewriteProblem.NotFound, innerPath)
            If Not String.Equals(target, innerPath, StringComparison.OrdinalIgnoreCase) AndAlso (items.IsFile(target) OrElse items.IsFolder(target)) Then
                Throw New ZipRewriteException(ZipRewriteProblem.NameExists, target)
            End If
            ' 名前は読んだ文字から UTF-8 で書き直すので、元のバイト列に戻らない名前（UTF-8 の印のない Mac・Linux 製の zip を別の文字コードで読んだ・壊れた並び）が
            ' あると、文字化けが確定する。そのときは断る（B-ZP-05）
            For Each item As RewriteItem In affected
                If item.Original IsNot Nothing AndAlso Not item.Original.RoundTripsName(legacyEncoding) Then Throw New ZipRewriteException(ZipRewriteProblem.NameNotPreserved, item.Original.InnerPath)
            Next
            For Each item As RewriteItem In affected
                item.InnerPath = target & item.InnerPath.Substring(innerPath.Length)
                item.Renamed = True
            Next
            items.Invalidate()
        End Sub

        ''' <summary>innerPath の上のフォルダのどれかが、ファイルとしてあれば断る（ファイルの中には足せない）。</summary>
        Private Shared Sub RequireNoFileAbove(items As ItemSet, innerPath As String)
            Dim slash As Integer = innerPath.IndexOf("/"c)
            While slash > 0
                Dim ancestor As String = innerPath.Substring(0, slash)
                If items.IsFile(ancestor) Then Throw New ZipRewriteException(ZipRewriteProblem.NameExists, ancestor)
                slash = innerPath.IndexOf("/"c, slash + 1)
            End While
        End Sub

        ''' <summary>items を output に書く（各項目、中央ディレクトリ、終わりの印。zip のコメントは写す）。</summary>
        Private Sub Write(original As Stream, catalog As ZipCatalog, items As List(Of RewriteItem), output As FileStream,
                          progress As IProgress(Of ZipProgress), token As CancellationToken)
            Dim reporter As New Reporter(progress, items.Sum(Function(item) BytesOf(item)))
            Dim buffer(BufferSize - 1) As Byte
            For Each item As RewriteItem In items
                token.ThrowIfCancellationRequested()
                item.LocalOffset = output.Position
                If item.LocalOffset > MaxSize Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, item.EntryName)
                reporter.Report(item.EntryName, 0)
                If item.Transform IsNot Nothing Then
                    WriteTransformed(original, catalog, item, output, reporter, token)
                ElseIf item.Original IsNot Nothing Then
                    CopyEntry(original, catalog, item, output, buffer, reporter, token)
                ElseIf item.IsDirectory OrElse item.SourcePath Is Nothing Then
                    WriteEmpty(item, output)
                Else
                    WriteFile(item, output, buffer, reporter, token)
                End If
            Next
            reporter.Finish()
            Dim centralOffset As Long = output.Position
            For Each item As RewriteItem In items
                Dim record As Byte() = CentralRecordOf(item)
                output.Write(record, 0, record.Length)
            Next
            Dim centralSize As Long = output.Position - centralOffset
            If centralOffset > MaxSize OrElse centralSize > MaxSize Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, Nothing)
            Dim comment As Byte() = catalog.Comment
            Dim ending(EndSize + comment.Length - 1) As Byte
            PutUInt32(ending, 0, EndSignature)
            PutUInt16(ending, 8, items.Count)
            PutUInt16(ending, 10, items.Count)
            PutUInt32(ending, 12, CUInt(centralSize))
            PutUInt32(ending, 16, CUInt(centralOffset))
            PutUInt16(ending, 20, comment.Length)
            Array.Copy(comment, 0, ending, EndSize, comment.Length)
            output.Write(ending, 0, ending.Length)
        End Sub

        ''' <summary>進み具合で数える大きさ（写す項目は圧縮したデータ、足すファイルは元のファイルの大きさ。読めなければ 0。書くときに知らせる）。</summary>
        Private Shared Function BytesOf(item As RewriteItem) As Long
            If item.Original IsNot Nothing Then Return item.Original.CompressedSize
            If item.SourcePath Is Nothing Then Return 0
            Try
                Return New FileInfo(LongPath.ToExtended(item.SourcePath)).Length
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 読めないわけは、書くときに ZipSourceException で知らせる
                Return 0
            End Try
        End Function

        ''' <summary>
        ''' 元の項目を写す: ローカルヘッダー・名前・拡張・圧縮したデータ・データ記述子をバイト列のまま書く。名前を変えた項目は、ローカルヘッダーの名前の長さ・
        ''' 拡張の長さ・UTF-8 の印だけを替え（ほかのビットは変えない。暗号化の確かめにかかわるため）、拡張から 0x7075 を外す。
        ''' </summary>
        Private Shared Sub CopyEntry(original As Stream, catalog As ZipCatalog, item As RewriteItem, output As FileStream, buffer As Byte(),
                                     reporter As Reporter, token As CancellationToken)
            Dim entry As ZipEntryInfo = item.Original
            Dim header As Byte() = ReadAt(original, entry.LocalHeaderOffset, LocalFixedSize, entry.Name)
            If ZipCatalog.UInt32At(header, 0) <> LocalSignature Then Throw New InvalidDataException("zip の項目が壊れています（ローカルヘッダーの印がありません）: " & entry.Name)
            Dim localFlags As Integer = ZipCatalog.UInt16At(header, 6)
            Dim nameLength As Integer = ZipCatalog.UInt16At(header, 26)
            Dim extraLength As Integer = ZipCatalog.UInt16At(header, 28)
            Dim nameAndExtra As Byte() = ReadAt(original, entry.LocalHeaderOffset + LocalFixedSize, nameLength + extraLength, entry.Name)
            Dim localExtra As Byte() = Slice(nameAndExtra, nameLength, extraLength)
            If HasExtra(localExtra, Zip64ExtraId) Then Throw New ZipRewriteException(ZipRewriteProblem.Zip64, entry.Name)
            Dim dataStart As Long = entry.LocalHeaderOffset + LocalFixedSize + nameLength + extraLength
            Dim dataEnd As Long = dataStart + entry.CompressedSize
            If dataEnd > catalog.CentralDirectoryOffset Then Throw New InvalidDataException("zip の項目が壊れています（中身が目録に重なります）: " & entry.Name)
            Dim descriptorLength As Integer = 0
            If ((localFlags Or entry.Flags) And ZipEntryInfo.FlagDataDescriptor) <> 0 Then
                descriptorLength = DescriptorLengthOf(original, dataEnd, catalog.CentralDirectoryOffset, entry)
            End If
            If item.Renamed Then
                Dim name As Byte() = EncodeName(item.EntryName)
                Dim extra As Byte() = RemoveExtra(localExtra, UnicodePathExtraId)
                PutUInt16(header, 6, localFlags Or ZipEntryInfo.FlagUtf8)
                PutUInt16(header, 26, name.Length)
                PutUInt16(header, 28, extra.Length)
                output.Write(header, 0, header.Length)
                output.Write(name, 0, name.Length)
                output.Write(extra, 0, extra.Length)
                item.NameBytes = name
                item.LocalNameBytes = name
            Else
                output.Write(header, 0, header.Length)
                output.Write(nameAndExtra, 0, nameAndExtra.Length)
                item.NameBytes = entry.RawName
                item.LocalNameBytes = Slice(nameAndExtra, 0, nameLength)
            End If
            item.Crc = entry.Crc32
            item.CompressedSize = entry.CompressedSize
            item.UncompressedSize = entry.UncompressedSize
            original.Position = dataStart
            Dim remaining As Long = entry.CompressedSize + descriptorLength
            While remaining > 0
                token.ThrowIfCancellationRequested()
                Dim read As Integer = original.Read(buffer, 0, CInt(Math.Min(buffer.Length, remaining)))
                If read <= 0 Then Throw New InvalidDataException("zip の項目が途中で切れています: " & entry.Name)
                output.Write(buffer, 0, read)
                remaining -= read
                reporter.Report(item.EntryName, read)
            End While
        End Sub

        ''' <summary>
        ''' データ記述子の長さ（印〔0x08074b50〕があれば 16、なければ 12 バイト）。印の値と CRC-32 が同じこともあるので、印の後ろが CRC-32 と合うかで見分ける。
        ''' 見つからなければ <see cref="InvalidDataException"/>。
        ''' </summary>
        Private Shared Function DescriptorLengthOf(original As Stream, dataEnd As Long, limit As Long, entry As ZipEntryInfo) As Integer
            Dim available As Integer = CInt(Math.Max(0L, Math.Min(16L, limit - dataEnd)))
            Dim bytes As Byte() = ReadAt(original, dataEnd, available, entry.Name)
            If available >= 16 AndAlso ZipCatalog.UInt32At(bytes, 0) = DescriptorSignature AndAlso ZipCatalog.UInt32At(bytes, 4) = entry.Crc32 Then Return 16
            If available >= 12 AndAlso ZipCatalog.UInt32At(bytes, 0) = entry.Crc32 Then Return 12
            If available >= 16 AndAlso ZipCatalog.UInt32At(bytes, 0) = DescriptorSignature Then Return 16
            Throw New InvalidDataException("zip の項目が壊れています（データ記述子が見つかりません）: " & entry.Name)
        End Function

        ''' <summary>
        ''' 変換する項目を書く（<see cref="WriteCopy"/>）: ローカルヘッダーは、元の名前・拡張・更新日時のまま、方式を Deflate にしてデータ記述子のビットを外す
        ''' （CRC-32 と大きさは、書き終えてから書き直す）。中身は、展開した元の中身を変換に通したものを、Deflate（速さ優先）で書く。
        ''' </summary>
        Private Shared Sub WriteTransformed(original As Stream, catalog As ZipCatalog, item As RewriteItem, output As FileStream, reporter As Reporter,
                                            token As CancellationToken)
            Dim entry As ZipEntryInfo = item.Original
            Dim header As Byte() = ReadAt(original, entry.LocalHeaderOffset, LocalFixedSize, entry.Name)
            If ZipCatalog.UInt32At(header, 0) <> LocalSignature Then Throw New InvalidDataException("zip の項目が壊れています（ローカルヘッダーの印がありません）: " & entry.Name)
            Dim localFlags As Integer = ZipCatalog.UInt16At(header, 6)
            Dim nameLength As Integer = ZipCatalog.UInt16At(header, 26)
            Dim extraLength As Integer = ZipCatalog.UInt16At(header, 28)
            Dim nameAndExtra As Byte() = ReadAt(original, entry.LocalHeaderOffset + LocalFixedSize, nameLength + extraLength, entry.Name)
            If HasExtra(Slice(nameAndExtra, nameLength, extraLength), Zip64ExtraId) Then Throw New ZipRewriteException(ZipRewriteProblem.Zip64, entry.Name)
            If entry.LocalHeaderOffset + LocalFixedSize + nameLength + extraLength + entry.CompressedSize > catalog.CentralDirectoryOffset Then
                Throw New InvalidDataException("zip の項目が壊れています（中身が目録に重なります）: " & entry.Name)
            End If
            PutUInt16(header, 4, Math.Max(ZipCatalog.UInt16At(header, 4), VersionDeflate))
            PutUInt16(header, 6, localFlags And Not ZipEntryInfo.FlagDataDescriptor)
            PutUInt16(header, 8, ZipEntryInfo.MethodDeflate)
            PutUInt32(header, 14, 0UI)
            PutUInt32(header, 18, 0UI)
            PutUInt32(header, 22, 0UI)
            Dim headerOffset As Long = output.Position
            output.Write(header, 0, header.Length)
            output.Write(nameAndExtra, 0, nameAndExtra.Length)
            Dim dataStart As Long = output.Position
            Dim written As CheckedWriteStream
            Using reader As Stream = ZipExtractor.OpenEntry(original, entry)
                Using deflater As New DeflateStream(output, CompressionLevel.Fastest, True)
                    written = New CheckedWriteStream(deflater, entry.Name, token)
                    ' 変換が読む側を閉じても（StreamReader など）、下の読み切りの確かめができるように、閉じない包みで渡す
                    item.Transform.Invoke(New KeepOpenReadStream(reader), written)
                    ' 変換が中身を読み切ったか（読み切ると、展開した大きさと CRC-32 を目録と比べる）
                    Dim probe(0) As Byte
                    If reader.Read(probe, 0, 1) <> 0 Then Throw New InvalidOperationException("変換が項目の中身を読み切っていません: " & entry.Name)
                End Using
            End Using
            ' 変換が何も書かなかったとき、Deflate が何も書かなければ、空の最後のブロック（固定ハフマン・終わりの印だけ）を書く（大きさ 0 の Deflate を読めない実装がある）
            If output.Position = dataStart Then output.Write(EmptyDeflate, 0, EmptyDeflate.Length)
            Dim dataEnd As Long = output.Position
            item.Crc = written.Crc
            item.UncompressedSize = written.Length
            item.CompressedSize = dataEnd - dataStart
            If item.CompressedSize > MaxSize Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, item.EntryName)
            item.NameBytes = entry.RawName
            item.LocalNameBytes = Slice(nameAndExtra, 0, nameLength)
            Dim sizes(11) As Byte
            PutUInt32(sizes, 0, item.Crc)
            PutUInt32(sizes, 4, CUInt(item.CompressedSize))
            PutUInt32(sizes, 8, CUInt(item.UncompressedSize))
            output.Position = headerOffset + 14
            output.Write(sizes, 0, sizes.Length)
            output.Position = dataEnd
            reporter.Report(item.EntryName, entry.CompressedSize)
        End Sub

        ''' <summary>空のフォルダ・空のファイルを書く（圧縮しない。更新日時は今）。</summary>
        Private Shared Sub WriteEmpty(item As RewriteItem, output As Stream)
            SetNewEntry(item, ZipEntryInfo.MethodStored, ZipCreator.ToDosRange(DateTime.UtcNow))
            WriteLocalHeader(item, output)
        End Sub

        ''' <summary>足すファイルを Deflate で書く（ローカルヘッダーの CRC-32 と大きさは、書き終えてから書き直す。データ記述子は使わない）。空のファイルは圧縮しない。</summary>
        Private Shared Sub WriteFile(item As RewriteItem, output As FileStream, buffer As Byte(), reporter As Reporter, token As CancellationToken)
            Using source As FileStream = OpenSource(item.SourcePath)
                Dim lastWriteTimeUtc As DateTime
                Dim length As Long
                Try
                    lastWriteTimeUtc = File.GetLastWriteTimeUtc(LongPath.ToExtended(item.SourcePath))
                    length = source.Length
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    Throw New ZipSourceException(item.SourcePath, ex)
                End Try
                If length > MaxSize Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, item.EntryName)
                If length = 0 Then
                    SetNewEntry(item, ZipEntryInfo.MethodStored, ZipCreator.ToDosRange(lastWriteTimeUtc))
                    WriteLocalHeader(item, output)
                    Return
                End If
                SetNewEntry(item, ZipEntryInfo.MethodDeflate, ZipCreator.ToDosRange(lastWriteTimeUtc))
                Dim headerOffset As Long = output.Position
                WriteLocalHeader(item, output)
                Dim dataStart As Long = output.Position
                Dim crc As New Crc32()
                Dim total As Long = 0
                Using deflater As New DeflateStream(output, CompressionLevel.Optimal, True)
                    Do
                        token.ThrowIfCancellationRequested()
                        Dim read As Integer
                        Try
                            read = source.Read(buffer, 0, buffer.Length)
                        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                            Throw New ZipSourceException(item.SourcePath, ex)
                        End Try
                        If read <= 0 Then Exit Do
                        crc.Append(buffer, 0, read)
                        deflater.Write(buffer, 0, read)
                        total += read
                        If total > MaxSize Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, item.EntryName)
                        reporter.Report(item.EntryName, read)
                    Loop
                End Using
                Dim dataEnd As Long = output.Position
                item.Crc = crc.Value
                item.UncompressedSize = total
                item.CompressedSize = dataEnd - dataStart
                If item.CompressedSize > MaxSize Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, item.EntryName)
                Dim sizes(11) As Byte
                PutUInt32(sizes, 0, item.Crc)
                PutUInt32(sizes, 4, CUInt(item.CompressedSize))
                PutUInt32(sizes, 8, CUInt(item.UncompressedSize))
                output.Position = headerOffset + 14
                output.Write(sizes, 0, sizes.Length)
                output.Position = dataEnd
            End Using
        End Sub

        ''' <summary>足すファイルを開く（ほかのアプリが書いている・消そうとしているファイルも読む。ZIP ファイルに圧縮すると同じ）。</summary>
        Private Shared Function OpenSource(sourcePath As String) As FileStream
            Try
                Return New FileStream(LongPath.ToExtended(sourcePath), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, BufferSize, FileOptions.SequentialScan)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Throw New ZipSourceException(sourcePath, ex)
            End Try
        End Function

        ''' <summary>足す項目の名前（UTF-8 の印つき）・方式・更新日時（DOS の日時の範囲に収めた壁時計の時刻）を決める（CRC-32 と大きさは 0 から）。</summary>
        Private Shared Sub SetNewEntry(item As RewriteItem, method As Integer, wallClock As DateTime)
            Dim name As Byte() = EncodeName(item.EntryName)
            item.NameBytes = name
            item.LocalNameBytes = name
            item.Flags = ZipEntryInfo.FlagUtf8
            item.Method = method
            item.VersionNeeded = If(item.IsDirectory OrElse method = ZipEntryInfo.MethodDeflate, VersionDeflate, VersionStored)
            item.DosTime = (wallClock.Hour << 11) Or (wallClock.Minute << 5) Or (wallClock.Second \ 2)
            item.DosDate = ((wallClock.Year - 1980) << 9) Or (wallClock.Month << 5) Or wallClock.Day
            item.Crc = 0
            item.CompressedSize = 0
            item.UncompressedSize = 0
        End Sub

        ''' <summary>名前を UTF-8 で書く（長さはローカルヘッダーの 2 バイトに収まるもの）。</summary>
        Private Shared Function EncodeName(entryName As String) As Byte()
            Dim name As Byte() = Encoding.UTF8.GetBytes(entryName)
            If name.Length > UShort.MaxValue Then Throw New PathTooLongException("zip の中のパスが長すぎます: " & entryName)
            Return name
        End Function

        ''' <summary>足す項目のローカルヘッダー（拡張なし）と名前を書く。</summary>
        Private Shared Sub WriteLocalHeader(item As RewriteItem, output As Stream)
            Dim header(LocalFixedSize - 1) As Byte
            PutUInt32(header, 0, LocalSignature)
            PutUInt16(header, 4, item.VersionNeeded)
            PutUInt16(header, 6, item.Flags)
            PutUInt16(header, 8, item.Method)
            PutUInt16(header, 10, item.DosTime)
            PutUInt16(header, 12, item.DosDate)
            PutUInt32(header, 14, item.Crc)
            PutUInt32(header, 18, CUInt(item.CompressedSize))
            PutUInt32(header, 22, CUInt(item.UncompressedSize))
            PutUInt16(header, 26, item.NameBytes.Length)
            output.Write(header, 0, header.Length)
            output.Write(item.NameBytes, 0, item.NameBytes.Length)
        End Sub

        ''' <summary>
        ''' 中央ディレクトリの項目: 元の項目は元のバイト列を写して位置を替え、名前を変えた項目は名前・UTF-8 の印・拡張（0x7075 を外す）を替える（コメントは写す）。
        ''' 足す項目は作る（作った版は MS-DOS・2.0、外部属性は MS-DOS のフォルダ・アーカイブ）。
        ''' </summary>
        Private Shared Function CentralRecordOf(item As RewriteItem) As Byte()
            Dim record As Byte()
            If item.Transform IsNot Nothing Then
                ' 変換した項目は、元のバイト列の版・フラグ（データ記述子のビットを外す）・方式・CRC-32・大きさを替える（名前・拡張・コメント・属性は元のまま）
                record = DirectCast(item.Original.CentralRecord.Clone(), Byte())
                PutUInt16(record, 6, Math.Max(ZipCatalog.UInt16At(record, 6), VersionDeflate))
                PutUInt16(record, 8, ZipCatalog.UInt16At(record, 8) And Not ZipEntryInfo.FlagDataDescriptor)
                PutUInt16(record, 10, ZipEntryInfo.MethodDeflate)
                PutUInt32(record, 16, item.Crc)
                PutUInt32(record, 20, CUInt(item.CompressedSize))
                PutUInt32(record, 24, CUInt(item.UncompressedSize))
            ElseIf item.Original IsNot Nothing Then
                Dim source As Byte() = item.Original.CentralRecord
                If item.Renamed Then
                    Dim nameLength As Integer = ZipCatalog.UInt16At(source, 28)
                    Dim extraLength As Integer = ZipCatalog.UInt16At(source, 30)
                    Dim commentLength As Integer = ZipCatalog.UInt16At(source, 32)
                    Dim extra As Byte() = RemoveExtra(Slice(source, CentralFixedSize + nameLength, extraLength), UnicodePathExtraId)
                    Dim comment As Byte() = Slice(source, CentralFixedSize + nameLength + extraLength, commentLength)
                    record = New Byte(CentralFixedSize + item.NameBytes.Length + extra.Length + comment.Length - 1) {}
                    Array.Copy(source, 0, record, 0, CentralFixedSize)
                    PutUInt16(record, 8, ZipCatalog.UInt16At(source, 8) Or ZipEntryInfo.FlagUtf8)
                    PutUInt16(record, 28, item.NameBytes.Length)
                    PutUInt16(record, 30, extra.Length)
                    Array.Copy(item.NameBytes, 0, record, CentralFixedSize, item.NameBytes.Length)
                    Array.Copy(extra, 0, record, CentralFixedSize + item.NameBytes.Length, extra.Length)
                    Array.Copy(comment, 0, record, CentralFixedSize + item.NameBytes.Length + extra.Length, comment.Length)
                Else
                    record = DirectCast(source.Clone(), Byte())
                End If
            Else
                record = New Byte(CentralFixedSize + item.NameBytes.Length - 1) {}
                PutUInt32(record, 0, CentralSignature)
                PutUInt16(record, 4, VersionDeflate)
                PutUInt16(record, 6, item.VersionNeeded)
                PutUInt16(record, 8, item.Flags)
                PutUInt16(record, 10, item.Method)
                PutUInt16(record, 12, item.DosTime)
                PutUInt16(record, 14, item.DosDate)
                PutUInt32(record, 16, item.Crc)
                PutUInt32(record, 20, CUInt(item.CompressedSize))
                PutUInt32(record, 24, CUInt(item.UncompressedSize))
                PutUInt16(record, 28, item.NameBytes.Length)
                ' 拡張・コメント・開始ディスク・内部属性は 0
                PutUInt32(record, 38, If(item.IsDirectory, DosDirectoryAttribute, DosArchiveAttribute))
                Array.Copy(item.NameBytes, 0, record, CentralFixedSize, item.NameBytes.Length)
            End If
            PutUInt32(record, 42, CUInt(item.LocalOffset))
            Return record
        End Function

        ''' <summary>
        ''' 書いた一時ファイルの目録を読み直し、項目の数・名前・位置・CRC-32・大きさが書いたとおりかと、各ローカルヘッダーの印と名前を確かめる（合わなければ
        ''' <see cref="IOException"/>。元の zip は変えない）。
        ''' </summary>
        Private Sub Verify(temporary As String, items As List(Of RewriteItem))
            Try
                Dim written As ZipCatalog = ZipCatalog.Read(temporary, _legacyEncoding)
                If written.Entries.Count <> items.Count Then Throw Mismatch("項目の数が合いません")
                Using stream As New FileStream(LongPath.ToExtended(temporary), FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess)
                    For index As Integer = 0 To items.Count - 1
                        Dim entry As ZipEntryInfo = written.Entries(index)
                        Dim item As RewriteItem = items(index)
                        If Not entry.RawName.SequenceEqual(item.NameBytes) OrElse entry.LocalHeaderOffset <> item.LocalOffset OrElse entry.Crc32 <> item.Crc OrElse
                           entry.CompressedSize <> item.CompressedSize OrElse entry.UncompressedSize <> item.UncompressedSize Then
                            Throw Mismatch("目録の項目が合いません: " & item.EntryName)
                        End If
                        Dim header As Byte() = ReadAt(stream, entry.LocalHeaderOffset, LocalFixedSize, entry.Name)
                        Dim nameLength As Integer = ZipCatalog.UInt16At(header, 26)
                        If ZipCatalog.UInt32At(header, 0) <> LocalSignature OrElse
                           Not ReadAt(stream, entry.LocalHeaderOffset + LocalFixedSize, nameLength, entry.Name).SequenceEqual(item.LocalNameBytes) Then
                            Throw Mismatch("ローカルヘッダーが合いません: " & item.EntryName)
                        End If
                    Next
                End Using
            Catch ex As InvalidDataException
                Throw Mismatch(ex.Message, ex)
            End Try
        End Sub

        Private Shared Function Mismatch(detail As String, Optional innerException As Exception = Nothing) As IOException
            Return New IOException("書き直した zip を確かめられませんでした（" & detail & "）。", innerException)
        End Function

        ''' <summary>
        ''' 一時ファイルを zip の名前に置き換える（退避先〔同じフォルダの隠しの <c>.&lt;名前&gt;.&lt;乱数&gt;.bak</c>〕を付ける。元のファイルの属性・代替データ
        ''' ストリームを引き継ぐ）。置き換えた後に属性を元の zip のものにそろえ、退避先を消す。置き換えられなければ、zip の名前のファイルを戻してから投げ直す。
        ''' </summary>
        Private Sub Install(temporary As String, zipPath As String, folder As String, zipName As String, attributes As FileAttributes)
            Dim backup As String = Path.Combine(folder, ZipCreator.SideFileName(zipName, BackupExtension))
            Try
                _replace(LongPath.ToExtended(temporary), LongPath.ToExtended(zipPath), LongPath.ToExtended(backup))
            Catch ex As Exception
                ' どの例外でも、zip の名前のファイルを戻し、一時ファイルを片付けてから投げ直す
                _log.Write(LogLevel.Warning, "zip を置き換えられなかった: " & zipPath, ex)
                Recover(temporary, zipPath, backup, attributes)
                If IsSharingViolation(ex) Then Throw New ZipRewriteException(ZipRewriteProblem.InUse, zipPath, ex)
                Throw
            End Try
            SetAttributesQuietly(zipPath, attributes)
            ' 退避先は元の zip なので、隠し属性を持たない（本物の File.Replace で確かめた。B-ZP-04）。消せずに残ったときに、次の片付け（隠しのものだけを消す）の
            ' 対象から外れないよう、消す前に隠す
            HideQuietly(backup)
            DeleteQuietly(backup, "書き直した zip の退避先")
        End Sub

        ''' <summary>ファイルに隠し属性を足す（できなくても、記録するだけ）。</summary>
        Private Sub HideQuietly(filePath As String)
            Try
                Dim extended As String = LongPath.ToExtended(filePath)
                If Not File.Exists(extended) Then Return
                File.SetAttributes(extended, File.GetAttributes(extended) Or FileAttributes.Hidden)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "書き直した zip の退避先を隠せなかった: " & filePath, ex)
            End Try
        End Sub

        ''' <summary>
        ''' 置き換えに失敗した後の片付け。zip の名前のファイルが残っていれば（置き換えていない）一時ファイルを消す。なくなっていれば
        ''' （ERROR_UNABLE_TO_MOVE_REPLACEMENT〔1176〕・ERROR_UNABLE_TO_MOVE_REPLACEMENT_2〔1177〕など）、退避先（元の zip）か、なければ一時ファイルを
        ''' zip の名前に戻す。zip の名前のファイルがない間は、一時ファイルも退避先も消さない。
        ''' </summary>
        Private Sub Recover(temporary As String, zipPath As String, backup As String, attributes As FileAttributes)
            Dim zip As String = LongPath.ToExtended(zipPath)
            If File.Exists(zip) Then
                DeleteQuietly(temporary, "zip の一時ファイル")
                If File.Exists(LongPath.ToExtended(backup)) Then _log.Write(LogLevel.Warning, "置き換えに失敗した zip の退避先が残った（次に書き直すときに消す）: " & backup)
                Return
            End If
            Try
                If File.Exists(LongPath.ToExtended(backup)) Then
                    File.Move(LongPath.ToExtended(backup), zip)
                    _log.Write(LogLevel.Warning, "置き換えに失敗したので、元の zip を戻した: " & zipPath)
                    DeleteQuietly(temporary, "zip の一時ファイル")
                ElseIf File.Exists(LongPath.ToExtended(temporary)) Then
                    File.Move(LongPath.ToExtended(temporary), zip)
                    _log.Write(LogLevel.Warning, "置き換えに失敗し、元の zip がないので、書き直した zip を zip の名前に移した: " & zipPath)
                Else
                    _log.Write(LogLevel.Error, "置き換えに失敗し、zip を戻せなかった（元の zip も一時ファイルもない）: " & zipPath)
                    Return
                End If
                SetAttributesQuietly(zipPath, attributes)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Error, "置き換えに失敗した zip を戻せなかった（退避先・一時ファイルは残す）: " & zipPath, ex)
            End Try
        End Sub

        ''' <summary>zip の属性を、書き直す前の属性にそろえる（一時ファイルの隠し属性を残さない。できなくても zip はできているので、記録するだけ）。</summary>
        Private Sub SetAttributesQuietly(zipPath As String, attributes As FileAttributes)
            Try
                File.SetAttributes(LongPath.ToExtended(zipPath), attributes)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "書き直した zip の属性を戻せなかった: " & zipPath, ex)
            End Try
        End Sub

        ''' <summary>
        ''' 同じ zip の名前の古い一時ファイル・退避先（隠しの <c>.&lt;名前の先頭 40 文字&gt;.&lt;8 文字&gt;.tmp</c>・<c>.bak</c>。落ちたときなどに残ったもの）を消す
        ''' （書いている途中のものは開いたままなので、消せずに残る）。
        ''' </summary>
        Private Sub DeleteStaleFiles(folder As String, zipName As String)
            Dim prefix As String = "." & ZipCreator.NameHead(zipName) & "."
            Try
                For Each candidate As String In Directory.EnumerateFiles(LongPath.ToExtended(folder), prefix & "*")
                    Dim name As String = Path.GetFileName(candidate)
                    If Not ZipCreator.IsTemporaryName(name, prefix) AndAlso Not ZipCreator.IsTemporaryName(name, prefix, BackupExtension) Then Continue For
                    ' 1 つを確かめられなくても（ほかが同時に消したなど）、残りの候補は見る
                    Try
                        If (File.GetAttributes(candidate) And FileAttributes.Hidden) = 0 Then Continue For
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        _log.Write(LogLevel.Warning, "前に残った zip の一時ファイル・退避先を確かめられなかった: " & LongPath.ToNormal(candidate), ex)
                        Continue For
                    End Try
                    _log.Write(LogLevel.Info, "前に残った zip の一時ファイル・退避先を消す: " & LongPath.ToNormal(candidate))
                    DeleteQuietly(LongPath.ToNormal(candidate), "前に残った zip の一時ファイル・退避先")
                Next
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "前に残った zip の一時ファイル・退避先を確かめられなかった: " & folder, ex)
            End Try
        End Sub

        ''' <summary>ファイルを消す（消せなければ記録するだけ。消すのを妨げる読み取り専用だけを外す）。</summary>
        Private Sub DeleteQuietly(filePath As String, what As String)
            Try
                Dim extended As String = LongPath.ToExtended(filePath)
                If Not File.Exists(extended) Then Return
                Dim attributes As FileAttributes = File.GetAttributes(extended)
                If (attributes And FileAttributes.ReadOnly) <> 0 Then File.SetAttributes(extended, attributes And Not FileAttributes.ReadOnly)
                File.Delete(extended)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, what & "を消せなかった: " & filePath, ex)
            End Try
        End Sub

        ''' <summary>stream の offset から count バイト（足りなければ <see cref="InvalidDataException"/>）。</summary>
        Private Shared Function ReadAt(stream As Stream, offset As Long, count As Integer, entryName As String) As Byte()
            Dim result(count - 1) As Byte
            stream.Position = offset
            Dim total As Integer = 0
            While total < count
                Dim read As Integer = stream.Read(result, total, count - total)
                If read <= 0 Then Throw New InvalidDataException("zip の項目が途中で切れています: " & entryName)
                total += read
            End While
            Return result
        End Function

        Private Shared Function Slice(source As Byte(), offset As Integer, count As Integer) As Byte()
            Dim result(count - 1) As Byte
            Array.Copy(source, offset, result, 0, count)
            Return result
        End Function

        ''' <summary>拡張（id・長さ・中身の並び）に id のものがあるか。</summary>
        Private Shared Function HasExtra(extra As Byte(), id As Integer) As Boolean
            Dim position As Integer = 0
            While position + 4 <= extra.Length
                If ZipCatalog.UInt16At(extra, position) = id Then Return True
                position += 4 + ZipCatalog.UInt16At(extra, position + 2)
            End While
            Return False
        End Function

        ''' <summary>拡張から id のものを外した並び（ほかはバイト列のまま。後ろの半端なバイトも残す）。</summary>
        Private Shared Function RemoveExtra(extra As Byte(), id As Integer) As Byte()
            Dim kept As New List(Of Byte)(extra.Length)
            Dim position As Integer = 0
            While position + 4 <= extra.Length
                Dim length As Integer = Math.Min(4 + ZipCatalog.UInt16At(extra, position + 2), extra.Length - position)
                If ZipCatalog.UInt16At(extra, position) <> id Then kept.AddRange(Slice(extra, position, length))
                position += length
            End While
            If position < extra.Length Then kept.AddRange(Slice(extra, position, extra.Length - position))
            Return kept.ToArray()
        End Function

        Private Shared Sub PutUInt16(target As Byte(), offset As Integer, value As Integer)
            target(offset) = CByte(value And &HFF)
            target(offset + 1) = CByte((value >> 8) And &HFF)
        End Sub

        Private Shared Sub PutUInt32(target As Byte(), offset As Integer, value As UInteger)
            target(offset) = CByte(value And &HFFUI)
            target(offset + 1) = CByte((value >> 8) And &HFFUI)
            target(offset + 2) = CByte((value >> 16) And &HFFUI)
            target(offset + 3) = CByte((value >> 24) And &HFFUI)
        End Sub

        ''' <summary>書き直す項目 1 つ（元の項目か、足す項目）と、書いた値（中央ディレクトリと確かめに使う）。</summary>
        Private NotInheritable Class RewriteItem

            Public Sub New(original As ZipEntryInfo, innerPath As String, isDirectory As Boolean, sourcePath As String)
                Me.Original = original
                Me.InnerPath = innerPath
                Me.IsDirectory = isDirectory
                Me.SourcePath = sourcePath
            End Sub

            ''' <summary>元の項目（足す項目は Nothing）。</summary>
            Public ReadOnly Property Original As ZipEntryInfo

            ''' <summary>中のパス（そろえた形。末尾の <c>/</c> なし）。</summary>
            Public Property InnerPath As String

            Public ReadOnly Property IsDirectory As Boolean

            ''' <summary>足すファイル（空のファイル・フォルダ・元の項目は Nothing）。</summary>
            Public ReadOnly Property SourcePath As String

            ''' <summary>元の項目の中身の変換（<see cref="WriteCopy"/>。変換しない項目は Nothing）。</summary>
            Public Property Transform As Action(Of Stream, Stream)

            ''' <summary>名前を変えたか（元の項目）。</summary>
            Public Property Renamed As Boolean

            ''' <summary>書く名前（フォルダは末尾に <c>/</c>）。</summary>
            Public ReadOnly Property EntryName As String
                Get
                    Return If(IsDirectory, InnerPath & "/", InnerPath)
                End Get
            End Property

            Public Property NameBytes As Byte()
            Public Property LocalNameBytes As Byte()
            Public Property LocalOffset As Long
            Public Property Flags As Integer
            Public Property Method As Integer
            Public Property VersionNeeded As Integer
            Public Property DosTime As Integer
            Public Property DosDate As Integer
            Public Property Crc As UInteger
            Public Property CompressedSize As Long
            Public Property UncompressedSize As Long

        End Class

        ''' <summary>書き直す項目の並びと、パスの引き（ファイル・フォルダ。大文字小文字は区別しない。名前の変更・削除の後に作り直す）。</summary>
        Private NotInheritable Class ItemSet

            Private _files As HashSet(Of String)
            Private _folders As HashSet(Of String)

            Public ReadOnly Property Items As New List(Of RewriteItem)()

            Public Sub Add(item As RewriteItem)
                Items.Add(item)
                If _files IsNot Nothing Then Index(item)
            End Sub

            Public Sub Invalidate()
                _files = Nothing
                _folders = Nothing
            End Sub

            ''' <summary>そのパスのファイルがあるか。</summary>
            Public Function IsFile(innerPath As String) As Boolean
                EnsureIndex()
                Return _files.Contains(innerPath)
            End Function

            ''' <summary>そのパスのフォルダ（フォルダの項目か、配下に項目のあるフォルダ）があるか。</summary>
            Public Function IsFolder(innerPath As String) As Boolean
                EnsureIndex()
                Return _folders.Contains(innerPath)
            End Function

            ''' <summary>そのパスと配下の項目。</summary>
            Public Function Under(innerPath As String) As List(Of RewriteItem)
                Return Items.Where(Function(item) IsUnder(item.InnerPath, innerPath)).ToList()
            End Function

            ''' <summary>そのパスと配下の項目を外し、外した数を返す。</summary>
            Public Function RemoveUnder(innerPath As String) As Integer
                Dim removed As Integer = Items.RemoveAll(Function(item) IsUnder(item.InnerPath, innerPath))
                If removed > 0 Then Invalidate()
                Return removed
            End Function

            ''' <summary>そのパスのファイルの項目（Windows のパスとして同じになるものすべて）を外す。</summary>
            Public Sub RemoveFiles(innerPath As String)
                If Not IsFile(innerPath) Then Return
                Items.RemoveAll(Function(item) Not item.IsDirectory AndAlso String.Equals(item.InnerPath, innerPath, StringComparison.OrdinalIgnoreCase))
                Invalidate()
            End Sub

            Private Shared Function IsUnder(itemPath As String, innerPath As String) As Boolean
                Return String.Equals(itemPath, innerPath, StringComparison.OrdinalIgnoreCase) OrElse
                       (itemPath.Length > innerPath.Length AndAlso itemPath(innerPath.Length) = "/"c AndAlso itemPath.StartsWith(innerPath, StringComparison.OrdinalIgnoreCase))
            End Function

            Private Sub EnsureIndex()
                If _files IsNot Nothing Then Return
                _files = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                _folders = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                For Each item As RewriteItem In Items
                    Index(item)
                Next
            End Sub

            ''' <summary>item のパスと、その上のフォルダを引きに入れる（上のフォルダがすでにあれば、その上も入っている）。</summary>
            Private Sub Index(item As RewriteItem)
                Dim itemPath As String = item.InnerPath
                If itemPath.Length = 0 Then Return
                If item.IsDirectory Then
                    _folders.Add(itemPath)
                Else
                    _files.Add(itemPath)
                End If
                Dim slash As Integer = itemPath.LastIndexOf("/"c)
                While slash > 0
                    If Not _folders.Add(itemPath.Substring(0, slash)) Then Exit While
                    slash = itemPath.LastIndexOf("/"c, slash - 1)
                End While
            End Sub

        End Class

        ''' <summary>
        ''' 変換が書く側のストリーム（<see cref="WriteTransformed"/>）: 書いたバイト列の CRC-32 と長さを数えて、内側（Deflate）へ渡す。zip64 なしで書ける大きさを
        ''' 超えたら <see cref="ZipRewriteException"/>、取り消されたら <see cref="OperationCanceledException"/>。内側は閉じない。
        ''' </summary>
        Private NotInheritable Class CheckedWriteStream
            Inherits Stream

            Private ReadOnly _inner As Stream
            Private ReadOnly _entryName As String
            Private ReadOnly _token As CancellationToken
            Private ReadOnly _crc As New Crc32()
            Private _length As Long

            Public Sub New(inner As Stream, entryName As String, token As CancellationToken)
                _inner = inner
                _entryName = entryName
                _token = token
            End Sub

            ''' <summary>書いたバイト列の CRC-32。</summary>
            Public ReadOnly Property Crc As UInteger
                Get
                    Return _crc.Value
                End Get
            End Property

            Public Overrides ReadOnly Property CanRead As Boolean
                Get
                    Return False
                End Get
            End Property

            Public Overrides ReadOnly Property CanSeek As Boolean
                Get
                    Return False
                End Get
            End Property

            Public Overrides ReadOnly Property CanWrite As Boolean
                Get
                    Return True
                End Get
            End Property

            ''' <summary>書いたバイト数。</summary>
            Public Overrides ReadOnly Property Length As Long
                Get
                    Return _length
                End Get
            End Property

            Public Overrides Property Position As Long
                Get
                    Return _length
                End Get
                Set(value As Long)
                    Throw New NotSupportedException()
                End Set
            End Property

            Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
                _token.ThrowIfCancellationRequested()
                _crc.Append(buffer, offset, count)
                _length += count
                If _length > MaxSize Then Throw New ZipRewriteException(ZipRewriteProblem.NeedsZip64, _entryName)
                _inner.Write(buffer, offset, count)
            End Sub

            Public Overrides Sub Flush()
                ' Deflate は閉じるときに書き切る（ここでは何もしない）
            End Sub

            Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
                Throw New NotSupportedException()
            End Function

            Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
                Throw New NotSupportedException()
            End Function

            Public Overrides Sub SetLength(value As Long)
                Throw New NotSupportedException()
            End Sub

        End Class

        ''' <summary>変換に渡す読む側のストリーム（<see cref="WriteTransformed"/>）: 読むのは内側へ渡し、閉じても内側は閉じない。</summary>
        Private NotInheritable Class KeepOpenReadStream
            Inherits Stream

            Private ReadOnly _inner As Stream

            Public Sub New(inner As Stream)
                _inner = inner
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
                Return _inner.Read(buffer, offset, count)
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

        ''' <summary>進み具合を、間を空けて知らせる。</summary>
        Private NotInheritable Class Reporter

            Private ReadOnly _progress As IProgress(Of ZipProgress)
            Private ReadOnly _total As Long
            Private ReadOnly _watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Private _last As Long = -ReportIntervalMilliseconds
            Private _done As Long
            Private _itemName As String

            Public Sub New(progress As IProgress(Of ZipProgress), total As Long)
                _progress = progress
                _total = total
            End Sub

            Public Sub Report(itemName As String, delta As Long)
                _done = Math.Min(_total, _done + delta)
                _itemName = itemName
                If _progress Is Nothing Then Return
                Dim now As Long = _watch.ElapsedMilliseconds
                If now - _last < ReportIntervalMilliseconds Then Return
                _last = now
                _progress.Report(New ZipProgress(itemName, _done, _total))
            End Sub

            ''' <summary>項目を書き終えた（間引かずに、全体を終えた進み具合を知らせる。置き換えに入る前に、窓が途中の割合のまま残らないように）。</summary>
            Public Sub Finish()
                _done = _total
                If _progress IsNot Nothing Then _progress.Report(New ZipProgress(_itemName, _total, _total))
            End Sub

        End Class

    End Class

End Namespace
