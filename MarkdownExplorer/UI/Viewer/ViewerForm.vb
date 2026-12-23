Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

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

    ''' <summary>最初に出す文書で強調する本文検索の語（本文検索の結果から開いたとき。開く前に設定する。M3-09）。</summary>
    Friend Property InitialHighlightTerms As IReadOnlyList(Of String)

    ''' <summary>最初に開くフォルダ（文書の代わりに。開く前に設定する。02 §7.3。M4-101）。</summary>
    Friend Property InitialFolder As String

    ''' <summary>
    ''' 最初に出す文書が zip の中なら、zip から取り出して読むか（開く前に設定する）。起動の引数の文書は False（zip の中のパスは、見つからないパスと同じに
    ''' 扱う。02 §5.6。M4-108a）。
    ''' </summary>
    Friend Property InitialAllowsArchive As Boolean = True

    ''' <summary>
    ''' zip の中として読まないパス（起動の引数で渡された。見つからないパスと同じに扱う。02 §5.6。M4-108a）。戻る・進む・F5 でも読まない。アプリの中から
    ''' 同じパスを開き直したら外す。
    ''' </summary>
    Private ReadOnly _archiveRefused As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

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

    ''' <summary>
    ''' 本文を出せる（案内を出していない）。使い回すビューワを選ぶときに見る（M2-39）。未保存の変更がある・保存しているビューワは使い回さない（後ろのビューワから
    ''' 確かめが出て、開こうとした文書の話と取り違えないように。02 §7.3・§7.7）。
    ''' </summary>
    Friend ReadOnly Property CanShowDocuments As Boolean
        Get
            Return Not _guideShown AndAlso Not IsDisposed AndAlso Not IsEditDirty AndAlso _saveTask Is Nothing
        End Get
    End Property

    ''' <summary>本文の代わりに出す案内（Load で作る。M3-00f）。</summary>
    Private _webViewGuide As WebViewGuide

    ''' <summary>本文のリンクの振り分け（Load で作る。M3-00f）。</summary>
    Private _links As DocumentLinkRouter

    ''' <summary>ファイルパネルと目次パネルの幅（96 DPI での値。DPI が変わったときに合わせ直す）。</summary>
    Private _logicalFilePanelWidth As Integer
    Private _logicalTocWidth As Integer

    ''' <summary>分割の位置を DPI に合わせている途中（その間の位置の変化は、利用者の変更として覚えない）。</summary>
    Private _applyingDpiLayout As Boolean

    ''' <summary>DPI の合わせを始めたか（Load の後）。</summary>
    Private _layoutReady As Boolean

    ''' <summary>
    ''' zip の中かが分かった文書（最後に読み込みを終えたもの）と、その zip の中の場所（zip の中でなければ Nothing。02 §5.6。M4-108a）。表示中の文書が
    ''' zip の中かは、読み込む前はパスの形で、読み込んだ後はこれで見る（<see cref="CurrentInZip"/>）。
    ''' </summary>
    Private _preparedPath As String
    Private _preparedArchive As ArchivePath

    ''' <summary>デザイナのヒント（外部エディタ・編集モードのボタン。zip の中の文書では「編集できません」に替え、ほかの文書で戻す。M4-108a）。</summary>
    Private _editorToolTip As String
    Private _editModeToolTip As String

    ''' <summary>デザイナのヒントを Load で控えたか（控える前は、ボタンを zip の中の文書に合わせない）。</summary>
    Private _archiveUiReady As Boolean

    ''' <summary>
    ''' 表示中の文書が zip の中か（閲覧だけ。編集モード・外部エディタ・自動リロードを使わない。02 §5.6。M4-108a）。読み込む前は、パスの形で zip の中で
    ''' ありうるか（途中の要素の名前が .zip で終わる）を見る（名前が .zip のフォルダの中の文書は、読み込むまで zip の中として扱う）。
    ''' </summary>
    Private ReadOnly Property CurrentInZip As Boolean
        Get
            Dim path As String = _history.Current
            If path Is Nothing Then Return False
            If String.Equals(path, _preparedPath, StringComparison.OrdinalIgnoreCase) Then Return _preparedArchive IsNot Nothing
            Return ArchiveDocument.MayBeInZip(path)
        End Get
    End Property

    ''' <summary>
    ''' 外部エディタのボタンを押せるか・編集のボタンのヒントを、表示中の文書に合わせる（zip の中の文書は押せなくし、ヒントに「編集できません」と出す。
    ''' 編集モードのボタンを押せるかは <see cref="CanEnterEditMode"/>。02 §5.6。M4-108a）。
    ''' </summary>
    Private Sub UpdateArchiveUi()
        If Not _archiveUiReady Then Return
        Dim inZip As Boolean = CurrentInZip
        Dim editorEnabled As Boolean = _history.Current IsNot Nothing AndAlso Not inZip
        If EditButton.Enabled <> editorEnabled Then EditButton.Enabled = editorEnabled
        Dim editorTip As String = If(inZip, ArchiveDocument.ReadOnlyText, _editorToolTip)
        If EditButton.ToolTipText <> editorTip Then EditButton.ToolTipText = editorTip
        Dim modeTip As String = If(inZip, ArchiveDocument.ReadOnlyText, _editModeToolTip)
        If EditModeButton.ToolTipText <> modeTip Then EditModeButton.ToolTipText = modeTip
    End Sub

    ''' <summary>ファイルパネルの字下げ（96 DPI での値。03 §4、M4-09）。</summary>
    Private Const FileTreeIndent As Integer = 12

    ''' <summary>ハンドルを作り直したら（DPI の変更など）、テーマを当て直す。</summary>
    Private Sub FileTree_HandleCreated(sender As Object, e As EventArgs) Handles FileTree.HandleCreated
        TreeViewStyle.Apply(FileTree)
    End Sub

    Private Sub ViewerForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        _editorToolTip = EditButton.ToolTipText
        _editModeToolTip = EditModeButton.ToolTipText
        _archiveUiReady = True
        ' 画面のフォント（02 §10、M4-12）。編集のメニューはコントロールに結び付けずに出すので、足しておく（M4-124）
        UiFonts.AddMenu(Me, EditMenu)
        UiFonts.Apply(Me)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
        ' デザイナの分割の位置は 96 DPI での値。フォームの自動拡大（AutoScaleMode.Dpi）はこれを広げないので、ここで合わせる（ExplorerForm と同じ。04 §1）
        _logicalFilePanelWidth = MainSplit.SplitterDistance
        _logicalTocWidth = ContentSplit.Panel2.Width
        RestoreWindowState()
        _layoutReady = True
        ApplyDpiLayout()
        ' ファイルパネルのツリーを標準エクスプローラの見た目にする（字下げは ApplyDpiLayout で合わせる。03 §4、M4-09）
        TreeViewStyle.Apply(FileTree)
        ' ファイルパネル・目次の項目のヒント（パス・見出し）が消えずに残らないようにする（エクスプローラのサイドバーと同じ。M4-232a）
        _fileTips = New TreeToolTipGuard(FileTree, Me)
        _tocTips = New TreeToolTipGuard(TocTree, Me)
        ShowStatus(ViewerStatus.Empty)
        CreateReloadWatcher()
        _webViewGuide = New WebViewGuide(ViewerGuidePanel, ViewerView, ViewerRuntimeLabel, ViewerRuntimeLink, ViewerFailedLabel, ViewerStoppedLabel,
                                         Sub(text) MessageLabel.PlainText = text)
        _links = New DocumentLinkRouter(Me, "ビューワ", Function() If(_files Is Nothing, Nothing, _files.DocumentPath), Sub(text) MessageLabel.PlainText = text,
                                        AddressOf OpenLink)
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then AddHandler service.Loaded, AddressOf IndexService_Loaded
        ' 外部の画像を読み込むかは、ここで決めた値を、テンプレート（CSP）とサニタイズの両方に使う（M2-28。最初の文書の変換を先に始めるので、ここで決める）
        _externalImages = AppServices.Settings.Viewer.LoadExternalImages
        If Not String.IsNullOrEmpty(InitialDocument) Then
            If Not InitialAllowsArchive Then _archiveRefused.Add(InitialDocument)
            _history.Navigate(InitialDocument)
            _pendingFragment = InitialFragment
            _pendingBodyTerms = InitialHighlightTerms
            ' 本文の WebView2 を用意している間に、読み込みと変換を進めておく（04 §10、M2-57）
            _prefetchPath = InitialDocument
            _prefetch = PrepareAsync(InitialDocument, reloading:=False, Threading.CancellationToken.None)
        ElseIf Not String.IsNullOrEmpty(InitialFolder) Then
            ' フォルダを開いた（ファイルパネルを先に読み始め、最初の文書は読み終えたときに決める。02 §7.3。M4-101）
            StartFolder(InitialFolder)
            AppServices.RecordUsage(InitialFolder, True)
        End If
        ShowCurrentHeader()
        InitializeViewer()
    End Sub

    ''' <summary>
    ''' 文書を開く（02 §7.3。M2-39）。履歴に積み（今の文書と同じなら積まずに読み直す）、本文に出す。本文の WebView2 を用意する前なら、用意できたときに出す。
    ''' fragment は、描いた後にスクロールする見出し（リンクの # の後。M2-40）。allowArchive が False（起動の引数）なら、zip の中のパスは見つからないパスと
    ''' 同じに扱う（02 §5.6。M4-108a）。recordUsage が True なら、実際に開くときに利用として数える（編集モードの未保存の確かめでキャンセルしたら数えない。
    ''' M4-329）。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Sub OpenDocument(path As String, Optional fragment As String = Nothing, Optional highlightTerms As IReadOnlyList(Of String) = Nothing,
                            Optional allowArchive As Boolean = True, Optional recordUsage As Boolean = False)
        If String.IsNullOrEmpty(path) OrElse IsDisposed Then Return
        ' 編集モードなら、未保存の変更を確かめ、編集モードを終えてから開く（02 §7.7）
        If _edit IsNot Nothing Then
            AfterLeavingEditMode(Sub() OpenDocument(path, fragment, highlightTerms, allowArchive, recordUsage))
            Return
        End If
        If allowArchive Then
            _archiveRefused.Remove(path)
        Else
            _archiveRefused.Add(path)
        End If
        _history.Navigate(path)
        If recordUsage Then AppServices.RecordUsage(path, False)
        _pendingFragment = fragment
        ' 本文検索の結果から開いたなら、その語を強調する。ほかの開き方（リンク・ファイルパネル・Ctrl+P）では強調を消す（02 §3.9。M3-09）
        _pendingBodyTerms = highlightTerms
        ShowCurrent()
    End Sub

    ''' <summary>
    ''' 履歴の今の文書を出す（見出し・戻る・進むを合わせ、本文を読み込む）。newDocument が False（本文の WebView2 を用意し終えて、用意する前に開いた文書を
    ''' 出す）なら、別の文書を表示し始めたとは数えない（用意する前にキーやフォルダで開いた文書の、3 秒表示してからの利用の数えを取り消さない。M4-101）。
    ''' </summary>
    Private Sub ShowCurrent(Optional newDocument As Boolean = True)
        If newDocument Then
            ' 別の文書を表示するので、ファイルパネルの選択も、読み込んだら表示中の文書に合わせる（利用者が動かしていても）。キーで選んで待っているものは
            ' やめる（02 §7.2。M4-100。本文を用意して、用意する前に開いた文書を出すときは、開いたときに済んでいるので、その後に動かした選択を引き戻さない）
            _panelSyncedMoves = _panelUserMoves
            _panelBrowse.Cancel()
            _documentShownVersion += 1
        End If
        ShowCurrentHeader()
        Dim path As String = _history.Current
        If path Is Nothing Then
            ' 文書がない（フォルダを開いて、出す文書がなかった）。本文を用意できたら知らせを出す（02 §7.3。M4-101）
            If _viewerReady AndAlso _folderNotice IsNot Nothing Then _page.ShowNotice(_folderNotice)
            Return
        End If
        ' 別の文書を出すので、フォルダを開いたときの最初の文書は決めない・知らせは出さない・選んだ文書は選び直さない（02 §7.3。M4-101。本文を用意して、
        ' 用意する前に開いた文書を出すときは、その後にフォルダを開いていればそちらを続ける）
        If newDocument Then
            _folderStart = Nothing
            _folderNotice = Nothing
            _folderPick = Nothing
        End If
        If Not _viewerReady Then Return
        Dim fragment As String = _pendingFragment
        _pendingFragment = Nothing
        ' 本文検索の強調は、その語で開いた文書のときだけ（戻る・進むで別の文書を出したら消し、戻っても出し直さない。02 §3.9）
        SetBodyTerms(_pendingBodyTerms)
        _pendingBodyTerms = Nothing
        LoadDocument(path, fragment:=fragment)
    End Sub

    ''' <summary>題名・パス・戻る／進むのボタンを、履歴の今の文書に合わせる。</summary>
    Private Sub ShowCurrentHeader()
        Dim path As String = _history.Current
        BackButton.Enabled = _history.CanGoBack
        ForwardButton.Enabled = _history.CanGoForward
        ' 文書がない間（フォルダを開いて、出す文書がなかった。02 §7.3。M4-101）は、文書に対するボタンを押せなくする（外部エディタのボタンは、zip の中の
        ' 文書でも押せなくする。UpdateEditUi から UpdateArchiveUi で。M4-108a）
        LocateButton.Enabled = path IsNot Nothing
        ShowTitle()
        If path IsNot Nothing Then PathLabel.ToolTipText = path & vbCrLf & "クリックでパスをコピー（Ctrl+Shift+C）"
        UpdateEditUi()
        FitPathLabel()
    End Sub

    ''' <summary>
    ''' 題は文書の名前とアプリの名前・版（03 §4。M4-29）。編集モードで未保存の変更がある間は、名前の前に「*」を付ける（02 §7.7）。
    ''' </summary>
    Private Sub ShowTitle()
        Dim path As String = _history.Current
        If path Is Nothing Then
            Text = Core.Startup.AppTitle.Format("ビューワ", My.Application.Info.Version)
        Else
            Text = Core.Startup.AppTitle.Format(If(IsEditDirty, "*", "") & If(FolderPath.GetName(path), path), My.Application.Info.Version)
        End If
    End Sub

    ''' <summary>
    ''' ツールバーのパスの欄を、ほかの項目の残りの幅いっぱいにし（後ろの編集・場所を開く・配色・パネルを右端へ寄せる）、パスは幅に合わせて先頭を省略して出す
    ''' （長いパスで右のボタンを隠さない。M2-38 のレビュー）。全体はツールチップに出す。右のボタンを右寄せ（Alignment.Right）にしないのは、.NET Framework の
    ''' ToolStrip では、右寄せの 2 つ目からが UI Automation の木で辿れず、画面の読み上げで届かないため（M3-00m）。
    ''' </summary>
    Private Sub FitPathLabel()
        Dim others As Integer = 0
        For Each item As ToolStripItem In ViewerToolStrip.Items
            If item IsNot PathLabel AndAlso item.Available Then others += item.Width + item.Margin.Horizontal
        Next
        ' 少しだけ余らせる（幅がちょうどのときに、最後の項目があふれの一覧へ移らないように）
        Dim width As Integer = Math.Max(0, ViewerToolStrip.DisplayRectangle.Width - others - PathLabel.Margin.Horizontal - LogicalToDeviceUnits(2))
        If PathLabel.Width <> width Then PathLabel.Width = width
        Dim path As String = _history.Current
        PathLabel.PlainText = If(path Is Nothing, "", FitText(path, width - LogicalToDeviceUnits(8), PathLabel.Font))
    End Sub

    ''' <summary>
    ''' text が width に収まらなければ、先頭を「…」にして、収まるだけの末尾を残す（末尾のファイル名を優先して見せる）。幅は、ToolStrip に出すときの
    ''' アンパサンドの扱い（<see cref="PlainToolStripLabel"/> が 2 つにして、1 つとして描かれる）に合わせて、置き換える前の文字を NoPrefix で測る。
    ''' サロゲートペアの途中では切らない。返すのは置き換える前の文字で、出すときは <see cref="PlainToolStripLabel.PlainText"/> に入れる。
    ''' </summary>
    Private Shared Function FitText(text As String, width As Integer, font As Font) As String
        If width <= 0 Then Return ""
        Const flags As TextFormatFlags = TextFormatFlags.NoPrefix
        If TextRenderer.MeasureText(text, font, New Size(Integer.MaxValue, Integer.MaxValue), flags).Width <= width Then Return text
        ' 末尾の何文字を残せるか（残す文字が多いほど幅が広い。二分探索）
        Dim low As Integer = 0
        Dim high As Integer = text.Length
        While low < high
            Dim middle As Integer = (low + high + 1) \ 2
            If TextRenderer.MeasureText("…" & TailOf(text, middle), font, New Size(Integer.MaxValue, Integer.MaxValue), flags).Width <= width Then
                low = middle
            Else
                high = middle - 1
            End If
        End While
        Return If(low = 0, "…", "…" & TailOf(text, low))
    End Function

    ''' <summary>text の末尾の count 文字。先頭がサロゲートペアの後半なら、その 1 文字を除く（ペアの途中で切らない。M4-329）。</summary>
    Private Shared Function TailOf(text As String, count As Integer) As String
        Dim start As Integer = text.Length - count
        If start > 0 AndAlso start < text.Length AndAlso Char.IsLowSurrogate(text(start)) Then start += 1
        Return text.Substring(start)
    End Function

    Private Sub ViewerToolStrip_SizeChanged(sender As Object, e As EventArgs) Handles ViewerToolStrip.SizeChanged
        FitPathLabel()
    End Sub

    ''' <summary>共有の環境で本文の WebView2 を作る（失敗は記録して、本文の代わりに案内を出す）。</summary>
    Private Async Sub InitializeViewer()
        Try
            ' ビューワは、利用者が文書を開いたので、クラウドのみの画像も読む（04 §9）
            Dim view As DocumentWebView = Await DocumentWebView.CreateAsync(ViewerView, "ビューワ", allowCloudDownload:=True, AddressOf _links.OnNavigationRequested,
                                                                            AddressOf OnViewerUnusable)
            If view Is Nothing OrElse IsDisposed Then Return
            _guard = view.Guard
            _files = view.Files
            _page = view.Page
            _page.LinkRequested = Sub(link) _links.FollowLater(link.Href, link.NewWindow)
            _page.NavigateRequested = AddressOf GoHistoryLater
            _page.HeadingChanged = AddressOf OnHeadingChanged
            _page.ZoomRequested = AddressOf ZoomLater
            _page.FindTextReceived = AddressOf FindTextLater
            _page.Painted = AddressOf AppServices.RecordDocumentShown
            ConnectEditing()
            _page.TemplateUri = PageTemplates.UriFor(_externalImages)
            ViewerView.CoreWebView2.Navigate(_page.TemplateUri)
            _page.SetLook(AppServices.Settings.Viewer.Style)
            ApplyUserStyle(opening:=True)
            _viewerReady = True
            AppServices.Log.Write(LogLevel.Info, "ビューワの WebView2 を用意した")
            ' 最初の文書を先に変換しているなら、それが空打ちの代わりになる（並べて走らせると、最初の表示が遅れる。M2-57）
            If _prefetch Is Nothing Then AppServices.WarmUpConverter()
            ' 用意する前に開いた文書を出す（別の文書を表示し始めたとは数えない）
            ShowCurrent(newDocument:=False)
        Catch ex As Exception
            ' ランタイムがない・想定外なら、本文の代わりに案内を出す（閉じた・破棄された途中なら出さない。Async Sub の外へ出さない）
            Dim kind As WebViewGuideKind? = DocumentWebView.NoteFailure(ex, "ビューワ", IsDisposed)
            If kind.HasValue Then ShowGuide(kind.Value)
        End Try
    End Sub

    ''' <summary>
    ''' 本文のフォント・文字サイズ（設定。M2-46a）と、独自スタイル（02 §7.8。アプリで 1 つの <see cref="UserStyleService"/> が読んだもの）を、本文のページに
    ''' 差し込む（独自スタイルを後ろに足し、フォントより強くする）。独自スタイルを読み終えていなければ、フォントだけを先に当てる。読めなければステータスバーに
    ''' 出し、読めたら独自スタイルの知らせを消す（M4-74）。opening（本文を用意したとき）なら、スタイルのフォルダを見張れていないときは読み直す（M4-74a）。
    ''' </summary>
    Private Async Sub ApplyUserStyle(Optional opening As Boolean = False)
        _styleVersion += 1
        Dim version As Integer = _styleVersion
        Try
            Dim fontCss As String = ViewerFont.ToCss(AppServices.Settings.Viewer.FontFamily, AppServices.Settings.Viewer.FontSize)
            Dim loading As Task(Of UserStyleService.Snapshot) = AppServices.UserStyles.GetAsync(refreshIfUnwatched:=opening)
            If Not loading.IsCompleted Then
                ' フォントだけをすぐ当てる（空なら外す。設定で外したときに、前のフォント・独自スタイルを残さない。M3-39）
                _page.SetStyle(fontCss)
                _styleCss = fontCss
            End If
            Dim snapshot As UserStyleService.Snapshot = Await loading
            ' 読む間に、また設定を変えた（新しい当て直しが出す）
            If IsDisposed OrElse _page Is Nothing OrElse version <> _styleVersion Then Return
            _styleCss = If(snapshot.Css Is Nothing, fontCss, If(fontCss.Length > 0, fontCss & vbLf, "") & snapshot.Css)
            _page.SetStyle(_styleCss)
            Dim notice As String = snapshot.Notice
            If notice IsNot Nothing Then
                MessageLabel.PlainText = notice
            ElseIf MessageLabel.PlainText.StartsWith(UserStyleService.NoticePrefix, StringComparison.Ordinal) Then
                MessageLabel.PlainText = ""
            End If
        Catch ex As Exception
            ' 想定外（記録して、独自スタイルなしで続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 独自スタイルを差し込めなかった", ex)
        End Try
    End Sub

    ''' <summary>独自スタイルの中身が替わった（<see cref="UserStyleService"/> が配る。M4-74）。本文を用意していれば当て直す。</summary>
    Friend Sub UserStyleChanged()
        If IsDisposed OrElse Not _viewerReady OrElse _page Is Nothing Then Return
        ApplyUserStyle()
    End Sub

    ''' <summary>独自 CSS・フォントを当て直した回数（設定を続けて変えたときに、古い読み込みの結果を出さない。M3-39）。</summary>
    Private _styleVersion As Integer

    ''' <summary>
    ''' ビューワの設定（02 §10 の「ビューワ」。M3-39）を適用した: 配色は WebView2 のプロファイルに渡し（07 §1 #119）、スタイルはページへ送り（M4-14）、フォント・文字サイズは当て直し
    ''' （07 §1 #151）、外部の画像を変えたら入れ物（テンプレート。CSP は読み込んだ後に変えられない。07 §1 #127）を替え、改行の扱い・外部の画像が
    ''' 変わったら今の文書を読み直す（見えている位置は保つ）。独自スタイルは、読み直して替わったら <see cref="UserStyleService"/> が配る（M4-74）。
    ''' 本文を用意する前なら、用意するときに設定を読む。
    ''' </summary>
    Friend Sub ViewerSettingsChanged(themeChanged As Boolean, fontChanged As Boolean, lineBreaksChanged As Boolean, externalImagesChanged As Boolean)
        If IsDisposed OrElse Not _viewerReady OrElse _page Is Nothing Then Return
        If themeChanged AndAlso ViewerView.CoreWebView2 IsNot Nothing Then WebViewGuard.ApplyTheme(ViewerView.CoreWebView2, AppServices.Settings.Viewer.Theme)
        ' 本文のスタイル（M4-14。前と同じなら送らない）
        _page.SetLook(AppServices.Settings.Viewer.Style)
        If fontChanged Then ApplyUserStyle()
        Dim externalImages As Boolean = AppServices.Settings.Viewer.LoadExternalImages
        Dim templateChanged As Boolean = externalImagesChanged AndAlso externalImages <> _externalImages
        If templateChanged Then
            _externalImages = externalImages
            _page.ChangeTemplate(PageTemplates.UriFor(_externalImages))
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 外部の画像の設定を変えたので、入れ物を替えた（外部の画像を" & If(_externalImages, "読み込む", "読み込まない") & "）")
        End If
        If lineBreaksChanged OrElse templateChanged Then
            ' 編集モードでは、ファイルからは読まず、手元のソース（未保存の変更を含む）から描き直す（02 §7.7）
            If _edit IsNot Nothing Then
                RenderEdit()
            Else
                ReloadDocument()
            End If
        End If
    End Sub

    ''' <summary>本文の代わりに案内を出す（02 §1、M2-02・M2-03）。このウィンドウの本文は、もう使わない。</summary>
    Private Sub ShowGuide(kind As WebViewGuideKind)
        ' 先に進めていた最初の文書の読み込みは、もう出さない（変換の結果を持ち続けない）
        DiscardPrefetch(_prefetch)
        _prefetch = Nothing
        _viewerReady = False
        _guideShown = True
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        StopWatchingDocument()
        ' 編集モードなら、編集は残す（本文は出せないが、保存と閉じるときの確かめはできる）
        UpdateEditUi()
        _webViewGuide.Show(kind)
    End Sub

    ''' <summary>本文の描画のプロセスが続けて止まった・ブラウザのプロセスが止まった（M2-03）。</summary>
    Private Sub OnViewerUnusable()
        ShowGuide(WebViewGuideKind.Stopped)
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
            ' 読む間に編集モードに入った（編集の本文を、閲覧モードの本文・知らせで上書きしない。編集を始めるときに版も進める）
            If IsDisposed OrElse version <> _loadVersion OrElse _edit IsNot Nothing Then Return
            ' zip の中かが分かったら覚える（ボタン・ファイルパネルが使う。M4-108a）
            If prepared.Archive IsNot Nothing OrElse prepared.Result.Outcome = GateOutcome.Completed Then
                _preparedPath = path
                _preparedArchive = prepared.Archive
                UpdateEditUi()
            End If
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
            ' PDF 出力の写しに使う（02 §7.6。M4-45）
            _shownHtml = converted.Html
            _shownPath = path
            _shownArchive = prepared.Archive
            ShowOutline(converted.Outline)
            ShowFilePanelFor(path, prepared.Archive)
            ShowStatus(ViewerStatus.For(read.EncodingName, read.Size, read.LastWriteTimeUtc))
            ClearReloadNotice()
            If prepared.Archive Is Nothing Then
                If AutoReloadLabel.PlainText = ArchiveDocument.AutoReloadText Then SetStatusLabel(AutoReloadLabel, "")
                WatchDocument(path)
            Else
                ' zip の中の文書は見張らない（F5 で zip から取り出し直す。02 §5.6。M4-108a）
                StopWatchingDocument()
                SetStatusLabel(AutoReloadLabel, ArchiveDocument.AutoReloadText)
            End If
            _showingDocument = True
            UpdateEditUi()
            ' 出せたので、時間切れの後の読み直しの印を外す（次に時間切れになったら、また 1 回読み直す）
            _recoveredPath = Nothing
            RefreshFind(reloading OrElse keepScroll)
            ' 本文検索の語で強調する（開いたときは最初の一致へ。自動リロード・F5 で描き直したときは、同じ語で強調し直してスクロールは保つ。M3-09）
            RefreshBodyHighlight(scroll:=Not (reloading OrElse keepScroll))
        Catch ex As OperationCanceledException
            ' 別の文書を開いた・案内を出した（この読み込みの結果は出さない）
        Catch ex As DocumentTooComplexException
            LoadFailed(version, path, reloading, "入れ子が深すぎるので、表示できません。", ReloadFailureKind.Keep)
        Catch ex As ZipExtractException
            ' zip の中の取り出さない項目（パスワード付きなど。02 §5.6。M4-108a）
            AppServices.Log.Write(LogLevel.Info, "ビューワで zip の中の文書を取り出さなかった: " & path & "（" & ZipExtractor.ReasonOf(ex.Problem) & "）")
            LoadFailed(version, path, reloading, If(Core.Preview.ArchivePreview.RefusedNote(ex.Problem), "zip から取り出せませんでした。"), ReloadFailureKind.Keep)
        Catch ex As IO.InvalidDataException
            AppServices.Log.Write(LogLevel.Info, "ビューワで zip の中の文書を取り出せなかった（zip が壊れている）: " & path)
            LoadFailed(version, path, reloading, "zip から取り出せませんでした（zip が壊れています）。", ReloadFailureKind.Keep)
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

        Friend Sub New(started As Long, result As GateResult(Of DocumentRead), readMilliseconds As Double, converted As SafeDocument, convertMilliseconds As Double,
                       archive As ArchivePath)
            Me.Started = started
            Me.Result = result
            Me.ReadMilliseconds = readMilliseconds
            Me.Converted = converted
            Me.ConvertMilliseconds = convertMilliseconds
            Me.Archive = archive
        End Sub

        ''' <summary>読み込みを始めた時刻（Stopwatch の値。表示の時間の始点）。</summary>
        Friend ReadOnly Property Started As Long
        Friend ReadOnly Property Result As GateResult(Of DocumentRead)
        Friend ReadOnly Property ReadMilliseconds As Double
        ''' <summary>変換した本文（読めて、文字のファイルだったときだけ。それ以外は Nothing）。</summary>
        Friend ReadOnly Property Converted As SafeDocument
        Friend ReadOnly Property ConvertMilliseconds As Double
        ''' <summary>zip の中の文書なら、その場所（zip の中でない・分からなかった〔確かめが時間切れ〕なら Nothing。M4-108a）。</summary>
        Friend ReadOnly Property Archive As ArchivePath

    End Class

    ''' <summary>
    ''' path を読み（場所ごとの関所を通して、UI スレッドの外で）、読めたら変換・URL の書き換え・サニタイズをする（UI スレッドの外で）。ページには出さないので、
    ''' 本文の WebView2 を用意する前に始めてよい（M2-57）。外部の画像の扱いは <see cref="_externalImages"/>（Load で決める）に従う。UI スレッドで呼ぶ。
    ''' 変換できない（入れ子が深すぎるなど）・読めない（想定内・想定外）ときの例外は、そのまま返す（受け取った <see cref="LoadDocument"/> が扱う）。
    ''' </summary>
    Private Async Function PrepareAsync(path As String, reloading As Boolean, token As Threading.CancellationToken) As Task(Of PreparedDocument)
        Dim started As Long = Stopwatch.GetTimestamp()
        Dim reader As New FileAttributesReader()
        Dim archive As ArchivePath = Nothing
        Dim result As GateResult(Of DocumentRead) = Nothing
        If ArchiveDocument.MayBeInZip(path) AndAlso Not _archiveRefused.Contains(path) Then
            ' 途中の .zip がファイルか（zip の中か）を、場所ごとの関所で確かめる。zip の中なら、取り出して読む（02 §5.6。M4-108a。起動の引数で
            ' 渡されたパスは読まない。ここは最初の Await の前なので、UI スレッドで見る）
            Dim split As GateResult(Of ArchivePath) =
                Await AppServices.PreviewReads.RunAsync(path, Function() New ZipBrowser(AppServices.ZipCatalogs, reader).Split(path), token)
            If split.Outcome <> GateOutcome.Completed Then
                result = split.WithValue(Of DocumentRead)(Nothing)
            ElseIf split.Value IsNot Nothing AndAlso Not split.Value.IsRoot Then
                archive = split.Value
                result = Await ReadArchiveDocumentAsync(archive, reader, reloading, token)
            End If
        End If
        If result Is Nothing Then
            result = Await AppServices.PreviewReads.RunLongAsync(path, Function() DocumentReader.Read(path, reader, ViewerDocument.MaxBytes, allowCloudDownload:=Not reloading),
                                                                 ReadGate.LongReadTimeout, turnCancellation:=token)
        End If
        Dim readMilliseconds As Double = RenderTiming.Since(started)
        If result.Outcome <> GateOutcome.Completed OrElse result.Value.Kind <> DocumentReadKind.Read Then
            Return New PreparedDocument(started, result, readMilliseconds, Nothing, 0, archive)
        End If
        token.ThrowIfCancellationRequested()
        Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
        Dim externalImages As Boolean = _externalImages
        Dim converting As Long = Stopwatch.GetTimestamp()
        Dim text As String = result.Value.Text
        Dim converted As SafeDocument = Await Task.Run(Function() MarkdownConverter.ToSafeDocument(text, path, allowExternalImages:=externalImages, hardLineBreaks:=hardLineBreaks, cancellation:=token), token)
        Return New PreparedDocument(started, result, readMilliseconds, converted, RenderTiming.Since(converting), archive)
    End Function

    ''' <summary>
    ''' zip の中の文書 location を、zip の共有の待ち合わせを取ってから、場所ごとの関所（長い順番）で取り出して読む（02 §5.6。04 §15。M4-108a）。利用者が開いた
    ''' 読み込みなので、クラウドのみの zip も読む（自動リロードはしないので、reloading は来ない）。変換の基準は zip の中のパス（呼び出し側）。
    ''' </summary>
    Private Shared Function ReadArchiveDocumentAsync(location As ArchivePath, reader As IFileEntryReader, reloading As Boolean,
                                                     token As Threading.CancellationToken) As Task(Of GateResult(Of DocumentRead))
        Dim fetcher As ZipItemFetcher = AppServices.ZipItems
        If fetcher Is Nothing Then Throw New InvalidOperationException("保存先を用意する前に、zip から取り出そうとしました。")
        Dim zipPath As String = location.ZipPath
        Dim allowCloud As Boolean = Not reloading
        Return ZipReads.RunLockedAsync(zipPath, Function() ArchiveDocument.Read(fetcher, location, reader, ViewerDocument.MaxBytes, allowCloud, token),
                                       Function(work) AppServices.PreviewReads.RunLongAsync(zipPath, work, ReadGate.LongReadTimeout, turnCancellation:=token),
                                       token)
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
                If IsDisposed OrElse version <> _loadVersion OrElse Not _viewerReady Then Return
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
        _shownHtml = Nothing
        UpdateEditUi()
        RefreshFind(False)
        RefreshBodyHighlight(scroll:=False)
    End Sub

    ''' <summary>
    ''' 目次パネルに、文書の見出し（H1〜H4）を階層で出す（02 §7.2。M2-41。段が飛んでいても、手前の浅い見出しの下に置く）。items が Nothing なら空にする。
    ''' </summary>
    Private Sub ShowOutline(items As IReadOnlyList(Of OutlineItem))
        ' 件数を切る（先頭 5,000 件と「以下は省略」の行。M4-328）。見出しだけを並べた巨大な文書で、UI スレッドが長く止まらないように
        Dim omitted As Integer
        items = OutlineLimits.LimitOutline(items, omitted)
        ' 前の目次と同じ（段・文字・id）なら作り直さない（自動リロードで、利用者が閉じた節が開き直されない。M4-328）
        If items IsNot Nothing AndAlso _shownOutline IsNot Nothing AndAlso omitted = _shownOutlineOmitted AndAlso OutlineLimits.SameOutline(items, _shownOutline) Then Return
        ' 項目を作り直す前に、ヒントを消す（ヒントを出していた項目がなくなっても、ヒントの窓は残るため。M4-232a）
        _tocTips?.Hide()
        TocTree.BeginUpdate()
        Try
            TocTree.Nodes.Clear()
            _tocNodes.Clear()
            _outlineVersion += 1
            ' ノードを作り終えるまでは「同じ目次」として覚えない（作りの途中で例外が出ても、中途半端なツリーを同じ目次と見なさない）
            _shownOutline = Nothing
            _shownOutlineOmitted = 0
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
            If omitted > 0 Then TocTree.Nodes.Add(New TreeNode(OutlineLimits.OutlineOmittedText(omitted)) With {.ForeColor = SystemColors.GrayText})
            _shownOutline = items
            _shownOutlineOmitted = omitted
            TocTree.ExpandAll()
            If TocTree.Nodes.Count > 0 Then TocTree.Nodes(0).EnsureVisible()
        Finally
            TocTree.EndUpdate()
        End Try
    End Sub

    ''' <summary>今 TreeView に出している目次（切った後のもの。同じ目次なら作り直さないために覚える。M4-328）と、省略した件数。</summary>
    Private _shownOutline As IReadOnlyList(Of OutlineItem)
    Private _shownOutlineOmitted As Integer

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

    Private Shared Sub SetStatusLabel(label As PlainStatusLabel, text As String)
        label.PlainText = text
        label.Visible = text.Length > 0
    End Sub

    ''' <summary>戻る（Alt+←・ツールバー・マウスのサイドボタン）。</summary>
    Private Sub GoBack()
        If IsDisposed OrElse Not _history.CanGoBack Then Return
        ' 編集モードなら、未保存の変更を確かめ、編集モードを終えてから移る（02 §7.7）
        If _edit IsNot Nothing Then
            AfterLeavingEditMode(AddressOf GoBack)
            Return
        End If
        If _history.GoBack() Is Nothing Then Return
        _pendingFragment = Nothing
        ShowCurrent()
    End Sub

    ''' <summary>進む（Alt+→・ツールバー・マウスのサイドボタン）。</summary>
    Private Sub GoForward()
        If IsDisposed OrElse Not _history.CanGoForward Then Return
        If _edit IsNot Nothing Then
            AfterLeavingEditMode(AddressOf GoForward)
            Return
        End If
        If _history.GoForward() Is Nothing Then Return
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
                Return AddressOf ReloadKey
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
            Case Keys.Control Or Keys.Shift Or Keys.S
                Return AddressOf ShowPdfExport
            Case Keys.Control Or Keys.E
                Return AddressOf ToggleEditMode
            Case Keys.Control Or Keys.S
                ' 閲覧モードでは何もしない（02 §7.7）
                If _edit IsNot Nothing Then Return AddressOf SaveFromCommand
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
                ' 検索バー → 本文検索の強調 → 集中モードの順に、1 つずつ閉じる（どれでもなければ何もしない。02 §3.9）
                If FindStrip.Visible Then Return AddressOf HideFind
                If _bodyTerms IsNot Nothing AndAlso _bodyMatches.Count > 0 Then Return AddressOf ClearBodyHighlight
                If _focusMode Then Return AddressOf ExitFocusMode
        End Select
        Return Nothing
    End Function

    ' ---- PDF に出力（02 §7.6・03 §2.2。M4-45） ----

    ''' <summary>表示している本文の HTML（サニタイズ済み）と、その文書のパス（PDF 出力の写し。知らせを出したら Nothing）。</summary>
    Private _shownHtml As String
    Private _shownPath As String

    ''' <summary>出している本文の文書が zip の中なら、その場所（PDF の保存先の初めの場所を zip のあるフォルダにする。02 §5.6。M4-108a）。</summary>
    Private _shownArchive As ArchivePath

    ''' <summary>本文に当てているフォントと独自 CSS（PDF 出力の印刷元にも当てる）。</summary>
    Private _styleCss As String = ""

    ''' <summary>開いている「PDF に出力」ウィンドウ（なければ Nothing）。</summary>
    Private _pdfExport As PdfExportForm

    ''' <summary>今、PDF に出力できるか（Markdown の本文を出している。編集モードの間はできない。02 §7.7）。</summary>
    Private ReadOnly Property CanExportPdf As Boolean
        Get
            Return _viewerReady AndAlso _page IsNot Nothing AndAlso _showingDocument AndAlso _shownHtml IsNot Nothing AndAlso _edit Is Nothing
        End Get
    End Property

    ''' <summary>[PDF] を押せるのは、PDF に出力できるときと、ウィンドウを開いているとき（前に出す）。編集モードの間は押せない（03 §2.3）。</summary>
    Private Sub UpdatePdfButton()
        Dim enabled As Boolean = _edit Is Nothing AndAlso (CanExportPdf OrElse (_pdfExport IsNot Nothing AndAlso Not _pdfExport.IsDisposed))
        If PdfButton.Enabled <> enabled Then PdfButton.Enabled = enabled
    End Sub

    Private Sub PdfButton_Click(sender As Object, e As EventArgs) Handles PdfButton.Click
        ShowPdfExport()
    End Sub

    ''' <summary>
    ''' 「PDF に出力」ウィンドウを開く（Ctrl+Shift+S・[PDF]）。このビューワを持ち主にしたモードレスで、今表示している本文の写しを渡す。開いていれば前に出す。
    ''' Markdown の本文を出していなければ何もしない。
    ''' </summary>
    Private Sub ShowPdfExport()
        ' 編集モードの間は何もしない（閲覧モードに戻して、保存した中身から作る。03 §5.2）
        If _edit IsNot Nothing Then Return
        If _pdfExport IsNot Nothing AndAlso Not _pdfExport.IsDisposed Then
            If _pdfExport.WindowState = FormWindowState.Minimized Then _pdfExport.WindowState = FormWindowState.Normal
            _pdfExport.Activate()
            Return
        End If
        If Not CanExportPdf Then Return
        Dim form As PdfExportForm = Nothing
        Try
            form = New PdfExportForm() With {
                .DocumentPath = _shownPath,
                .SaveFolder = If(_shownArchive Is Nothing, Nothing, FolderPath.GetParent(_shownArchive.ZipPath)),
                .DocumentHtml = _shownHtml,
                .TemplateUri = _page.TemplateUri,
                .Look = AppServices.Settings.Viewer.Style,
                .StyleCss = _styleCss}
            AddHandler form.FormClosed, AddressOf PdfExport_FormClosed
            AddHandler form.PdfSaved, AddressOf PdfExport_Saved
            _pdfExport = form
            UpdatePdfButton()
            form.Show(Me)
        Catch ex As Exception
            ' 想定外（記録して知らせる。64bit の WinForms では、ウィンドウを出す途中〔Load〕の例外が呼び出し元へ届かずに消えることがあるので、ここで受ける）
            AppServices.Log.Write(LogLevel.Error, "PDF に出力のウィンドウを開けなかった", ex)
            If form IsNot Nothing Then form.Dispose()
            _pdfExport = Nothing
            UpdatePdfButton()
            MessageLabel.PlainText = "PDF に出力のウィンドウを開けませんでした（ログを確認してください）。"
        End Try
    End Sub

    ''' <summary>PDF を書き出した（ステータスバーに知らせる。02 §7.6。M4-46）。</summary>
    Private Sub PdfExport_Saved(path As String)
        If IsDisposed Then Return
        MessageLabel.PlainText = "PDF に出力しました: " & If(FolderPath.GetName(path), path)
    End Sub

    Private Sub PdfExport_FormClosed(sender As Object, e As FormClosedEventArgs)
        If sender Is _pdfExport Then _pdfExport = Nothing
        If Not IsDisposed Then UpdatePdfButton()
    End Sub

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
        ' 先頭の ./ は、表示中の文書のフォルダの直下（文書がなければ、ファイルパネルの根の直下。02 §7.3。M4-101）。zip の中の文書では使えない（根の zip は
        ' 索引に入っていない。02 §5.6。M4-108a）
        Dim inZip As Boolean = CurrentInZip
        Dim form As New QuickOpenForm() With {.Chosen = AddressOf OpenFromQuickOpen,
                                              .DocumentFolder = If(inZip, Nothing, If(_history.Current Is Nothing, _panelFolder, FolderPath.GetParent(_history.Current))),
                                              .ScopeUnavailableText = If(inZip, ArchiveDocument.ScopeUnavailableText, Nothing)}
        AddHandler form.FormClosed, Sub(sender, e) _quickOpen = Nothing
        _quickOpen = form
        form.Show(Me)
    End Sub

    ''' <summary>
    ''' クイックオープンで選んだ文書を、このビューワで開く（履歴に積み、利用として数える。大きい文書は開く前に確かめる）。notice があれば、ステータスバーに
    ''' 出す（表示用の表記で開けなかった。07 §1 #315）。
    ''' </summary>
    Private Sub OpenFromQuickOpen(path As String, size As Long, notice As String)
        If IsDisposed OrElse String.IsNullOrEmpty(path) Then Return
        If Not HostForm.ConfirmLargeDocument(Me, path, size) OrElse IsDisposed Then Return
        Activate()
        OpenDocument(path, recordUsage:=True)
        If notice IsNot Nothing Then MessageLabel.PlainText = notice
    End Sub

    ' ---- 外部エディタで開く（03 §2 の [Edit]・03 §5.2・02 §8。M2-54） ----

    Private Sub EditButton_Click(sender As Object, e As EventArgs) Handles EditButton.Click
        OpenInEditor()
    End Sub

    ''' <summary>
    ''' 表示中の文書を、外部エディタで、今見えている先頭の行で開く（Ctrl+Shift+E）。行はページに尋ね、わからなければ 1 行目。開けなければステータスバーに出す。
    ''' 編集モードで未保存の変更があれば、先に保存するかを確かめる（保存せずに開くなら、行を保存した中身の行に直す。02 §7.7）。
    ''' </summary>
    Private Async Sub OpenInEditor()
        Try
            Dim path As String = _history.Current
            If IsDisposed OrElse path Is Nothing Then Return
            ' zip の中の文書は、外部エディタで開かない（直しても zip に戻らない。02 §5.6。M4-108a）
            If CurrentInZip Then
                MessageLabel.PlainText = ArchiveDocument.ReadOnlyText
                Return
            End If
            Dim toSavedLines As Boolean = False
            If _edit IsNot Nothing Then
                Dim choice As Boolean? = Await ConfirmEditorAsync()
                If Not choice.HasValue OrElse IsDisposed Then Return
                toSavedLines = choice.Value
            End If
            Dim line As Integer = 1
            ' 読み込み中は、ページがまだ前の文書を出している。その行は今の文書のものではないので、尋ねない（M4-329）
            If _viewerReady AndAlso _page IsNot Nothing AndAlso _showingDocument AndAlso String.Equals(_shownPath, path, StringComparison.OrdinalIgnoreCase) Then
                Dim top As Integer = Await _page.RequestTopLineAsync(500)
                If top > 0 Then line = top
                If toSavedLines AndAlso _edit IsNot Nothing Then line = Math.Max(1, _edit.SavedLineOf(line))
            End If
            If IsDisposed Then Return
            Dim problem As String = Await EditorLauncher.OpenAsync(path, line)
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.PlainText = problem
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 外部エディタで開けなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "外部エディタで開けませんでした（ログを確認してください）"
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
            MessageLabel.PlainText = "パスをコピーしました: " & path
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内）
            AppServices.Log.Write(LogLevel.Warning, "ビューワ: パスをクリップボードに入れられなかった", ex)
            MessageLabel.PlainText = "パスをコピーできませんでした（ほかのアプリがクリップボードを使っています）"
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
            UpdateStatusBarVisible()
        Finally
            ResumeLayout()
        End Try
    End Sub

    ''' <summary>
    ''' ステータスバーを出すか隠すか。集中モードでは隠すが、編集モードの間は出す（ほかのアプリの変更・断ったわけ・保存の結果の知らせが、ステータスバーにしか
    ''' 出ないため。02 §7.4・03 §2。M4-330）。
    ''' </summary>
    Private Sub UpdateStatusBarVisible()
        Dim visible As Boolean = Not _focusMode OrElse _edit IsNot Nothing
        If StatusBar.Visible <> visible Then StatusBar.Visible = visible
    End Sub

    ''' <summary>集中モードを抜ける（Esc・F11）。ツールバー・ステータスバーを出し、パネルを入る前の表示に戻す。</summary>
    Private Sub ExitFocusMode()
        If IsDisposed OrElse Not _focusMode Then Return
        _focusMode = False
        SuspendLayout()
        Try
            ViewerToolStrip.Visible = True
            UpdateStatusBarVisible()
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
        Dim matched As Boolean = _findMatches.Count > 0
        _findMatches = New List(Of TextRange)()
        FindCountLabel.Text = ""
        FindStrip.Visible = False
        ' 編集モードでは、今の一致がその場で直せる文字の中なら、そこに文字のカーソルを置く（強調を消す前に送る。02 §7.7）
        If _page IsNot Nothing AndAlso _edit IsNot Nothing AndAlso _bodyTerms Is Nothing AndAlso matched Then _page.SendEdit(PageEditMessages.EditCaret())
        ' バーで照合していなければ、本文検索の強調が出ているので残す（M3-09）
        If _page IsNot Nothing AndAlso _bodyTerms Is Nothing Then _page.ClearFind()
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
        ' 本文検索の強調があり、検索バーでまだ照合していなければ、バーを出さずに本文検索の一致を巡る（02 §3.9。バーに打って照合を待っている間は、バーの検索。
        ' 一致がない〔語が見つからない・本文がない〕ときは、いつもどおりバーを出す）
        If _bodyTerms IsNot Nothing AndAlso _bodyMatches.Count > 0 AndAlso Not (FindStrip.Visible AndAlso FindTimer.Enabled) Then
            MoveBodyMatch(forward)
            Return
        End If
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
                ' 空白だけの語は照合しない（本文検索の強調が出ていれば残す）
                If _bodyTerms Is Nothing Then _page.ClearFind()
                FindCountLabel.Text = ""
                Return
            End If
            ' バーで 1 文字以上を照合したら、本文検索の強調はやめてバーの検索に替える（02 §3.9）
            If _bodyTerms IsNot Nothing Then ClearBodyHighlight()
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
            ' 検索バーに語があれば照合し直す（空のバーで照合し直すと、本文検索の強調を消してしまう）。本文検索の強調を待っていれば付ける（M3-09）
            If FindStrip.Visible AndAlso FindBox.Text.Trim().Length > 0 Then RunFind(_findPendingScroll, _findPendingKeep)
            If _bodyPending AndAlso _bodyTerms IsNot Nothing Then ApplyBodyHighlight()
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

    ' ---- 本文検索から開いたときの強調（02 §3.9 の「開いたとき」。M3-09） ----

    ''' <summary>次に出す文書で強調する本文検索の語（OpenDocument で受け、ShowCurrent で今の語にする）。</summary>
    Private _pendingBodyTerms As IReadOnlyList(Of String)

    ''' <summary>今の文書で強調している本文検索の語（強調していなければ Nothing）。</summary>
    Private _bodyTerms As String()

    ''' <summary>本文検索の語の一致の範囲（重なる・接するものはまとめた後）と、今の一致の番号（0 から）。</summary>
    Private _bodyMatches As New List(Of TextRange)()
    Private _bodyIndex As Integer

    ''' <summary>本文の文字を待って、本文検索の強調を付けようとしている（届いたら付ける）と、そのときに最初の一致へスクロールするか。</summary>
    Private _bodyPending As Boolean
    Private _bodyPendingScroll As Boolean

    ''' <summary>強調を付け始めた回数（古い照合の結果は出さない）。</summary>
    Private _bodyVersion As Integer

    ''' <summary>ステータスバーの本文検索の知らせの頭（この知らせのときだけ、消すときに消す）。</summary>
    Private Const BodyNoticePrefix As String = "本文検索の"

    ''' <summary>今の文書で強調する本文検索の語を決める（Nothing・空なら強調しない）。語が替わったら、前の強調の知らせを消す。</summary>
    Private Sub SetBodyTerms(terms As IReadOnlyList(Of String))
        Dim cleaned As String() = If(terms Is Nothing, Array.Empty(Of String)(), terms.Where(Function(term) Not String.IsNullOrWhiteSpace(term)).ToArray())
        _bodyVersion += 1
        _bodyMatches = New List(Of TextRange)()
        _bodyIndex = 0
        _bodyPending = False
        _bodyTerms = If(cleaned.Length = 0, Nothing, cleaned)
        If _bodyTerms IsNot Nothing Then
            ' 本文検索から開いたときは、検索バーを閉じて本文検索の強調にする（02 §3.9）。前に打った語も消す（Ctrl+F でバーを出しただけで、本文検索の
            ' 強調がバーの検索に替わらないように）
            If FindStrip.Visible Then
                _findVersion += 1
                _findMatches = New List(Of TextRange)()
                FindCountLabel.Text = ""
                FindStrip.Visible = False
            End If
            FindBox.Text = ""
            FindTimer.Stop()
        End If
        ClearBodyNotice()
    End Sub

    ''' <summary>
    ''' 描いた文書に、本文検索の語の強調を付け直す（本文の文字がまだなら頼み、届いたら付ける）。scroll は、最初の一致へスクロールするか（開いたとき）。
    ''' </summary>
    Private Sub RefreshBodyHighlight(scroll As Boolean)
        _bodyMatches = New List(Of TextRange)()
        If _bodyTerms Is Nothing Then Return
        If Not _showingDocument Then
            ' 知らせを出している（本文がない）。語は残し、次に描いたときに付ける（前の一致の知らせは消す）
            _bodyPending = False
            ClearBodyNotice()
            Return
        End If
        _bodyPending = True
        _bodyPendingScroll = scroll
        ApplyBodyHighlight()
    End Sub

    ''' <summary>本文検索の語の一致を、UI スレッドの外で集めてまとめ、ページで強調する（一致がなければ知らせる）。</summary>
    Private Async Sub ApplyBodyHighlight()
        _bodyVersion += 1
        Dim version As Integer = _bodyVersion
        Try
            If IsDisposed OrElse _page Is Nothing OrElse Not _viewerReady OrElse _bodyTerms Is Nothing Then Return
            Dim terms As String() = _bodyTerms
            Dim find As PageFind = _find
            If find Is Nothing OrElse find.Sequence <> _page.Sequence Then
                ' 本文の文字を頼む（届いたら OnFindText から付け直す）
                _find = Nothing
                _findWaiting = _page.Sequence
                _page.RequestFindText()
                Return
            End If
            _bodyPending = False
            Dim scroll As Boolean = _bodyPendingScroll
            Dim matches As List(Of TextRange) = Await Task.Run(Function() find.FindAll(terms))
            If IsDisposed OrElse version <> _bodyVersion OrElse _find IsNot find OrElse _bodyTerms IsNot terms Then Return
            ' 描き直し（scroll しない）なら、今の一致の番号を保つ
            _bodyIndex = If(scroll, 0, Math.Max(0, Math.Min(_bodyIndex, matches.Count - 1)))
            _bodyMatches = matches
            If matches.Count = 0 Then
                ' 取り込んだ後に書き換わった・表示されない所にだけある（リンクの URL など）。先頭のまま知らせる
                _page.ClearFind()
                MessageLabel.PlainText = BodyNoticePrefix & "語が、表示した文書に見つかりません"
                Return
            End If
            _page.ShowFindHits(find.Sequence, find.TextLength, matches, _bodyIndex, scroll)
            MessageLabel.PlainText = BodyMatchText()
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 本文検索の語を強調できなかった", ex)
        End Try
    End Sub

    ''' <summary>本文検索の次（forward が False なら前）の一致へ移る（F3・Shift+F3。最後の次は最初に戻る）。</summary>
    Private Sub MoveBodyMatch(forward As Boolean)
        Dim count As Integer = _bodyMatches.Count
        If count = 0 OrElse _find Is Nothing OrElse _page Is Nothing Then Return
        _bodyIndex = (_bodyIndex + If(forward, 1, -1) + count) Mod count
        _page.MoveFind(_find.Sequence, _bodyIndex)
        MessageLabel.PlainText = BodyMatchText()
    End Sub

    ''' <summary>「本文検索の一致: m / n」（5,000 件を超えたら「m / 5000+」）。</summary>
    Private Function BodyMatchText() As String
        Return BodyNoticePrefix & "一致: " & PageFind.Describe(_bodyIndex, _bodyMatches.Count)
    End Function

    ''' <summary>本文検索の強調をやめる（Esc・検索バーで照合したとき）。</summary>
    Private Sub ClearBodyHighlight()
        If _bodyTerms Is Nothing Then Return
        _bodyTerms = Nothing
        _bodyVersion += 1
        _bodyMatches = New List(Of TextRange)()
        _bodyPending = False
        If _page IsNot Nothing Then _page.ClearFind()
        ClearBodyNotice()
    End Sub

    ''' <summary>ステータスバーの知らせが本文検索のものなら消す。</summary>
    Private Sub ClearBodyNotice()
        If MessageLabel.PlainText.StartsWith(BodyNoticePrefix, StringComparison.Ordinal) Then MessageLabel.PlainText = ""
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
            ' 設定ウィンドウのビューワのページが開いていれば、表示を合わせる（古い配色を書き戻さない。07 §1 #152）
            AppServices.NotifyViewerThemeChanged()
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 配色を変えた: " & theme.ToString())
            Dim saved As Boolean = Await AppServices.SaveSettingsAsync()
            If Not saved AndAlso Not IsDisposed Then
                ' 設定が壊れていた回は、仕様どおり自動では保存しない（M3-00c）。そう伝える
                MessageLabel.PlainText = If(AppServices.AutoSaveSuppressed,
                                       "設定が壊れていたため、この回は配色を保存しません（設定ウィンドウで適用すると保存されます）",
                                       "配色を保存できませんでした（次に起動したときは、元の配色に戻ります）")
            End If
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 配色を変えられなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "配色を変えられませんでした（ログを確認してください）"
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

    ''' <summary>
    ''' 今の文書を読み直して描き直す（F5。見えている位置を保つ。M2-39b）。編集モードでは、未保存の変更を確かめてから、編集モードのままファイルを読み直す
    ''' （02 §7.7）。
    ''' </summary>
    Private Sub ReloadDocument()
        Dim path As String = _history.Current
        If IsDisposed OrElse path Is Nothing OrElse Not _viewerReady Then Return
        If _edit IsNot Nothing Then
            RestartEditing()
            Return
        End If
        ' 読み込み中（ページがまだ前の文書を出している）なら、前の文書の位置を引き継がない（M4-329）
        LoadDocument(path, keepScroll:=String.Equals(_shownPath, path, StringComparison.OrdinalIgnoreCase))
    End Sub

    ''' <summary>
    ''' F5。文書を出していれば読み直す（<see cref="ReloadDocument"/>）。文書がなければ（フォルダを開いて、出す文書がなかった・読めなかった）、ファイルパネルの
    ''' 根のフォルダを開き直す（02 §7.3。M4-101）。
    ''' </summary>
    Private Sub ReloadKey()
        If IsDisposed Then Return
        If _history.Current Is Nothing Then
            If _panelFolder IsNot Nothing Then StartFolder(_panelFolder)
            Return
        End If
        ReloadDocument()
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
        ' 編集の右クリックメニューを出している間（02 §7.7、04 §7.4。M4-239）: メニューのキーはメニューへ回し、ほかのキーはメニューを閉じてから扱う
        If EditMenuKeyDown(e) Then Return
        ' 編集モード（04 §7.4）: Esc は、ページが文字を直している・ソースの編集の入力欄を出している間は、ページへ渡す（ページが編集を終える・入力欄を
        ' 取り消す）。Ctrl+Z・Ctrl+Y・Ctrl+Shift+Z は、本文の WebView2 から来たときだけ扱う（入力欄の間はページへ渡す）
        If _edit IsNot Nothing Then
            If e.KeyData = Keys.Escape AndAlso _pageEditKind <> PageEditStateKind.None Then Return
            Dim editAction As MethodInvoker = EditKeyAction(e.KeyData)
            If editAction IsNot Nothing Then
                e.Handled = True
                BeginInvoke(editAction)
                Return
            End If
        End If
        Dim action As MethodInvoker = WindowKeyAction(e.KeyData)
        If action Is Nothing Then Return
        e.Handled = True
        BeginInvoke(action)
    End Sub

    ''' <summary>
    ''' 本文のローカルのリンクを開く（04 §7.1、02 §7.3。M2-39・M2-40。確かめと振り分けは <see cref="DocumentLinkRouter"/>）。Markdown はこのビューワで開いて
    ''' 履歴に積む（newWindow なら新しいビューワで。# の後は、その見出しへ。10MB を超えるものは確かめる）。フォルダ・その他のファイルは、最後にアクティブだった
    ''' エクスプローラウィンドウを、その場所へ移す（その他のファイルは選ぶ。newWindow なら新しいウィンドウで開く）。
    ''' </summary>
    Private Sub OpenLink(link As LocalLinkRequest)
        Dim host As HostForm = My.Application.Host
        If host Is Nothing Then Return
        Select Case link.Action
            Case LocalLinkAction.OpenMarkdown
                If Not HostForm.ConfirmLargeDocument(Me, link.Path, link.Size) OrElse IsDisposed Then Return
                If link.NewWindow Then
                    host.OpenViewer(link.Path, newWindow:=True, fragment:=link.Fragment)
                Else
                    OpenDocument(link.Path, link.Fragment, recordUsage:=True)
                End If
                If link.NewWindow Then AppServices.RecordUsage(link.Path, False)
            Case LocalLinkAction.OpenFolder
                host.ShowInExplorer(link.Path, Nothing, link.NewWindow)
            Case Else
                host.ShowInExplorer(FolderPath.GetParent(link.Path), FolderPath.GetName(link.Path), link.NewWindow)
        End Select
    End Sub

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
        ''' <summary>クラウドのみのファイル（パネルを出したときの属性。キーで選んだだけでは開かない。M4-100）。</summary>
        Public Property IsCloudOnly As Boolean
        ''' <summary>中身を読み込んだ・読み込んでいる（フォルダ）。</summary>
        Public Property Loaded As Boolean
        Public Property Loading As Boolean
        ''' <summary>zip の中のフォルダ（zip の根を含む）なら、その場所（中身は zip の目録から作る。02 §5.6。M4-108a）。</summary>
        Public Property Archive As ArchivePath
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

    ''' <summary>ファイルパネルの根が zip（zip の中の文書を出している）なら、その根の場所（そうでなければ Nothing。M4-108a）。</summary>
    Private _panelArchive As ArchivePath

    ''' <summary>ファイルパネルを出し直した回数（古い読み込みの結果は出さない）。</summary>
    Private _panelVersion As Integer

    ''' <summary>索引の読み込みを待っているか（読み込み終えたら、サブフォルダを絞り直す）。</summary>
    Private _panelWaitingForIndex As Boolean

    ''' <summary>
    ''' 文書を出した後に、ファイルパネルをその文書に合わせる（本文の表示を待たせないように、本文を出した後に読む）。文書のフォルダがツリーの根の配下なら、
    ''' 根は替えず、その文書までのフォルダを開いて選ぶ。根の外なら、その文書のフォルダを根にする（02 §7.2、M4-10）。
    ''' </summary>
    Private Sub ShowFilePanelFor(documentPath As String, archive As ArchivePath)
        Dim folder As String = FolderPath.GetParent(documentPath)
        If folder Is Nothing Then Return
        Dim reloaded As Boolean = String.Equals(documentPath, _panelDocument, StringComparison.OrdinalIgnoreCase)
        _panelDocument = documentPath
        ' フォルダを開いてから別の文書を表示し始めていない（前の文書の出し直し〔自動リロード・F5・編集モードの出入り〕・フォルダを開く前に読み始めた文書を
        ' 読み終えた）: パネルは開いたフォルダのままにする（根を替えず、選択も動かさない。前の文書を出したまま根だけを替えた・遅い場所で読んでいる間に
        ' フォルダを開いたときに、開いたフォルダのツリーと選んだ文書を戻さない。02 §7.2・§7.3。M4-101）
        If FolderViewActive Then Return
        ' zip の中の文書: 根は zip（その上へは移れない）。根がその zip でなければ、zip を根にする（02 §5.6。M4-108a）。根がその zip なら、ほかの文書と同じく
        ' 根を替えずに文書まで開いて選ぶ
        If archive IsNot Nothing AndAlso (_panelArchive Is Nothing OrElse Not SameFolder(_panelFolder, archive.ZipPath)) Then
            ShowFilePanelFolder(archive.ZipPath, ArchivePath.Create(archive.ZipPath, ""))
            Return
        End If
        If FilePanelRoot.Contains(_panelFolder, folder) Then
            If reloaded Then
                ' 同じ文書の出し直し（自動リロードなど）: 選ぶだけにする（利用者が閉じたフォルダを開き直さない）
                SelectPanelDocument()
                Return
            End If
            _revealPending = True
            RevealPanelDocument()
            Return
        End If
        ShowFilePanelFolder(folder)
    End Sub

    ''' <summary>ファイルパネルを最後に合わせた文書（同じ文書の出し直しかを見分ける。M4-10）。</summary>
    Private _panelDocument As String

    ''' <summary>
    ''' 今の文書まで開いて選ぶ途中か（文書を表示したとき・根を替えたときだけ。利用者がフォルダを開いて読み込んだときは、選びを動かさない。M4-10）。
    ''' </summary>
    Private _revealPending As Boolean

    ''' <summary>
    ''' 今の文書までのフォルダを、根から順に開いて、文書を選ぶ（M4-10）。まだ読んでいないフォルダは開いて読み始め、読み終えたら（LoadPanelFolder から）
    ''' 続きを開く。途中のフォルダがツリーにない（Markdown を含まないとして絞られた・読めなかった）ときは、その文書のフォルダを根にする。
    ''' </summary>
    Private Sub RevealPanelDocument()
        Dim path As String = _history.Current
        If path Is Nothing OrElse _panelFolder Is Nothing Then
            _revealPending = False
            Return
        End If
        Dim folder As String = FolderPath.GetParent(path)
        Dim chain As List(Of String) = FilePanelRoot.FoldersBetween(_panelFolder, folder)
        Dim node As TreeNode = If(chain Is Nothing, Nothing, FindPanelFolder(FileTree.Nodes, _panelFolder))
        If node Is Nothing Then
            _revealPending = False
            Return
        End If
        For Each target As String In chain
            Dim info As PanelNode = DirectCast(node.Tag, PanelNode)
            ' まだ読んでいなければ開いて読む（読み終えたら、ここに戻って続きを開く）
            If Not info.Loaded Then
                ContinueRevealAfterLoad(node, info)
                Return
            End If
            If Not node.IsExpanded Then node.Expand()
            Dim child As TreeNode = FindPanelFolder(node.Nodes, target)
            If child Is Nothing Then
                ' ツリーにない（絞られた・読めなかった）。文書のフォルダを根にする（根が zip なら、zip の中のフォルダは根にしない。M4-108a）
                If _panelArchive IsNot Nothing Then
                    _revealPending = False
                    Return
                End If
                ShowFilePanelFolder(folder)
                Return
            End If
            node = child
        Next
        Dim last As PanelNode = DirectCast(node.Tag, PanelNode)
        If Not last.Loaded Then
            ContinueRevealAfterLoad(node, last)
            Return
        End If
        If Not node.IsExpanded Then node.Expand()
        _revealPending = False
        SelectPanelDocument()
    End Sub

    ''' <summary>
    ''' まだ読んでいないフォルダの節を開いて読む（読み終えたら LoadPanelFolder から続きを開く）。読んでいる途中なら待つ。開いているのに読めていない
    ''' （読めなかった）なら、開いても読み直さないので、文書まで開くのをやめる（M4-10）。
    ''' </summary>
    Private Sub ContinueRevealAfterLoad(node As TreeNode, info As PanelNode)
        If info.Loading Then Return
        If node.IsExpanded Then
            _revealPending = False
        Else
            node.Expand()
        End If
    End Sub

    ''' <summary>nodes の中の、path のフォルダの節（なければ Nothing）。</summary>
    Private Shared Function FindPanelFolder(nodes As TreeNodeCollection, path As String) As TreeNode
        Dim target As String = FolderPath.Normalize(path)
        For Each node As TreeNode In nodes
            Dim info As PanelNode = TryCast(node.Tag, PanelNode)
            If info IsNot Nothing AndAlso info.Kind = PanelNodeKind.Folder AndAlso String.Equals(FolderPath.Normalize(info.Path), target, StringComparison.OrdinalIgnoreCase) Then
                Return node
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' ファイルパネルを folder で出し直す（いちばん上に「上のフォルダ」、その下に folder の節を開いて出す）。archive は、folder が zip（zip の中の文書の根）
    ''' のときの zip の根の場所（「上のフォルダ」は出さない。02 §5.6。M4-108a）。
    ''' </summary>
    Private Sub ShowFilePanelFolder(folder As String, Optional archive As ArchivePath = Nothing)
        ' フォルダを開いて最初の文書を決める前・選ぶだけにした後に、ほかの根へ替えた（上のフォルダなど）なら、もう決めない・選び直さない（同じ根の
        ' 作り直しなら続ける。02 §7.3。M4-101）
        If _folderStart IsNot Nothing AndAlso Not SameFolder(folder, _folderStart) Then _folderStart = Nothing
        If Not SameFolder(folder, _panelFolder) Then _folderPick = Nothing
        _panelFolder = folder
        _panelArchive = archive
        ' 根を替えたら（索引を読み込み終えて絞り直したときも）、今の文書が配下にあれば、そこまで開いて選ぶ（M4-10。利用者が選択を動かしていても、
        ' ツリーを作り直すので選ぶ。M4-100）。フォルダを開いてから別の文書を表示し始めていなければ、前の文書へは合わせない（開いたフォルダの根を替えず、
        ' 選んだ文書を動かさない。02 §7.3。M4-101）
        _revealPending = Not FolderViewActive
        _panelSyncedMoves = _panelUserMoves
        _panelVersion += 1
        ' 項目を作り直す前に、ヒントを消す（M4-232a）
        _fileTips?.Hide()
        FileTree.BeginUpdate()
        Try
            FileTree.Nodes.Clear()
            Dim parent As String = If(archive Is Nothing, FolderPath.GetParent(folder), Nothing)
            If parent IsNot Nothing Then
                FileTree.Nodes.Add(New TreeNode("..（上のフォルダ）") With {.Tag = New PanelNode(parent, PanelNodeKind.Up), .ToolTipText = parent})
            End If
            Dim root As TreeNode = NewFolderNode(folder, If(FolderPath.GetName(folder), folder), archive)
            FileTree.Nodes.Add(root)
            root.Expand()
        Finally
            FileTree.EndUpdate()
        End Try
    End Sub

    ''' <summary>フォルダの節（中身は開いたときに読む。それまでは「読み込み中…」の行を置いて、開けるようにする）。</summary>
    Private Shared Function NewFolderNode(path As String, text As String, Optional archive As ArchivePath = Nothing) As TreeNode
        Dim node As New TreeNode(text) With {.Tag = New PanelNode(path, PanelNodeKind.Folder) With {.Archive = archive}, .ToolTipText = path}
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
        Dim archive As ArchivePath = info.Archive
        Try
            Dim extensions As List(Of String) = AppServices.Settings.General.MarkdownExtensions
            Dim items As List(Of FilePanelItem)
            ' zip がクラウドのみ（zip の中のフォルダ。その中の文書は、キーで選んだだけでは開かない。02 §5.6）
            Dim zipCloudOnly As Boolean = False
            If archive IsNot Nothing Then
                ' zip の中: 目録から、Markdown と、Markdown を含むフォルダを出す（02 §5.6。M4-108a）。目録を初めて読むときは大きい zip・NAS で時間が
                ' かかるので、エクスプローラの zip の中の一覧と同じく、関所の長い順番で読む
                Dim reader As New FileAttributesReader()
                Dim listed As GateResult(Of Tuple(Of List(Of FilePanelItem), Boolean)) =
                    Await AppServices.PreviewReads.RunLongAsync(archive.ZipPath, Function() ListArchivePanel(archive, reader, extensions), ReadGate.LongReadTimeout)
                If IsDisposed OrElse version <> _panelVersion Then Return
                If listed.Outcome <> GateOutcome.Completed Then
                    ShowPanelPlaceholder(node, "（この場所が応答しません）")
                    Return
                End If
                If listed.Value Is Nothing Then
                    ShowPanelPlaceholder(node, ArchiveDocument.PanelCloudOnlyText)
                    Return
                End If
                items = listed.Value.Item1
                zipCloudOnly = listed.Value.Item2
            Else
                Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
                Dim enumerator As IDirectoryEnumerator = _enumerator
                Dim result As GateResult(Of FolderContents) =
                    Await AppServices.PreviewReads.RunAsync(folder, Function() FolderContents.Load(enumerator, folder, showHidden, Threading.CancellationToken.None))
                If IsDisposed OrElse version <> _panelVersion Then Return
                If result.Outcome <> GateOutcome.Completed Then
                    ShowPanelPlaceholder(node, "（この場所が応答しません）")
                    PanelRootFailed(node)
                    Return
                End If
                ' 索引を読み込む前なら、読み込み終えたときに絞り直す
                Dim service As IndexService = AppServices.Index
                If service IsNot Nothing AndAlso service.Store Is Nothing Then _panelWaitingForIndex = True
                Dim filter As HashSet(Of String) = Await Task.Run(Function() MarkdownFoldersFor(folder, extensions))
                If IsDisposed OrElse version <> _panelVersion Then Return
                items = FilePanelListing.Build(result.Value.Entries, extensions, filter)
            End If
            FileTree.BeginUpdate()
            Try
                node.Nodes.Clear()
                ' 1 フォルダの件数を切る（先頭 5,000 件と「ほか n 件」の行。M4-328）
                Dim omitted As Integer
                Dim shown As IReadOnlyList(Of FilePanelItem) = OutlineLimits.LimitPanelItems(items, omitted)
                For Each item As FilePanelItem In shown
                    Dim path As String = IO.Path.Combine(folder, item.Name)
                    If item.IsFolder Then
                        node.Nodes.Add(NewFolderNode(path, item.Name, If(archive Is Nothing, Nothing, archive.Child(item.Name))))
                    Else
                        node.Nodes.Add(New TreeNode(item.Name) With {.Tag = New PanelNode(path, PanelNodeKind.File) With {.Size = item.Size, .IsCloudOnly = item.IsCloudOnly OrElse zipCloudOnly}, .ToolTipText = path})
                    End If
                Next
                If omitted > 0 Then node.Nodes.Add(NewPlaceholder(OutlineLimits.PanelOmittedText(omitted)))
                If items.Count = 0 Then node.Nodes.Add(NewPlaceholder("（Markdown はありません）"))
            Finally
                FileTree.EndUpdate()
            End Try
            info.Loaded = True
            ' 文書を表示したとき・根を替えたときは、今の文書まで開いて選ぶ（続きのフォルダも開く）。利用者が開いたフォルダなら、選びは動かさない（M4-10）
            If _revealPending Then RevealPanelDocument()
            ' 根を読み終えた: フォルダを開いたなら、最初に出す文書を決める・選んだ文書を選び直す（02 §7.3。M4-101）
            If node.Parent Is Nothing Then AfterPanelRootLoaded(node, items)
        Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is IO.InvalidDataException
            ' 見つからない・アクセス拒否・切断・zip として読めないなど（想定内）
            AppServices.Log.Write(LogLevel.Info, "ビューワのファイルパネルで読めなかった: " & folder & "（" & ex.GetType().Name & "）")
            If Not IsDisposed AndAlso version = _panelVersion Then
                ShowPanelPlaceholder(node, "（開けません）")
                PanelRootFailed(node)
            End If
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワのファイルパネルを出せなかった: " & folder, ex)
            If Not IsDisposed AndAlso version = _panelVersion Then
                ShowPanelPlaceholder(node, "（開けません）")
                PanelRootFailed(node)
            End If
        Finally
            info.Loading = False
        End Try
    End Sub

    ''' <summary>
    ''' zip の中のフォルダ location の、ファイルパネルに出すもの（関所の中で呼ぶ。02 §5.6。M4-108a）: Markdown と、配下に Markdown があるフォルダ、zip が
    ''' クラウドのみか。目録は、覚えたときと zip が同じなら覚えたものを使う。クラウドのみの zip は、目録を覚えていなければ読まずに Nothing（読むと
    ''' ダウンロードされる。04 §9）。
    ''' </summary>
    Private Shared Function ListArchivePanel(location As ArchivePath, reader As IFileEntryReader, extensions As List(Of String)) As Tuple(Of List(Of FilePanelItem), Boolean)
        Dim zip As FileEntry = reader.GetEntry(location.ZipPath)
        If zip.IsCloudOnly AndAlso AppServices.ZipCatalogs.TryGet(location.ZipPath, zip.Size, zip.LastWriteTimeUtc) Is Nothing Then Return Nothing
        Dim listing As ZipFolderListing = New ZipBrowser(AppServices.ZipCatalogs, reader).List(location, Sub() Throw New IO.IOException("zip がクラウドにだけあるので、ファイルパネルでは読みません"))
        Dim items As List(Of FilePanelItem) = FilePanelListing.Build(listing.Contents.Entries, extensions, listing.Catalog.ChildFoldersContaining(location, extensions))
        Return Tuple.Create(items, zip.IsCloudOnly)
    End Function

    ''' <summary>読めなかったことを出す（まだ読み込んでいないことにして、もう一度開くと読み直す）。文書まで開く途中なら、やめる（M4-10）。</summary>
    Private Sub ShowPanelPlaceholder(node As TreeNode, text As String)
        _revealPending = False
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
                ShowFilePanelFolder(_panelFolder, _panelArchive)
            End Sub)
    End Sub

    ''' <summary>
    ''' ファイルパネルで、今の文書の節を選ぶ（読み込んだ節の中にあれば）。別の文書を表示し始めた・根を替えた後に、利用者が選択を動かしていれば（キー・
    ''' クリック）、選び直さない（前に開いた文書を読み終えた・自動リロード・F5・編集モードの出入りで、↑↓ で動かした選択を引き戻さない。02 §7.2。M4-100）。
    ''' </summary>
    Private Sub SelectPanelDocument()
        If _panelUserMoves <> _panelSyncedMoves Then Return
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
        ' 文字の右（と左の空き）のクリックでも、その行を選ぶ（サイドバーと同じ。TreeView は文字・アイコンのクリックでしか選択を動かさない。03 §4。M4-79）
        If FileTree.SelectedNode IsNot e.Node Then
            FileTree.SelectedNode = e.Node
            _panelUserMoves += 1
        End If
        ActivatePanelNode(e.Node)
    End Sub

    Private Sub FileTree_KeyDown(sender As Object, e As KeyEventArgs) Handles FileTree.KeyDown
        If e.KeyCode <> Keys.Enter OrElse FileTree.SelectedNode Is Nothing Then Return
        e.Handled = True
        e.SuppressKeyPress = True
        ActivatePanelNode(FileTree.SelectedNode)
    End Sub

    ''' <summary>ファイルパネルで、キーで選んでから Markdown を開くまでの待ち（02 §7.2。プレビューの既定の待ちと同じ 150ms に固定する。M4-100）。</summary>
    Private ReadOnly _panelBrowse As New Core.Preview.PreviewScheduler(Core.Preview.PreviewScheduler.DefaultDelay)

    ''' <summary>ファイルパネルの選択を、利用者が動かした回数（キー・クリック。M4-100）。</summary>
    Private _panelUserMoves As Integer

    ''' <summary>
    ''' パネルの選択を表示中の文書に合わせることにしたときの <see cref="_panelUserMoves"/>（別の文書を表示し始めた・根を替えたときに写す）。違えば、その後に
    ''' 利用者が選択を動かしたので、文書の読み込み・出し直しで選択を戻さない（M4-100）。
    ''' </summary>
    Private _panelSyncedMoves As Integer

    ''' <summary>別の文書を表示し始めた回数（キーで選んで開いた文書を、3 秒表示してから利用として数えるのに使う。M4-100）。</summary>
    Private _documentShownVersion As Integer

    ''' <summary>キーで選んだだけでは開かない文書の知らせ（02 §7.2。M4-100）。</summary>
    Private Const PanelLargeText As String = "大きい文書（10MB を超える）は、選んだだけでは開きません。Enter で開きます"
    Private Const PanelCloudText As String = "クラウドのみの文書は、選んだだけでは開きません。Enter で開きます（ダウンロードします）"
    Private Const PanelEditingText As String = "編集モードの間は、選んだだけでは開きません。Enter で開きます（編集モードを終えます）"

    ''' <summary>
    ''' ファイルパネルの選択が替わった。利用者が動かしたら数え（キー・クリック）、キー（↑↓・Home／End・PageUp／PageDown など）で選んだ Markdown は、
    ''' 少し待ってから開く（M4-100）。
    ''' </summary>
    Private Sub FileTree_AfterSelect(sender As Object, e As TreeViewEventArgs) Handles FileTree.AfterSelect
        If e.Action = TreeViewAction.ByKeyboard OrElse e.Action = TreeViewAction.ByMouse Then _panelUserMoves += 1
        If e.Action = TreeViewAction.ByKeyboard Then BrowsePanelNode(e.Node)
    End Sub

    ''' <summary>
    ''' キーで選んだ Markdown を、待ち（150ms）の後に、このビューワで開く（02 §7.2。2026-12-09 のユーザーの要望。M4-100）。待つ間に次のキーで移った・別の
    ''' 文書を表示し始めたら開かない。クリックと同じく履歴に積む。利用としては、3 秒表示してから数える（通り道の文書を数えない。02 §4.3）。フォーカスは
    ''' パネルに残す。フォルダ・上のフォルダは何もしない。編集モードの間・10MB を超える文書・クラウドのみの文書は、開かずに、Enter で開けることを知らせる
    ''' （開く直前に判定する）。
    ''' </summary>
    Private Async Sub BrowsePanelNode(node As TreeNode)
        Try
            ClearPanelNotice()
            Dim info As PanelNode = If(node Is Nothing, Nothing, TryCast(node.Tag, PanelNode))
            If info Is Nothing OrElse info.Kind <> PanelNodeKind.File Then
                ' 前に選んだ文書の待ちも取り消す
                _panelBrowse.Cancel()
                Return
            End If
            If Not Await _panelBrowse.WaitAsync() Then Return
            ' 待つ間に、閉じた・ツリーを作り直した・選択が替わった
            If IsDisposed OrElse FileTree.SelectedNode IsNot node Then Return
            If String.Equals(info.Path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
            If _edit IsNot Nothing Then
                MessageLabel.PlainText = PanelEditingText
                Return
            End If
            If ViewerDocument.NeedsConfirmation(info.Size) Then
                MessageLabel.PlainText = PanelLargeText
                Return
            End If
            ' 選んで通っただけでダウンロードさせない（04 §9。属性はパネルを出したときのもの）
            If info.IsCloudOnly Then
                MessageLabel.PlainText = PanelCloudText
                Return
            End If
            OpenDocument(info.Path)
            RecordUsageAfterDwell(info.Path)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワのファイルパネルで、キーで選んだ文書を開けなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' キーで選んで開いた文書を、別の文書を表示し始めるまでに 3 秒（<see cref="Core.QuickAccess.UsagePolicy.DwellTime"/>）表示し続けたら、利用として数える
    ''' （一覧からたどったフォルダと同じ。ウィンドウを閉じたら数えない。02 §4.3。M4-100）。
    ''' </summary>
    Private Async Sub RecordUsageAfterDwell(path As String)
        Try
            Dim version As Integer = _documentShownVersion
            Await Task.Delay(Core.QuickAccess.UsagePolicy.DwellTime)
            If IsDisposed OrElse version <> _documentShownVersion OrElse Not String.Equals(path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
            AppServices.RecordUsage(path, False)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: キーで開いた文書を利用として数えられなかった", ex)
        End Try
    End Sub

    ''' <summary>キーで選んだだけでは開かなかった知らせ・フォルダを開いて出す文書がなかった知らせ（M4-101）を消す（次にパネルで選んだ・開いたとき）。</summary>
    Private Sub ClearPanelNotice()
        Dim text As String = MessageLabel.PlainText
        If text = PanelLargeText OrElse text = PanelCloudText OrElse text = PanelEditingText OrElse text = FolderNoMarkdownStatus OrElse text = FolderUnreadableStatus Then
            MessageLabel.PlainText = ""
        End If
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
        ' クリック・Enter で開くので、キーで選んで待っているものは取り消す（M4-100）
        _panelBrowse.Cancel()
        ClearPanelNotice()
        Dim info As PanelNode = If(node Is Nothing, Nothing, TryCast(node.Tag, PanelNode))
        If info Is Nothing Then Return
        Select Case info.Kind
            Case PanelNodeKind.File
                If String.Equals(info.Path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
                ' 大きい文書（10MB を超える）は、開く前に確かめる（02 §6.1。ほかの開き方と同じ。M3-00e）。開かなくても、パネルの選択はそのままにする
                ' （戻すと、↓ でその先へ進めない。M4-100。07 §1 の 177 を改めた）
                If Not HostForm.ConfirmLargeDocument(Me, info.Path, info.Size) Then Return
                If IsDisposed Then Return
                OpenDocument(info.Path, recordUsage:=True)
            Case PanelNodeKind.Up
                ShowFilePanelFolder(info.Path)
        End Select
    End Sub

    ' ---- フォルダを開く（エクスプローラの右クリックの「ビューワで開く」。02 §7.3。M4-101） ----

    ''' <summary>フォルダを開いて、最初に出す文書をまだ決めていないフォルダ（パネルの根。決めた・やめたら Nothing）。</summary>
    Private _folderStart As String

    ''' <summary>文書を出していない間に、本文に出しているフォルダの知らせ（文書を出したら Nothing）。</summary>
    Private _folderNotice As String

    ''' <summary>
    ''' 最後にフォルダを開いたときの <see cref="_documentShownVersion"/>（まだ開いていなければ -1）。同じなら、その後に別の文書を表示し始めていないので、
    ''' 読み終えた文書でパネルの根を替えない（<see cref="ShowFilePanelFor"/>）。
    ''' </summary>
    Private _folderOpenedShown As Integer = -1

    ''' <summary>フォルダを開いて選んだ最初の文書（選ぶだけにした・出している。同じ根を作り直したときに選び直す。根を替えた・別の文書を表示し始めたら Nothing）。</summary>
    Private _folderPick As String

    ''' <summary>フォルダを開いて出す文書がなかったときの知らせ（本文・ステータスバー。02 §7.3）。</summary>
    Private Const FolderNoMarkdownText As String = "このフォルダの直下には Markdown がありません。"
    Private Const FolderChooseInSubfolderText As String = "ファイルパネルのフォルダから文書を選ぶと、ここに表示します。"
    Private Const FolderNoMarkdownStatus As String = "このフォルダの直下には Markdown がありません"
    Private Const FolderChooseText As String = "ファイルパネルで文書を選ぶと、ここに表示します。"
    Private Const FolderUnreadableText As String = "このフォルダを読めませんでした。F5 で読み直せます。"
    Private Const FolderUnreadableStatus As String = "このフォルダを読めませんでした"

    ''' <summary>フォルダを開いてから、別の文書を表示し始めていない（パネルは開いたフォルダのままにし、前の文書に合わせない。02 §7.3）。</summary>
    Private ReadOnly Property FolderViewActive As Boolean
        Get
            Return _documentShownVersion = _folderOpenedShown
        End Get
    End Property

    ''' <summary>a と b が同じフォルダか（大文字小文字・末尾の区切りは問わない。どちらかが Nothing なら False）。</summary>
    Private Shared Function SameFolder(a As String, b As String) As Boolean
        Dim left As String = FolderPath.Normalize(a)
        Return left IsNot Nothing AndAlso String.Equals(left, FolderPath.Normalize(b), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' フォルダを開く（使い回すビューワで。02 §7.3。M4-101）。編集モードなら、文書を開くときと同じく、未保存の変更を確かめて編集モードを終え（今の文書は
    ''' 閲覧モードで出し直す）、それから開く（02 §7.7）。開いたら、そのフォルダを利用として数える（確かめでやめた・確かめている途中で受けなかったら、
    ''' 数えない。02 §4.3）。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Sub OpenFolder(folder As String)
        If String.IsNullOrEmpty(folder) OrElse IsDisposed Then Return
        If _edit IsNot Nothing Then
            Dim path As String = _editPath
            AfterConfirmingEdits(Sub()
                                     EndEditing()
                                     If path IsNot Nothing AndAlso _viewerReady Then LoadDocument(path, keepScroll:=True)
                                     StartFolder(folder)
                                     AppServices.RecordUsage(folder, True)
                                 End Sub)
            Return
        End If
        StartFolder(folder)
        AppServices.RecordUsage(folder, True)
    End Sub

    ''' <summary>
    ''' ファイルパネルの根を folder にし（今の根の配下でも替える）、根の中身を読み終えたら最初に出す文書を決める（<see cref="AfterPanelRootLoaded"/>）。パネルを
    ''' 隠していたら出してフォーカスを置く（続けて ↑↓ で文書を替えられる。02 §7.2）。集中モードの間は、パネルを出さず、フォーカスも動かさない。
    ''' </summary>
    Private Sub StartFolder(folder As String)
        ' キーで選んで待っているもの・前の知らせはやめる
        _panelBrowse.Cancel()
        ClearPanelNotice()
        _folderStart = folder
        _folderPick = Nothing
        ' ここからは、別の文書を表示し始めるまで、パネルを前の文書に合わせない（根を替えたときの前の文書までの展開もしない）
        _folderOpenedShown = _documentShownVersion
        If Not _focusMode Then SetFilePanelVisible(True)
        ShowFilePanelFolder(folder)
        If Not MainSplit.Panel1Collapsed Then ActiveControl = FileTree
    End Sub

    ''' <summary>
    ''' ファイルパネルの根の中身を読み終えた（02 §7.3。M4-101）。フォルダを開いて最初の文書をまだ決めていなければ決める（<see cref="ChooseFolderStart"/>）。
    ''' 決めた後に同じ根を作り直した（索引を読み込み終えて絞り直した）なら、別の文書を表示し始めるまでは、選んだ文書を選び直す。items は根の中身（節と同じ並び）。
    ''' </summary>
    Private Sub AfterPanelRootLoaded(root As TreeNode, items As List(Of FilePanelItem))
        Dim folder As String = PanelRootPath(root)
        If folder Is Nothing Then Return
        If _folderStart IsNot Nothing Then
            If SameFolder(folder, _folderStart) Then ChooseFolderStart(root, items)
        ElseIf _folderPick IsNot Nothing AndAlso FolderViewActive Then
            Dim node As TreeNode = FindPanelNode(root.Nodes, _folderPick)
            If node IsNot Nothing AndAlso FileTree.SelectedNode IsNot node Then FileTree.SelectedNode = node
        End If
    End Sub

    ''' <summary>node がファイルパネルの根（いちばん上のフォルダ）の節なら、そのフォルダ。そうでなければ Nothing。</summary>
    Private Shared Function PanelRootPath(node As TreeNode) As String
        Dim info As PanelNode = If(node.Parent Is Nothing, TryCast(node.Tag, PanelNode), Nothing)
        Return If(info IsNot Nothing AndAlso info.Kind = PanelNodeKind.Folder, info.Path, Nothing)
    End Function

    ''' <summary>
    ''' フォルダを開いて根を読み終えた: 最初に出す文書（README.md、なければ先頭の Markdown。<see cref="FilePanelListing.InitialDocument"/>）をパネルで選び、
    ''' このビューワで開く（履歴に積む。利用は 3 秒表示してから数える。02 §4.3）。キーで選んだときと同じく、編集モードの間（決める前に入り直した）・10MB を
    ''' 超える文書・クラウドのみの文書は選ぶだけにし、Enter で開けることを知らせる（02 §7.2）。出す文書がなければ知らせる（<see cref="ShowFolderNotice"/>）。
    ''' </summary>
    Private Sub ChooseFolderStart(root As TreeNode, items As List(Of FilePanelItem))
        _folderStart = Nothing
        Dim first As FilePanelItem = FilePanelListing.InitialDocument(items)
        If first Is Nothing Then
            ' 根のフォルダを選ぶ（選びがないと、パネルにフォーカスを置いたときに「..（上のフォルダ）」が選ばれ、Enter で上へ移ってしまう。↓ でサブフォルダへ移れる）
            If FileTree.SelectedNode IsNot root Then FileTree.SelectedNode = root
            ' サブフォルダがあれば、そこから選べることを添える（索引で絞られて何もなければ添えない）
            ShowFolderNotice(FolderNoMarkdownText & If(items.Any(Function(item) item.IsFolder), FolderChooseInSubfolderText, ""), FolderNoMarkdownStatus)
            Return
        End If
        Dim node As TreeNode = root.Nodes(items.IndexOf(first))
        Dim info As PanelNode = DirectCast(node.Tag, PanelNode)
        _folderPick = info.Path
        ' コードで選ぶので、キーで選んだときの待ちは始まらない（利用者が動かした数にも入れない）
        FileTree.SelectedNode = node
        If String.Equals(info.Path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
        Dim notice As String = If(_edit IsNot Nothing, PanelEditingText,
                                  If(ViewerDocument.NeedsConfirmation(info.Size), PanelLargeText, If(info.IsCloudOnly, PanelCloudText, Nothing)))
        If notice IsNot Nothing Then
            MessageLabel.PlainText = notice
            ShowFolderNotice(FolderChooseText, notice)
            Return
        End If
        OpenDocument(info.Path)
        RecordUsageAfterDwell(info.Path)
    End Sub

    ''' <summary>
    ''' ファイルパネルの根を読めなかった（読めなかった行は呼び出し側が出した）。フォルダを開いて最初の文書を決めていなければ、知らせる（決めるのはやめずに、
    ''' 根を読み直して〔F5・根を開き直す・索引の読み込み〕読めたときに決める。02 §7.3）。
    ''' </summary>
    Private Sub PanelRootFailed(node As TreeNode)
        If _folderStart Is Nothing OrElse Not SameFolder(PanelRootPath(node), _folderStart) Then Return
        ShowFolderNotice(FolderUnreadableText, FolderUnreadableStatus)
    End Sub

    ''' <summary>
    ''' フォルダを開いて出す文書がなかった: 文書を出していなければ（履歴に今の文書がない）本文に bodyText を出し（本文を用意する前なら、用意したときに出す）、
    ''' 出していれば（使い回したビューワ）その文書はそのままにして、ステータスバーに statusText を出す（02 §7.3）。
    ''' </summary>
    Private Sub ShowFolderNotice(bodyText As String, statusText As String)
        If _history.Current IsNot Nothing Then
            MessageLabel.PlainText = statusText
            Return
        End If
        _folderNotice = bodyText
        If _viewerReady AndAlso _page IsNot Nothing Then _page.ShowNotice(bodyText)
    End Sub

    ' ---- 自動リロード（02 §7.4、04 §4.4。M2-44。監視と知らせのまとめは DocumentReloadWatcher。M3-00f） ----

    ''' <summary>表示中の文書のフォルダの監視と、知らせのまとめ（Load で作る）。</summary>
    Private _reload As DocumentReloadWatcher

    ''' <summary>ファイルパネル・目次の項目のヒントが消えずに残らないようにする見張り（Load で作る。M4-232a）。</summary>
    Private _fileTips As TreeToolTipGuard
    Private _tocTips As TreeToolTipGuard

    ''' <summary>ステータスバーに出している自動リロードの知らせ（削除された・表示できなかった。読み込めたら消す。出していなければ Nothing）。</summary>
    Private _reloadNotice As String

    ''' <summary>利用者が始めた読み込み（開く・F5）の版（読み込み中でなければ 0。その間は自動リロードを待たせる）。</summary>
    Private _userLoadVersion As Integer

    ''' <summary>自動リロードの監視を作る（Load で 1 回。利用者の読み込みの間は、読み直しを待たせる）。</summary>
    Private Sub CreateReloadWatcher()
        _reload = New DocumentReloadWatcher(Me, ReloadTimer, "ビューワ", Function() _userLoadVersion <> 0)
        AddHandler _reload.ReloadDue, AddressOf Reload_ReloadDue
        AddHandler _reload.StateChanged, AddressOf Reload_StateChanged
    End Sub

    ''' <summary>
    ''' 表示した文書の自動リロードを始める（02 §7.4）。文書のフォルダを監視する。同じフォルダを監視していれば、監視はそのままで文書だけを替える。
    ''' 張れなかった場所（NAS・長いパス・エラーが続いたなど）と応答しない場所では、ステータスバーの自動リロードを「無効」にする。
    ''' </summary>
    Private Sub WatchDocument(path As String)
        Dim folder As String = FolderPath.GetParent(path)
        If folder Is Nothing Then
            StopWatchingDocument()
            Return
        End If
        _reload.SetDocument(path)
        _reload.Watch(folder)
    End Sub

    ''' <summary>自動リロードをやめる（監視を外し、待っている知らせを捨てる）。ステータスバーの状態も消す。</summary>
    Private Sub StopWatchingDocument()
        _reload.StopWatching()
        _reload.SetDocument(Nothing)
    End Sub

    ''' <summary>監視の状態を、ステータスバーに出す。</summary>
    Private Sub Reload_StateChanged(sender As Object, e As EventArgs)
        Select Case _reload.State
            Case DocumentReloadWatcher.WatchState.Watching
                SetStatusLabel(AutoReloadLabel, "自動リロード: 有効")
            Case DocumentReloadWatcher.WatchState.Failed
                SetStatusLabel(AutoReloadLabel, "自動リロード: 無効（監視できません）")
            Case DocumentReloadWatcher.WatchState.Stalled
                SetStatusLabel(AutoReloadLabel, "自動リロード: 無効（場所が応答しません）")
            Case Else
                SetStatusLabel(AutoReloadLabel, "")
        End Select
    End Sub

    ''' <summary>読み直す時になった（知らせをまとめた後）。出している文書の知らせなら、見えている位置を保って読み直す。</summary>
    Private Sub Reload_ReloadDue(sender As Object, e As EventArgs)
        Dim path As String = _history.Current
        If IsDisposed OrElse path Is Nothing OrElse Not _viewerReady OrElse Not String.Equals(path, _reload.Document, StringComparison.OrdinalIgnoreCase) Then Return
        ' 編集モードでは、手元の印と比べてから読み直す（未保存の変更があれば読み直さない。02 §7.7）
        If _edit IsNot Nothing Then
            ReloadWhileEditing()
            Return
        End If
        LoadDocument(path, keepScroll:=True, reloading:=True)
    End Sub

    ''' <summary>
    ''' 自動リロードで読めなかった（共有違反・書いている途中）。間を置いて、<see cref="AutoReload.RetryCount"/> 回までやり直す。だめなら前の表示を残す（知らせは出さない）。
    ''' 待つ間に別の読み込みが始まったら（新しい知らせ・利用者の操作）、やり直さない。
    ''' </summary>
    Private Async Sub RetryAutoReload(version As Integer, path As String)
        Dim retry As Boolean = Await _reload.WaitForRetryAsync()
        If IsDisposed Then Return
        If Not retry Then
            AppServices.Log.Write(LogLevel.Info, "ビューワの自動リロードで、やり直しても読めなかったので、前の表示を残す: " & path)
            Return
        End If
        If version <> _loadVersion OrElse Not _viewerReady OrElse Not String.Equals(path, _reload.Document, StringComparison.OrdinalIgnoreCase) Then Return
        If _edit IsNot Nothing Then
            ReloadWhileEditing()
            Return
        End If
        LoadDocument(path, keepScroll:=True, reloading:=True)
    End Sub

    ''' <summary>自動リロードの知らせを、ステータスバーに出す（読み込めたら消す）。</summary>
    Private Sub ShowReloadNotice(text As String)
        MessageLabel.PlainText = text
        _reloadNotice = MessageLabel.PlainText
    End Sub

    ''' <summary>自動リロードの知らせを消す（その後にほかの知らせ〔リンクなど〕を出していたら、そちらは残す）。</summary>
    Private Sub ClearReloadNotice()
        If _reloadNotice Is Nothing Then Return
        If MessageLabel.PlainText = _reloadNotice Then MessageLabel.PlainText = ""
        _reloadNotice = Nothing
    End Sub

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

    ''' <summary>OS のシャットダウンの前に、閉じずに状態を設定へ書く（HostForm が保存の前に呼ぶ。確かめは出さない。編集モードの未保存の確かめは変えない。何度呼んでもよい。M4-366）。</summary>
    Friend Sub SaveStateForShutdown()
        If IsDisposed OrElse Not _layoutReady Then Return
        SaveWindowState()
    End Sub

    Private Sub ViewerForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        _panelBrowse.Cancel()
        ' 順番を待っている読み込みと、時間切れの後の読み直しをやめる（閉じた後に、クラウドのみの文書のダウンロードが始まらないように。M4-329）
        _loadVersion += 1
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        SaveWindowState()
        DiscardPrefetch(_prefetch)
        _prefetch = Nothing
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then RemoveHandler service.Loaded, AddressOf IndexService_Loaded
        If _reload IsNot Nothing Then _reload.Dispose()
        If _fileTips IsNot Nothing Then _fileTips.Dispose()
        If _tocTips IsNot Nothing Then _tocTips.Dispose()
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
            ' ファイルパネルの字下げ（96 DPI で 12px。TreeView.Indent は WinForms が DPI に合わせない。03 §4、M4-09）
            FileTree.Indent = LogicalToDeviceUnits(FileTreeIndent)
        Finally
            _applyingDpiLayout = False
        End Try
        ' ツールバーのボタンの幅も DPI に合わせて変わるので、パスの欄の幅を合わせ直す（M3-00m）
        FitPathLabel()
    End Sub

    ''' <summary>最初に出した後に、ボタンの幅が決まった状態で、ツールバーのパスの欄の幅を合わせ直す（M3-00m）。</summary>
    Private Sub ViewerForm_Shown(sender As Object, e As EventArgs) Handles MyBase.Shown
        FitPathLabel()
    End Sub

    ''' <summary>分割の位置を、両側の最小の幅に収めて設定する（収まらないほど狭ければ変えない）。</summary>
    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim maximum As Integer = split.Width - split.SplitterWidth - split.Panel2MinSize
        If maximum < split.Panel1MinSize Then Return
        split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(distance, maximum))
    End Sub

    Private Function ToDevice(logical As Integer) As Integer
        Return SplitLayout.ToDevice(logical, DeviceDpi)
    End Function

    Private Function ToLogical(device As Integer) As Integer
        Return SplitLayout.ToLogical(device, DeviceDpi)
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
