Imports System.ComponentModel
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' ビューワウィンドウ（02 §7、03 §2。M2-38・M2-39）。ツールバー（戻る・進む・パス・編集・場所を開く・配色・パネル）、ファイルパネル、本文（WebView2）、
''' 目次パネル、ステータスバー（文字コード・大きさ・更新日時・自動リロード）。配置と表示文字列はデザイナにあり、ここには表示のロジックだけを書く。
''' 文書を開くと履歴に積み、戻る・進むで行き来する（02 §7.3。M2-39）。ステータスバーは M2-39a、リンクは M2-40（Markdown はこのビューワで、フォルダ・
''' その他のファイルはエクスプローラウィンドウで開く）、目次は M2-41（H1〜H4。クリックでその見出しへ）、ファイルパネルは M2-43（文書のフォルダの Markdown とサブフォルダ）、自動リロードは M2-44（文書のフォルダを監視し、保存されたら見えている位置を保って描き直す）、
''' ズームは M2-45（Ctrl + ホイール・Ctrl+±・Ctrl+0）。
''' </summary>
Public Class ViewerForm

    ''' <summary>最初に出す文書（開く前に設定する）。</summary>
    Friend Property InitialDocument As String

    ''' <summary>最初に出す文書の中の見出し（リンクの # の後。開く前に設定する。M2-40）。</summary>
    Friend Property InitialFragment As String

    ''' <summary>このビューワを開いたときにアクティブだったビューワ（あれば、その大きさを引き継いで少しずらして出す。M2-51）。開く前にホストが設定する。</summary>
    Friend Property PlacementSource As Form

    ''' <summary>次に読み込む文書で、描いた後にスクロールする見出し（読み込みを始めたら空にする）。</summary>
    Private _pendingFragment As String

    ''' <summary>文書の履歴（戻る・進む）。</summary>
    Private ReadOnly _history As New DocumentHistory()

    ''' <summary>本文の WebView2 を用意し終えた（CoreWebView2 が使える）。</summary>
    Private _viewerReady As Boolean

    ''' <summary>本文の WebView2 の設定と遷移の守り（M2-03）。</summary>
    Private _guard As WebViewGuard

    ''' <summary>本文が参照する画像の配信（ビューワでは、クラウドのみの画像も読む。利用者が文書を開いたため。04 §9）。</summary>
    Private _files As LocalFileServer

    ''' <summary>本文のページとのやり取り。</summary>
    Private _page As MarkdownPage

    ''' <summary>外部の画像（https）を読み込む（読み込んだテンプレートの CSP とそろえる。05 §3 の Q8。設定のビューワの値）。</summary>
    Private _externalImages As Boolean

    ''' <summary>文書の読み込みの番号（別の文書を開いたら進める。古い読み込みの結果は出さない）。</summary>
    Private _loadVersion As Integer

    ''' <summary>今の読み込みの取り消し（別の文書を開いたら、前の読み込みの変換を始めない・やめる）。</summary>
    Private _loadCancellation As Threading.CancellationTokenSource

    ''' <summary>
    ''' 最初の文書の読み込みと変換（本文の WebView2 を用意している間に、並行して進める。04 §10、M2-57）。用意できたときに出す文書が同じなら、この結果を使う。
    ''' </summary>
    Private _prefetch As Task(Of PreparedDocument)
    Private _prefetchPath As String

    ''' <summary>本文の代わりに案内を出した（このウィンドウでは、もう本文を出せない）。</summary>
    Private _guideShown As Boolean

    ''' <summary>本文を出せる（案内を出していない）。使い回すビューワを選ぶときに見る（M2-39）。</summary>
    Friend ReadOnly Property CanShowDocuments As Boolean
        Get
            Return Not _guideShown AndAlso Not IsDisposed
        End Get
    End Property

    ''' <summary>本文の代わりに出す案内の種類（プレビューと同じ。M2-02・M2-03。文言はデザイナの Label に置く）。</summary>
    Private Enum GuideKind
        ''' <summary>WebView2 ランタイムがない（入手方法とリンクを出す）。</summary>
        RuntimeMissing
        ''' <summary>ランタイムがない以外の理由で、用意できなかった。</summary>
        Failed
        ''' <summary>描画のプロセスが続けて止まった・ブラウザのプロセスが止まった。</summary>
        Stopped
    End Enum

    ''' <summary>ファイルパネルと目次パネルの幅（96 DPI での値。DPI が変わったときに合わせ直す）。</summary>
    Private _logicalFilePanelWidth As Integer
    Private _logicalTocWidth As Integer

    ''' <summary>分割の位置を DPI に合わせている途中（その間の位置の変化は、利用者の変更として覚えない）。</summary>
    Private _applyingDpiLayout As Boolean

    ''' <summary>DPI の合わせを始めたか（Load の後）。</summary>
    Private _layoutReady As Boolean

    Private Sub ViewerForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' デザイナの分割の位置は 96 DPI での値。フォームの自動拡大（AutoScaleMode.Dpi）はこれを広げないので、ここで合わせる（ExplorerForm と同じ。04 §1）
        _logicalFilePanelWidth = MainSplit.SplitterDistance
        _logicalTocWidth = ContentSplit.Panel2.Width
        RestoreWindowState()
        _layoutReady = True
        ApplyDpiLayout()
        ShowStatus(ViewerStatus.Empty)
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then AddHandler service.Loaded, AddressOf IndexService_Loaded
        ' 外部の画像を読み込むかは、ここで決めた値を、テンプレート（CSP）とサニタイズの両方に使う（M2-28。最初の文書の変換を先に始めるので、ここで決める）
        _externalImages = AppServices.Settings.Viewer.LoadExternalImages
        If Not String.IsNullOrEmpty(InitialDocument) Then
            _history.Navigate(InitialDocument)
            _pendingFragment = InitialFragment
            ' 本文の WebView2 を用意している間に、読み込みと変換を進めておく（04 §10、M2-57）
            _prefetchPath = InitialDocument
            _prefetch = PrepareAsync(InitialDocument, reloading:=False, Threading.CancellationToken.None)
        End If
        ShowCurrentHeader()
        InitializeViewer()
    End Sub

    ''' <summary>
    ''' 文書を開く（02 §7.3。M2-39）。履歴に積み（今の文書と同じなら積まずに読み直す）、本文に出す。本文の WebView2 を用意する前なら、用意できたときに出す。
    ''' fragment は、描いた後にスクロールする見出し（リンクの # の後。M2-40）。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Sub OpenDocument(path As String, Optional fragment As String = Nothing)
        If String.IsNullOrEmpty(path) OrElse IsDisposed Then Return
        _history.Navigate(path)
        _pendingFragment = fragment
        ShowCurrent()
    End Sub

    ''' <summary>履歴の今の文書を出す（見出し・戻る・進むを合わせ、本文を読み込む）。</summary>
    Private Sub ShowCurrent()
        ShowCurrentHeader()
        Dim path As String = _history.Current
        If path Is Nothing OrElse Not _viewerReady Then Return
        Dim fragment As String = _pendingFragment
        _pendingFragment = Nothing
        LoadDocument(path, fragment:=fragment)
    End Sub

    ''' <summary>題名・パス・戻る／進むのボタンを、履歴の今の文書に合わせる。</summary>
    Private Sub ShowCurrentHeader()
        Dim path As String = _history.Current
        BackButton.Enabled = _history.CanGoBack
        ForwardButton.Enabled = _history.CanGoForward
        If path Is Nothing Then
            Text = "MarkdownExplorer ビューワ"
            PathLabel.Text = ""
            Return
        End If
        Text = If(FolderPath.GetName(path), path) & " - MarkdownExplorer"
        PathLabel.ToolTipText = path & vbCrLf & "クリックでパスをコピー（Ctrl+Shift+C）"
        FitPathLabel()
    End Sub

    ''' <summary>
    ''' ツールバーのパスを、空いている幅に合わせて先頭を省略して出す（長いパスで右寄せのボタンを隠さない。M2-38 のレビュー）。全体はツールチップに出す。
    ''' </summary>
    Private Sub FitPathLabel()
        Dim path As String = _history.Current
        If path Is Nothing Then Return
        Dim others As Integer = 0
        For Each item As ToolStripItem In ViewerToolStrip.Items
            If item IsNot PathLabel AndAlso item.Available Then others += item.Width + item.Margin.Horizontal
        Next
        Dim available As Integer = ViewerToolStrip.DisplayRectangle.Width - others - PathLabel.Margin.Horizontal - LogicalToDeviceUnits(16)
        PathLabel.Text = FitText(path, available, PathLabel.Font)
    End Sub

    ''' <summary>text が width に収まらなければ、先頭を「…」にして、収まるだけの末尾を残す（末尾のファイル名を優先して見せる）。</summary>
    Private Shared Function FitText(text As String, width As Integer, font As Font) As String
        If width <= 0 Then Return ""
        If TextRenderer.MeasureText(text, font).Width <= width Then Return text
        ' 末尾の何文字を残せるか（残す文字が多いほど幅が広い。二分探索）
        Dim low As Integer = 0
        Dim high As Integer = text.Length
        While low < high
            Dim middle As Integer = (low + high + 1) \ 2
            If TextRenderer.MeasureText("…" & text.Substring(text.Length - middle), font).Width <= width Then
                low = middle
            Else
                high = middle - 1
            End If
        End While
        Return If(low = 0, "…", "…" & text.Substring(text.Length - low))
    End Function

    Private Sub ViewerToolStrip_SizeChanged(sender As Object, e As EventArgs) Handles ViewerToolStrip.SizeChanged
        FitPathLabel()
    End Sub

    ''' <summary>共有の環境で本文の WebView2 を作る（失敗は記録して、本文の代わりに案内を出す）。</summary>
    Private Async Sub InitializeViewer()
        Try
            Dim environment As CoreWebView2Environment = Await WebViewEnvironment.GetAsync()
            If IsDisposed Then Return
            Await ViewerView.EnsureCoreWebView2Async(environment)
            If IsDisposed Then Return
            _guard = New WebViewGuard(ViewerView, "ビューワ", AddressOf OnLinkRequested, AddressOf OnViewerUnusable)
            ' ビューワは、利用者が文書を開いたので、クラウドのみの画像も読む（04 §9）
            _files = New LocalFileServer(ViewerView.CoreWebView2, "ビューワ", AppServices.PreviewReads, New FileAttributesReader(), allowCloudDownload:=True)
            _guard.ViewNavigationAllowed = AddressOf _files.IsViewDocument
            _page = New MarkdownPage(ViewerView.CoreWebView2, "ビューワ")
            _page.LinkRequested = Sub(link) FollowLinkLater(link.Href, link.NewWindow)
            _page.NavigateRequested = AddressOf GoHistoryLater
            _page.HeadingChanged = AddressOf OnHeadingChanged
            _page.ZoomRequested = AddressOf ZoomLater
            _page.FindTextReceived = AddressOf FindTextLater
            _page.Painted = AddressOf AppServices.RecordDocumentShown
            _page.TemplateUri = PageTemplates.UriFor(_externalImages)
            ViewerView.CoreWebView2.Navigate(_page.TemplateUri)
            ApplyUserStyle()
            _viewerReady = True
            AppServices.Log.Write(LogLevel.Info, "ビューワの WebView2 を用意した")
            ' 最初の文書を先に変換しているなら、それが空打ちの代わりになる（並べて走らせると、最初の表示が遅れる。M2-57）
            If _prefetch Is Nothing Then AppServices.WarmUpConverter()
            ' 用意する前に開いた文書を出す
            ShowCurrent()
        Catch ex As WebView2RuntimeNotFoundException
            ' ランタイムがない（02 §1、M2-02）。本文の代わりに入手方法を案内する
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムが見つからないので、ビューワで表示できない", ex)
            If Not IsDisposed Then ShowGuide(GuideKind.RuntimeMissing)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' ウィンドウを閉じた・作っている途中で破棄された
            If Not IsDisposed Then AppServices.Log.Write(LogLevel.Warning, "ビューワの WebView2 を用意できなかった", ex)
        Catch ex As Exception
            ' 想定外。記録して、その旨を出す（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワの WebView2 を用意できなかった", ex)
            If Not IsDisposed Then ShowGuide(GuideKind.Failed)
        End Try
    End Sub

    ''' <summary>
    ''' 本文のフォント・文字サイズ（設定。M2-46a）と、独自 CSS（設定のファイル。M2-46）を、本文のページに差し込む。フォント・文字サイズはすぐに当て、独自 CSS は
    ''' 読めたら後ろに足す（独自 CSS で上書きできる）。独自 CSS を読めなければ、ステータスバーに出す。
    ''' </summary>
    Private Async Sub ApplyUserStyle()
        Try
            Dim fontCss As String = ViewerFont.ToCss(AppServices.Settings.Viewer.FontFamily, AppServices.Settings.Viewer.FontSize)
            If fontCss.Length > 0 Then _page.SetStyle(fontCss)
            Dim style As UserStyleRead = Await UserStyles.LoadAsync("ビューワ")
            If style Is Nothing OrElse IsDisposed OrElse _page Is Nothing Then Return
            If style.Css IsNot Nothing Then _page.SetStyle(If(fontCss.Length > 0, fontCss & vbLf, "") & style.Css)
            If style.Problem IsNot Nothing Then MessageLabel.Text = "独自 CSS を読めませんでした（" & style.Problem & "）"
        Catch ex As Exception
            ' 想定外（記録して、独自 CSS なしで続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 独自 CSS を差し込めなかった", ex)
        End Try
    End Sub

    ''' <summary>本文の代わりに案内を出す（02 §1、M2-02・M2-03）。このウィンドウの本文は、もう使わない。</summary>
    Private Sub ShowGuide(kind As GuideKind)
        ' 先に進めていた最初の文書の読み込みは、もう出さない（変換の結果を持ち続けない）
        DiscardPrefetch(_prefetch)
        _prefetch = Nothing
        ViewerRuntimeLabel.Visible = (kind = GuideKind.RuntimeMissing)
        ViewerRuntimeLink.Visible = (kind = GuideKind.RuntimeMissing)
        ViewerFailedLabel.Visible = (kind = GuideKind.Failed)
        ViewerStoppedLabel.Visible = (kind = GuideKind.Stopped)
        _viewerReady = False
        _guideShown = True
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        StopWatchingDocument()
        ViewerView.Visible = False
        ViewerGuidePanel.Visible = True
    End Sub

    ''' <summary>本文の描画のプロセスが続けて止まった・ブラウザのプロセスが止まった（M2-03）。</summary>
    Private Sub OnViewerUnusable()
        ShowGuide(GuideKind.Stopped)
    End Sub

    ''' <summary>WebView2 ランタイムの入手方法のページを、既定のブラウザで開く（利用者が押したときだけ。アプリ自身は通信しない）。</summary>
    Private Async Sub ViewerRuntimeLink_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles ViewerRuntimeLink.LinkClicked
        Try
            Await ShellLauncher.OpenUrlAsync(WebViewEnvironment.RuntimeDownloadUrl, Handle)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムのページを開けなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "ブラウザを開けませんでした: " & WebViewEnvironment.RuntimeDownloadUrl
        End Try
    End Sub

    ''' <summary>
    ''' 文書を読み（場所ごとの関所を通して、UI スレッドの外で）、変換・URL の書き換え・サニタイズ（UI スレッドの外で）をして、本文に出す（04 §7）。
    ''' ビューワは、利用者が開いたので、クラウドのみの文書も読む（04 §9）。大きさは 256MB まで（10MB を超えるものは、開く前に確かめている）。
    ''' 読み込みの途中で別の文書を開いたら、結果は出さない。出したら、文書のフォルダの監視を始める（自動リロード。M2-44）。
    ''' reloading は自動リロードの読み込み（クラウドのみになっていたら読まない。読めなくても前の表示を残す。<see cref="LoadFailed"/>）。
    ''' </summary>
    Private Async Sub LoadDocument(path As String, Optional keepScroll As Boolean = False, Optional fragment As String = Nothing, Optional reloading As Boolean = False)
        _loadVersion += 1
        Dim version As Integer = _loadVersion
        ' 利用者の読み込み（開く・F5）の間は、自動リロードを待たせる（F5 でクラウドのみのファイルを読んでいる途中に、読まない読み込みで取り消さないように）
        If Not reloading Then _userLoadVersion = version
        ' 前の読み込みの変換は、まだ始めていなければ始めない（読み込み〔関所の中〕は止められないので、終わった後に版を確かめて捨てる）
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        Dim cancellation As New Threading.CancellationTokenSource()
        _loadCancellation = cancellation
        Dim token As Threading.CancellationToken = cancellation.Token
        Try
            Dim prepared As PreparedDocument = Await TakePrepared(path, reloading, token)
            If IsDisposed OrElse version <> _loadVersion Then Return
            Dim result As GateResult(Of DocumentRead) = prepared.Result
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    LoadFailed(version, path, reloading, "時間内に読めませんでした（ネットワークの場所が応答しない、ダウンロードに時間がかかっているなど）。F5 で読み直せます。", Nothing)
                    ' 利用者が開いた文書は、場所が止まっていなくなったら、1 回だけ読み直す（M3-00a。その読み直しも時間切れなら、もう待たない）
                    If Not reloading AndAlso Not String.Equals(path, _recoveredPath, StringComparison.OrdinalIgnoreCase) Then
                        ReloadWhenPlaceRecovers(version, path, fragment)
                    End If
                    Return
                Case GateOutcome.Busy
                    LoadFailed(version, path, reloading, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", ReloadFailureKind.Retry)
                    Return
            End Select
            Dim read As DocumentRead = result.Value
            token.ThrowIfCancellationRequested()
            Select Case read.Kind
                Case DocumentReadKind.TooLarge
                    LoadFailed(version, path, reloading, ViewerDocument.TooLargeText(read.Size), ReloadFailureKind.Keep)
                    Return
                Case DocumentReadKind.NotText
                    LoadFailed(version, path, reloading, "文字のファイルではないので、表示できません。", ReloadFailureKind.Keep)
                    Return
                Case DocumentReadKind.NotFile
                    LoadFailed(version, path, reloading, "ファイルではないので、表示できません。", ReloadFailureKind.Gone)
                    Return
                Case DocumentReadKind.CloudOnly
                    ' 自動リロードでだけ起きる（利用者が開いたときは、クラウドのみでも読む）。勝手にダウンロードさせない（04 §9）
                    LoadFailed(version, path, reloading, "クラウドのみのファイルです。F5 で読み込みます。", ReloadFailureKind.Keep)
                    Return
            End Select
            Dim converted As SafeDocument = prepared.Converted
            ' 本文が参照する画像の判定（UNC の共有）に使うので、ページに出す前に設定する
            _files.DocumentPath = path
            _page.Show(converted.Html, New RenderTiming(path, prepared.Started, prepared.ReadMilliseconds, prepared.ConvertMilliseconds), keepScroll, fragment)
            ShowOutline(converted.Outline)
            ShowFilePanelFor(path)
            ShowStatus(ViewerStatus.For(read.EncodingName, read.Size, read.LastWriteTimeUtc))
            ClearReloadNotice()
            WatchDocument(path)
            _showingDocument = True
            ' 出せたので、時間切れの後の読み直しの印を外す（次に時間切れになったら、また 1 回読み直す）
            _recoveredPath = Nothing
            RefreshFind(reloading OrElse keepScroll)
        Catch ex As OperationCanceledException
            ' 別の文書を開いた・案内を出した（この読み込みの結果は出さない）
        Catch ex As DocumentTooComplexException
            LoadFailed(version, path, reloading, "入れ子が深すぎるので、表示できません。", ReloadFailureKind.Keep)
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, If(reloading, "ビューワの自動リロードで読めなかった: ", "ビューワで読めなかった: ") & path & "（" & ex.GetType().Name & "）")
            LoadFailed(version, path, reloading, "読めませんでした。" & DocumentReader.FailureText(ex, path), AutoReload.Classify(ex))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワで表示できなかった: " & path, ex)
            LoadFailed(version, path, reloading, "表示できませんでした（ログを確認してください）。", ReloadFailureKind.Keep)
        Finally
            If _userLoadVersion = version Then _userLoadVersion = 0
        End Try
    End Sub

    ''' <summary>文書の読み込みと変換の結果（<see cref="PrepareAsync"/>。M2-57）。</summary>
    Private NotInheritable Class PreparedDocument

        Friend Sub New(started As Long, result As GateResult(Of DocumentRead), readMilliseconds As Double, converted As SafeDocument, convertMilliseconds As Double)
            Me.Started = started
            Me.Result = result
            Me.ReadMilliseconds = readMilliseconds
            Me.Converted = converted
            Me.ConvertMilliseconds = convertMilliseconds
        End Sub

        ''' <summary>読み込みを始めた時刻（Stopwatch の値。表示の時間の始点）。</summary>
        Friend ReadOnly Property Started As Long
        Friend ReadOnly Property Result As GateResult(Of DocumentRead)
        Friend ReadOnly Property ReadMilliseconds As Double
        ''' <summary>変換した本文（読めて、文字のファイルだったときだけ。それ以外は Nothing）。</summary>
        Friend ReadOnly Property Converted As SafeDocument
        Friend ReadOnly Property ConvertMilliseconds As Double

    End Class

    ''' <summary>
    ''' path を読み（場所ごとの関所を通して、UI スレッドの外で）、読めたら変換・URL の書き換え・サニタイズをする（UI スレッドの外で）。ページには出さないので、
    ''' 本文の WebView2 を用意する前に始めてよい（M2-57）。外部の画像の扱いは <see cref="_externalImages"/>（Load で決める）に従う。UI スレッドで呼ぶ。
    ''' 変換できない（入れ子が深すぎるなど）・読めない（想定内・想定外）ときの例外は、そのまま返す（受け取った <see cref="LoadDocument"/> が扱う）。
    ''' </summary>
    Private Async Function PrepareAsync(path As String, reloading As Boolean, token As Threading.CancellationToken) As Task(Of PreparedDocument)
        Dim started As Long = Stopwatch.GetTimestamp()
        Dim reader As New FileAttributesReader()
        Dim result As GateResult(Of DocumentRead) =
            Await AppServices.PreviewReads.RunLongAsync(path, Function() DocumentReader.Read(path, reader, ViewerDocument.MaxBytes, allowCloudDownload:=Not reloading),
                                                        ReadGate.LongReadTimeout)
        Dim readMilliseconds As Double = RenderTiming.Since(started)
        If result.Outcome <> GateOutcome.Completed OrElse result.Value.Kind <> DocumentReadKind.Read Then
            Return New PreparedDocument(started, result, readMilliseconds, Nothing, 0)
        End If
        token.ThrowIfCancellationRequested()
        Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
        Dim externalImages As Boolean = _externalImages
        Dim converting As Long = Stopwatch.GetTimestamp()
        Dim text As String = result.Value.Text
        Dim converted As SafeDocument = Await Task.Run(Function() MarkdownConverter.ToSafeDocument(text, path, allowExternalImages:=externalImages, hardLineBreaks:=hardLineBreaks), token)
        Return New PreparedDocument(started, result, readMilliseconds, converted, RenderTiming.Since(converting))
    End Function

    ''' <summary>
    ''' path の読み込みと変換の結果を待つ Task。先に始めておいた最初の文書の読み込み（<see cref="_prefetch"/>）が同じ文書なら、それを使う（自動リロードでは
    ''' 使わない）。使わなかった先の読み込みは捨てる。
    ''' </summary>
    Private Function TakePrepared(path As String, reloading As Boolean, token As Threading.CancellationToken) As Task(Of PreparedDocument)
        Dim prefetch As Task(Of PreparedDocument) = _prefetch
        _prefetch = Nothing
        If prefetch IsNot Nothing Then
            If Not reloading AndAlso String.Equals(_prefetchPath, path, StringComparison.OrdinalIgnoreCase) Then Return prefetch
            DiscardPrefetch(prefetch)
        End If
        Return PrepareAsync(path, reloading, token)
    End Function

    ''' <summary>
    ''' 使わなかった先の読み込みを捨てる（出す前に別の文書を開いた・閉じた）。失敗していたら、Debug の記録だけにする（その文書は出さないので、知らせない。
    ''' 例外を観測しないまま残さない）。
    ''' </summary>
    Private Shared Sub DiscardPrefetch(prefetch As Task(Of PreparedDocument))
        If prefetch Is Nothing Then Return
        prefetch.ContinueWith(
            Sub(done) AppServices.Log.Write(LogLevel.Debug, "ビューワ: 使わなかった先の読み込みが失敗していた", done.Exception),
            Threading.CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted Or TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default)
    End Sub

    ''' <summary>時間切れの後に、場所が止まっていなくなるのを待つ間（確かめる間隔と、待つ上限）。</summary>
    Private Shared ReadOnly RecoverCheckInterval As TimeSpan = TimeSpan.FromSeconds(2)
    Private Shared ReadOnly RecoverWaitLimit As TimeSpan = TimeSpan.FromMinutes(5)

    ''' <summary>時間切れの後に読み直した文書（その読み直しも時間切れなら、もう読み直さない。出せたら Nothing に戻す）。</summary>
    Private _recoveredPath As String

    ''' <summary>
    ''' 利用者が開いた文書の読み込みが時間切れになったら、関所の場所が止まっていなくなる（時間切れの読み込みが返る。順番待ちの時間切れなら、すぐ）のを待ち、
    ''' 同じ文書を出したままなら 1 回だけ読み直す（M3-00a。ダウンロードが 2 分を超えて終わったときなど）。見出しの位置（fragment）も引き継ぐ。別の文書を開いた・
    ''' ほかの読み込みが始まった・閉じた・5 分たったら、やめる。
    ''' </summary>
    Private Async Sub ReloadWhenPlaceRecovers(version As Integer, path As String, fragment As String)
        Try
            Dim waited As TimeSpan = TimeSpan.Zero
            Do
                Await Task.Delay(RecoverCheckInterval)
                waited += RecoverCheckInterval
                If IsDisposed OrElse version <> _loadVersion Then Return
                If Not AppServices.PreviewReads.IsStalled(path) Then Exit Do
                If waited >= RecoverWaitLimit Then Return
            Loop
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 時間切れの読み込みが返ったので、読み直す: " & path)
            _recoveredPath = path
            LoadDocument(path, keepScroll:=False, fragment:=fragment)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 時間切れの後の読み直しの途中で想定外のエラー", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 読み込みに失敗した（今の読み込みのときだけ扱う）。利用者が開いた読み込みなら、本文の代わりに知らせを出し、自動リロードをやめる。自動リロードの読み込みなら、
    ''' 前の表示を残す（02 §7.4）。kind が Gone（削除・移動された）ならその旨を、Keep ならステータスバーに理由を出し、Retry（共有違反など）なら間を置いてやり直す。
    ''' Nothing なら何も出さない（応答しない場所。次の保存の知らせで読み直す）。
    ''' </summary>
    Private Sub LoadFailed(version As Integer, path As String, reloading As Boolean, text As String, kind As ReloadFailureKind?)
        If IsDisposed OrElse version <> _loadVersion Then Return
        If Not reloading Then
            ShowNotice(version, text)
            Return
        End If
        If Not kind.HasValue Then
            AppServices.Log.Write(LogLevel.Info, "ビューワの自動リロードで読めなかったので、前の表示を残す: " & path & "（" & text & "）")
            Return
        End If
        Select Case kind.Value
            Case ReloadFailureKind.Gone
                AppServices.Log.Write(LogLevel.Info, "ビューワ: 表示中のファイルがなくなった（前の表示を残す）: " & path)
                ShowReloadNotice("このファイルは削除されたか、移動されました（前の表示のままです）。")
            Case ReloadFailureKind.Retry
                RetryAutoReload(version, path)
            Case Else
                ShowReloadNotice("更新を表示できませんでした（前の表示のままです）: " & text)
        End Select
    End Sub

    ''' <summary>今の読み込みのときだけ、知らせを出す（本文の画像の判定の基準は外す）。自動リロードはやめる（次に文書を出したら始め直す）。</summary>
    Private Sub ShowNotice(version As Integer, text As String)
        If IsDisposed OrElse version <> _loadVersion OrElse _page Is Nothing Then Return
        _files.DocumentPath = Nothing
        _page.ShowNotice(text)
        ShowStatus(ViewerStatus.Empty)
        ShowOutline(Nothing)
        ClearReloadNotice()
        StopWatchingDocument()
        _showingDocument = False
        RefreshFind(False)
    End Sub

    ''' <summary>
    ''' 目次パネルに、文書の見出し（H1〜H4）を階層で出す（02 §7.2。M2-41。段が飛んでいても、手前の浅い見出しの下に置く）。items が Nothing なら空にする。
    ''' </summary>
    Private Sub ShowOutline(items As IReadOnlyList(Of OutlineItem))
        TocTree.BeginUpdate()
        Try
            TocTree.Nodes.Clear()
            _tocNodes.Clear()
            _outlineVersion += 1
            If items Is Nothing Then Return
            Dim parents As New List(Of Tuple(Of Integer, TreeNode))()
            For Each item As OutlineItem In items
                While parents.Count > 0 AndAlso parents(parents.Count - 1).Item1 >= item.Level
                    parents.RemoveAt(parents.Count - 1)
                End While
                Dim text As String = If(item.Text.Length = 0, "（見出し）", item.Text)
                Dim node As New TreeNode(text) With {.Tag = item.Id, .ToolTipText = text}
                If parents.Count = 0 Then
                    TocTree.Nodes.Add(node)
                Else
                    parents(parents.Count - 1).Item2.Nodes.Add(node)
                End If
                parents.Add(Tuple.Create(item.Level, node))
                If Not String.IsNullOrEmpty(item.Id) AndAlso Not _tocNodes.ContainsKey(item.Id) Then _tocNodes.Add(item.Id, node)
            Next
            TocTree.ExpandAll()
            If TocTree.Nodes.Count > 0 Then TocTree.Nodes(0).EnsureVisible()
        Finally
            TocTree.EndUpdate()
        End Try
    End Sub

    ''' <summary>目次の見出しをクリックした（＋・－の所は除く）。本文のその見出しへスクロールする（M2-41）。</summary>
    Private Sub TocTree_NodeMouseClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles TocTree.NodeMouseClick
        If e.Button <> MouseButtons.Left Then Return
        Dim hit As TreeViewHitTestInfo = TocTree.HitTest(e.Location)
        If hit.Location = TreeViewHitTestLocations.PlusMinus Then Return
        ScrollToHeading(e.Node)
    End Sub

    ''' <summary>目次をキーで選んだ（↑↓）・Enter を押した。本文のその見出しへスクロールする。</summary>
    Private Sub TocTree_AfterSelect(sender As Object, e As TreeViewEventArgs) Handles TocTree.AfterSelect
        If e.Action = TreeViewAction.ByKeyboard Then ScrollToHeading(e.Node)
    End Sub

    Private Sub TocTree_KeyDown(sender As Object, e As KeyEventArgs) Handles TocTree.KeyDown
        If e.KeyCode <> Keys.Enter OrElse TocTree.SelectedNode Is Nothing Then Return
        e.Handled = True
        e.SuppressKeyPress = True
        ScrollToHeading(TocTree.SelectedNode)
    End Sub

    Private Sub ScrollToHeading(node As TreeNode)
        Dim id As String = If(node Is Nothing, Nothing, TryCast(node.Tag, String))
        If String.IsNullOrEmpty(id) OrElse _page Is Nothing OrElse Not _viewerReady Then Return
        _tocChosenAt = Stopwatch.GetTimestamp()
        _page.ScrollToHeading(id)
    End Sub

    ''' <summary>目次の見出しの id → 行（今の位置の強調に使う。M2-42）。</summary>
    Private ReadOnly _tocNodes As New Dictionary(Of String, TreeNode)(StringComparer.Ordinal)

    ''' <summary>利用者が目次で見出しを選んだ時刻（その直後は、ページからの今の位置で選択を動かさない）。</summary>
    Private _tocChosenAt As Long

    ''' <summary>目次で選んだ直後の待ちの間に届いた今の見出しと、待っているか（M2-42）。</summary>
    Private _heldHeading As String
    Private _holdingHeading As Boolean

    ''' <summary>目次を作り直した回数（待ちの間に文書が替わったら、待っていた見出しを捨てる）。</summary>
    Private _outlineVersion As Integer

    ''' <summary>目次で選んだ直後に、ページからの今の位置を受けない時間（ミリ秒）。</summary>
    Private Const TocChoiceHoldMilliseconds As Double = 1000

    ''' <summary>
    ''' 本文の今の見出しが変わった（ページから。M2-42）。目次のその行を選んで見えるようにする（スクロールは起こさない）。最初の見出しより上なら選択を外す。
    ''' 利用者が目次で選んだ直後（1 秒）は動かさず、その間に届いたものは待ちが明けてから当てはめる（いちばん下の見出しは上端まで来ないので、選んだ行から
    ''' 別の行へすぐ飛ばないように）。
    ''' </summary>
    Private Async Sub OnHeadingChanged(id As String)
        If IsDisposed Then Return
        Dim remaining As Double = TocChoiceHoldMilliseconds - RenderTiming.Since(_tocChosenAt)
        If remaining > 0 Then
            ' 待つ間に届いたものは、最後の 1 つを覚えておき、待ちが明けたら当てはめる（その間に目次を作り直したら捨てる）
            _heldHeading = id
            If _holdingHeading Then Return
            _holdingHeading = True
            Dim outline As Integer = _outlineVersion
            Try
                Await Task.Delay(CInt(Math.Ceiling(remaining)))
            Finally
                _holdingHeading = False
            End Try
            If IsDisposed OrElse outline <> _outlineVersion Then Return
            OnHeadingChanged(_heldHeading)
            Return
        End If
        Dim node As TreeNode = Nothing
        If Not String.IsNullOrEmpty(id) Then _tocNodes.TryGetValue(id, node)
        If TocTree.SelectedNode Is node Then Return
        TocTree.SelectedNode = node
        If node IsNot Nothing Then node.EnsureVisible()
    End Sub

    ''' <summary>ステータスバーに、文字コード・大きさ・更新日時を出す（03 §2 の (5)。M2-39a。空の欄は隠し、区切り線だけが残らないようにする）。</summary>
    Private Sub ShowStatus(status As ViewerStatus)
        SetStatusLabel(EncodingLabel, status.EncodingText)
        SetStatusLabel(FileSizeLabel, status.SizeText)
        SetStatusLabel(ModifiedLabel, status.ModifiedText)
    End Sub

    Private Shared Sub SetStatusLabel(label As ToolStripStatusLabel, text As String)
        label.Text = text
        label.Visible = text.Length > 0
    End Sub

    ''' <summary>戻る（Alt+←・ツールバー・マウスのサイドボタン）。</summary>
    Private Sub GoBack()
        If IsDisposed OrElse _history.GoBack() Is Nothing Then Return
        _pendingFragment = Nothing
        ShowCurrent()
    End Sub

    ''' <summary>進む（Alt+→・ツールバー・マウスのサイドボタン）。</summary>
    Private Sub GoForward()
        If IsDisposed OrElse _history.GoForward() Is Nothing Then Return
        _pendingFragment = Nothing
        ShowCurrent()
    End Sub

    Private Sub BackButton_Click(sender As Object, e As EventArgs) Handles BackButton.Click
        GoBack()
    End Sub

    Private Sub ForwardButton_Click(sender As Object, e As EventArgs) Handles ForwardButton.Click
        GoForward()
    End Sub

    ''' <summary>本文の上のマウスのサイドボタン（back が True なら戻る）。後で行う（閉じる途中なら何もしない）。</summary>
    Private Sub GoHistoryLater(back As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(If(back, New MethodInvoker(AddressOf GoBack), New MethodInvoker(AddressOf GoForward)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>ウィンドウのどこでも効くキー（03 §5.2。ほかのキーは、それぞれの機能のタスクで足す）。</summary>
    Private Function WindowKeyAction(keyData As Keys) As MethodInvoker
        Select Case keyData
            Case Keys.Alt Or Keys.Left
                Return AddressOf GoBack
            Case Keys.Alt Or Keys.Right
                Return AddressOf GoForward
            Case Keys.F5
                Return AddressOf ReloadDocument
            Case Keys.Control Or Keys.W
                Return AddressOf Close
            Case Keys.Control Or Keys.Oemcomma
                Return AddressOf OpenSettings
            Case Keys.Control Or Keys.Oemplus, Keys.Control Or Keys.Shift Or Keys.Oemplus, Keys.Control Or Keys.Add
                ' Ctrl++（日本語の配列では Shift+; の「+」。Ctrl+; と、英語の配列の Ctrl+= も同じキー）
                Return AddressOf ZoomIn
            Case Keys.Control Or Keys.OemMinus, Keys.Control Or Keys.Subtract
                Return AddressOf ZoomOut
            Case Keys.Control Or Keys.D0, Keys.Control Or Keys.NumPad0
                Return AddressOf ResetZoom
            Case Keys.Control Or Keys.Shift Or Keys.O
                Return AddressOf LocateDocument
            Case Keys.Control Or Keys.Shift Or Keys.E
                Return AddressOf OpenInEditor
            Case Keys.Control Or Keys.Shift Or Keys.C
                Return AddressOf CopyDocumentPath
            Case Keys.Control Or Keys.B
                Return AddressOf ToggleFilePanel
            Case Keys.Control Or Keys.Shift Or Keys.B
                Return AddressOf ToggleTocPanel
            Case Keys.Control Or Keys.P
                Return AddressOf ShowQuickOpen
            Case Keys.Control Or Keys.F
                Return AddressOf ShowFind
            Case Keys.F3
                Return AddressOf FindNext
            Case Keys.Shift Or Keys.F3
                Return AddressOf FindPrevious
            Case Keys.F11
                Return AddressOf ToggleFocusMode
            Case Keys.Escape
                ' ページ内検索を開いていれば閉じ、集中モードなら抜ける（どちらでもなければ何もしない）
                If FindStrip.Visible Then Return AddressOf HideFind
                If _focusMode Then Return AddressOf ExitFocusMode
        End Select
        Return Nothing
    End Function

    ' ---- Markdown クイックオープン（02 §7.4・03 §2.1。M2-52） ----

    ''' <summary>開いているクイックオープン（なければ Nothing）。</summary>
    Private _quickOpen As QuickOpenForm

    ''' <summary>Markdown クイックオープンを出す（Ctrl+P）。出していれば前に出す。</summary>
    Private Sub ShowQuickOpen()
        If IsDisposed OrElse Not _viewerReady Then Return
        If _quickOpen IsNot Nothing AndAlso Not _quickOpen.IsDisposed Then
            _quickOpen.Activate()
            Return
        End If
        Dim form As New QuickOpenForm() With {.Chosen = AddressOf OpenFromQuickOpen}
        AddHandler form.FormClosed, Sub(sender, e) _quickOpen = Nothing
        _quickOpen = form
        form.Show(Me)
    End Sub

    ''' <summary>クイックオープンで選んだ文書を、このビューワで開く（履歴に積み、利用として数える。大きい文書は開く前に確かめる）。</summary>
    Private Sub OpenFromQuickOpen(path As String, size As Long)
        If IsDisposed OrElse String.IsNullOrEmpty(path) Then Return
        If Not HostForm.ConfirmLargeDocument(Me, path, size) OrElse IsDisposed Then Return
        Activate()
        OpenDocument(path)
        AppServices.RecordUsage(path, False)
    End Sub

    ' ---- 外部エディタで開く（03 §2 の [Edit]・03 §5.2・02 §8。M2-54） ----

    Private Sub EditButton_Click(sender As Object, e As EventArgs) Handles EditButton.Click
        OpenInEditor()
    End Sub

    ''' <summary>
    ''' 表示中の文書を、外部エディタで、今見えている先頭の行で開く（Ctrl+Shift+E）。行はページに尋ね、わからなければ 1 行目。開けなければステータスバーに出す。
    ''' </summary>
    Private Async Sub OpenInEditor()
        Try
            Dim path As String = _history.Current
            If IsDisposed OrElse path Is Nothing Then Return
            Dim line As Integer = 1
            If _viewerReady AndAlso _page IsNot Nothing AndAlso _showingDocument Then
                Dim top As Integer = Await _page.RequestTopLineAsync(500)
                If top > 0 Then line = top
            End If
            If IsDisposed Then Return
            Dim problem As String = Await EditorLauncher.OpenAsync(path, line)
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.Text = problem
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 外部エディタで開けなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "外部エディタで開けませんでした（ログを確認してください）"
        End Try
    End Sub

    ' ---- ファイルの場所を開く（03 §2 の [Locate]・03 §5.2。M2-49） ----

    Private Sub LocateButton_Click(sender As Object, e As EventArgs) Handles LocateButton.Click
        LocateDocument()
    End Sub

    ''' <summary>
    ''' 表示中の文書の場所を、エクスプローラウィンドウで開いて、その文書を選ぶ（Ctrl+Shift+O）。最後にアクティブだったエクスプローラウィンドウを使い、なければ新しく開く。
    ''' </summary>
    Private Sub LocateDocument()
        Dim path As String = _history.Current
        If IsDisposed OrElse path Is Nothing Then Return
        Dim folder As String = FolderPath.GetParent(path)
        Dim host As HostForm = My.Application.Host
        If folder Is Nothing OrElse host Is Nothing Then Return
        host.ShowInExplorer(folder, FolderPath.GetName(path))
    End Sub

    ' ---- ファイルパスのコピー（03 §2 のファイルパス・03 §5.2。M2-49a） ----

    Private Sub PathLabel_Click(sender As Object, e As EventArgs) Handles PathLabel.Click
        CopyDocumentPath()
    End Sub

    ''' <summary>
    ''' 表示中の文書のパスを、文字としてクリップボードに入れる（Ctrl+Shift+C・ツールバーのパスのクリック）。ほかのアプリがクリップボードを使っていて入れられなければ、
    ''' 少し間を置いてやり直し、だめならステータスバーに出す。
    ''' </summary>
    Private Sub CopyDocumentPath()
        Dim path As String = _history.Current
        If IsDisposed OrElse path Is Nothing Then Return
        Try
            Clipboard.SetDataObject(path, True, 5, 100)
            MessageLabel.Text = "パスをコピーしました: " & path
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内）
            AppServices.Log.Write(LogLevel.Warning, "ビューワ: パスをクリップボードに入れられなかった", ex)
            MessageLabel.Text = "パスをコピーできませんでした（ほかのアプリがクリップボードを使っています）"
        End Try
    End Sub

    ' ---- パネルの表示（03 §2 の [Panels]・03 §5.2。M2-48） ----

    ''' <summary>パネルのメニューを開く。今の表示に印を付ける。</summary>
    Private Sub PanelsButton_DropDownOpening(sender As Object, e As EventArgs) Handles PanelsButton.DropDownOpening
        FilePanelItem.Checked = Not MainSplit.Panel1Collapsed
        TocPanelItem.Checked = Not ContentSplit.Panel2Collapsed
    End Sub

    Private Sub FilePanelItem_Click(sender As Object, e As EventArgs) Handles FilePanelItem.Click
        ToggleFilePanel()
    End Sub

    Private Sub TocPanelItem_Click(sender As Object, e As EventArgs) Handles TocPanelItem.Click
        ToggleTocPanel()
    End Sub

    ''' <summary>ファイルパネルの表示を切り替える（Ctrl+B）。</summary>
    Private Sub ToggleFilePanel()
        SetFilePanelVisible(MainSplit.Panel1Collapsed)
    End Sub

    ''' <summary>目次パネルの表示を切り替える（Ctrl+Shift+B）。</summary>
    Private Sub ToggleTocPanel()
        SetTocPanelVisible(ContentSplit.Panel2Collapsed)
    End Sub

    ''' <summary>
    ''' ファイルパネルを出す・隠す。隠すパネルにフォーカスがあれば、本文へ移す。出すときは、覚えている幅に戻す（隠している間に DPI が変わっても）。
    ''' 本文は、隠した分だけ広がる（目次パネルの幅は変わらない）。
    ''' </summary>
    Private Sub SetFilePanelVisible(visible As Boolean)
        If IsDisposed OrElse MainSplit.Panel1Collapsed = Not visible Then Return
        If Not visible AndAlso MainSplit.Panel1.ContainsFocus Then FocusBody()
        MainSplit.Panel1Collapsed = Not visible
        If visible Then ApplyDpiLayout()
    End Sub

    ''' <summary>目次パネルを出す・隠す（ファイルパネルと同じ）。</summary>
    Private Sub SetTocPanelVisible(visible As Boolean)
        If IsDisposed OrElse ContentSplit.Panel2Collapsed = Not visible Then Return
        If Not visible AndAlso ContentSplit.Panel2.ContainsFocus Then FocusBody()
        ContentSplit.Panel2Collapsed = Not visible
        If visible Then ApplyDpiLayout()
    End Sub

    ''' <summary>本文へフォーカスを移す（本文を出せないときは、ウィンドウへ）。</summary>
    Private Sub FocusBody()
        If ViewerView.Visible Then
            ViewerView.Focus()
        Else
            Focus()
        End If
    End Sub

    ' ---- 集中モード（02 §7.4・03 §5.2。M2-48a） ----

    ''' <summary>集中モード中か。</summary>
    Private _focusMode As Boolean

    ''' <summary>集中モードに入る前のパネルの表示（抜けたら戻す）。</summary>
    Private _filePanelBeforeFocus As Boolean
    Private _tocPanelBeforeFocus As Boolean

    ''' <summary>集中モードを切り替える（F11）。</summary>
    Private Sub ToggleFocusMode()
        If _focusMode Then
            ExitFocusMode()
        Else
            EnterFocusMode()
        End If
    End Sub

    ''' <summary>
    ''' 集中モードに入る（02 §7.4）。左右のパネル・ツールバー・ステータスバーを隠し、本文だけを出す（ページ内検索のバーは、出していればそのまま）。
    ''' ウィンドウの大きさは変えない。
    ''' </summary>
    Private Sub EnterFocusMode()
        If IsDisposed OrElse _focusMode Then Return
        _focusMode = True
        _filePanelBeforeFocus = Not MainSplit.Panel1Collapsed
        _tocPanelBeforeFocus = Not ContentSplit.Panel2Collapsed
        SuspendLayout()
        Try
            SetFilePanelVisible(False)
            SetTocPanelVisible(False)
            ViewerToolStrip.Visible = False
            StatusBar.Visible = False
        Finally
            ResumeLayout()
        End Try
    End Sub

    ''' <summary>集中モードを抜ける（Esc・F11）。ツールバー・ステータスバーを出し、パネルを入る前の表示に戻す。</summary>
    Private Sub ExitFocusMode()
        If IsDisposed OrElse Not _focusMode Then Return
        _focusMode = False
        SuspendLayout()
        Try
            ViewerToolStrip.Visible = True
            StatusBar.Visible = True
        Finally
            ResumeLayout()
        End Try
        SetFilePanelVisible(_filePanelBeforeFocus)
        SetTocPanelVisible(_tocPanelBeforeFocus)
    End Sub

    ' ---- ページ内検索（02 §7.4・03 §5.2。M2-47） ----

    ''' <summary>照合に使う本文の文字（本文ごと。まだ受け取っていなければ Nothing）。</summary>
    Private _find As PageFind

    ''' <summary>本文の文字を頼んで待っている本文の番号（待っていなければ 0）と、届いたときの照合のしかた。</summary>
    Private _findWaiting As Integer
    Private _findPendingScroll As Boolean
    Private _findPendingKeep As Boolean

    ''' <summary>今の一致の範囲と、今の一致の番号（0 から）。</summary>
    Private _findMatches As New List(Of TextRange)()
    Private _findIndex As Integer

    ''' <summary>照合を始めた回数（古い照合の結果は出さない）。</summary>
    Private _findVersion As Integer

    ''' <summary>本文（Markdown）を出している（知らせを出しているときは False。検索するものがない）。</summary>
    Private _showingDocument As Boolean

    ''' <summary>検索のバーを出して、検索語を選ぶ（Ctrl+F）。検索語があれば、照合し直す。</summary>
    Private Sub ShowFind()
        If IsDisposed OrElse Not _viewerReady Then Return
        FindStrip.Visible = True
        FindBox.Focus()
        FindBox.SelectAll()
        If FindBox.Text.Trim().Length > 0 Then RunFind(scroll:=True, keepIndex:=False)
    End Sub

    ''' <summary>検索のバーを閉じ、強調を消して、本文へフォーカスを戻す（Esc・閉じる）。</summary>
    Private Sub HideFind()
        If IsDisposed OrElse Not FindStrip.Visible Then Return
        FindTimer.Stop()
        _findVersion += 1
        _findMatches = New List(Of TextRange)()
        FindCountLabel.Text = ""
        FindStrip.Visible = False
        If _page IsNot Nothing Then _page.ClearFind()
        If ViewerView.Visible Then ViewerView.Focus()
    End Sub

    Private Sub FindCloseButton_Click(sender As Object, e As EventArgs) Handles FindCloseButton.Click
        HideFind()
    End Sub

    Private Sub FindPrevButton_Click(sender As Object, e As EventArgs) Handles FindPrevButton.Click
        FindPrevious()
    End Sub

    Private Sub FindNextButton_Click(sender As Object, e As EventArgs) Handles FindNextButton.Click
        FindNext()
    End Sub

    ''' <summary>検索語を打った（少し待ってから照合する。続けて打ったら 1 回だけ）。</summary>
    Private Sub FindBox_TextChanged(sender As Object, e As EventArgs) Handles FindBox.TextChanged
        FindTimer.Stop()
        FindTimer.Start()
    End Sub

    Private Sub FindTimer_Tick(sender As Object, e As EventArgs) Handles FindTimer.Tick
        FindTimer.Stop()
        RunFind(scroll:=True, keepIndex:=False)
    End Sub

    ''' <summary>検索語の欄のキー（Enter は次、Shift+Enter は前。Esc はウィンドウのキー〔WindowKeyAction〕で閉じる）。</summary>
    Private Sub FindBox_KeyDown(sender As Object, e As KeyEventArgs) Handles FindBox.KeyDown
        Select Case e.KeyData
            Case Keys.Enter
                FindNext()
            Case Keys.Shift Or Keys.Enter
                FindPrevious()
            Case Else
                Return
        End Select
        e.Handled = True
        e.SuppressKeyPress = True
    End Sub

    Private Sub FindNext()
        MoveFind(True)
    End Sub

    Private Sub FindPrevious()
        MoveFind(False)
    End Sub

    ''' <summary>
    ''' 次（forward が False なら前）の一致へ移る（F3・Shift+F3・Enter）。検索のバーを出していなければ出す。打った後の待ちの間なら、待たずに照合する（最初の一致へ）。
    ''' </summary>
    Private Sub MoveFind(forward As Boolean)
        If IsDisposed OrElse Not _viewerReady Then Return
        If Not FindStrip.Visible Then
            ShowFind()
            Return
        End If
        If FindTimer.Enabled Then
            FindTimer.Stop()
            RunFind(scroll:=True, keepIndex:=False)
            Return
        End If
        Dim count As Integer = _findMatches.Count
        If count = 0 OrElse _find Is Nothing OrElse _page Is Nothing Then Return
        _findIndex = (_findIndex + If(forward, 1, -1) + count) Mod count
        _page.MoveFind(_find.Sequence, _findIndex)
        FindCountLabel.Text = PageFind.Describe(_findIndex, count)
    End Sub

    ''' <summary>
    ''' 検索語で照合して、一致を強調する（02 §7.4）。本文の文字をまだ受け取っていなければ頼み、届いたら照合し直す。照合は UI スレッドの外で行う。
    ''' scroll は今の一致へスクロールするか、keepIndex は今の一致の番号を保つか（自動リロード・読み直しの後）。
    ''' </summary>
    Private Async Sub RunFind(scroll As Boolean, keepIndex As Boolean)
        _findVersion += 1
        Dim version As Integer = _findVersion
        Try
            If IsDisposed OrElse _page Is Nothing OrElse Not _viewerReady Then Return
            Dim query As String = FindBox.Text
            If String.IsNullOrWhiteSpace(query) Then
                _findMatches = New List(Of TextRange)()
                _page.ClearFind()
                FindCountLabel.Text = ""
                Return
            End If
            If Not _showingDocument Then
                ' 知らせを出している（本文がない）
                _findMatches = New List(Of TextRange)()
                FindCountLabel.Text = PageFind.Describe(0, 0)
                Return
            End If
            Dim find As PageFind = _find
            If find Is Nothing OrElse find.Sequence <> _page.Sequence Then
                ' 本文の文字を頼む（届いたら、このしかたで照合し直す）
                _find = Nothing
                _findWaiting = _page.Sequence
                _findPendingScroll = scroll
                _findPendingKeep = keepIndex
                _page.RequestFindText()
                Return
            End If
            Dim matches As List(Of TextRange) = Await Task.Run(Function() find.Find(query))
            If IsDisposed OrElse version <> _findVersion OrElse _find IsNot find OrElse Not FindStrip.Visible Then Return
            Dim index As Integer = If(keepIndex, Math.Max(0, Math.Min(_findIndex, matches.Count - 1)), 0)
            _findMatches = matches
            _findIndex = index
            _page.ShowFindHits(find.Sequence, find.TextLength, matches, index, scroll)
            FindCountLabel.Text = PageFind.Describe(index, matches.Count)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: ページ内検索に失敗した", ex)
        End Try
    End Sub

    ''' <summary>本文の文字が届いた（ページから。WebView2 のイベントの中なので、後に回す）。</summary>
    Private Sub FindTextLater(text As PageFindText)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() OnFindText(text)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>本文の文字を正規化して（UI スレッドの外で）覚え、待っていた照合をやり直す。</summary>
    Private Async Sub OnFindText(text As PageFindText)
        Try
            If IsDisposed OrElse text.Sequence <> _findWaiting Then Return
            _findWaiting = 0
            Dim normalizer As New TextNormalizer(AppServices.Settings.Search.UnifyKana)
            Dim find As PageFind = Await Task.Run(Function() New PageFind(text.Text, text.Sequence, normalizer))
            If IsDisposed OrElse _page Is Nothing OrElse find.Sequence <> _page.Sequence Then Return
            _find = find
            If FindStrip.Visible Then RunFind(_findPendingScroll, _findPendingKeep)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: ページ内検索の本文を用意できなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 本文を替えた・知らせを出した。覚えた本文の文字を捨て、検索のバーを出していて検索語があれば、新しい本文で照合し直す（スクロールはしない。読み直しなら
    ''' 今の一致の番号を保つ）。
    ''' </summary>
    Private Sub RefreshFind(sameDocument As Boolean)
        _find = Nothing
        _findWaiting = 0
        _findMatches = New List(Of TextRange)()
        If Not FindStrip.Visible OrElse FindBox.Text.Trim().Length = 0 Then Return
        FindCountLabel.Text = ""
        RunFind(scroll:=False, keepIndex:=sameDocument)
    End Sub

    ' ---- 配色（03 §2 の [Theme]。M2-46b） ----

    ''' <summary>配色のメニューを開く。今の設定に印を付ける。</summary>
    Private Sub ThemeButton_DropDownOpening(sender As Object, e As EventArgs) Handles ThemeButton.DropDownOpening
        Dim theme As ViewerTheme = AppServices.Settings.Viewer.Theme
        ThemeSystemItem.Checked = theme = ViewerTheme.System
        ThemeLightItem.Checked = theme = ViewerTheme.Light
        ThemeDarkItem.Checked = theme = ViewerTheme.Dark
    End Sub

    Private Sub ThemeSystemItem_Click(sender As Object, e As EventArgs) Handles ThemeSystemItem.Click
        ChangeTheme(ViewerTheme.System)
    End Sub

    Private Sub ThemeLightItem_Click(sender As Object, e As EventArgs) Handles ThemeLightItem.Click
        ChangeTheme(ViewerTheme.Light)
    End Sub

    Private Sub ThemeDarkItem_Click(sender As Object, e As EventArgs) Handles ThemeDarkItem.Click
        ChangeTheme(ViewerTheme.Dark)
    End Sub

    ''' <summary>
    ''' 本文の配色を変えて保存する（02 §7.4。07 §1 #119）。WebView2 のプロファイルの設定なので、開いているプレビュー・ビューワのすべての本文に、すぐ効く
    ''' （このビューワの WebView2 を使えないときは、次に用意する WebView2 から効く）。保存は UI スレッドの外で行い、できなければステータスバーに出す。
    ''' </summary>
    Private Async Sub ChangeTheme(theme As ViewerTheme)
        Try
            If IsDisposed OrElse AppServices.Settings.Viewer.Theme = theme Then Return
            AppServices.Settings.Viewer.Theme = theme
            If _viewerReady AndAlso ViewerView.CoreWebView2 IsNot Nothing Then WebViewGuard.ApplyTheme(ViewerView.CoreWebView2, theme)
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 配色を変えた: " & theme.ToString())
            Dim saved As Boolean = Await AppServices.SaveSettingsAsync()
            If Not saved AndAlso Not IsDisposed Then
                ' 設定が壊れていた回は、仕様どおり自動では保存しない（M3-00c）。そう伝える
                MessageLabel.Text = If(AppServices.AutoSaveSuppressed,
                                       "設定が壊れていたため、この回は配色を保存しません（設定ウィンドウで適用すると保存されます）",
                                       "配色を保存できませんでした（次に起動したときは、元の配色に戻ります）")
            End If
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 配色を変えられなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "配色を変えられませんでした（ログを確認してください）"
        End Try
    End Sub

    ' ---- ズーム（02 §7.4・03 §5.2。M2-45） ----

    ''' <summary>本文の表示の倍率（1.0 が 100%。最後に閉じたビューワのものを設定に覚え、次に開くときに戻す。M2-51）。</summary>
    Private _zoom As Double = ZoomLevels.Normal

    Private Sub ZoomIn()
        ZoomBy(True)
    End Sub

    Private Sub ZoomOut()
        ZoomBy(False)
    End Sub

    ''' <summary>本文の倍率を 1 段階上げる（zoomIn が False なら下げる。Ctrl + ホイール・Ctrl+±）。</summary>
    Private Sub ZoomBy(zoomIn As Boolean)
        SetZoom(ZoomLevels.Step(_zoom, zoomIn))
    End Sub

    ''' <summary>Ctrl + ホイール（ページから）。WebView2 のイベントの中では WebView2 の設定を変えず、後に回す（04 §14）。</summary>
    Private Sub ZoomLater(zoomIn As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() ZoomBy(zoomIn)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>100% に戻す（Ctrl+0）。</summary>
    Private Sub ResetZoom()
        SetZoom(ZoomLevels.Normal)
    End Sub

    ''' <summary>
    ''' 本文の倍率を変える（WebView2 の ZoomFactor。ページの文字・画像・図をまとめて拡大する。WebView2 自身の拡大〔Ctrl + ホイール・Ctrl+±〕は止めてあるので、
    ''' ホストが決める。M2-04）。100% でなければ、ステータスバーに倍率を出す。
    ''' </summary>
    Private Sub SetZoom(value As Double)
        If IsDisposed Then Return
        _zoom = ZoomLevels.Clamp(value)
        ViewerView.ZoomFactor = _zoom
        SetStatusLabel(ZoomLabel, If(ZoomLevels.IsNormal(_zoom), "", "倍率 " & ZoomLevels.Describe(_zoom)))
    End Sub

    ''' <summary>今の文書を読み直して描き直す（F5。見えている位置を保つ。M2-39b）。</summary>
    Private Sub ReloadDocument()
        Dim path As String = _history.Current
        If IsDisposed OrElse path Is Nothing OrElse Not _viewerReady Then Return
        LoadDocument(path, keepScroll:=True)
    End Sub

    ''' <summary>設定ウィンドウを開く（Ctrl+,。エクスプローラと同じ。関連付けからビューワだけを開いたときも、設定にたどり着けるように。03 §5.2）。</summary>
    Private Sub OpenSettings()
        Dim host As HostForm = My.Application.Host
        If host IsNot Nothing Then host.OpenSettingsWindow()
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Dim action As MethodInvoker = WindowKeyAction(keyData)
        If action IsNot Nothing Then
            action()
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    ''' <summary>
    ''' 本文の WebView2 にフォーカスがあるときのキー（04 §7、M2-04）。WinForms の WebView2 は、アクセラレータキーを KeyDown として回してくる（フォームの
    ''' ProcessCmdKey には来ない）。ウィンドウのどこでも効くキーだけを受け取り、処理は後に回す（AcceleratorKeyPressed の中では、プロセスをまたぐ COM の
    ''' 呼び出しが失敗するため）。
    ''' </summary>
    Private Sub ViewerView_KeyDown(sender As Object, e As KeyEventArgs) Handles ViewerView.KeyDown
        Dim action As MethodInvoker = WindowKeyAction(e.KeyData)
        If action Is Nothing Then Return
        e.Handled = True
        BeginInvoke(action)
    End Sub

    ''' <summary>守りが横取りした遷移・新しいウィンドウ（ページのスクリプトが横取りしなかったもの）。本文のリンクと同じ規則で開く。</summary>
    Private Sub OnLinkRequested(uri As String)
        FollowLinkLater(uri, newWindow:=False)
    End Sub

    ''' <summary>本文のリンクを、後で開く（WebView2 のイベントの中では、ダイアログ・シェルを始めない）。</summary>
    Private Sub FollowLinkLater(href As String, newWindow As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() FollowLink(href, newWindow)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' 本文のリンクを開く（04 §7.1、02 §7.3。M2-39・M2-40）。http(s)・mailto は既定のアプリで開く。開かない種類のリンクは、開かなかったことをステータスバーに
    ''' 出す。Markdown はこのビューワで開いて履歴に積む（newWindow なら新しいビューワで。# の後は、その見出しへ。10MB を超えるものは確かめる）。
    ''' フォルダ・その他のファイルは、最後にアクティブだったエクスプローラウィンドウを、その場所へ移す（その他のファイルは選ぶ。newWindow なら新しい
    ''' ウィンドウで開く）。表示中の文書と別の共有を指すものは、開く前に確かめる。フォルダかどうかの確かめは、場所ごとの関所を通して UI スレッドの外で行う。
    ''' </summary>
    Private Async Sub FollowLink(href As String, newWindow As Boolean)
        Try
            If IsDisposed Then Return
            Dim target As LinkTarget = ContentPolicy.ClassifyLink(href, If(_files Is Nothing, Nothing, _files.DocumentPath))
            Select Case target.Kind
                Case LinkKind.Anchor
                    Return
                Case LinkKind.Ignored
                    AppServices.Log.Write(LogLevel.Info, "ビューワのリンクを開かなかった（" & target.Reason & "）: " & ShortenLink(href))
                    MessageLabel.Text = "このリンクは開きません（安全のため、開かない種類のリンクです）"
                    Return
                Case LinkKind.External
                    Await ShellLauncher.OpenUrlAsync(target.Uri, Handle)
                    Return
            End Select
            ' フォルダへのリンク（sub/）の末尾の区切りは除く（履歴・利用の記録で、同じ場所を別の表記にしない）
            Dim path As String = If(FolderPath.Normalize(target.Path), target.Path)
            If target.RequiresConfirmation Then
                Dim answer As DialogResult = MessageBox.Show(Me, "表示中の文書と別の共有にある場所を開きます。" & vbCrLf & vbCrLf & path & vbCrLf & vbCrLf & "開きますか？",
                                                             "リンクを開く", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                If answer <> DialogResult.Yes OrElse IsDisposed Then Return
            End If
            Dim reader As New FileAttributesReader()
            Dim result As GateResult(Of FileEntry) = Await AppServices.PreviewReads.RunAsync(path, Function() reader.GetEntry(path))
            If IsDisposed Then Return
            If result.Outcome <> GateOutcome.Completed Then
                MessageLabel.Text = "リンク先を確かめられませんでした（ネットワークの場所が応答しません）: " & path
                Return
            End If
            Dim host As HostForm = My.Application.Host
            If host Is Nothing Then Return
            Select Case ContentPolicy.DecideLocalLink(path, result.Value.IsDirectory, AppServices.Settings.General.MarkdownExtensions)
                Case LocalLinkAction.OpenMarkdown
                    If Not HostForm.ConfirmLargeDocument(Me, path, result.Value.Size) OrElse IsDisposed Then Return
                    If newWindow Then
                        host.OpenViewer(path, newWindow:=True, fragment:=target.Fragment)
                    Else
                        OpenDocument(path, target.Fragment)
                    End If
                    AppServices.RecordUsage(path, False)
                Case LocalLinkAction.OpenFolder
                    host.ShowInExplorer(path, Nothing, newWindow)
                Case Else
                    host.ShowInExplorer(FolderPath.GetParent(path), FolderPath.GetName(path), newWindow)
            End Select
        Catch ex As Win32Exception
            ' 既定のアプリがない・開けない
            AppServices.Log.Write(LogLevel.Warning, "ビューワのリンクを既定のアプリで開けなかった: " & ShortenLink(href), ex)
            If Not IsDisposed Then MessageLabel.Text = "リンクを開けませんでした（" & ex.Message & "）"
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' リンク先がない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "ビューワのリンク先を開けなかった: " & ShortenLink(href) & "（" & ex.GetType().Name & "）")
            If Not IsDisposed Then MessageLabel.Text = "リンク先を開けませんでした。" & DocumentReader.FailureText(ex, Nothing)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワのリンクを開けなかった: " & ShortenLink(href), ex)
            If Not IsDisposed Then MessageLabel.Text = "リンクを開けませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>記録に書くリンク（長いものは切る）。</summary>
    Private Shared Function ShortenLink(href As String) As String
        If href Is Nothing Then Return "(なし)"
        Return If(href.Length > 300, href.Substring(0, 300) & "…", href)
    End Function

    ' ---- ファイルパネル（02 §7.2。M2-43） ----

    ''' <summary>ファイルパネルの節に付ける情報。</summary>
    Private NotInheritable Class PanelNode
        Public Sub New(path As String, kind As PanelNodeKind)
            Me.Path = path
            Me.Kind = kind
        End Sub
        Public ReadOnly Property Path As String
        Public ReadOnly Property Kind As PanelNodeKind
        ''' <summary>ファイルの大きさ（バイト。開く前の大きさの確かめに使う。M3-00e）。</summary>
        Public Property Size As Long
        ''' <summary>中身を読み込んだ・読み込んでいる（フォルダ）。</summary>
        Public Property Loaded As Boolean
        Public Property Loading As Boolean
    End Class

    Private Enum PanelNodeKind
        ''' <summary>上のフォルダへ（押すと、パネルをそのフォルダで出し直す）。</summary>
        Up
        Folder
        File
        ''' <summary>読み込み中・読めなかったことを出す行。</summary>
        Placeholder
    End Enum

    ''' <summary>ファイルの列挙（フォルダの中身。場所ごとの関所を通して呼ぶ）。</summary>
    Private ReadOnly _enumerator As IDirectoryEnumerator = New Win32DirectoryEnumerator()

    ''' <summary>ファイルパネルが出しているフォルダ（いちばん上の節）。</summary>
    Private _panelFolder As String

    ''' <summary>ファイルパネルを出し直した回数（古い読み込みの結果は出さない）。</summary>
    Private _panelVersion As Integer

    ''' <summary>索引の読み込みを待っているか（読み込み終えたら、サブフォルダを絞り直す）。</summary>
    Private _panelWaitingForIndex As Boolean

    ''' <summary>
    ''' 文書を出した後に、ファイルパネルをその文書のフォルダに合わせる（本文の表示を待たせないように、本文を出した後に読む。同じフォルダなら、今の文書を
    ''' 選ぶだけ）。
    ''' </summary>
    Private Sub ShowFilePanelFor(documentPath As String)
        Dim folder As String = FolderPath.GetParent(documentPath)
        If folder Is Nothing Then Return
        If String.Equals(folder, _panelFolder, StringComparison.OrdinalIgnoreCase) Then
            SelectPanelDocument()
            Return
        End If
        ShowFilePanelFolder(folder)
    End Sub

    ''' <summary>ファイルパネルを folder で出し直す（いちばん上に「上のフォルダ」、その下に folder の節を開いて出す）。</summary>
    Private Sub ShowFilePanelFolder(folder As String)
        _panelFolder = folder
        _panelVersion += 1
        FileTree.BeginUpdate()
        Try
            FileTree.Nodes.Clear()
            Dim parent As String = FolderPath.GetParent(folder)
            If parent IsNot Nothing Then
                FileTree.Nodes.Add(New TreeNode("..（上のフォルダ）") With {.Tag = New PanelNode(parent, PanelNodeKind.Up), .ToolTipText = parent})
            End If
            Dim root As TreeNode = NewFolderNode(folder, If(FolderPath.GetName(folder), folder))
            FileTree.Nodes.Add(root)
            root.Expand()
        Finally
            FileTree.EndUpdate()
        End Try
    End Sub

    ''' <summary>フォルダの節（中身は開いたときに読む。それまでは「読み込み中…」の行を置いて、開けるようにする）。</summary>
    Private Shared Function NewFolderNode(path As String, text As String) As TreeNode
        Dim node As New TreeNode(text) With {.Tag = New PanelNode(path, PanelNodeKind.Folder), .ToolTipText = path}
        node.Nodes.Add(NewPlaceholder("読み込み中…"))
        Return node
    End Function

    Private Shared Function NewPlaceholder(text As String) As TreeNode
        Return New TreeNode(text) With {.Tag = New PanelNode(Nothing, PanelNodeKind.Placeholder), .ForeColor = SystemColors.GrayText}
    End Function

    Private Sub FileTree_BeforeExpand(sender As Object, e As TreeViewCancelEventArgs) Handles FileTree.BeforeExpand
        Dim info As PanelNode = TryCast(e.Node.Tag, PanelNode)
        If info IsNot Nothing AndAlso info.Kind = PanelNodeKind.Folder AndAlso Not info.Loaded Then LoadPanelFolder(e.Node)
    End Sub

    ''' <summary>
    ''' フォルダの節の中身を読む（02 §7.2。場所ごとの関所を通して、UI スレッドの外で）。サブフォルダは、索引を読み込み済みで、フォルダが索引の対象のときだけ、
    ''' 配下に Markdown があるものに絞る（それ以外はすべて出す）。Markdown のファイルを出す。読めなかったときは、その旨の行を出す（もう一度開くと読み直す）。
    ''' </summary>
    Private Async Sub LoadPanelFolder(node As TreeNode)
        Dim info As PanelNode = DirectCast(node.Tag, PanelNode)
        If info.Loading Then Return
        info.Loading = True
        Dim version As Integer = _panelVersion
        Dim folder As String = info.Path
        Try
            Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
            Dim enumerator As IDirectoryEnumerator = _enumerator
            Dim result As GateResult(Of FolderContents) =
                Await AppServices.PreviewReads.RunAsync(folder, Function() FolderContents.Load(enumerator, folder, showHidden, Threading.CancellationToken.None))
            If IsDisposed OrElse version <> _panelVersion Then Return
            If result.Outcome <> GateOutcome.Completed Then
                ShowPanelPlaceholder(node, "（この場所が応答しません）")
                Return
            End If
            Dim extensions As List(Of String) = AppServices.Settings.General.MarkdownExtensions
            ' 索引を読み込む前なら、読み込み終えたときに絞り直す
            Dim service As IndexService = AppServices.Index
            If service IsNot Nothing AndAlso service.Store Is Nothing Then _panelWaitingForIndex = True
            Dim filter As HashSet(Of String) = Await Task.Run(Function() MarkdownFoldersFor(folder, extensions))
            If IsDisposed OrElse version <> _panelVersion Then Return
            Dim items As List(Of FilePanelItem) = FilePanelListing.Build(result.Value.Entries, extensions, filter)
            FileTree.BeginUpdate()
            Try
                node.Nodes.Clear()
                For Each item As FilePanelItem In items
                    Dim path As String = IO.Path.Combine(folder, item.Name)
                    If item.IsFolder Then
                        node.Nodes.Add(NewFolderNode(path, item.Name))
                    Else
                        node.Nodes.Add(New TreeNode(item.Name) With {.Tag = New PanelNode(path, PanelNodeKind.File) With {.Size = item.Size}, .ToolTipText = path})
                    End If
                Next
                If items.Count = 0 Then node.Nodes.Add(NewPlaceholder("（Markdown はありません）"))
            Finally
                FileTree.EndUpdate()
            End Try
            info.Loaded = True
            SelectPanelDocument()
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "ビューワのファイルパネルで読めなかった: " & folder & "（" & ex.GetType().Name & "）")
            If Not IsDisposed AndAlso version = _panelVersion Then ShowPanelPlaceholder(node, "（開けません）")
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワのファイルパネルを出せなかった: " & folder, ex)
            If Not IsDisposed AndAlso version = _panelVersion Then ShowPanelPlaceholder(node, "（開けません）")
        Finally
            info.Loading = False
        End Try
    End Sub

    ''' <summary>読めなかったことを出す（まだ読み込んでいないことにして、もう一度開くと読み直す）。</summary>
    Private Sub ShowPanelPlaceholder(node As TreeNode, text As String)
        node.Nodes.Clear()
        node.Nodes.Add(NewPlaceholder(text))
    End Sub

    ''' <summary>
    ''' 索引で絞り込めるなら、folder の直下のフォルダのうち、配下に Markdown があるものの名前。絞り込めない（索引を読み込む前・索引の対象外・まだ索引にない）
    ''' なら Nothing（すべてのサブフォルダを出す）。UI スレッドの外で呼ぶ（索引の読み取りのロックを取る）。
    ''' </summary>
    Private Shared Function MarkdownFoldersFor(folder As String, extensions As IEnumerable(Of String)) As HashSet(Of String)
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        If store Is Nothing Then Return Nothing
        Try
            Return store.Read(
                Function(index As NameIndex)
                    If service.GetScopeCoverage(index, folder) <> ScopeCoverage.Indexed Then Return Nothing
                    Dim row As Integer = index.FindPath(folder)
                    If row < 0 Then Return Nothing
                    Return index.ChildFoldersContaining(row, extensions)
                End Function)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 索引が壊れている・終了中（絞らずに、すべて出す）
            Return Nothing
        End Try
    End Function

    ''' <summary>索引を読み込み終えた（索引の作業のスレッドから）。待っていたなら、ファイルパネルを出し直して、サブフォルダを絞る。</summary>
    Private Sub IndexService_Loaded(sender As Object, e As EventArgs)
        If Not _panelWaitingForIndex Then Return
        PostToUi(
            Sub()
                If IsDisposed OrElse Not _panelWaitingForIndex OrElse _panelFolder Is Nothing Then Return
                _panelWaitingForIndex = False
                ShowFilePanelFolder(_panelFolder)
            End Sub)
    End Sub

    ''' <summary>ファイルパネルで、今の文書の節を選ぶ（読み込んだ節の中にあれば）。</summary>
    Private Sub SelectPanelDocument()
        Dim path As String = _history.Current
        If path Is Nothing Then Return
        Dim node As TreeNode = FindPanelNode(FileTree.Nodes, path)
        If node IsNot Nothing AndAlso FileTree.SelectedNode IsNot node Then FileTree.SelectedNode = node
    End Sub

    Private Shared Function FindPanelNode(nodes As TreeNodeCollection, path As String) As TreeNode
        For Each node As TreeNode In nodes
            Dim info As PanelNode = TryCast(node.Tag, PanelNode)
            If info Is Nothing Then Continue For
            If info.Kind = PanelNodeKind.File AndAlso String.Equals(info.Path, path, StringComparison.OrdinalIgnoreCase) Then Return node
            If info.Kind = PanelNodeKind.Folder AndAlso info.Loaded Then
                Dim found As TreeNode = FindPanelNode(node.Nodes, path)
                If found IsNot Nothing Then Return found
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>ファイルパネルの節をクリックした（＋・－の所は除く）。Markdown はこのビューワで開き、「上のフォルダ」はパネルをそのフォルダで出し直す。</summary>
    Private Sub FileTree_NodeMouseClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles FileTree.NodeMouseClick
        If e.Button <> MouseButtons.Left Then Return
        If FileTree.HitTest(e.Location).Location = TreeViewHitTestLocations.PlusMinus Then Return
        ActivatePanelNode(e.Node)
    End Sub

    Private Sub FileTree_KeyDown(sender As Object, e As KeyEventArgs) Handles FileTree.KeyDown
        If e.KeyCode <> Keys.Enter OrElse FileTree.SelectedNode Is Nothing Then Return
        e.Handled = True
        e.SuppressKeyPress = True
        ActivatePanelNode(FileTree.SelectedNode)
    End Sub

    ''' <summary>
    ''' ファイルパネルの中クリック（TreeView の NodeMouseClick は左・右のクリックでしか起きないので、ボタンを離したときに、その位置の節を見る。M2-50）。
    ''' </summary>
    Private Sub FileTree_MouseUp(sender As Object, e As MouseEventArgs) Handles FileTree.MouseUp
        If e.Button <> MouseButtons.Middle Then Return
        OpenPanelNodeInNewWindow(FileTree.GetNodeAt(e.Location))
    End Sub

    ''' <summary>ファイルパネルの Markdown の中クリックで、新しいビューワで開く（02 §7.3。M2-50）。フォルダ・上のフォルダには何もしない。</summary>
    Private Sub OpenPanelNodeInNewWindow(node As TreeNode)
        Dim info As PanelNode = If(node Is Nothing, Nothing, TryCast(node.Tag, PanelNode))
        If info Is Nothing OrElse info.Kind <> PanelNodeKind.File Then Return
        Dim host As HostForm = My.Application.Host
        If host Is Nothing Then Return
        ' 大きい文書（10MB を超える）は、開く前に確かめる（02 §6.1。ほかの開き方と同じ。M3-00e）
        If Not HostForm.ConfirmLargeDocument(Me, info.Path, info.Size) OrElse IsDisposed Then Return
        host.OpenViewer(info.Path, newWindow:=True)
        AppServices.RecordUsage(info.Path, False)
    End Sub

    Private Sub ActivatePanelNode(node As TreeNode)
        Dim info As PanelNode = If(node Is Nothing, Nothing, TryCast(node.Tag, PanelNode))
        If info Is Nothing Then Return
        Select Case info.Kind
            Case PanelNodeKind.File
                If String.Equals(info.Path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
                ' 大きい文書（10MB を超える）は、開く前に確かめる（02 §6.1。ほかの開き方と同じ。M3-00e）。開かなかったら、パネルの選択を表示中の文書に戻す
                If Not HostForm.ConfirmLargeDocument(Me, info.Path, info.Size) Then
                    If Not IsDisposed Then SelectPanelDocument()
                    Return
                End If
                If IsDisposed Then Return
                OpenDocument(info.Path)
                AppServices.RecordUsage(info.Path, False)
            Case PanelNodeKind.Up
                ShowFilePanelFolder(info.Path)
        End Select
    End Sub

    ' ---- 自動リロード（02 §7.4、04 §4.4。M2-44） ----

    ''' <summary>表示中の文書のフォルダの監視（張っていなければ Nothing）。</summary>
    Private _reloadWatcher As IO.FileSystemWatcher

    ''' <summary>監視しているフォルダ（張っている途中・張れなかったときも、張ろうとしたフォルダ）。</summary>
    Private _watchedFolder As String

    ''' <summary>自動リロードする文書（UI スレッドで書き、監視のスレッドが知らせを絞るのに読む。Volatile で読み書きする）。</summary>
    Private _watchedDocument As String

    ''' <summary>監視を張り直した回数（張っている間に文書を替えた・やめた・閉じたら、張り終えた監視を捨てる）。</summary>
    Private _watchVersion As Integer

    ''' <summary>知らせのまとめ（最後の知らせから 200ms 待つ）。</summary>
    Private ReadOnly _reloadDebounce As New ReloadDebounce()

    ''' <summary>読めなかったのでやり直した回数（知らせをまとめて読み始めるたびに 0 に戻す）。</summary>
    Private _reloadRetries As Integer

    ''' <summary>ステータスバーに出している自動リロードの知らせ（削除された・表示できなかった。読み込めたら消す。出していなければ Nothing）。</summary>
    Private _reloadNotice As String

    ''' <summary>利用者が始めた読み込み（開く・F5）の版（読み込み中でなければ 0。その間は自動リロードを待たせる）。</summary>
    Private _userLoadVersion As Integer

    ''' <summary>
    ''' 表示した文書の自動リロードを始める（02 §7.4）。文書のフォルダを監視する（監視を始めるときはフォルダを開くので、UI スレッドの外で張る）。同じフォルダを
    ''' 監視していれば、監視はそのままで文書だけを替える。張れなかった場所（NAS・長いパスなど）では、ステータスバーを「自動リロード: 無効（監視できません）」にする。
    ''' </summary>
    Private Async Sub WatchDocument(path As String)
        If String.Equals(path, _watchedDocument, StringComparison.OrdinalIgnoreCase) Then Return
        Dim folder As String = FolderPath.GetParent(path)
        If folder Is Nothing Then
            StopWatchingDocument()
            Return
        End If
        If _reloadWatcher IsNot Nothing AndAlso String.Equals(folder, _watchedFolder, StringComparison.OrdinalIgnoreCase) Then
            SetWatchedDocument(path)
            Return
        End If
        StopWatchingDocument()
        ' 読み込みが返っていない（止まった）場所では張らない（フォルダを開く処理は取り消せないので、塞がれるスレッドを積み上げない。M3-00a）。見ている文書も
        ' 覚えないので、同じ文書でも、次に出したとき（F5 など）に張り直す
        If AppServices.PreviewReads.IsStalled(folder) Then
            AppServices.Log.Write(LogLevel.Info, "ビューワの自動リロード: 場所が応答しないので、監視を張らない: " & folder)
            SetStatusLabel(AutoReloadLabel, "自動リロード: 無効（場所が応答しません）")
            Return
        End If
        SetWatchedDocument(path)
        _watchedFolder = folder
        Dim version As Integer = _watchVersion
        Dim watcher As IO.FileSystemWatcher
        Try
            watcher = Await Task.Run(Function() CreateReloadWatcher(folder))
        Catch ex As Exception
            ' 想定内（長すぎるパス・切断・アクセス拒否・監視に対応しないファイルシステム）は Warning、それ以外は Error。どちらでも表示は続ける
            Dim expected As Boolean = LocationChecker.IsExpected(ex) OrElse TypeOf ex Is PlatformNotSupportedException
            AppServices.Log.Write(If(expected, LogLevel.Warning, LogLevel.Error), "ビューワの自動リロードで、フォルダを監視できない: " & folder, ex)
            If Not IsDisposed AndAlso version = _watchVersion Then SetStatusLabel(AutoReloadLabel, "自動リロード: 無効（監視できません）")
            Return
        End Try
        If IsDisposed OrElse version <> _watchVersion Then
            watcher.Dispose()
            Return
        End If
        _reloadWatcher = watcher
        SetStatusLabel(AutoReloadLabel, "自動リロード: 有効")
    End Sub

    ''' <summary>
    ''' 監視を作って有効にする（フォルダを開く。UI スレッドから呼ばない）。直下だけを、名前・大きさ・更新日時の変化で見る（属性は見ない。クラウドのみ⇔ローカルの
    ''' 切り替わりでは読み直さない）。イベントはスレッドプールで起きる。
    ''' </summary>
    Private Function CreateReloadWatcher(folder As String) As IO.FileSystemWatcher
        Dim watcher As New IO.FileSystemWatcher(folder) With {
            .IncludeSubdirectories = False,
            .NotifyFilter = IO.NotifyFilters.FileName Or IO.NotifyFilters.LastWrite Or IO.NotifyFilters.Size,
            .InternalBufferSize = 64 * 1024}
        Try
            AddHandler watcher.Created, AddressOf ReloadWatcher_Changed
            AddHandler watcher.Deleted, AddressOf ReloadWatcher_Changed
            AddHandler watcher.Changed, AddressOf ReloadWatcher_Changed
            AddHandler watcher.Renamed, AddressOf ReloadWatcher_Changed
            AddHandler watcher.Error, AddressOf ReloadWatcher_Error
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch
            watcher.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>自動リロードをやめる（監視を外し、待っている知らせを捨てる）。ステータスバーの状態も消す。</summary>
    Private Sub StopWatchingDocument()
        _watchVersion += 1
        If _reloadWatcher IsNot Nothing Then
            _reloadWatcher.Dispose()
            _reloadWatcher = Nothing
        End If
        _watchedFolder = Nothing
        SetWatchedDocument(Nothing)
        SetStatusLabel(AutoReloadLabel, "")
    End Sub

    ''' <summary>自動リロードする文書を替える（前の文書の待っている知らせは捨てる）。</summary>
    Private Sub SetWatchedDocument(path As String)
        Threading.Volatile.Write(_watchedDocument, path)
        _reloadDebounce.Clear()
        ReloadTimer.Stop()
    End Sub

    ''' <summary>フォルダの変更を受けた（スレッドプール）。文書に関わるものだけを、UI スレッドでまとめる。</summary>
    Private Sub ReloadWatcher_Changed(sender As Object, e As IO.FileSystemEventArgs)
        Dim renamed As IO.RenamedEventArgs = TryCast(e, IO.RenamedEventArgs)
        If Not AutoReload.Touches(Threading.Volatile.Read(_watchedDocument), e.FullPath, If(renamed Is Nothing, Nothing, renamed.OldFullPath)) Then Return
        PostToUi(Sub() ScheduleAutoReload(sender))
    End Sub

    ''' <summary>監視が続けられなくなった（取りこぼした・切断・フォルダが消えた。スレッドプール）。監視を張り直し、文書を読み直す（取りこぼした保存・削除を拾う）。</summary>
    Private Sub ReloadWatcher_Error(sender As Object, e As IO.ErrorEventArgs)
        Dim watcher As IO.FileSystemWatcher = TryCast(sender, IO.FileSystemWatcher)
        AppServices.Log.Write(LogLevel.Warning, "ビューワの自動リロードの監視でエラー: " & If(watcher Is Nothing, "", watcher.Path), e.GetException())
        PostToUi(
            Sub()
                ' 張り終える前（監視を作ってから、UI スレッドで受け取るまで）に起きたエラーは、張ろうとしているフォルダで見分ける
                Dim current As Boolean = sender Is _reloadWatcher OrElse
                    (_reloadWatcher Is Nothing AndAlso watcher IsNot Nothing AndAlso String.Equals(watcher.Path, _watchedFolder, StringComparison.OrdinalIgnoreCase))
                If IsDisposed OrElse Not current Then Return
                Dim path As String = _watchedDocument
                StopWatchingDocument()
                If path Is Nothing Then Return
                WatchDocument(path)
                ScheduleAutoReload(Nothing)
            End Sub)
    End Sub

    ''' <summary>
    ''' 読み直しを予約する（最後の知らせから 200ms 後。知らせが続いても、最初の知らせから 2 秒で読む。<see cref="ReloadDebounce"/>）。古い監視からの知らせは捨てる。
    ''' </summary>
    Private Sub ScheduleAutoReload(sender As Object)
        If IsDisposed OrElse (sender IsNot Nothing AndAlso sender IsNot _reloadWatcher) Then Return
        Dim now As Long = NowMilliseconds()
        _reloadDebounce.Notify(now)
        ReloadTimer.Stop()
        ReloadTimer.Interval = Math.Max(1, _reloadDebounce.DelayUntilDue(now))
        ReloadTimer.Start()
    End Sub

    Private Sub ReloadTimer_Tick(sender As Object, e As EventArgs) Handles ReloadTimer.Tick
        ReloadTimer.Stop()
        Dim wait As Integer = _reloadDebounce.DelayUntilDue(NowMilliseconds())
        If wait < 0 Then Return
        If wait > 0 Then
            ReloadTimer.Interval = wait
            ReloadTimer.Start()
            Return
        End If
        ' 利用者の読み込みの間は、終わるまで待つ（その読み込みが新しい内容を読む。終わった後に、もう一度確かめる）
        If _userLoadVersion <> 0 Then
            ReloadTimer.Interval = AutoReload.QuietMilliseconds
            ReloadTimer.Start()
            Return
        End If
        _reloadDebounce.Clear()
        _reloadRetries = 0
        Dim path As String = _history.Current
        If IsDisposed OrElse path Is Nothing OrElse Not _viewerReady OrElse Not String.Equals(path, _watchedDocument, StringComparison.OrdinalIgnoreCase) Then Return
        LoadDocument(path, keepScroll:=True, reloading:=True)
    End Sub

    ''' <summary>
    ''' 自動リロードで読めなかった（共有違反・書いている途中）。間を置いて、<see cref="AutoReload.RetryCount"/> 回までやり直す。だめなら前の表示を残す（知らせは出さない）。
    ''' 待つ間に別の読み込みが始まったら（新しい知らせ・利用者の操作）、やり直さない。
    ''' </summary>
    Private Async Sub RetryAutoReload(version As Integer, path As String)
        If _reloadRetries >= AutoReload.RetryCount Then
            AppServices.Log.Write(LogLevel.Info, "ビューワの自動リロードで、やり直しても読めなかったので、前の表示を残す: " & path)
            Return
        End If
        _reloadRetries += 1
        Await Task.Delay(AutoReload.RetryDelayMilliseconds)
        If IsDisposed OrElse version <> _loadVersion OrElse Not _viewerReady OrElse Not String.Equals(path, _watchedDocument, StringComparison.OrdinalIgnoreCase) Then Return
        LoadDocument(path, keepScroll:=True, reloading:=True)
    End Sub

    ''' <summary>自動リロードの知らせを、ステータスバーに出す（読み込めたら消す）。</summary>
    Private Sub ShowReloadNotice(text As String)
        MessageLabel.Text = text
        _reloadNotice = text
    End Sub

    ''' <summary>自動リロードの知らせを消す（その後にほかの知らせ〔リンクなど〕を出していたら、そちらは残す）。</summary>
    Private Sub ClearReloadNotice()
        If _reloadNotice Is Nothing Then Return
        If MessageLabel.Text = _reloadNotice Then MessageLabel.Text = ""
        _reloadNotice = Nothing
    End Sub

    ''' <summary>単調に増える時計の値（ミリ秒）。</summary>
    Private Shared Function NowMilliseconds() As Long
        Return Stopwatch.GetTimestamp() \ (Stopwatch.Frequency \ 1000)
    End Function

    ''' <summary>ほかのスレッドから UI スレッドへ処理を渡す。ウィンドウが閉じていく途中なら捨てる。</summary>
    Private Sub PostToUi(action As Action)
        Try
            If IsHandleCreated AndAlso Not IsDisposed Then BeginInvoke(action)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ' ---- ウィンドウの状態の記憶（02 §7.1・03 §4。M2-51） ----

    ''' <summary>新しいビューワを、開いていたビューワからずらす量（96 DPI での値）。</summary>
    Private Const NewWindowOffset As Integer = 30

    ''' <summary>
    ''' 最後に閉じたビューワの状態（位置・大きさ・最大化、パネルの幅と表示、倍率）を戻す（M2-51）。ほかのビューワを開いていれば、その大きさと最大化を
    ''' 引き継いで少しずらす。保存した位置が今の画面に見えないときは、OS の既定の位置のままにする（エクスプローラと同じ。M1-25）。
    ''' </summary>
    Private Sub RestoreWindowState()
        Dim settings As ViewerSettings = AppServices.Settings.Viewer
        If settings.FilePanelWidth > 0 Then _logicalFilePanelWidth = settings.FilePanelWidth
        If settings.TocWidth > 0 Then _logicalTocWidth = settings.TocWidth
        MainSplit.Panel1Collapsed = Not settings.ShowFilePanel
        ContentSplit.Panel2Collapsed = Not settings.ShowToc
        SetZoom(settings.Zoom)
        Dim placement As WindowPlacement = Nothing
        If PlacementSource IsNot Nothing AndAlso Not PlacementSource.IsDisposed Then
            Dim offset As Integer = LogicalToDeviceUnits(NewWindowOffset)
            Dim source As Rectangle = If(PlacementSource.WindowState = FormWindowState.Normal, PlacementSource.Bounds, PlacementSource.RestoreBounds)
            source.Offset(offset, offset)
            placement = WindowPlacement.FromRectangle(source, PlacementSource.WindowState = FormWindowState.Maximized)
        ElseIf settings.Window IsNot Nothing Then
            placement = settings.Window
        End If
        ' 開いていたビューワは、この後は使わない（閉じた後まで参照を持ち続けない）
        PlacementSource = Nothing
        If placement Is Nothing OrElse Not placement.IsUsable(Screen.AllScreens.Select(Function(screen) screen.WorkingArea)) Then Return
        ' 大きさを変えると分割の位置が動くが、まだ DPI に合わせる前なので、利用者が変えた幅として覚えない
        _applyingDpiLayout = True
        Try
            StartPosition = FormStartPosition.Manual
            Bounds = placement.ToRectangle()
            If placement.Maximized Then WindowState = FormWindowState.Maximized
        Finally
            _applyingDpiLayout = False
        End Try
    End Sub

    ''' <summary>
    ''' 閉じるときに、ウィンドウの状態を設定に覚える（最後に閉じたビューワのものが残る。保存はホストが終了時に行う）。集中モードのまま閉じたら、入る前のパネルの
    ''' 表示を覚える（07 §1 #155）。
    ''' </summary>
    Private Sub SaveWindowState()
        Dim settings As ViewerSettings = AppServices.Settings.Viewer
        Dim normalBounds As Rectangle = If(WindowState = FormWindowState.Normal, Bounds, RestoreBounds)
        settings.Window = WindowPlacement.FromRectangle(normalBounds, WindowState = FormWindowState.Maximized)
        settings.FilePanelWidth = _logicalFilePanelWidth
        settings.TocWidth = _logicalTocWidth
        settings.ShowFilePanel = If(_focusMode, _filePanelBeforeFocus, Not MainSplit.Panel1Collapsed)
        settings.ShowToc = If(_focusMode, _tocPanelBeforeFocus, Not ContentSplit.Panel2Collapsed)
        settings.Zoom = _zoom
    End Sub

    Private Sub ViewerForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        SaveWindowState()
        DiscardPrefetch(_prefetch)
        _prefetch = Nothing
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then RemoveHandler service.Loaded, AddressOf IndexService_Loaded
        StopWatchingDocument()
    End Sub

    ''' <summary>DPI が変わった（拡大率の違うモニターへ移った）。WinForms がフォームを拡大した後で、分割の位置を合わせる。</summary>
    Private Sub ViewerForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        If Not _layoutReady Then Return
        _applyingDpiLayout = True
        BeginInvoke(New MethodInvoker(AddressOf ApplyDpiLayout))
    End Sub

    ''' <summary>分割の位置を、今の DPI に合わせる。</summary>
    Private Sub ApplyDpiLayout()
        _applyingDpiLayout = True
        Try
            ' 隠しているパネルの分割は、出したときに合わせる（M2-48）
            If Not MainSplit.Panel1Collapsed Then SetSplitterDistance(MainSplit, ToDevice(_logicalFilePanelWidth))
            If Not ContentSplit.Panel2Collapsed Then SetSplitterDistance(ContentSplit, ContentSplit.Width - ContentSplit.SplitterWidth - ToDevice(_logicalTocWidth))
        Finally
            _applyingDpiLayout = False
        End Try
    End Sub

    ''' <summary>分割の位置を、両側の最小の幅に収めて設定する（収まらないほど狭ければ変えない）。</summary>
    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim maximum As Integer = split.Width - split.SplitterWidth - split.Panel2MinSize
        If maximum < split.Panel1MinSize Then Return
        split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(distance, maximum))
    End Sub

    Private Function ToDevice(logical As Integer) As Integer
        Return CInt(Math.Round(logical * DeviceDpi / 96.0))
    End Function

    Private Function ToLogical(device As Integer) As Integer
        Return CInt(Math.Round(device * 96.0 / DeviceDpi))
    End Function

    ' 利用者が分割の位置を変えたら、96 DPI での値として覚える（DPI が変わったときと、M2-51 で保存するときに使う）
    Private Sub MainSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles MainSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalFilePanelWidth = ToLogical(MainSplit.SplitterDistance)
    End Sub

    Private Sub ContentSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles ContentSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalTocWidth = ToLogical(ContentSplit.Panel2.Width)
    End Sub

End Class
