Imports System.IO
Imports System.Text
Imports System.Web.Script.Serialization
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' T1 のスパイク: WebView2 を net48・64bit の WinForms に載せ、Markdown を Markdig で変換して表示する。
''' テンプレート（web\template.html）を仮想ホスト https://app.mdexplorer.example/ から読み込み、
''' 本文の HTML だけを PostWebMessageAsString で送って差し替える（04 §7）。
''' highlight.js・KaTeX・Mermaid は web\lib に同梱する（get-libs.ps1 で取得）。
''' Markdown が参照するローカルの画像は LocalFileServer が https://file.mdexplorer.example/ で返す。
''' 表示する Markdown はコマンドラインの最初の引数で指定する（省略時は samples\sample.md）。
''' ユーザーデータフォルダは exe の隣ではなく %LOCALAPPDATA% の配下に置く（04 §7）。
''' </summary>
Public Class MainForm

    ''' <summary>アプリの資産（web フォルダ）を返す仮想ホスト名（04 §7）。</summary>
    Private Const AppHostName As String = "app.mdexplorer.example"
    Private Const AppOrigin As String = "https://" & AppHostName & "/"

    ''' <summary>スパイク用のユーザーデータフォルダ。本体の保存先（%LOCALAPPDATA%\MarkdownExplorer）とは分ける。</summary>
    Private Shared ReadOnly UserDataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "MarkdownExplorer.Spikes", "T1-WebView2", "WebView2")

    ''' <summary>テンプレートの準備ができたら送る本文の HTML。</summary>
    Private _pendingHtml As String

    ''' <summary>ページから届いた CSP の違反の件数と、最初の 1 件の内容。描画の後に届くこともある。</summary>
    Private _cspViolations As Integer
    Private _firstCspViolation As String

    ''' <summary>最後に届いた描画の結果（所要時間）。</summary>
    Private _lastRender As String = "描画: まだ"

    ''' <summary>ローカルの画像を返すもの。</summary>
    Private WithEvents _fileServer As LocalFileServer

    Private Async Sub MainForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Try
            Dim environment As CoreWebView2Environment =
                Await CoreWebView2Environment.CreateAsync(Nothing, UserDataFolder)
            Await WebView.EnsureCoreWebView2Async(environment)

            Dim webFolder As String = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web")
            WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(AppHostName, webFolder, CoreWebView2HostResourceAccessKind.DenyCors)

            Dim markdownPath As String = GetMarkdownPath()
            _fileServer = New LocalFileServer(WebView.CoreWebView2, markdownPath)

            ' ファイルの読み込みは UI スレッドの外で行う
            Dim source As String = Await Task.Run(Function() File.ReadAllText(markdownPath, Encoding.UTF8))
            _pendingHtml = MarkdownRenderer.ToHtml(source, Path.GetDirectoryName(markdownPath))

            ' 環境の情報はタイトルに出し続ける（ステータスバーは描画の結果で上書きされ、長いと表示されないため）
            Text = String.Format("T1: WebView2 {0} / {1} / {2}",
                                 environment.BrowserVersionString,
                                 If(System.Environment.Is64BitProcess, "64bit", "32bit"),
                                 UserDataFolder)
            WebView.CoreWebView2.Navigate(AppOrigin & "template.html")
        Catch ex As WebView2RuntimeNotFoundException
            StatusLabel.Text = "WebView2 ランタイムが見つかりません: " & ex.Message
        Catch ex As Exception
            ' スパイクなので、原因を確かめられるようにする。ステータスバーは 1 行に収まらないと消えるため、全文はダイアログに出す
            StatusLabel.Text = "初期化または表示に失敗しました: " & ex.Message
            MessageBox.Show(Me, ex.ToString(), "T1: 初期化または表示に失敗しました", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>テンプレート（app.js）からのメッセージを受け取る。</summary>
    Private Sub WebView_WebMessageReceived(sender As Object, e As CoreWebView2WebMessageReceivedEventArgs) Handles WebView.WebMessageReceived
        ' アプリの資産から読み込んだページ以外からのメッセージは受け付けない
        If Not e.Source.StartsWith(AppOrigin, StringComparison.Ordinal) Then Return

        Dim message As Dictionary(Of String, Object) =
            New JavaScriptSerializer().Deserialize(Of Dictionary(Of String, Object))(e.WebMessageAsJson)
        Dim type As String = CStr(message("type"))
        Select Case type
            Case "ready"
                If _pendingHtml IsNot Nothing Then WebView.CoreWebView2.PostWebMessageAsString(_pendingHtml)
            Case "rendered"
                _lastRender = String.Format("描画: 本文 {0:F1} ms / 数式 {1:F1} ms / 図 {2:F1} ms（{3} 個）",
                                            Convert.ToDouble(message("bodyMs")), Convert.ToDouble(message("mathMs")),
                                            Convert.ToDouble(message("diagramMs")), message("diagrams"))
                ShowRenderStatus()
            Case "csp"
                _cspViolations += 1
                If _firstCspViolation Is Nothing Then
                    _firstCspViolation = String.Format("{0}: {1}", message("directive"), message("blocked"))
                End If
                ShowRenderStatus()
            Case "error"
                StatusLabel.Text = "ページでエラー: " & CStr(message("message"))
                MessageBox.Show(Me, CStr(message("message")), "T1: ページでエラー", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Select
    End Sub

    Private Sub FileServer_StatsChanged(sender As Object, e As EventArgs) Handles _fileServer.StatsChanged
        ShowRenderStatus()
    End Sub

    Private Sub ShowRenderStatus()
        StatusLabel.Text = String.Format("{0} / CSP の違反 {1} 件{2}", _lastRender, _cspViolations,
                                         If(_firstCspViolation Is Nothing, "", "（最初: " & _firstCspViolation & "）"))
        ' 画像の件数は 2 つ目のラベルに出す（1 つにまとめると長くなり、ステータスバーに収まらないと表示されないため）
        ImageStatusLabel.Text = If(_fileServer Is Nothing, "", _fileServer.Summary)
    End Sub

    ''' <summary>表示する Markdown のパス。コマンドラインの最初の引数、なければ同梱のサンプル。</summary>
    Private Shared Function GetMarkdownPath() As String
        Dim args As String() = System.Environment.GetCommandLineArgs()
        If args.Length >= 2 Then Return Path.GetFullPath(args(1))
        Return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples", "sample.md")
    End Function

End Class
