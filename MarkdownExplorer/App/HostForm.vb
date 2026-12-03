Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess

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
            ' 引数による選び分け（Markdown → ビューワなど）は M2-56
            ' 引数が絶対パスなら、そのフォルダを開く（仮。コマンドラインの解釈は M2-56）。引数がなければ、前回のフォルダを開く（02 §1、M1-25a）
            Dim args As String() = Environment.GetCommandLineArgs()
            Dim folderGiven As Boolean = args.Length >= 2 AndAlso IO.Path.IsPathRooted(args(1))
            Dim initialFolder As String = If(folderGiven, args(1), AppServices.Settings.Explorer.LastFolder)
            ' フォルダの指定がなければ、検索ボックスにフォーカスを置いて候補を出す（指定があれば一覧へ。02 §3.1、M1-87）
            OpenWindow(New ExplorerForm() With {.InitialFolder = initialFolder, .FocusSearchOnStart = Not folderGiven})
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
        Dim owner As Form = _windows.FirstOrDefault()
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
    ''' （ほかのウィンドウは開いたままなので、アプリは止めない）。
    ''' </summary>
    Friend Sub OpenExplorerWindow(folder As String, Optional opener As Form = Nothing, Optional source As NavigationSource = NavigationSource.None,
                                  Optional selectName As String = Nothing)
        ' ホストが閉じる途中（見えるウィンドウを閉じている間）は開かない
        If _closingWindows OrElse IsDisposed Then Return
        Try
            ' 最初のフォルダは、開いた元の種類で利用として数える（M1-91。Ctrl+N は数えない）。selectName は、そのフォルダで選ぶ項目（M2-49）
            OpenWindow(New ExplorerForm() With {.InitialFolder = folder, .PlacementSource = opener, .InitialSource = source, .InitialSelection = selectName})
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
    Friend Sub OpenSettingsWindow()
        If _closingWindows OrElse IsDisposed Then Return
        Dim existing As SettingsForm = _windows.OfType(Of SettingsForm)().FirstOrDefault(Function(window) Not window.IsDisposed)
        If existing IsNot Nothing Then
            If existing.WindowState = FormWindowState.Minimized Then Platform.NativeMethods.ShowWindow(existing.Handle, Platform.NativeMethods.SW_RESTORE)
            existing.Activate()
            Return
        End If
        Try
            OpenWindow(New SettingsForm())
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "設定ウィンドウを開けなかった", ex)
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
    Friend Sub OpenViewer(path As String, Optional newWindow As Boolean = False, Optional fragment As String = Nothing)
        If _closingWindows OrElse IsDisposed OrElse String.IsNullOrEmpty(path) Then Return
        If Not AppServices.Settings.General.ReuseViewerWindow Then newWindow = True
        Dim viewer As ViewerForm = If(newWindow, Nothing, LastActive(Of ViewerForm)(Function(candidate) candidate.CanShowDocuments))
        If viewer IsNot Nothing Then
            viewer.OpenDocument(path, fragment)
            ShowInFront(viewer)
            Return
        End If
        Try
            ' ほかのビューワを開いていれば、その大きさを引き継いで少しずらして出す（重ならないように。M2-51）
            Dim placementSource As ViewerForm = LastActive(Of ViewerForm)(Function(candidate) True)
            OpenWindow(New ViewerForm() With {.InitialDocument = path, .InitialFragment = fragment, .PlacementSource = placementSource})
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "ビューワを開けなかった: " & path, ex)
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
        Dim explorer As ExplorerForm = If(newWindow, Nothing, LastActive(Of ExplorerForm)(Function(candidate) True))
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

    ''' <summary>ウィンドウを前に出す（最小化されていれば、最小化の前の状態に戻す）。</summary>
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

    ''' <summary>見えるウィンドウを開いて数える。開けなかったら数えず、ウィンドウを破棄する（例外は呼び出し側へ）。</summary>
    Friend Sub OpenWindow(window As Form)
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
        If Not _activation.Contains(window) Then _activation.Add(window)
        window.Activate()
    End Sub

    ''' <summary>
    ''' 最後に開いた見えるウィンドウを前面に出す。2 つ目の起動のときに使う。
    ''' 最小化されていれば、最小化の前の状態（最大化を含む）に戻す（WindowState = Normal だと、最大化していたウィンドウも通常の大きさになるため）。
    ''' 前面に出す制限で、タスクバーの点滅だけになることがある（07 §3 #7 で確かめる）。
    ''' </summary>
    Friend Sub ActivateWindow()
        If _windows.Count = 0 Then
            ' 最初のウィンドウを開く前（または開けなかった）。引数の受け渡し（M2-55）では、待たせて後で開く
            AppServices.Log.Write(LogLevel.Debug, "2 つ目の起動を受け取ったが、見えるウィンドウがまだない")
            Return
        End If
        Dim window As Form = _windows(_windows.Count - 1)
        If window.WindowState = FormWindowState.Minimized Then Platform.NativeMethods.ShowWindow(window.Handle, Platform.NativeMethods.SW_RESTORE)
        window.Activate()
    End Sub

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
    ''' 保存の間に新しいウィンドウが開いたら、閉じるのを取りやめる。ログオフ・シャットダウンのときは、待たずに同期で保存する（04 §10）。
    ''' </summary>
    Private Async Sub SaveAndClose(shuttingDown As Boolean)
        If shuttingDown Then
            AppServices.SaveSettings()
            AppServices.SaveIndex()
        Else
            Try
                Await Task.WhenAll(AppServices.SaveSettingsAsync(), AppServices.SaveIndexAsync())
            Catch ex As Exception
                AppServices.Log.Write(LogLevel.Error, "終了時の保存の途中で想定外のエラー", ex)
            End Try
            If _windows.Count > 0 Then
                AppServices.Log.Write(LogLevel.Info, "保存の間にウィンドウが開いたので、終了を取りやめる")
                Return
            End If
        End If
        ' 保存の間に、ほかの経路（2 本目の保存）で閉じていることがある
        If Not IsDisposed Then Close()
    End Sub

    ''' <summary>
    ''' 外からホストへ直接閉じる要求が届いたとき（タスク マネージャーの「タスクの終了」など）は、見えるウィンドウを先に閉じる
    ''' （各ウィンドウの終了処理を通すため）。閉じるのを取りやめたウィンドウがあれば、ホストも閉じない。
    ''' ログオフ・シャットダウンでは、各ウィンドウにも OS から閉じる要求が届くので、ここでは閉じない。
    ''' </summary>
    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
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
