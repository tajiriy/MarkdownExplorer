Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform
Imports Microsoft.Web.WebView2.Core

' エクスプローラウィンドウのプレビュー領域（02 §6、04 §7・§8。M2-01 から）。表示の仕組み（提供者の選択・中断）は M2-29、Markdown の表示は M2-19。
Partial Class ExplorerForm

    ''' <summary>プレビューの WebView2 を用意し終えた（CoreWebView2 が使える）。</summary>
    Private _previewReady As Boolean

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
            _previewReady = True
            AppServices.Log.Write(LogLevel.Info, "プレビューの WebView2 を用意した（ランタイム " & environment.BrowserVersionString & "）")
        Catch ex As WebView2RuntimeNotFoundException
            ' ランタイムがない（02 §1、M2-02）。プレビューの代わりに入手方法を案内する（ほかの機能はそのまま使える）
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムが見つからないので、プレビューを使えない", ex)
            If Not IsDisposed Then ShowPreviewGuide(runtimeMissing:=True)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' ウィンドウを閉じた・作っている途中で破棄された
            If Not IsDisposed Then AppServices.Log.Write(LogLevel.Warning, "プレビューの WebView2 を用意できなかった", ex)
        Catch ex As Exception
            ' 想定外（ユーザーデータのフォルダに書けない、ランタイムの場所の指定が正しくないなど）。記録して、その旨を出し、プレビューなしで続ける
            ' （Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューの WebView2 を用意できなかった", ex)
            If Not IsDisposed Then ShowPreviewGuide(runtimeMissing:=False)
        End Try
    End Sub

    ''' <summary>
    ''' プレビューの代わりに案内を出す（02 §1、M2-02）。ランタイムがないときは、入手方法（デザイナの文言とリンク）を出す。そのほかの失敗では、
    ''' 用意できなかったことだけを出す（起動し直すまで、プレビューは使えない）。
    ''' </summary>
    Private Sub ShowPreviewGuide(runtimeMissing As Boolean)
        If Not runtimeMissing Then
            PreviewGuideLabel.Text = "プレビューを用意できませんでした（ログを確認してください）。フォルダの閲覧・検索・クイックアクセスは、このまま使えます。"
            PreviewRuntimeLink.Visible = False
        End If
        PreviewView.Visible = False
        PreviewGuidePanel.Visible = True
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
