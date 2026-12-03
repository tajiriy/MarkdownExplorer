Imports Microsoft.Web.WebView2.Core

''' <summary>
''' WebView2 の共有の環境（04 §7、M2-01）。すべての WebView2（プレビュー・ビューワ）で 1 つを使う。ユーザーデータは保存データの下
''' （<c>%LOCALAPPDATA%\MarkdownExplorer\WebView2</c>。exe の隣に作らせない。04 §11）。UI スレッドで使う。
''' </summary>
Friend NotInheritable Class WebViewEnvironment

    Private Shared _environment As Task(Of CoreWebView2Environment)

    ''' <summary>WebView2 ランタイムの入手方法のページ（Microsoft。ランタイムがないときの案内のリンク。利用者が押したときだけ既定のブラウザで開く）。</summary>
    Friend Const RuntimeDownloadUrl As String = "https://developer.microsoft.com/microsoft-edge/webview2/"

    Private Sub New()
    End Sub

    ''' <summary>
    ''' 共有の環境（最初に呼んだときに作り始める）。作れなかった（ランタイムがない、ユーザーデータのフォルダが一時的に使えないなど）ときは、次に
    ''' 呼んだときに作り直す（ランタイムがないときの案内は M2-02）。
    ''' </summary>
    Friend Shared Function GetAsync() As Task(Of CoreWebView2Environment)
        If _environment Is Nothing OrElse _environment.IsFaulted OrElse _environment.IsCanceled Then
            _environment = CoreWebView2Environment.CreateAsync(Nothing, AppServices.Paths.WebView2Folder, Nothing)
        End If
        Return _environment
    End Function

    ''' <summary>共有の環境を捨てる（ブラウザのプロセスが止まったとき。次の <see cref="GetAsync"/> で作り直す。M2-03）。</summary>
    Friend Shared Sub Invalidate()
        _environment = Nothing
    End Sub

End Class
