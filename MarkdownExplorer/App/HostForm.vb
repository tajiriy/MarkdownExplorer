Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Startup
Imports MarkdownExplorer.Platform

''' <summary>
''' 常に非表示のメインフォーム（04 §10、M1-08a。技術検証 T8 の M0-33・M0-34）。
''' アプリの寿命と、2 つ目の起動からの要求の受け口だけを受け持つ。見えるウィンドウ（エクスプローラ・ビューワ）はこのフォームが開いて数え、
''' 最後の見えるウィンドウが閉じたら（保存〔M1-58〕を終えてから）自分を閉じて、アプリを終える。
''' このフォームは <see cref="Application.OpenForms"/> に入るので、OpenForms を順に見る処理では除く。
''' </summary>
Public Class HostForm

    Private ReadOnly _windows As New List(Of Form)()

    ''' <summary>ホスト自身が閉じる途中で、見えるウィンドウを閉じている間は True（そのときは Window_FormClosed からホストを閉じ直さない）。</summary>
    Private _closingWindows As Boolean

    ''' <summary>開いている見えるウィンドウ（順に見るときは写しを使う。閉じると減るため）。</summary>
    Friend ReadOnly Property Windows As IReadOnlyList(Of Form)
        Get
            Return _windows.ToArray()
        End Get
    End Property

    ''' <summary>表示しようとしても非表示のままにする。ハンドルは作る（2 つ目の起動の要求を、このフォームのスレッドで受けるため）。</summary>
    Protected Overrides Sub SetVisibleCore(value As Boolean)
        If Not IsHandleCreated Then CreateHandle()
        MyBase.SetVisibleCore(False)
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ' 最初のウィンドウは、メッセージのループが回り始めてから開く
        BeginInvoke(New Action(AddressOf OpenFirstWindow))
    End Sub

    Private Sub OpenFirstWindow()
        Try
            ' 起動の引数で開くものを決める（02 §1・§9。M2-56）。起動時に解釈したもの（相対パスは、この起動の今のフォルダで解いた）
            ' 起動時に解釈できていないのは想定外（ApplicationEvents が必ず先に解釈する）。今のフォルダは起動時に exe のフォルダへ替えたので、ここで引数を解くと
            ' 相対パスを exe のフォルダで読んでしまう。引数なしで開く（M4-319 の残り。M4-327）
            Dim request As LaunchRequest = If(AppServices.StartupLaunch,
                                              LaunchArguments.Parse(Enumerable.Empty(Of String)(), AppDomain.CurrentDomain.BaseDirectory,
                                                                    AppServices.Settings.General.MarkdownExtensions))
            HandleLaunch(request, firstLaunch:=True)
            ' 知らせ（開けないパス）を出している間に、ほかの経路で閉じた
            If IsDisposed Then Return
            ' 最初のウィンドウを開くまでに、2 つ目の起動から届いた要求（M2-55）
            _started = True
            Dim pending As LaunchRequest() = _pendingLaunches.ToArray()
            _pendingLaunches.Clear()
            For Each queued As LaunchRequest In pending
                HandleLaunch(queued, firstLaunch:=False)
                If IsDisposed Then Return
            Next
            ' 何も開けなかった（開けなかった旨は、それぞれの開く処理が知らせた）。見えるものがないプロセスを残さない
            If _windows.Count = 0 AndAlso _launchesInProgress = 0 Then
                Close()
                Return
            End If
            OfferPinRestore()
        Catch ex As Exception
            ' 最初のウィンドウを開けないと、見えるものが何もないプロセスが残り、単一インスタンスの受け口も塞ぐ。記録して知らせ、アプリを終える
            AppServices.Log.Write(LogLevel.Error, "最初のウィンドウを開けなかった", ex)
            Dim logFolder As String = If(AppServices.Paths Is Nothing, Nothing, AppServices.Paths.LogsFolder)
            MessageBox.Show(ErrorReport.UserMessage(ex, True, logFolder), "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Error)
            If _windows.Count = 0 Then Close()
        End Try
    End Sub

    ''' <summary>
    ''' 起動時に app.db が壊れていて作り直したなら、バックアップからピン・グループを戻すかを確かめる（04 §11、M1-77a）。app.db を開き終えるのを待ち、
    ''' バックアップを探すのと戻すのは UI スレッドの外で行う。確かめるのは UI スレッドで（最初のウィンドウの上に出す）。
    ''' </summary>
    Private Async Sub OfferPinRestore()
        Dim startup As AppServices.QuickAccessStartup
        Dim backup As PinBackup
        Try
            startup = Await AppServices.QuickAccess
            If startup.Pins Is Nothing OrElse startup.OpenResult Is Nothing Then Return
            backup = Await Task.Run(Function() PinRecovery.FindRestorable(startup.OpenResult, startup.Pins, startup.Backups))
        Catch ex As Exception
            ' 探す段階で失敗したら、確かめずに記録だけする（利用者は戻すことを選んでいない）
            AppServices.Log.Write(LogLevel.Error, "ピン・グループを戻せるバックアップを探せなかった", ex)
            Return
        End Try
        If backup Is Nothing Then Return
        ' 待っている間に最初のウィンドウが閉じた（アプリが終わりかけている）なら、確かめない
        ' ウィンドウを開いている途中（まだ _windows に入っていない）なら、開き終えるのを待つ（捨てると、二度と確かめない。B-FS-04。M4-327）
        Dim owner As Form = _windows.FirstOrDefault(Function(window) Not window.IsDisposed)
        Dim waited As Integer = 0
        While owner Is Nothing AndAlso _launchesInProgress > 0 AndAlso waited < 50 AndAlso Not IsDisposed
            Await Task.Delay(200)
            waited += 1
            owner = _windows.FirstOrDefault(Function(window) Not window.IsDisposed)
        End While
        If owner Is Nothing OrElse owner.IsDisposed Then
            AppServices.Log.Write(LogLevel.Warning, "ピン・グループを戻すかを確かめる前にウィンドウが閉じた: " & backup.Path)
            Return
        End If
        Try
            Dim answer As DialogResult = MessageBox.Show(owner,
                "ピン・グループのデータベース（app.db）が壊れていたため、作り直しました。" & vbCrLf &
                "バックアップ（" & backup.Export.ExportedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Globalization.CultureInfo.CurrentCulture) &
                "、ピン " & backup.PinCount.ToString(Globalization.CultureInfo.CurrentCulture) & " 件）から、ピン・グループを戻しますか？" & vbCrLf & vbCrLf &
                "壊れたファイルは次の名前で残しています。" & vbCrLf & startup.OpenResult.BrokenCopyPath,
                "MarkdownExplorer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
            If answer <> DialogResult.Yes Then
                AppServices.Log.Write(LogLevel.Info, "ピン・グループをバックアップから戻さなかった（利用者が選んだ）: " & backup.Path)
                Return
            End If
            Dim restored As Integer = Await Task.Run(Function() PinRecovery.Restore(startup.Pins, backup))
            AppServices.Log.Write(LogLevel.Info, "ピン・グループをバックアップから戻した（ピン " & restored.ToString(Globalization.CultureInfo.InvariantCulture) & " 件）: " & backup.Path)
        Catch ex As Exception
            ' 戻すことを選んだ後に失敗した。記録して知らせる
            AppServices.Log.Write(LogLevel.Error, "ピン・グループをバックアップから戻せなかった", ex)
            Dim visible As Form = _windows.FirstOrDefault(Function(window) Not window.IsDisposed)
            MessageBox.Show(visible, "ピン・グループをバックアップから戻せませんでした。" & vbCrLf & vbCrLf & ex.Message,
                            "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>
    ''' 新しいエクスプローラウィンドウで folder を開く（M1-24。Ctrl+N・中クリック）。開けなかったら記録して知らせる
    ''' （ほかのウィンドウは開いたままなので、アプリは止めない）。configure は、開く前にウィンドウに当てる設定（エクスプローラウィンドウから開くときの
    ''' ペイン。M4-174）。
    ''' </summary>
    Friend Sub OpenExplorerWindow(folder As String, Optional opener As Form = Nothing, Optional source As NavigationSource = NavigationSource.None,
                                  Optional selectName As String = Nothing, Optional allowArchive As Boolean = True,
                                  Optional configure As Action(Of ExplorerForm) = Nothing)
        ' ホストが閉じる途中（見えるウィンドウを閉じている間）は開かない
        If _closingWindows OrElse IsDisposed Then Return
        Try
            ' 最初のフォルダは、開いた元の種類で利用として数える（M1-91。Ctrl+N は数えない）。selectName は、そのフォルダで選ぶ項目（M2-49）
            ' allowArchive が False（起動の引数）なら、zip の中のパスは見つからないパスと同じに扱う（02 §5.6。M4-106）
            Dim window As New ExplorerForm() With {.InitialFolder = folder, .PlacementSource = opener, .InitialSource = source, .InitialSelection = selectName,
                                                   .InitialAllowsArchive = allowArchive}
            If configure IsNot Nothing Then configure(window)
            OpenWindow(window)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "新しいウィンドウを開けなかった: " & folder, ex)
            Dim logFolder As String = If(AppServices.Paths Is Nothing, Nothing, AppServices.Paths.LogsFolder)
            MessageBox.Show(ErrorReport.UserMessage(ex, False, logFolder), "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>
    ''' 設定ウィンドウを開く（02 §10、M1-99。Ctrl+,・⚙）。1 つだけ開き、開いていれば前に出す。見えるウィンドウとして数える（設定ウィンドウだけが
    ''' 残っているときは終了しない。04 §10）。開けなかったら記録して知らせる。
    ''' </summary>
    Friend Sub OpenSettingsWindow(Optional ruleTarget As String = Nothing)
        If _closingWindows OrElse IsDisposed Then Return
        Dim existing As SettingsForm = _windows.OfType(Of SettingsForm)().FirstOrDefault(Function(window) Not window.IsDisposed)
        If existing IsNot Nothing Then
            If existing.WindowState = FormWindowState.Minimized Then Platform.NativeMethods.ShowWindow(existing.Handle, Platform.NativeMethods.SW_RESTORE)
            existing.Activate()
            ' 右クリックの「索引から除外...」なら、ルールの入力欄に入れる（M3-26b）
            If ruleTarget IsNot Nothing Then existing.ShowRuleDraft(ruleTarget)
            Return
        End If
        Try
            Dim window As New SettingsForm()
            OpenWindow(window)
            If ruleTarget IsNot Nothing AndAlso Not window.IsDisposed Then window.ShowRuleDraft(ruleTarget)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "設定ウィンドウを開けなかった", ex)
            Dim logFolder As String = If(AppServices.Paths Is Nothing, Nothing, AppServices.Paths.LogsFolder)
            MessageBox.Show(ErrorReport.UserMessage(ex, False, logFolder), "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>
    ''' path の独自スタイルのスタイルエディタが開いていれば、前に出して True を返す（ファイルごとに 1 つ。02 §7.8.1。M4-140）。
    ''' </summary>
    Friend Function ShowStyleEditor(path As String) As Boolean
        Dim existing As StyleEditorForm = _windows.OfType(Of StyleEditorForm)().FirstOrDefault(
            Function(window) Not window.IsDisposed AndAlso String.Equals(window.StylePath, path, StringComparison.OrdinalIgnoreCase))
        If existing Is Nothing Then Return False
        ShowInFront(existing)
        Return True
    End Function

    ''' <summary>次に開くスタイルエディタの見本のプロファイルの番号（開いているスタイルエディタが使っていない、1 から数えて最も小さい数。04 §7.5）。</summary>
    Friend Function NextStyleEditorProfile() As Integer
        Dim used As New HashSet(Of Integer)(_windows.OfType(Of StyleEditorForm)().Where(Function(window) Not window.IsDisposed).
                                                Select(Function(window) window.ProfileNumber))
        Dim number As Integer = 1
        While used.Contains(number)
            number += 1
        End While
        Return number
    End Function

    ''' <summary>スタイルエディタを見えるウィンドウとして開いて数える（M4-140）。ホストが閉じる途中なら開かない。開けなかったら記録して知らせる。</summary>
    Friend Sub OpenStyleEditor(window As StyleEditorForm)
        If _closingWindows OrElse IsDisposed Then
            window.Dispose()
            Return
        End If
        Try
            OpenWindow(window)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "スタイルエディタを開けなかった", ex)
            Dim logFolder As String = If(AppServices.Paths Is Nothing, Nothing, AppServices.Paths.LogsFolder)
            MessageBox.Show(ErrorReport.UserMessage(ex, False, logFolder), "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>見えるウィンドウ（アクティブになった順。最後が、最後にアクティブだったもの。02 §7.3 のビューワ・エクスプローラの使い回し。M2-39・M2-40）。</summary>
    Private ReadOnly _activation As New List(Of Form)()

    ''' <summary>
    ''' Markdown をビューワで開く（02 §7.3。M2-39）。既定では、最後にアクティブだったビューワで開き（履歴に積み、戻るで前の文書に戻れる）、前に出す。
    ''' ビューワがない・newWindow のとき・ウィンドウを使い回さない設定（M2-50a）のときは、新しいビューワを開く。fragment は文書の中の見出し（リンクの <c>#</c> の後。M2-40）。開けなかったら記録して
    ''' 知らせる。大きい文書の確かめ（<see cref="ConfirmLargeDocument"/>）は、呼び出し側が行う。
    ''' </summary>
    Friend Sub OpenViewer(path As String, Optional newWindow As Boolean = False, Optional fragment As String = Nothing,
                          Optional highlightTerms As IReadOnlyList(Of String) = Nothing, Optional allowArchive As Boolean = True)
        If String.IsNullOrEmpty(path) Then Return
        ShowInViewer(path, newWindow, Sub(viewer) viewer.OpenDocument(path, fragment, highlightTerms, allowArchive),
                     Function() New ViewerForm() With {.InitialDocument = path, .InitialFragment = fragment, .InitialHighlightTerms = highlightTerms,
                                                       .InitialAllowsArchive = allowArchive})
    End Sub

    ''' <summary>
    ''' フォルダをビューワで開く（エクスプローラの右クリックの「ビューワで開く」。02 §7.3。M4-101）。使うビューワは <see cref="OpenViewer"/> と同じ（最後に
    ''' アクティブだったビューワ。ないとき・使い回さない設定なら新しいビューワ）。ビューワは、ファイルパネルの根をそのフォルダにし、README.md か先頭の
    ''' Markdown を出す。
    ''' </summary>
    Friend Sub OpenViewerFolder(folder As String)
        If String.IsNullOrEmpty(folder) Then Return
        ShowInViewer(folder, False, Sub(viewer) viewer.OpenFolder(folder), Function() New ViewerForm() With {.InitialFolder = folder})
    End Sub

    ''' <summary>
    ''' ビューワで開く（<see cref="OpenViewer"/>・<see cref="OpenViewerFolder"/> の共通の部分。02 §7.3）。newWindow でなく、ウィンドウを使い回す設定（M2-50a）で、
    ''' 使い回せるビューワがあれば、そのビューワで open して前に出す。なければ create で作ったビューワを開く（ほかのビューワを開いていれば、その大きさを
    ''' 引き継いで少しずらす。M2-51）。開けなかったら記録して知らせる。target は記録に使う。
    ''' </summary>
    Private Sub ShowInViewer(target As String, newWindow As Boolean, open As Action(Of ViewerForm), create As Func(Of ViewerForm))
        If _closingWindows OrElse IsDisposed Then Return
        If Not AppServices.Settings.General.ReuseViewerWindow Then newWindow = True
        Dim viewer As ViewerForm = If(newWindow, Nothing, LastActive(Of ViewerForm)(Function(candidate) candidate.CanShowDocuments))
        If viewer IsNot Nothing Then
            open(viewer)
            ShowInFront(viewer)
            Return
        End If
        Try
            ' ほかのビューワを開いていれば、その大きさを引き継いで少しずらして出す（重ならないように。M2-51）
            Dim window As ViewerForm = create()
            window.PlacementSource = LastActive(Of ViewerForm)(Function(candidate) True)
            OpenWindow(window)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "ビューワを開けなかった: " & target, ex)
            Dim logFolder As String = If(AppServices.Paths Is Nothing, Nothing, AppServices.Paths.LogsFolder)
            MessageBox.Show(ErrorReport.UserMessage(ex, False, logFolder), "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>
    ''' 大きい文書（10MB を超える。02 §6.1）をビューワで開く前に確かめる（owner の上に出す。既定は「いいえ」）。開いてよければ True。size は一覧・索引・
    ''' 属性の大きさ。
    ''' </summary>
    Friend Shared Function ConfirmLargeDocument(owner As IWin32Window, path As String, size As Long) As Boolean
        If Not Core.Viewer.ViewerDocument.NeedsConfirmation(size) Then Return True
        Return MessageBox.Show(owner, Core.Viewer.ViewerDocument.ConfirmText(Core.FileSystem.FolderPath.GetName(path), size), "ビューワで開く",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) = DialogResult.Yes
    End Function

    ''' <summary>
    ''' ビューワからエクスプローラウィンドウを開く（フォルダ・その他のファイルへのリンク、「ファイルの場所を開く」。02 §7.3。M2-40）。最後にアクティブだった
    ''' エクスプローラウィンドウを folder へ移し（selectName があれば、その項目を選ぶ）、前に出す。なければ新しく開き、その項目を選ぶ（M2-49）。newWindow
    ''' （リンクの中クリックなど）なら、新しいウィンドウで場所を開くだけ。
    ''' </summary>
    Friend Sub ShowInExplorer(folder As String, Optional selectName As String = Nothing, Optional newWindow As Boolean = False)
        If _closingWindows OrElse IsDisposed OrElse String.IsNullOrEmpty(folder) Then Return
        Dim explorer As ExplorerForm = If(newWindow, Nothing, LastActive(Of ExplorerForm)(Function(candidate) candidate.CanReuse))
        If explorer Is Nothing Then
            OpenExplorerWindow(folder, Nothing, NavigationSource.List, If(newWindow, Nothing, selectName))
            Return
        End If
        ShowInFront(explorer)
        explorer.ShowLocation(folder, selectName)
    End Sub

    ''' <summary>最後にアクティブだった T のウィンドウのうち、usable を満たすもの（なければ Nothing）。</summary>
    Private Function LastActive(Of T As Form)(usable As Func(Of T, Boolean)) As T
        For index As Integer = _activation.Count - 1 To 0 Step -1
            Dim candidate As T = TryCast(_activation(index), T)
            If candidate IsNot Nothing AndAlso Not candidate.IsDisposed AndAlso usable(candidate) Then Return candidate
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' ウィンドウを前に出す（最小化されていれば、最小化の前の状態〔最大化を含む〕に戻す）。2 つ目の起動のときは、前面に出す制限で、タスクバーの点滅だけに
    ''' なることがある（07 §3 #7）。
    ''' </summary>
    Private Shared Sub ShowInFront(window As Form)
        If window.WindowState = FormWindowState.Minimized Then Platform.NativeMethods.ShowWindow(window.Handle, Platform.NativeMethods.SW_RESTORE)
        window.Activate()
    End Sub

    ''' <summary>ウィンドウがアクティブになった（使い回す順の最後へ回す）。</summary>
    Private Sub Window_Activated(sender As Object, e As EventArgs)
        Dim window As Form = DirectCast(sender, Form)
        _activation.Remove(window)
        _activation.Add(window)
    End Sub

    ''' <summary>
    ''' 見えるウィンドウを開いて数える。開けなかったら数えず、ウィンドウを破棄する（例外は呼び出し側へ）。activate が False なら、前に出すがアクティブにしない
    ''' （起動時の更新の知らせ。ウィンドウの <c>ShowWithoutActivation</c> と合わせて使う。02 §11.2）。
    ''' </summary>
    Friend Sub OpenWindow(window As Form, Optional activate As Boolean = True)
        AddHandler window.FormClosed, AddressOf Window_FormClosed
        AddHandler window.Activated, AddressOf Window_Activated
        Try
            window.Show()
        Catch
            RemoveHandler window.FormClosed, AddressOf Window_FormClosed
            RemoveHandler window.Activated, AddressOf Window_Activated
            _activation.Remove(window)
            ' Load の途中まで作った監視やアイコンのスレッドなどを残さない
            window.Dispose()
            Throw
        End Try
        _windows.Add(window)
        If activate Then
            If Not _activation.Contains(window) Then _activation.Add(window)
            window.Activate()
        End If
        ' 最初のウィンドウを開いたら、関連付けの exe の違いを確かめる（起動で 1 回。M2-61）。更新の確認（設定が ON のとき）も始める（02 §11.1。M4-65）
        If Not _associationChecked Then
            _associationChecked = True
            CheckAssociationLater()
            UpdateCoordinator.StartStartupMaintenance()
            UpdateCoordinator.StartStartupCheck()
            ' 前の起動の一時フォルダ（zip の中の項目を取り出したものなど）を片付ける（04 §15。M4-107）
            AppServices.StartTempCleanup()
        End If
    End Sub

    ''' <summary>最後にアクティブだったエクスプローラかビューワのステータスバーに出す（更新の結果。02 §11.3 の 10）。</summary>
    Friend Sub ShowStatusMessage(message As String)
        Dim window As Form = LastActiveAppWindow()
        If TypeOf window Is ExplorerForm Then DirectCast(window, ExplorerForm).MessageLabel.Text = message
        If TypeOf window Is ViewerForm Then DirectCast(window, ViewerForm).MessageLabel.Text = message
    End Sub

    ' ---- 再起動して更新（02 §11.3 の 7・8。04 §10.1。M4-67） ----

    ''' <summary>終了したら起動する更新用の exe とその引数（Nothing なら更新しない）。</summary>
    Private _updateOnExit As Tuple(Of String, String)

    ''' <summary>更新用の exe を起動できなかったときに開き直すフォルダか文書（なければエクスプローラ）。</summary>
    Private _updateReopen As String

    ''' <summary>確かめなしに閉じてよいか（開いているウィンドウのどれかが閉じられないなら、そのわけ。なければ Nothing）。</summary>
    Friend Function UpdateCloseBlocker() As String
        For Each window As Form In _windows
            Dim problem As String = Nothing
            If TypeOf window Is ViewerForm Then
                problem = DirectCast(window, ViewerForm).UpdateCloseBlocker()
            ElseIf TypeOf window Is ExplorerForm Then
                problem = DirectCast(window, ExplorerForm).UpdateCloseBlocker()
            ElseIf TypeOf window Is SettingsForm Then
                problem = DirectCast(window, SettingsForm).UpdateCloseBlocker()
            ElseIf TypeOf window Is StyleEditorForm Then
                problem = DirectCast(window, StyleEditorForm).UpdateCloseBlocker()
            End If
            If problem IsNot Nothing Then Return problem
        Next
        Return Nothing
    End Function

    ''' <summary>最後にアクティブだったエクスプローラのフォルダか、ビューワの文書（なければ Nothing。新しい版で開き直す）。</summary>
    Friend Function LastActiveLocation() As String
        Dim window As Form = LastActiveAppWindow()
        Dim location As String = Nothing
        If TypeOf window Is ViewerForm Then location = DirectCast(window, ViewerForm).CurrentDocument
        ' zip の中なら、zip のあるフォルダ（起動の引数では zip の中を開けない。02 §5.6。M4-106）
        If TypeOf window Is ExplorerForm Then location = DirectCast(window, ExplorerForm).RestorableFolder
        Return If(String.IsNullOrEmpty(location), Nothing, location)
    End Function

    ''' <summary>
    ''' 更新のために、開いているウィンドウを確かめなしにすべて閉じる（呼ぶ前に <see cref="UpdateCloseBlocker"/> で確かめておく）。最後のウィンドウが閉じて保存を終えたら、
    ''' 更新用の exe を起動してから終える（<see cref="CloseAfterSave"/>）。閉じきれなかったら（想定外）、更新をやめて False。
    ''' </summary>
    Friend Function CloseForUpdate(updaterExe As String, arguments As String, reopen As String) As Boolean
        _updateOnExit = Tuple.Create(updaterExe, arguments)
        _updateReopen = reopen
        AppServices.Log.Write(LogLevel.Info, "更新のためにウィンドウを閉じる")
        ' 更新のダイアログは最後に閉じる（ほかが閉じきれなかったときに、ダイアログでわけを出せるように）
        For Each window As Form In _windows.OrderBy(Function(candidate) TypeOf candidate Is UpdateForm).ToArray()
            window.Close()
        Next
        If _windows.Count = 0 Then Return True
        _updateOnExit = Nothing
        AppServices.Log.Write(LogLevel.Warning, "更新のために閉じきれないウィンドウがあったので、更新をやめた")
        Return False
    End Function

    ''' <summary>終了をやめたときに、更新もやめて知らせる（02 §11.3 の 8）。</summary>
    Private Sub CancelUpdateOnExit()
        If _updateOnExit Is Nothing Then Return
        _updateOnExit = Nothing
        AppServices.Log.Write(LogLevel.Info, "終了をやめたので、更新も取りやめた")
        MessageBox.Show("起動の要求が来たので、更新を取りやめました。設定の「今すぐ確かめる」から、もう一度更新できます。", "MarkdownExplorer の更新",
                        MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub

    ''' <summary>
    ''' 更新用の exe を起動する。起動できなければ（ポリシーで止められたなど）、更新をやめて覚えたフォルダか文書を開き直し、わけを出して False（閉じない）。
    ''' </summary>
    Private Function StartUpdater() As Boolean
        Dim update As Tuple(Of String, String) = _updateOnExit
        _updateOnExit = Nothing
        Try
            Dim info As New ProcessStartInfo(update.Item1, update.Item2) With {.UseShellExecute = False, .WorkingDirectory = IO.Path.GetDirectoryName(update.Item1)}
            Using started As Process = Process.Start(info)
            End Using
            AppServices.Log.Write(LogLevel.Info, "更新用の exe を起動した: " & update.Item1)
            Return True
        Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is InvalidOperationException
            AppServices.Log.Write(LogLevel.Warning, "更新用の exe を起動できなかった: " & update.Item1, ex)
            HandleNextInstance(If(_updateReopen Is Nothing, New String() {}, New String() {_updateReopen}))
            ' 取得元が配布フォルダなら、配布フォルダの zip を案内する（02 §11.5。B-UP-06）
            Dim source As UpdateSource = UpdateSource.FromSettings()
            Dim packageFolder As String = If(source.FromFolder, Core.Settings.GeneralSettings.NormalizeUpdateFolder(source.Folder), Nothing)
            MessageBox.Show("更新用の exe を起動できなかったので、更新しませんでした（" & ex.Message & "）。" & vbCrLf & vbCrLf &
                            UpdatePreparer.ManualInstallText(If(String.IsNullOrEmpty(packageFolder), Nothing, packageFolder)), "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return False
        End Try
    End Function

    ''' <summary>最後にアクティブだったエクスプローラかビューワ（なければ Nothing。更新の知らせを出す基準。02 §11.2）。</summary>
    Friend Function LastActiveAppWindow() As Form
        Return LastActive(Of Form)(Function(candidate) TypeOf candidate Is ExplorerForm OrElse TypeOf candidate Is ViewerForm)
    End Function

    ' ---- 関連付けの exe の違い（02 §9。M2-61） ----

    ''' <summary>この起動で、関連付けの exe の違いを確かめ始めた。</summary>
    Private _associationChecked As Boolean

    ''' <summary>最初のウィンドウを開いてから、関連付けを確かめるまでの間（起動の表示を急いでいる間は、レジストリを読まない。M2-57）。</summary>
    Private Shared ReadOnly AssociationCheckDelay As TimeSpan = TimeSpan.FromSeconds(2)

    ''' <summary>
    ''' 関連付けに登録されている exe が、実行中の exe と違えば（zip を別の場所に展開し直したときなど）、または同じでもアイコンが前の版のもの（M4-16）なら、
    ''' 登録し直すかを確かめる（02 §9）。「この exe では
    ''' 今後確認しない」を選んだら、その exe を設定に覚えてすぐ保存する。レジストリの読み書きは UI スレッドの外で行い、読めなければ記録だけする。
    ''' </summary>
    Private Async Sub CheckAssociationLater()
        Try
            Await Task.Delay(AssociationCheckDelay)
            If _closingWindows OrElse IsDisposed Then Return
            ' 設定ファイルを読めなかった起動では確かめない（「今後確認しない」を覚えられない。設定が壊れている起動で、さらに確かめを出さない）
            If Not AppServices.CanSaveSettings Then Return
            Dim exe As String = Application.ExecutablePath
            Dim registry As IUserRegistry = AssociationRegistry()
            Dim state As AssociationState
            Try
                state = Await Task.Run(Function() FileAssociation.GetState(registry))
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is IO.IOException
                AppServices.Log.Write(LogLevel.Warning, "関連付けの状態を読めなかったので、exe の違いを確かめない", ex)
                Return
            End Try
            Dim reason As AssociationUpdate = FileAssociation.UpdateNeeded(state, exe, AppServices.Settings.Association.IgnoredExePaths)
            If reason = AssociationUpdate.None Then Return
            Dim owner As Form = LastActive(Of Form)(Function(candidate) True)
            If owner Is Nothing OrElse _closingWindows OrElse IsDisposed Then Return
            If reason = AssociationUpdate.OtherExe Then
                AppServices.Log.Write(LogLevel.Info, "関連付けに別の exe が登録されている: " & state.RegisteredExePath & "（このアプリ: " & exe & "）")
            Else
                AppServices.Log.Write(LogLevel.Info, "関連付けのアイコンが前の版のもの: " & If(state.Icon, "（なし）"))
            End If
            Dim answer As DialogResult
            Dim dontAsk As Boolean
            Using dialog As New AssociationMismatchForm() With {.Reason = reason, .RegisteredExePath = If(state.RegisteredExePath, state.Command), .CurrentExePath = exe}
                answer = dialog.ShowDialog(owner)
                dontAsk = dialog.DontAskAgain
            End Using
            If answer = DialogResult.Yes Then
                Await ReregisterAsync(registry, exe, owner)
            ElseIf dontAsk Then
                AppServices.Settings.Association.IgnoredExePaths.Add(exe)
                AppServices.Log.Write(LogLevel.Info, "この exe では、関連付けの違いを今後確かめない: " & exe)
                Await AppServices.SaveSettingsAsync()
            End If
        Catch ex As Exception
            ' 想定外（記録して続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "関連付けの exe の違いを確かめる途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>関連付けを、実行中の exe で登録し直す（できなければ記録して知らせる）。</summary>
    Private Async Function ReregisterAsync(registry As IUserRegistry, exe As String, owner As Form) As Task
        Try
            Await Task.Run(
                Sub()
                    FileAssociation.Register(registry, exe)
                    If TypeOf registry Is UserRegistry Then UserRegistry.NotifyAssociationsChanged()
                End Sub)
            AppServices.Log.Write(LogLevel.Info, "関連付けを登録し直した: " & exe)
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is IO.IOException OrElse
                                   TypeOf ex Is ArgumentException
            AppServices.Log.Write(LogLevel.Error, "関連付けを登録し直せなかった: " & exe, ex)
            ShowReregisterFailure(owner, ex)
        Catch ex As Exception
            ' 想定外（シェルへの知らせの失敗など）。記録して知らせる
            AppServices.Log.Write(LogLevel.Error, "関連付けを登録し直す途中で想定外のエラー: " & exe, ex)
            ShowReregisterFailure(owner, ex)
        End Try
    End Function

    ''' <summary>登録し直せなかったことを知らせる（その間にウィンドウが閉じた〔アプリが終わりかけている〕なら、記録だけにする）。</summary>
    Private Shared Sub ShowReregisterFailure(owner As Form, ex As Exception)
        If owner.IsDisposed Then Return
        MessageBox.Show(owner, "関連付けを登録し直せませんでした。設定の「関連付け」から登録してください。" & vbCrLf & vbCrLf & ex.Message, "MarkdownExplorer",
                        MessageBoxButtons.OK, MessageBoxIcon.Error)
    End Sub

    ''' <summary>関連付けの読み書きに使うレジストリ（HKCU）。</summary>
    Private Shared Function AssociationRegistry() As IUserRegistry
#If DEBUG Then
        ' 動作確認用（Debug ビルドだけ）: 環境変数 MDEXPLORER_DEBUG_ASSOCIATED_EXE があれば、その exe が前の版で登録されている（アイコンは exe）ものとして、
        ' メモリの中だけで読み書きする（実際の HKCU を変えずに、確かめの画面を確かめる。実行中の exe なら前の版のアイコン、ほかの exe なら exe の違い。
        ' M2-61・M4-16）
        Dim pretended As String = Environment.GetEnvironmentVariable("MDEXPLORER_DEBUG_ASSOCIATED_EXE")
        If Not String.IsNullOrEmpty(pretended) Then Return New DebugAssociationRegistry(pretended)
#End If
        Return New UserRegistry()
    End Function

#If DEBUG Then
    ''' <summary>動作確認用（Debug ビルドだけ）: 開くコマンドと前の版のアイコン（exe）だけを持つ、メモリの中の HKCU（書き込みは捨てる）。</summary>
    Private NotInheritable Class DebugAssociationRegistry
        Implements IUserRegistry

        Private ReadOnly _command As String
        Private ReadOnly _icon As String

        Public Sub New(exePath As String)
            _command = FileAssociation.CommandFor(exePath)
            _icon = """" & exePath & """,0"
        End Sub

        Public Function GetString(key As String, name As String) As String Implements IUserRegistry.GetString
            If name.Length = 0 AndAlso key.EndsWith("\shell\open\command", StringComparison.OrdinalIgnoreCase) Then Return _command
            If name.Length = 0 AndAlso key.EndsWith("\DefaultIcon", StringComparison.OrdinalIgnoreCase) Then Return _icon
            Return Nothing
        End Function

        Public Function GetValueNames(key As String) As IReadOnlyList(Of String) Implements IUserRegistry.GetValueNames
            Return Nothing
        End Function

        Public Function GetSubKeyCount(key As String) As Integer Implements IUserRegistry.GetSubKeyCount
            Return -1
        End Function

        Public Sub SetString(key As String, name As String, value As String) Implements IUserRegistry.SetString
        End Sub

        Public Sub DeleteValue(key As String, name As String) Implements IUserRegistry.DeleteValue
        End Sub

        Public Sub DeleteKeyTree(key As String) Implements IUserRegistry.DeleteKeyTree
        End Sub

    End Class
#End If

    ' ---- 起動の引数（02 §1・§9。M2-55・M2-56） ----

    ''' <summary>最初の起動の引数を処理した（それまでに届いた 2 つ目の起動の要求は、待たせて後で処理する）。</summary>
    Private _started As Boolean

    ''' <summary>最初の起動の引数を処理する前に、2 つ目の起動から届いた要求。</summary>
    Private ReadOnly _pendingLaunches As New List(Of LaunchRequest)()

    ''' <summary>開く前に確かめている途中の、起動の引数の数（フォルダかファイルか・大きさ。その間は、ウィンドウがなくてもアプリを終えない）。</summary>
    Private _launchesInProgress As Integer

    ''' <summary>起動の引数の場所がフォルダかファイルかを確かめるのを待つ時間（切断した NAS で固まらないように）。</summary>
    Private Shared ReadOnly LocationProbeTimeout As TimeSpan = TimeSpan.FromSeconds(3)

    ''' <summary>起動の引数の Markdown の大きさを確かめるのを待つ時間（過ぎたら確かめずに開く。読み込みはビューワが時間を区切る）。</summary>
    Private Shared ReadOnly SizeProbeTimeout As TimeSpan = TimeSpan.FromSeconds(1)

    ''' <summary>
    ''' 2 つ目の起動の引数（実行ファイルを除いたもの）を受ける（M2-55）。2 つ目の今のフォルダは渡らないので、相対パスは開かない（02 §9）。最初の起動の
    ''' 引数を処理する前なら、待たせて後で処理する。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Sub HandleNextInstance(arguments As IEnumerable(Of String))
        Dim request As LaunchRequest = LaunchArguments.Parse(arguments, Nothing, AppServices.Settings.General.MarkdownExtensions)
        If Not _started Then
            _pendingLaunches.Add(request)
            Return
        End If
        HandleLaunch(request, firstLaunch:=False)
    End Sub

    ''' <summary>
    ''' 起動の引数で開く（02 §1・§9）。Markdown はビューワだけ（使い回すかは、ビューワから開くときと同じ。<c>--new-window</c> なら新しく）。フォルダ・ほかの
    ''' ファイルはエクスプローラ（使い回すのは最後にアクティブだったもの。ファイルなら、その場所で選ぶ）。指定がなければ、最後にアクティブだったエクスプローラを
    ''' 前に出し、なければ（最初の起動、ビューワだけが残っているときなど）起動時のフォルダのエクスプローラを開く（<c>--new-window</c> なら新しく開く。
    ''' 02 §3.1。M4-151）。開けないパスは、その旨を知らせる。
    ''' </summary>
    Private Sub HandleLaunch(request As LaunchRequest, firstLaunch As Boolean)
        If request.IgnoredArguments.Count > 0 Then
            AppServices.Log.Write(LogLevel.Info, If(request.IsDiagnostics, "診断用のコマンドは、起動中のアプリでは使わない: ", "起動の引数のうち使わなかったもの: ") &
                                                 String.Join(" ", request.IgnoredArguments))
        End If
        ' 2 つ目の起動の診断用のコマンドは、記録だけにする（ウィンドウを開かず、前にも出さない。M2-56）
        If request.IsDiagnostics AndAlso Not firstLaunch Then Return
        ' 開くものがないとき・開けないときに、代わりに起動時のフォルダのエクスプローラを開くか（見えるウィンドウが 1 つもなくならないように）
        Dim needsWindow As Boolean = firstLaunch OrElse (_windows.Count = 0 AndAlso _launchesInProgress = 0)
        Select Case request.Kind
            Case LaunchTargetKind.Markdown
                OpenLaunchedDocument(request.Path, request.NewWindow)
            Case LaunchTargetKind.Location
                OpenLocation(request.Path, request.NewWindow)
            Case LaunchTargetKind.Rejected
                AppServices.Log.Write(LogLevel.Warning, "起動の引数を開かなかった: " & request.Problem)
                If needsWindow Then OpenStartupExplorer()
                Dim owner As Form = LastActive(Of Form)(Function(candidate) True)
                MessageBox.Show(owner, request.Problem, "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Case Else
                ' 引数なしの起動は、エクスプローラを使いたいとき。ビューワなどほかのウィンドウだけなら、前に出さずにエクスプローラを開く（07 §1 の 405）
                Dim explorer As ExplorerForm = If(request.NewWindow, Nothing, LastActive(Of ExplorerForm)(Function(candidate) candidate.CanReuse))
                If explorer Is Nothing Then
                    OpenStartupExplorer()
                Else
                    ShowInFront(explorer)
                End If
        End Select
    End Sub

    ''' <summary>
    ''' 起動時のフォルダ（固定のフォルダか前回のフォルダ。02 §10、M3-41）のエクスプローラを開き、検索ボックスにフォーカスを置いて候補を出す
    ''' （02 §1・§3.1、M1-25a・M1-87）。
    ''' </summary>
    Private Sub OpenStartupExplorer()
        If _closingWindows OrElse IsDisposed Then Return
        Try
            OpenWindow(New ExplorerForm() With {.InitialFolder = AppServices.Settings.InitialFolder, .FocusSearchOnStart = True})
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "エクスプローラウィンドウを開けなかった", ex)
            Dim logFolder As String = If(AppServices.Paths Is Nothing, Nothing, AppServices.Paths.LogsFolder)
            MessageBox.Show(ErrorReport.UserMessage(ex, _windows.Count = 0, logFolder), "MarkdownExplorer", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>
    ''' 起動の引数のフォルダ・ほかのファイルを、エクスプローラで開く（一覧にフォーカスを置く。02 §3.1）。ファイルなら、その場所を開いて選ぶ（Markdown で
    ''' ないので、関連付けのアプリでは開かない）。フォルダかファイルかは UI スレッドの外で確かめ、確かめられなければ（ない・読めない・3 秒で返らない）フォルダ
    ''' として開く（開けなければ、エクスプローラが知らせる）。newWindow なら、エクスプローラを使い回さない。
    ''' </summary>
    Private Async Sub OpenLocation(path As String, newWindow As Boolean)
        _launchesInProgress += 1
        Try
            Dim probe As Task(Of Boolean?) = Task.Run(Function() ProbeIsFile(path))
            Dim isFile As Boolean = False
            If Await Task.WhenAny(probe, Task.Delay(LocationProbeTimeout)) Is probe Then
                isFile = (Await probe).GetValueOrDefault()
            Else
                AppServices.Log.Write(LogLevel.Info, "起動の引数の場所を確かめ終わらないので、フォルダとして開く: " & path)
            End If
            If _closingWindows OrElse IsDisposed Then Return
            Dim folder As String = If(isFile, FolderPath.GetParent(path), path)
            Dim selectName As String = If(isFile, FolderPath.GetName(path), Nothing)
            Dim explorer As ExplorerForm = If(newWindow, Nothing, LastActive(Of ExplorerForm)(Function(candidate) candidate.CanReuse))
            ' 起動の引数の zip の中のパスは、見つからないパスと同じに扱う（02 §5.6。M4-106）
            If explorer Is Nothing Then
                OpenExplorerWindow(folder, Nothing, NavigationSource.List, selectName, allowArchive:=False)
            Else
                ShowInFront(explorer)
                explorer.ShowLocation(folder, selectName, allowArchive:=False)
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "起動の引数の場所を開けなかった: " & path, ex)
        Finally
            ' Try の中の Return で抜けたときも、ここで確かめる
            _launchesInProgress -= 1
            CloseIfNothingOpened()
        End Try
    End Sub

    ''' <summary>
    ''' 起動の引数の Markdown をビューワで開く。大きい文書（10MB を超える）は、開く前に確かめる（02 §6.1。ほかの開き方と同じ）。大きさは UI スレッドの
    ''' 外で見て、1 秒で分からない・見られないときは確かめずに開く（読めなければ、ビューワが知らせる）。
    ''' </summary>
    Private Async Sub OpenLaunchedDocument(path As String, newWindow As Boolean)
        _launchesInProgress += 1
        Try
            Dim probe As Task(Of Long?) = Task.Run(Function() ProbeSize(path))
            Dim size As Long? = Nothing
            If Await Task.WhenAny(probe, Task.Delay(SizeProbeTimeout)) Is probe Then size = Await probe
            If _closingWindows OrElse IsDisposed Then Return
            If size.HasValue AndAlso Core.Viewer.ViewerDocument.NeedsConfirmation(size.Value) Then
                Dim owner As Form = LastActive(Of Form)(Function(candidate) True)
                If Not ConfirmLargeDocument(owner, path, size.Value) Then
                    AppServices.Log.Write(LogLevel.Info, "大きい文書なので、開くのをやめた: " & path)
                    Return
                End If
                If _closingWindows OrElse IsDisposed Then Return
            End If
            ' 起動の引数の zip の中のパスは、見つからないパスと同じに扱う（02 §5.6。M4-108a）
            OpenViewer(path, newWindow, allowArchive:=False)
            ' 関連付け（コマンドライン）から開いた文書も、利用として数える（02 §4.3。M2-62）。あると分かったものだけ（大きさを見られなかったものは数えない）
            If size.HasValue Then AppServices.RecordUsage(path, False)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "起動の引数の文書を開けなかった: " & path, ex)
        Finally
            ' Try の中の Return（開くのをやめた）で抜けたときも、ここで確かめる
            _launchesInProgress -= 1
            CloseIfNothingOpened()
        End Try
    End Sub

    ''' <summary>
    ''' 起動の引数を開き終えて、見えるウィンドウが 1 つもない（開けなかった・開くのをやめた・確かめている間に最後のウィンドウが閉じた）。見えるものがない
    ''' プロセスを残さない（保存してから終える）。最初の起動の引数を処理し終える前（<see cref="OpenFirstWindow"/> が確かめる）と、ホストが閉じる途中は、何もしない。
    ''' </summary>
    Private Sub CloseIfNothingOpened()
        If _closingWindows OrElse IsDisposed OrElse Not _started Then Return
        If _windows.Count = 0 AndAlso _launchesInProgress = 0 Then SaveAndClose(False)
    End Sub

    ''' <summary>path の大きさ（バイト）。見られなければ Nothing（記録する）。UI スレッドの外で呼ぶ。クラウドのみのファイルもダウンロードさせない（属性だけを見る）。</summary>
    Private Shared Function ProbeSize(path As String) As Long?
        Try
            Return New IO.FileInfo(LongPath.ToExtended(path)).Length
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is NotSupportedException
            ' ない・読めない・フォルダなど（想定内。ビューワが知らせる）
            AppServices.Log.Write(LogLevel.Info, "起動の引数の文書の大きさを見られなかった: " & path & "（" & ex.GetType().Name & "）")
            Return Nothing
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "起動の引数の文書の大きさを見られなかった（想定外）: " & path, ex)
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' path がファイルなら True、フォルダなら False。確かめられなければ Nothing（記録する。呼び出し側はフォルダとして開く）。UI スレッドの外で呼ぶ。
    ''' 例外は外へ出さない（待つのをやめた後に投げても、観測されないまま残らないように）。
    ''' </summary>
    Private Shared Function ProbeIsFile(path As String) As Boolean?
        Try
            Return (IO.File.GetAttributes(LongPath.ToExtended(path)) And IO.FileAttributes.Directory) = 0
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is NotSupportedException
            ' ない・読めない・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "起動の引数の場所を確かめられなかった: " & path & "（" & ex.GetType().Name & ": " & ex.Message & "）")
            Return Nothing
        Catch ex As Exception
            ' 想定外。記録して、フォルダとして開く
            AppServices.Log.Write(LogLevel.Error, "起動の引数の場所を確かめられなかった（想定外）: " & path, ex)
            Return Nothing
        End Try
    End Function

    Private Sub Window_FormClosed(sender As Object, e As FormClosedEventArgs)
        Dim closed As Form = DirectCast(sender, Form)
        _windows.Remove(closed)
        RemoveHandler closed.Activated, AddressOf Window_Activated
        _activation.Remove(closed)
        If _windows.Count > 0 OrElse _closingWindows Then Return
        ' 最後の見えるウィンドウが閉じた。設定と索引を保存してから終える（M1-25・M1-58）。保存中の起動要求での取りやめ（M2-58）はここに足す
        AppServices.Log.Write(LogLevel.Info, "最後のウィンドウが閉じたので終了する")
        SaveAndClose(e.CloseReason = CloseReason.WindowsShutDown)
    End Sub

    ''' <summary>
    ''' 保存してからホストを閉じる。保存は UI スレッドの外で行い、その間もメッセージのループを回す（2 つ目の起動の要求を受けられるように）。
    ''' 保存の間に新しいウィンドウが開いたら、閉じるのを取りやめる（M2-58）。保存を終えたら、すでに届いている起動要求を先に受けてから閉じる
    ''' （<see cref="CloseAfterSave"/>）。ログオフ・シャットダウンのときは、待たずに同期で保存して閉じる（04 §10）。
    ''' </summary>
    Private Async Sub SaveAndClose(shuttingDown As Boolean)
        If shuttingDown Then
            SaveForShutdown()
            If Not IsDisposed Then Close()
            Return
        End If
        Try
#If DEBUG Then
            Await DebugSaveDelay()
#End If
            Dim saving As Task = Task.WhenAll(AppServices.SaveSettingsAsync(), AppServices.SaveIndexAsync())
            _pendingSave = saving
            Await saving
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "終了時の保存の途中で想定外のエラー", ex)
        End Try
        ' 保存の間に、ほかの経路（2 本目の保存）で閉じていることがある
        If IsDisposed Then Return
        If _windows.Count > 0 OrElse _launchesInProgress > 0 Then
            ' 起動の引数を確かめている途中なら、開き終えたところで（開けなければ、もう一度保存して）終える
            AppServices.Log.Write(LogLevel.Info, "保存の間にウィンドウが開いたので、終了を取りやめる")
            CancelUpdateOnExit()
            Return
        End If
        ' すでに届いている起動要求（メッセージの列で、この後に回したものより前にある）を先に受けてから閉じる
        BeginInvoke(New Action(AddressOf CloseAfterSave))
    End Sub

    ''' <summary>終了時の保存（<see cref="SaveAndClose"/>）。待っている間に外から閉じる要求が届いたら、終わるのを待ってから閉じる（保存を途中で打ち切らない）。</summary>
    Private _pendingSave As Task

    ''' <summary>外から閉じる要求で、終了時の保存の終わりを待つ時間の上限（保存は UI スレッドの外で進むので、ここで待っても固まらない）。</summary>
    Private Shared ReadOnly PendingSaveTimeout As TimeSpan = TimeSpan.FromSeconds(10)

    ''' <summary>
    ''' 保存を終えた後に閉じる（M2-58）。保存を終えるまでに届いて、まだ受けていなかった起動要求でウィンドウが開いた（開こうとしている）なら、取りやめる。
    ''' これより後に届いた起動要求は、受け取れずに失われることがある（04 §10。技術検証 T8 の M0-34）。
    ''' </summary>
    Private Sub CloseAfterSave()
        If IsDisposed Then Return
        If _windows.Count > 0 OrElse _launchesInProgress > 0 Then
            AppServices.Log.Write(LogLevel.Info, "保存の後に届いた起動要求でウィンドウが開いたので、終了を取りやめる")
            CancelUpdateOnExit()
            Return
        End If
        ' 再起動して更新: 更新用の exe を起動してから閉じる（起動できなければ閉じない。02 §11.3 の 8）
        If _updateOnExit IsNot Nothing AndAlso Not StartUpdater() Then Return
        Close()
    End Sub

#If DEBUG Then
    ''' <summary>
    ''' 動作確認用（Debug ビルドだけ）: 環境変数 MDEXPLORER_DEBUG_SAVE_DELAY（ミリ秒）の間、終了時の保存を遅らせる（保存の間に届いた起動要求で、終了を
    ''' 取りやめることを確かめる。M2-58）。
    ''' </summary>
    Private Shared Function DebugSaveDelay() As Task
        Dim text As String = Environment.GetEnvironmentVariable("MDEXPLORER_DEBUG_SAVE_DELAY")
        Dim milliseconds As Integer
        If String.IsNullOrEmpty(text) OrElse Not Integer.TryParse(text, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, milliseconds) OrElse
           milliseconds <= 0 Then
            Return Task.CompletedTask
        End If
        AppServices.Log.Write(LogLevel.Debug, "動作確認用: 終了時の保存を " & milliseconds.ToString(Globalization.CultureInfo.InvariantCulture) & " ms 遅らせる")
        Return Task.Delay(milliseconds)
    End Function
#End If

    ''' <summary>
    ''' シャットダウン・サインアウトの保存（B-FS-03。M4-327）。開いているエクスプローラの窓の状態を設定へ書いてから、同期で保存する（窓は閉じない。
    ''' OS の問い合わせの段階でも呼ばれ、シャットダウンが取り消されることがあるため）。何度走ってもよい（取り消しの後の本当の終了でも、また保存する）。
    ''' ビューワの窓の状態（位置・大きさ・パネルの幅など）も同じように書く（M4-366）。
    ''' </summary>
    Private Sub SaveForShutdown()
        Dim writers As New List(Of Action)()
        For Each window As Form In _windows.ToArray()
            Dim explorer As ExplorerForm = TryCast(window, ExplorerForm)
            If explorer IsNot Nothing AndAlso Not explorer.IsDisposed Then writers.Add(AddressOf explorer.SaveStateForShutdown)
            Dim viewer As ViewerForm = TryCast(window, ViewerForm)
            If viewer IsNot Nothing AndAlso Not viewer.IsDisposed Then writers.Add(AddressOf viewer.SaveStateForShutdown)
        Next
        ShutdownSave.Run(writers, Sub()
                                      AppServices.SaveSettings()
                                      AppServices.SaveIndex()
                                  End Sub, AppServices.Log)
    End Sub

    ''' <summary>
    ''' 外からホストへ直接閉じる要求が届いたとき（タスク マネージャーの「タスクの終了」など）は、見えるウィンドウを先に閉じる
    ''' （各ウィンドウの終了処理を通すため）。閉じるのを取りやめたウィンドウがあれば、ホストも閉じない。
    ''' ログオフ・シャットダウンでは、窓を閉じずに、状態を書いて同期で保存する（窓が先に受けた保存と重なってもよい）。
    ''' </summary>
    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        ' シャットダウン・サインアウトで、隠しのホストが見えるウィンドウより先に終了の知らせを受けたら、窓を閉じずに、状態を書いて保存する
        ' （ウィンドウの知らせを受ける順に頼ると、設定と索引が保存されない。この知らせは OS の問い合わせの段階でも来て、取り消されることがあるので、
        ' 窓は閉じない。B-FS-03）
        If e.CloseReason = CloseReason.WindowsShutDown Then SaveForShutdown()
        ' 終了時の保存を待っている間に外から閉じる要求が届いた（タスク マネージャーの「タスクの終了」など）。保存を途中で打ち切らないよう、終わるのを待つ
        ' （保存のスレッドは UI スレッドを待たないので、ここで待ってよい。失敗は SaveAndClose が記録する）
        Dim saving As Task = _pendingSave
        If saving IsNot Nothing AndAlso Not saving.IsCompleted Then
            Try
                If Not saving.Wait(PendingSaveTimeout) Then AppServices.Log.Write(LogLevel.Warning, "終了時の保存が時間内に終わらないまま閉じる")
            Catch ex As AggregateException
                ' SaveAndClose が記録する
            End Try
        End If
        If _windows.Count > 0 AndAlso e.CloseReason <> CloseReason.WindowsShutDown Then
            _closingWindows = True
            Try
                For Each window As Form In _windows.ToArray()
                    window.Close()
                Next
            Finally
                _closingWindows = False
            End Try
            If _windows.Count > 0 Then
                e.Cancel = True
            Else
                ' ウィンドウを閉じ終えた（この経路では Window_FormClosed から保存しないので、ここで同期で保存する。外から閉じる要求が
                ' 届いたときだけのまれな経路で、すぐ終えるので、UI スレッドで待つ。索引が大きいと 1 秒ほど）
                AppServices.SaveSettings()
                AppServices.SaveIndex()
            End If
        End If
        MyBase.OnFormClosing(e)
    End Sub

End Class
