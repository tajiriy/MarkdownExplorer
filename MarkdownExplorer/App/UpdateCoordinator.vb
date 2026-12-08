Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Update

''' <summary>更新の取得元（02 §11.5）: GitHub のリリースか配布フォルダか、と配布フォルダ（設定・全般のページの欄の値のまま）。</summary>
Friend NotInheritable Class UpdateSource

    Friend Sub New(fromFolder As Boolean, folder As String)
        Me.FromFolder = fromFolder
        Me.Folder = folder
    End Sub

    ''' <summary>取得元が配布フォルダ。</summary>
    Friend ReadOnly Property FromFolder As Boolean

    ''' <summary>配布フォルダ（設定・欄の値のまま。そろえる前）。</summary>
    Friend ReadOnly Property Folder As String

    ''' <summary>
    ''' GitHub から更新するときに zip を写す先（02 §11.5）。取得元が GitHub で、配布フォルダが使える形なら、そろえた形。ほかは Nothing。
    ''' </summary>
    Friend ReadOnly Property CopyFolder As String
        Get
            If FromFolder Then Return Nothing
            Dim normalized As String = Core.Settings.GeneralSettings.NormalizeUpdateFolder(Folder)
            Return If(String.IsNullOrEmpty(normalized), Nothing, normalized)
        End Get
    End Property

    ''' <summary>適用した設定の取得元（起動時の確認・案内の文で使う）。</summary>
    Friend Shared Function FromSettings() As UpdateSource
        Dim general As Core.Settings.GeneralSettings = AppServices.Settings.General
        Return New UpdateSource(general.UpdateFromFolder, general.UpdateFolder)
    End Function

End Class

''' <summary>
''' 更新の確認と知らせの流れ（02 §11.1〜§11.3・§11.5。04 §10.1）。起動時の確認（ON のとき、最初のウィンドウを出した後にプロセスで 1 回）と「今すぐ確かめる」を受け、
''' 更新のダイアログ（<see cref="UpdateForm"/>）を同時に 1 つだけ出す。接続は UI スレッドの外で始める。
''' </summary>
Friend NotInheritable Class UpdateCoordinator

    Private Sub New()
    End Sub

    ''' <summary>最初のウィンドウを出してから、起動時の確認を始めるまでの間（起動の表示と、関連付けの確かめを先に済ませる）。</summary>
    Private Shared ReadOnly StartupDelay As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>ほかのダイアログを出している間、知らせを出すのを待つ間隔。</summary>
    Private Shared ReadOnly DialogWaitInterval As TimeSpan = TimeSpan.FromSeconds(2)

    ''' <summary>この起動で、起動時の確認を始めた。</summary>
    Private Shared _startupStarted As Boolean

    ''' <summary>確かめている途中（2 つ目の確かめを始めない）。</summary>
    Private Shared _checking As Boolean

    ''' <summary>出している更新のダイアログ（なければ Nothing）。</summary>
    Private Shared _dialog As UpdateForm

    ''' <summary>今の版（先頭 3 つ）。</summary>
    Friend Shared ReadOnly Property CurrentVersion As Version
        Get
            Return UpdateCheck.Normalize(My.Application.Info.Version)
        End Get
    End Property

    ''' <summary>
    ''' 起動時の確認（02 §11.1）。ホストが最初のウィンドウを開いた後に呼ぶ（プロセスで 1 回）。設定が OFF なら何もしない。確かめられないときは、何も出さずに
    ''' ログにだけ残す（ユーザーの要望の「スルーする」）。新しい版があり、飛ばした版でなければ、ほかのダイアログが閉じるのを待ってから、アクティブにせずに知らせる。
    ''' </summary>
    Friend Shared Async Sub StartStartupCheck()
        If _startupStarted Then Return
        _startupStarted = True
        If Not AppServices.Settings.General.CheckForUpdates Then Return
        Try
            Await Task.Delay(StartupDelay)
            If _checking OrElse _dialog IsNot Nothing Then Return
            _checking = True
            Dim source As UpdateSource = UpdateSource.FromSettings()
            Dim result As UpdateCheckResult
            Try
                result = Await CheckAsync(source)
            Finally
                _checking = False
            End Try
            If result.Status <> UpdateCheckStatus.Found Then
                AppServices.Log.Write(LogLevel.Info, "起動時の更新の確認: 確かめられなかった（" & result.Status.ToString() & "。" & result.Detail & "）")
                Return
            End If
            Dim release As ReleaseInfo = result.Release
            If Not UpdateCheck.ShouldNotify(release, CurrentVersion, AppServices.Settings.General.SkippedUpdateVersion, manual:=False) Then
                AppServices.Log.Write(LogLevel.Info, "起動時の更新の確認: 知らせる版はない（最新 " & release.TagName & "）")
                Return
            End If
            AppServices.Log.Write(LogLevel.Info, "起動時の更新の確認: 新しい版がある（" & release.TagName & "）")
            ' 関連付けの確かめ・ピンの復元などのダイアログを出している間は待つ
            While OtherDialogIsOpen()
                Await Task.Delay(DialogWaitInterval)
            End While
            If _dialog IsNot Nothing Then Return
            Dim host As HostForm = My.Application.Host
            If host Is Nothing OrElse host.IsDisposed Then Return
            Dim reference As Form = host.LastActiveAppWindow()
            ' 見えるウィンドウがない（閉じている途中など）ときは出さない。次の起動で確かめ直す
            If reference Is Nothing Then Return
            ShowDialog(release, quiet:=True, reference:=reference, copyFolder:=source.CopyFolder)
        Catch ex As Exception
            ' 想定外。記録だけする（起動時の確認は、利用者の操作ではないので知らせない）
            AppServices.Log.Write(LogLevel.Error, "起動時の更新の確認の途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 「今すぐ確かめる」（02 §11.1。全般のページのボタン）。source は、全般のページに今入っている取得元・配布フォルダ（適用を待たない。02 §11.5）。
    ''' 確かめられない・新しい版がないときはメッセージで知らせ、新しい版があれば（飛ばした版も）ダイアログを出す。ダイアログを出していれば、それを前に出す。
    ''' </summary>
    Friend Shared Async Function CheckNowAsync(owner As Form, source As UpdateSource) As Task
        If _dialog IsNot Nothing AndAlso Not _dialog.IsDisposed Then
            _dialog.Activate()
            Return
        End If
        If _checking Then Return
        _checking = True
        Dim result As UpdateCheckResult
        Try
            result = Await CheckAsync(source)
        Finally
            _checking = False
        End Try
        If owner Is Nothing OrElse owner.IsDisposed Then Return
        If result.Status <> UpdateCheckStatus.Found Then
            AppServices.Log.Write(LogLevel.Info, "更新の確認: 確かめられなかった（" & result.Status.ToString() & "。" & result.Detail & "）")
            MessageBox.Show(owner, result.Message, "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        If Not UpdateCheck.ShouldNotify(result.Release, CurrentVersion, Nothing, manual:=True) Then
            ' 配布フォルダは置き忘れのこともあるので、「最新」と言い切らない（02 §11.5）
            Dim latest As String = If(result.Release.IsFromFolder,
                                      "配布フォルダに新しい版はありません（今の版は " & UpdateCheck.VersionText(CurrentVersion) & "）。",
                                      "最新の版です（" & UpdateCheck.VersionText(CurrentVersion) & "）。")
            MessageBox.Show(owner, latest, "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        AppServices.Log.Write(LogLevel.Info, "更新の確認: 新しい版がある（" & result.Release.TagName & "）")
        ShowDialog(result.Release, quiet:=False, reference:=owner, copyFolder:=source.CopyFolder)
    End Function

    ''' <summary>確かめる（接続・列挙の開始を UI スレッドの外で）。取得元が配布フォルダなら、配布フォルダを読む（02 §11.5。GitHub には接続しない）。</summary>
    Private Shared Function CheckAsync(source As UpdateSource) As Task(Of UpdateCheckResult)
        If source.FromFolder Then
            Dim current As Version = CurrentVersion
            Return Task.Run(Function() UpdateFolderClient.Create().CheckAsync(source.Folder, current))
        End If
        Return Task.Run(Async Function() As Task(Of UpdateCheckResult)
                            Using client As UpdateClient = UpdateClient.Create(CurrentVersion)
                                Return Await client.CheckAsync(CancellationToken.None).ConfigureAwait(False)
                            End Using
                        End Function)
    End Function

    ''' <summary>
    ''' 更新を準備する（02 §11.3 の 1〜5・§11.5。ダイアログの [更新する]）。keepPackage なら、ダウンロードした zip を配布フォルダへ写すために残す。
    ''' </summary>
    Friend Shared Async Function PrepareAsync(release As ReleaseInfo, keepPackage As Boolean, progress As IProgress(Of UpdateProgress),
                                              cancellation As CancellationToken) As Task(Of PreparedUpdate)
        Using client As UpdateClient = UpdateClient.Create(CurrentVersion)
            Dim preparer As New UpdatePreparer(client, AppServices.Paths.UpdateFolder, AppDomain.CurrentDomain.BaseDirectory.TrimEnd("\"c),
                                               UpdateFolderClient.Create(), keepPackage AndAlso Not release.IsFromFolder)
            Return Await preparer.PrepareAsync(release, progress, cancellation)
        End Using
    End Function

    ''' <summary>
    ''' 準備した更新の zip を、配布フォルダ（folder。そろえた形）へ写す（02 §11.5）。写せなければわけ（画面に出す文）を、写せたら Nothing を返す。
    ''' 取り消しは OperationCanceledException。
    ''' </summary>
    Friend Shared Async Function CopyToFolderAsync(prepared As PreparedUpdate, folder As String, progress As IProgress(Of Long), cancellation As CancellationToken) As Task(Of String)
        If prepared Is Nothing OrElse prepared.PackageFile Is Nothing OrElse prepared.Sha256 Is Nothing Then Return "写す zip がありません。"
        AppServices.Log.Write(LogLevel.Info, "配布フォルダへ写す: " & UpdateCheck.VersionText(prepared.Version) & " → " & folder)
        Try
            Await Task.Run(Function() UpdateFolderClient.Create().CopyOutAsync(prepared.PackageFile, prepared.Sha256, prepared.Release.Notes, prepared.Version, folder,
                                                                              progress, cancellation))
        Catch ex As UpdateFolderException
            AppServices.Log.Write(LogLevel.Warning, "配布フォルダへ写せなかった: " & folder, ex)
            Return ex.Message
        End Try
        AppServices.Log.Write(LogLevel.Info, "配布フォルダへ写した: " & folder)
        Return Nothing
    End Function

    ''' <summary>[この版を飛ばす]: 起動時の確認でこの版を知らせない（設定に覚えて、すぐ保存する。設定ウィンドウの適用はこの値を書かない）。</summary>
    Friend Shared Sub SkipVersion(version As Version)
        AppServices.Settings.General.SkippedUpdateVersion = UpdateCheck.VersionText(version)
        AppServices.Log.Write(LogLevel.Info, "更新の知らせで、この版を飛ばす: " & UpdateCheck.VersionText(version))
        ' 待たない（保存できなくても、終了時の保存でもう一度書く。失敗は保存する側が記録する）
        Dim ignored As Task = AppServices.SaveSettingsAsync()
    End Sub

    ''' <summary>準備した更新を使わずに閉じた（[やめる]・閉じる）。展開したものを UI スレッドの外で消す。</summary>
    Friend Shared Sub Discard()
        Dim folder As String = AppServices.Paths.UpdateFolder
        Dim ignored As Task = Task.Run(Sub() UpdatePreparer.CleanUpdateFolder(folder))
    End Sub

    ''' <summary>
    ''' 終了してよいか（02 §11.3 の 7）。止めるわけがあれば返す（何も閉じない）。配布フォルダへ写す前に確かめる（写した後で再起動が止まらないように。§11.5）。
    ''' </summary>
    Friend Shared Function RestartBlocker() As String
        Dim host As HostForm = My.Application.Host
        If host Is Nothing OrElse host.IsDisposed Then Return "MarkdownExplorer を終了できませんでした。"
        Return host.UpdateCloseBlocker()
    End Function

    ''' <summary>
    ''' [再起動して更新]（02 §11.3 の 7・8）。終了できないわけがあれば返す（何も閉じない）。なければ Nothing を返し、ウィンドウを閉じて更新用の exe に渡す。
    ''' </summary>
    Friend Shared Function RestartToUpdate(dialog As UpdateForm, prepared As PreparedUpdate) As String
        Try
            Return BeginRestart(prepared)
        Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IO.IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
            AppServices.Log.Write(LogLevel.Warning, "再起動して更新を始められなかった", ex)
            Return "再起動して更新を始められませんでした（" & ex.Message & "）。"
        End Try
    End Function

    Private Shared Function BeginRestart(prepared As PreparedUpdate) As String
        Dim host As HostForm = My.Application.Host
        If host Is Nothing OrElse host.IsDisposed Then Return "MarkdownExplorer を終了できませんでした。"
        ' 終了してよいか（未保存の変更・保存の途中・入力欄・PDF・ファイル操作・設定の未適用と適用中）。あれば何も閉じない
        Dim problem As String = host.UpdateCloseBlocker()
        If problem IsNot Nothing Then Return problem
        Dim updater As String = IO.Path.Combine(prepared.PackageRoot, UpdatePackage.UpdaterExeName)
        If Not IO.File.Exists(updater) Then Return "更新用の exe が見つかりません: " & updater
        Dim folder As String = AppDomain.CurrentDomain.BaseDirectory.TrimEnd("\"c)
        Dim reopen As String = host.LastActiveLocation()
        Dim arguments As New List(Of String)()
        Using current As Process = Process.GetCurrentProcess()
            arguments.Add("--pid=" & current.Id.ToString(Globalization.CultureInfo.InvariantCulture))
            arguments.Add("--started=" & current.StartTime.ToUniversalTime().Ticks.ToString(Globalization.CultureInfo.InvariantCulture))
        End Using
        arguments.Add("--data-mutex=" & AppServices.Paths.DataLockName)
        arguments.Add("--update-mutex=" & UpdateMark.MutexName(folder))
        arguments.Add("--args-file=" & UpdateMark.ArgsFile(folder))
        arguments.Add("--source=" & prepared.PackageRoot)
        arguments.Add("--target=" & folder)
        arguments.Add("--data=" & AppServices.Paths.Root)
        arguments.Add("--from=" & UpdateCheck.VersionText(CurrentVersion))
        arguments.Add("--to=" & UpdateCheck.VersionText(prepared.Version))
        If reopen IsNot Nothing Then arguments.Add("--open=" & reopen)
        ' 戻せなかったときの案内に使う（02 §11.5。0.9.5 までの更新用の exe は知らない引数を無視する）
        If prepared.Release.IsFromFolder Then arguments.Add("--package-from=" & prepared.Release.PackageFolder)
        AppServices.Log.Write(LogLevel.Info, "再起動して更新する: " & UpdateCheck.VersionText(CurrentVersion) & " → " & UpdateCheck.VersionText(prepared.Version))
        If Not host.CloseForUpdate(updater, MarkdownExplorer.Update.CommandLineText.Join(arguments), reopen) Then
            Return "閉じられないウィンドウがあったので、更新をやめました。"
        End If
        Return Nothing
    End Function

    ''' <summary>
    ''' 起動時の片付けと知らせ（02 §11.3 の 10・11、§11.4。04 §10.1）。ホストが最初のウィンドウを開いた後に呼ぶ（プロセスで 1 回）。更新中の印が持たれていれば何もしない。
    ''' 置き換えの記録が残っていれば（途中で止まった）知らせて名前を替え、<c>journal-*.txt</c> がなければ exe のあるフォルダの一時のファイルを消し、<c>update\</c> の
    ''' 残りを消す（I/O は UI スレッドの外）。<c>--updated-from=</c>・<c>--update-failed</c> の起動なら、ステータスバーに結果を出す。
    ''' </summary>
    Friend Shared Async Sub StartStartupMaintenance()
        Try
            Dim folder As String = AppDomain.CurrentDomain.BaseDirectory.TrimEnd("\"c)
            Dim updateFolder As String = AppServices.Paths.UpdateFolder
            Dim journal As String = AppServices.Paths.UpdateJournalFile
            Dim interrupted As Boolean = Await Task.Run(Function() CleanUpAfterUpdate(folder, updateFolder, journal))
            Dim launch As Core.Startup.LaunchRequest = AppServices.StartupLaunch
            Dim host As HostForm = My.Application.Host
            If host Is Nothing OrElse host.IsDisposed Then Return
            If launch IsNot Nothing AndAlso launch.UpdatedFrom IsNot Nothing Then
                AppServices.Log.Write(LogLevel.Info, "更新した: " & launch.UpdatedFrom & " → " & UpdateCheck.VersionText(CurrentVersion))
                host.ShowStatusMessage(UpdateCheck.VersionText(CurrentVersion) & " に更新しました（" & launch.UpdatedFrom & " から）")
            ElseIf launch IsNot Nothing AndAlso launch.UpdateFailed Then
                host.ShowStatusMessage("更新できませんでした（ログを確認してください）")
            End If
            If interrupted Then
                ' 取得元が配布フォルダなら、配布フォルダの zip を案内する（02 §11.5）
                Dim source As UpdateSource = UpdateSource.FromSettings()
                Dim packageFolder As String = If(source.FromFolder, Core.Settings.GeneralSettings.NormalizeUpdateFolder(source.Folder), Nothing)
                MessageBox.Show(host.LastActiveAppWindow(),
                                "前回の更新が途中で止まりました。動かないときは、" & UpdatePreparer.ManualInstallText(packageFolder) & vbCrLf &
                                "（置き換える前のファイルは exe のあるフォルダに *.old-update の名前で残っています）" & vbCrLf & vbCrLf & folder,
                                "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "起動時の更新の片付けの途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 起動時の片付け（UI スレッドの外）。置き換えの途中で止まった記録があれば名前を替えて True を返す（そのときは exe のあるフォルダの一時のファイルを残す）。
    ''' </summary>
    Friend Shared Function CleanUpAfterUpdate(folder As String, updateFolder As String, journal As String) As Boolean
        If UpdateMark.IsHeld(folder) Then Return False
        Dim interrupted As Boolean = False
        If IO.File.Exists(journal) Then
            Dim kept As String = IO.Path.Combine(updateFolder, "journal-" & DateTime.Now.ToString("yyyyMMdd-HHmmss", Globalization.CultureInfo.InvariantCulture) & ".txt")
            ' 途中で止まった。名前を替えられなくても知らせ、一時のファイルは残す（次の起動でまた名前を替える）
            interrupted = True
            Try
                IO.File.Move(journal, kept)
                AppServices.Log.Write(LogLevel.Warning, "前回の更新が途中で止まっていた（記録を " & kept & " に残した）")
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppServices.Log.Write(LogLevel.Warning, "前回の更新の記録の名前を替えられなかった（次の起動でまた試す）: " & journal, ex)
            End Try
        End If
        Dim hasInterruptedRecord As Boolean = interrupted OrElse (IO.Directory.Exists(updateFolder) AndAlso IO.Directory.EnumerateFiles(updateFolder, "journal-*.txt").Any())
        If Not hasInterruptedRecord Then
            ' 途中で止まった記録がなければ、exe のあるフォルダの一時のファイル（前の更新の退避・写しかけ）を消す（記録があれば、知らせで案内したので残す）
            Try
                For Each pattern As String In {"*.old-update", "*.new-update"}
                    For Each leftover As String In IO.Directory.EnumerateFiles(folder, pattern, IO.SearchOption.AllDirectories)
                        Try
                            IO.File.Delete(leftover)
                        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                            AppServices.Log.Write(LogLevel.Warning, "更新の一時のファイルを消せなかった（次の起動で消す）: " & leftover, ex)
                        End Try
                    Next
                Next
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppServices.Log.Write(LogLevel.Warning, "exe のあるフォルダを読めなかった（更新の一時のファイルを片付けない）: " & folder, ex)
            End Try
        End If
        UpdatePreparer.CleanUpdateFolder(updateFolder)
        Return interrupted
    End Function

    ''' <summary>ダイアログが閉じた。</summary>
    Friend Shared Sub DialogClosed(dialog As UpdateForm)
        If _dialog Is dialog Then _dialog = Nothing
    End Sub

    ''' <summary>
    ''' ダイアログを出す（基準のウィンドウの中央。ホストが見えるウィンドウとして数える）。copyFolder は、GitHub から更新するときに zip を写す配布フォルダ
    ''' （なければ Nothing。配布フォルダのリリースでは使わない。02 §11.5）。
    ''' </summary>
    Private Shared Sub ShowDialog(release As ReleaseInfo, quiet As Boolean, reference As Form, copyFolder As String)
        Dim host As HostForm = My.Application.Host
        If host Is Nothing OrElse host.IsDisposed Then Return
        Dim dialog As New UpdateForm()
        dialog.Setup(release, CurrentVersion, quiet, If(release.IsFromFolder, Nothing, copyFolder))
        If reference IsNot Nothing AndAlso Not reference.IsDisposed Then
            Dim bounds As Rectangle = reference.Bounds
            dialog.Location = New Point(bounds.Left + Math.Max(0, (bounds.Width - dialog.Width) \ 2), bounds.Top + Math.Max(0, (bounds.Height - dialog.Height) \ 2))
        Else
            dialog.StartPosition = FormStartPosition.CenterScreen
        End If
        ' 開けたときだけ覚える（開けなければ、ホストがウィンドウを破棄して例外を返す）
        host.OpenWindow(dialog, activate:=Not quiet)
        _dialog = dialog
    End Sub

    ' ---- ほかのダイアログを出しているか（起動時の知らせを、その後に出すため） ----

    Private Delegate Function EnumThreadWindowsProc(hwnd As IntPtr, lParam As IntPtr) As Boolean

    <DllImport("user32.dll")>
    Private Shared Function EnumThreadWindows(threadId As Integer, callback As EnumThreadWindowsProc, lParam As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Private Shared Function GetClassName(hwnd As IntPtr, name As StringBuilder, count As Integer) As Integer
    End Function

    <DllImport("user32.dll")>
    Private Shared Function IsWindowVisible(hwnd As IntPtr) As Boolean
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GetCurrentThreadId() As Integer
    End Function

    ''' <summary>
    ''' UI スレッドに、モーダルのフォーム（関連付けの確かめなど）か、メッセージボックス（クラス <c>#32770</c>）が出ているか。UI スレッドで呼ぶ。
    ''' </summary>
    Private Shared Function OtherDialogIsOpen() As Boolean
        If Application.OpenForms.Cast(Of Form)().Any(Function(form) form.Modal AndAlso form.Visible) Then Return True
        Dim found As Boolean = False
        EnumThreadWindows(GetCurrentThreadId(),
                          Function(hwnd, lParam)
                              If IsWindowVisible(hwnd) Then
                                  Dim name As New StringBuilder(64)
                                  GetClassName(hwnd, name, name.Capacity)
                                  If name.ToString() = "#32770" Then
                                      found = True
                                      Return False
                                  End If
                              End If
                              Return True
                          End Function, IntPtr.Zero)
        Return found
    End Function

End Class
