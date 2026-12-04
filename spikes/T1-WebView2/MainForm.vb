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

    ''' <summary>表示中のファイル自体を返す仮想ホスト（04 §7。M2-07a の確かめ）。</summary>
    Private Const ViewOrigin As String = "https://view.mdexplorer.example/"

    ''' <summary>M2-07a の確かめで返す PDF（環境変数 T1_PDF）。</summary>
    Private _pdfPath As String

    ''' <summary>スパイク用のユーザーデータフォルダ。本体の保存先（%LOCALAPPDATA%\MarkdownExplorer）とは分ける。</summary>
    Private Shared ReadOnly UserDataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "MarkdownExplorer.Spikes", "T1-WebView2", "WebView2")

    ''' <summary>表示する Markdown のパス。</summary>
    Private _markdownPath As String

    ''' <summary>
    ''' 表示の時間の測定（M0-08）。01 §7.1 の測り方に合わせ、始点は「選択後の待ちが終わった時点」にあたる読み込みの前、
    ''' 終点はページからの bodyPainted（本文の描画の完了）の受信。KaTeX と Mermaid は別に記録する。
    ''' </summary>
    Private ReadOnly _renderWatch As New Stopwatch()
    Private _readMs As Double
    Private _convertMs As Double
    Private _postedAtMs As Double
    ''' <summary>表示した回数と、繰り返す回数（環境変数 T1_RENDER_REPEAT。2 回目以降はテンプレートの読み込み済みの状態での表示）。</summary>
    Private _renderCount As Integer
    Private _renderRepeats As Integer
    ''' <summary>
    ''' ウォームアップ（環境変数 T1_WARMUP=1）: 最初に samples\sample.md を表示してから測る。
    ''' 起動直後の初回の表示が遅い原因（Markdig の JIT、ページの最初のレイアウト）を、空打ちで消せるかを確かめるため。
    ''' </summary>
    Private _warmupPending As Boolean

    ''' <summary>ページから届いた CSP の違反の件数と、最初の 1 件の内容。描画の後に届くこともある。</summary>
    Private _cspViolations As Integer
    Private _firstCspViolation As String

    ''' <summary>最後に届いた描画の結果（所要時間）。</summary>
    Private _lastRender As String = "描画: まだ"

    ''' <summary>ページからの外部への要求の件数（M0-07）。</summary>
    Private _externalRequests As Integer

    ''' <summary>イベントの記録（閉じるときに events.log に書き出す）。</summary>
    Private ReadOnly _logLines As New List(Of String)()

    ''' <summary>ローカルの画像を返すもの。</summary>
    Private WithEvents _fileServer As LocalFileServer

    ''' <summary>
    ''' .md からの起動時間の測定（M0-36。01 §7.1: アプリが起動していない状態でのプロセスの起動 → 本文の表示）。
    ''' 最初の本文の表示（ウォームアップを除く）までを、プロセスの起動時刻から測って記録する。
    ''' 環境変数 T1_EXIT_AFTER_RENDER=1 なら、記録したら閉じる（くり返し測るため）。
    ''' </summary>
    Private _startupMeasured As Boolean

    Private Shared Function SinceProcessStart() As Double
        Using self As Process = Process.GetCurrentProcess()
            Return (DateTime.Now - self.StartTime).TotalMilliseconds
        End Using
    End Function

    ''' <summary>2 つ目の起動から届いた Markdown を、このウィンドウで開き直す（M0-36。単一インスタンス）。</summary>
    Friend Sub OpenMarkdown(markdownPath As String)
        Log("2 つ目の起動から受け取った: " & markdownPath)
        If WebView.CoreWebView2 Is Nothing Then Return
        _markdownPath = markdownPath
        If _fileServer IsNot Nothing Then _fileServer.Detach()
        _fileServer = New LocalFileServer(WebView.CoreWebView2, markdownPath)
        StartRender()
    End Sub

    Private Async Sub MainForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Log(String.Format("起動の時間: Load {0:F0} ms（プロセスの起動から）", SinceProcessStart()))
        Try
            ' 比べるための仕掛け（M0-07）: 環境変数 T1_BROWSER_ARGS があれば、ブラウザの追加の引数として渡す
            Dim browserArguments As String = System.Environment.GetEnvironmentVariable("T1_BROWSER_ARGS")
            Dim options As New CoreWebView2EnvironmentOptions(browserArguments)
            Dim environment As CoreWebView2Environment =
                Await CoreWebView2Environment.CreateAsync(Nothing, UserDataFolder, options)
            Await WebView.EnsureCoreWebView2Async(environment)
            Log(String.Format("起動の時間: WebView2 の準備ができた {0:F0} ms", SinceProcessStart()))
            Log("ブラウザの追加の引数: " & If(String.IsNullOrEmpty(browserArguments), "（なし）", browserArguments))

            ' SmartScreen（評判の確認）を止める。外部への通信を避けるため（01 §7.2、04 §7）。
            ' 比べるための仕掛け: 環境変数 T1_KEEP_SMARTSCREEN=1 のときは止めない
            Dim keepSmartScreen As Boolean = System.Environment.GetEnvironmentVariable("T1_KEEP_SMARTSCREEN") = "1"
            WebView.CoreWebView2.Settings.IsReputationCheckingRequired = keepSmartScreen
            Log("SmartScreen: " & If(keepSmartScreen, "有効", "無効"))

            ' ページからの要求をすべて記録する（外部への要求が起きないかを確かめるため。M0-07）
            Dim receiver As CoreWebView2DevToolsProtocolEventReceiver =
                WebView.CoreWebView2.GetDevToolsProtocolEventReceiver("Network.requestWillBeSent")
            AddHandler receiver.DevToolsProtocolEventReceived, AddressOf OnNetworkRequest
            Await WebView.CoreWebView2.CallDevToolsProtocolMethodAsync("Network.enable", "{}")

            ' ブラウザ既定のキー（Ctrl+P の印刷、F5 の再読み込み、Ctrl+F の検索など）とズームを止める（04 §7）。
            ' キーは ProcessCmdKey と WebView.KeyDown の両方で記録する（実際に来るのは KeyDown。RESULTS.md）。
            ' Ctrl + ホイールとサイドボタンは、ページの JavaScript からのメッセージでホストが受け取る
            WebView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = False
            WebView.CoreWebView2.Settings.IsZoomControlEnabled = False

            Dim webFolder As String = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web")
            WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(AppHostName, webFolder, CoreWebView2HostResourceAccessKind.DenyCors)

            _markdownPath = GetMarkdownPath()
            _fileServer = New LocalFileServer(WebView.CoreWebView2, _markdownPath)
            Integer.TryParse(System.Environment.GetEnvironmentVariable("T1_RENDER_REPEAT"), _renderRepeats)
            _warmupPending = System.Environment.GetEnvironmentVariable("T1_WARMUP") = "1"

            ' 環境の情報はタイトルに出し続ける（ステータスバーは描画の結果で上書きされ、長いと表示されないため）
            Text = String.Format("T1: WebView2 {0} / {1} / {2}",
                                 environment.BrowserVersionString,
                                 If(System.Environment.Is64BitProcess, "64bit", "32bit"),
                                 UserDataFolder)
            ' M2-07a の確かめ: 環境変数 T1_PDF があれば、その PDF を https://view.mdexplorer.example/ から WebResourceRequested で返し、
            ' そこへ遷移する（内蔵の PDF ビューアで表示されるか、ダウンロードにならないかを見る）。T1_PDF_CSP があれば CSP のヘッダーも付ける
            _pdfPath = System.Environment.GetEnvironmentVariable("T1_PDF")
            If Not String.IsNullOrEmpty(_pdfPath) Then
                ' T1_PDF_HIDE=1 なら、PDF ツールバーの保存・名前を付けて保存を隠す（保存は OS のダイアログになり、DownloadStarting を通らないため）
                If System.Environment.GetEnvironmentVariable("T1_PDF_HIDE") = "1" Then
                    WebView.CoreWebView2.Settings.HiddenPdfToolbarItems = CoreWebView2PdfToolbarItems.Save Or CoreWebView2PdfToolbarItems.SaveAs
                    Log("PDF ツールバー: 保存・名前を付けて保存を隠した")
                End If
                WebView.CoreWebView2.AddWebResourceRequestedFilter(ViewOrigin & "*", CoreWebView2WebResourceContext.All)
                AddHandler WebView.CoreWebView2.WebResourceRequested, AddressOf OnViewRequested
                AddHandler WebView.CoreWebView2.DownloadStarting,
                    Sub(s, args)
                        Log("ダウンロードの開始（取り消した）: " & args.DownloadOperation.Uri)
                        args.Cancel = True
                    End Sub
                AddHandler WebView.CoreWebView2.NavigationCompleted,
                    Sub(s, args)
                        Log("遷移の完了: 成功 " & args.IsSuccess.ToString() & " / " & args.WebErrorStatus.ToString() & " / HTTP " & args.HttpStatusCode.ToString())
                    End Sub
                WebView.CoreWebView2.Navigate(ViewOrigin & "t0ken")
                Return
            End If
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
                Log(String.Format("ページの準備ができた（ready）。起動の時間: {0:F0} ms", SinceProcessStart()))
                StartRender()
            Case "bodyPainted"
                Dim totalMs As Double = _renderWatch.Elapsed.TotalMilliseconds
                If _warmupPending Then
                    Log(String.Format("ウォームアップ（sample.md）: 合計 {0:F1} ms（変換 {1:F1}）", totalMs, _convertMs))
                    Return
                End If
                If Not _startupMeasured Then
                    _startupMeasured = True
                    Log(String.Format("起動の時間: プロセスの起動 → 本文の表示 {0:F0} ms（01 §7.1 の .md からのビューワ起動）", SinceProcessStart()))
                    If System.Environment.GetEnvironmentVariable("T1_EXIT_AFTER_RENDER") = "1" Then
                        BeginInvoke(New Action(Sub() Close()))
                    End If
                End If
                _lastRender = String.Format("表示 {0} 回目: {1:F1} ms", _renderCount, totalMs)
                Log(String.Format("表示 {0} 回目: 合計 {1:F1} ms（読み込み {2:F1} / 変換 {3:F1} / 送るまで {4:F1} / ページ: 本文 {5:F1}・描画待ち {6:F1}）",
                                  _renderCount, totalMs, _readMs, _convertMs, _postedAtMs,
                                  Convert.ToDouble(message("bodyMs")), Convert.ToDouble(message("paintMs"))))
                ShowRenderStatus()
            Case "mouse"
                ' マウスのサイドボタン。ページの既定の動作（履歴の移動）は JavaScript で止めてある
                Log("マウスのサイドボタン（ページから）: " & CStr(message("button")))
            Case "zoom"
                ChangeZoom(Convert.ToInt32(message("direction")), "Ctrl + ホイール（ページから）")
            Case "rendered"
                If _warmupPending Then
                    _warmupPending = False
                    StartRender()
                    Return
                End If
                Log(String.Format("表示 {0} 回目: 数式 {1:F1} ms / 図 {2:F1} ms（{3} 個）",
                                  _renderCount, Convert.ToDouble(message("mathMs")),
                                  Convert.ToDouble(message("diagramMs")), message("diagrams")))
                If _renderCount <= _renderRepeats Then StartRender()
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

    ''' <summary>
    ''' 表示の 1 回分。読み込みと変換は UI スレッドの外で行い、本文の HTML をページへ送る（04 §7 の「再描画」）。
    ''' </summary>
    Private Async Sub StartRender()
        Try
            If Not _warmupPending Then _renderCount += 1
            _renderWatch.Restart()
            Dim markdownPath As String =
                If(_warmupPending, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples", "sample.md"), _markdownPath)
            Dim result As Tuple(Of String, Double, Double) = Await Task.Run(Function() ReadAndConvert(markdownPath))
            _readMs = result.Item2
            _convertMs = result.Item3
            _postedAtMs = _renderWatch.Elapsed.TotalMilliseconds
            WebView.CoreWebView2.PostWebMessageAsString(result.Item1)
        Catch ex As Exception
            StatusLabel.Text = "表示に失敗しました: " & ex.Message
            MessageBox.Show(Me, ex.ToString(), "T1: 表示に失敗しました", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>Markdown を読み込んで HTML の本文に変換する。それぞれの時間（ms）も返す。</summary>
    Private Shared Function ReadAndConvert(markdownPath As String) As Tuple(Of String, Double, Double)
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim source As String = File.ReadAllText(markdownPath, Encoding.UTF8)
        Dim readMs As Double = watch.Elapsed.TotalMilliseconds
        watch.Restart()
        Dim html As String = MarkdownRenderer.ToHtml(source, System.IO.Path.GetDirectoryName(markdownPath))
        Return Tuple.Create(html, readMs, watch.Elapsed.TotalMilliseconds)
    End Function

    ''' <summary>
    ''' アプリのショートカット。WebView2 にフォーカスがあるときのアクセラレータキー（Ctrl・Alt 付きのキー、F キーなど）も、
    ''' WinForms の WebView2 コントロールがここへ回してくるかを確かめる（M0-06）。
    ''' </summary>
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.Control Or Keys.P, Keys.F5, Keys.Alt Or Keys.Left, Keys.Alt Or Keys.Right, Keys.Control Or Keys.F
                Log("キー（ProcessCmdKey）: " & keyData.ToString())
                Return True
            Case Keys.Control Or Keys.Oemplus, Keys.Control Or Keys.Add
                ChangeZoom(1, "Ctrl+プラス（ProcessCmdKey）")
                Return True
            Case Keys.Control Or Keys.OemMinus, Keys.Control Or Keys.Subtract
                ChangeZoom(-1, "Ctrl+マイナス（ProcessCmdKey）")
                Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    ''' <summary>M2-07a の確かめ: view の要求に、T1_PDF の PDF を application/pdf で返す。</summary>
    Private Sub OnViewRequested(sender As Object, e As CoreWebView2WebResourceRequestedEventArgs)
        If Not e.Request.Uri.StartsWith(ViewOrigin, StringComparison.OrdinalIgnoreCase) Then Return
        Dim range As String = If(e.Request.Headers.Contains("Range"), e.Request.Headers.GetHeader("Range"), "")
        Log("view の要求: " & e.Request.Uri & "（" & e.ResourceContext.ToString() & If(range.Length > 0, "、Range " & range, "") & "）")
        Dim headers As String = "Content-Type: application/pdf" & vbCrLf & "X-Content-Type-Options: nosniff" & vbCrLf & "Cache-Control: no-store"
        Dim csp As String = System.Environment.GetEnvironmentVariable("T1_PDF_CSP")
        If Not String.IsNullOrEmpty(csp) Then headers &= vbCrLf & "Content-Security-Policy: " & csp
        e.Response = WebView.CoreWebView2.Environment.CreateWebResourceResponse(New MemoryStream(File.ReadAllBytes(_pdfPath)), 200, "OK", headers)
    End Sub

    ''' <summary>ProcessCmdKey で受けなかったキーが、WebView2 コントロールの KeyDown に来るかを記録する。</summary>
    Private Sub WebView_KeyDown(sender As Object, e As KeyEventArgs) Handles WebView.KeyDown
        Log("キー（WebView.KeyDown）: " & e.KeyData.ToString())
    End Sub

    ''' <summary>ページの遷移を記録する（F5 の再読み込みやサイドボタンの「戻る」で遷移が起きていないかを見るため）。</summary>
    Private Sub WebView_NavigationStarting(sender As Object, e As CoreWebView2NavigationStartingEventArgs) Handles WebView.NavigationStarting
        Log("遷移の開始: " & e.Uri)
    End Sub

    ''' <summary>ページからの要求（DevTools プロトコルの Network.requestWillBeSent）。アプリの仮想ホスト・data:・blob:・about: 以外を「外部」として数える。</summary>
    Private Sub OnNetworkRequest(sender As Object, e As CoreWebView2DevToolsProtocolEventReceivedEventArgs)
        Dim parameters As Dictionary(Of String, Object) =
            New JavaScriptSerializer().Deserialize(Of Dictionary(Of String, Object))(e.ParameterObjectAsJson)
        Dim request As Dictionary(Of String, Object) = CType(parameters("request"), Dictionary(Of String, Object))
        Dim url As String = CStr(request("url"))
        Dim isInternal As Boolean =
            url.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase) OrElse
            url.StartsWith(LocalFileServer.Origin, StringComparison.OrdinalIgnoreCase) OrElse
            url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) OrElse
            url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) OrElse
            url.StartsWith("about:", StringComparison.OrdinalIgnoreCase)
        If Not isInternal Then _externalRequests += 1
        Log(If(isInternal, "要求: ", "外部への要求: ") & If(url.Length > 120, url.Substring(0, 120) & "…", url))
    End Sub

    ''' <summary>ズームはホストが ZoomFactor を設定して行う（04 §7）。</summary>
    Private Sub ChangeZoom(direction As Integer, source As String)
        Dim factor As Double = WebView.ZoomFactor * If(direction > 0, 1.1, 1 / 1.1)
        WebView.ZoomFactor = Math.Max(0.25, Math.Min(5.0, factor))
        Log(String.Format("ズーム {0:F2}（{1}）", WebView.ZoomFactor, source))
    End Sub

    Private Sub Log(text As String)
        Dim line As String = Date.Now.ToString("HH:mm:ss.fff") & "  " & text
        EventLog.Items.Insert(0, line)
        _logLines.Add(line)
        Debug.WriteLine(text)
    End Sub

    ''' <summary>
    ''' 閉じるときに、記録をスパイクのデータフォルダの events.log に書き出す（検証のときに外から読むため）。
    ''' スパイクなので、閉じるときの小さな書き込みは UI スレッドで行う。
    ''' </summary>
    Private Sub MainForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        Log("ページからの外部への要求: " & _externalRequests.ToString() & " 件")
        Dim logPath As String = Path.Combine(Path.GetDirectoryName(UserDataFolder), "events.log")
        ' WebView2 の初期化に失敗したときは、フォルダがまだないことがある
        Directory.CreateDirectory(Path.GetDirectoryName(logPath))
        File.WriteAllLines(logPath, _logLines, Encoding.UTF8)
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
