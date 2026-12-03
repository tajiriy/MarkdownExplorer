Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform
Imports Microsoft.Web.WebView2.Core

' エクスプローラウィンドウのプレビュー領域（02 §6、04 §7・§8。M2-01 から）。表示の仕組み（提供者の選択・中断）は M2-29、Markdown の表示は M2-19。
Partial Class ExplorerForm

    ''' <summary>プレビューの WebView2 を用意し終えた（CoreWebView2 が使える）。</summary>
    Private _previewReady As Boolean

    ''' <summary>プレビューの WebView2 の設定と遷移の守り（M2-03）。</summary>
    Private _previewGuard As WebViewGuard

    ''' <summary>プレビューの Markdown が参照する画像（M2-07。クラウドのみの画像はダウンロードさせない）と、表示中のファイル自体（M2-07a）の配信。</summary>
    Private _previewFiles As LocalFileServer

    ''' <summary>プレビューの代わりに出す案内の種類（M2-02・M2-03。文言はデザイナの Label に置く）。</summary>
    Private Enum PreviewGuideKind
        ''' <summary>WebView2 ランタイムがない（入手方法とリンクを出す）。</summary>
        RuntimeMissing
        ''' <summary>ランタイムがない以外の理由で、用意できなかった。</summary>
        Failed
        ''' <summary>描画のプロセスが続けて止まった・ブラウザのプロセスが止まった。</summary>
        Stopped
    End Enum

    ''' <summary>
    ''' ウィンドウを出した後の最初のアイドルのときに、プレビューの WebView2 を用意する（起動 → 検索可能の時間〔01 §7.1〕に響かないように、
    ''' ウィンドウを出すのを待たせない。M2-01）。
    ''' </summary>
    Private Sub SchedulePreviewInitialization()
        AddHandler Application.Idle, AddressOf InitializePreviewOnIdle
    End Sub

    Private Sub InitializePreviewOnIdle(sender As Object, e As EventArgs)
        RemoveHandler Application.Idle, AddressOf InitializePreviewOnIdle
        If IsDisposed Then Return
        InitializePreview()
    End Sub

    ''' <summary>共有の環境でプレビューの WebView2 を作る（失敗は記録して、プレビューなしで続ける。ランタイムがないときの案内は M2-02）。</summary>
    Private Async Sub InitializePreview()
        Try
            Dim environment As CoreWebView2Environment = Await WebViewEnvironment.GetAsync()
            If IsDisposed Then Return
            Await PreviewView.EnsureCoreWebView2Async(environment)
            If IsDisposed Then Return
            _previewGuard = New WebViewGuard(PreviewView, "プレビュー", AddressOf OnPreviewLinkRequested, AddressOf OnPreviewUnusable)
            _previewFiles = New LocalFileServer(PreviewView.CoreWebView2, "プレビュー", AppServices.PreviewReads, New FileAttributesReader(), allowCloudDownload:=False)
            _previewGuard.ViewNavigationAllowed = AddressOf _previewFiles.IsViewDocument
            ' 本文を差し込む入れ物を読み込んでおく（本文の表示は M2-19）
            PreviewView.CoreWebView2.Navigate(WebViewGuard.TemplateUri)
            _previewReady = True
            AppServices.Log.Write(LogLevel.Info, "プレビューの WebView2 を用意した（ランタイム " & environment.BrowserVersionString & "）")
        Catch ex As WebView2RuntimeNotFoundException
            ' ランタイムがない（02 §1、M2-02）。プレビューの代わりに入手方法を案内する（ほかの機能はそのまま使える）
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムが見つからないので、プレビューを使えない", ex)
            If Not IsDisposed Then ShowPreviewGuide(PreviewGuideKind.RuntimeMissing)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' ウィンドウを閉じた・作っている途中で破棄された
            If Not IsDisposed Then AppServices.Log.Write(LogLevel.Warning, "プレビューの WebView2 を用意できなかった", ex)
        Catch ex As Exception
            ' 想定外（ユーザーデータのフォルダに書けない、ランタイムの場所の指定が正しくないなど）。記録して、その旨を出し、プレビューなしで続ける
            ' （Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューの WebView2 を用意できなかった", ex)
            If Not IsDisposed Then ShowPreviewGuide(PreviewGuideKind.Failed)
        End Try
    End Sub

    ''' <summary>
    ''' プレビューの代わりに案内を出す（02 §1、M2-02・M2-03）。このウィンドウのプレビューは、もう使わない（新しいウィンドウでは、また用意する）。
    ''' </summary>
    Private Sub ShowPreviewGuide(kind As PreviewGuideKind)
        PreviewRuntimeLabel.Visible = (kind = PreviewGuideKind.RuntimeMissing)
        PreviewRuntimeLink.Visible = (kind = PreviewGuideKind.RuntimeMissing)
        PreviewFailedLabel.Visible = (kind = PreviewGuideKind.Failed)
        PreviewStoppedLabel.Visible = (kind = PreviewGuideKind.Stopped)
        _previewReady = False
        PreviewView.Visible = False
        PreviewGuidePanel.Visible = True
    End Sub

    ''' <summary>プレビューの描画のプロセスが続けて止まった・ブラウザのプロセスが止まった（M2-03）。</summary>
    Private Sub OnPreviewUnusable()
        ShowPreviewGuide(PreviewGuideKind.Stopped)
    End Sub

    ''' <summary>プレビューで横取りした遷移・新しいウィンドウのリンク（04 §7.1 の規則で開く処理は M2-26。今は記録だけ）。</summary>
    Private Sub OnPreviewLinkRequested(uri As String)
        AppServices.Log.Write(LogLevel.Debug, "プレビューのリンク（M2-26 で開く）: " & uri)
    End Sub

    ''' <summary>
    ''' プレビューの WebView2 にフォーカスがあるときのキー（04 §7、M2-04）。WinForms の WebView2 は、アクセラレータキー（Ctrl・Alt との組、F キー、Esc など）を
    ''' KeyDown として回してくる（フォームの ProcessCmdKey には来ない）。ウィンドウのどこでも効くキーだけを受け取り（Handled）、処理は後に回す
    ''' （AcceleratorKeyPressed の中では、プロセスをまたぐ COM の呼び出し〔ダイアログ・シェル〕が失敗するため）。文字の選択・コピー（Ctrl+A・Ctrl+C）や
    ''' スクロールは受け取らず、WebView2 の中の動作のままにする（03 §5）。
    ''' </summary>
    Private Sub PreviewView_KeyDown(sender As Object, e As KeyEventArgs) Handles PreviewView.KeyDown
        Dim action As MethodInvoker = PreviewKeyAction(e.KeyData)
        If action Is Nothing Then Return
        e.Handled = True
        BeginInvoke(action)
    End Sub

    ''' <summary>
    ''' プレビューで受けるキー。候補表示・検索結果の Esc は、一覧にフォーカスがあるときと同じ（02 §3.1 の表）。ほかは、ウィンドウのどこでも効くキー。
    ''' F5 でプレビューも読み直すのは、プレビューの仕組み（M2-29）で足す。
    ''' </summary>
    Private Function PreviewKeyAction(keyData As Keys) As MethodInvoker
        If keyData = Keys.Escape Then
            If Not IsShowingResults Then Return Nothing
            Return AddressOf EscapeFromPreview
        End If
        Return WindowKeyAction(keyData)
    End Function

    ''' <summary>候補表示ならフォルダ表示に戻って一覧へ、検索結果なら検索ボックスへ戻る（クエリはそのまま。02 §3.1 の表）。</summary>
    Private Sub EscapeFromPreview()
        If Not IsShowingResults Then Return
        If _showingCandidates Then
            LeaveCandidatesToFolder()
            ItemList.Focus()
        Else
            SearchBox.Focus()
            SearchBox.Select(SearchBox.TextLength, 0)
        End If
    End Sub

    ''' <summary>WebView2 ランタイムの入手方法のページを、既定のブラウザで開く（利用者が押したときだけ。アプリ自身は通信しない）。</summary>
    Private Async Sub PreviewRuntimeLink_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles PreviewRuntimeLink.LinkClicked
        Try
            Await ShellLauncher.OpenUrlAsync(WebViewRuntimeUrl, Handle)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムのページを開けなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "ブラウザを開けませんでした: " & WebViewRuntimeUrl
        End Try
    End Sub

    ''' <summary>WebView2 ランタイムの入手方法のページ（Microsoft）。</summary>
    Private Const WebViewRuntimeUrl As String = "https://developer.microsoft.com/microsoft-edge/webview2/"

    ''' <summary>ウィンドウを閉じるときに、アイドルの待ちを外す（閉じた後に用意し始めないように）。</summary>
    Private Sub CancelPreviewInitialization()
        RemoveHandler Application.Idle, AddressOf InitializePreviewOnIdle
    End Sub

End Class
