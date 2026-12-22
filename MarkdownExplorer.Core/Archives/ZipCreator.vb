Imports System.IO
Imports System.IO.Compression
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Archives

    ''' <summary>zip に入れる項目 1 つ（<see cref="ZipCreator.Plan"/> が列挙したもの）。</summary>
    Public NotInheritable Class ZipSourceItem

        Friend Sub New(sourcePath As String, entryName As String, isDirectory As Boolean, size As Long, lastWriteTimeUtc As DateTime, isCloudOnly As Boolean)
            Me.SourcePath = sourcePath
            Me.EntryName = entryName
            Me.IsDirectory = isDirectory
            Me.Size = size
            Me.LastWriteTimeUtc = lastWriteTimeUtc
            Me.IsCloudOnly = isCloudOnly
        End Sub

        ''' <summary>元の項目のパス（ふだんの形）。</summary>
        Public ReadOnly Property SourcePath As String

        ''' <summary>zip の中の名前（区切りは <c>/</c>。フォルダは末尾に <c>/</c>）。</summary>
        Public ReadOnly Property EntryName As String

        Public ReadOnly Property IsDirectory As Boolean

        ''' <summary>列挙したときの大きさ（バイト。フォルダは 0）。</summary>
        Public ReadOnly Property Size As Long

        Public ReadOnly Property LastWriteTimeUtc As DateTime

        ''' <summary>クラウドのみのファイルか（読むとダウンロードされる。04 §9）。</summary>
        Public ReadOnly Property IsCloudOnly As Boolean

    End Class

    ''' <summary>zip に入れる項目の一覧（<see cref="ZipCreator.Plan"/>。フォルダは配下より先、選んだ項目の順）。</summary>
    Public NotInheritable Class ZipCreationPlan

        Friend Sub New(items As List(Of ZipSourceItem))
            Me.Items = items.AsReadOnly()
            For Each item As ZipSourceItem In items
                If item.IsDirectory Then Continue For
                FileCount += 1
                TotalBytes += item.Size
                If item.IsCloudOnly Then CloudOnlyCount += 1
            Next
        End Sub

        Public ReadOnly Property Items As IReadOnlyList(Of ZipSourceItem)

        ''' <summary>ファイルの数（フォルダは数えない）。</summary>
        Public ReadOnly Property FileCount As Integer

        ''' <summary>ファイルの大きさの合計（バイト）。</summary>
        Public ReadOnly Property TotalBytes As Long

        ''' <summary>クラウドのみのファイルの数（02 §5.6 の確かめに使う）。</summary>
        Public ReadOnly Property CloudOnlyCount As Integer

    End Class

    ''' <summary>zip の処理の進み具合（圧縮・展開・取り出し・書き直しで共通。進み具合の窓に出す。03 §1.4）。</summary>
    Public NotInheritable Class ZipProgress

        Public Sub New(itemName As String, doneBytes As Long, totalBytes As Long)
            Me.ItemName = itemName
            Me.DoneBytes = doneBytes
            Me.TotalBytes = totalBytes
        End Sub

        ''' <summary>今の項目（zip の中の名前。区切りは <c>/</c>）。</summary>
        Public ReadOnly Property ItemName As String

        ''' <summary>済んだバイト数（数えている間は、数えた大きさ）。</summary>
        Public ReadOnly Property DoneBytes As Long

        ''' <summary>全体のバイト数（数え終える前は -1）。</summary>
        Public ReadOnly Property TotalBytes As Long

    End Class

    ''' <summary>zip に入れる項目を読めなかった（どの項目かを <see cref="SourcePath"/> に持つ。わけは <see cref="Exception.InnerException"/>）。</summary>
    Public NotInheritable Class ZipSourceException
        Inherits IOException

        Public Sub New(sourcePath As String, innerException As Exception)
            MyBase.New(If(innerException Is Nothing, "項目を読めませんでした。", innerException.Message), innerException)
            Me.SourcePath = sourcePath
        End Sub

        ''' <summary>読めなかった項目のパス。</summary>
        Public ReadOnly Property SourcePath As String

    End Class

    ''' <summary>
    ''' 選んだ項目を 1 つの zip にまとめる（「ZIP ファイルに圧縮する」。02 §5.6。04 §15。07 §1 の 345。M4-105）。列挙（<see cref="Plan"/>）と書き込み
    ''' （<see cref="Create"/>）に分ける（その間にクラウドのみのファイルを確かめる）。どちらも UI スレッドの外で呼ぶ。
    ''' </summary>
    Public NotInheritable Class ZipCreator

        Private Const BufferSize As Integer = 81920

        ''' <summary>一時ファイルの名前に使う、zip の名前の先頭の文字数（04 §15）。</summary>
        Private Const NameHeadLength As Integer = 40

        ''' <summary>進み具合を知らせる間隔（ミリ秒。UI スレッドに送りすぎない）。</summary>
        Private Const ReportIntervalMilliseconds As Long = 100

        ''' <summary>名前を押さえ直す回数（決めた名前の項目が、押さえる前にほかでできたとき）。</summary>
        Private Const ReserveAttempts As Integer = 5

        ''' <summary>DOS の日時で表せる範囲（zip の更新日時。02 §5.6）。</summary>
        Private Shared ReadOnly MinDosTime As New DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)
        Private Shared ReadOnly MaxDosTime As New DateTime(2107, 12, 31, 23, 59, 58, DateTimeKind.Unspecified)

        Private ReadOnly _log As ILog
        Private ReadOnly _replace As Action(Of String, String)

        ''' <param name="log">片付けられなかった一時ファイルなどを記録する。</param>
        Public Sub New(log As ILog)
            Me.New(log, Sub(source, destination) File.Replace(source, destination, Nothing, True))
        End Sub

        ''' <summary>テスト用: 置き換え（一時ファイル → zip。<c>\\?\</c> の付いたパス）を差し替える。</summary>
        Friend Sub New(log As ILog, replace As Action(Of String, String))
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            If replace Is Nothing Then Throw New ArgumentNullException(NameOf(replace))
            _log = log
            _replace = replace
        End Sub

        ''' <summary>
        ''' 項目 1 つを圧縮するときの zip の名前（ファイルは最後の拡張子を除く。<c>a.txt</c> → <c>a.zip</c>、フォルダ <c>docs</c> → <c>docs.zip</c>。名前の編集の
        ''' 初めの選択と同じ決め方。02 §5.6）。
        ''' </summary>
        Public Shared Function ZipNameFor(name As String, isFolder As Boolean) As String
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            Return name.Substring(0, FileNameRules.StemLength(name, isFolder)) & ArchivePath.ZipExtension
        End Function

        ''' <summary>
        ''' sources（同じフォルダの項目。ふだんの形のパス）と、フォルダの配下のすべて（隠し・システムも、空のフォルダも）を列挙する。ジャンクション・シンボリック
        ''' リンクのフォルダの中には降りない（空のフォルダとして入れる。02 §5.6）。中身は読まない。数えている間の進み具合は、全体を -1 にして知らせる。
        ''' </summary>
        ''' <exception cref="ZipSourceException">項目を読めない・フォルダを列挙できない。</exception>
        ''' <exception cref="OperationCanceledException">取り消された。</exception>
        Public Shared Function Plan(sources As IEnumerable(Of String), reader As IFileEntryReader, enumerator As IDirectoryEnumerator,
                                    progress As IProgress(Of ZipProgress), cancellationToken As CancellationToken) As ZipCreationPlan
            If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
            If reader Is Nothing Then Throw New ArgumentNullException(NameOf(reader))
            If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
            Dim items As New List(Of ZipSourceItem)()
            Dim reporter As New ProgressReporter(progress)
            Dim counted As Long = 0
            For Each source As String In sources
                cancellationToken.ThrowIfCancellationRequested()
                Dim name As String = FolderPath.GetName(source)
                If String.IsNullOrEmpty(name) Then Throw New ArgumentException("ドライブの直下・共有は zip に入れられません: " & source, NameOf(sources))
                Dim entry As FileEntry
                Try
                    entry = reader.GetEntry(source)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    Throw New ZipSourceException(source, ex)
                End Try
                If Not entry.IsDirectory Then
                    items.Add(New ZipSourceItem(source, name, False, entry.Size, entry.LastWriteTimeUtc, entry.IsCloudOnly))
                    counted += entry.Size
                    reporter.Report(name, counted, -1)
                    Continue For
                End If
                items.Add(New ZipSourceItem(source, name & "/", True, 0, entry.LastWriteTimeUtc, False))
                If entry.IsReparsePoint Then Continue For
                AddFolderContents(items, source, name & "/", enumerator, reporter, counted, cancellationToken)
            Next
            Return New ZipCreationPlan(items)
        End Function

        ''' <summary>フォルダの配下を、フォルダを配下より先にして加える（深いフォルダでもスタックを使い切らないように、自前の積み上げで辿る）。</summary>
        Private Shared Sub AddFolderContents(items As List(Of ZipSourceItem), folder As String, prefix As String, enumerator As IDirectoryEnumerator,
                                             reporter As ProgressReporter, ByRef counted As Long, cancellationToken As CancellationToken)
            Dim pending As New Stack(Of Tuple(Of String, String))()
            pending.Push(Tuple.Create(folder, prefix))
            Do While pending.Count > 0
                Dim current As Tuple(Of String, String) = pending.Pop()
                Dim children As List(Of FileEntry)
                Try
                    children = enumerator.Enumerate(current.Item1, cancellationToken).ToList()
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    Throw New ZipSourceException(current.Item1, ex)
                End Try
                ' 下のフォルダは、ここに並んだ順に辿る（積み上げは後に積んだものから出るので、逆の順に積む）
                Dim subfolders As New List(Of Tuple(Of String, String))()
                For Each child As FileEntry In children
                    cancellationToken.ThrowIfCancellationRequested()
                    Dim path As String = IO.Path.Combine(current.Item1, child.Name)
                    Dim name As String = current.Item2 & child.Name
                    If child.IsDirectory Then
                        items.Add(New ZipSourceItem(path, name & "/", True, 0, child.LastWriteTimeUtc, False))
                        If Not child.IsReparsePoint Then subfolders.Add(Tuple.Create(path, name & "/"))
                    Else
                        items.Add(New ZipSourceItem(path, name, False, child.Size, child.LastWriteTimeUtc, child.IsCloudOnly))
                        counted += child.Size
                    End If
                    reporter.Report(name, counted, -1)
                Next
                For index As Integer = subfolders.Count - 1 To 0 Step -1
                    pending.Push(subfolders(index))
                Next
            Loop
        End Sub

        ''' <summary>
        ''' plan の項目を、folder の fileName（使われていれば「 (2)」…を付けた名前。02 §5.6）の zip に書き、作った zip のパスを返す。最後の名前を空のファイルで
        ''' 押さえてから、同じフォルダの隠しの一時ファイル（<c>.&lt;zip の名前の先頭 40 文字&gt;.&lt;乱数&gt;.tmp</c>）に書き、書き終えたら置き換える（置き換えられ
        ''' なければ、押さえたファイルが空なら消してから移す）。置き換えた後に隠し属性を外す。取り消し・失敗では、一時ファイルと押さえたファイルを消して
        ''' 例外を投げ直す。同じ zip の名前の古い一時ファイル（落ちたときなど）は、書く前に消す。
        ''' </summary>
        ''' <exception cref="ZipSourceException">項目を読めない。</exception>
        ''' <exception cref="IOException">書けない・空きがない・名前を決められない。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない。</exception>
        ''' <exception cref="OperationCanceledException">取り消された。</exception>
        Public Function Create(plan As ZipCreationPlan, folder As String, fileName As String, progress As IProgress(Of ZipProgress),
                               cancellationToken As CancellationToken) As String
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            If String.IsNullOrEmpty(fileName) Then Throw New ArgumentException("名前が空です。", NameOf(fileName))
            cancellationToken.ThrowIfCancellationRequested()
            Dim zipPath As String = Reserve(folder, fileName)
            Dim zipName As String = IO.Path.GetFileName(zipPath)
            Dim temporary As String = Nothing
            Dim installed As Boolean = False
            Try
                DeleteStaleTemporaries(folder, zipName)
                DeleteAbandonedFiles(folder)
                temporary = IO.Path.Combine(folder, TemporaryName(zipName))
                ' 書き終えるまで開いたままにする（同じ先頭 40 文字の別の zip を作る処理が、古い一時ファイルとして消さないように）
                Using stream As New FileStream(LongPath.ToExtended(temporary), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize)
                    File.SetAttributes(LongPath.ToExtended(temporary), FileAttributes.Hidden)
                    Write(plan, stream, temporary, zipPath, progress, cancellationToken)
                End Using
                ' 書き終えた後の取り消しも受ける（置き換えの前まで）
                cancellationToken.ThrowIfCancellationRequested()
                Install(temporary, zipPath)
                installed = True
                Return zipPath
            Finally
                If Not installed Then
                    If temporary IsNot Nothing Then DeleteQuietly(temporary, "zip の一時ファイル")
                    DeletePlaceholder(zipPath)
                End If
            End Try
        End Function

        ''' <summary>一時ファイルの名前（<c>.&lt;zip の名前の先頭 40 文字&gt;.&lt;乱数 8 文字&gt;.tmp</c>。04 §15）。</summary>
        Friend Shared Function TemporaryName(zipName As String) As String
            Return SideFileName(zipName, ".tmp")
        End Function

        ''' <summary>zip の隣に置く隠しのファイルの名前（<c>.&lt;zip の名前の先頭 40 文字&gt;.&lt;乱数 8 文字&gt;&lt;extension&gt;</c>。一時ファイルと書き直しの退避先。04 §15）。</summary>
        Friend Shared Function SideFileName(zipName As String, extension As String) As String
            Return "." & NameHead(zipName) & "." & Guid.NewGuid().ToString("N").Substring(0, 8) & extension
        End Function

        ''' <summary>zip の名前の先頭 40 文字（サロゲートの組を割らない）。</summary>
        Friend Shared Function NameHead(zipName As String) As String
            If zipName.Length <= NameHeadLength Then Return zipName
            Dim length As Integer = NameHeadLength
            If Char.IsHighSurrogate(zipName(length - 1)) Then length -= 1
            Return zipName.Substring(0, length)
        End Function

        ''' <summary>fileName（あれば「 (2)」…を付けた名前）を、空のファイルを作って押さえ、そのパスを返す。</summary>
        Private Shared Function Reserve(folder As String, fileName As String) As String
            For attempt As Integer = 1 To ReserveAttempts
                Dim name As String = FileNameRules.UniqueFileName(fileName, Function(candidate) ItemExists(IO.Path.Combine(folder, candidate)))
                If name Is Nothing Then Exit For
                Dim path As String = IO.Path.Combine(folder, name)
                Try
                    Using placeholder As New FileStream(LongPath.ToExtended(path), FileMode.CreateNew, FileAccess.Write, FileShare.Read Or FileShare.Delete)
                    End Using
                    Return path
                Catch ex As IOException When ItemExists(path)
                    ' 確かめた後に、同じ名前の項目がほかでできた。次の名前を試す
                End Try
            Next
            Throw New IOException("zip の名前を決められませんでした（同じ名前の項目が多すぎます）。")
        End Function

        Private Shared Function ItemExists(path As String) As Boolean
            Dim extended As String = LongPath.ToExtended(path)
            Return File.Exists(extended) OrElse Directory.Exists(extended)
        End Function

        ''' <summary>
        ''' plan の項目を、一時ファイル temporary の stream に書く（作っている zip そのものと一時ファイルは入れない）。終えたら OS のバッファまで書き出す
        ''' （stream は閉じない）。
        ''' </summary>
        Private Sub Write(plan As ZipCreationPlan, stream As FileStream, temporary As String, zipPath As String, progress As IProgress(Of ZipProgress),
                          cancellationToken As CancellationToken)
            Dim reporter As New ProgressReporter(progress)
            Dim total As Long = plan.TotalBytes
            Dim done As Long = 0
            Dim buffer(BufferSize - 1) As Byte
            Dim archive As New ZipArchive(stream, ZipArchiveMode.Create, True)
            Dim completed As Boolean = False
            Try
                For Each item As ZipSourceItem In plan.Items
                    cancellationToken.ThrowIfCancellationRequested()
                    If String.Equals(item.SourcePath, zipPath, StringComparison.OrdinalIgnoreCase) OrElse
                       String.Equals(item.SourcePath, temporary, StringComparison.OrdinalIgnoreCase) Then Continue For
                    reporter.Report(item.EntryName, done, total)
                    Dim entry As ZipArchiveEntry = archive.CreateEntry(item.EntryName, CompressionLevel.Optimal)
                    entry.LastWriteTime = New DateTimeOffset(ToDosRange(item.LastWriteTimeUtc))
                    If item.IsDirectory Then Continue For
                    Using source As FileStream = OpenSource(item.SourcePath), target As Stream = entry.Open()
                        Do
                            Dim read As Integer
                            Try
                                read = source.Read(buffer, 0, buffer.Length)
                            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                                Throw New ZipSourceException(item.SourcePath, ex)
                            End Try
                            If read <= 0 Then Exit Do
                            target.Write(buffer, 0, read)
                            done += read
                            reporter.Report(item.EntryName, done, total)
                            cancellationToken.ThrowIfCancellationRequested()
                        Loop
                    End Using
                Next
                completed = True
            Finally
                If completed Then
                    ' 目録（中央ディレクトリ）を書く
                    archive.Dispose()
                Else
                    ' 取り消し・失敗では、一時ファイルは消すので、目録を書けなくても元のわけ（取り消し・読めない）を伝える
                    Try
                        archive.Dispose()
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidOperationException
                        _log.Write(LogLevel.Debug, "取り消した・失敗した zip の目録を書けなかった（一時ファイルは消す）: " & temporary, ex)
                    End Try
                End If
            End Try
            stream.Flush(True)
        End Sub

        ''' <summary>入れる項目を開く（ほかのアプリが書いている・消そうとしているファイルも読む）。</summary>
        Private Shared Function OpenSource(path As String) As FileStream
            Try
                Return New FileStream(LongPath.ToExtended(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, BufferSize, FileOptions.SequentialScan)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Throw New ZipSourceException(path, ex)
            End Try
        End Function

        ''' <summary>更新日時（UTC）を、ローカルの時刻にして DOS の日時の範囲（1980〜2107 年）に収める。</summary>
        Friend Shared Function ToDosRange(lastWriteTimeUtc As DateTime) As DateTime
            Dim local As DateTime = If(lastWriteTimeUtc = DateTime.MinValue, MinDosTime, DateTime.SpecifyKind(lastWriteTimeUtc, DateTimeKind.Utc).ToLocalTime())
            Dim wallClock As DateTime = DateTime.SpecifyKind(local, DateTimeKind.Unspecified)
            If wallClock < MinDosTime Then Return MinDosTime
            If wallClock > MaxDosTime Then Return MaxDosTime
            Return wallClock
        End Function

        ''' <summary>
        ''' 一時ファイルを zip の名前に置き換える。置き換えられなければ（置き換えに対応しない共有など）、押さえたファイルが空のまま残っていれば消してから移す。
        ''' 置き換えた・移した後に、一時ファイルの隠し属性を外す（外せなくても zip はできているので、記録するだけ）。
        ''' </summary>
        Private Sub Install(temporary As String, zipPath As String)
            Dim source As String = LongPath.ToExtended(temporary)
            Dim target As String = LongPath.ToExtended(zipPath)
            Try
                _replace(source, target)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Info, "zip を置き換えられなかったので、移す: " & zipPath, ex)
                Dim placeholder As New FileInfo(target)
                If placeholder.Exists Then
                    ' 押さえた後に、ほかで書かれた（消さない）
                    If placeholder.Length <> 0 Then Throw
                    placeholder.Delete()
                End If
                File.Move(source, target)
            End Try
            Try
                Dim attributes As FileAttributes = File.GetAttributes(target)
                If (attributes And FileAttributes.Hidden) <> 0 Then File.SetAttributes(target, attributes And Not FileAttributes.Hidden)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "作った zip の隠し属性を外せなかった: " & zipPath, ex)
            End Try
        End Sub

        ''' <summary>押さえたファイルを消す（空のときだけ。置き換えの途中で失敗して、ほかのものが入っていれば残す）。</summary>
        Private Sub DeletePlaceholder(zipPath As String)
            Try
                Dim placeholder As New FileInfo(LongPath.ToExtended(zipPath))
                If placeholder.Exists AndAlso placeholder.Length = 0 Then placeholder.Delete()
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "zip の名前を押さえたファイルを消せなかった: " & zipPath, ex)
            End Try
        End Sub

        ''' <summary>
        ''' path のファイルを消す（消せなければ記録するだけ）。属性は、消すのを妨げる読み取り専用だけを外す（隠し属性は消すのに外さなくてよい。開いたままの
        ''' ファイルは消せずに残るが、属性は変えられてしまうので、ほかは触らない）。
        ''' </summary>
        Private Sub DeleteQuietly(path As String, what As String)
            Try
                Dim extended As String = LongPath.ToExtended(path)
                If Not File.Exists(extended) Then Return
                Dim attributes As FileAttributes = File.GetAttributes(extended)
                If (attributes And FileAttributes.ReadOnly) <> 0 Then File.SetAttributes(extended, attributes And Not FileAttributes.ReadOnly)
                File.Delete(extended)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, what & "を消せなかった: " & path, ex)
            End Try
        End Sub

        ''' <summary>
        ''' 同じ zip の名前の古い一時ファイル（隠しの <c>.&lt;名前の先頭 40 文字&gt;.&lt;8 文字&gt;.tmp</c>。落ちたときなどに残ったもの）を消す。zip の名前は押さえて
        ''' あるので、ほかに同じ名前の zip を作っている処理はない（書いている途中のものは開いたままなので、消せずに残る）。
        ''' </summary>
        Private Sub DeleteStaleTemporaries(folder As String, zipName As String)
            Dim prefix As String = "." & NameHead(zipName) & "."
            Try
                For Each path As String In Directory.EnumerateFiles(LongPath.ToExtended(folder), prefix & "*.tmp")
                    Dim name As String = IO.Path.GetFileName(path)
                    If Not IsTemporaryName(name, prefix) Then Continue For
                    If (File.GetAttributes(path) And FileAttributes.Hidden) = 0 Then Continue For
                    _log.Write(LogLevel.Info, "前に残った zip の一時ファイルを消す: " & LongPath.ToNormal(path))
                    DeleteQuietly(LongPath.ToNormal(path), "前に残った zip の一時ファイル")
                Next
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "前に残った zip の一時ファイルを確かめられなかった: " & folder, ex)
            End Try
        End Sub

        ''' <summary>ほかの zip の名前の、置き去りの一時ファイルとみなすまでの古さ（書いている途中のものは、開いたままで消せない。これは、さらに念のため）。</summary>
        Friend Shared ReadOnly AbandonedAge As TimeSpan = TimeSpan.FromMinutes(5)

        ''' <summary>
        ''' folder にある、ほかの zip の名前の置き去りのファイルを片付ける（B-ZP-11）。圧縮の途中でアプリが落ちると、空の zip（名前を押さえたファイル）と隠しの一時ファイルが
        ''' 残り、同じ名前で作り直すと別の名前（「 (2)」）になるので、同じ名前の片付け（<see cref="DeleteStaleTemporaries"/>）の対象から外れる。隠しで、名前が一時ファイルの形で、
        ''' 更新から <see cref="AbandonedAge"/> たち、開かれていない（消せる）ものだけを消す。名前が 40 文字に収まる zip なら、押さえたまま空のファイルも消す。
        ''' </summary>
        Private Sub DeleteAbandonedFiles(folder As String)
            Try
                For Each path As String In Directory.EnumerateFiles(LongPath.ToExtended(folder), ".*.tmp")
                    Dim name As String = IO.Path.GetFileName(path)
                    ' 「.<名前の先頭>.<16 進 8 文字>.tmp」の形か
                    Dim stem As String = If(name.Length > 14, name.Substring(1, name.Length - 14), "")
                    If stem.Length = 0 OrElse Not IsTemporaryName(name, "." & stem & ".") Then Continue For
                    Dim info As New FileInfo(path)
                    If (info.Attributes And FileAttributes.Hidden) = 0 OrElse DateTime.UtcNow - info.LastWriteTimeUtc < AbandonedAge Then Continue For
                    Try
                        ' このアプリが作ったものだけを消す: 中身が空か、zip の先頭の印（開けないものは消さない）
                        If Not LooksLikeZipTemporary(path) Then Continue For
                        If (info.Attributes And FileAttributes.ReadOnly) <> 0 Then info.Attributes = info.Attributes And Not FileAttributes.ReadOnly
                        info.Delete()
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        Continue For ' 開かれている（書いている途中）
                    End Try
                    _log.Write(LogLevel.Info, "前に残ったほかの zip の一時ファイルを消す: " & LongPath.ToNormal(path))
                    ' 名前を押さえた空のファイルは、zip の名前（.zip で終わる。40 文字に切り詰めた名前は元の名前が分からない）のときだけ消す
                    If stem.Length < NameHeadLength AndAlso stem.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then
                        Dim placeholderPath As String = IO.Path.Combine(folder, stem)
                        Dim placeholder As New FileInfo(LongPath.ToExtended(placeholderPath))
                        If placeholder.Exists AndAlso placeholder.Length = 0 AndAlso DateTime.UtcNow - placeholder.LastWriteTimeUtc >= AbandonedAge Then
                            Try
                                placeholder.Delete()
                                _log.Write(LogLevel.Info, "前に残った空の zip（名前を押さえたまま）を消す: " & placeholderPath)
                            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                                _log.Write(LogLevel.Warning, "前に残った空の zip を消せなかった: " & placeholderPath, ex)
                            End Try
                        End If
                    End If
                Next
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "前に残ったほかの zip の一時ファイルを確かめられなかった: " & folder, ex)
            End Try
        End Sub

        ''' <summary>
        ''' path が、このアプリが書いた zip の一時ファイルに見えるか（中身が空か、先頭 4 バイトが zip の印〔ローカルヘッダー PK 03 04・空の zip の終わりの印 PK 05 06〕）。
        ''' 開けない（書いている途中など）なら例外（呼び出し側は消さない）。ほかのアプリの隠しの一時ファイルを消さないため。
        ''' </summary>
        Private Shared Function LooksLikeZipTemporary(path As String) As Boolean
            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                If stream.Length = 0 Then Return True
                Dim head(3) As Byte
                Dim total As Integer = 0
                While total < 4
                    Dim read As Integer = stream.Read(head, total, 4 - total)
                    If read <= 0 Then Return False
                    total += read
                End While
                Return head(0) = &H50 AndAlso head(1) = &H4B AndAlso ((head(2) = 3 AndAlso head(3) = 4) OrElse (head(2) = 5 AndAlso head(3) = 6))
            End Using
        End Function

        ''' <summary>name が prefix に続けて 16 進 8 文字と extension（既定は <c>.tmp</c>）だけか（ワイルドカードの短い名前の一致を除く）。</summary>
        Friend Shared Function IsTemporaryName(name As String, prefix As String, Optional extension As String = ".tmp") As Boolean
            If name.Length <> prefix.Length + 8 + extension.Length OrElse Not name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) OrElse
               Not name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) Then Return False
            For index As Integer = prefix.Length To prefix.Length + 7
                If Uri.IsHexDigit(name(index)) Then Continue For
                Return False
            Next
            Return True
        End Function

        ''' <summary>進み具合を、間を空けて知らせる（はじめの 1 回は、すぐ知らせる）。</summary>
        Private NotInheritable Class ProgressReporter

            Private ReadOnly _progress As IProgress(Of ZipProgress)
            Private ReadOnly _watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Private _last As Long = -ReportIntervalMilliseconds

            Public Sub New(progress As IProgress(Of ZipProgress))
                _progress = progress
            End Sub

            Public Sub Report(itemName As String, doneBytes As Long, totalBytes As Long)
                If _progress Is Nothing Then Return
                Dim now As Long = _watch.ElapsedMilliseconds
                If now - _last < ReportIntervalMilliseconds Then Return
                _last = now
                _progress.Report(New ZipProgress(itemName, doneBytes, totalBytes))
            End Sub

        End Class

    End Class

End Namespace
