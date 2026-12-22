Imports System.Globalization
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Archives

    ''' <summary>
    ''' zip の中の項目を取り出したものの置き場（02 §5.6。04 §11・§15。M4-107。本体は <c>temp\run-&lt;起動ごとの乱数&gt;\zip</c>）。zip ごとのフォルダの名前は、
    ''' zip のフルパス（小文字にしたもの）と大きさ・更新日時の SHA-256 の先頭 16 文字（zip が変わると別のフォルダになる）。フォルダの下に中のフォルダの形を写し、
    ''' 元の zip の記録（zip のパス・大きさ・更新日時）は、フォルダの隣の <c>&lt;16 文字&gt;.txt</c> に置く（フォルダの中に置くと、zip の中の同じ名前の項目と
    ''' ぶつかる）。置き場のファイルは、使う前に大きさと更新日時が取り出したときのまま（目録の展開後の大きさと日時）かを確かめ、違えば取り出し直す（中身までは
    ''' 比べない）。同じ置き場のファイルの取り出しは、ファイルごとに待ち合わせる。zip の書き直しとの待ち合わせ（<see cref="ZipLocks"/>）は呼び出し側が取る。
    ''' ファイルに触れるので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class ZipCache

        ''' <summary>zip ごとのフォルダの隣に置く、元の zip の記録の拡張子（<c>&lt;16 文字&gt;.txt</c>）。</summary>
        Public Const SourceExtension As String = ".txt"
        ''' <summary>zip ごとのフォルダの名前の長さ。</summary>
        Public Const FolderNameLength As Integer = 16
        ''' <summary>置き場のファイルの更新日時を、取り出したときと同じとみなす差（FAT の 2 秒刻み）。</summary>
        Private Shared ReadOnly TimeTolerance As TimeSpan = TimeSpan.FromSeconds(2)

        Private ReadOnly _afterExtract As Action(Of String, String)
        Private ReadOnly _locksGate As New Object()
        Private ReadOnly _fileLocks As New Dictionary(Of String, FileLock)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _sourceGate As New Object()

        ''' <summary>
        ''' root を置き場にする（なければ、初めて取り出すときに作る）。afterExtract は、取り出したファイルに印を付ける口（zip のパス、取り出したファイルのパス）。
        ''' 本体は「インターネットから来た」印を写す（04 §15）。印を付けた後に、更新日時を zip の中のものに戻す。
        ''' </summary>
        Public Sub New(root As String, Optional afterExtract As Action(Of String, String) = Nothing)
            If String.IsNullOrEmpty(root) Then Throw New ArgumentException("置き場が空です。", NameOf(root))
            Me.Root = root.TrimEnd("\"c)
            _afterExtract = afterExtract
        End Sub

        ''' <summary>置き場（末尾の区切りなし）。</summary>
        Public ReadOnly Property Root As String

        ''' <summary>zip ごとのフォルダの名前（zip のフルパス〔小文字〕・大きさ・更新日時の SHA-256 の先頭 16 文字）。</summary>
        Public Shared Function FolderNameOf(zipPath As String, length As Long, lastWriteTimeUtc As DateTime) As String
            If String.IsNullOrEmpty(zipPath) Then Throw New ArgumentException("zip のパスが空です。", NameOf(zipPath))
            Dim key As String = zipPath.TrimEnd("\"c).ToLowerInvariant() & "|" & length.ToString(CultureInfo.InvariantCulture) & "|" &
                                lastWriteTimeUtc.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture)
            Using sha As SHA256 = SHA256.Create()
                Dim hash As Byte() = sha.ComputeHash(Encoding.UTF8.GetBytes(key))
                Return String.Concat(hash.Take(FolderNameLength \ 2).Select(Function(b) b.ToString("x2", CultureInfo.InvariantCulture)))
            End Using
        End Function

        ''' <summary>zip ごとのフォルダ。</summary>
        Public Function FolderOf(zipPath As String, length As Long, lastWriteTimeUtc As DateTime) As String
            Return Path.Combine(Root, FolderNameOf(zipPath, length, lastWriteTimeUtc))
        End Function

        ''' <summary>zip ごとのフォルダ folder の、元の zip の記録のパス（フォルダの隣の <c>&lt;16 文字&gt;.txt</c>）。</summary>
        Public Shared Function SourcePathOf(folder As String) As String
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            Return folder.TrimEnd("\"c) & SourceExtension
        End Function

        ''' <summary>
        ''' zip（zipPath。大きさ zipLength・更新日時 zipLastWriteTimeUtc は、目録を読んだときのもの）の entry を取り出したファイルのパス。置き場のファイルが取り出した
        ''' ときのままなら、取り出さずに返す。取り出さない項目は <see cref="ZipExtractException"/>、中身が目録と合わない・壊れているときは
        ''' <see cref="InvalidDataException"/>（目録を読んだ後に zip が変わったときも）。取り消したら <see cref="OperationCanceledException"/>。written は、
        ''' 取り出すときに書いたバイト数を受ける（進み具合。取り出さないときは呼ばない）。markReadOnly なら、返すファイルに読み取り専用を付ける（既定のアプリへ
        ''' 渡す写しを、上書き保存で黙って失わせないため。B-ZP-02）。取り出し直すときに、置き場のファイルが取り出したときと違っていれば（開いたアプリで変えられた）、
        ''' 上書きせず、隣に別の名前で残す（<see cref="KeepModifiedCopy"/>）。
        ''' </summary>
        Public Function GetFile(zipPath As String, zipLength As Long, zipLastWriteTimeUtc As DateTime, entry As ZipEntryInfo, token As CancellationToken,
                                Optional written As Action(Of Long) = Nothing, Optional markReadOnly As Boolean = False) As String
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            If entry.IsDirectory Then Throw New ArgumentException("フォルダの項目は取り出せません: " & entry.Name, NameOf(entry))
            Dim problem As ZipExtractProblem = ZipExtractor.CheckEntry(entry)
            If problem <> ZipExtractProblem.None Then Throw New ZipExtractException(problem, entry.Name)
            Dim folder As String = FolderOf(zipPath, zipLength, zipLastWriteTimeUtc)
            Dim target As String = Path.Combine(folder, entry.InnerPath.Replace("/"c, "\"c))
            Dim fileLock As FileLock = EnterFile(target)
            Try
                fileLock.Semaphore.Wait(token)
                Try
                    If IsCurrent(target, entry) Then
                        If markReadOnly Then AddReadOnlyAttribute(target)
                        Return target
                    End If
                    token.ThrowIfCancellationRequested()
                    KeepModifiedCopy(target)
                    WriteSource(folder, zipPath, zipLength, zipLastWriteTimeUtc)
                    ZipExtractor.Extract(zipPath, entry, target, token, written)
                    If _afterExtract IsNot Nothing Then
                        Dim marked As Boolean = False
                        Try
                            _afterExtract(zipPath, target)
                            ' 印（代替データストリーム）を書くと更新日時が変わるので、zip の中のものに戻す（次に使うときの確かめのため）
                            File.SetLastWriteTimeUtc(LongPath.ToExtended(target), entry.LastWriteTime.ToUniversalTime())
                            marked = True
                        Finally
                            ' 印を付けられなかったファイルは消す（残すと、次は取り出し済みとして、印のないまま使われる）
                            If Not marked Then DeleteQuietly(target)
                        End Try
                    End If
                    If markReadOnly Then AddReadOnlyAttribute(target)
                    Return target
                Finally
                    fileLock.Semaphore.Release()
                End Try
            Finally
                LeaveFile(target, fileLock)
            End Try
        End Function

        ''' <summary>
        ''' 置き場のパス（取り出したファイル・フォルダ）から、zip の中のパス（<c>C:\work\a.zip\docs\a.md</c>）を引く（置き場の外・zip ごとのフォルダそのもの・
        ''' 記録・記録がない・読めないなら Nothing。大文字小文字は区別しない）。記録を読むので、UI スレッドから呼ばない。
        ''' </summary>
        Public Function TryGetArchivePath(extractedPath As String) As String
            If String.IsNullOrEmpty(extractedPath) Then Return Nothing
            Dim normal As String = LongPath.ToNormal(extractedPath).Replace("/"c, "\"c)
            Dim prefix As String = Root & "\"
            If Not normal.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Return Nothing
            Dim rest As String = normal.Substring(prefix.Length)
            Dim slash As Integer = rest.IndexOf("\"c)
            If slash <> FolderNameLength Then Return Nothing
            Dim inner As String = rest.Substring(slash + 1).Trim("\"c)
            If inner.Length = 0 Then Return Nothing
            If inner.Split("\"c).Any(Function(segment) segment.Length = 0 OrElse segment = "." OrElse segment = "..") Then Return Nothing
            Dim zipPath As String = ReadSource(Path.Combine(Root, rest.Substring(0, slash)))
            If zipPath Is Nothing Then Return Nothing
            Return ArchivePath.Combine(zipPath, inner)
        End Function

        ''' <summary>target に読み取り専用の属性を足す（ほかの属性は変えない）。</summary>
        Private Shared Sub AddReadOnlyAttribute(target As String)
            Dim extended As String = LongPath.ToExtended(target)
            Dim attributes As FileAttributes = File.GetAttributes(extended)
            If (attributes And FileAttributes.ReadOnly) = 0 Then File.SetAttributes(extended, attributes Or FileAttributes.ReadOnly)
        End Sub

        ''' <summary>
        ''' 置き場に target がすでにあるとき（取り出したときのままではない = 開いたアプリなどで変えられた）、上書きせずに、同じフォルダの別の名前
        ''' （<c>名前 (変更された写し).拡張子</c>。重なれば「 (2)」…）へ移す。移せなければ <see cref="IOException"/>（使われているなど）。
        ''' </summary>
        Private Shared Sub KeepModifiedCopy(target As String)
            Dim extended As String = LongPath.ToExtended(target)
            If Not File.Exists(extended) Then Return
            Dim folder As String = Path.GetDirectoryName(target)
            Dim stem As String = Path.GetFileNameWithoutExtension(target)
            Dim extension As String = Path.GetExtension(target)
            Dim kept As String = Nothing
            For number As Integer = 1 To 1000
                Dim suffix As String = If(number = 1, "", " (" & number.ToString(CultureInfo.InvariantCulture) & ")")
                Dim candidate As String = Path.Combine(folder, stem & " (変更された写し)" & suffix & extension)
                If Not File.Exists(LongPath.ToExtended(candidate)) Then
                    kept = candidate
                    Exit For
                End If
            Next
            If kept Is Nothing Then Throw New IOException("変更された写しを残す名前が決まりません: " & target)
            ' 読み取り専用のままだと、利用者が消せない・開いたアプリが保存できないので外す
            Dim attributes As FileAttributes = File.GetAttributes(extended)
            If (attributes And FileAttributes.ReadOnly) <> 0 Then File.SetAttributes(extended, attributes And Not FileAttributes.ReadOnly)
            File.Move(extended, LongPath.ToExtended(kept))
        End Sub

        ''' <summary>target が、entry を取り出したときのまま（大きさと更新日時が同じ）か。</summary>
        Private Shared Function IsCurrent(target As String, entry As ZipEntryInfo) As Boolean
            Dim info As New FileInfo(LongPath.ToExtended(target))
            If Not info.Exists OrElse info.Length <> entry.UncompressedSize Then Return False
            Return (info.LastWriteTimeUtc - entry.LastWriteTime.ToUniversalTime()).Duration() < TimeTolerance
        End Function

        ''' <summary>
        ''' zip ごとのフォルダの隣に記録を置く（あれば書かない）。1 行目が zip のパス、2 行目が大きさ、3 行目が更新日時（UTC の Ticks）。フォルダもここで作る。
        ''' </summary>
        Private Sub WriteSource(folder As String, zipPath As String, length As Long, lastWriteTimeUtc As DateTime)
            Dim sourcePath As String = LongPath.ToExtended(SourcePathOf(folder))
            SyncLock _sourceGate
                Directory.CreateDirectory(LongPath.ToExtended(folder))
                If File.Exists(sourcePath) Then Return
                Dim text As String = zipPath & vbCrLf & length.ToString(CultureInfo.InvariantCulture) & vbCrLf &
                                     lastWriteTimeUtc.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) & vbCrLf
                File.WriteAllText(sourcePath, text, New UTF8Encoding(False))
            End SyncLock
        End Sub

        ''' <summary>zip ごとのフォルダの記録の zip のパス（ない・読めない・形が違うなら Nothing）。</summary>
        Private Shared Function ReadSource(folder As String) As String
            Try
                Dim lines As String() = File.ReadAllLines(LongPath.ToExtended(SourcePathOf(folder)), Encoding.UTF8)
                If lines.Length = 0 OrElse String.IsNullOrWhiteSpace(lines(0)) Then Return Nothing
                Return lines(0).Trim()
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
                Return Nothing
            End Try
        End Function

        ''' <summary>ファイルを消す（消せなくても、元の例外を隠さない）。</summary>
        Private Shared Sub DeleteQuietly(path As String)
            Try
                File.Delete(LongPath.ToExtended(path))
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 使われているなど（起動ごとの一時フォルダなので、次の起動で消える）
            End Try
        End Sub

        Private Function EnterFile(target As String) As FileLock
            SyncLock _locksGate
                Dim fileLock As FileLock = Nothing
                If Not _fileLocks.TryGetValue(target, fileLock) Then
                    fileLock = New FileLock()
                    _fileLocks.Add(target, fileLock)
                End If
                fileLock.Users += 1
                Return fileLock
            End SyncLock
        End Function

        Private Sub LeaveFile(target As String, fileLock As FileLock)
            SyncLock _locksGate
                fileLock.Users -= 1
                If fileLock.Users = 0 Then
                    _fileLocks.Remove(target)
                    fileLock.Semaphore.Dispose()
                End If
            End SyncLock
        End Sub

        ''' <summary>待ち合わせているファイルの数（使い終えたものは忘れる。テスト用）。</summary>
        Friend ReadOnly Property LockCount As Integer
            Get
                SyncLock _locksGate
                    Return _fileLocks.Count
                End SyncLock
            End Get
        End Property

        ''' <summary>1 つの置き場のファイルの待ち合わせ（Users は _locksGate の中で読み書きする）。</summary>
        Private NotInheritable Class FileLock
            Public ReadOnly Property Semaphore As New SemaphoreSlim(1, 1)
            Public Property Users As Integer
        End Class

    End Class

End Namespace
