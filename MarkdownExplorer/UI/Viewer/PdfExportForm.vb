Imports System.Globalization
Imports MarkdownExplorer.Core.Export
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' 「PDF に出力」ウィンドウ（02 §7.6・03 §2.2・04 §7.3。M4-45）。ビューワを持ち主にしたモードレスのウィンドウで、ビューワが開いたときに表示していた
''' 本文の写しを、自分の WebView2（印刷元。InPrivate のプロファイル・ライト。プレビューの後ろに重ねて置く）に出し、設定から作った PDF 用の CSS と準備
''' （<see cref="MarkdownPage.RequestPrintPrep"/>）を当てて PDF を作り、プレビュー（<see cref="PdfPagesView"/>）に映す。設定を変えたら作り直す（作っている
''' 間の変更は、作り終えてから最新の設定で 1 回だけ作る）。配置と表示文字列はデザイナにあり、ここには動きだけを書く。
''' </summary>
Public Class PdfExportForm

    ''' <summary>印刷の準備（図・画像を待つ。ページは図 30 秒・画像 10 秒で打ち切る）を待つ時間の上限。</summary>
    Private Const PrepareTimeoutMilliseconds As Integer = 60000

    ''' <summary>PDF を作る（PrintToPdfStreamAsync）・プレビューに読むのを待つ時間の上限（描画のプロセスが固まっても、作る流れを止めない）。</summary>
    Private Const PrintTimeoutMilliseconds As Integer = 60000

    ''' <summary>余白の箱（ページ番号・ヘッダー）が使える WebView2 ランタイム（Chromium）の版。</summary>
    Private Const MarginBoxesMajorVersion As Integer = 131

    ''' <summary>PDF にする文書のパス（開く前に設定する）。</summary>
    Friend Property DocumentPath As String

    ''' <summary>保存のダイアログの初めのフォルダ（Nothing なら文書のフォルダ。zip の中の文書は zip のあるフォルダ。02 §5.6。M4-108a。開く前に設定する）。</summary>
    Friend Property SaveFolder As String

    ''' <summary>ビューワが表示している本文の HTML（サニタイズ済み。開く前に設定する）。</summary>
    Friend Property DocumentHtml As String

    ''' <summary>ビューワと同じ入れ物（テンプレート）の URL（外部の画像の設定で選んだもの。開く前に設定する）。</summary>
    Friend Property TemplateUri As String

    ''' <summary>本文のスタイル（開く前に設定する）。</summary>
    Friend Property Look As MarkdownStyle

    ''' <summary>ビューワに当てているフォントと独自 CSS（開く前に設定する。なければ空）。</summary>
    Friend Property StyleCss As String

    ''' <summary>ウィンドウで変えている設定（開いたときにアプリの設定から写す）。</summary>
    Private _settings As PdfExportSettings

    ''' <summary>欄に設定を出している間（欄の変更の知らせでは動かない）。</summary>
    Private _loadingControls As Boolean

    Private _page As MarkdownPage
    Private _sourceReady As Boolean
    Private _sourceUnusable As Boolean

    ''' <summary>余白の箱（ページ番号・ヘッダー）を使えるランタイムか。</summary>
    Private _marginBoxes As Boolean = True

    ''' <summary>ヘッダーに出す日付（開いた日）。</summary>
    Private ReadOnly _exportDate As Date = Date.Today

    ''' <summary>最新の設定の印（PDF 用の CSS と準備の内容）。作った PDF・作れなかった設定の印と比べる。</summary>
    Private _requestedKey As String
    Private _generating As Boolean

    ''' <summary>作った PDF（今の設定のものとは限らない）と、その設定の印・設定。</summary>
    Private _pdf As Byte()
    Private _pdfKey As String
    Private _pdfSettings As PdfExportSettings

    ''' <summary>作れなかった設定の印（設定を変えるまで作り直さない）と、そのわけ。</summary>
    Private _failedKey As String
    Private _failure As String

    ''' <summary>待っている印刷の準備（番号と、終わったら解く入れ物）。</summary>
    Private _prepId As Integer
    Private _prepWaiter As TaskCompletionSource(Of Boolean)

    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる。子の Load より前に当てる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
    End Sub

    ''' <summary>窓を最初から拡大率の違うモニターに作ったときの手当て（子のハンドルを作る前に、システムの DPI のモニターへ置く。M4-371）。</summary>
    Private Sub PdfExportForm_HandleCreated(sender As Object, e As EventArgs) Handles MyBase.HandleCreated
        DpiHandles.MoveToSystemDpiMonitor(Me)
    End Sub

    ''' <summary>文書のファイル名。</summary>
    Private ReadOnly Property DocumentName As String
        Get
            Return If(FolderPath.GetName(DocumentPath), DocumentPath)
        End Get
    End Property

    Private Sub PdfExportForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 隠した部品（開いていないページ・タブなど）にも、DPI の変化の知らせが届くように、ハンドルを作っておく（M4-371）
        DpiHandles.EnsureCreated(Me)
        Text = "PDF に出力 - " & DocumentName
        PlaceOverOwner()
        _settings = AppServices.Settings.PdfExport.Clone()
        For Each kind As PaperKind In PaperSizes.Kinds
            PaperComboBox.Items.Add(PaperSizes.DisplayName(kind))
        Next
        HeadingBreakComboBox.Items.AddRange(New Object() {"しない", "見出し 1 の前", "見出し 1 と 2 の前"})
        ShowSettings()
        PagesView.PlaceholderText = "PDF を作っています…"
        StatusLabel.Text = "PDF を作っています…"
        UpdateZoomButtons()
        InitializeSource()
    End Sub

    ''' <summary>持ち主（ビューワ）の中央に置き、画面の作業領域に収める（モードレスなので、CenterParent は効かない）。</summary>
    Private Sub PlaceOverOwner()
        Dim area As Rectangle = If(Owner Is Nothing, Screen.FromControl(Me).WorkingArea, Screen.FromControl(Owner).WorkingArea)
        ' 名前はフォームの Width・Left などと分ける（VB は大文字小文字を区別しないので、同じ名前のローカル変数はプロパティを隠す）
        Dim windowWidth As Integer = Math.Min(Me.Width, area.Width)
        Dim windowHeight As Integer = Math.Min(Me.Height, area.Height)
        Dim center As Point = If(Owner Is Nothing, New Point(area.Left + area.Width \ 2, area.Top + area.Height \ 2),
                                 New Point(Owner.Left + Owner.Width \ 2, Owner.Top + Owner.Height \ 2))
        Dim windowLeft As Integer = Math.Max(area.Left, Math.Min(area.Right - windowWidth, center.X - windowWidth \ 2))
        Dim windowTop As Integer = Math.Max(area.Top, Math.Min(area.Bottom - windowHeight, center.Y - windowHeight \ 2))
        Bounds = New Rectangle(windowLeft, windowTop, windowWidth, windowHeight)
    End Sub

    ' ---- 設定の欄 ----

    ''' <summary>設定を欄に出す（欄の変更の知らせでは動かない）。</summary>
    Private Sub ShowSettings()
        _loadingControls = True
        Try
            PaperComboBox.SelectedIndex = Math.Max(0, PaperSizes.Kinds.ToList().IndexOf(_settings.Paper))
            PortraitRadioButton.Checked = _settings.Orientation = PageOrientation.Portrait
            LandscapeRadioButton.Checked = _settings.Orientation = PageOrientation.Landscape
            VerticalMarginUpDown.Value = PdfExportSettings.NormalizeMargin(_settings.VerticalMargin)
            HorizontalMarginUpDown.Value = PdfExportSettings.NormalizeMargin(_settings.HorizontalMargin)
            FontSizeUpDown.Value = CDec(PdfExportSettings.NormalizeFontSize(_settings.FontSize))
            KeepImagesCheckBox.Checked = _settings.KeepImagesWhole
            KeepBlocksCheckBox.Checked = _settings.KeepBlocksWhole
            HeadingBreakComboBox.SelectedIndex = Math.Max(0, Math.Min(HeadingBreakComboBox.Items.Count - 1, CInt(_settings.HeadingBreak)))
            WrapCodeCheckBox.Checked = _settings.WrapCode
            BackgroundsCheckBox.Checked = _settings.PrintBackgrounds
            DetailsCheckBox.Checked = _settings.ExpandDetails
            PageNumbersCheckBox.Checked = _settings.PageNumbers
            HeaderCheckBox.Checked = _settings.Header
        Finally
            _loadingControls = False
        End Try
    End Sub

    ''' <summary>欄から設定を読む（数値の欄は、打っている途中でも範囲の中の数として読めれば、その値を使う）。</summary>
    Private Sub ReadSettings()
        If PaperComboBox.SelectedIndex >= 0 Then _settings.Paper = PaperSizes.Kinds(PaperComboBox.SelectedIndex)
        _settings.Orientation = If(LandscapeRadioButton.Checked, PageOrientation.Landscape, PageOrientation.Portrait)
        _settings.VerticalMargin = PdfExportSettings.NormalizeMargin(CInt(Math.Round(TypedValue(VerticalMarginUpDown))))
        _settings.HorizontalMargin = PdfExportSettings.NormalizeMargin(CInt(Math.Round(TypedValue(HorizontalMarginUpDown))))
        _settings.FontSize = PdfExportSettings.NormalizeFontSize(CDbl(TypedValue(FontSizeUpDown)))
        _settings.KeepImagesWhole = KeepImagesCheckBox.Checked
        _settings.KeepBlocksWhole = KeepBlocksCheckBox.Checked
        If HeadingBreakComboBox.SelectedIndex >= 0 Then _settings.HeadingBreak = CType(HeadingBreakComboBox.SelectedIndex, HeadingPageBreak)
        _settings.WrapCode = WrapCodeCheckBox.Checked
        _settings.PrintBackgrounds = BackgroundsCheckBox.Checked
        _settings.ExpandDetails = DetailsCheckBox.Checked
        _settings.PageNumbers = PageNumbersCheckBox.Checked
        _settings.Header = HeaderCheckBox.Checked
    End Sub

    ''' <summary>数値の欄の値（打っている文字が範囲の中の数なら、その値。でなければ確定した値）。</summary>
    Private Shared Function TypedValue(box As NumericUpDown) As Decimal
        Dim typed As Decimal
        If Decimal.TryParse(box.Text, NumberStyles.Number, CultureInfo.CurrentCulture, typed) AndAlso typed >= box.Minimum AndAlso typed <= box.Maximum Then Return typed
        Return box.Value
    End Function

    ''' <summary>選ぶ欄（用紙・向き・チェック・見出しの改ページ）を変えた: すぐ作り直す。</summary>
    Private Sub ChoiceChanged(sender As Object, e As EventArgs) Handles PaperComboBox.SelectedIndexChanged, PortraitRadioButton.CheckedChanged,
        LandscapeRadioButton.CheckedChanged, KeepImagesCheckBox.CheckedChanged, KeepBlocksCheckBox.CheckedChanged, HeadingBreakComboBox.SelectedIndexChanged,
        WrapCodeCheckBox.CheckedChanged, BackgroundsCheckBox.CheckedChanged, DetailsCheckBox.CheckedChanged, PageNumbersCheckBox.CheckedChanged,
        HeaderCheckBox.CheckedChanged
        ' デザイナが値を入れるとき（設定を読む前）と、欄に設定を出している間は動かない
        If _loadingControls OrElse _settings Is Nothing Then Return
        ' ラジオボタンは、外れた側の知らせも来る（選んだ側の知らせで読む）
        Dim radio As RadioButton = TryCast(sender, RadioButton)
        If radio IsNot Nothing AndAlso Not radio.Checked Then Return
        ReadSettings()
        SettingsTimer.Stop()
        RequestGeneration()
    End Sub

    ''' <summary>数値の欄を変えた・打った: 最後の変更から 0.3 秒後に作り直す（打つたびには作らない）。</summary>
    Private Sub NumberChanged(sender As Object, e As EventArgs) Handles VerticalMarginUpDown.ValueChanged, HorizontalMarginUpDown.ValueChanged,
        FontSizeUpDown.ValueChanged, VerticalMarginUpDown.TextChanged, HorizontalMarginUpDown.TextChanged, FontSizeUpDown.TextChanged
        If _loadingControls OrElse _settings Is Nothing Then Return
        ReadSettings()
        SettingsTimer.Stop()
        SettingsTimer.Start()
    End Sub

    Private Sub SettingsTimer_Tick(sender As Object, e As EventArgs) Handles SettingsTimer.Tick
        SettingsTimer.Stop()
        RequestGeneration()
    End Sub

    ''' <summary>数値の欄を確定した（Enter・フォーカスを離れた）: 文字の大きさを 0.5 刻みに収めて出し直す。</summary>
    Private Sub FontSizeUpDown_Validated(sender As Object, e As EventArgs) Handles FontSizeUpDown.Validated
        Dim normalized As Decimal = CDec(PdfExportSettings.NormalizeFontSize(CDbl(FontSizeUpDown.Value)))
        If FontSizeUpDown.Value <> normalized Then FontSizeUpDown.Value = normalized
    End Sub

    ''' <summary>ランタイムが余白の箱に対応していなければ、ページ番号・ヘッダーの欄を押せなくし、わけを出す。</summary>
    Private Sub ApplyMarginBoxSupport()
        PageNumbersCheckBox.Enabled = _marginBoxes
        HeaderCheckBox.Enabled = _marginBoxes
        RuntimeNoteLabel.Visible = Not _marginBoxes
    End Sub

    ''' <summary>版の文字（「158.0.4370.61」など）の先頭の数が、余白の箱に対応する版以上か（読めなければ対応とみなす）。</summary>
    Private Shared Function SupportsMarginBoxes(version As String) As Boolean
        Dim digits As String = New String(If(version, "").TakeWhile(Function(c) Char.IsDigit(c)).ToArray())
        Dim major As Integer
        If Not Integer.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, major) Then Return True
        Return major >= MarginBoxesMajorVersion
    End Function

    ''' <summary>PDF に使う設定（ランタイムが余白の箱に対応していなければ、ページ番号・ヘッダーを外した写し）。</summary>
    Private Function EffectiveSettings() As PdfExportSettings
        Dim effective As PdfExportSettings = _settings.Clone()
        If Not _marginBoxes Then
            effective.PageNumbers = False
            effective.Header = False
        End If
        Return effective
    End Function

    ''' <summary>設定の印（同じ印なら、同じ PDF になる）。</summary>
    Private Function GenerationKey(settings As PdfExportSettings) As String
        Return PdfPrintStyle.Css(settings, DocumentName, _exportDate) & vbLf &
            settings.ExpandDetails.ToString() & "," & settings.KeepImagesWhole.ToString() & "," & settings.PrintBackgrounds.ToString()
    End Function

    ' ---- 印刷元と PDF の作成 ----

    ''' <summary>
    ''' 印刷元の WebView2 を用意し、本文の写しを出して、最初の PDF を作る。InPrivate の別のプロファイルなので、配色をライトにしても、ビューワ・プレビューには
    ''' 効かない（守りが作るときに設定のテーマを当てるので、その後に替える）。
    ''' </summary>
    Private Async Sub InitializeSource()
        Try
            Dim view As DocumentWebView = Await DocumentWebView.CreateAsync(SourceView, "PDF 出力", allowCloudDownload:=True, AddressOf IgnoreLink,
                                                                            AddressOf OnSourceUnusable, privateProfile:="PdfExport")
            If view Is Nothing OrElse IsDisposed Then Return
            WebViewGuard.ApplyTheme(SourceView.CoreWebView2, ViewerTheme.Light)
            _marginBoxes = SupportsMarginBoxes(view.Environment.BrowserVersionString)
            ApplyMarginBoxSupport()
            _page = view.Page
            _page.PrintReady = AddressOf OnPrintReady
            _page.TemplateUri = TemplateUri
            ' 本文が参照する画像の判定（UNC の共有）に使うので、本文を送る前に設定する
            view.Files.DocumentPath = DocumentPath
            SourceView.CoreWebView2.Navigate(TemplateUri)
            _page.SetLook(Look)
            _page.SetStyle(If(StyleCss, ""))
            _page.SetPrintStyle(PdfPrintStyle.Css(EffectiveSettings(), DocumentName, _exportDate))
            _page.Show(DocumentHtml)
            _sourceReady = True
            AppServices.Log.Write(LogLevel.Info, "PDF 出力: 印刷元の WebView2 を用意した（" & view.Environment.BrowserVersionString & "）")
            RequestGeneration()
        Catch ex As Exception
            ' ランタイムがない・想定外（閉じた・破棄された途中なら知らせない。Async Sub の外へ出さない）
            Dim kind As WebViewGuideKind? = DocumentWebView.NoteFailure(ex, "PDF 出力", IsDisposed)
            If kind.HasValue Then
                _sourceUnusable = True
                ShowFailure(If(kind.Value = WebViewGuideKind.RuntimeMissing, "WebView2 ランタイムがないため、PDF を作れません。",
                               "PDF を作る準備ができませんでした（ログを確認してください）。"))
            End If
        End Try
    End Sub

    ''' <summary>印刷元のリンクの横取り（利用者は印刷元に触れないので、何もしない）。</summary>
    Private Sub IgnoreLink(uri As String)
    End Sub

    ''' <summary>印刷元の描画のプロセスが続けて止まった・ブラウザのプロセスが止まった（もう作れない）。</summary>
    Private Sub OnSourceUnusable()
        _sourceUnusable = True
        If _prepWaiter IsNot Nothing Then _prepWaiter.TrySetResult(False)
        ShowFailure("PDF を作る WebView2 が止まりました。ウィンドウを閉じて、開き直してください。")
    End Sub

    ''' <summary>最新の設定を頼んだ時刻（プレビューに出すまでの時間の記録。01 §7.1 の始点）。</summary>
    Private _requestedAt As Long

    ''' <summary>プレビューに出した PDF の、作り終えるまでの時間（見えているページを描き終えたときに、合わせて記録する）。</summary>
    Private _shownPrintMilliseconds As Double = -1

    ''' <summary>今の設定の PDF を頼む（作っている途中なら、作り終えてから最新の設定で作る）。</summary>
    Private Sub RequestGeneration()
        If Not _sourceReady OrElse _sourceUnusable OrElse IsDisposed Then Return
        Dim key As String = GenerationKey(EffectiveSettings())
        If key <> _requestedKey Then _requestedAt = Stopwatch.GetTimestamp()
        _requestedKey = key
        UpdateState()
        If Not _generating Then GenerateLoop()
    End Sub

    ''' <summary>最新の設定の PDF がない間、作る（作れなかった設定では止まる。作っている間に設定が変わったら、その結果は使わずに作り直す）。</summary>
    Private Async Sub GenerateLoop()
        _generating = True
        Try
            Do While Not IsDisposed AndAlso Not _sourceUnusable AndAlso _requestedKey IsNot Nothing AndAlso
                     _requestedKey <> _pdfKey AndAlso _requestedKey <> _failedKey
                Dim settings As PdfExportSettings = EffectiveSettings()
                Dim key As String = GenerationKey(settings)
                _requestedKey = key
                UpdateState()
                Dim started As Long = Stopwatch.GetTimestamp()
                _page.SetPrintStyle(PdfPrintStyle.Css(settings, DocumentName, _exportDate))
                Dim prepared As Boolean = Await PrepareAsync(settings)
                If IsDisposed OrElse _sourceUnusable Then Return
                If key <> _requestedKey Then Continue Do
                If Not prepared Then
                    Fail(key, "PDF を作れませんでした（印刷の準備が時間内に終わりませんでした）。")
                    Continue Do
                End If
                Dim bytes As Byte()
                Try
                    bytes = Await WithTimeout(PrintAsync(settings), PrintTimeoutMilliseconds)
                Catch ex As Exception When TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is InvalidOperationException OrElse
                                           TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is TimeoutException
                    If IsDisposed Then Return
                    AppServices.Log.Write(LogLevel.Warning, "PDF 出力: PDF を作れなかった", ex)
                    Fail(key, "PDF を作れませんでした（" & ex.Message & "）。")
                    Continue Do
                End Try
                If IsDisposed Then Return
                If key <> _requestedKey Then Continue Do
                _pdf = bytes
                _pdfKey = key
                _pdfSettings = settings
                _failedKey = Nothing
                _failure = Nothing
                Dim printed As Double = Elapsed(started)
                _shownPrintMilliseconds = printed
                Await ShowPreviewAsync(bytes, settings)
                AppServices.Log.Write(LogLevel.Debug, String.Format(CultureInfo.InvariantCulture,
                    "PDF 出力: PDF を作った（{0:0} ms。プレビューまで {1:0} ms。{2} バイト、{3} ページ）", printed, Elapsed(started), bytes.Length, PagesView.PageCount))
            Loop
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "PDF 出力: PDF を作る途中で想定外のエラー", ex)
            If Not IsDisposed Then Fail(_requestedKey, "PDF を作れませんでした（ログを確認してください）。")
        Finally
            _generating = False
            If Not IsDisposed Then UpdateState()
        End Try
    End Sub

    Private Shared Function Elapsed(started As Long) As Double
        Return (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency
    End Function

    ''' <summary>作れなかった（この設定では、設定を変えるまで作り直さない）。</summary>
    Private Sub Fail(key As String, text As String)
        _failedKey = key
        _failure = text
        ShowFailure(text)
    End Sub

    ''' <summary>印刷の準備を頼み、終わるまで待つ（時間内に終わらなければ False）。</summary>
    Private Async Function PrepareAsync(settings As PdfExportSettings) As Task(Of Boolean)
        ' 解いたイベント（ページのメッセージ・閉じる）の中で、待っている側の続きを動かさない
        Dim waiter As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        _prepWaiter = waiter
        _prepId = _page.RequestPrintPrep(settings.ExpandDetails, Not settings.KeepImagesWhole, IO.Path.GetFileNameWithoutExtension(DocumentName))
        Using timer As New Threading.CancellationTokenSource()
            Dim finished As Task = Await Task.WhenAny(waiter.Task, Task.Delay(PrepareTimeoutMilliseconds, timer.Token))
            timer.Cancel()
            If _prepWaiter Is waiter Then _prepWaiter = Nothing
            Return finished Is waiter.Task AndAlso waiter.Task.Result
        End Using
    End Function

    ''' <summary>work を milliseconds まで待つ（過ぎたら TimeoutException。work は止められないので、後で終わった結果は捨てる）。</summary>
    Private Shared Async Function WithTimeout(Of T)(work As Task(Of T), milliseconds As Integer) As Task(Of T)
        Using timer As New Threading.CancellationTokenSource()
            Dim finished As Task = Await Task.WhenAny(work, Task.Delay(milliseconds, timer.Token))
            timer.Cancel()
            If finished IsNot work Then Throw New TimeoutException("時間内に終わりませんでした。")
            Return Await work
        End Using
    End Function

    ''' <summary>
    ''' ページが準備を終えた（最後に頼んだ番号だけが来る）。待っていなければ、描画のプロセスを読み直して準備をし直したので、作れなかった PDF を作り直す。
    ''' </summary>
    Private Sub OnPrintReady(id As Integer)
        If id <> _prepId Then Return
        Dim waiter As TaskCompletionSource(Of Boolean) = _prepWaiter
        If waiter IsNot Nothing Then
            waiter.TrySetResult(True)
            Return
        End If
        If _failedKey IsNot Nothing AndAlso _failedKey = _requestedKey AndAlso Not _sourceUnusable Then
            _failedKey = Nothing
            RequestGeneration()
        End If
    End Sub

    ''' <summary>
    ''' 印刷元から PDF を作る（04 §7.3）。用紙・余白は @page と同じ値（向きは幅と高さで表し、Orientation は縦）。Chromium のヘッダーとフッターは使わない。
    ''' 結果のストリームは、メモリの中の数 MB なので、UI スレッドで読み切る。
    ''' </summary>
    Private Async Function PrintAsync(settings As PdfExportSettings) As Task(Of Byte())
        Dim setup As PdfPageSetup = PdfPrintStyle.PageSetup(settings)
        Dim core As CoreWebView2 = SourceView.CoreWebView2
        Dim print As CoreWebView2PrintSettings = core.Environment.CreatePrintSettings()
        print.Orientation = CoreWebView2PrintOrientation.Portrait
        print.PageWidth = setup.PageWidthInches
        print.PageHeight = setup.PageHeightInches
        print.MarginTop = setup.VerticalMarginInches
        print.MarginBottom = setup.VerticalMarginInches
        print.MarginLeft = setup.HorizontalMarginInches
        print.MarginRight = setup.HorizontalMarginInches
        print.ScaleFactor = 1.0
        print.ShouldPrintBackgrounds = setup.PrintBackgrounds
        print.ShouldPrintHeaderAndFooter = False
        print.ShouldPrintSelectionOnly = False
        Using stream As IO.Stream = Await core.PrintToPdfStreamAsync(print)
            If stream Is Nothing Then Throw New InvalidOperationException("WebView2 が PDF を返しませんでした。")
            ' WebView2 の COM のストリームなので、UI スレッドで同期に読み切る（CopyToAsync は、既定の作りではスレッドプールで読むことがある）
            Using buffer As New IO.MemoryStream()
                stream.CopyTo(buffer)
                Return buffer.ToArray()
            End Using
        End Using
    End Function

    ''' <summary>PDF をプレビューに映す（ページの大きさは設定の用紙から求める。どのページも同じ大きさ）。描けなければ、そのわけを出す（保存はできる）。</summary>
    Private Async Function ShowPreviewAsync(bytes As Byte(), settings As PdfExportSettings) As Task
        Dim renderer As PdfDocumentRenderer
        Dim loading As Task(Of PdfDocumentRenderer) = PdfDocumentRenderer.LoadAsync(bytes)
        Try
            renderer = Await WithTimeout(loading, PrintTimeoutMilliseconds)
        Catch ex As Exception When TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is TimeoutException
            ' 時間切れの後に読み終えたら、その描き手は捨てる
            If TypeOf ex Is TimeoutException Then
                Dim discard As Task = loading.ContinueWith(Sub(done) If done.Status = TaskStatus.RanToCompletion Then done.Result.Dispose(),
                                     Threading.CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default)
            End If
            AppServices.Log.Write(LogLevel.Warning, "PDF 出力: プレビューに PDF を読めなかった", ex)
            If Not IsDisposed Then
                PagesView.Clear()
                PagesView.PlaceholderText = "プレビューを出せませんでした（PDF は保存できます）。"
            End If
            Return
        End Try
        If IsDisposed Then
            renderer.Dispose()
            Return
        End If
        Dim paper As PaperSize = PaperSizes.SizeOf(settings.Paper, settings.Orientation)
        Dim extent As New PageExtent(paper.WidthMillimeters / 25.4 * 96, paper.HeightMillimeters / 25.4 * 96)
        PagesView.ShowDocument(renderer, Enumerable.Repeat(extent, renderer.PageCount).ToList())
    End Function

    ' ---- 保存（02 §7.6。M4-46） ----

    ''' <summary>保存を押してから終わるまで（設定の欄・[保存]・[既定に戻す] を止める）。</summary>
    Private _saving As Boolean

    ''' <summary>書き出しが始まった（終わるまで閉じない）。</summary>
    Private _writing As Boolean

    ''' <summary>保存できたとき（引数は書き出したファイルのパス。持ち主のビューワがステータスバーに出す）。</summary>
    Friend Event PdfSaved(path As String)

    ''' <summary>
    ''' 保存（02 §7.6）: 押した時点の設定の PDF を、選んだ場所へ書き出す（作っている途中なら作り終えるのを待つ）。書き出しは同じフォルダの一時ファイルを経て
    ''' 置き換え（<see cref="TransferFile.WriteBytes"/>）、場所ごとの関所の長い順番（2 分）を通す。書き出せたら設定を覚えて閉じ、書き出せなければ理由を出して
    ''' 設定の欄を戻す。
    ''' </summary>
    Private Async Sub SaveButton_Click(sender As Object, e As EventArgs) Handles SaveButton.Click
        If _saving OrElse Not _sourceReady OrElse _sourceUnusable Then Return
        ' 打っている途中の数値も、押した時点の設定に入れる
        SettingsTimer.Stop()
        ReadSettings()
        RequestGeneration()
        Dim key As String = _requestedKey
        Dim remembered As PdfExportSettings = _settings.Clone()
        SetSaving(True)
        Try
            Dim path As String = ChooseSavePath()
            If path Is Nothing OrElse IsDisposed Then Return
            StatusLabel.Text = "保存しています…"
            ' 押した時点の設定の PDF を作り終えるのを待つ（閉じたら、やめる）
            While Not IsDisposed AndAlso Not _sourceUnusable AndAlso _pdfKey <> key AndAlso _failedKey <> key
                Await Task.Delay(100)
            End While
            If IsDisposed Then Return
            If _pdfKey <> key OrElse _pdf Is Nothing Then
                ShowSaveFailure("PDF を作れなかったため、保存できませんでした。")
                Return
            End If
            Dim bytes As Byte() = _pdf
            _writing = True
            CloseButton.Enabled = False
            Dim result As GateResult(Of Boolean)
            Try
                result = Await AppServices.PreviewReads.RunLongAsync(path,
                    Function()
                        TransferFile.WriteBytes(path, bytes, AppServices.Log)
                        Return True
                    End Function, ReadGate.LongReadTimeout)
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException
                AppServices.Log.Write(LogLevel.Warning, "PDF 出力: 書き出せなかった: " & path, ex)
                ShowSaveFailure("保存できませんでした（" & ex.Message & "）。")
                Return
            Finally
                _writing = False
                If Not IsDisposed Then CloseButton.Enabled = True
            End Try
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    ShowSaveFailure("保存できませんでした（時間内に書き込めませんでした。書き込みは止められないので、後で終わることがあります）。")
                    Return
                Case GateOutcome.Busy
                    ShowSaveFailure("保存できませんでした（この場所への前の読み書きが、まだ終わっていません）。")
                    Return
            End Select
            ' 保存したときだけ設定を覚える（ファイルへの保存は、ほかの値と同じ契機）
            AppServices.Settings.PdfExport = remembered
            AppServices.Log.Write(LogLevel.Info, "PDF 出力: 書き出した（" & bytes.Length.ToString(CultureInfo.InvariantCulture) & " バイト）: " & path)
            RaiseEvent PdfSaved(path)
            Close()
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "PDF 出力: 保存の途中で想定外のエラー", ex)
            If Not IsDisposed Then ShowSaveFailure("保存できませんでした（ログを確認してください）。")
        Finally
            ' 失敗の知らせ（ShowSaveFailure）を出したときは、もう戻してある（ここで状態の表示をやり直すと、知らせが消える）
            If Not IsDisposed AndAlso _saving AndAlso Not _writing Then SetSaving(False)
        End Try
    End Sub

    ''' <summary>
    ''' 保存先を選ぶ（初めの場所は文書のフォルダ。その場所が関所で止まっていれば指定しない〔ダイアログは UI スレッドでフォルダを開くため〕）。名前は文書の名前の
    ''' 拡張子を .pdf にしたもの。同じ名前があれば上書きを確かめる。選ばなければ Nothing。
    ''' </summary>
    Private Function ChooseSavePath() As String
        Using dialog As New SaveFileDialog() With {
            .Title = "PDF に出力",
            .Filter = "PDF (*.pdf)|*.pdf",
            .DefaultExt = "pdf",
            .AddExtension = True,
            .OverwritePrompt = True,
            .RestoreDirectory = True,
            .FileName = IO.Path.GetFileNameWithoutExtension(DocumentName) & ".pdf"}
            Dim folder As String = If(SaveFolder, FolderPath.GetParent(DocumentPath))
            If folder IsNot Nothing AndAlso Not AppServices.PreviewReads.IsStalled(folder) Then dialog.InitialDirectory = folder
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return Nothing
            Return dialog.FileName
        End Using
    End Function

    ''' <summary>保存している間は、設定の欄・[保存]・[既定に戻す] を止める。</summary>
    Private Sub SetSaving(saving As Boolean)
        _saving = saving
        SettingsPanel.Enabled = Not saving
        UpdateState()
    End Sub

    Private Sub ShowSaveFailure(text As String)
        If IsDisposed Then Return
        SetSaving(False)
        StatusLabel.Text = text
    End Sub

    ''' <summary>
    ''' 書き出している間は閉じない（Esc・閉じるボタン・右上の ×）。持ち主のビューワを閉じようとしたとき（FormOwnerClosing）も取り消す（所有された
    ''' フォームが取り消すと、ビューワも閉じない。書き出しの途中で閉じて、一時ファイルを残したり、設定を覚えたかが分からなくなったりしないように）。
    ''' OS のシャットダウン・アプリの終了は止めない。
    ''' </summary>
    Private Sub PdfExportForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If Not _writing OrElse (e.CloseReason <> CloseReason.UserClosing AndAlso e.CloseReason <> CloseReason.FormOwnerClosing) Then Return
        e.Cancel = True
        ' ビューワを閉じようとしたときは、このウィンドウを前に出して「保存しています…」を見せる（閉じられないわけが分かるように）
        If e.CloseReason = CloseReason.FormOwnerClosing Then BeginInvoke(New MethodInvoker(AddressOf Activate))
    End Sub

    ' ---- 状態の表示 ----

    ''' <summary>下の帯の知らせ（作っている・作れなかった）を、今の状態に合わせる。</summary>
    Private Sub UpdateState()
        ' [保存] は、今の設定の PDF を作れたときに押せる（プレビューだけを描けなかったときも。M4-46）
        SaveButton.Enabled = Not _saving AndAlso Not _sourceUnusable AndAlso _pdf IsNot Nothing AndAlso _pdfKey IsNot Nothing AndAlso _pdfKey = _requestedKey
        If _sourceUnusable OrElse _saving Then Return
        If _requestedKey IsNot Nothing AndAlso _requestedKey = _failedKey Then
            StatusLabel.Text = _failure
        ElseIf _generating OrElse (_requestedKey IsNot Nothing AndAlso _requestedKey <> _pdfKey) Then
            StatusLabel.Text = "PDF を作っています…"
        Else
            StatusLabel.Text = ""
        End If
    End Sub

    ''' <summary>作れなかったわけを出す（プレビューにページがなければ、プレビューにも出す）。</summary>
    Private Sub ShowFailure(text As String)
        If IsDisposed Then Return
        StatusLabel.Text = text
        If PagesView.PageCount = 0 Then PagesView.PlaceholderText = text
    End Sub

    ''' <summary>「既定に戻す」: 設定を 02 §7.6 の既定にして作り直す（この版が知らない項目は残す）。</summary>
    Private Sub ResetButton_Click(sender As Object, e As EventArgs) Handles ResetButton.Click
        Dim unknown As IDictionary(Of String, Newtonsoft.Json.Linq.JToken) = _settings.Unknown
        _settings = New PdfExportSettings() With {.Unknown = unknown}
        SettingsTimer.Stop()
        ShowSettings()
        RequestGeneration()
    End Sub

    ' ---- プレビューの帯 ----

    Private Sub FitWidthButton_Click(sender As Object, e As EventArgs) Handles FitWidthButton.Click
        PagesView.Zoom = PreviewZoom.FitWidth
        UpdateZoomButtons()
    End Sub

    Private Sub FitPageButton_Click(sender As Object, e As EventArgs) Handles FitPageButton.Click
        PagesView.Zoom = PreviewZoom.FitPage
        UpdateZoomButtons()
    End Sub

    Private Sub UpdateZoomButtons()
        FitWidthButton.Checked = PagesView.Zoom = PreviewZoom.FitWidth
        FitPageButton.Checked = PagesView.Zoom = PreviewZoom.FitPage
    End Sub

    ''' <summary>見えているページを新しい PDF で描き終えた: 設定の変更（数値の欄は 0.3 秒の待ちの後）からの時間を Debug の記録に残す（01 §7.1）。</summary>
    Private Sub PagesView_VisiblePagesRendered(sender As Object, e As EventArgs) Handles PagesView.VisiblePagesRendered
        If _shownPrintMilliseconds < 0 OrElse _requestedAt = 0 Then Return
        AppServices.Log.Write(LogLevel.Debug, String.Format(CultureInfo.InvariantCulture,
            "PDF 出力: 設定を変えてから、プレビューの見えているページを描き終えるまで {0:0} ms（PDF を作るまで {1:0} ms。{2} ページ）",
            Elapsed(_requestedAt), _shownPrintMilliseconds, PagesView.PageCount))
        _shownPrintMilliseconds = -1
    End Sub

    Private Sub PagesView_CurrentPageChanged(sender As Object, e As EventArgs) Handles PagesView.CurrentPageChanged
        PageCountLabel.Text = PagesView.PageText
    End Sub

    ' ---- 閉じる ----

    Private Sub CloseButton_Click(sender As Object, e As EventArgs) Handles CloseButton.Click
        Close()
    End Sub

    Private Sub PdfExportForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        SettingsTimer.Stop()
        ' 作っている途中の結果は捨てる（待っている準備は解いて、作る流れを終わらせる）
        If _prepWaiter IsNot Nothing Then _prepWaiter.TrySetResult(False)
        _pdf = Nothing
    End Sub

End Class
