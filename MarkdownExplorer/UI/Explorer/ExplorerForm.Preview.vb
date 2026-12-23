Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのプレビュー領域（02 §6、04 §7・§8。M2-01 から）。表示の仕組み（出すものの種類の振り分け・選択後の待ち・中断）は M2-29、
' Markdown の表示は M2-19。ほかの種類の表示は M2-30〜M2-36。表示中のファイルの自動リロードは M2-44a、ズームは M2-45a。
Partial Class ExplorerForm

    ''' <summary>プレビューの WebView2 を用意し終えた（CoreWebView2 が使える）。</summary>
    Private _previewReady As Boolean

    ''' <summary>プレビューの WebView2 の設定と遷移の守り（M2-03）。</summary>
    Private _previewGuard As WebViewGuard

    ''' <summary>プレビューの Markdown が参照する画像（M2-07。クラウドのみの画像はダウンロードさせない）と、表示中のファイル自体（M2-07a）の配信。</summary>
    Private _previewFiles As LocalFileServer

    ''' <summary>プレビューのページとのやり取り（M2-19）。</summary>
    Private _previewPage As MarkdownPage

    ''' <summary>プレビューで外部の画像（https）を読み込む（読み込んだテンプレートの CSP とそろえる。05 §3 の Q8。M2-28）。</summary>
    Private _previewExternalImages As Boolean

    ''' <summary>プレビューに出している（読み込み中・待ち中を含む）もの（M2-29）。</summary>
    Private _previewTarget As PreviewTarget = PreviewTarget.None

    ''' <summary>
    ''' 実際に出したもの（待ちを抜けて、提供者へ渡したもの）。待つ間に元の項目へ戻したときに、読み直さないために使う。読めなかった知らせを出したときは
    ''' Nothing（出せていないので、また読む）。
    ''' </summary>
    Private _shownTarget As PreviewTarget = PreviewTarget.None

    ''' <summary>
    ''' 提供者へ渡した版と、出し終えた版（B-EX-01。M4-324）。渡しただけで出し終えていないものを、別の項目へ移ったときに「出している」と見なすと、
    ''' 戻したときに読み直されず、版が古い結果は捨てられて止まる。
    ''' </summary>
    Private ReadOnly _previewHandoff As New PreviewHandoff()

    ''' <summary>Markdown の変換の取り消し（選択が替わったら取り消す。B-MD-02 のプレビューの分。M4-324）。</summary>
    Private _previewConvertCancel As Threading.CancellationTokenSource

    ''' <summary>前の変換を取り消し、新しい変換の取り消しの印を返す。</summary>
    Private Function BeginPreviewConversion() As Threading.CancellationToken
        CancelPreviewConversion()
        Dim cancel As New Threading.CancellationTokenSource()
        _previewConvertCancel = cancel
        Return cancel.Token
    End Function

    Private Sub CancelPreviewConversion()
        Dim cancel As Threading.CancellationTokenSource = _previewConvertCancel
        _previewConvertCancel = Nothing
        ' 裏の変換が印を使い続けうるので、Dispose はしない（時計を持たないので放っておいてよい）
        If cancel IsNot Nothing Then cancel.Cancel()
    End Sub

    ''' <summary>version の版のプレビューを出し終えた（知らせ・ファイル情報・文書・画像を出した、前の表示を残すと決めた）。古い版なら何もしない。</summary>
    Private Sub MarkPreviewComplete(version As Integer)
        _previewHandoff.Complete(version, _previewVersion)
    End Sub

    ''' <summary>選択してから読み込むまでの待ち（02 §6.1。設定の値。既定 150ms。途中の項目は読み込まない。M2-29・M3-38）。</summary>
    Private ReadOnly _previewScheduler As New PreviewScheduler(AppServices.Settings.Preview.Delay)

    ''' <summary>
    ''' 今の文書を一時的な理由（時間切れ・ロック・アクセス拒否・切断など）で読めなかった。同じ項目を選んだままでも、次の選択の通知（一覧の読み直し・F5）で
    ''' 読み直す。
    ''' </summary>
    Private _previewRetry As Boolean

    ''' <summary>プレビューの読み込みの番号（選択が変わったら進める。古い読み込みの結果は出さない）。</summary>
    Private _previewVersion As Integer

    ''' <summary>プレビューの代わりに出す案内（Load で作る。M3-00f）。</summary>
    Private _previewGuide As WebViewGuide

    ''' <summary>プレビューの本文のリンクの振り分け（Load で作る。M3-00f）。</summary>
    Private _previewLinks As DocumentLinkRouter

    ''' <summary>プレビューの案内とリンクの振り分けを作る（Load で 1 回）。</summary>
    Private Sub CreatePreviewParts()
        _previewGuide = New WebViewGuide(PreviewGuidePanel, PreviewView, PreviewRuntimeLabel, PreviewRuntimeLink, PreviewFailedLabel, PreviewStoppedLabel,
                                         Sub(text) MessageLabel.PlainText = text)
        _previewLinks = New DocumentLinkRouter(Me, "プレビュー", Function() If(_previewFiles Is Nothing, Nothing, _previewFiles.DocumentPath),
                                               Sub(text) MessageLabel.PlainText = text, AddressOf OpenPreviewLink)
        CreatePreviewReloadWatcher()
    End Sub

    ''' <summary>
    ''' ウィンドウを出した後の最初のアイドルのときに、プレビューの WebView2 を用意する（起動 → 検索可能の時間〔01 §7.1〕に響かないように、
    ''' ウィンドウを出すのを待たせない。M2-01）。
    ''' </summary>
    Private Sub SchedulePreviewInitialization()
        If _previewInitializationScheduled Then Return
        _previewInitializationScheduled = True
        AddHandler Application.Idle, AddressOf InitializePreviewOnIdle
    End Sub

    ''' <summary>プレビューの WebView2 の用意を始めた（2 回目は始めない）。</summary>
    Private _previewInitializationScheduled As Boolean

    ''' <summary>プレビューペインを隠している（Alt+P。02 §6.1。M2-29a）。隠している間は読み込まず、監視もしない。</summary>
    Private _previewHidden As Boolean

    ''' <summary>ツールバーのプレビューペインのボタン（Alt+P と同じ。02 §6.1、03 §1.1。M4-32）。</summary>
    Private Sub PreviewButton_Click(sender As Object, e As EventArgs) Handles PreviewButton.Click
        TogglePreviewPane()
    End Sub

    ''' <summary>
    ''' プレビューペインの表示を切り替える（Alt+P・ツールバーのボタン。02 §6.1、03 §5.1。M2-29a・M4-32）。新しく開くウィンドウもこれに合わせるよう、設定にもすぐ書く（保存は終了時。
    ''' 閉じたときは、そのウィンドウの状態を書く）。
    ''' </summary>
    Private Sub TogglePreviewPane()
        SetPreviewHidden(Not _previewHidden)
        AppServices.Settings.Explorer.ShowPreview = Not _previewHidden
    End Sub

    Private Sub PreviewRightItem_Click(sender As Object, e As EventArgs) Handles PreviewRightItem.Click
        ChoosePreviewPosition(Core.Settings.PreviewPosition.Right)
    End Sub

    Private Sub PreviewBottomItem_Click(sender As Object, e As EventArgs) Handles PreviewBottomItem.Click
        ChoosePreviewPosition(Core.Settings.PreviewPosition.Bottom)
    End Sub

    ''' <summary>
    ''' ツールバーの ▾ でプレビューの位置を選んだ（02 §6.1。M4-83）。替わったら、設定（メモリ。保存は終了時など）に書いて、開いているエクスプローラウィンドウの
    ''' すべてに効かせ、設定ウィンドウのプレビューのページに知らせる。このウィンドウでプレビューを隠していれば、今と同じ位置でも出す（Alt+P と同じく、表示の
    ''' 状態を設定に書く。ほかのウィンドウの表示／非表示は変えない）。
    ''' </summary>
    Private Sub ChoosePreviewPosition(position As Core.Settings.PreviewPosition)
        Dim settings As Core.Settings.ExplorerSettings = AppServices.Settings.Explorer
        If settings.PreviewPosition <> position Then
            settings.PreviewPosition = position
            AppServices.Log.Write(LogLevel.Info, "プレビューの位置を替えた: " & position.ToString())
            For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
                Try
                    window.ApplyPreviewPosition()
                Catch ex As Exception
                    ' 想定外（記録して、ほかのウィンドウには効かせる。ウィンドウを開き直せば効く）
                    AppServices.Log.Write(LogLevel.Error, "プレビューの位置を、開いているウィンドウへ渡せなかった", ex)
                End Try
            Next
            AppServices.NotifyPreviewPositionChanged()
        End If
        If _previewHidden Then TogglePreviewPane()
    End Sub

    ''' <summary>ツールバーの [Pv] の絵と、▾ のメニューの印を、プレビューの位置に合わせる（03 §1.1。M4-83）。</summary>
    Private Sub ShowPreviewPositionInToolbar(bottom As Boolean)
        PreviewButton.Text = If(bottom, BottomPreviewGlyph, RightPreviewGlyph)
        PreviewRightItem.Checked = Not bottom
        PreviewBottomItem.Checked = bottom
    End Sub

    ''' <summary>[Pv] の絵（右に出しているとき ◨、下に出しているとき ⬓）。</summary>
    Private Const RightPreviewGlyph As String = ChrW(&H25E8)
    Private Const BottomPreviewGlyph As String = ChrW(&H2B13)

    ''' <summary>
    ''' プレビューペインを隠す・出す。隠すときは、読み込みと監視をやめて中身を消し（隠したまま古い表示や監視を持ち続けない）、プレビューにフォーカスがあれば
    ''' 一覧へ移す。出すときは、覚えている幅に戻し、選んでいる項目を出す（WebView2 をまだ用意していなければ、ここで用意を始める）。
    ''' </summary>
    Private Sub SetPreviewHidden(hidden As Boolean)
        If hidden = _previewHidden Then Return
        _previewHidden = hidden
        ' ツールバーのボタンは、表示している間は押した状態（Alt+P・起動時に隠して始めたときも合わせる。M4-32）
        PreviewButton.Checked = Not hidden
        If hidden Then
            Dim hadFocus As Boolean = ContentSplit.Panel2.ContainsFocus
            _previewScheduler.Cancel()
            _previewVersion += 1
            ' zip から取り出しているプレビューもやめる（M4-108）
            CancelArchivePreview()
            CancelPreviewConversion()
            ' 自動リロード（M2-44a）をやめる（表示中のファイルの知らせも受けない）
            _previewReload.StopWatching()
            _previewReload.SetDocument(Nothing)
            _previewStamp = Nothing
            _previewTarget = PreviewTarget.None
            _shownTarget = PreviewTarget.None
            _openableTarget = Nothing
            _downloadableTarget = Nothing
            _viewableTarget = Nothing
            ' OS のプレビューハンドラの表示も終える（M4-134）
            HideHandlerPreview()
            If _previewReady AndAlso _previewPage IsNot Nothing Then
                ' 出していたファイルの URL も取り消す（ShowPreviewTarget と同じ。M2-07a）
                _previewFiles.View.Revoke()
                _previewFiles.DocumentPath = Nothing
                _previewPage.Clear()
            End If
            ' 倍率の表示はプレビューのものなので、隠している間は出さない
            PreviewZoomLabel.Visible = False
            ' 折りたたむ途中の分割の位置の変化は、利用者が変えた幅として覚えない
            _applyingDpiLayout = True
            Try
                ContentSplit.Panel2Collapsed = True
            Finally
                _applyingDpiLayout = False
            End Try
            If hadFocus Then ActivePane.List.Focus()
            Return
        End If
        ' 隠している間に大きさが変わっても、覚えている大きさ（右なら幅、下なら高さ。M4-81）で出す（出す途中の分割の位置の変化も、利用者が変えた大きさとして
        ' 覚え直さない）
        _applyingDpiLayout = True
        Try
            ContentSplit.Panel2Collapsed = False
            SetPreviewSize()
        Finally
            _applyingDpiLayout = False
        End Try
        PreviewZoomLabel.Visible = Not ZoomLevels.IsNormal(_previewZoom)
        If _previewReady Then
            UpdatePreviewForSelection()
        ElseIf IsHandleCreated Then
            SchedulePreviewInitialization()
        End If
    End Sub

    ''' <summary>プレビューペインを一覧の下に出している（分割の向きが上下。02 §6.1。M4-81）。</summary>
    Private ReadOnly Property PreviewAtBottom As Boolean
        Get
            Return ContentSplit.Orientation = Orientation.Horizontal
        End Get
    End Property

    ''' <summary>プレビューの位置を替えられずに待っている（分割の領域が小さすぎる。最小化など。ContentSplit_SizeChanged で替える。M4-81）。</summary>
    Private _previewPositionPending As Boolean

    ''' <summary>
    ''' プレビューの位置の設定（すべてのウィンドウで共通。02 §6.1。M4-81）に、分割の向きを合わせる。起動時と、位置を替えたとき（設定のページ・ツールバー）に呼ぶ。
    ''' 向きを替えたら、その位置で覚えている大きさ（右なら幅、下なら高さ）に戻す。隠している間（M2-29a）も向きは替え、出すときにその位置で出す。
    ''' 替える途中の分割の位置の変化（Orientation を替えると SplitterDistance が設定し直される）は、利用者が変えた大きさとして覚えない。
    ''' 分割の領域が、両方の向きの最小の大きさに足りない（最小化など）ときは、足りる大きさになるまで待つ（足りないまま替えると、SplitterDistance が例外を出しうる）。
    ''' </summary>
    Friend Sub ApplyPreviewPosition()
        If IsDisposed Then Return
        Dim bottom As Boolean = AppServices.Settings.Explorer.PreviewPosition = Core.Settings.PreviewPosition.Bottom
        ' ツールバーは、向きを替えるのを待つ間も設定の位置に合わせる（M4-83）
        ShowPreviewPositionInToolbar(bottom)
        Dim wanted As Orientation = If(bottom, Orientation.Horizontal, Orientation.Vertical)
        _previewPositionPending = False
        If ContentSplit.Orientation = wanted Then Return
        Dim minimum As Integer = ContentSplit.Panel1MinSize + ContentSplit.Panel2MinSize + ContentSplit.SplitterWidth
        If ContentSplit.Width < minimum OrElse ContentSplit.Height < minimum Then
            _previewPositionPending = True
            Return
        End If
        _applyingDpiLayout = True
        Try
            ContentSplit.Orientation = wanted
            SetPreviewSize()
        Finally
            _applyingDpiLayout = False
        End Try
    End Sub

    Private Sub InitializePreviewOnIdle(sender As Object, e As EventArgs)
        RemoveHandler Application.Idle, AddressOf InitializePreviewOnIdle
        If IsDisposed Then Return
        InitializePreview()
    End Sub

    ''' <summary>共有の環境でプレビューの WebView2 を作る（失敗は記録して、プレビューなしで続ける。ランタイムがないときの案内は M2-02）。</summary>
    Private Async Sub InitializePreview()
        Try
            ' プレビューは、クラウドのみの画像をダウンロードさせない（04 §9）
            Dim view As DocumentWebView = Await DocumentWebView.CreateAsync(PreviewView, "プレビュー", allowCloudDownload:=False, AddressOf _previewLinks.OnNavigationRequested,
                                                                            AddressOf OnPreviewUnusable)
            If view Is Nothing OrElse IsDisposed Then Return
            _previewGuard = view.Guard
            _previewFiles = view.Files
            _previewPage = view.Page
            _previewPage.LinkRequested = Sub(link) _previewLinks.FollowLater(link.Href, link.NewWindow)
            _previewPage.NavigateRequested = AddressOf GoHistoryLater
            _previewPage.OpenRequested = AddressOf OpenFromPreviewLater
            _previewPage.DownloadRequested = AddressOf DownloadFromPreviewLater
            _previewPage.ViewerRequested = AddressOf ViewerFromPreviewLater
            _previewPage.ImageFailed = AddressOf OnPreviewImageFailed
            _previewPage.DocumentFailed = AddressOf OnPreviewDocumentFailed
            _previewPage.ZoomRequested = AddressOf ZoomPreviewLater
            ' 本文検索の結果をプレビューするときの強調に使う、本文の文字（M3-09a）
            _previewPage.FindTextReceived = AddressOf PreviewFindTextLater
            ' 本文を差し込む入れ物を読み込んでおく（本文はページの準備ができてから届く）。外部の画像を読み込むかは、ここで決めた値を、テンプレート（CSP）と
            ' サニタイズの両方に使う（設定を変えたときは、入れ物を替えて出し直す〔PreviewSettingsChanged。M3-38〕。M2-28）。PDF を出した後は、同じ入れ物へ戻る（M2-34）
            _previewExternalImages = AppServices.Settings.Preview.LoadExternalImages
            _previewPage.TemplateUri = PageTemplates.UriFor(_previewExternalImages, compact:=True)
            PreviewView.CoreWebView2.Navigate(_previewPage.TemplateUri)
            _previewPage.SetLook(AppServices.Settings.Viewer.Style)
            ApplyPreviewUserStyle(opening:=True)
            _previewReady = True
            AppServices.Log.Write(LogLevel.Info, "プレビューの WebView2 を用意した（ランタイム " & view.Environment.BrowserVersionString & "）")
            ' 最初の表示を待たせないように、変換を空打ちしておく（作業のスレッドで。アプリで 1 回だけ。ページ側の空打ちは app.js。M2-19a）
            AppServices.WarmUpConverter()
            ' 用意する前に選んでいた項目を出す
            UpdatePreviewForSelection()
        Catch ex As Exception
            ' ランタイムがない・想定外なら、プレビューの代わりに案内を出し、プレビューなしで続ける（ほかの機能はそのまま使える。閉じた・破棄された途中なら
            ' 出さない。Async Sub の外へ出さない）
            Dim kind As WebViewGuideKind? = DocumentWebView.NoteFailure(ex, "プレビュー", IsDisposed)
            If kind.HasValue Then ShowPreviewGuide(kind.Value)
        End Try
    End Sub

    ''' <summary>独自 CSS を読み直した回数（設定を続けて変えたときに、古い読み込みの結果を出さない。M3-39）。</summary>
    Private _previewStyleVersion As Integer

    ''' <summary>
    ''' 独自スタイル（02 §7.8。アプリで 1 つの <see cref="UserStyleService"/> が読んだもの。ビューワと同じ）を、プレビューのページに差し込む（M2-46・M4-74。
    ''' 読めなければ外す。知らせはサービスの記録だけ）。opening（プレビューを用意したとき）なら、スタイルのフォルダを見張れていないときは読み直す（M4-74a）。
    ''' </summary>
    Private Async Sub ApplyPreviewUserStyle(Optional opening As Boolean = False)
        _previewStyleVersion += 1
        Dim version As Integer = _previewStyleVersion
        Try
            Dim snapshot As UserStyleService.Snapshot = Await AppServices.UserStyles.GetAsync(refreshIfUnwatched:=opening)
            ' 読む間に、また設定を変えた（新しい当て直しが出す）
            If IsDisposed OrElse _previewPage Is Nothing OrElse version <> _previewStyleVersion Then Return
            ' なし・読めないときは外す（設定で外したとき・ほかのスタイルに替えて読めなかったときに、前の CSS を残さない。M3-39）
            _previewPage.SetStyle(snapshot.Css)
        Catch ex As Exception
            ' 想定外（記録して、独自スタイルなしで続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビュー: 独自スタイルを差し込めなかった", ex)
        End Try
    End Sub

    ''' <summary>独自スタイルの中身が替わった（<see cref="UserStyleService"/> が配る。M4-74）。プレビューを用意していれば当て直す。</summary>
    Friend Sub UserStyleChanged()
        If IsDisposed OrElse Not _previewReady OrElse _previewPage Is Nothing Then Return
        ApplyPreviewUserStyle()
    End Sub

    ''' <summary>
    ''' プレビューの代わりに案内を出す（02 §1、M2-02・M2-03）。このウィンドウのプレビューは、もう使わない（新しいウィンドウでは、また用意する）。
    ''' </summary>
    Private Sub ShowPreviewGuide(kind As WebViewGuideKind)
        _previewReady = False
        _previewGuide.Show(kind)
        ' 倍率は、もう変えられないので出さない（M2-45a）
        PreviewZoomLabel.Visible = False
    End Sub

    ''' <summary>プレビューの描画のプロセスが続けて止まった・ブラウザのプロセスが止まった（M2-03）。</summary>
    Private Sub OnPreviewUnusable()
        ShowPreviewGuide(WebViewGuideKind.Stopped)
    End Sub

    ''' <summary>
    ''' 本文のローカルのリンクを開く（04 §7.1。M2-26。確かめと振り分けは <see cref="DocumentLinkRouter"/>）。フォルダはこのウィンドウ（newWindow なら新しい
    ''' ウィンドウ）で開く。Markdown はビューワで開く（newWindow なら新しいビューワで。M2-40。リンクの # の後は、その見出しへ）。その他のファイルは、実行も
    ''' 関連付けアプリでの起動もせず、場所を開いてそのファイルを選ぶ。
    ''' </summary>
    Private Sub OpenPreviewLink(link As LocalLinkRequest)
        Select Case link.Action
            Case LocalLinkAction.OpenFolder
                If link.NewWindow Then
                    ' 中クリック・Ctrl+クリック: このウィンドウの新しいタブ（後ろ）に開く（04 §7。M4-20）
                    OpenFolderInNewTab(link.Path, NavigationSource.List)
                Else
                    NavigateTo(ActivePane, link.Path, NavigationSource.List)
                End If
            Case LocalLinkAction.OpenMarkdown
                ' zip の中の Markdown は、取り出してから開く（02 §5.6。M4-108）
                If link.Archive IsNot Nothing Then
                    OpenArchiveFile(link.Archive, link.Size, inViewer:=True, newWindow:=link.NewWindow, fragment:=link.Fragment)
                Else
                    OpenInViewer(link.Path, link.Size, link.NewWindow, link.Fragment)
                End If
            Case Else
                ' zip の中のフォルダ・ファイルも、エクスプローラで zip の中のその場所を出す（02 §5.6。M4-108）
                RevealFromPreview(link.Path, link.NewWindow)
        End Select
    End Sub

    ''' <summary>プレビューの上のマウスのサイドボタン（back が True なら戻る）。後で行う（閉じる途中なら何もしない）。</summary>
    Private Sub GoHistoryLater(back As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(If(back, New MethodInvoker(AddressOf GoBack), New MethodInvoker(AddressOf GoForward)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>リンク先のファイルの場所を開いて、そのファイルを選ぶ（新しいウィンドウでは、場所を開くだけ）。</summary>
    Private Sub RevealFromPreview(path As String, newWindow As Boolean)
        Dim folder As String = FolderPath.GetParent(path)
        If folder Is Nothing Then Return
        If newWindow Then
            OpenNewWindow(folder, NavigationSource.List)
        Else
            LoadFolder(ActivePane, New FolderLoad(folder) With {.SelectName = FolderPath.GetName(path), .Usage = NavigationSource.List})
        End If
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
    ''' プレビューで受けるキー。候補表示・検索結果の Esc は、一覧にフォーカスがあるときと同じ（02 §3.1 の表）。F5 は、一覧と同じ動作に加えて、プレビューを
    ''' 読み直す（02 §3.1 の表。見えている位置は保つ。M2-25）。Ctrl+±・Ctrl+0 は、プレビューの倍率（ビューワと同じキー。M2-45a）。ほかは、ウィンドウの
    ''' どこでも効くキー。
    ''' </summary>
    Private Function PreviewKeyAction(keyData As Keys) As MethodInvoker
        If keyData = Keys.Escape Then
            If Not ActivePane.IsShowingResults Then Return Nothing
            Return AddressOf EscapeFromPreview
        End If
        If keyData = Keys.F5 Then
            Return Sub()
                       Reload()
                       ReloadPreview()
                   End Sub
        End If
        Select Case keyData
            Case Keys.Control Or Keys.Oemplus, Keys.Control Or Keys.Shift Or Keys.Oemplus, Keys.Control Or Keys.Add
                Return Sub() ZoomPreviewBy(True)
            Case Keys.Control Or Keys.OemMinus, Keys.Control Or Keys.Subtract
                Return Sub() ZoomPreviewBy(False)
            Case Keys.Control Or Keys.D0, Keys.Control Or Keys.NumPad0
                Return Sub() SetPreviewZoom(ZoomLevels.Normal)
        End Select
        Return WindowKeyAction(keyData)
    End Function

    ''' <summary>
    ''' 選んでいるファイル（1 つだけのとき。フォルダは除く）を、外部エディタで開く（Ctrl+Shift+E。02 §8。M2-54）。プレビューにその Markdown を出していれば、
    ''' プレビューで今見えている先頭の行で開く（なければ 1 行目）。開けなければステータスバーに出す。
    ''' </summary>
    Private Async Sub OpenSelectionInEditor()
        Try
            ' zip の中の項目は、外部エディタで開けない（02 §5.6。M4-106）
            If RefuseInZipView() Then Return
            Dim target As PreviewTarget = SelectedPreviewTarget()
            Dim isFile As Boolean = target.Kind <> PreviewKind.None AndAlso target.Kind <> PreviewKind.Multiple AndAlso target.Kind <> PreviewKind.Folder AndAlso
                                   target.Kind <> PreviewKind.Unreachable
            If IsDisposed OrElse Not isFile OrElse String.IsNullOrEmpty(target.Path) Then
                MessageLabel.PlainText = "外部エディタで開くファイルを 1 つ選んでください"
                Return
            End If
            Dim line As Integer = 1
            If _previewReady AndAlso _previewPage IsNot Nothing AndAlso target.Kind = PreviewKind.Markdown AndAlso _previewStamp IsNot Nothing AndAlso target.SameAs(_shownTarget) Then
                Dim top As Integer = Await _previewPage.RequestTopLineAsync(500)
                If top > 0 Then line = top
            End If
            If IsDisposed Then Return
            Dim problem As String = Await EditorLauncher.OpenAsync(target.Path, line)
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.PlainText = problem
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "外部エディタで開けなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "外部エディタで開けませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>プレビューの表示の倍率（1.0 が 100%。このウィンドウの間だけ。M2-45a）。</summary>
    Private _previewZoom As Double = ZoomLevels.Normal

    ''' <summary>Ctrl + ホイール（ページから）。WebView2 のイベントの中では WebView2 の設定を変えず、後に回す（04 §14）。</summary>
    Private Sub ZoomPreviewLater(zoomIn As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() ZoomPreviewBy(zoomIn)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>プレビューの倍率を 1 段階上げる（zoomIn が False なら下げる。Ctrl + ホイール。プレビューにフォーカスがあるときの Ctrl+±）。</summary>
    Private Sub ZoomPreviewBy(zoomIn As Boolean)
        SetPreviewZoom(ZoomLevels.Step(_previewZoom, zoomIn))
    End Sub

    ''' <summary>
    ''' プレビューの倍率を変える（WebView2 の ZoomFactor。ビューワと同じ段階。M2-45）。選んだ項目を替えても保つ。100% でなければ、ステータスバーに出す。
    ''' </summary>
    Private Sub SetPreviewZoom(value As Double)
        If IsDisposed OrElse Not _previewReady Then Return
        _previewZoom = ZoomLevels.Clamp(value)
        PreviewView.ZoomFactor = _previewZoom
        Dim text As String = If(ZoomLevels.IsNormal(_previewZoom), "", "プレビュー " & ZoomLevels.Describe(_previewZoom))
        PreviewZoomLabel.Text = text
        PreviewZoomLabel.Visible = text.Length > 0
    End Sub

    ''' <summary>
    ''' ビューワの設定（02 §10 の「ビューワ」。M3-39）を適用した: プレビューに効くもの（配色・スタイル・改行の扱い。07 §1 #117・#119・#260）を効かせる。
    ''' 配色は WebView2 のプロファイルに渡し（開いているページにすぐ効く）、改行の扱いが変わったら今の選択を出し直す。独自スタイルは、読み直して替わったら
    ''' <see cref="UserStyleService"/> が配る（<see cref="UserStyleChanged"/>。M4-74）。
    ''' プレビューを用意する前なら、用意するときに設定を読む。
    ''' </summary>
    Friend Sub ViewerSettingsChanged(themeChanged As Boolean, lineBreaksChanged As Boolean)
        If IsDisposed OrElse Not _previewReady OrElse _previewPage Is Nothing Then Return
        If themeChanged AndAlso PreviewView.CoreWebView2 IsNot Nothing Then WebViewGuard.ApplyTheme(PreviewView.CoreWebView2, AppServices.Settings.Viewer.Theme)
        ' 本文のスタイル（M4-14。前と同じなら送らない）。独自スタイルは、替わったら UserStyleService が配る（M4-74）
        _previewPage.SetLook(AppServices.Settings.Viewer.Style)
        If lineBreaksChanged Then
            _previewRetry = True
            _shownTarget = Nothing
            UpdatePreviewForSelection()
        End If
    End Sub

    ''' <summary>
    ''' プレビューの設定（02 §10。M3-38）を適用した: 待ち時間を替え、外部画像の読み込みが変わったら入れ物（テンプレート。CSP は読み込んだ後に変えられない。
    ''' 07 §1 #127）を替え、今の選択を新しい設定（表示の上限・README・テキスト・コードの拡張子・外部画像）で出し直す。プレビューを用意する前なら、用意するときに
    ''' 設定を読むので、待ち時間だけを替える。
    ''' </summary>
    Friend Sub PreviewSettingsChanged()
        If IsDisposed Then Return
        Dim preview As Core.Settings.PreviewSettings = AppServices.Settings.Preview
        _previewScheduler.Delay = preview.Delay
        ' 表示を終えたハンドラを残す時間（短くした・ハンドラを使わないようにしたら、残しているものをすぐ解放する。02 §6.2）
        If _handlerHost IsNot Nothing Then _handlerHost.KeepAlive = Core.Preview.HandlerPreview.KeepAliveFor(preview)
        If Not _previewReady OrElse _previewPage Is Nothing Then Return
        If preview.LoadExternalImages <> _previewExternalImages Then
            _previewExternalImages = preview.LoadExternalImages
            _previewPage.ChangeTemplate(PageTemplates.UriFor(_previewExternalImages, compact:=True))
            AppServices.Log.Write(LogLevel.Info, "プレビュー: 外部の画像の設定を変えたので、入れ物を替えた（外部の画像を" & If(_previewExternalImages, "読み込む", "読み込まない") & "）")
        End If
        ' 同じ項目でも出し直す（待ち時間の後で）
        _previewRetry = True
        _shownTarget = Nothing
        UpdatePreviewForSelection()
    End Sub

    ''' <summary>
    ''' 表示している文書を読み直して描き直す（見えている位置は保つ。M2-25）。一覧の読み直しで選択が変わったときは、そちらの読み込み（版が新しい）が勝つ。
    ''' </summary>
    Private Sub ReloadPreview()
        If Not _previewReady OrElse _previewPage Is Nothing OrElse IsDisposed OrElse _previewTarget.Kind = PreviewKind.None Then Return
        ' 読めなかった後の読み直しは、ここで行う（一覧の読み直しの選択の通知で、もう一度読まないように）。待たずに出す
        _previewRetry = False
        _previewScheduler.Cancel()
        _previewVersion += 1
        ShowPreviewTarget(_previewTarget, _previewVersion, keepScroll:=True)
    End Sub

    ''' <summary>候補表示ならフォルダ表示に戻って一覧へ、検索結果なら検索ボックスへ戻る（クエリはそのまま。02 §3.1 の表）。</summary>
    Private Sub EscapeFromPreview()
        If Not ActivePane.IsShowingResults Then Return
        If ActivePane.ShowingCandidates Then
            LeaveCandidatesToFolder(ActivePane)
            ActivePane.List.Focus()
        Else
            SearchBox.Focus()
            SearchBox.Select(SearchBox.TextLength, 0)
        End If
    End Sub

    ''' <summary>
    ''' 選択に合わせてプレビューを出す（02 §6.1。M2-29）。選んだものが変わっていなければ何もしない（フォルダの変更の監視で一覧を読み直すと、選択を戻すときに
    ''' 選択の変更が届くので、書き続けられるファイルがあるフォルダでちらつかないように）。変わったら 150ms 待ち、その間に次の選択が来たら、この選択は出さない
    ''' （↑↓ で素早く移ったときに、途中の項目を読み込まない）。待つ間は、前の表示を出したままにする。
    ''' </summary>
    Private Async Sub UpdatePreviewForSelection()
        Try
            If _previewHidden OrElse Not _previewReady OrElse _previewPage Is Nothing OrElse IsDisposed Then Return
            Dim target As PreviewTarget = SelectedPreviewTarget()
            If Not _previewRetry AndAlso target.SameAs(_previewTarget) Then Return
            _previewRetry = False
            _previewTarget = target
            ' 渡したものを出し終えていなければ、版が替わると結果は捨てられる。出していないことにする（待つ間に元の項目へ戻しても、読み直す。B-EX-01）
            If Not _previewHandoff.IsFinished Then _shownTarget = Nothing
            _previewVersion += 1
            ' 選択が替わったら、zip から取り出しているプレビューをすぐやめる（待ちの間も取り出し続けない。02 §5.6。M4-108）
            CancelArchivePreview()
            CancelPreviewConversion()
            Dim version As Integer = _previewVersion
            If Not Await _previewScheduler.WaitAsync() OrElse IsDisposed OrElse version <> _previewVersion Then Return
            ' 待つ間に、いま出しているものへ戻した（読み直さない）
            If target.SameAs(_shownTarget) Then Return
            ' 表示対象が変わったので、描画のプロセスの失敗の数を戻す（04 §7。F5 の出し直しでは戻さない）
            _previewGuard.ResetFailures()
            ShowPreviewTarget(target, version)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 出すものの種類ごとに、提供者へ渡す（02 §6.2。今は Markdown、テキスト・コード〔M2-32〕、画像〔M2-33〕、PDF〔M2-34〕、読まない項目とそのほかの
    ''' ファイルのファイル情報〔M2-30〕、複数の件数と合計〔M2-30b〕、フォルダの README・中身の一覧〔M2-36〕、OS のプレビューハンドラ〔M4-134〕）。
    ''' 表示中のファイル自体の URL は、ここで取り消す（前の表示対象の URL に応えない。画像は新しく発行する。M2-07a）。ハンドラの表示も、ここで終える。
    ''' </summary>
    Private Sub ShowPreviewTarget(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False)
        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing Then Return
        HideHandlerPreview()
        ' 自動リロードでなければ、表示した版を忘れる（中身を出せたら覚え直す。M2-44a）
        If version <> _previewAutoVersion Then _previewStamp = Nothing
        ' 前に zip から取り出していたプレビューをやめる（M4-108）
        CancelArchivePreview()
        WatchPreview(target)
        _shownTarget = target
        _previewHandoff.Hand(version)
        _openableTarget = Nothing
        _downloadableTarget = Nothing
        _viewableTarget = Nothing
        _previewFiles.View.Revoke()
        ' zip の中のファイルは、取り出してから種類ごとの表示に渡す。そのほかの種類はファイル情報（取り出さないわけがあれば添える。02 §5.6。M4-108）
        If target.Archive IsNot Nothing Then
            Select Case target.Kind
                Case PreviewKind.Markdown, PreviewKind.Text, PreviewKind.Image, PreviewKind.Pdf, PreviewKind.Handler
                    ShowArchivePreview(target, version, keepScroll)
                    Return
                Case PreviewKind.Other
                    Dim note As String = ArchiveRefusedNote(target)
                    ShowFileInfo(target, version, note, canOpen:=note Is Nothing)
                    Return
            End Select
        End If
        Select Case target.Kind
            Case PreviewKind.Markdown
                LoadPreview(target, version, keepScroll)
            Case PreviewKind.Text
                LoadTextPreview(target, version, keepScroll)
            Case PreviewKind.Image
                ShowImagePreview(target, version)
            Case PreviewKind.Pdf
                ShowPdfPreview(target, version)
            Case PreviewKind.Handler
                ' Office 等は OS のプレビューハンドラ（02 §6.2。M4-134）
                ShowHandlerPreview(target, version)
            Case PreviewKind.Folder
                LoadFolderPreview(target, version, keepScroll)
            Case PreviewKind.Unreachable
                ' 未接続のルートの中・つながらない・見つからない項目は読まず、索引の情報を出す（02 §6.1。開けないので「開く」は出さない）
                ShowFileInfo(target, version, target.Reason, canOpen:=False)
            Case PreviewKind.Other
                ' 表示できない種類は、ファイル情報と「開く」（02 §6.1。M2-30）
                ShowFileInfo(target, version, Nothing, canOpen:=True)
            Case PreviewKind.Multiple
                ' 複数選択は、件数とファイルの大きさの合計（02 §6.1。M2-30b。ファイルは読まない）
                _previewFiles.DocumentPath = Nothing
                _previewPage.ShowFileInfo(FileInfoView.ForSelection(target))
                MarkPreviewComplete(version)
            Case Else
                _previewFiles.DocumentPath = Nothing
                _previewPage.Clear()
                MarkPreviewComplete(version)
        End Select
    End Sub

    ''' <summary>種類ごとの大きいアイコン（PNG の data: URL）と種類の名前（キーは拡張子の種類。UI スレッドで使う）。</summary>
    Private ReadOnly _fileInfoIcons As New Dictionary(Of String, Tuple(Of String, String))(StringComparer.OrdinalIgnoreCase)

    ''' <summary>「開く」を出しているファイル情報の対象（ほかを出したら Nothing）。</summary>
    Private _openableTarget As PreviewTarget

    ''' <summary>
    ''' ファイル情報を出す（02 §6.1。M2-30）。値は一覧・索引のもので、ファイルは読まない。アイコンと種類の名前は、拡張子の種類ごとに OS から取る
    ''' （ファイルに触れない。STA スレッドで取り、ウィンドウの中で覚えておく）。note はプレビューしない理由など。
    ''' </summary>
    Private Async Sub ShowFileInfo(target As PreviewTarget, version As Integer, note As String, canOpen As Boolean, Optional canDownload As Boolean = False,
                                   Optional canOpenInViewer As Boolean = False, Optional completes As Boolean = True)
        ' 待つ間に、同じ版で後から出したもの（ハンドラの準備中の後の失敗など。M4-134）があれば、こちらは出さない
        _previewShowSerial += 1
        Dim serial As Integer = _previewShowSerial
        Try
            ' ファイルに触れないので、ファイルごとにアイコンが違う種類（.exe・.lnk など）も、拡張子のアイコンにする（クラウドのみのファイルと同じ扱い）
            ' ドライブの一覧の行は、フォルダのアイコン（ドライブに触れない。02 §5.7）
            Dim key As String = IconKey.ForName(If(FolderPath.GetName(target.Path), target.Path), target.IsDrive OrElse target.IsFolder, isCloudOnly:=True)
            Dim typeAndIcon As Tuple(Of String, String) = Nothing
            If Not _fileInfoIcons.TryGetValue(key, typeAndIcon) Then
                typeAndIcon = Await StaWorker.RunAsync("PreviewFileInfo", Function() LoadFileInfoIcon(key))
                _fileInfoIcons(key) = typeAndIcon
            End If
            If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing OrElse serial <> _previewShowSerial Then Return
            ' ショートカットは、記録されたリンク先を出す（M2-30a。解決もリンク先の確かめもしない。.lnk は場所ごとの関所を通して読み、クラウドのみなら読まない）
            Dim linkTarget As String = Nothing
            Dim retry As Boolean = False
            ' zip の中のショートカットは、リンク先を読まない（ファイル情報だけ。02 §5.6）
            If target.IsShortcut AndAlso target.Kind = PreviewKind.Other AndAlso target.Archive Is Nothing Then
                If target.IsCloudOnly Then
                    note = JoinNote(note, "クラウドのみのショートカットなので、リンク先は読みません。")
                Else
                    Dim linkPath As String = target.Path
                    Try
                        Dim result As GateResult(Of String) = Await AppServices.PreviewReads.RunAsync(linkPath, Function() ShellLinkResolver.ReadTargetPathAsync(linkPath).GetAwaiter().GetResult())
                        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing OrElse serial <> _previewShowSerial Then Return
                        ' 時間切れ・前の読み込みが返っていないときは、次の選択の通知・F5 で読み直す（M2-29 の Markdown と同じ。07 §1 #128）
                        If result.Outcome = GateOutcome.TimedOut Then
                            note = JoinNote(note, "時間内にリンク先を読めませんでした（この場所が応答しません）。")
                            retry = True
                        ElseIf result.Outcome = GateOutcome.Busy Then
                            note = JoinNote(note, "確認中です（この場所への前の読み込みが、まだ終わっていません）。")
                            retry = True
                        ElseIf result.Value Is Nothing Then
                            note = JoinNote(note, "リンク先はファイル・フォルダではありません。")
                        Else
                            linkTarget = result.Value
                        End If
                    Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse
                                               TypeOf ex Is ArgumentException
                        ' 壊れている・アクセス拒否・ないなど（想定内。COM の HRESULT はいろいろな例外になる）
                        AppServices.Log.Write(LogLevel.Info, "プレビューでショートカットを読めなかった: " & linkPath & "（" & ex.GetType().Name & "）")
                        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing OrElse serial <> _previewShowSerial Then Return
                        note = JoinNote(note, "ショートカットを読めませんでした。")
                    End Try
                End If
            End If
            _previewFiles.DocumentPath = Nothing
            ' 中身を出していないので、自動リロードはしない（クラウドのみ・大きいなど。M2-44a）
            _previewStamp = Nothing
            _openableTarget = If(canOpen, target, Nothing)
            _downloadableTarget = If(canDownload, target, Nothing)
            _viewableTarget = If(canOpenInViewer, target, Nothing)
            If retry Then
                _previewRetry = True
                _shownTarget = Nothing
            End If
            _previewPage.ShowFileInfo(FileInfoView.For(target, typeAndIcon.Item1, typeAndIcon.Item2, note, canOpen, linkTarget, canDownload, canOpenInViewer))
            ' 「準備をしています」のような途中の表示（completes が False）は、出し終えたことにしない（B-EX-01）
            If completes Then MarkPreviewComplete(version)
        Catch ex As Exception
            ' 想定外（記録して、文字だけで知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューのファイル情報を出せなかった: " & target.Path, ex)
            ShowPreviewNotice(version, If(target.Kind = PreviewKind.Unreachable, target.DescribeUnreachable(), If(note, "プレビューできない種類です。")))
        End Try
    End Sub

    ''' <summary>
    ''' ファイル情報・知らせを出した回数（待ってから出すファイル情報が、待つ間に同じ版で後から出したものを上書きしないように。M4-134）。
    ''' </summary>
    Private _previewShowSerial As Integer

    ''' <summary>添える文をつなぐ（どちらかが空なら、もう一方）。</summary>
    Private Shared Function JoinNote(first As String, second As String) As String
        If String.IsNullOrEmpty(first) Then Return second
        If String.IsNullOrEmpty(second) Then Return first
        Return first & vbLf & second
    End Function

    ''' <summary>STA スレッドで呼ぶ。種類の名前と大きいアイコン（PNG の data: URL。取れなければ Nothing）。</summary>
    Private Shared Function LoadFileInfoIcon(key As String) As Tuple(Of String, String)
        Dim typeName As String = ShellIcons.ForKey(key).TypeName
        Using image As Bitmap = ShellIcons.LargeImageForKey(key)
            If image Is Nothing Then Return Tuple.Create(typeName, CStr(Nothing))
            Using stream As New IO.MemoryStream()
                image.Save(stream, Imaging.ImageFormat.Png)
                Return Tuple.Create(typeName, "data:image/png;base64," & Convert.ToBase64String(stream.ToArray()))
            End Using
        End Using
    End Function

    ''' <summary>「表示する（ダウンロードされます）」を出しているファイル情報の対象（ほかを出したら Nothing。M2-37）。</summary>
    Private _downloadableTarget As PreviewTarget

    ''' <summary>
    ''' 利用者が「表示する（ダウンロードされます）」を押した項目のパス（押したときの 1 回の表示の間だけ設定する。M2-37）。
    ''' </summary>
    Private _cloudAllowedPath As String

    ''' <summary>target を、クラウドのみでも読んでよいか（利用者が押した項目のときだけ。04 §9）。</summary>
    Private Function AllowsCloudDownload(target As PreviewTarget) As Boolean
        Return _cloudAllowedPath IsNot Nothing AndAlso String.Equals(_cloudAllowedPath, target.Path, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>ファイル情報の「表示する（ダウンロードされます）」（ページから。後で行う。M2-37）。</summary>
    Private Sub DownloadFromPreviewLater()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(AddressOf DownloadFromPreview))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' クラウドのみのファイルを、ダウンロードして出す（02 §6.1・04 §9。M2-37）。ボタンを出している項目を選んだままのときだけ（ページを信頼しない。
    ''' 選択が変わった後の古い押下ではダウンロードしない）。その項目だけ、クラウドのみでも読むようにして、待たずに出し直す。
    ''' </summary>
    Private Sub DownloadFromPreview()
        Dim target As PreviewTarget = _downloadableTarget
        If IsDisposed OrElse target Is Nothing OrElse Not _previewReady OrElse Not SelectedPreviewTarget().SameAs(target) Then Return
        AppServices.Log.Write(LogLevel.Info, "プレビューで、クラウドのみのファイルをダウンロードして出す: " & target.Path)
        _previewRetry = False
        _previewScheduler.Cancel()
        _previewVersion += 1
        _previewTarget = target
        ' 許しは、押したときの 1 回の表示だけ（各提供者は、読み始める前〔最初の待ちの前〕に許しを受け取る）。時間切れの後の読み直し・F5・戻ったときは、
        ' まだクラウドのみなら、またボタンを出す（自動ではダウンロードしない。04 §9）
        _cloudAllowedPath = target.Path
        Try
            ShowPreviewTarget(target, _previewVersion)
        Finally
            _cloudAllowedPath = Nothing
        End Try
    End Sub

    ''' <summary>「ビューワで開く」を出しているファイル情報の対象（ほかを出したら Nothing。M2-39）。</summary>
    Private _viewableTarget As PreviewTarget

    ''' <summary>ファイル情報の「ビューワで開く」（ページから。後で行う。M2-39）。</summary>
    Private Sub ViewerFromPreviewLater()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(AddressOf ViewerFromPreview))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' プレビューしない大きい Markdown を、ビューワで開く（02 §6.1。M2-39）。ボタンを出している項目を選んだままのときだけ（ページを信頼しない。選択が
    ''' 変わった後の古い押下では開かない）。
    ''' </summary>
    Private Sub ViewerFromPreview()
        Dim target As PreviewTarget = _viewableTarget
        If IsDisposed OrElse target Is Nothing OrElse Not SelectedPreviewTarget().SameAs(target) Then Return
        ' zip の中の Markdown は、取り出してから開く（02 §5.6。M4-108）
        If target.Archive IsNot Nothing Then
            OpenArchiveFile(target.Archive, target.Size, inViewer:=True)
        Else
            OpenInViewer(target.Path, target.Size)
        End If
    End Sub

    ''' <summary>ファイル情報の「開く」（ページから。後で行う）。</summary>
    Private Sub OpenFromPreviewLater()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(AddressOf OpenFromPreview))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' ファイル情報の「開く」で、選んでいる項目を一覧で Enter を押したときと同じく開く（関連付けられたアプリ。02 §5.3）。ファイル情報を出している項目を
    ''' 選んだままのときだけ（ページを信頼しない。選択が変わった後の古い押下では開かない）。
    ''' </summary>
    Private Sub OpenFromPreview()
        Dim target As PreviewTarget = _openableTarget
        If IsDisposed OrElse target Is Nothing OrElse Not SelectedPreviewTarget().SameAs(target) Then Return
        If ActivePane.IsShowingResults Then
            OpenSelectedResult(ActivePane)
        ElseIf ActivePane.Contents IsNot Nothing AndAlso ActivePane.List.SelectedIndices.Count = 1 AndAlso ActivePane.List.SelectedIndices(0) < ActivePane.Contents.Entries.Count Then
            OpenEntry(ActivePane.Contents.Entries(ActivePane.List.SelectedIndices(0)))
        End If
    End Sub

    ''' <summary>選択からプレビューに出すものを決める（1 件だけのとき。見出しの行・選択なしは何も出さない。複数は件数と合計）。</summary>
    Private Function SelectedPreviewTarget() As PreviewTarget
        Dim selected As Integer = ActivePane.List.SelectedIndices.Count
        If selected = 0 Then Return PreviewTarget.None
        Dim extensions As IEnumerable(Of String) = AppServices.Settings.General.MarkdownExtensions
        Dim textExtensions As IEnumerable(Of String) = AppServices.Settings.Preview.TextExtensions
        ' Office 等を OS のプレビューハンドラで出すか（設定。M4-134）
        Dim hasHandler As Func(Of String, Boolean) = HandlerLookup()
        If selected > 1 Then
            Dim count As Integer
            Dim total As Long
            Dim hasFiles As Boolean = MeasureSelection(count, total)
            ' 欄の見出しの行だけを選んだときは、項目がないので何も出さない（ステータスバーと同じ）
            If count = 0 Then Return PreviewTarget.None
            Return PreviewTarget.ForMultiple(count, total, hasFiles)
        End If
        Dim index As Integer = ActivePane.List.SelectedIndices(0)
        If ActivePane.IsShowingResults Then
            If index >= ActivePane.ResultRows.Count Then Return PreviewTarget.None
            Dim row As Core.Search.SearchResultRow = ActivePane.ResultRows(index)
            If row.Kind = Core.Search.SearchRowKind.Header Then Return PreviewTarget.None
            Select Case row.Status
                Case Core.Search.SearchRowStatus.RootUnavailable
                    Return PreviewTarget.ForUnreachable(row.FullPath, row.Size, row.LastWriteTimeUtc, "この場所（索引のルート）は今つながらないので、読み込みません（索引の情報を出しています）。", isFolder:=row.IsFolder)
                Case Core.Search.SearchRowStatus.Unavailable
                    Return PreviewTarget.ForUnreachable(row.FullPath, row.Size, row.LastWriteTimeUtc, "この場所につながらないので、読み込みません。", isFolder:=row.IsFolder)
                Case Core.Search.SearchRowStatus.Missing
                    Return PreviewTarget.ForUnreachable(row.FullPath, row.Size, row.LastWriteTimeUtc, "見つかりません（移動・削除されたようです）。", isFolder:=row.IsFolder)
            End Select
            ' zip の中で探した結果の行は、zip の中の項目と同じく取り出してプレビューする（02 §5.6。M4-112）
            If IsZipResultRow(ActivePane, row) Then
                Dim location As Core.Archives.ArchivePath = ArchiveLocationOf(ActivePane, row.FullPath)
                If location Is Nothing OrElse location.IsRoot Then Return PreviewTarget.None
                Return PreviewTarget.ForArchiveItem(location, row.IsFolder, row.Size, row.LastWriteTimeUtc, extensions, textExtensions:=textExtensions, hasHandler:=hasHandler)
            End If
            Return PreviewTarget.ForItem(row.FullPath, row.IsFolder, row.Size, row.LastWriteTimeUtc, extensions,
                                         isCloudOnly:=(row.Flags And Core.Index.EntryFlags.CloudOnly) <> 0, textExtensions:=textExtensions, hasHandler:=hasHandler)
        End If
        If ActivePane.IsShowingDrives Then
            ' ドライブの一覧の行: 空きを取れた行は直下のプレビュー。ほかは中を読まずに、名前・種類と知らせを出す（メディアのないドライブ・止まった NAS を
            ' 読みに行かない。02 §5.7。M4-274）
            If index >= ActivePane.DriveRows.Count Then Return PreviewTarget.None
            Dim row As DriveListRow = ActivePane.DriveRows(index)
            If row.CanPreview Then Return PreviewTarget.ForItem(row.Root, True, 0, DateTime.MinValue, extensions, textExtensions:=textExtensions, hasHandler:=hasHandler)
            Return PreviewTarget.ForDriveNote(row.Root, row.Name, row.TypeText, row.PreviewNote)
        End If
        If ActivePane.Contents Is Nothing OrElse index >= ActivePane.Contents.Entries.Count Then Return PreviewTarget.None
        Dim entry As FileEntry = ActivePane.Contents.Entries(index)
        ' zip の中の項目は、取り出してプレビューする（02 §5.6。M4-108。大きさは展開後の大きさ）
        If IsInZip(ActivePane) Then
            Dim location As Core.Archives.ArchivePath = ArchiveLocationOf(ActivePane, IO.Path.Combine(ActivePane.Contents.Path, entry.Name))
            If location Is Nothing OrElse location.IsRoot Then Return PreviewTarget.None
            Return PreviewTarget.ForArchiveItem(location, entry.IsDirectory, entry.Size, entry.LastWriteTimeUtc, extensions, textExtensions:=textExtensions,
                                                hasHandler:=hasHandler)
        End If
        Return PreviewTarget.ForItem(IO.Path.Combine(ActivePane.Contents.Path, entry.Name), entry.IsDirectory, entry.Size, entry.LastWriteTimeUtc, extensions,
                                     isCloudOnly:=entry.IsCloudOnly, textExtensions:=textExtensions, hasHandler:=hasHandler)
    End Function

    ''' <summary>
    ''' 文書を読み（場所ごとの関所を通して、UI スレッドの外で）、変換・URL の書き換え・サニタイズ（UI スレッドの外で）をして、ページに出す（04 §7）。
    ''' 外部の画像は、設定（プレビュー。既定は読み込まない。05 §3 の Q8。M2-28）のときだけ読み込む。読み込みの途中で選択が変わったら、結果は出さない。
    ''' readPath は読むファイル（zip の中の文書は、取り出したファイル。変換の基準・表示は target のパス〔zip の中のパス〕。M4-108。Nothing なら target のパス）。
    ''' </summary>
    Private Async Sub LoadPreview(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False, Optional readPath As String = Nothing)
        Dim path As String = target.Path
        Dim source As String = If(readPath, path)
        _previewLoadingVersion = version
        Try
            ' 表示の時間を測る（01 §7.1。始点は読み込みの前〔選択後の待ちが終わった時点〕）
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim reader As New FileAttributesReader()
            ' クラウドのみのファイルは、利用者が「表示する（ダウンロードされます）」を押したときだけ読む（M2-37）
            Dim allowCloud As Boolean = AllowsCloudDownload(target)
            ' 表示の上限（設定。02 §6.1。M3-38）
            Dim limit As Long = AppServices.Settings.Preview.DisplayLimitBytes
            Dim work As Func(Of DocumentRead) = Function() DocumentReader.Read(source, reader, limit, allowCloudDownload:=allowCloud)
            ' 押して始めたダウンロードは、プレビューの 5 秒で打ち切らず、同じ場所のほかの読み込みも塞がない（M2 のレビュー）
            Dim result As GateResult(Of DocumentRead) =
                Await If(allowCloud, AppServices.PreviewReads.RunLongAsync(source, work, ReadGate.LongReadTimeout), AppServices.PreviewReads.RunAsync(source, work))
            Dim readMilliseconds As Double = RenderTiming.Since(started)
            If IsDisposed OrElse version <> _previewVersion Then Return
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    If KeepPreviewOnReload(version, path, Nothing) Then Return
                    ShowPreviewNotice(version, "時間内に読めませんでした（ネットワークの場所が応答しません）。", retry:=True)
                    Return
                Case GateOutcome.Busy
                    ' 同じ場所への前の読み込みが、まだ返っていない（待たずに知らせる。02 §6.1）
                    If KeepPreviewOnReload(version, path, ReloadFailureKind.Retry) Then Return
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            Dim read As DocumentRead = result.Value
            ' プレビューしないものは、理由を添えてファイル情報を出す（02 §6.1。クラウドのみなら「表示する〔ダウンロードされます〕」も。M2-37。ビューワで開くボタンは M2-39）
            Select Case read.Kind
                Case DocumentReadKind.TooLarge
                    ShowFileInfo(target, version, "大きいので、プレビューしません（" & SizeText.FormatTotal(read.Size) & "。プレビューは " & TextPreview.LimitText(limit) & " まで）。", canOpen:=True, canOpenInViewer:=True)
                    Return
                Case DocumentReadKind.CloudOnly
                    ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
                    Return
                Case DocumentReadKind.NotText
                    ShowFileInfo(target, version, "文字のファイルではないので、プレビューしません。", canOpen:=True)
                    Return
                Case DocumentReadKind.NotFile
                    ShowPreviewNotice(version, "ファイルではないので、プレビューしません。")
                    Return
            End Select
            Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
            Dim externalImages As Boolean = _previewExternalImages
            Dim converting As Long = Stopwatch.GetTimestamp()
            Dim token As Threading.CancellationToken = BeginPreviewConversion()
            Dim html As String = Await Task.Run(Function() MarkdownConverter.ToSafeHtml(read.Text, path, allowExternalImages:=externalImages, hardLineBreaks:=hardLineBreaks, cancellation:=token), token)
            Dim convertMilliseconds As Double = RenderTiming.Since(converting)
            If IsDisposed OrElse version <> _previewVersion Then Return
            ' 本文が参照する画像の判定（UNC の共有）に使うので、ページに出す前に設定する
            _previewFiles.DocumentPath = path
            _previewPage.Show(html, New RenderTiming(path, started, readMilliseconds, convertMilliseconds), keepScroll)
            _previewStamp = New FileStamp(read.Size, read.LastWriteTimeUtc)
            ' 本文検索の結果なら、語を強調して最初の一致へ移る（自動リロード・F5 では強調し直してスクロールは保つ。02 §3.9。M3-09a）
            RequestPreviewHighlight(path, version, scroll:=Not keepScroll)
            MarkPreviewComplete(version)
        Catch ex As OperationCanceledException
            ' 選択が替わって、変換を取り消した（新しい表示が出す）
        Catch ex As DocumentTooComplexException
            ShowPreviewNotice(version, "入れ子が深すぎるので、表示できません。")
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューで読めなかった: " & path & "（" & ex.GetType().Name & "）")
            If IsDisposed OrElse KeepPreviewOnReload(version, path, AutoReload.Classify(ex)) Then Return
            ShowPreviewNotice(version, "読めませんでした。" & DocumentReader.FailureText(ex, path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった: " & path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        Finally
            If _previewLoadingVersion = version Then _previewLoadingVersion = 0
        End Try
    End Sub

    ''' <summary>
    ''' テキスト・コードを出す（02 §6.1・§6.2。M2-32）。先頭 1MB までを読み（場所ごとの関所を通して、UI スレッドの外で）、改行をそろえて行を数え（UI スレッドの
    ''' 外で）、ページに渡す。強調表示の言語は拡張子で決め、256KB を超えたら色を付けない（ページの描画で、次の選択の表示を遅らせないため）。読み込みの途中で
    ''' 選択が変わったら、結果は出さない。readPath は読むファイル（zip の中のファイルは、取り出したファイル。M4-108。Nothing なら target のパス）。
    ''' </summary>
    Private Async Sub LoadTextPreview(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False, Optional readPath As String = Nothing)
        Dim path As String = target.Path
        Dim source As String = If(readPath, path)
        _previewLoadingVersion = version
        Try
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim reader As New FileAttributesReader()
            Dim allowCloud As Boolean = AllowsCloudDownload(target)
            ' 表示の上限（設定。02 §6.1。M3-38）。先頭からこの大きさまでを出す
            Dim limit As Integer = CInt(AppServices.Settings.Preview.DisplayLimitBytes)
            Dim work As Func(Of DocumentRead) = Function() DocumentReader.ReadHead(source, reader, limit, allowCloudDownload:=allowCloud)
            ' 押して始めたダウンロードは、プレビューの 5 秒で打ち切らず、同じ場所のほかの読み込みも塞がない（M2 のレビュー）
            Dim result As GateResult(Of DocumentRead) =
                Await If(allowCloud, AppServices.PreviewReads.RunLongAsync(source, work, ReadGate.LongReadTimeout), AppServices.PreviewReads.RunAsync(source, work))
            Dim readMilliseconds As Double = RenderTiming.Since(started)
            If IsDisposed OrElse version <> _previewVersion Then Return
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    If KeepPreviewOnReload(version, path, Nothing) Then Return
                    ShowPreviewNotice(version, "時間内に読めませんでした（ネットワークの場所が応答しません）。", retry:=True)
                    Return
                Case GateOutcome.Busy
                    If KeepPreviewOnReload(version, path, ReloadFailureKind.Retry) Then Return
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            Dim read As DocumentRead = result.Value
            Select Case read.Kind
                Case DocumentReadKind.CloudOnly
                    ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
                    Return
                Case DocumentReadKind.NotText
                    ShowFileInfo(target, version, "文字のファイルではないので、プレビューしません。", canOpen:=True)
                    Return
                Case DocumentReadKind.NotFile
                    ShowPreviewNotice(version, "ファイルではないので、プレビューしません。")
                    Return
            End Select
            Dim preparing As Long = Stopwatch.GetTimestamp()
            Dim prepared As Tuple(Of String, Integer) = Await Task.Run(
                Function()
                    Dim normalized As String = TextPreview.NormalizeNewlines(read.Text)
                    Return Tuple.Create(normalized, TextPreview.CountLines(normalized))
                End Function)
            Dim prepareMilliseconds As Double = RenderTiming.Since(preparing)
            If IsDisposed OrElse version <> _previewVersion Then Return
            Dim text As String = prepared.Item1
            Dim language As String = TextPreview.HighlightLanguage(path, text.Length)
            Dim highlightSkipped As Boolean = language Is Nothing AndAlso TextPreview.LanguageFor(path) IsNot Nothing
            _previewFiles.DocumentPath = Nothing
            _previewPage.ShowText(text, language, TextPreview.Describe(read.EncodingName, prepared.Item2), TextPreview.NoteFor(read.Truncated, read.Size, highlightSkipped, limit),
                                  New RenderTiming(path, started, readMilliseconds, prepareMilliseconds), keepScroll)
            _previewStamp = New FileStamp(read.Size, read.LastWriteTimeUtc)
            MarkPreviewComplete(version)
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューで読めなかった: " & path & "（" & ex.GetType().Name & "）")
            If IsDisposed OrElse KeepPreviewOnReload(version, path, AutoReload.Classify(ex)) Then Return
            ShowPreviewNotice(version, "読めませんでした。" & DocumentReader.FailureText(ex, path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった: " & path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        Finally
            If _previewLoadingVersion = version Then _previewLoadingVersion = 0
        End Try
    End Sub

    ''' <summary>
    ''' フォルダを選んだときのプレビュー（02 §6.1。M2-36）。中身を読み（場所ごとの関所を通して、UI スレッドの外で）、README.md があれば（設定で OFF に
    ''' できる）Markdown として出す（本文の画像・リンクは README の場所から解く）。README がない・クラウドのみ・読めない（大きい・文字でない・時間切れなど）
    ''' ときは、中身の一覧（一覧と同じ順の先頭 100 件）を出す（04 §9）。中身を読めなかったときは知らせを出す。
    ''' zip の中のフォルダは、目録から中身を作り、README は取り出してから読む（02 §5.6。M4-108。zip がクラウドのみなら README は取り出さない）。
    ''' </summary>
    Private Async Sub LoadFolderPreview(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False)
        Dim path As String = target.Path
        Dim archive As Core.Archives.ArchivePath = target.Archive
        ' 選択が替わったら取り消す印（zip の中のフォルダも、ふつうのフォルダも。取り消せないと、同じ場所の次のプレビューを関所が塞ぐ。B-EX-12 (i)。M4-324）
        Dim token As Threading.CancellationToken = BeginArchivePreview()
        Try
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim listing As GateResult(Of FolderContents)
            If archive IsNot Nothing Then
                Dim reader As New FileAttributesReader()
                listing = Await AppServices.PreviewReads.RunAsync(archive.ZipPath, Function() ListArchiveFolder(archive, reader), token)
            Else
                Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
                Dim enumerator As IDirectoryEnumerator = _enumerator
                ' 列挙の前に、選んだフォルダがほかの共有へのリンクでないか確かめる（04 §7.1。M4-365）。出るなら列挙せず（Nothing）、下で知らせる
                Dim shareCheck As New ShareLeaveCheck(New ReparseLinkProbe(), AddressOf ReparseLinkProbe.IsNetworkLocation)
                listing = Await AppServices.PreviewReads.RunAsync(path, Function() If(FolderLinkGuard.LeavesToAnotherShare(shareCheck, path), Nothing,
                    FolderContents.Load(enumerator, path, showHidden, token)), token)
                If listing.Outcome = GateOutcome.Completed AndAlso listing.Value Is Nothing Then
                    If IsDisposed OrElse version <> _previewVersion Then Return
                    ShowPreviewNotice(version, "このフォルダは、ほかの共有へのリンクです。自動では表示しません（開くには、フォルダへ移動してください）。")
                    Return
                End If
            End If
            If IsDisposed OrElse version <> _previewVersion Then Return
            Select Case listing.Outcome
                Case GateOutcome.TimedOut
                    ShowPreviewNotice(version, "時間内にフォルダを読めませんでした（ネットワークの場所が応答しません）。", retry:=True)
                    Return
                Case GateOutcome.Busy
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            Dim entries As IReadOnlyList(Of FileEntry) = listing.Value.Entries
            Dim readme As FileEntry = If(AppServices.Settings.Preview.ShowFolderReadme, FolderPreview.FindReadme(entries), Nothing)
            ' クラウドのみの README は読まない（ダウンロードさせない。04 §9）
            If readme IsNot Nothing AndAlso Not readme.IsCloudOnly Then
                Dim readmePath As String = IO.Path.Combine(path, readme.Name)
                Dim read As DocumentRead
                If archive IsNot Nothing Then
                    read = Await ReadArchiveReadmeAsync(archive.Child(readme.Name), token)
                Else
                    read = Await ReadReadmeAsync(readmePath)
                End If
                If IsDisposed OrElse version <> _previewVersion Then Return
                If read IsNot Nothing Then
                    Dim readMilliseconds As Double = RenderTiming.Since(started)
                    Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
                    Dim externalImages As Boolean = _previewExternalImages
                    Dim converting As Long = Stopwatch.GetTimestamp()
                    Dim html As String = Nothing
                    Try
                        html = Await Task.Run(Function() MarkdownConverter.ToSafeHtml(read.Text, readmePath, allowExternalImages:=externalImages, hardLineBreaks:=hardLineBreaks, cancellation:=token), token)
                    Catch ex As DocumentTooComplexException
                        ' 入れ子が深すぎる README は、中身の一覧にする
                        AppServices.Log.Write(LogLevel.Info, "プレビューで README を変換できなかった（入れ子が深すぎる）: " & readmePath)
                    End Try
                    If IsDisposed OrElse version <> _previewVersion Then Return
                    If html IsNot Nothing Then
                        _previewFiles.DocumentPath = readmePath
                        _previewPage.Show(html, New RenderTiming(readmePath, started, readMilliseconds, RenderTiming.Since(converting)), keepScroll)
                        MarkPreviewComplete(version)
                        Return
                    End If
                End If
            End If
            _previewFiles.DocumentPath = Nothing
            _previewPage.ShowFolder(FolderPreview.ListFor(path, entries), New RenderTiming(path, started, RenderTiming.Since(started), 0), keepScroll)
            MarkPreviewComplete(version)
        Catch ex As OperationCanceledException
            ' zip の中のフォルダで、選択が替わった（新しい表示が出す）
        Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is IO.InvalidDataException
            ' 見つからない・アクセス拒否・切断・zip として読めないなど（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューでフォルダを読めなかった: " & path & "（" & ex.GetType().Name & "）")
            ShowPreviewNotice(version, "フォルダを読めませんでした。" & DocumentReader.FailureText(ex, path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった: " & path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        End Try
    End Sub

    ''' <summary>
    ''' フォルダの README を読む（場所ごとの関所を通して）。読めない（時間切れ・前の読み込みが返っていない・大きい・文字でない・見つからない・アクセス拒否など）
    ''' ・空のときは Nothing（呼び出し側は中身の一覧を出す）。
    ''' </summary>
    Private Shared Async Function ReadReadmeAsync(readmePath As String) As Task(Of DocumentRead)
        Try
            Dim reader As New FileAttributesReader()
            ' 表示の上限（設定。UI スレッドで読む〔最初の Await の前〕。M3-38）
            Dim limit As Long = AppServices.Settings.Preview.DisplayLimitBytes
            ' リンクを通ってほかの共有へ出る README は自動では読まない（関所の中で、属性を読む前に確かめる。04 §7.1。M4-288）
            Dim folder As String = IO.Path.GetDirectoryName(readmePath)
            Dim shareCheck As New ShareLeaveCheck(New ReparseLinkProbe(), AddressOf ReparseLinkProbe.IsNetworkLocation)
            Dim result As GateResult(Of DocumentRead) =
                Await AppServices.PreviewReads.RunAsync(readmePath, Function() If(shareCheck.LeavesToAnotherShare(folder, readmePath), Nothing,
                                                                                  DocumentReader.Read(readmePath, reader, limit, allowCloudDownload:=False)))
            If result.Outcome = GateOutcome.Completed AndAlso result.Value Is Nothing Then
                AppServices.Log.Write(LogLevel.Info, "プレビューで README を読まなかった（ほかの共有へ出る）: " & readmePath)
                Return Nothing
            End If
            If result.Outcome <> GateOutcome.Completed OrElse result.Value.Kind <> DocumentReadKind.Read Then Return Nothing
            ' 空・空白だけの README は出さない（中身の一覧にする）
            If Not FolderPreview.ShowsReadme(result.Value.Text) Then Return Nothing
            Return result.Value
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            AppServices.Log.Write(LogLevel.Info, "プレビューで README を読めなかった: " & readmePath & "（" & ex.GetType().Name & "）")
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' 画像を出す（02 §6.2。M2-33）。表示中のファイル自体の URL を発行し、ページが <c>&lt;img&gt;</c> で読む（配信は場所ごとの関所を通して、UI スレッドの
    ''' 外で読む。<see cref="LocalFileServer"/>）。クラウドのみ（一覧・索引の属性）・64MB を超える画像は読まず、理由を添えてファイル情報を出す
    ''' （配信の側でも、読む前に属性を見直して断る）。readPath は配信するファイル（zip の中の画像は、取り出したファイル。M4-108。Nothing なら target のパス）。
    ''' </summary>
    Private Sub ShowImagePreview(target As PreviewTarget, version As Integer, Optional readPath As String = Nothing)
        Dim allowCloud As Boolean = AllowsCloudDownload(target)
        If target.IsCloudOnly AndAlso Not allowCloud Then
            ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
            Return
        End If
        If target.Size > ImagePreview.MaxBytes Then
            ShowFileInfo(target, version, ImagePreview.TooLargeNote(target.Size), canOpen:=True)
            Return
        End If
        _previewFiles.DocumentPath = Nothing
        ForgetFailedView(target.Path)
        Dim url As String = _previewFiles.View.Issue(If(readPath, target.Path), allowCloud)
        _previewPage.ShowImage(url, ImagePreview.Describe(target.Path, target.Size), ImagePreview.HasPixelSize(target.Path),
                               New RenderTiming(target.Path, Stopwatch.GetTimestamp(), 0, 0))
        ' 表示した版（一覧の値。自動リロードなら、読み直しを決めたときに確かめた属性から作り直した対象の値。M2-44a）
        _previewStamp = New FileStamp(target.Size, target.LastWriteTimeUtc)
        MarkPreviewComplete(version)
    End Sub

    ''' <summary>
    ''' PDF を出す（02 §6.2。M2-34）。表示中のファイル自体の URL を発行して WebView2 をそこへ遷移させ、内蔵のビューアで出す（配信は場所ごとの関所を
    ''' 通して、UI スレッドの外で読む）。クラウドのみ（一覧・索引の属性）・256MB を超える PDF は読まず、理由を添えてファイル情報を出す。ほかのものを
    ''' 出すときは、ページが入れ物へ戻る（<see cref="MarkdownPage.TemplateUri"/>）。readPath は配信するファイル（zip の中の PDF は、取り出したファイル。M4-108）。
    ''' </summary>
    Private Sub ShowPdfPreview(target As PreviewTarget, version As Integer, Optional readPath As String = Nothing)
        Dim allowCloud As Boolean = AllowsCloudDownload(target)
        If target.IsCloudOnly AndAlso Not allowCloud Then
            ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
            Return
        End If
        If target.Size > PdfPreview.MaxBytes Then
            ShowFileInfo(target, version, PdfPreview.TooLargeNote(target.Size), canOpen:=True)
            Return
        End If
        _previewFiles.DocumentPath = Nothing
        ForgetFailedView(target.Path)
        Dim url As String = _previewFiles.View.Issue(If(readPath, target.Path), allowCloud)
        _previewPage.ShowDocument(url, New RenderTiming(target.Path, Stopwatch.GetTimestamp(), 0, 0))
        _previewStamp = New FileStamp(target.Size, target.LastWriteTimeUtc)
        MarkPreviewComplete(version)
    End Sub

    ''' <summary>続けて読み込めなかったかを見るための、最後に読み込めなかった画像・PDF のパス（M2-33・M2-34）。</summary>
    Private _failedView As String

    ''' <summary>path と違うものの失敗は忘れる（画像・PDF を出すときに呼ぶ）。</summary>
    Private Sub ForgetFailedView(path As String)
        If Not String.Equals(_failedView, path, StringComparison.OrdinalIgnoreCase) Then _failedView = Nothing
    End Sub

    ''' <summary>
    ''' 出している画像・PDF を読み込めなかった。今の選択のものか（kind の種類で、選択が変わっていない）を確かめ、続けての失敗でなければ True を返す
    ''' （一時的な理由〔場所が応答しない・前の読み込みが返っていない〕もありうるので、選択の通知で出し直す。M2-29 の Markdown と同じ。同じものが続けて
    ''' 読み込めなかったとき〔壊れているなど〕は、フォルダの変更の監視の通知のたびに読み直してちらつかないように、出し直さない。F5 では、いつでも出し直す）。
    ''' </summary>
    Private Function NoteViewFailure(kind As PreviewKind, ByRef isCurrent As Boolean) As Boolean
        isCurrent = Not IsDisposed AndAlso _shownTarget IsNot Nothing AndAlso _shownTarget.Kind = kind AndAlso _previewTarget.SameAs(_shownTarget)
        If Not isCurrent Then Return False
        Dim path As String = _shownTarget.Path
        AppServices.Log.Write(LogLevel.Info, "プレビューで" & If(kind = PreviewKind.Pdf, " PDF ", "画像") & "を読み込めなかった: " & path)
        If String.Equals(_failedView, path, StringComparison.OrdinalIgnoreCase) Then Return False
        _failedView = path
        Return True
    End Function

    ''' <summary>出している画像を、ページが読み込めなかった（M2-33。壊れている・読めない・場所が応答しないなど。ページは、その旨を出している）。</summary>
    Private Sub OnPreviewImageFailed()
        Dim isCurrent As Boolean
        If Not NoteViewFailure(PreviewKind.Image, isCurrent) Then Return
        _previewRetry = True
        _shownTarget = Nothing
    End Sub

    ''' <summary>出している PDF を読み込めなかった（M2-34。読めない・ほかのアプリが使用中・場所が応答しないなど）。知らせを出す。</summary>
    Private Sub OnPreviewDocumentFailed()
        Dim isCurrent As Boolean
        Dim retry As Boolean = NoteViewFailure(PreviewKind.Pdf, isCurrent)
        If Not isCurrent Then Return
        ShowPreviewNotice(_previewVersion, "PDF を表示できませんでした（読めない、ほかのアプリが使用中、場所が応答しない、など）。F5 で読み直します。", retry)
    End Sub

    ''' <summary>
    ''' 今の読み込みのときだけ、知らせを出す（本文の画像の判定の基準は外す）。retry は一時的な失敗のとき True（同じ項目を選んだままでも、次の選択の通知で
    ''' 読み直す）。
    ''' </summary>
    Private Sub ShowPreviewNotice(version As Integer, text As String, Optional retry As Boolean = False)
        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing Then Return
        ' 待っているファイル情報があれば、出さない（M4-134）
        _previewShowSerial += 1
        _previewRetry = retry
        ' 一時的に読めなかったときは、出せていないことにする（同じ項目へ戻したときにも、また読む）
        If retry Then _shownTarget = Nothing
        _previewFiles.DocumentPath = Nothing
        _previewStamp = Nothing
        _previewPage.ShowNotice(text)
        MarkPreviewComplete(version)
    End Sub

    ''' <summary>ウィンドウを閉じるときに、アイドルの待ちを外す（閉じた後に用意し始めないように）。</summary>
    Private Sub CancelPreviewInitialization()
        RemoveHandler Application.Idle, AddressOf InitializePreviewOnIdle
        ' 検索の空打ちの待ちも外す（閉じたウィンドウを、次のアイドルまで持ち続けない。M3-00d）
        RemoveHandler Application.Idle, AddressOf WarmUpSearchOnIdle
        ' 選択後の待ちも取り消す（閉じた後に出さない）
        _previewScheduler.Cancel()
        ' zip から取り出しているプレビューもやめる（M4-108）
        CancelArchivePreview()
        CancelPreviewConversion()
        ' OS のプレビューハンドラの表示を終えて、ハンドラ専用のスレッドを終える（M4-134）
        DisposeHandlerHost()
    End Sub

    ' ---- 表示中のファイルの自動リロード（02 §7.4・§8、04 §4.4。M2-44a。監視と知らせのまとめは DocumentReloadWatcher。M3-00f） ----

    ''' <summary>
    ''' 表示中のファイル（中身を出す種類のとき）の知らせのまとめと、検索結果で表示した項目のフォルダの監視（Load で作る）。フォルダ表示では、表示中のフォルダの
    ''' 監視の知らせを渡す（<see cref="DocumentReloadWatcher.Notify"/>）。
    ''' </summary>
    Private _previewReload As DocumentReloadWatcher

    ''' <summary>
    ''' 出している中身の版（大きさと更新日時。中身を出していない〔ファイル情報・知らせ・読み込み中〕なら Nothing）。知らせを受けたら、版が変わったときだけ
    ''' 読み直す（表示中のフォルダの監視は属性の変化も知らせるので、クラウドのみ⇔ローカルの切り替わりなどでは読み直さない）。
    ''' </summary>
    Private _previewStamp As FileStamp

    ''' <summary>自動リロードで始めた読み込みの版（その読み込みで読めなかったら、前の表示を残す）。</summary>
    Private _previewAutoVersion As Integer

    ''' <summary>Markdown・テキストを読み込んでいる版（読み込み中でなければ 0。その間は自動リロードを待たせる）。</summary>
    Private _previewLoadingVersion As Integer

    ''' <summary>自動リロードの監視を作る（Load で 1 回。Markdown・テキストの読み込みの間は、読み直しを待たせる）。</summary>
    Private Sub CreatePreviewReloadWatcher()
        _previewReload = New DocumentReloadWatcher(Me, PreviewReloadTimer, "プレビュー", Function() _previewLoadingVersion <> 0)
        AddHandler _previewReload.ReloadDue, AddressOf PreviewReload_ReloadDue
    End Sub

    ''' <summary>中身を出して自動リロードする種類（Markdown・テキスト・画像・PDF）。</summary>
    Private Shared Function IsReloadable(target As PreviewTarget) As Boolean
        Select Case target.Kind
            Case PreviewKind.Markdown, PreviewKind.Text, PreviewKind.Image, PreviewKind.Pdf
                Return True
        End Select
        Return False
    End Function

    ''' <summary>
    ''' 出すものに合わせて、知らせを受けるファイルを替える（04 §4.4）。フォルダ表示では、表示中のフォルダの監視の知らせを使い、新たに監視を張らない。検索結果では、
    ''' 表示した項目のフォルダが表示中のフォルダでなければ、そのフォルダの監視を 1 つだけ張る（選択後の待ちの後に呼ばれるので、↑↓ のたびには張り直さない。
    ''' 未接続のルートの中の項目〔読まない〕と、張れなかった場所・応答しない場所では張らない）。
    ''' </summary>
    Private Sub WatchPreview(target As PreviewTarget)
        ' zip の中の項目は見張らない（zip が変わったら、F5 で取り出し直す。M4-108）
        Dim path As String = If(IsReloadable(target) AndAlso target.Archive Is Nothing, target.Path, Nothing)
        _previewReload.SetDocument(path)
        If path Is Nothing Then Return
        Dim folder As String = FolderPath.GetParent(path)
        If folder Is Nothing Then Return
        ' 名前を変える・移す・消す途中のフォルダの下には張らない（Windows が祖先の名前の変更を断るため。02 §4.1。M4-159）
        If Not ActivePane.IsShowingResults OrElse String.Equals(folder, ActivePane.WatchedPath, StringComparison.OrdinalIgnoreCase) OrElse IsRelocating(folder) Then
            _previewReload.StopWatching()
            Return
        End If
        _previewReload.Watch(folder)
    End Sub

    ''' <summary>
    ''' まとめた知らせを読む（読み込み中なら、部品が終わるまで待たせている）。中身を出しているとき（版を覚えている）だけ、版を確かめ（場所ごとの関所を通して、
    ''' UI スレッドの外で）、変わっていたら見えている位置を保って読み直す。選択後の待ちの間（別の項目へ移る途中）なら読まない。
    ''' </summary>
    Private Async Sub PreviewReload_ReloadDue(sender As Object, e As EventArgs)
        Try
            Dim target As PreviewTarget = _shownTarget
            Dim path As String = _previewReload.Document
            Dim shown As FileStamp = _previewStamp
            If IsDisposed OrElse Not _previewReady OrElse target Is Nothing OrElse path Is Nothing OrElse shown Is Nothing OrElse
               Not String.Equals(target.Path, path, StringComparison.OrdinalIgnoreCase) OrElse Not _previewTarget.SameAs(target) Then Return
            Dim version As Integer = _previewVersion
            Dim current As FileEntry = Nothing
            Try
                Dim reader As New FileAttributesReader()
                Dim result As GateResult(Of FileEntry) = Await AppServices.PreviewReads.RunAsync(path, Function() reader.GetEntry(path))
                If IsDisposed OrElse version <> _previewVersion Then Return
                If result.Outcome = GateOutcome.Completed Then
                    current = result.Value
                    ' 中身の変わらない知らせ（属性だけの変化など）
                    If FileStamp.For(current).SameAs(shown) Then Return
                End If
            Catch ex As Exception When LocationChecker.IsExpected(ex)
                ' 見つからないなど。読み直して、その旨を出す
                If IsDisposed OrElse version <> _previewVersion Then Return
            End Try
            AutoReloadPreview(current)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューの自動リロードに失敗した", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 表示中のものを、見えている位置を保って読み直す（自動リロード）。entry は確かめた項目（わからなければ Nothing）で、あれば、その大きさ・更新日時・
    ''' クラウドのみかで出すものを作り直す（画像・PDF は一覧の値で大きさの上限・クラウドのみを判定するため）。版（_previewStamp）は、
    ''' 中身を出せたときに進める（読めずに前の表示を残したときは、前の版のまま。次の知らせで、また読みに行く）。
    ''' </summary>
    Private Sub AutoReloadPreview(entry As FileEntry)
        Dim target As PreviewTarget = _previewTarget
        If entry IsNot Nothing AndAlso Not entry.IsDirectory Then
            Dim refreshed As PreviewTarget = PreviewTarget.ForItem(target.Path, False, entry.Size, entry.LastWriteTimeUtc, AppServices.Settings.General.MarkdownExtensions,
                                                                   isCloudOnly:=entry.IsCloudOnly, textExtensions:=AppServices.Settings.Preview.TextExtensions,
                                                                   hasHandler:=HandlerLookup())
            If refreshed.SameAs(target) Then target = refreshed
        End If
        AppServices.Log.Write(LogLevel.Debug, "プレビュー: 表示中のファイルが変わったので読み直す: " & target.Path)
        _previewRetry = False
        _previewVersion += 1
        _previewAutoVersion = _previewVersion
        _previewTarget = target
        ShowPreviewTarget(target, _previewVersion, keepScroll:=True)
    End Sub

    ''' <summary>
    ''' 自動リロードの読み込みで読めなかったときに、前の表示を残すか（02 §7.4）。kind が Retry（共有違反など）なら、間を置いてやり直しを予約して True。
    ''' Nothing（応答しない場所）なら、何もせずに True。それ以外（見つからない・やり直しても変わらない）と、自動リロードでない読み込みは False（知らせを出す）。
    ''' </summary>
    Private Function KeepPreviewOnReload(version As Integer, path As String, kind As ReloadFailureKind?) As Boolean
        If version <> _previewAutoVersion OrElse version <> _previewVersion Then Return False
        If Not kind.HasValue Then
            AppServices.Log.Write(LogLevel.Info, "プレビューの自動リロードで、時間内に読めなかったので、前の表示を残す: " & path)
            MarkPreviewComplete(version)
            Return True
        End If
        If kind.Value <> ReloadFailureKind.Retry Then Return False
        MarkPreviewComplete(version)
        RetryPreviewReload(version, path)
        Return True
    End Function

    ''' <summary>間を置いて、<see cref="AutoReload.RetryCount"/> 回までやり直す。だめなら前の表示を残す。待つ間に別の読み込みが始まったら、やり直さない。</summary>
    Private Async Sub RetryPreviewReload(version As Integer, path As String)
        Dim retry As Boolean = Await _previewReload.WaitForRetryAsync()
        If IsDisposed Then Return
        If Not retry Then
            AppServices.Log.Write(LogLevel.Info, "プレビューの自動リロードで、やり直しても読めなかったので、前の表示を残す: " & path)
            Return
        End If
        If version <> _previewVersion OrElse _shownTarget Is Nothing OrElse Not _previewTarget.SameAs(_shownTarget) Then Return
        AutoReloadPreview(Nothing)
    End Sub


    ' ---- 本文検索の結果のプレビューの強調（02 §3.9 の「プレビューペイン」。M3-09a） ----

    ''' <summary>プレビューで強調する本文検索の語（強調しなければ Nothing）と、その読み込みの番号・最初の一致へスクロールするか。</summary>
    Private _previewBodyTerms As String()
    Private _previewBodyVersion As Integer
    Private _previewBodyScroll As Boolean

    ''' <summary>
    ''' プレビューに出した Markdown が、本文検索の結果の行（選んでいる行）なら、語の強調のために本文の文字を頼む（届いたら照合して強調する）。
    ''' そうでなければ、強調しない。
    ''' </summary>
    Private Sub RequestPreviewHighlight(path As String, version As Integer, scroll As Boolean)
        _previewBodyTerms = Nothing
        If _previewPage Is Nothing OrElse Not ActivePane.IsShowingResults OrElse ActivePane.ShowingCandidates OrElse ActivePane.ShownFullTextQuery Is Nothing OrElse ActivePane.List.SelectedIndices.Count <> 1 Then Return
        Dim index As Integer = ActivePane.List.SelectedIndices(0)
        If index < 0 OrElse index >= ActivePane.ResultRows.Count Then Return
        Dim row As Core.Search.SearchResultRow = ActivePane.ResultRows(index)
        If row.DocumentId <= 0 OrElse Not String.Equals(row.FullPath, path, StringComparison.OrdinalIgnoreCase) Then Return
        Dim terms As String() = ActivePane.ShownFullTextQuery.HighlightTerms.Where(Function(term) Not String.IsNullOrWhiteSpace(term)).ToArray()
        If terms.Length = 0 Then Return
        _previewBodyTerms = terms
        _previewBodyVersion = version
        _previewBodyScroll = scroll
        _previewPage.RequestFindText()
    End Sub

    ''' <summary>プレビューの本文の文字が届いた（ページから。WebView2 のイベントの中なので、後に回す）。</summary>
    Private Sub PreviewFindTextLater(text As PageFindText)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() OnPreviewFindText(text)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' 本文の文字で、本文検索の語の一致を UI スレッドの外で集めてまとめ、プレビューで強調する（一致がなければ、知らせずに先頭のまま。02 §3.9）。
    ''' 待っている間に別の項目を出したら、強調しない。
    ''' </summary>
    Private Async Sub OnPreviewFindText(text As PageFindText)
        Try
            Dim terms As String() = _previewBodyTerms
            Dim version As Integer = _previewBodyVersion
            If IsDisposed OrElse terms Is Nothing OrElse _previewPage Is Nothing OrElse text.Sequence <> _previewPage.Sequence OrElse version <> _previewVersion Then Return
            Dim normalizer As New Core.Search.TextNormalizer(AppServices.Settings.Search.UnifyKana)
            Dim matches As List(Of Core.Search.TextRange) = Await Task.Run(Function() New PageFind(text.Text, text.Sequence, normalizer).FindAll(terms))
            If IsDisposed OrElse _previewBodyTerms IsNot terms OrElse version <> _previewVersion OrElse text.Sequence <> _previewPage.Sequence Then Return
            If matches.Count = 0 Then Return
            _previewPage.ShowFindHits(text.Sequence, text.Text.Length, matches, 0, _previewBodyScroll)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューで本文検索の語を強調できなかった", ex)
        End Try
    End Sub

End Class
