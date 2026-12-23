Imports System.Collections.Concurrent
Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.ExceptionServices
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Update

''' <summary>配布フォルダを読めなかった・書けなかった（わけは画面に出す文）。</summary>
Friend NotInheritable Class UpdateFolderException
    Inherits Exception

    Friend Sub New(message As String, Optional inner As Exception = Nothing)
        MyBase.New(message, inner)
    End Sub

End Class

''' <summary>
''' 配布フォルダ（02 §11.5。04 §10.1）の確かめと読み書き。確かめは直下の名前・大きさ・属性だけを読み、時間を区切って待つ（NAS が切れていても待ち続けない。
''' 時間切れの後も列挙は裏で終わるまで続き、同じ配布フォルダの次の確かめはそれを待つ）。zip の読み書きは <c>\\?\</c> を付けて行い（04 §4.3）、
''' どの読み書きも 30 秒終わらなければ止める。取り消し・時間切れでは、配布フォルダの読み書きの終わりを待たずに戻る（流れは裏で閉じる）。どれも UI スレッドで待たない。
''' </summary>
Friend NotInheritable Class UpdateFolderClient

    ''' <summary>確かめの時間切れ（02 §11.5。GitHub の確かめと同じ）。</summary>
    Friend Shared ReadOnly CheckTimeout As TimeSpan = TimeSpan.FromSeconds(15)

    ''' <summary>読み書きで、答えのないまま待つ時間（02 §11.5。ダウンロードと同じ）。</summary>
    Friend Shared ReadOnly IdleTimeout As TimeSpan = TimeSpan.FromSeconds(30)

    Private Const BufferSize As Integer = 81920
    Private Const MOVEFILE_REPLACE_EXISTING As Integer = 1

    ''' <summary>終わっていない列挙（配布フォルダ〔大文字小文字を区別しない〕→ その確かめ）。時間切れの後に、同じ配布フォルダの列挙を積み上げない。</summary>
    Private Shared ReadOnly PendingChecks As New ConcurrentDictionary(Of String, Task(Of FolderListing))(StringComparer.OrdinalIgnoreCase)

    Private ReadOnly _enumerator As IDirectoryEnumerator
    Private ReadOnly _checkTimeout As TimeSpan
    Private ReadOnly _idleTimeout As TimeSpan
    Private ReadOnly _openFolderRead As Func(Of String, Stream)
    Private ReadOnly _openFolderWrite As Func(Of String, Stream)

    ''' <summary>
    ''' enumerator は直下の列挙。時間と、配布フォルダのファイルを開く関数（読む・書く。パスは通常の形）は、テストで差し替えるときだけ渡す。
    ''' </summary>
    Friend Sub New(enumerator As IDirectoryEnumerator, Optional checkTimeout As TimeSpan = Nothing, Optional idleTimeout As TimeSpan = Nothing,
                   Optional openFolderRead As Func(Of String, Stream) = Nothing, Optional openFolderWrite As Func(Of String, Stream) = Nothing)
        If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
        _enumerator = enumerator
        _checkTimeout = If(checkTimeout = TimeSpan.Zero, UpdateFolderClient.CheckTimeout, checkTimeout)
        _idleTimeout = If(idleTimeout = TimeSpan.Zero, UpdateFolderClient.IdleTimeout, idleTimeout)
        _openFolderRead = If(openFolderRead, AddressOf OpenRead)
        _openFolderWrite = If(openFolderWrite, AddressOf OpenWrite)
    End Sub

    ''' <summary>アプリで使うもの（Win32 の列挙）。</summary>
    Friend Shared Function Create() As UpdateFolderClient
        Return New UpdateFolderClient(New Platform.Win32DirectoryEnumerator())
    End Function

    Private Shared Function OpenRead(path As String) As Stream
        Return New FileStream(LongPath.ToExtended(path), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous Or FileOptions.SequentialScan)
    End Function

    Private Shared Function OpenWrite(path As String) As Stream
        Return New FileStream(LongPath.ToExtended(path), FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous)
    End Function

    ' ---- 確かめる ----

    ''' <summary>列挙の結果（項目か、想定内の失敗）。</summary>
    Private NotInheritable Class FolderListing
        Friend Entries As List(Of FileEntry)
        Friend Failure As Exception
    End Class

    ''' <summary>
    ''' 配布フォルダ（設定・欄の値。そろえる前でもよい）の最新の zip を確かめる（02 §11.5）。current は今の版（これより新しいときだけリリースノートを読む）。
    ''' 例外は投げず、結果の種類で返す。待つのは時間切れまで。
    ''' </summary>
    Friend Async Function CheckAsync(folderSetting As String, current As Version) As Task(Of UpdateCheckResult)
        If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
        Dim folder As String = GeneralSettings.NormalizeUpdateFolder(folderSetting)
        If folder Is Nothing Then Return New UpdateCheckResult(UpdateCheckStatus.FolderInvalid, Nothing, "配布フォルダの形が違う", folderSetting)
        If folder.Length = 0 Then Return New UpdateCheckResult(UpdateCheckStatus.FolderNotSet, Nothing, "配布フォルダを指定していない")
        Dim listing As Task(Of FolderListing) = StartListing(folder)
        Using delay As New CancellationTokenSource()
            Await Task.WhenAny(listing, Task.Delay(_checkTimeout, delay.Token)).ConfigureAwait(False)
            delay.Cancel()
        End Using
        If Not listing.IsCompleted Then
            Return New UpdateCheckResult(UpdateCheckStatus.FolderUnreachable, Nothing,
                                         String.Format(Globalization.CultureInfo.InvariantCulture, "時間切れ（{0} 秒）", _checkTimeout.TotalSeconds), folder)
        End If
        Dim result As FolderListing = Await listing.ConfigureAwait(False)
        If result.Failure IsNot Nothing Then Return New UpdateCheckResult(UpdateCheckStatus.FolderUnreachable, Nothing, result.Failure.Message, folder)
        Dim package As FolderPackage = UpdateFolderPackages.SelectLatest(result.Entries)
        If package Is Nothing Then Return New UpdateCheckResult(UpdateCheckStatus.FolderEmpty, Nothing, "版の形の zip がない", folder)
        Dim notes As String = ""
        If package.Version > UpdateCheck.Normalize(current) Then
            Dim notesName As String = UpdateFolderPackages.NotesFileName(package.Version)
            Dim notesEntry As FileEntry = result.Entries.FirstOrDefault(Function(entry) Not entry.IsDirectory AndAlso String.Equals(entry.Name, notesName, StringComparison.OrdinalIgnoreCase))
            If notesEntry IsNot Nothing Then notes = Await ReadNotesAsync(folder, notesEntry).ConfigureAwait(False)
        End If
        Return New UpdateCheckResult(UpdateCheckStatus.Found, ReleaseInfo.FromFolder(folder, package, notes), "配布フォルダ", folder)
    End Function

    ''' <summary>
    ''' 直下の列挙を始める（UI スレッドの外）。同じ配布フォルダの列挙が終わっていなければ、新しく始めずにそれを返す（止まった列挙を積み上げない）。
    ''' </summary>
    Private Function StartListing(folder As String) As Task(Of FolderListing)
        Dim created As Task(Of FolderListing) = Nothing
        Dim listing As Task(Of FolderListing) = PendingChecks.GetOrAdd(folder, Function(key)
                                                                                 created = New Task(Of FolderListing)(Function() List(key))
                                                                                 Return created
                                                                             End Function)
        If listing Is created Then
            listing.ContinueWith(Sub(done) DirectCast(PendingChecks, ICollection(Of KeyValuePair(Of String, Task(Of FolderListing)))).Remove(
                                     New KeyValuePair(Of String, Task(Of FolderListing))(folder, done)), TaskScheduler.Default)
            listing.Start(TaskScheduler.Default)
        End If
        Return listing
    End Function

    Private Function List(folder As String) As FolderListing
        Try
            Return New FolderListing With {.Entries = _enumerator.Enumerate(folder, CancellationToken.None).ToList()}
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            Return New FolderListing With {.Failure = ex}
        End Try
    End Function

    ''' <summary>
    ''' リリースノートを読む（02 §11.5）。1MB を超える・クラウドのみ・読めない（時間切れも）なら「（リリースノートを読めませんでした: わけ）」。
    ''' </summary>
    Private Async Function ReadNotesAsync(folder As String, entry As FileEntry) As Task(Of String)
        If entry.IsCloudOnly Then Return NotesProblem("クラウドのみのファイルです", entry)
        If entry.Size > UpdateFolderPackages.MaxNotesBytes Then Return NotesProblem("1MB を超えています", entry)
        Try
            ' 確かめと同じ時間で止める（列挙に応えても、ファイルの読みで止まる NAS で長く待たない）
            Dim bytes As Byte() = Await WithIdleTimeoutAsync(Function() ReadSmallFile(Path.Combine(folder, entry.Name), UpdateFolderPackages.MaxNotesBytes),
                                                            "読み込みが止まりました", CancellationToken.None, _checkTimeout).ConfigureAwait(False)
            If bytes Is Nothing Then Return NotesProblem("1MB を超えています", entry)
            Return DecodeText(bytes)
        Catch ex As Exception When TypeOf ex Is UpdateFolderException OrElse LocationChecker.IsExpected(ex)
            Return NotesProblem(ex.Message, entry)
        End Try
    End Function

    Private Shared Function NotesProblem(reason As String, entry As FileEntry) As String
        Log(Core.Logging.LogLevel.Info, "配布フォルダのリリースノートを読まなかった（" & reason & "）: " & entry.Name)
        Return "（リリースノートを読めませんでした: " & reason & "）"
    End Function

    ' ---- 配布フォルダから写す（02 §11.5 の「更新する」） ----

    ''' <summary>
    ''' 配布フォルダの zip（release）を file に写す（<c>file.partial</c> に書いてから名前を替える）。大きさは確かめたときと同じで、上限以下であること。
    ''' <c>.sha256</c> をこのときに読み、あれば照合し、なければ照合せずに進める（記録に残す）。できなければ <see cref="UpdateFolderException"/>、取り消しは
    ''' OperationCanceledException（どちらも配布フォルダの読みの終わりを待たずに戻り、書きかけは流れを閉じた後で消す）。progress には読んだバイト数を知らせる。
    ''' </summary>
    Friend Async Function CopyInAsync(release As ReleaseInfo, file As String, progress As IProgress(Of Long), cancellation As CancellationToken) As Task
        If release Is Nothing OrElse Not release.IsFromFolder Then Throw New ArgumentException("配布フォルダのリリースではありません。", NameOf(release))
        If release.PackageSize <= 0 OrElse release.PackageSize > UpdateCheck.MaxPackageBytes Then
            Throw New UpdateFolderException(String.Format(Globalization.CultureInfo.CurrentCulture, "配布フォルダの zip の大きさが想定と違います（{0:N0} バイト）", release.PackageSize))
        End If
        Dim source As String = release.PackagePath
        Dim partialFile As String = file & UpdateFolderPackages.PartialSuffix
        Dim streams As New StreamPair()
        Dim succeeded As Boolean = False
        Try
            Dim expected As String = Await ReadSha256SideAsync(release.PackageFolder, release.PackageName, cancellation).ConfigureAwait(False)
            Directory.CreateDirectory(LongPath.ToExtended(Path.GetDirectoryName(partialFile)))
            streams.Input = Await WithIdleTimeoutAsync(Function() _openFolderRead(source), "配布フォルダの zip を開けませんでした", cancellation).ConfigureAwait(False)
            streams.Output = New FileStream(LongPath.ToExtended(partialFile), FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous)
            Dim actual As String = Await CopyStreamAsync(streams, release.PackageSize, "配布フォルダの zip が、確かめた後に変わりました", progress, cancellation).ConfigureAwait(False)
            Await WithTimeoutAsync(streams.CloseInBackground(), "配布フォルダの zip を閉じられませんでした", cancellation).ConfigureAwait(False)
            If expected Is Nothing Then
                Log(Core.Logging.LogLevel.Info, "配布フォルダの zip に SHA-256 のファイルがないので、照合しない: " & source)
            ElseIf Not String.Equals(expected, actual, StringComparison.Ordinal) Then
                Throw New UpdateFolderException("配布フォルダの zip が壊れています（SHA-256 が合いません）")
            End If
            If IO.File.Exists(LongPath.ToExtended(file)) Then IO.File.Delete(LongPath.ToExtended(file))
            IO.File.Move(LongPath.ToExtended(partialFile), LongPath.ToExtended(file))
            succeeded = True
        Catch ex As Exception When cancellation.IsCancellationRequested
            Throw New OperationCanceledException("読み込みを取り消しました。", ex, cancellation)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ObjectDisposedException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            Throw New UpdateFolderException("配布フォルダの zip を読めませんでした（" & PlainMessage(ex) & "）", ex)
        Finally
            If Not succeeded Then
                ' 流れは裏で閉じ（応えない NAS で待たない）、閉じ終えてから書きかけを消す
                Dim ignored As Task = streams.CloseInBackground().ContinueWith(Sub(done) TryDelete(partialFile), TaskScheduler.Default)
            End If
        End Try
    End Function

    ''' <summary>
    ''' zip の隣の <c>.sha256</c> を読む（02 §11.5）。なければ Nothing。あって形が違う（4KB を超える・16 進 64 文字の形でない）なら <see cref="UpdateFolderException"/>。
    ''' </summary>
    Private Async Function ReadSha256SideAsync(folder As String, packageName As String, cancellation As CancellationToken) As Task(Of String)
        Dim sideName As String = UpdateFolderPackages.Sha256FileName(packageName)
        Dim bytes As Byte()
        Try
            bytes = Await WithIdleTimeoutAsync(Function() ReadSmallFile(Path.Combine(folder, sideName), UpdateFolderPackages.MaxSha256FileBytes),
                                              "配布フォルダの SHA-256 のファイルを読めませんでした", cancellation).ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
            Return Nothing
        End Try
        If bytes Is Nothing Then Throw New UpdateFolderException("配布フォルダの SHA-256 のファイルの形が違います（大きすぎます）: " & sideName)
        Dim hash As String = UpdateFolderPackages.ParseSha256File(DecodeText(bytes))
        If hash Is Nothing Then Throw New UpdateFolderException("配布フォルダの SHA-256 のファイルの形が違います: " & sideName)
        Return hash
    End Function

    ''' <summary>小さなファイルを読む（limit バイトを超えるなら Nothing）。配布フォルダのものなので、開くのは差し替えられる関数で。</summary>
    Private Function ReadSmallFile(path As String, limit As Long) As Byte()
        Using stream As Stream = _openFolderRead(path),
              buffer As New MemoryStream()
            Dim chunk(8191) As Byte
            Do
                Dim read As Integer = stream.Read(chunk, 0, chunk.Length)
                If read <= 0 Then Exit Do
                If buffer.Length + read > limit Then Return Nothing
                buffer.Write(chunk, 0, read)
            Loop
            Return buffer.ToArray()
        End Using
    End Function

    ''' <summary>バイト列を文字にする（BOM〔UTF-8・UTF-16〕があれば従い、なければ UTF-8）。</summary>
    Friend Shared Function DecodeText(bytes As Byte()) As String
        Using reader As New StreamReader(New MemoryStream(bytes), New UTF8Encoding(False), detectEncodingFromByteOrderMarks:=True)
            Return reader.ReadToEnd()
        End Using
    End Function

    ' ---- 配布フォルダへ写す（02 §11.5 の「配布フォルダへ写す」） ----

    ''' <summary>
    ''' GitHub からダウンロードして確かめた zip（zipFile。SHA-256 は sha256）を、配布フォルダ（folder。そろえた形）へ写す。配布フォルダがなければ作らずに止める。
    ''' <c>.sha256</c>・リリースノート（notes。空なら作らない）・zip を <c>&lt;名前&gt;.partial</c> に書き終えてから、この順に名前を替える（同じ名前があれば
    ''' 1 回の操作で置き換える）。できなければ <see cref="UpdateFolderException"/>、取り消しは OperationCanceledException（どちらも、配布フォルダの読み書きの
    ''' 終わりを待たずに戻り、その回の書きかけは裏で消す）。progress には写したバイト数を知らせる。
    ''' </summary>
    Friend Async Function CopyOutAsync(zipFile As String, sha256 As String, notes As String, version As Version, folder As String,
                                       progress As IProgress(Of Long), cancellation As CancellationToken) As Task
        If String.IsNullOrEmpty(zipFile) Then Throw New ArgumentException("zip が空です。", NameOf(zipFile))
        If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("配布フォルダが空です。", NameOf(folder))
        Dim packageName As String = Path.GetFileName(zipFile)
        Dim sideText As String = UpdateFolderPackages.FormatSha256File(sha256, packageName)
        ' 名前を替える順（.sha256・.md・zip）に並べる。書きかけの名前は、替え終えるまで消す候補
        Dim targets As New List(Of String) From {Path.Combine(folder, UpdateFolderPackages.Sha256FileName(packageName))}
        Dim body As String = If(notes, "").Trim()
        If body.Length > 0 Then targets.Add(Path.Combine(folder, UpdateFolderPackages.NotesFileName(version)))
        targets.Add(Path.Combine(folder, packageName))
        Dim streams As New StreamPair()
        Dim renamed As Boolean = False
        Try
            Dim exists As Boolean = Await WithIdleTimeoutAsync(Function() Directory.Exists(LongPath.ToExtended(folder)), "配布フォルダを読めませんでした", cancellation).ConfigureAwait(False)
            If Not exists Then Throw New UpdateFolderException("配布フォルダが見つかりません: " & folder)
            Await WithIdleTimeoutAsync(Function() WriteSmallFile(targets(0) & UpdateFolderPackages.PartialSuffix, Encoding.ASCII.GetBytes(sideText)),
                                       "配布フォルダに書けませんでした", cancellation).ConfigureAwait(False)
            If body.Length > 0 Then
                Dim bytes As Byte() = New UTF8Encoding(False).GetBytes(body.Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf) & vbCrLf)
                Await WithIdleTimeoutAsync(Function() WriteSmallFile(targets(1) & UpdateFolderPackages.PartialSuffix, bytes), "配布フォルダに書けませんでした", cancellation).ConfigureAwait(False)
            End If
            Dim zipPartial As String = targets(targets.Count - 1) & UpdateFolderPackages.PartialSuffix
            Dim length As Long = New FileInfo(LongPath.ToExtended(zipFile)).Length
            streams.Input = New FileStream(LongPath.ToExtended(zipFile), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous Or FileOptions.SequentialScan)
            streams.Output = Await WithIdleTimeoutAsync(Function() _openFolderWrite(zipPartial), "配布フォルダに書けませんでした", cancellation).ConfigureAwait(False)
            Dim copied As String = Await CopyStreamAsync(streams, length, "写す zip が途中で変わりました", progress, cancellation).ConfigureAwait(False)
            Await WithTimeoutAsync(streams.Output.FlushAsync(), "配布フォルダに書けませんでした", cancellation).ConfigureAwait(False)
            Await WithTimeoutAsync(streams.CloseInBackground(), "配布フォルダに書けませんでした", cancellation).ConfigureAwait(False)
            If Not String.Equals(copied, sha256, StringComparison.OrdinalIgnoreCase) Then Throw New UpdateFolderException("写す zip が壊れています（SHA-256 が合いません）")
            ' 書き終えてから、.sha256・.md・zip の順に名前を替える（zip が見えたときには .sha256 がそろっている）
            renamed = True
            Dim sideTarget As String = targets(0)
            Dim zipTarget As String = targets(targets.Count - 1)
            For Each target As String In targets
                ' 例外フィルター（When）では、Await の前に入れたローカル変数を読まない。Release のビルドは、フィルターでだけ読む変数を状態機械に残さず、
                ' 再開した後のフィルターでは空になる（07 §1 の 333）。zip かどうかは End Try の後で見る
                Dim failure As Exception = Nothing
                Try
                    Await WithIdleTimeoutAsync(Function() ReplaceWith(target & UpdateFolderPackages.PartialSuffix, target), "配布フォルダに書けませんでした", cancellation).ConfigureAwait(False)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is UpdateFolderException
                    failure = ex
                End Try
                If failure Is Nothing Then Continue For
                If Not String.Equals(target, zipTarget, StringComparison.Ordinal) OrElse cancellation.IsCancellationRequested Then ExceptionDispatchInfo.Capture(failure).Throw()
                ' zip を置き換えられなかった（同じ版の zip を、ほかの PC が読んでいるなど）。替えた .sha256 は古い zip と合わないので消す（照合せずに読み込める）
                Dim ignored As Task = Task.Run(Sub() TryDelete(LongPath.ToExtended(sideTarget)))
                Throw New UpdateFolderException(failure.Message & "（配布フォルダの zip を置き換えられなかったので、置いた .sha256 を消しました）", failure)
            Next
        Catch ex As Exception When cancellation.IsCancellationRequested
            Throw New OperationCanceledException("コピーを取り消しました。", ex, cancellation)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ObjectDisposedException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            Throw New UpdateFolderException(PlainMessage(ex), ex)
        Finally
            ' 書きかけ（まだ名前を替えていないもの）を、流れを閉じ終えてから裏で消す（待たない。応えない NAS でダイアログを止めない）
            Dim leftovers As String() = targets.Select(Function(target) target & UpdateFolderPackages.PartialSuffix).ToArray()
            Dim ignored As Task = streams.CloseInBackground().ContinueWith(Sub(done)
                                                                               For Each leftover As String In leftovers
                                                                                   TryDelete(LongPath.ToExtended(leftover))
                                                                               Next
                                                                           End Sub, TaskScheduler.Default)
            If Not renamed Then Log(Core.Logging.LogLevel.Info, "配布フォルダへの書き込みをやめた（名前は替えていない）: " & folder)
        End Try
    End Function

    ''' <summary>小さなファイルを書く（配布フォルダのものなので、開くのは差し替えられる関数で）。</summary>
    Private Function WriteSmallFile(path As String, bytes As Byte()) As Boolean
        Using stream As Stream = _openFolderWrite(path)
            stream.Write(bytes, 0, bytes.Length)
        End Using
        Return True
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, EntryPoint:="MoveFileExW", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function MoveFileEx(existingFileName As String, newFileName As String, flags As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>partialFile の名前を target に替える（target があれば、1 回の操作で置き換える。消してから替えない）。</summary>
    Private Shared Function ReplaceWith(partialFile As String, target As String) As Boolean
        If Not MoveFileEx(LongPath.ToExtended(partialFile), LongPath.ToExtended(target), MOVEFILE_REPLACE_EXISTING) Then
            Dim errorCode As Integer = Marshal.GetLastWin32Error()
            Throw New IOException(New Win32Exception(errorCode).Message & ": " & target, New Win32Exception(errorCode))
        End If
        Return True
    End Function

    ' ---- 共通 ----

    ''' <summary>読み書きの 2 つの流れ。閉じるのは 1 回だけで、UI スレッドの外で閉じる（応えない NAS の流れでも、呼んだ側は待たなくてよい）。</summary>
    Private NotInheritable Class StreamPair

        Private ReadOnly _gate As New Object()
        Private _closing As Task

        Friend Property Input As Stream
        Friend Property Output As Stream

        ''' <summary>両方を閉じ始め、その終わりを返す（2 回目からは、最初の閉じの終わりを返す）。</summary>
        Friend Function CloseInBackground() As Task
            SyncLock _gate
                If _closing Is Nothing Then
                    Dim first As Stream = Output
                    Dim second As Stream = Input
                    _closing = Task.Run(Sub()
                                            DisposeQuietly(first)
                                            DisposeQuietly(second)
                                        End Sub)
                End If
                Return _closing
            End SyncLock
        End Function

        Private Shared Sub DisposeQuietly(stream As Stream)
            If stream Is Nothing Then Return
            Try
                stream.Dispose()
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                       TypeOf ex Is NotSupportedException
                Log(Core.Logging.LogLevel.Info, "配布フォルダの流れを閉じるときに失敗した: " & ex.Message)
            End Try
        End Sub

    End Class

    ''' <summary>
    ''' streams.Input を streams.Output へ写し、SHA-256（小文字の 16 進）を返す。読んだ大きさが expectedLength と違えば <see cref="UpdateFolderException"/>
    ''' （changedMessage）。読み・書きのどちらかが 30 秒終わらない・取り消されたら、流れを裏で閉じて止める（.NET Framework の読みは取り消しを受けないことがある）。
    ''' </summary>
    Private Async Function CopyStreamAsync(streams As StreamPair, expectedLength As Long, changedMessage As String,
                                           progress As IProgress(Of Long), cancellation As CancellationToken) As Task(Of String)
        Dim buffer(BufferSize - 1) As Byte
        Dim total As Long = 0
        Using hash As SHA256 = SHA256.Create()
            Do
                cancellation.ThrowIfCancellationRequested()
                Dim reading As Task(Of Integer) = streams.Input.ReadAsync(buffer, 0, buffer.Length, cancellation)
                Await WithStreamTimeoutAsync(reading, streams, cancellation).ConfigureAwait(False)
                Dim read As Integer = reading.Result
                If read <= 0 Then Exit Do
                total += read
                If total > expectedLength Then Throw New UpdateFolderException(changedMessage)
                hash.TransformBlock(buffer, 0, read, Nothing, 0)
                Await WithStreamTimeoutAsync(streams.Output.WriteAsync(buffer, 0, read, cancellation), streams, cancellation).ConfigureAwait(False)
                If progress IsNot Nothing Then progress.Report(total)
            Loop
            If total <> expectedLength Then Throw New UpdateFolderException(changedMessage)
            hash.TransformFinalBlock(New Byte() {}, 0, 0)
            Return String.Concat(hash.Hash.Select(Function(b) b.ToString("x2", Globalization.CultureInfo.InvariantCulture)))
        End Using
    End Function

    ''' <summary>流れの読み書きを 30 秒まで待つ。時間切れ・取り消しでは、流れを裏で閉じて止める（終わりは待たない）。</summary>
    Private Async Function WithStreamTimeoutAsync(work As Task, streams As StreamPair, cancellation As CancellationToken) As Task
        Using delay As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
            Dim finished As Task = Await Task.WhenAny(work, Task.Delay(_idleTimeout, delay.Token)).ConfigureAwait(False)
            delay.Cancel()
            If finished IsNot work Then
                Dim ignored As Task = work.ContinueWith(Sub(done) Observe(done), TaskScheduler.Default)
                ignored = streams.CloseInBackground()
                cancellation.ThrowIfCancellationRequested()
                Throw New UpdateFolderException(String.Format(Globalization.CultureInfo.CurrentCulture, "配布フォルダの読み書きが止まりました（{0} 秒、答えがありませんでした）", _idleTimeout.TotalSeconds))
            End If
        End Using
        Await work.ConfigureAwait(False)
    End Function

    ''' <summary>終わるかもしれない操作（流れを閉じるなど）を 30 秒まで待つ。時間切れ・取り消しでは、終わりを待たずに止める。</summary>
    Private Async Function WithTimeoutAsync(work As Task, failedMessage As String, cancellation As CancellationToken) As Task
        Using delay As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
            Dim finished As Task = Await Task.WhenAny(work, Task.Delay(_idleTimeout, delay.Token)).ConfigureAwait(False)
            delay.Cancel()
            If finished IsNot work Then
                Dim ignored As Task = work.ContinueWith(Sub(done) Observe(done), TaskScheduler.Default)
                cancellation.ThrowIfCancellationRequested()
                Throw New UpdateFolderException(String.Format(Globalization.CultureInfo.CurrentCulture, "{0}（{1} 秒、答えがありませんでした）", failedMessage, _idleTimeout.TotalSeconds))
            End If
        End Using
        Await work.ConfigureAwait(False)
    End Function

    ''' <summary>
    ''' 止まるかもしれない操作（NAS のファイルを開く・書く・名前を替えるなど）を UI スレッドの外で動かし、30 秒まで待つ。時間切れ・取り消しでは終わりを
    ''' 待たずに止める（後で終わって流れができたら、裏で閉じる）。action の失敗は、そのまま投げる。
    ''' </summary>
    Private Async Function WithIdleTimeoutAsync(Of T)(action As Func(Of T), failedMessage As String, cancellation As CancellationToken,
                                                      Optional timeout As TimeSpan = Nothing) As Task(Of T)
        ' 取り消した後には始めない（名前の替えなどを、[やめる] の後に進めない）
        cancellation.ThrowIfCancellationRequested()
        Dim limit As TimeSpan = If(timeout = TimeSpan.Zero, _idleTimeout, timeout)
        Dim work As Task(Of T) = Task.Run(action)
        Using delay As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
            Dim finished As Task = Await Task.WhenAny(work, Task.Delay(limit, delay.Token)).ConfigureAwait(False)
            delay.Cancel()
            If finished IsNot work Then
                Dim ignored As Task = work.ContinueWith(Sub(done)
                                                            If done.Status = TaskStatus.RanToCompletion Then
                                                                Dim disposable As IDisposable = TryCast(done.Result, IDisposable)
                                                                If disposable IsNot Nothing Then disposable.Dispose()
                                                            Else
                                                                Observe(done)
                                                            End If
                                                        End Sub, TaskScheduler.Default)
                cancellation.ThrowIfCancellationRequested()
                Throw New UpdateFolderException(String.Format(Globalization.CultureInfo.CurrentCulture, "{0}（{1} 秒、答えがありませんでした）", failedMessage, limit.TotalSeconds))
            End If
        End Using
        Return Await work.ConfigureAwait(False)
    End Function

    ''' <summary>終わったタスクの失敗を見届ける（知られない例外を残さない）。</summary>
    Private Shared Sub Observe(done As Task)
        If done.Exception IsNot Nothing Then Log(Core.Logging.LogLevel.Info, "止めた後に終わった配布フォルダの操作が失敗した: " & done.Exception.GetBaseException().Message)
    End Sub

    ''' <summary>
    ''' 利用者に見せる文に入れる、例外の文。.NET の例外の文には、ファイル I/O に渡した形のパス（長いパスの印 <c>\\?\</c>・<c>\\?\UNC\</c> 付き）が入ることが
    ''' あるので、印を除く（M4-376）。
    ''' </summary>
    Private Shared Function PlainMessage(ex As Exception) As String
        Return ex.Message.Replace("\\?\UNC\", "\\").Replace("\\?\", "")
    End Function

    Private Shared Sub TryDelete(path As String)
        Try
            If IO.File.Exists(LongPath.ToExtended(path)) Then IO.File.Delete(LongPath.ToExtended(path))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
            Log(Core.Logging.LogLevel.Warning, "書きかけのファイルを消せなかった: " & path & "（" & ex.Message & "）")
        End Try
    End Sub

    ''' <summary>ログに書く（単体テストでは、ログがないこともある）。</summary>
    Private Shared Sub Log(level As Core.Logging.LogLevel, message As String)
        If Platform.PlatformLog.Current IsNot Nothing Then Platform.PlatformLog.Current.Write(level, message)
    End Sub

End Class
