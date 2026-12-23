Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.Web.WebView2.Core
Imports Microsoft.Web.WebView2.WinForms

''' <summary>
''' WebView2 の設定と遷移の守り（04 §7 の「アプリの資産」「無効化」「遷移」「新しいウィンドウ・ダウンロード・異常終了」「キー操作」、M2-03〜M2-05）。
''' プレビューとビューワで共通に使う。
'''
''' - アプリの資産（出力フォルダの <c>Assets\web</c>）を <c>https://app.mdexplorer.example/</c> に割り当てる（ほかの送り元からの読み込みは許さない。M2-05）。
''' - 開発者ツール（Release）、パスワード・フォームの自動入力、SmartScreen（外部への通信を避ける）、ステータスの吹き出し、ホストのオブジェクトを止める。
''' - ブラウザ既定のキー（Ctrl+F・Ctrl+P・F5・Alt+← など）と、WebView2 自身の拡大（Ctrl + ホイール・Ctrl+±）を止める（M2-04。アプリのキーは、WinForms の
'''   WebView2 が KeyDown として回してくるので、ホストが受ける。拡大はホストが ZoomFactor で行う。M2-45）。
''' - 既定の右クリックメニューは、コピー・すべて選択・リンクのアドレスのコピー・画像のコピーだけを残す。
''' - 遷移はアプリの資産（<c>https://app.mdexplorer.example/</c>）と <c>about:blank</c>、表示中の PDF の URL（<see cref="ViewNavigationAllowed"/>）だけを
'''   許し、それ以外は取り消す（利用者が始めたものは、リンクの規則〔04 §7.1〕に回す。M2-26）。
''' - 本文の配色（ライト・ダーク・OS の設定に従う）を、ページの <c>prefers-color-scheme</c> として渡す（M2-20）。
''' - PDF ビューアの保存のボタンを出さない（保存は OS のダイアログになり、ダウンロードの取り消しが効かないため。M2-07a）。
''' - 新しいウィンドウ（中クリック・Shift+クリック・<c>window.open</c>）は常に横取りして、リンクの規則に回す（ポップアップには守りが効かないため）。
''' - ダウンロードは取り消す。
''' - 描画のプロセスが止まった・応答しないときは読み直す（表示中の内容は、読み直したページが出し直す。M2-19）。同じ表示対象で続けて 3 回失敗したら、
'''   使えないとして知らせる（呼び出し側は、表示対象を変えたときに <see cref="ResetFailures"/> を呼ぶ。M2-29）。ブラウザのプロセスが止まったときは、
'''   この WebView2 は使えないので、共有の環境を捨て（新しいウィンドウの WebView2 は新しい環境で作る）、使えないとして知らせる。
''' </summary>
Friend NotInheritable Class WebViewGuard

    ''' <summary>同じ表示対象で描画のプロセスが続けて失敗したら止める回数（04 §7。それより前は読み直す）。</summary>
    Private Const MaxConsecutiveFailures As Integer = 3

    ''' <summary>残す右クリックメニューの項目（WebView2 の項目の名前）。</summary>
    Private Shared ReadOnly AllowedMenuItems As New HashSet(Of String)(StringComparer.Ordinal) From {"copy", "selectAll", "copyLinkLocation", "copyImage"}

    Private ReadOnly _view As WebView2
    Private ReadOnly _name As String
    Private ReadOnly _onLink As Action(Of String)
    Private ReadOnly _onUnusable As Action
    Private _failures As Integer

    ''' <summary>最後に始まった遷移の URI（読み込みの結果の記録に使う。CoreWebView2 が使えなくなっていても読めるように覚えておく）。</summary>
    Private _navigatingUri As String

    ''' <param name="view">守る WebView2（CoreWebView2 を用意し終えたもの）。</param>
    ''' <param name="name">記録に書く名前（「プレビュー」など）。</param>
    ''' <param name="onLink">横取りした遷移・新しいウィンドウの URI（リンクの規則に回す。UI スレッドで呼ぶ）。</param>
    ''' <param name="onUnusable">使えなくなった（描画のプロセスが続けて止まった、ブラウザのプロセスが止まった）ときに呼ぶ（UI スレッド）。</param>
    Friend Sub New(view As WebView2, name As String, onLink As Action(Of String), onUnusable As Action)
        If view Is Nothing Then Throw New ArgumentNullException(NameOf(view))
        If view.CoreWebView2 Is Nothing Then Throw New InvalidOperationException("CoreWebView2 を用意してから守ります。")
        _view = view
        _name = name
        _onLink = onLink
        _onUnusable = onUnusable
        Dim core As CoreWebView2 = view.CoreWebView2
        Dim settings As CoreWebView2Settings = core.Settings
#If DEBUG Then
        settings.AreDevToolsEnabled = True
#Else
        settings.AreDevToolsEnabled = False
#End If
        settings.IsPasswordAutosaveEnabled = False
        settings.IsGeneralAutofillEnabled = False
        settings.IsReputationCheckingRequired = False
        settings.AreHostObjectsAllowed = False
        settings.IsStatusBarEnabled = False
        settings.IsSwipeNavigationEnabled = False
        settings.AreBrowserAcceleratorKeysEnabled = False
        settings.IsZoomControlEnabled = False
        ' PDF ビューアの保存は OS のダイアログになり、DownloadStarting を通らないので、ボタンを出さない（保存は「ファイルの場所を開く」から。M2-07a）
        settings.HiddenPdfToolbarItems = CoreWebView2PdfToolbarItems.Save Or CoreWebView2PdfToolbarItems.SaveAs
        core.SetVirtualHostNameToFolderMapping(VirtualHosts.AppHostName, AssetsFolder(), CoreWebView2HostResourceAccessKind.DenyCors)
        ApplyTheme(core, AppServices.Settings.Viewer.Theme)
        ' 本文が呼べるダイアログ（alert・confirm・prompt）は出さない（ページは止まり、利用者にはアプリの操作に見える。M4-287。S-13）
        settings.AreDefaultScriptDialogsEnabled = False
        ' イベントの入口は Try で囲む（受けた側の例外が、記録されずに消えないように。B-MD-06）
        AddHandler core.NavigationStarting, Sub(sender, e) Guarded("遷移の判定", Sub() OnNavigationStarting(sender, e), Sub() e.Cancel = True)
        AddHandler core.NavigationCompleted, Sub(sender, e) Guarded("読み込みの結果", Sub() OnNavigationCompleted(sender, e), Nothing)
        AddHandler core.NewWindowRequested, Sub(sender, e) Guarded("新しいウィンドウの要求", Sub() OnNewWindowRequested(sender, e), Sub() e.Handled = True)
        AddHandler core.DownloadStarting, Sub(sender, e) Guarded("ダウンロードの要求", Sub() OnDownloadStarting(sender, e), Sub() CancelDownload(e))
        AddHandler core.ContextMenuRequested, Sub(sender, e) Guarded("右クリックメニュー", Sub() OnContextMenuRequested(sender, e), Sub() e.Handled = True)
        AddHandler core.ProcessFailed, Sub(sender, e) Guarded("プロセスの停止の処理", Sub() OnProcessFailed(sender, e), Nothing)
        ' 権限の要求（カメラ・マイク・位置情報・通知・クリップボードの読み取りなど）は、すべて拒否する（本文のスクリプトは動かないが、表示中の PDF などの
        ' 既定の確認のダイアログを出さない）
        AddHandler core.PermissionRequested, Sub(sender, e) Guarded("権限の要求", Sub() OnPermissionRequested(e), Sub() e.State = CoreWebView2PermissionState.Deny)
        ' 外部のスキーム（mailto:・ms-settings: など）の起動は、すべて取り消す（開くのは、リンクの規則を通ったものだけ。ホストが ShellExecute で開く）
        AddHandler core.LaunchingExternalUriScheme, Sub(sender, e) Guarded("外部スキームの起動", Sub() OnLaunchingExternalUriScheme(e), Sub() e.Cancel = True)
    End Sub

    ''' <summary>イベントの入口。想定外の例外は記録し、onFailure（取り消す・拒否するなど、安全な側へ倒す処理）を行う（イベントの外へは出さない）。</summary>
    Private Sub Guarded(what As String, work As Action, onFailure As Action)
        Try
            work()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, _name & ": " & what & "で想定外の例外", ex)
            If onFailure Is Nothing Then Return
            Try
                onFailure()
            Catch inner As Exception When TypeOf inner Is InvalidOperationException OrElse TypeOf inner Is Runtime.InteropServices.COMException OrElse TypeOf inner Is ObjectDisposedException
                ' 閉じる途中（取り消せない）
                AppServices.Log.Write(LogLevel.Debug, _name & ": " & what & "の後始末ができなかった（" & inner.GetType().Name & "）")
            End Try
        End Try
    End Sub

    Private Shared Sub CancelDownload(e As CoreWebView2DownloadStartingEventArgs)
        e.Cancel = True
        e.Handled = True
    End Sub

    Private Sub OnPermissionRequested(e As CoreWebView2PermissionRequestedEventArgs)
        e.State = CoreWebView2PermissionState.Deny
        e.Handled = True
        AppServices.Log.Write(LogLevel.Info, _name & ": 権限の要求を拒否した（" & e.PermissionKind.ToString() & "）: " & Shorten(e.Uri))
    End Sub

    Private Sub OnLaunchingExternalUriScheme(e As CoreWebView2LaunchingExternalUriSchemeEventArgs)
        e.Cancel = True
        AppServices.Log.Write(LogLevel.Info, _name & ": 外部スキームの起動を取り消した: " & Shorten(e.Uri))
    End Sub

    ''' <summary>
    ''' 描画のプロセスの失敗の数を戻す（表示対象を変えたときに呼ぶ）。読み直しの成功では戻さない（表示する内容が原因で止まるときに、読み直しを
    ''' 繰り返さないため）。
    ''' </summary>
    Friend Sub ResetFailures()
        _failures = 0
    End Sub

    ''' <summary>
    ''' 本文の配色（02 §7.4。M2-20）を、ページの <c>prefers-color-scheme</c> として渡す（ページの CSS はこれでライト・ダークを切り替える。04 §7）。
    ''' プロファイルの設定なので、同じプロファイルのすべての WebView2（プレビュー・ビューワ）に効き、開いているページにもすぐ効く。
    ''' </summary>
    Friend Shared Sub ApplyTheme(webView As CoreWebView2, theme As ViewerTheme)
        If webView Is Nothing Then Throw New ArgumentNullException(NameOf(webView))
        Select Case theme
            Case ViewerTheme.Light
                webView.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light
            Case ViewerTheme.Dark
                webView.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark
            Case Else
                webView.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Auto
        End Select
    End Sub

    ''' <summary>アプリの資産のフォルダ（exe の隣の <c>Assets\web</c>。ビルドで出力フォルダにコピーする）。</summary>
    Friend Shared Function AssetsFolder() As String
        Return IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "web")
    End Function

    ''' <summary>
    ''' アプリの資産と about:blank のほかに遷移を許す URI（表示中の PDF の URL。<see cref="LocalFileServer.IsViewDocument"/>。M2-07a）。Nothing なら許さない。
    ''' </summary>
    Friend Property ViewNavigationAllowed As Func(Of String, Boolean)

    ''' <summary>
    ''' 遷移してよい URI か（本文の入れ物のテンプレートの URL と about:blank だけ。アプリの資産の別の URL へは遷移させない。
    ''' 図のリンクで本文が出なくなる・外部画像の入れ物に替わるのを防ぐ。M4-284）。
    ''' </summary>
    Friend Shared Function IsAllowedNavigation(uri As String) As Boolean
        If String.IsNullOrEmpty(uri) Then Return False
        Return PageTemplates.IsTemplateUri(uri) OrElse String.Equals(uri, "about:blank", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Sub OnNavigationStarting(sender As Object, e As CoreWebView2NavigationStartingEventArgs)
        _navigatingUri = e.Uri
        If IsAllowedNavigation(e.Uri) OrElse (ViewNavigationAllowed IsNot Nothing AndAlso ViewNavigationAllowed(e.Uri)) Then Return
        e.Cancel = True
        AppServices.Log.Write(LogLevel.Info, _name & ": 想定外の遷移を取り消した" & If(e.IsUserInitiated, "（利用者の操作。リンクの規則に回す）", "") & ": " & Shorten(e.Uri))
        ' アプリの仮想ホストの URL（資産の別の URL など）は、リンクの規則に回しても開かない種類なので、記録だけにする（M4-284 のレビュー）
        If e.IsUserInitiated AndAlso Not IsAppHostUri(e.Uri) Then PostLink(e.Uri)
    End Sub

    ''' <summary>アプリの仮想ホスト（<c>app.mdexplorer.example</c>）の URL か。</summary>
    Private Shared Function IsAppHostUri(uri As String) As Boolean
        Return Not String.IsNullOrEmpty(uri) AndAlso uri.StartsWith(VirtualHosts.AppOrigin, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' 読み込みの失敗を記録する（アプリの資産がない・壊れているときの手がかり）。守りが取り消した遷移（取り消しは OnNavigationStarting で記録済み）は
    ''' 失敗として扱わない。
    ''' </summary>
    Private Sub OnNavigationCompleted(sender As Object, e As CoreWebView2NavigationCompletedEventArgs)
        If e.IsSuccess Then
            AppServices.Log.Write(LogLevel.Debug, _name & ": 読み込んだ: " & Shorten(_navigatingUri))
        ElseIf e.WebErrorStatus = CoreWebView2WebErrorStatus.OperationCanceled Then
            AppServices.Log.Write(LogLevel.Debug, _name & ": 読み込みを取り消した: " & Shorten(_navigatingUri))
        Else
            AppServices.Log.Write(LogLevel.Warning, _name & ": 読み込めなかった（" & e.WebErrorStatus.ToString() & "、HTTP " & e.HttpStatusCode.ToString() & "）: " & Shorten(_navigatingUri))
        End If
    End Sub

    Private Sub OnNewWindowRequested(sender As Object, e As CoreWebView2NewWindowRequestedEventArgs)
        ' 新しいウィンドウ（ポップアップの WebView2）は開かせない（守りが効かないため）。リンクの規則に回すのは、利用者の操作（クリックなど）によるものだけ
        ' （遷移と同じ。WebView2 はポップアップを止めないので、PDF の中のスクリプトなどの、クリックなしの要求で外のブラウザや新しいビューワを開かない。
        ' M2 のレビュー）
        e.Handled = True
        If Not e.IsUserInitiated Then
            AppServices.Log.Write(LogLevel.Info, _name & ": 利用者の操作でない新しいウィンドウの要求を開かなかった: " & Shorten(e.Uri))
            Return
        End If
        AppServices.Log.Write(LogLevel.Info, _name & ": 新しいウィンドウを開かせず、リンクの規則に回した: " & Shorten(e.Uri))
        PostLink(e.Uri)
    End Sub

    Private Sub OnDownloadStarting(sender As Object, e As CoreWebView2DownloadStartingEventArgs)
        e.Cancel = True
        e.Handled = True
        AppServices.Log.Write(LogLevel.Info, _name & ": ダウンロードを取り消した: " & Shorten(e.DownloadOperation.Uri))
    End Sub

    ''' <summary>右クリックメニューを、コピー・すべて選択などだけにする（戻る・読み直す・印刷・開発者ツールなどを出さない）。</summary>
    Private Sub OnContextMenuRequested(sender As Object, e As CoreWebView2ContextMenuRequestedEventArgs)
        Dim items As IList(Of CoreWebView2ContextMenuItem) = e.MenuItems
        For i As Integer = items.Count - 1 To 0 Step -1
            Dim item As CoreWebView2ContextMenuItem = items(i)
            If item.Kind = CoreWebView2ContextMenuItemKind.Separator Then Continue For
            If Not AllowedMenuItems.Contains(item.Name) Then items.RemoveAt(i)
        Next
        ' 区切りの並び（先頭・末尾・続けて）を整える
        For i As Integer = items.Count - 1 To 0 Step -1
            If items(i).Kind <> CoreWebView2ContextMenuItemKind.Separator Then Continue For
            If i = 0 OrElse i = items.Count - 1 OrElse items(i - 1).Kind = CoreWebView2ContextMenuItemKind.Separator Then items.RemoveAt(i)
        Next
        ' 残る項目がなければ、メニューを出さない
        If items.Count = 0 Then e.Handled = True
    End Sub

    Private Sub OnProcessFailed(sender As Object, e As CoreWebView2ProcessFailedEventArgs)
        AppServices.Log.Write(LogLevel.Warning, _name & ": WebView2 のプロセスが止まった（" & e.ProcessFailedKind.ToString() & "、" & e.Reason.ToString() & "）")
        Select Case e.ProcessFailedKind
            Case CoreWebView2ProcessFailedKind.RenderProcessExited, CoreWebView2ProcessFailedKind.RenderProcessUnresponsive
                _failures += 1
                If _failures >= MaxConsecutiveFailures Then
                    AppServices.Log.Write(LogLevel.Error, _name & ": 描画のプロセスが続けて止まるので、使えないとして止めた")
                    NotifyUnusable()
                    Return
                End If
                ' 読み直す（表示中の内容は、呼び出し側が読み直しの後に出し直す）
                Try
                    _view.CoreWebView2.Reload()
                    AppServices.Log.Write(LogLevel.Info, _name & ": 描画のプロセスが止まったので、読み直した")
                Catch ex As ObjectDisposedException
                    ' ウィンドウを閉じる途中（読み直すものがない）
                    AppServices.Log.Write(LogLevel.Debug, _name & ": 閉じる途中なので、読み直さない")
                Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException
                    AppServices.Log.Write(LogLevel.Error, _name & ": 描画のプロセスが止まった後に、読み直せなかった", ex)
                    NotifyUnusable()
                End Try
            Case CoreWebView2ProcessFailedKind.BrowserProcessExited
                ' この WebView2 はもう使えない（閉じた状態になる）。ほかのウィンドウで次に作る WebView2 のために、共有の環境も捨てる
                WebViewEnvironment.Invalidate()
                NotifyUnusable()
            Case Else
                ' フレームの描画・GPU・ユーティリティのプロセスなど。WebView2 が自分で作り直すので、記録だけ
        End Select
    End Sub

    Private Sub NotifyUnusable()
        If _onUnusable Is Nothing OrElse _view.IsDisposed Then Return
        _view.BeginInvoke(New MethodInvoker(Sub() If Not _view.IsDisposed Then _onUnusable()))
    End Sub

    ''' <summary>リンクの規則に回す（イベントの中から同期で呼ぶと、WebView2 の呼び出しが入れ子になるので、後に回す）。</summary>
    Private Sub PostLink(uri As String)
        If _onLink Is Nothing OrElse String.IsNullOrEmpty(uri) OrElse _view.IsDisposed Then Return
        _view.BeginInvoke(New MethodInvoker(Sub() If Not _view.IsDisposed Then _onLink(uri)))
    End Sub

    Private Shared Function Shorten(uri As String) As String
        If uri Is Nothing Then Return ""
        Return If(uri.Length > 200, uri.Substring(0, 200) & "…", uri)
    End Function

End Class
