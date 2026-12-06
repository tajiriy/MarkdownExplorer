Imports System.IO
Imports System.Web.Script.Serialization
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' T9 のスパイク（M4-47a。04 §7.4・05 §2）: 簡易編集の、行の中の span を 1 つずつ contenteditable にする作りを、本体と同じ WebView2 の設定
''' （ブラウザのアクセラレータを止め、アプリのキーは KeyDown で受ける）で確かめる。ページ（web\page.html・page.js）が送る出来事と、ホストが受けた
''' キーを、一時フォルダの t9-quickedit.log に 1 行ずつ書く（確かめのスクリプトが読む）。ランの位置は、ウィンドウの左上からの物理ピクセルにして書く。
''' </summary>
Public Class MainForm

    Private Const HostName As String = "app.t9.example"

    ''' <summary>スパイク用のユーザーデータフォルダ（本体の保存先とは分ける。spikes/README.md）。</summary>
    Private Shared ReadOnly UserDataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownExplorer.Spikes", "T9-QuickEdit", "WebView2")

    ''' <summary>記録のファイル。</summary>
    Friend Shared ReadOnly LogPath As String = Path.Combine(Path.GetTempPath(), "t9-quickedit.log")

    ''' <summary>ページが「ランを直している・入力欄を出している」と知らせている間（Esc をページへ渡す）。</summary>
    Private _editing As Boolean

    Private Sub MainForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        File.WriteAllText(LogPath, "", System.Text.Encoding.UTF8)
        Log("64bit=" & Environment.Is64BitProcess.ToString())
        ' 貼り付けの確かめに使う（改行を含む文字）
        Clipboard.SetText("貼り" & vbCrLf & "付け")
        InitializeAsync()
    End Sub

    Private Async Sub InitializeAsync()
        Try
            Dim environment As CoreWebView2Environment = Await CoreWebView2Environment.CreateAsync(Nothing, UserDataFolder)
            Await WebView.EnsureCoreWebView2Async(environment)
            Dim core As CoreWebView2 = WebView.CoreWebView2
            core.Settings.AreBrowserAcceleratorKeysEnabled = False
            core.Settings.IsZoomControlEnabled = False
            core.SetVirtualHostNameToFolderMapping(HostName, Path.Combine(Application.StartupPath, "web"), CoreWebView2HostResourceAccessKind.DenyCors)
            AddHandler core.WebMessageReceived, AddressOf OnWebMessage
            core.Navigate("https://" & HostName & "/page.html")
        Catch ex As Exception
            Log("初期化に失敗: " & ex.ToString())
        End Try
    End Sub

    ''' <summary>本体と同じく、WinForms の WebView2 が回してくるアクセラレータのキー（AcceleratorKeyPressed）を KeyDown で受ける。</summary>
    Private Sub WebView_KeyDown(sender As Object, e As KeyEventArgs) Handles WebView.KeyDown
        Dim keys As Keys = e.KeyData
        Dim handled As Boolean = False
        Select Case keys
            Case Keys.Control Or Keys.Z, Keys.Control Or Keys.Y, Keys.Control Or Keys.Shift Or Keys.Z, Keys.Control Or Keys.S, Keys.Control Or Keys.E, Keys.Control Or Keys.B
                handled = True
            Case Keys.Escape
                ' ランを直している間はページへ渡す（04 §7.4）
                handled = Not _editing
        End Select
        Log("host-key " & keys.ToString() & " handled=" & handled.ToString() & " editing=" & _editing.ToString())
        If handled Then e.Handled = True
    End Sub

    Private Sub OnWebMessage(sender As Object, e As CoreWebView2WebMessageReceivedEventArgs)
        Dim json As String = e.WebMessageAsJson
        Dim message As Dictionary(Of String, Object) = New JavaScriptSerializer().Deserialize(Of Dictionary(Of String, Object))(json)
        Dim kind As String = CStr(message("type"))
        Select Case kind
            Case "state"
                _editing = CBool(message("editing"))
                Log("page " & json)
            Case "rects"
                LogRects(message)
            Case Else
                Log("page " & json)
        End Select
    End Sub

    ''' <summary>ページが送った要素の中央（CSS の px と devicePixelRatio）を、ウィンドウの左上からの物理ピクセルにして書く。</summary>
    Private Sub LogRects(message As Dictionary(Of String, Object))
        Dim ratio As Double = Convert.ToDouble(message("ratio"), Globalization.CultureInfo.InvariantCulture)
        Dim origin As Point = WebView.PointToScreen(Point.Empty)
        Dim offsetX As Integer = origin.X - Bounds.Left
        Dim offsetY As Integer = origin.Y - Bounds.Top
        Dim boxCenter As Point = FocusBox.PointToScreen(New Point(FocusBox.Width \ 2, FocusBox.Height \ 2))
        Log("rect focusbox " & (boxCenter.X - Bounds.Left).ToString() & "," & (boxCenter.Y - Bounds.Top).ToString())
        For Each item As Object In DirectCast(message("items"), Collections.IEnumerable)
            Dim rect As Dictionary(Of String, Object) = DirectCast(item, Dictionary(Of String, Object))
            Dim x As Integer = offsetX + CInt(Convert.ToDouble(rect("x"), Globalization.CultureInfo.InvariantCulture) * ratio)
            Dim y As Integer = offsetY + CInt(Convert.ToDouble(rect("y"), Globalization.CultureInfo.InvariantCulture) * ratio)
            Log("rect " & CStr(rect("id")) & " " & x.ToString() & "," & y.ToString())
        Next
    End Sub

    Private Sub FocusBox_Enter(sender As Object, e As EventArgs) Handles FocusBox.Enter
        Log("host FocusBox.Enter")
    End Sub

    Friend Sub Log(text As String)
        Dim line As String = DateTime.Now.ToString("HH:mm:ss.fff") & " " & text
        EventLog.Items.Add(line)
        EventLog.TopIndex = EventLog.Items.Count - 1
        File.AppendAllText(LogPath, line & vbCrLf, System.Text.Encoding.UTF8)
    End Sub

End Class
