Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform
Imports Microsoft.Web.WebView2.Core
Imports Microsoft.Web.WebView2.WinForms

''' <summary>本文の代わりに出す案内の種類（02 §1、M2-02・M2-03。文言は、それぞれのフォームのデザイナの Label に置く）。</summary>
Friend Enum WebViewGuideKind
    ''' <summary>WebView2 ランタイムがない（入手方法とリンクを出す）。</summary>
    RuntimeMissing
    ''' <summary>ランタイムがない以外の理由で、用意できなかった。</summary>
    Failed
    ''' <summary>描画のプロセスが続けて止まった・ブラウザのプロセスが止まった。</summary>
    Stopped
End Enum

''' <summary>
''' 本文（Markdown のページ）を出す WebView2 の用意（04 §7・§10）。プレビューとビューワで共有する（M3-00f）。共有の環境で WebView2 を作り、遷移の守り
''' （<see cref="WebViewGuard"/>）、本文が参照する画像と表示中のファイルの配信（<see cref="LocalFileServer"/>）、ページとのやり取り（<see cref="MarkdownPage"/>）を
''' そろえる。ページの知らせの受け方・テンプレートの読み込みは、呼んだ側が決める。
''' </summary>
Friend NotInheritable Class DocumentWebView

    Private Sub New(environment As CoreWebView2Environment, guard As WebViewGuard, files As LocalFileServer, page As MarkdownPage)
        Me.Environment = environment
        Me.Guard = guard
        Me.Files = files
        Me.Page = page
    End Sub

    ''' <summary>共有の環境（ランタイムの版を記録に書くのに使う）。</summary>
    Friend ReadOnly Property Environment As CoreWebView2Environment

    ''' <summary>遷移の守り。</summary>
    Friend ReadOnly Property Guard As WebViewGuard

    ''' <summary>本文が参照する画像と、表示中のファイル自体の配信。</summary>
    Friend ReadOnly Property Files As LocalFileServer

    ''' <summary>ページとのやり取り。</summary>
    Friend ReadOnly Property Page As MarkdownPage

    ''' <summary>
    ''' 共有の環境で view を用意し、守り・配信・ページを作る（UI スレッドで呼ぶ）。name は記録に書く名前、allowCloudDownload はクラウドのみの画像も読むか
    ''' （ビューワだけ。04 §9）、linkRequested は守りが横取りした遷移、unusable は描画のプロセスが止まったとき。用意している間に view が破棄されたら Nothing。
    ''' 用意できなければ例外を返す（<see cref="NoteFailure"/> で、出す案内にする）。privateProfile を渡すと、その名前のプロファイルを InPrivate（ディスクに
    ''' データを残さない）で使う（PDF 出力の印刷元。配色をほかの WebView2 と別にするため。04 §7.3。M4-45）。
    ''' </summary>
    Friend Shared Async Function CreateAsync(view As WebView2, name As String, allowCloudDownload As Boolean, linkRequested As Action(Of String),
                                            unusable As Action, Optional privateProfile As String = Nothing) As Task(Of DocumentWebView)
        Dim environment As CoreWebView2Environment = Await WebViewEnvironment.GetAsync()
        If view.IsDisposed Then Return Nothing
        If privateProfile Is Nothing Then
            Await view.EnsureCoreWebView2Async(environment)
        Else
            Dim options As CoreWebView2ControllerOptions = environment.CreateCoreWebView2ControllerOptions()
            options.ProfileName = privateProfile
            options.IsInPrivateModeEnabled = True
            Await view.EnsureCoreWebView2Async(environment, options)
        End If
        If view.IsDisposed Then Return Nothing
        Dim guard As New WebViewGuard(view, name, linkRequested, unusable)
        Dim page As New MarkdownPage(view.CoreWebView2, name)
        ' 外部の画像を読み込むかは、ページが使っているテンプレート（呼んだ側が TemplateUri・ChangeTemplate で決める値）に合わせる（M4-289）
        Dim files As New LocalFileServer(view.CoreWebView2, name, AppServices.PreviewReads, New FileAttributesReader(), allowCloudDownload,
                                         Function() PageTemplates.IsExternalImagesTemplateUri(page.TemplateUri))
        guard.ViewNavigationAllowed = AddressOf files.IsViewDocument
        Return New DocumentWebView(environment, guard, files, page)
    End Function

    ''' <summary>
    ''' WebView2 を用意できなかった（<see cref="CreateAsync"/> とその後の用意の例外）ことを記録し、本文の代わりに出す案内を返す。ランタイムがないなら
    ''' <see cref="WebViewGuideKind.RuntimeMissing"/>、想定外なら <see cref="WebViewGuideKind.Failed"/>。ウィンドウを閉じた・作っている途中で破棄された
    ''' （disposed、または InvalidOperationException・ObjectDisposedException）なら Nothing（案内は出さない）。
    ''' </summary>
    Friend Shared Function NoteFailure(ex As Exception, name As String, disposed As Boolean) As WebViewGuideKind?
        If TypeOf ex Is WebView2RuntimeNotFoundException Then
            ' ランタイムがない（02 §1、M2-02）。本文の代わりに入手方法を案内する
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムが見つからないので、" & name & "を使えない", ex)
            If disposed Then Return Nothing
            Return WebViewGuideKind.RuntimeMissing
        End If
        If TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException Then
            ' ウィンドウを閉じた・作っている途中で破棄された
            If Not disposed Then AppServices.Log.Write(LogLevel.Warning, name & "の WebView2 を用意できなかった", ex)
            Return Nothing
        End If
        ' 想定外（ユーザーデータのフォルダに書けない、ランタイムの場所の指定が正しくないなど）。記録して、その旨を出す
        AppServices.Log.Write(LogLevel.Error, name & "の WebView2 を用意できなかった", ex)
        If disposed Then Return Nothing
        Return WebViewGuideKind.Failed
    End Function

End Class

''' <summary>
''' 本文の代わりに出す案内（02 §1、M2-02・M2-03）。プレビューとビューワで共有する（M3-00f）。案内の入れ物と文言はそれぞれのフォームのデザイナにあり、
''' ここでは種類に合わせて出し分け、ランタイムの入手方法のリンクを受ける（利用者が押したときだけ、既定のブラウザで開く。アプリ自身は通信しない）。
''' </summary>
Friend NotInheritable Class WebViewGuide

    Private ReadOnly _panel As Control
    Private ReadOnly _view As Control
    Private ReadOnly _runtimeLabel As Control
    Private ReadOnly _runtimeLink As LinkLabel
    Private ReadOnly _failedLabel As Control
    Private ReadOnly _stoppedLabel As Control
    Private ReadOnly _showMessage As Action(Of String)

    ''' <summary>
    ''' panel は案内の入れ物、view は案内を出すときに隠す WebView2、ほかは種類ごとの文言とリンク（デザイナに置いたもの）。showMessage は、ブラウザを開けなかった
    ''' ことをステータスバーに出す処理。
    ''' </summary>
    Friend Sub New(panel As Control, view As Control, runtimeLabel As Control, runtimeLink As LinkLabel, failedLabel As Control, stoppedLabel As Control,
                   showMessage As Action(Of String))
        _panel = panel
        _view = view
        _runtimeLabel = runtimeLabel
        _runtimeLink = runtimeLink
        _failedLabel = failedLabel
        _stoppedLabel = stoppedLabel
        _showMessage = showMessage
        AddHandler _runtimeLink.LinkClicked, AddressOf RuntimeLink_LinkClicked
    End Sub

    ''' <summary>本文を隠して、kind の案内を出す。</summary>
    Friend Sub Show(kind As WebViewGuideKind)
        _runtimeLabel.Visible = (kind = WebViewGuideKind.RuntimeMissing)
        _runtimeLink.Visible = (kind = WebViewGuideKind.RuntimeMissing)
        _failedLabel.Visible = (kind = WebViewGuideKind.Failed)
        _stoppedLabel.Visible = (kind = WebViewGuideKind.Stopped)
        _view.Visible = False
        _panel.Visible = True
    End Sub

    ''' <summary>WebView2 ランタイムの入手方法のページを、既定のブラウザで開く。</summary>
    Private Async Sub RuntimeLink_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs)
        Try
            Dim owner As Form = _panel.FindForm()
            Await ShellLauncher.OpenUrlAsync(WebViewEnvironment.RuntimeDownloadUrl, If(owner Is Nothing, IntPtr.Zero, owner.Handle))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムのページを開けなかった", ex)
            If Not _panel.IsDisposed Then _showMessage("ブラウザを開けませんでした: " & WebViewEnvironment.RuntimeDownloadUrl)
        End Try
    End Sub

End Class
