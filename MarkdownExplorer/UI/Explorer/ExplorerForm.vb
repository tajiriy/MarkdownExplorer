Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

''' <summary>
''' エクスプローラウィンドウ（03 §1）。配置はデザイナ（ExplorerForm.Designer.vb）にあり、ここにはイベントの処理と表示のロジックだけを書く。
''' 中身（検索、サイドバーなど）は、M1 の各タスクで足していく。
''' </summary>
Public Class ExplorerForm

    Private ReadOnly _enumerator As IDirectoryEnumerator = New Win32DirectoryEnumerator()

    ''' <summary>ペイン（位置の順。デザイナで 3 つ作っておき、並べ方に合わせて見せる。02 §5.1。M4-171）。</summary>
    Private ReadOnly _panes As ExplorerPane()

    Public Sub New()
        ' この呼び出しはデザイナーで必要です。
        InitializeComponent()
        _panes = {New ExplorerPane(ItemList1, PaneHeader1, PaneHost1), New ExplorerPane(ItemList2, PaneHeader2, PaneHost2),
                  New ExplorerPane(ItemList3, PaneHeader3, PaneHost3)}
    End Sub

    ''' <summary>アクティブなペイン（今のタブの <see cref="ExplorerTab.ActiveIndex"/> の位置。02 §5.1。M4-171）。</summary>
    Private ReadOnly Property ActivePane As ExplorerPane
        Get
            Return _panes(CurrentTab.ActiveIndex)
        End Get
    End Property

    ''' <summary>pane の位置（見つからなければ -1）。</summary>
    Private Function PositionOf(pane As ExplorerPane) As Integer
        Return Array.IndexOf(_panes, pane)
    End Function

    ''' <summary>一覧（イベントの sender）のペイン。一覧でなければアクティブなペイン（04 §3。M4-181）。</summary>
    Private Function PaneOf(sender As Object) As ExplorerPane
        For Each pane As ExplorerPane In _panes
            If pane.List Is sender Then Return pane
        Next
        Return ActivePane
    End Function

    ''' <summary>移動の版の通し番号（ペインの移動の版は、ここから振る。ペインの間で同じ値にならないように。04 §3。M4-172）。</summary>
    Private _navigationSerial As Integer

    ''' <summary>pane の移動の版を上げる（待っている移動の結果で移らないように）。</summary>
    Private Sub BumpNavigation(pane As ExplorerPane)
        _navigationSerial += 1
        pane.NavigationVersion = _navigationSerial
    End Sub

    ''' <summary>今のタブで見えているペイン（並べ方の数だけ。位置の順。02 §5.1。M4-172）。</summary>
    Private ReadOnly Property VisiblePanes As IEnumerable(Of ExplorerPane)
        Get
            Return _panes.Take(CurrentTab.Panes.Count)
        End Get
    End Property

    ''' <summary>選択の表示を更新する予約があるか（続けて届く選択の変化を、1 回の数え直しにまとめる。M1-26）。</summary>
    Private _selectionUpdatePending As Boolean

    ' パンくず（M1-17）。表示中のフォルダの階層
    Private _breadcrumbSegments As New List(Of BreadcrumbSegment)()
    ' 区切りのドロップダウン（M1-18）で、中のフォルダを読んでいる途中のものと、その区切り（開いたまま並べ直した・閉じたら取り消す）
    Private _breadcrumbMenuCancellation As CancellationTokenSource
    Private _breadcrumbMenuOwner As ToolStripDropDownButton
    ''' <summary>区切りのドロップダウンに並べるフォルダの数の上限（07 §1 #14）。</summary>
    Private Const MaxBreadcrumbMenuItems As Integer = 500

    ' サイドバー（M1-23）。_driveQueries は、表示名とアイコンを問い合わせ中のドライブ（同じドライブに重ねて問い合わせないため）
    Private _drivesNode As TreeNode
    Private ReadOnly _driveQueries As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ' アイコン（M1-12）: 拡張子ごとのキャッシュと、ファイルごとに取ったもの
    Private ReadOnly _keyIcons As New Dictionary(Of String, ShellIconInfo)(StringComparer.Ordinal)
    Private ReadOnly _fileIcons As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _pendingFileIcons As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _fileIconLoader As PerFileIconLoader

    ' DPI に合わせる配置（M1-01b）。WinForms（.NET Framework 4.8）は分割の位置を DPI に合わせて広げないので、96 DPI での値（デザイナの値と、利用者が
    ' 変えた後の値）を持っておき、起動時と DPI が変わったときに合わせ直す（一覧の列の幅は、ペインが持つ）
    Private _logicalSidebarWidth As Integer
    Private _logicalPreviewWidth As Integer
    ' プレビューを下に出したときの高さ（M4-81。0 なら、まだ決めていない〔利用者が分割を動かすまで、領域の半分で出す〕）
    Private _logicalPreviewHeight As Integer
    Private _applyingDpiLayout As Boolean

    ''' <summary>最初に開くフォルダ（Nothing なら %USERPROFILE%）。表示する前にホストが設定する。</summary>
    Friend Property InitialFolder As String

    ''' <summary>最初に開くフォルダで選ぶ項目の名前（Nothing なら選ばない。ビューワの「ファイルの場所を開く」。M2-49）。表示する前にホストが設定する。</summary>
    Friend Property InitialSelection As String

    ''' <summary>
    ''' 最初に開くフォルダが zip の中でもよいか（False なら、zip の中のパスは見つからないパスと同じに扱う。起動の引数。02 §5.6。M4-106）。表示する前にホストが
    ''' 設定する。
    ''' </summary>
    Friend Property InitialAllowsArchive As Boolean = True

    ''' <summary>
    ''' 開いたときに、検索ボックスにフォーカスを置いて候補を出すか（02 §3.1、05 §3 の Q15。M1-87）。表示するフォルダの指定がない起動（引数なし）では True、
    ''' 指定がある起動・Ctrl+N・中クリックなどでは False（一覧にフォーカスを置く）。表示する前にホストが設定する。
    ''' </summary>
    Friend Property FocusSearchOnStart As Boolean

    ''' <summary>
    ''' 最初のフォルダへ移った操作の種類（利用として数えるか。02 §4.3、M1-91）。起動時のフォルダ・Ctrl+N は None（数えない）、中クリックで開いたときは、
    ''' 開いた元の種類（検索結果・一覧など）。表示する前にホストが設定する。
    ''' </summary>
    Friend Property InitialSource As NavigationSource

    ''' <summary>
    ''' このウィンドウを開いたウィンドウ（Ctrl+N・中クリック。M1-24）。あれば、その大きさと最大化を引き継いで少しずらして出す（M1-25）。
    ''' なければ、最後に閉じたウィンドウの位置と大きさ（設定）で出す。
    ''' </summary>
    Friend Property PlacementSource As Form

    ''' <summary>
    ''' 使い回せる（閉じる途中でない）。ショートカットの作成・zip の処理の途中で閉じようとしたウィンドウは、作業を終えたら閉じ直すので、起動の引数・ビューワから
    ''' 場所を開くときに選ばない（開いた場所がすぐに閉じて消えないように。M4-151）。
    ''' </summary>
    Friend ReadOnly Property CanReuse As Boolean
        Get
            Return Not IsDisposed AndAlso Not _closeAfterShortcuts AndAlso Not _closeAfterZipJob
        End Get
    End Property

    ''' <summary>初回セットアップ（02 §2.2、M1-103）: 最初のエクスプローラウィンドウを出した後に、その上にモーダルで出す（.md だけの起動では出さない）。</summary>
    Private Sub ExplorerForm_Shown(sender As Object, e As EventArgs) Handles MyBase.Shown
        If AppServices.TakeSetupPending() Then BeginInvoke(New MethodInvoker(AddressOf ShowFirstRunSetup))
        ' プレビューの WebView2 は、ウィンドウを出した後のアイドルのときに用意する（M2-01）。プレビューペインを隠していれば、出すときまで用意しない（M2-29a）
        If Not _previewHidden Then SchedulePreviewInitialization()
    End Sub

    Private Sub ShowFirstRunSetup()
        If IsDisposed Then Return
        Using setup As New SetupForm()
            setup.ShowDialog(Me)
        End Using
        If IsDisposed Then Return
        ' ルートを決めた（または「後で」）。候補表示・検索結果の「ルートがありません」の知らせを直す
        If ActivePane.IsShowingResults Then
            If ActivePane.ShowingCandidates Then ShowCandidates(ActivePane) Else If Not String.IsNullOrWhiteSpace(SearchBox.Text) Then RunSearch(ActivePane)
        End If
    End Sub

    Private Sub ExplorerForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 画面のフォント（02 §10、M4-12）
        UiFonts.Apply(Me)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
        ' 題は、最初のフォルダを読み終えるまでもアプリの名前と版（03 §4。M4-29）
        Text = Core.Startup.AppTitle.Format(Nothing, My.Application.Info.Version)
        ' 検索の範囲は、最後に選んだ範囲から始める（02 §3.3、M4-03）
        SetScopeWithoutRemembering(AppServices.Settings.Search.LastScope)
        ' システムのイメージリストを、ドライブなどのアイコンを問い合わせる前に用意しておく（ShellIcons.SmallImageList の説明。M4-34a）
        ShellIcons.SmallImageList()
        For Each pane As ExplorerPane In _panes
            ApplyListRowSpacing(pane)
        Next
        _fileIconLoader = New PerFileIconLoader(AddressOf FileIconLoaded)
        For Each pane As ExplorerPane In _panes
            UpdateSortArrow(pane)
        Next
        ' デザイナの列の幅と分割の位置は 96 DPI での値。フォームの自動拡大（AutoScaleMode.Dpi）はこれらを広げないので、ここで合わせる（列はペインごと。M4-171）
        For Each pane As ExplorerPane In _panes
            pane.DesignerColumns = pane.List.Columns.Cast(Of ColumnHeader)().ToArray()
            pane.LogicalColumnWidths = pane.DesignerColumns.Select(Function(column) column.Width).ToArray()
        Next
        _logicalSidebarWidth = MainSplit.SplitterDistance
        _logicalPreviewWidth = ContentSplit.Panel2.Width
        _layoutReady = True
        CreatePreviewParts()
        RestoreWindowState()
        ' プレビューの位置（右・下。M4-81）に分割の向きを合わせる（大きさは次で DPI に合わせて戻す）
        ApplyPreviewPosition()
        ApplyDpiLayout()
        UpdateNavigationButtons(ActivePane)
        InitializeSidebar()
        StartIndexStatus()
        StartSearch()
        ' タブの帯（02 §5.1、M4-19）
        InitializeTabs()
        Dim firstFolder As String = If(InitialFolder, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
        ' ペインを並べる（起動は最後に選んだ並べ方、新しいウィンドウは開いたウィンドウの今のタブと同じ。02 §5.1。M4-174）
        StartPanes(firstFolder)
        LoadFolder(ActivePane, New FolderLoad(firstFolder) With {.SelectName = If(InitialFolder Is Nothing, Nothing, InitialSelection), .Usage = InitialSource, .AllowArchive = InitialAllowsArchive})
        ' 開いたときのフォーカス（02 §3.1）。検索ボックスなら候補を出す（フォーカスしただけでは出さないので、ここで出す。M4-01）。フォルダは読み込んだ後も、Esc で見られる
        ActiveControl = If(FocusSearchOnStart, DirectCast(SearchBox, Control), ActivePane.List)
        If FocusSearchOnStart Then ShowCandidates(ActivePane)
        ' Markdown から起動して名前索引の読み込みを遅らせていたら、ここで始める（索引の知らせを受ける用意をした後。04 §10、M2-57）
        AppServices.EnsureIndexStarted()
        ' 右クリックの「VS Code で開く」を出すかを決めるため、VS Code を裏で探し始める（プロセスで 1 回。02 §5.4。M4-97）
        AppServices.FindVsCodeAsync()
    End Sub

    ''' <summary>ステータスバーの索引の状態の更新を、まとめて待っているなら 1。</summary>
    Private _indexStatusPending As Integer

    ''' <summary>ステータスバーに索引の状態（件数・監視・未接続・スキャンの進捗）を出し始める（02 §2.5、03 §1 の (6)、M1-61）。</summary>
    Private Sub StartIndexStatus()
        Dim service As IndexService = AppServices.Index
        If service Is Nothing Then Return
        AddHandler service.StatusChanged, AddressOf IndexService_StatusChanged
        RequestIndexStatus(service)
    End Sub

    ''' <summary>索引の状態が変わったかもしれない（いろいろなスレッドから、続けて届く）。</summary>
    Private Sub IndexService_StatusChanged(sender As Object, e As EventArgs)
        RequestIndexStatus(DirectCast(sender, IndexService))
    End Sub

    ''' <summary>
    ''' 少し待って（続けて届く知らせを 1 回にまとめる）、UI スレッドの外で状態を取り、UI スレッドで表示する（件数は索引のロックの中で取るので、
    ''' UI スレッドでは取らない）。
    ''' </summary>
    Private Sub RequestIndexStatus(service As IndexService)
        If Interlocked.Exchange(_indexStatusPending, 1) <> 0 Then Return
        Task.Run(
            Async Function()
                Await Task.Delay(IndexStatusInterval)
                Interlocked.Exchange(_indexStatusPending, 0)
                Dim status As IndexStatus
                Try
                    status = service.GetStatus()
                Catch ex As ObjectDisposedException
                    ' 終了中
                    Return
                Catch ex As Exception
                    ' 想定外（表示が古いままになるだけなので、記録して続ける）
                    AppServices.Log.Write(LogLevel.Error, "索引の状態を取れなかった", ex)
                    Return
                End Try
                Try
                    If IsHandleCreated AndAlso Not IsDisposed Then BeginInvoke(New Action(Sub() ShowIndexStatus(status)))
                Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException
                    ' ウィンドウを閉じた
                End Try
            End Function)
    End Sub

    ''' <summary>索引の状態の表示を更新する間隔（スキャンの進捗が続けて届いても、これより多くは描き直さない）。</summary>
    Private Shared ReadOnly IndexStatusInterval As TimeSpan = TimeSpan.FromMilliseconds(250)

    Private Sub ShowIndexStatus(status As IndexStatus)
        If IsDisposed Then Return
        IndexStatusLabel.Text = status.IndexText
        WatchStatusLabel.Text = status.WatchText
        ScanStatusLabel.Text = status.ScanText
    End Sub

    ''' <summary>
    ''' 列の幅と分割の位置を 96 DPI での値として覚え終えた（Load の途中で立てる）。それまでは、InitializeComponent の中や Load の前に起きる、
    ''' 分割・列の幅・DPI のイベントを無視する（タブとアクティブなペインもまだないことがある）。
    ''' </summary>
    Private _layoutReady As Boolean

    ''' <summary>
    ''' DPI が変わった（拡大率の違うモニターへ移った）。フォームの拡大は WinForms が行うので、その後で列の幅と分割の位置を合わせる。
    ''' このイベントは WinForms が拡大する前に来るので、拡大の途中の幅を利用者の変更として覚えないように、合わせ終わるまで止める。
    ''' </summary>
    Private Sub ExplorerForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        If Not _layoutReady Then Return
        _applyingDpiLayout = True
        BeginInvoke(New MethodInvoker(AddressOf ApplyDpiLayout))
    End Sub

    ''' <summary>列の幅と分割の位置を、今の DPI に合わせる。</summary>
    Private Sub ApplyDpiLayout()
        _applyingDpiLayout = True
        Try
            ' 一覧に出している列の幅（列は表示によって足し外しするので、デザイナの並びでの位置で引く。ペインごと。M4-171）
            For Each pane As ExplorerPane In _panes
                For Each column As ColumnHeader In pane.List.Columns
                    Dim slot As Integer = Array.IndexOf(pane.DesignerColumns, column)
                    If slot >= 0 AndAlso slot < pane.LogicalColumnWidths.Length Then column.Width = ToDevice(pane.LogicalColumnWidths(slot))
                Next
            Next
            ' 隠しているサイドバー（M4-88）は、出すときに合わせる
            If SidebarVisible Then SetSplitterDistance(MainSplit, ToDevice(_logicalSidebarWidth))
            SetPreviewSize()
            ' サイドバーの字下げ（TreeView.Indent も WinForms が DPI に合わせない。M4-08）
            SidebarTree.Indent = LogicalToDeviceUnits(SidebarIndent)
            ' 行の間（M4-34。文字の高さが変わっていれば測り直す）
            TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))
            For Each pane As ExplorerPane In _panes
                ApplyListRowSpacing(pane)
            Next
        Finally
            _applyingDpiLayout = False
        End Try
    End Sub

    ''' <summary>分割の位置を、両側の最小の大きさに収めて設定する（収まらないほど狭ければ変えない）。</summary>
    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim maximum As Integer = SplitLength(split) - split.SplitterWidth - split.Panel2MinSize
        If maximum < split.Panel1MinSize Then Return
        split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(distance, maximum))
    End Sub

    ''' <summary>分割する向きの長さ（左右に分けるなら幅、上下に分けるなら高さ）。</summary>
    Private Shared Function SplitLength(split As SplitContainer) As Integer
        Return If(split.Orientation = Orientation.Vertical, split.Width, split.Height)
    End Function

    ''' <summary>
    ''' プレビューの大きさを、今の位置で覚えている値（右なら幅、下なら高さ。96 DPI での値）に戻す（M4-81）。下の高さが決まっていない間は、一覧とプレビューの
    ''' 領域の半分にする（利用者が分割を動かすまで覚えない。02 §6.1）。呼ぶ側が _applyingDpiLayout を立てる（利用者が変えた大きさとして覚え直さない）。
    ''' </summary>
    Private Sub SetPreviewSize()
        Dim available As Integer = SplitLength(ContentSplit) - ContentSplit.SplitterWidth
        Dim size As Integer
        If PreviewAtBottom Then
            size = If(_logicalPreviewHeight > 0, ToDevice(_logicalPreviewHeight), available \ 2)
        Else
            size = ToDevice(_logicalPreviewWidth)
        End If
        SetSplitterDistance(ContentSplit, available - size)
    End Sub

    Private Function ToDevice(logical As Integer) As Integer
        Return CInt(Math.Round(logical * DeviceDpi / 96.0))
    End Function

    Private Function ToLogical(device As Integer) As Integer
        Return CInt(Math.Round(device * 96.0 / DeviceDpi))
    End Function

    ' 利用者が列の幅や分割の位置を変えたら、96 DPI での値として覚える（DPI が変わったときと、M1-25 で保存するときに使う）
    Private Sub ItemList_ColumnWidthChanged(sender As Object, e As ColumnWidthChangedEventArgs) Handles ItemList1.ColumnWidthChanged, ItemList2.ColumnWidthChanged, ItemList3.ColumnWidthChanged
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        ' 列の幅はペインごと（M4-171）
        Dim pane As ExplorerPane = PaneOf(sender)
        If e.ColumnIndex >= pane.List.Columns.Count Then Return
        ' 列は表示によって足し外しするので、デザイナの並びでの位置に覚える（M3-08）
        Dim slot As Integer = Array.IndexOf(pane.DesignerColumns, pane.List.Columns(e.ColumnIndex))
        If slot < 0 OrElse slot >= pane.LogicalColumnWidths.Length Then Return
        pane.LogicalColumnWidths(slot) = ToLogical(pane.List.Columns(e.ColumnIndex).Width)
    End Sub

    Private Sub MainSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles MainSplit.SplitterMoved
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        _logicalSidebarWidth = ToLogical(MainSplit.SplitterDistance)
    End Sub

    ''' <summary>利用者が一覧とプレビューの分割を動かしている（SplitterMoving はマウス・キーで動かしたときだけ起きる。M4-81）。</summary>
    Private _userMovingContentSplitter As Boolean

    Private Sub ContentSplit_SplitterMoving(sender As Object, e As SplitterCancelEventArgs) Handles ContentSplit.SplitterMoving
        _userMovingContentSplitter = True
    End Sub

    ''' <summary>
    ''' 分割の操作を終えた（ボタン・キーを離した）。取り消した（Esc）ときは SplitterMoved が起きないので、印を落とす。SplitterMoved はこの後で起きうるので、
    ''' 今のメッセージを処理し終えてから落とす（後の、ウィンドウの大きさの変化などで動いた位置を、利用者の操作として覚えないように）。
    ''' </summary>
    Private Sub ContentSplit_InputEnded(sender As Object, e As EventArgs) Handles ContentSplit.MouseUp, ContentSplit.KeyUp
        If Not _userMovingContentSplitter OrElse Not IsHandleCreated Then Return
        BeginInvoke(New MethodInvoker(Sub() _userMovingContentSplitter = False))
    End Sub

    Private Sub ContentSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles ContentSplit.SplitterMoved
        Dim byUser As Boolean = _userMovingContentSplitter
        _userMovingContentSplitter = False
        ' プレビューペインを隠している間（M2-29a）は、大きさを覚え直さない
        If _applyingDpiLayout OrElse _previewHidden OrElse Not _layoutReady Then Return
        ' 位置ごとに覚える（右なら幅、下なら高さ。M4-81）。下の高さは、利用者が分割を動かしたときだけ覚える（決まっていない間は領域の半分にし直すので、
        ' ウィンドウの大きさの変化などで動いた位置を覚えない。02 §6.1）
        If PreviewAtBottom Then
            If byUser Then _logicalPreviewHeight = ToLogical(ContentSplit.Panel2.Height)
        Else
            _logicalPreviewWidth = ToLogical(ContentSplit.Panel2.Width)
        End If
    End Sub

    ''' <summary>
    ''' 一覧とプレビューの領域の大きさが変わった（ウィンドウの大きさを変えた・最大化した・最小化から戻した）。プレビューの位置を替えられずに待っていれば替え、
    ''' 下の高さが決まっていない間は、領域の半分にし直す（02 §6.1。M4-81）。
    ''' </summary>
    Private Sub ContentSplit_SizeChanged(sender As Object, e As EventArgs) Handles ContentSplit.SizeChanged
        If _applyingDpiLayout OrElse Not _layoutReady Then Return
        If _previewPositionPending Then
            ApplyPreviewPosition()
        ElseIf PreviewAtBottom AndAlso _logicalPreviewHeight <= 0 AndAlso Not _previewHidden Then
            _applyingDpiLayout = True
            Try
                SetPreviewSize()
            Finally
                _applyingDpiLayout = False
            End Try
        End If
    End Sub

    ''' <summary>フォルダを開く（M1-11）。履歴に足す（M1-16）。</summary>
    Private Sub NavigateTo(pane As ExplorerPane, path As String)
        LoadFolder(pane, New FolderLoad(path))
    End Sub

    ''' <summary>フォルダを開く（source は移った操作の種類。利用として数えるかを決める。02 §4.3、M1-91）。</summary>
    Private Sub NavigateTo(pane As ExplorerPane, path As String, source As NavigationSource)
        LoadFolder(pane, New FolderLoad(path) With {.Usage = source})
    End Sub

    ''' <summary>
    ''' フォルダへ移り終えた（M1-91）。source によって、すぐ、または <see cref="UsagePolicy.DwellTime"/> 表示し続けたら、利用として記録する
    ''' （その間に別のフォルダへ移ったら数えない。ウィンドウを閉じたときも数えない）。zip の中へ移ったときは、zip の中のフォルダは数えず、数える操作で
    ''' zip に入った（enteredZip。ほかの場所から入った）ときだけ、zip ファイルを開いたとしてすぐ数える（02 §5.6。M4-106）。
    ''' </summary>
    Private Sub NoteNavigation(pane As ExplorerPane, path As String, source As NavigationSource, Optional enteredZip As Boolean = True)
        If IsZipVirtual(pane, path.TrimEnd("\"c), isFolder:=True) Then
            If enteredZip AndAlso UsagePolicy.TimingOf(source) <> UsageTiming.Never Then AppServices.RecordUsage(pane.Archive.ZipPath, False)
            Return
        End If
        Select Case UsagePolicy.TimingOf(source)
            Case UsageTiming.Immediately
                AppServices.RecordUsage(path, True)
            Case UsageTiming.AfterDwell
                ' 表示し続けたかは、別のフォルダを表示したか（ペインの FolderShownVersion）で見る（同じフォルダの読み直し〔Ctrl+H など〕・開けなかった移動では途切れない）
                ' 出したペインがその間アクティブのままだったときだけ数える（アクティブでなくなると ActiveVersion を上げる。02 §5.1。M4-172）
                Dim version As Integer = pane.FolderShownVersion
                Dim activeVersion As Integer = pane.ActiveVersion
                Task.Delay(UsagePolicy.DwellTime).ContinueWith(
                    Sub(done) PostToUi(
                        Sub()
                            If IsDisposed OrElse pane IsNot ActivePane OrElse version <> pane.FolderShownVersion OrElse activeVersion <> pane.ActiveVersion OrElse
                               Not String.Equals(pane.Contents.Path, path, StringComparison.OrdinalIgnoreCase) Then Return
                            AppServices.RecordUsage(path, True)
                        End Sub))
        End Select
    End Sub

    ''' <summary>
    ''' サイドバーを用意する（02 §4.1）。ドライブの節を置き、その上にピン留め・よく使う・最近使ったの節を足す（M1-92〜）。
    ''' アイコンは OS の小さいアイコンの大きさにする。0 番は空の絵（アイコンを取るまでと、知らせの行）。節の見出しも、ほかの項目と同じくツリーの
    ''' 開閉の印で開閉し、アイコンを付ける（子が見出しより一段右に下がる。03 §4。M4-37）。
    ''' </summary>
    Private Sub InitializeSidebar()
        SidebarImageList.ImageSize = SystemInformation.SmallIconSize
        ' ImageList は絵を写して持つので、渡した絵は捨てる
        Using blank As New Bitmap(SidebarImageList.ImageSize.Width, SidebarImageList.ImageSize.Height)
            SidebarImageList.Images.Add(blank)
        End Using
        ' 字下げを詰める（96 DPI で 12px。デザイナの値は DPI に合わせて広がらないので、ここで決める。03 §4、M4-08）
        SidebarTree.Indent = LogicalToDeviceUnits(SidebarIndent)
        TreeViewStyle.Apply(SidebarTree)
        _drivesNode = New TreeNode("ドライブ／ネットワーク") With {.ImageIndex = 0, .SelectedImageIndex = 0}
        SidebarTree.Nodes.Add(_drivesNode)
        SetSectionIcon(_drivesNode, ThisPcShellName)
        LoadDrives()
        ' ピン留めの節（M1-92）を一番上に、その下によく使う・最近使った（M1-96・M1-96a）を足す
        StartPins()
        TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))
    End Sub

    ''' <summary>サイドバー・一覧の行の間に足す高さ（96 DPI での値。行を少し空ける。03 §4。M4-34）。</summary>
    Private Const RowSpacing As Integer = 4

    ''' <summary>
    ''' 一覧の行の間を空ける（M4-34・M4-34a）。詳細表示の行の高さは、小さいアイコンのイメージリストの絵の高さと文字の高さで決まるので、一覧には、
    ''' 行の高さにしたい高さの空白の絵のイメージリスト（<see cref="ListRowSpacer"/>）を貼り、名前の列のアイコンは自分で縦の中央に描く
    ''' （<see cref="DrawEntryName"/>・<see cref="DrawResultName"/>）。OS が決める行の高さは、絵が文字より高いかどうかで足し方が変わるので、
    ''' アイコンの高さの絵で既定の行の高さを読み、それに <see cref="RowSpacing"/> を足した高さになるよう、絵の高さを読み直して合わせる
    ''' （サイドバーと同じだけ空ける）。画面のフォント・DPI が変わったら呼び直す。イメージリストはペインの一覧ごと（ペイン 2・3 の一覧にも、ペイン 1 の
    ''' イメージリストの絵の高さを当てていて、行が空かなかった。M4-185b）。
    ''' </summary>
    Private Sub ApplyListRowSpacing(pane As ExplorerPane)
        If pane.ListRows Is Nothing Then pane.ListRows = New ListRowSpacer(pane.List.SmallImageList)
        Dim iconSize As Size = SystemInformation.SmallIconSize
        Dim key As String = iconSize.ToString() & "/" & pane.List.Font.Height.ToString(Globalization.CultureInfo.InvariantCulture)
        If key = pane.ListIconKey Then Return
        pane.ListIconKey = key
        pane.ListRows.Reset(iconSize.Width, iconSize.Height)
        Dim natural As Integer = ListRowSpacer.RowHeight(pane.List)
        Dim height As Integer = Math.Max(iconSize.Height, pane.List.Font.Height) + LogicalToDeviceUnits(RowSpacing)
        pane.ListRows.Reset(iconSize.Width, height)
        If natural > 0 Then
            Dim actual As Integer = ListRowSpacer.RowHeight(pane.List)
            Dim target As Integer = natural + LogicalToDeviceUnits(RowSpacing)
            If actual > 0 AndAlso actual <> target Then pane.ListRows.Reset(iconSize.Width, height + target - actual)
        End If
        pane.List.Invalidate()
    End Sub

    ''' <summary>一覧の項目の、システムのイメージリストのアイコンの番号（項目の Tag に持つ。なければ -1。M4-34a）。</summary>
    Private Shared Function SystemIconIndexOf(item As ListViewItem) As Integer
        Return If(TypeOf item.Tag Is Integer, CInt(item.Tag), -1)
    End Function

    Private Sub ItemList_FontChanged(sender As Object, e As EventArgs) Handles ItemList1.FontChanged, ItemList2.FontChanged, ItemList3.FontChanged
        If Not IsHandleCreated Then Return
        Dim pane As ExplorerPane = PaneOf(sender)
        BeginInvoke(New MethodInvoker(
            Sub()
                If IsDisposed Then Return
                ApplyListRowSpacing(pane)
            End Sub))
    End Sub

    Private Sub SidebarTree_FontChanged(sender As Object, e As EventArgs) Handles SidebarTree.FontChanged
        If IsHandleCreated Then BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed Then TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))))
    End Sub

    ''' <summary>サイドバーの字下げ（96 DPI での値。03 §4、M4-08）。</summary>
    Private Const SidebarIndent As Integer = 12

    ''' <summary>ハンドルを作り直したら（DPI の変更など）、テーマを当て直す。</summary>
    Private Sub SidebarTree_HandleCreated(sender As Object, e As EventArgs) Handles SidebarTree.HandleCreated
        TreeViewStyle.Apply(SidebarTree)
        TreeViewStyle.SetRowSpacing(SidebarTree, LogicalToDeviceUnits(RowSpacing))
    End Sub

    ' 節の見出しのアイコン（シェルの名前。標準エクスプローラと同じ絵を、その Windows から取る。03 §4。M4-37）
    ''' <summary>クイックアクセス: お気に入りの星。</summary>
    Private Const PinsShellName As String = "shell:::{323CA680-C24D-4099-B94D-446DD2D7249E}"
    ''' <summary>よく使う: よく使うフォルダー。</summary>
    Private Const FrequentShellName As String = "shell:::{3936E9E4-D92C-4EEE-A85A-BC16D5EA0819}"
    ''' <summary>ドライブ／ネットワーク: PC。</summary>
    Private Const ThisPcShellName As String = "shell:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"

    ''' <summary>最近使った: 最近使った項目のフォルダ（そのフォルダのアイコン）。</summary>
    Private Shared Function RecentShellName() As String
        Return Environment.GetFolderPath(Environment.SpecialFolder.Recent)
    End Function

    ''' <summary>
    ''' 節の見出しに、シェルの項目 shellName のアイコンを付ける（STA スレッドで取って、サイドバーのイメージリストに名前で足す。取れなければ空の絵のまま。
    ''' 03 §4。M4-37）。
    ''' </summary>
    Private Async Sub SetSectionIcon(node As TreeNode, shellName As String)
        If String.IsNullOrEmpty(shellName) Then Return
        Dim key As String = "section:" & shellName
        If SidebarImageList.Images.ContainsKey(key) Then
            node.ImageKey = key
            node.SelectedImageKey = key
            Return
        End If
        Dim image As Bitmap
        Try
            image = Await StaWorker.RunAsync("SectionIcon", Function() ShellIcons.SmallImageForShellName(shellName))
        Catch ex As Exception
            ' アイコンは飾りなので、取れなければ空の絵のまま続ける（その Windows にない項目など）
            AppServices.Log.Write(LogLevel.Warning, "サイドバーの見出しのアイコンを取れなかった: " & shellName, ex)
            Return
        End Try
        If image Is Nothing Then Return
        Try
            If IsDisposed Then Return
            ' 番号ではなく名前で付ける（ほかの絵を足しても、ずれない）
            If Not SidebarImageList.Images.ContainsKey(key) Then SidebarImageList.Images.Add(key, image)
            node.ImageKey = key
            node.SelectedImageKey = key
        Catch ex As Exception
            ' 想定外。飾りなので、記録して空の絵のまま続ける（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "サイドバーの見出しのアイコンを付ける途中で想定外のエラー: " & shellName, ex)
        Finally
            image.Dispose()
        End Try
    End Sub

    ''' <summary>
    ''' ドライブの節を並べ直す（M1-23）。割り当てたネットワークドライブもここに並ぶ。ドライブの文字はすぐに並べ（問い合わせない）、
    ''' 表示名とアイコンは、ドライブごとに UI スレッドの外で取って入れ替える（切断したネットワークドライブで画面を止めない）。
    ''' ドライブの後に、索引のルートにした UNC の場所（<c>\\nas\share</c>。M1-34）を並べる。こちらは表示名を取らず、パスのまま出す
    ''' （シェルの表示名は共有の名前だけで、どのサーバーか分からないため）。並べ直しても残ったドライブ・共有の項目は作り直さない（開いた
    ''' フォルダのツリーを保つ。M4-35a）。
    ''' </summary>
    Private Sub LoadDrives()
        ' 閉じる途中に、ドライブの抜き差しの知らせから呼ばれたとき
        If IsDisposed Then Return
        Dim roots As List(Of String) = Environment.GetLogicalDrives().
            Concat(RootLayout.Create(AppServices.Settings.Indexing.Roots).UncPaths()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        Dim wanted As New HashSet(Of String)(roots, StringComparer.OrdinalIgnoreCase)
        SidebarTree.BeginUpdate()
        Try
            ' 外れたドライブ・共有の項目を除く
            For i As Integer = _drivesNode.Nodes.Count - 1 To 0 Step -1
                Dim path As String = TryCast(_drivesNode.Nodes(i).Tag, String)
                If path Is Nothing OrElse Not wanted.Contains(path) Then _drivesNode.Nodes.RemoveAt(i)
            Next
            ' 並べる順にそろえる（残った項目を使い、なければ作る）。表示名とアイコンは、残った項目も取り直す（メディアの出し入れで替わるため）
            For k As Integer = 0 To roots.Count - 1
                Dim root As String = roots(k)
                Dim at As Integer = -1
                For j As Integer = k To _drivesNode.Nodes.Count - 1
                    If String.Equals(TryCast(_drivesNode.Nodes(j).Tag, String), root, StringComparison.OrdinalIgnoreCase) Then
                        at = j
                        Exit For
                    End If
                Next
                If at < 0 Then
                    _drivesNode.Nodes.Insert(k, NewSidebarFolderNode(root, If(RootPath.IsUnc(root), root, root.TrimEnd("\"c))))
                Else
                    If at <> k Then
                        Dim moved As TreeNode = _drivesNode.Nodes(at)
                        moved.Remove()
                        _drivesNode.Nodes.Insert(k, moved)
                    End If
                    ' メディアを入れ替えうるドライブは、前のメディアのツリーを残さない（畳んで、次に開いたときに読み直す）
                    If RootKinds.IsRemovableMedia(root) Then ResetSidebarFolder(_drivesNode.Nodes(k))
                End If
                LoadDriveInfo(root)
            Next
            _drivesNode.Expand()
        Finally
            SidebarTree.EndUpdate()
        End Try
        ' ツリーの見張りを、残ったドライブに合わせる（差したドライブも、ローカルの固定ドライブか確かめ直す。M4-161）
        ResetTreeWatchers()
    End Sub

    ''' <summary>
    ''' ドライブの表示名とアイコンを問い合わせて、その時点で並んでいる同じドライブの項目に入れる。問い合わせ中なら重ねて問い合わせない
    ''' （切断したネットワークドライブは数十秒返らないことがあり、抜き差しのたびに待つスレッドが増えないように）。
    ''' アイコンの大きさはシステムの DPI のもの（モニターを移っても変えない）。
    ''' </summary>
    Private Async Sub LoadDriveInfo(root As String)
        If Not _driveQueries.Add(root) Then Return
        Dim info As ShellDriveInfo
        Try
            info = Await StaWorker.RunAsync("DriveInfo", Function() ShellIcons.ForDrive(root))
        Catch ex As Exception
            ' 表示名とアイコンは飾りなので、取れなければドライブの文字のまま続ける
            AppServices.Log.Write(LogLevel.Warning, "ドライブの表示名とアイコンを取れなかった: " & root, ex)
            Return
        Finally
            _driveQueries.Remove(root)
        End Try
        If info Is Nothing Then Return
        Try
            If IsDisposed Then Return
            ' 待っている間に並べ直したら、今の項目に入れる。ドライブが外されていたら捨てる
            Dim node As TreeNode = _drivesNode.Nodes.Cast(Of TreeNode)().FirstOrDefault(Function(candidate) String.Equals(TryCast(candidate.Tag, String), root, StringComparison.OrdinalIgnoreCase))
            If node Is Nothing Then Return
            If info.Image IsNot Nothing Then
                Dim at As Integer = SidebarImageList.Images.IndexOfKey(root)
                If at >= 0 Then
                    ' 同じ番号のまま差し替える（外して足し直すと後ろの絵の番号がずれ、番号で絵を持つほかの項目〔クイックアクセス・フォルダのツリー〕が
                    ' 別の絵になる。M4-35a）。差し替えは大きさをそろえない（足すときはそろえる）ので、イメージリストの大きさにする
                    Using sized As New Bitmap(info.Image, SidebarImageList.ImageSize)
                        SidebarImageList.Images(at) = sized
                    End Using
                Else
                    SidebarImageList.Images.Add(root, info.Image)
                End If
                node.ImageKey = root
                node.SelectedImageKey = root
            End If
            If Not String.IsNullOrEmpty(info.DisplayName) AndAlso Not RootPath.IsUnc(root) Then node.Text = info.DisplayName
        Catch ex As Exception
            ' 想定外。飾りなので、記録してドライブの文字のまま続ける
            AppServices.Log.Write(LogLevel.Error, "ドライブの表示名とアイコンを入れる途中で想定外のエラー: " & root, ex)
        Finally
            If info.Image IsNot Nothing Then info.Image.Dispose()
        End Try
    End Sub

    ''' <summary>
    ''' サイドバーの項目のクリック（フォルダはそこへ移り、ファイルは開かずに場所を出して選ぶ。02 §4.1。M4-30。節・グループの見出しは何もしない）。ドライブ／ネットワークの項目は Tag がパス、ピンなどは
    ''' <see cref="SidebarEntry"/>（移った操作の種類も持つ。M1-91・M1-92）。中クリックは <see cref="SidebarTree_MouseUp"/>。
    ''' </summary>
    Private Sub SidebarTree_NodeMouseClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles SidebarTree.NodeMouseClick
        ' 開閉の印（▸。ピンのグループ・ドライブ・フォルダ）のクリックは、TreeView が開閉するだけにする（そこへ移らない。NodeMouseClick は印の
        ' クリックでも起きる。M4-35a）
        If SidebarTree.HitTest(e.Location).Location = TreeViewHitTestLocations.PlusMinus Then Return
        ' 文字の右（と左の空き）のクリックでも、その行を選ぶ。TreeView は文字・アイコンのクリックでしか選択を動かさないが、NodeMouseClick は行のどこでも
        ' 起きるので、選ばないと移った先と選択の色がずれる（03 §4。M4-79）
        If e.Button = MouseButtons.Left AndAlso SidebarTree.SelectedNode IsNot e.Node Then SidebarTree.SelectedNode = e.Node
        Dim entry As SidebarEntry = SidebarEntryOf(e.Node)
        If entry Is Nothing Then Return
        If e.Button = MouseButtons.Left Then PerformSidebarAction(entry, SidebarGesture.Click)
    End Sub

    ''' <summary>
    ''' サイドバーの項目のダブルクリック（ファイルは開く。1 回目のクリックで場所を出した後。フォルダは何もしない。02 §4.1。M4-30）。見出しの開閉は TreeView に任せる。
    ''' </summary>
    Private Sub SidebarTree_NodeMouseDoubleClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles SidebarTree.NodeMouseDoubleClick
        If e.Button <> MouseButtons.Left Then Return
        Dim entry As SidebarEntry = SidebarEntryOf(e.Node)
        If entry IsNot Nothing Then PerformSidebarAction(entry, SidebarGesture.DoubleClick)
    End Sub

    ''' <summary>
    ''' サイドバーの項目の中クリック。フォルダは新しいタブ（後ろ。M4-20）、Markdown は新しいビューワで開く（M1-24・M2-50）。TreeView の NodeMouseClick は
    ''' 左・右のクリックでしか起きないので、マウスのボタンを離したときに、その位置の項目を見る。
    ''' </summary>
    Private Sub SidebarTree_MouseUp(sender As Object, e As MouseEventArgs) Handles SidebarTree.MouseUp
        If e.Button <> MouseButtons.Middle Then Return
        Dim node As TreeNode = SidebarTree.GetNodeAt(e.Location)
        Dim entry As SidebarEntry = If(node Is Nothing, Nothing, SidebarEntryOf(node))
        If entry IsNot Nothing Then PerformSidebarAction(entry, SidebarGesture.NewTab)
    End Sub

    ''' <summary>
    ''' サイドバーの Enter（クリックと同じ。フォルダはそこへ移り、ファイルはそのファイルのあるフォルダを出して選ぶ。M4-30。Ctrl+Enter は ProcessCmdKey で受ける。
    ''' M1-98b。Shift+Enter も、前どおり同じ）。
    ''' </summary>
    Private Sub SidebarTree_KeyDown(sender As Object, e As KeyEventArgs) Handles SidebarTree.KeyDown
        If e.KeyCode <> Keys.Enter OrElse e.Control OrElse e.Alt OrElse SidebarTree.SelectedNode Is Nothing Then Return
        Dim entry As SidebarEntry = SidebarEntryOf(SidebarTree.SelectedNode)
        If entry Is Nothing Then Return
        e.SuppressKeyPress = True
        PerformSidebarAction(entry, SidebarGesture.Click)
    End Sub

    ''' <summary>
    ''' サイドバーで選んでいる項目を、新しいタブ・ビューワで開く（Ctrl+Enter。中クリックと同じ）。フォルダは新しいタブ（後ろ。M4-20）、Markdown は新しい
    ''' ビューワで開く（M3-00h）。ほかのファイル・見出しには何もしない。
    ''' </summary>
    Private Sub OpenSidebarSelectionInNewTab()
        If SidebarTree.SelectedNode Is Nothing Then Return
        Dim entry As SidebarEntry = SidebarEntryOf(SidebarTree.SelectedNode)
        If entry IsNot Nothing Then PerformSidebarAction(entry, SidebarGesture.NewTab)
    End Sub

    ''' <summary>サイドバーの項目の行き先（見出しなら Nothing）。ドライブ／ネットワークの項目は、Tag のパスから作る。</summary>
    Private Shared Function SidebarEntryOf(node As TreeNode) As SidebarEntry
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        If entry IsNot Nothing Then Return entry
        Dim path As String = TryCast(node.Tag, String)
        Return If(path Is Nothing, Nothing, New SidebarEntry(path, True, NavigationSource.Drive))
    End Function

    ''' <summary>
    ''' フォルダの読み込みの頼み（<see cref="LoadFolder"/> に渡す。読み込む場所と、読み込み方・終えたときの続き。M4-182）。
    ''' </summary>
    Private NotInheritable Class FolderLoad

        ''' <param name="path">読み込む場所。zip の中（zip の根も）でもよい（目録から一覧を作る。02 §5.6。M4-106）。</param>
        Friend Sub New(path As String)
            Me.Path = path
        End Sub

        ''' <summary>読み込む場所。</summary>
        Friend ReadOnly Property Path As String

        ''' <summary>戻る／進むで履歴の中へ移るときの位置（-1 なら新しい場所として履歴に足す）。</summary>
        Friend Property HistoryIndex As Integer = -1

        ''' <summary>表示した後で選ぶ項目の名前（上へ・戻るで、元いたフォルダを選ぶため。Nothing なら決まりに従う）。</summary>
        Friend Property SelectName As String

        ''' <summary>
        ''' 読み直し（変更の監視・ファイル操作の後など。M1-22）。利用者の移動ではないので移動の版を上げず、「読み込み中」も出さず、選択（複数でも）・フォーカス・
        ''' 一番上の行を保つ。
        ''' </summary>
        Friend Property Refresh As Boolean

        ''' <summary>読み込んだ後で出し直す、履歴の検索結果・候補の表示（戻る・進む・タブの切り替え。02 §3.8）。</summary>
        Friend Property RestoreView As SearchView

        ''' <summary>読み込めなかったときに呼ぶ（検索結果から開こうとしたときに、索引から消す。M1-89a）。</summary>
        Friend Property Failed As Action(Of Exception)

        ''' <summary>移った操作の種類（利用として数えるかを決める。02 §4.3、M1-91）。</summary>
        Friend Property Usage As NavigationSource = NavigationSource.None

        ''' <summary>タブを切り替えて、そのタブの履歴の今の項目を出す（履歴を動かさず、前のタブの表示を履歴に書かず、利用として数えない。M4-19）。</summary>
        Friend Property TabSwitch As Boolean

        ''' <summary>表示し終えたときに呼ぶ。</summary>
        Friend Property Loaded As Action

        ''' <summary>False（起動の引数）なら、zip の中のパスは見つからないパスと同じに扱う（M4-106）。</summary>
        Friend Property AllowArchive As Boolean = True

        ''' <summary>変更の監視による読み直し（クラウドのみの zip を読まない）。</summary>
        Friend Property Automatic As Boolean

    End Class

    ''' <summary>
    ''' ペイン pane に、request のフォルダを読み込んで表示する。列挙は UI スレッドの外で行い、前の読み込みは取り消す。
    ''' 開けない（アクセス拒否・ない・切断）ときは、記録してステータスバーに出し、表示も履歴も前のままにする。
    ''' </summary>
    Private Async Sub LoadFolder(pane As ExplorerPane, request As FolderLoad)
        ' 読み込みは、始めたペインに出す（読み込んでいる間にアクティブなペインを替えても続ける。04 §3。M4-172）
        If Not request.Refresh Then
            BumpNavigation(pane)
            ' 名前を変えた・作った項目を選ぶのは、そのフォルダの読み直しだけ（ほかへ移ったら捨てる。M3-16・M3-17）
            pane.SelectAfterReload = Nothing
            ' 前のフォルダまでツリーを開いている途中なら、やめる（M4-161a）
            If pane Is ActivePane Then CancelSidebarReveal()
        End If
        pane.PendingHistoryIndex = request.HistoryIndex
        If pane.LoadCancellation IsNot Nothing Then pane.LoadCancellation.Cancel()
        Dim source As New CancellationTokenSource()
        pane.LoadCancellation = source
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
        ' 検索結果を出しているときに始めた移動（検索結果から開いた、戻る・サイドバーなど）か（終わったら検索結果をやめる。M1-85）
        Dim resultsAtStart As Boolean = pane.IsShowingResults
        Dim resultsGenerationAtStart As Integer = pane.ResultsGeneration
        If Not request.Refresh AndAlso Not resultsAtStart AndAlso pane Is ActivePane Then ItemCountLabel.Text = "読み込み中…"
        Try
            Dim location As LoadedLocation = Await LoadLocationAsync(pane, request.Path, showHidden, source.Token, request.AllowArchive, allowDownload:=Not request.Automatic)
            Dim contents As FolderContents = location.Contents
            ' 読み込めた（届いた）ので記録する（右クリックで OS 標準のメニューを出してよいか。04 §14。M3-28。zip の中なら、zip のあるフォルダ）
            AppServices.Reachability.Record(If(location.Archive Is Nothing, request.Path, FolderPath.GetParent(location.Archive.ZipPath)))
            If source.IsCancellationRequested Then Return
            ' 読んだ直後は名前の昇順。ほかの順で表示しているなら、その順に並べ替える
            Dim column As SortColumn = pane.SortBy
            Dim descending As Boolean = pane.SortDescending
            If column <> SortColumn.Name OrElse descending Then
                contents = Await SortAsync(contents, column, descending)
                If source.IsCancellationRequested Then Return
            End If
            ' ここからは同期の処理。始めたペインに出す
            ShowLoadedFolder(pane, request, location, contents, column, descending, resultsAtStart, resultsGenerationAtStart, watch)
            ' 読んでいる間に隠し・システムの項目の表示を切り替えていたら、読み直す（切り替えたときに、読み込み中のほかのペインは読み直さない。
            ' 移る途中の読み込みを、前のフォルダの読み直しで消さないように。M4-176）
            If showHidden <> AppServices.Settings.Explorer.ShowHidden AndAlso pane.TabShown AndAlso Not pane.IsShowingResults AndAlso
               Not String.IsNullOrEmpty(pane.Contents.Path) Then LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True})
        Catch ex As OperationCanceledException
            ' 新しい移動に取って代わられた
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is IO.InvalidDataException
            ' 想定内（アクセス拒否・ない・切断・パスの形が不正・zip として読めない）。標準エクスプローラと同じく、前のフォルダの表示のまま知らせる
            If source.IsCancellationRequested Then Return
            ' 読んでいる間に隠し・システムの項目の表示を切り替えていたら、残った前のフォルダの表示を読み直す（タブの切り替えで読み込めず、空の一覧を出す
            ' ときと、読み直しが失敗したときは読み直さない。M4-176 のタスクのレビュー。M4-183）
            Dim reloadShown As Boolean = showHidden <> AppServices.Settings.Explorer.ShowHidden AndAlso Not request.Refresh AndAlso pane.TabShown AndAlso
                                         Not pane.IsShowingResults AndAlso Not String.IsNullOrEmpty(pane.Contents.Path)
            AppServices.Log.Write(LogLevel.Warning, "フォルダを開けなかった: " & request.Path, ex)
            ShowError(pane, request.Path, ex)
            ' 検索結果から開こうとしたときは、見つからなければ索引から消す（M1-89a）
            If request.Failed IsNot Nothing Then request.Failed.Invoke(ex)
            ' タブを出し終える前にほかの場所へ移り、そこを読み込めなかったなら、履歴の今の項目の空の一覧を出して、出し終えたとする（M4-184）
            ShowUnshownPane(pane)
            ' まだ何も表示していない（最初のフォルダ〔前回のフォルダ・引数〕が見つからない・つながらない）ときは、%USERPROFILE% を開く（02 §3.1、M1-25a）
            If Not request.Refresh AndAlso String.IsNullOrEmpty(pane.Contents.Path) Then OpenFallbackFolder(pane, request.Path, ex)
            ' 表示中のフォルダが消えた（読み直しで見つからない）ときは、標準エクスプローラと同じく、残っている上のフォルダへ移る
            If request.Refresh AndAlso TypeOf ex Is IO.DirectoryNotFoundException Then NavigateToExistingAncestor(pane, request.Path)
            If reloadShown AndAlso pane.LoadCancellation Is source AndAlso pane.TabShown AndAlso Not pane.IsShowingResults Then
                LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True})
            End If
        Catch ex As Exception
            ' 想定外。記録して知らせ、「読み込み中」のままにしない（利用者の操作なので、アプリは止めない）
            If source.IsCancellationRequested Then Return
            AppServices.Log.Write(LogLevel.Error, "フォルダを開く途中で想定外のエラー: " & request.Path, ex)
            ShowError(pane, request.Path, ex)
            ' 出し直している途中なら、空のまま残さない（M4-184）
            ShowUnshownPane(pane)
        Finally
            If pane.LoadCancellation Is source Then
                pane.LoadCancellation = Nothing
                pane.PendingHistoryIndex = -1
            End If
            source.Dispose()
        End Try
    End Sub

    ''' <summary>
    ''' 読み込んだ場所をペイン pane に出す（<see cref="LoadFolder"/> の続き。pane は読み込みを始めたペイン。ウィンドウに 1 つの表示は、アクティブなペインの
    ''' ときだけ書く。04 §3。M4-172）。
    ''' </summary>
    Private Sub ShowLoadedFolder(pane As ExplorerPane, request As FolderLoad, location As LoadedLocation, contents As FolderContents, column As SortColumn,
                                 descending As Boolean, resultsAtStart As Boolean, resultsGenerationAtStart As Integer, watch As Stopwatch)
        Dim leavingName As String = FocusedEntryName(pane)
        Dim samePath As Boolean = String.Equals(request.Path, pane.Contents.Path, StringComparison.OrdinalIgnoreCase)
        ' タブの表示を出し終えていたか（出し直している途中〔一覧は空〕に移ったなら、離れる表示はない。M4-184）
        Dim wasShown As Boolean = pane.TabShown
        ' 上のフォルダ（祖先）へ移るなら、来た道のフォルダの名前（パンくず・アドレスバー・サイドバーなどで移ったときに選ぶ。標準エクスプローラと同じ。
        ' 02 §5.1。M4-59）。フォルダの一覧から移ったときだけ使う（タブの切り替えと、切り替えたタブの表示を出す前は、表示していたのが別のタブの
        ' フォルダなので使わない。検索結果・候補から開いたのは、来た道を戻ったのではないので使わない）
        Dim cameFrom As String = If(request.Refresh OrElse request.TabSwitch OrElse Not wasShown OrElse resultsAtStart, Nothing, FolderPath.GetChildToward(request.Path, pane.Contents.Path))
        ' 検索結果を出している間に終わった読み込みのうち、検索の前に始めたもの（起動時の最初のフォルダなど）と読み直しは、
        ' 一覧を検索結果のまま、表示中のフォルダだけを替える（利用者の入力の後に、裏の読み込みで検索結果を消さない。M1-85）
        Dim keepResults As Boolean = pane.IsShowingResults AndAlso (request.Refresh OrElse Not resultsAtStart OrElse resultsGenerationAtStart <> pane.ResultsGeneration)
        Dim view As ListViewState = If(request.Refresh AndAlso samePath AndAlso Not keepResults, CaptureListViewState(pane), Nothing)
        ' 検索結果・候補から移るなら、その表示を履歴に残す（「戻る」で出し直す。02 §3.8、M1-89）
        Dim leavingView As SearchView = If(Not request.Refresh AndAlso Not keepResults AndAlso Not request.TabSwitch, CaptureSearchView(pane), Nothing)
        ' zip の中の場所は、一覧と一緒に替える（ほかの zip・ふだんのフォルダから入ったかで、利用を数えるかと一覧に出さない項目の知らせを決める。M4-106。
        ' 出し直している途中の zip の中らしい場所は、名前で決めただけなので、そこから入ったとはしない。M4-184）
        Dim previousZip As String = If(pane.Archive Is Nothing OrElse Not wasShown, Nothing, pane.Archive.ZipPath)
        ' zip の中の名前の索引が、このペインの前の目録から作ったものなら手放す（ほかのペインの zip の索引は残す。M4-186）
        If pane.ArchiveCatalog IsNot Nothing AndAlso pane.ArchiveCatalog IsNot location.Catalog Then ReleaseZipSearchIndexOf(pane.ArchiveCatalog)
        pane.Archive = location.Archive
        pane.ArchiveCatalog = location.Catalog
        Dim enteredZip As Boolean = pane.Archive IsNot Nothing AndAlso Not String.Equals(previousZip, pane.Archive.ZipPath, StringComparison.OrdinalIgnoreCase)
        ' 移ったら（読み直しでなければ）出し終えたとする（見出しの「（読み込み中）」は、出すときに消す。M4-184）
        If Not request.Refresh Then pane.TabShown = True
        ShowContents(pane, contents, updateList:=Not keepResults, keepMessage:=request.Refresh AndAlso samePath)
        If Not samePath Then pane.FolderShownVersion += 1
        ' 読み込めたので、見出しの「開けません」の印と、その知らせを消す（M4-172）
        pane.ErrorNotice = Nothing
        If pane.HeaderNote IsNot Nothing Then
            pane.HeaderNote = Nothing
            UpdateTabTitle(pane)
        End If
        ' 最初の右クリックを速くするため、起動後に 1 回だけ、右クリックメニューを裏で作っておく（M3-24。zip の中には OS 標準のメニューを出さない）
        If pane.Archive Is Nothing Then WarmUpContextMenu(contents)
        If Not request.TabSwitch Then
            If wasShown Then
                UpdateHistory(pane, request.Path, request.HistoryIndex, leavingName, leavingView, keepResults)
            Else
                ' タブを切り替えて、そのタブの表示を出す前に移った（一覧は前のタブのもの）。今の項目はそのままにして移る
                UpdateHistory(pane, request.Path, request.HistoryIndex, PaneTabOf(pane).History.Current.FocusedName, Nothing, keepResults:=True)
            End If
        End If
        ' 作り直すのを待っていた検索結果・候補の表示は、ほかの所へ移ったら捨てる（M4-172 のレビュー）
        If Not request.Refresh Then pane.PendingSearchView = Nothing
        ' 利用として数える（移った操作の種類による。02 §4.3、M1-91。タブの切り替えは数えない）
        If Not request.Refresh AndAlso Not request.TabSwitch Then NoteNavigation(pane, request.Path, request.Usage, enteredZip)
        If keepResults Then
            ' 一覧は検索結果のまま。範囲が「このフォルダ以下」の検索結果なら、下のフォルダが替わったので検索し直す（07 §1 #83）
            If Not samePath AndAlso Not pane.ShowingCandidates AndAlso pane.ShownQuery IsNot Nothing AndAlso QueryScope(pane.ShownQuery) <> SearchScope.All Then
                ' 検索バーはアクティブなペインのもの。アクティブでないペインは、アクティブにしたときに検索し直す（M4-172）
                If pane Is ActivePane Then RunSearch(pane) Else PaneTabOf(pane).SearchAgain = True
            End If
        ElseIf request.RestoreView IsNot Nothing Then
            ' 履歴の検索結果・候補の表示へ戻った。そのときの行をそのまま出し直す
            RestoreSearchView(pane, request.RestoreView)
        ElseIf view IsNot Nothing Then
            RestoreListViewState(pane, view)
            ' 名前を変えた・作った項目を選ぶ（M3-16・M3-17）
            ApplyReloadSelection(pane, request.Path)
        Else
            ' 選ぶ項目を渡されなければ、同じフォルダを開き直したときはフォーカスのあった項目を、上のフォルダへ移ったときは来た道のフォルダを選んで、
            ' 見える位置へ動かす（上へ・戻るは、呼び出し元が名前を渡す）
            SelectEntry(pane, If(request.SelectName, If(samePath AndAlso Not request.TabSwitch, leavingName, cameFrom)))
        End If
        UpdateNavigationButtons(pane)
        ' サイドバーのツリーを、表示したフォルダまで開く（設定で ON のとき。検索結果・候補・zip の中では開かない。アクティブなペインだけ。02 §4.1。M4-161a）
        If Not request.Refresh AndAlso Not keepResults AndAlso request.RestoreView Is Nothing AndAlso pane.Archive Is Nothing AndAlso Not pane.IsShowingResults AndAlso pane Is ActivePane Then RevealInSidebarTree(request.Path)
        ' 表示したフォルダの直下を、索引にも反映する（閲覧時補正。02 §2.5、M1-59。サービスが裏で列挙し直して当てるので、待たない。zip の中は索引の外）
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing AndAlso pane.Archive Is Nothing Then
            ' 結果は待たない（補正は例外を投げず、失敗はサービスが記録する）
            Dim ignored As Task = service.CorrectFolderAsync(request.Path)
        End If
        ' zip の中なら、zip ファイルを見張る（zip のあるフォルダを監視する。02 §5.6）
        Dim watchTarget As String = If(pane.Archive Is Nothing, request.Path, pane.Archive.ZipPath)
        If Not String.Equals(watchTarget, pane.WatchedPath, StringComparison.OrdinalIgnoreCase) OrElse (pane.Archive IsNot Nothing) <> pane.WatchedIsZip Then
            StartWatching(pane, watchTarget, isZip:=pane.Archive IsNot Nothing)
        End If
        If pane.PendingNotice IsNot Nothing Then
            ' アクティブでないペインの知らせは、アクティブにしたときに出す（M4-172）
            If pane Is ActivePane Then
                MessageLabel.Text = pane.PendingNotice
                pane.PendingNotice = Nothing
            End If
        ElseIf enteredZip AndAlso Not keepResults AndAlso pane.ArchiveCatalog IsNot Nothing AndAlso pane.ArchiveCatalog.UnlistedCount > 0 AndAlso pane Is ActivePane Then
            ' 一覧に出さない項目があれば、zip に入ったときに知らせる（02 §5.6）
            MessageLabel.Text = String.Format("{0:N0} 個の項目は一覧に出していません（名前が Windows で使えない・重なっている）", pane.ArchiveCatalog.UnlistedCount)
        End If
        ' 並べ替えている間に列見出しがクリックされていたら、その順に並べ直す
        If column <> pane.SortBy OrElse descending <> pane.SortDescending Then ResortCurrent(pane)
        ' 01 §7.1 の「フォルダ表示」の測り方（移動の操作 → 一覧に全項目が並ぶ）に合わせて、描き終えるまでを測る
        pane.List.Update()
        AppServices.Log.Write(LogLevel.Debug, String.Format("フォルダを表示した: {0}、{1:N0} 件、{2:F0} ms", request.Path, contents.Entries.Count, watch.Elapsed.TotalMilliseconds))
        If request.Loaded IsNot Nothing Then request.Loaded.Invoke()
    End Sub

    ''' <summary>
    ''' 移動に成功したら履歴を進める。離れるフォルダの項目には、フォーカスのあった項目の名前を覚えておく（戻ったときに選ぶ）。
    ''' 同じフォルダを開き直したときは、履歴に足さない。
    ''' 検索結果・候補から移ったとき（leavingView）は、その表示の項目を履歴に挟む（「戻る」で出し直す。02 §3.8、M1-89。今の項目が履歴から出し直した
    ''' 表示なら、その項目を離れるときの表示に置き換える）。このときは、同じフォルダへ移っても履歴に足す。
    ''' 出し直した表示を閉じて（Esc など）フォルダ表示から移ったときは、その項目をフォルダの項目にする（閉じた表示を「戻る」で出さない）。
    ''' keepResults（一覧は検索結果のまま、表示中のフォルダだけを替えた）のときは、今の項目の表示はそのまま。
    ''' </summary>
    Private Sub UpdateHistory(pane As ExplorerPane, path As String, historyIndex As Integer, leavingName As String, leavingView As SearchView, keepResults As Boolean)
        Dim insertView As Boolean = False
        If PaneTabOf(pane).History.Index >= 0 Then
            Dim current As HistoryEntry = PaneTabOf(pane).History.Current
            If leavingView Is Nothing Then
                PaneTabOf(pane).History.ReplaceCurrent(New HistoryEntry(current.Path, leavingName, If(keepResults, current.SearchView, Nothing)))
            ElseIf current.SearchView IsNot Nothing Then
                PaneTabOf(pane).History.ReplaceCurrent(New HistoryEntry(current.Path, current.FocusedName, leavingView))
            Else
                ' フォルダの項目の上に検索結果を出していた（フォルダの項目は、フォーカスのあった項目を含めてそのまま）
                insertView = historyIndex < 0
            End If
        End If
        If historyIndex >= 0 Then
            PaneTabOf(pane).History.MoveTo(historyIndex)
            Return
        End If
        If insertView Then PaneTabOf(pane).History.Visit(New HistoryEntry(PaneTabOf(pane).History.Current.Path, Nothing, leavingView))
        If leavingView IsNot Nothing OrElse PaneTabOf(pane).History.Index < 0 OrElse Not String.Equals(PaneTabOf(pane).History.Current.Path, path, StringComparison.OrdinalIgnoreCase) Then
            PaneTabOf(pane).History.Visit(New HistoryEntry(path, Nothing))
        End If
        ' 挟んだ表示は、今の項目を移した後で数える（各タブの今の項目は数えないため）
        If insertView Then TrimSearchViews()
    End Sub

    ''' <summary>戻る（Alt+←、一覧での Backspace、マウスの戻るボタン）。読み込み中なら、その先から数える。</summary>
    Private Sub GoBack()
        ' 検索結果・候補の表示中は、表示を閉じて検索の前のフォルダを出す（表示は「進む」で出し直せる。07 §1 #83）
        If ActivePane.IsShowingResults AndAlso ActivePane.PendingHistoryIndex < 0 AndAlso PaneTabOf(ActivePane).History.Index >= 0 AndAlso PaneTabOf(ActivePane).History.Current.SearchView Is Nothing Then
            CloseSearchViewForBack()
            Return
        End If
        Dim from As Integer = If(ActivePane.PendingHistoryIndex >= 0, ActivePane.PendingHistoryIndex, PaneTabOf(ActivePane).History.Index)
        If from > 0 Then GoToHistory(from - 1)
    End Sub

    ''' <summary>進む（Alt+→、マウスの進むボタン）。</summary>
    Private Sub GoForward()
        Dim from As Integer = If(ActivePane.PendingHistoryIndex >= 0, ActivePane.PendingHistoryIndex, PaneTabOf(ActivePane).History.Index)
        If from >= 0 AndAlso from < PaneTabOf(ActivePane).History.Count - 1 Then GoToHistory(from + 1)
    End Sub

    Private Sub GoToHistory(position As Integer)
        Dim entry As HistoryEntry = PaneTabOf(ActivePane).History(position)
        LoadFolder(ActivePane, New FolderLoad(entry.Path) With {.HistoryIndex = position, .SelectName = entry.FocusedName, .RestoreView = entry.SearchView})
    End Sub

    ''' <summary>上のフォルダへ（Alt+↑）。いたフォルダを選んだ状態にする。ドライブの直下と UNC の共有より上には行かない。</summary>
    Private Sub GoUp()
        ' タブを出し直している途中は、履歴の今の項目から数える（M4-184）
        Dim folder As String = PaneFolder(ActivePane)
        Dim parent As String = FolderPath.GetParent(folder)
        If parent IsNot Nothing Then LoadFolder(ActivePane, New FolderLoad(parent) With {.SelectName = FolderPath.GetName(folder)})
    End Sub

    Private Sub UpdateNavigationButtons(pane As ExplorerPane)
        ' ボタンはアクティブなペインのもの（M4-172）
        If pane IsNot ActivePane Then Return
        BackButton.Enabled = PaneTabOf(pane).History.CanGoBack
        ForwardButton.Enabled = PaneTabOf(pane).History.CanGoForward
        UpButton.Enabled = FolderPath.GetParent(PaneFolder(pane)) IsNot Nothing
    End Sub

    Private Sub BackButton_Click(sender As Object, e As EventArgs) Handles BackButton.Click
        GoBack()
    End Sub

    Private Sub ForwardButton_Click(sender As Object, e As EventArgs) Handles ForwardButton.Click
        GoForward()
    End Sub

    Private Sub UpButton_Click(sender As Object, e As EventArgs) Handles UpButton.Click
        GoUp()
    End Sub

    ''' <summary>
    ''' フォームのキー（03 §5）。その場所でだけ効くキー（検索ボックス・一覧・アドレスバーの候補・サイドバー）を先に受け、残りはウィンドウのどこでも効くキー
    ''' （<see cref="WindowKeyAction"/>。プレビューの WebView2 からも同じ処理を呼ぶ。M2-04）として受ける。
    ''' </summary>
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        ' 一覧の上・ツリーの上で名前を編集している間は、キーをすべて編集の窓に渡す（F5・Alt+← などで、編集の途中に表示が替わらないように。M3-16・M4-161）
        If IsRenaming() OrElse IsTreeRenaming() Then Return False
        ' 名前のクリックで名前の変更を待っている間のキーは、待つのをやめる（フォームで受けるキーは、一覧の窓に届かないため。M4-103）
        CancelClickRename()
        ' 検索ボックスの ↑／↓・Enter・Tab・Esc と、一覧の Esc（02 §3.1 の表。M1-87）
        If ProcessSearchKey(keyData) Then Return True
        ' アドレスバーの候補の ↑／↓・Tab・Enter・Esc（02 §5.1、M1-97）
        If ProcessAddressCompletionKey(keyData) Then Return True
        ' サイドバーの Ctrl+Enter: フォルダを新しいタブ（後ろ。M4-20）で、Markdown を新しいビューワで開く（中クリックと同じ。03 §5、M1-98b・M3-00h。一覧の Ctrl+Enter と
        ' 同じく、フォームで先に受ける）
        If keyData = (Keys.Control Or Keys.Enter) AndAlso msg.HWnd = SidebarTree.Handle Then
            OpenSidebarSelectionInNewTab()
            Return True
        End If
        ' Backspace は一覧にフォーカスがあるときだけ戻る（検索ボックスなどでは文字を消す。03 §5.1）
        If keyData = Keys.Back AndAlso ActivePane.List.Focused Then
            GoBack()
            Return True
        End If
        ' ファイル操作のキー（一覧と、サイドバーのフォルダの項目にフォーカスがあるときだけ。03 §5。M3-13〜・M4-158）
        Dim fileAction As MethodInvoker = If(ListFileOperationKeyAction(keyData), SidebarFileOperationKeyAction(keyData))
        If fileAction IsNot Nothing Then
            fileAction()
            Return True
        End If
        Dim action As MethodInvoker = WindowKeyAction(keyData)
        If action IsNot Nothing Then
            action()
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    ''' <summary>
    ''' マウスの戻る／進むボタン（03 §4）。ボタンは押した場所のコントロールに届き、OS が WM_APPCOMMAND にして親へ送るので、フォームで受ける。
    ''' </summary>
    Protected Overrides Sub WndProc(ByRef m As Message)
        ' 右クリックメニューを出している間は、サブメニュー・アイコンの描画のメッセージをシェル拡張へ渡す（M3-25）
        If _activeContextMenu IsNot Nothing AndAlso _activeContextMenu.HandleMenuMessage(m) Then Return
        ' ドライブの抜き差し（USB メモリなど）で、サイドバーのドライブを並べ直す（M1-23）
        If m.Msg = NativeMethods.WM_DEVICECHANGE AndAlso (m.WParam.ToInt64() = NativeMethods.DBT_DEVICEARRIVAL OrElse m.WParam.ToInt64() = NativeMethods.DBT_DEVICEREMOVECOMPLETE) Then
            If _drivesNode IsNot Nothing Then BeginInvoke(New MethodInvoker(AddressOf LoadDrives))
        End If
        If m.Msg = NativeMethods.WM_APPCOMMAND Then
            Select Case NativeMethods.GetAppCommand(m.LParam)
                Case NativeMethods.APPCOMMAND_BROWSER_BACKWARD
                    GoBack()
                    m.Result = New IntPtr(1)
                    Return
                Case NativeMethods.APPCOMMAND_BROWSER_FORWARD
                    GoForward()
                    m.Result = New IntPtr(1)
                    Return
            End Select
        End If
        MyBase.WndProc(m)
    End Sub

    ''' <summary>
    ''' 隠し・システムの項目を出すかを切り替え（Ctrl+H。02 §5.2、M1-21）、表示中のフォルダを読み直す（フォーカスのあった項目は選び直す）。
    ''' 設定はすべてのウィンドウで共通（ほかのウィンドウには、次にフォルダを読んだときに効く）。保存は設定の保存（M1-25）で行う。07 §1 #15。
    ''' ほかのペインも、フォルダを出していれば読み直す（選択と一番上の行を保つ。M4-174）。読み込み中のほかのペインは、読み終えたときに読み直す
    ''' （<see cref="LoadFolder"/>。M4-176）。
    ''' </summary>
    Private Sub ToggleHidden()
        ' 検索結果には効かせない（検索では隠し属性で絞らない。07 §1 #51・#73）
        If ActivePane.IsShowingResults Then Return
        AppServices.Settings.Explorer.ShowHidden = Not AppServices.Settings.Explorer.ShowHidden
        ' 見えているペインのフォルダ表示を読み直す（アクティブなペインは移動として、ほかは選択を保つ読み直し）。読み込み中のペインは（アクティブなペインも）
        ' 読み直さず、読み終えたときに設定が違えば読み直す（移る途中の読み込みを、前のフォルダの読み直しで取り消さない。LoadFolder。M4-176・M4-183）
        For Each pane As ExplorerPane In VisiblePanes.ToList()
            If pane.IsShowingResults OrElse Not pane.TabShown OrElse pane.LoadCancellation IsNot Nothing OrElse String.IsNullOrEmpty(pane.Contents.Path) Then Continue For
            LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = pane IsNot ActivePane})
        Next
        ' ツリーで開いているフォルダも、隠しフォルダの表示に合わせて読み直す（02 §4.1。M4-161）
        RefreshOpenSidebarFolders()
    End Sub

    ''' <summary>
    ''' 新しいエクスプローラウィンドウで folder を開く（02 §5.3、M1-24）。ウィンドウはホストが開いて数える（04 §10）ので、ホストに頼む。
    ''' folder が Nothing なら既定のフォルダ（%USERPROFILE%）。ペインは今のタブと同じ並べ方で、folder はアクティブなペインの位置に、ほかのペインには今のタブの
    ''' そのペインのフォルダを出す（02 §5.1。07 §1 の 428。M4-174）。
    ''' </summary>
    Private Sub OpenNewWindow(folder As String, Optional source As NavigationSource = NavigationSource.None)
        Dim host As HostForm = My.Application.Host
        Dim start As PaneStart = CurrentPaneStart()
        ' 新しいウィンドウの最初のフォルダも、開いた元の種類で利用として数える（M1-91）
        If host IsNot Nothing Then host.OpenExplorerWindow(folder, Me, source, configure:=Sub(window) window._initialPanes = start)
    End Sub

    ''' <summary>
    ''' 一覧の中クリック。フォルダは新しいタブ（後ろ。M4-20）で開き、Markdown は新しいビューワで開く（02 §5.3・§7.3。M2-50）。ほかのファイルには何もしない。
    ''' </summary>
    Private Sub ItemList_MouseUp(sender As Object, e As MouseEventArgs) Handles ItemList1.MouseUp, ItemList2.MouseUp, ItemList3.MouseUp
        ' ボタンを押したときにアクティブにしている（名前を変えていて替えられなかったペインでは開かない。M4-173）
        If e.Button <> MouseButtons.Middle OrElse PaneOf(sender) IsNot ActivePane Then Return
        Dim hit As ListViewHitTestInfo = ActivePane.List.HitTest(e.Location)
        If hit.Item Is Nothing Then Return
        OpenIndexElsewhere(hit.Item.Index, newTab:=True)
    End Sub

    ''' <summary>
    ''' 一覧の行 index の項目を、ほかの場所で開く（中クリック・右クリックメニューの「新しいタブで開く」「新しいウィンドウで開く」。M1-24・M2-50・M3-26・
    ''' M4-20）。フォルダは newTab なら新しいタブ（後ろ）、そうでなければ新しいエクスプローラウィンドウ。Markdown は新しいビューワ。ほかのファイルには何もしない。
    ''' 候補の行に表示用の表記があれば、その表記で開く（今も同じ場所を指すかを確かめてから。02 §4.2、07 §1 #315）。
    ''' </summary>
    Private Sub OpenIndexElsewhere(index As Integer, newTab As Boolean)
        If index < 0 Then Return
        If ActivePane.IsShowingResults Then
            If index >= ActivePane.ResultRows.Count OrElse ActivePane.ResultRows(index).Kind <> Core.Search.SearchRowKind.Item Then Return
            Dim row As Core.Search.SearchResultRow = ActivePane.ResultRows(index)
            ' zip の中で探した結果の行は、zip の中の項目と同じく開く（Markdown は取り出してから。02 §5.6。M4-112）
            If IsZipResultRow(ActivePane, row) Then
                OpenEntryElsewhere(row.FullPath, New FileEntry(row.Name, If(row.IsFolder, IO.FileAttributes.Directory, IO.FileAttributes.Normal), row.Size, row.LastWriteTimeUtc),
                                   newTab)
                Return
            End If
            ' zip は、フォルダと同じく中を開く（02 §5.6。M4-106）
            If row.IsFolder OrElse Core.Archives.ArchivePath.IsZipName(row.Name) Then
                OpenDisplayPath(ActivePane, row.DisplayPath, row.FullPath,
                                Sub(target, notice)
                                    If newTab Then OpenFolderInNewTab(target, NavigationSource.SearchResult) Else OpenNewWindow(target, NavigationSource.SearchResult)
                                End Sub, movesHere:=False)
            ElseIf IsMarkdownName(row.Name) Then
                OpenResultInNewViewer(row)
            End If
            Return
        End If
        If index >= ActivePane.Contents.Entries.Count Then Return
        Dim entry As FileEntry = ActivePane.Contents.Entries(index)
        OpenEntryElsewhere(IO.Path.Combine(ActivePane.Contents.Path, entry.Name), entry, newTab)
    End Sub

    ''' <summary>
    ''' 一覧の項目 entry（path）を、ほかの場所で開く（<see cref="OpenIndexElsewhere"/>・Ctrl+Enter）。フォルダと zip は newTab なら新しいタブ（後ろ）、
    ''' そうでなければ新しいエクスプローラウィンドウ。Markdown は新しいビューワ（zip の中の Markdown は、取り出してから。02 §5.6。M4-108）。ほかのファイルには
    ''' 何もしない。
    ''' </summary>
    Private Sub OpenEntryElsewhere(path As String, entry As FileEntry, newTab As Boolean)
        Dim insideArchive As Boolean = IsZipInnerPath(ActivePane, path)
        Select Case OpenAction.For(entry, AppServices.Settings.General.MarkdownExtensions, insideArchive)
            Case OpenActionKind.Navigate, OpenActionKind.OpenArchive
                If newTab Then OpenFolderInNewTab(path, NavigationSource.List) Else OpenNewWindow(path, NavigationSource.List)
            Case OpenActionKind.OpenInViewer
                If insideArchive Then
                    Dim location As Core.Archives.ArchivePath = ArchiveLocationOf(ActivePane, path)
                    If location IsNot Nothing AndAlso Not location.IsRoot Then OpenArchiveFile(location, entry.Size, inViewer:=True, newWindow:=True)
                Else
                    OpenInViewer(path, entry.Size, newWindow:=True)
                End If
        End Select
    End Sub

    ''' <summary>name が Markdown の拡張子（設定）か。</summary>
    Private Shared Function IsMarkdownName(name As String) As Boolean
        If String.IsNullOrEmpty(name) Then Return False
        Return OpenAction.For(New FileEntry(name, IO.FileAttributes.Normal, 0, DateTime.MinValue), AppServices.Settings.General.MarkdownExtensions) = OpenActionKind.OpenInViewer
    End Function

    ''' <summary>
    ''' 検索結果の Markdown を、新しいビューワで開く（未接続のルートの項目は、開く前につながるかを確かめる。Enter と同じ。M2-50）。候補の行に表示用の表記が
    ''' あれば、その表記で開く（今も同じ場所を指すかを確かめてから。07 §1 #315）。
    ''' </summary>
    Private Async Sub OpenResultInNewViewer(row As Core.Search.SearchResultRow)
        Try
            If Not Await EnsureReachableAsync(ActivePane, row) OrElse IsDisposed Then Return
            Dim size As Long = row.Size
            OpenDisplayPath(ActivePane, row.DisplayPath, row.FullPath, (Sub(target, notice) OpenInViewer(target, size, newWindow:=True)), movesHere:=False)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "検索結果を新しいビューワで開けなかった: " & row.FullPath, ex)
        End Try
    End Sub

    ''' <summary>
    ''' ウィンドウの位置・大きさ、サイドバーとプレビューの幅（プレビューは下に出したときの高さも。M4-81）、列の幅を戻す（03 §4、M1-25）。幅は 96 DPI での値（M1-01b）。
    ''' 開いたウィンドウがあれば、その大きさと最大化を引き継いで少しずらす（M1-24 の新しいウィンドウ）。
    ''' 保存した位置が今の画面に見えない（モニターを外したなど）ときは、OS の既定の位置のままにする。
    ''' </summary>
    Private Sub RestoreWindowState()
        Dim settings As ExplorerSettings = AppServices.Settings.Explorer
        If settings.SidebarWidth > 0 Then _logicalSidebarWidth = settings.SidebarWidth
        If settings.PreviewWidth > 0 Then _logicalPreviewWidth = settings.PreviewWidth
        If settings.PreviewHeight > 0 Then _logicalPreviewHeight = settings.PreviewHeight
        ' プレビューペインを隠していた（M2-29a）
        If Not settings.ShowPreview Then SetPreviewHidden(True)
        ' サイドバーを隠していた（M4-88）
        If Not settings.ShowSidebar Then SetSidebarVisible(False)
        ' 列を足す前（M1-85 の場所の列より前）に保存した幅も、ある分だけ使う（足りない列はデザイナの幅のまま）
        ' （ペインはどれも同じ幅から始める。07 §1 の 424）
        For Each pane As ExplorerPane In _panes
            If settings.ColumnWidths.Count > 0 AndAlso settings.ColumnWidths.Count <= pane.LogicalColumnWidths.Length Then
                For index As Integer = 0 To settings.ColumnWidths.Count - 1
                    pane.LogicalColumnWidths(index) = settings.ColumnWidths(index)
                Next
            End If
        Next
        Dim placement As WindowPlacement = Nothing
        If PlacementSource IsNot Nothing AndAlso Not PlacementSource.IsDisposed Then
            Dim offset As Integer = LogicalToDeviceUnits(NewWindowOffset)
            Dim source As Rectangle = If(PlacementSource.WindowState = FormWindowState.Normal, PlacementSource.Bounds, PlacementSource.RestoreBounds)
            source.Offset(offset, offset)
            placement = WindowPlacement.FromRectangle(source, PlacementSource.WindowState = FormWindowState.Maximized)
        ElseIf settings.Window IsNot Nothing Then
            placement = settings.Window
        End If
        ' 開いたウィンドウは、この後は使わない（閉じた後まで参照を持ち続けない）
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

    ''' <summary>新しいウィンドウを、開いたウィンドウからずらす量（96 DPI での値）。</summary>
    Private Const NewWindowOffset As Integer = 30

    ''' <summary>閉じるときに、ウィンドウの状態を設定に覚える（最後に閉じたウィンドウのものが残る。保存はホストが終了時に行う）。</summary>
    Private Sub SaveWindowState()
        Dim settings As ExplorerSettings = AppServices.Settings.Explorer
        Dim normalBounds As Rectangle = If(WindowState = FormWindowState.Normal, Bounds, RestoreBounds)
        settings.Window = WindowPlacement.FromRectangle(normalBounds, WindowState = FormWindowState.Maximized)
        settings.SidebarWidth = _logicalSidebarWidth
        settings.PreviewWidth = _logicalPreviewWidth
        settings.PreviewHeight = _logicalPreviewHeight
        settings.ShowPreview = Not _previewHidden
        settings.ShowSidebar = SidebarVisible
        ' 列の幅は、アクティブなペインのもの（07 §1 の 424）
        settings.ColumnWidths = If(ActivePane.LogicalColumnWidths Is Nothing, New List(Of Integer)(), ActivePane.LogicalColumnWidths.ToList())
        ' 前回のフォルダはペイン 1 のもの、ペイン 2・3 のフォルダは今のタブにある分だけ覚える（zip の中なら、zip のあるフォルダ。02 §5.1・§5.6。
        ' 07 §1 の 428。M4-106・M4-174）
        Dim first As String = RestorableFolderAt(0)
        If Not String.IsNullOrEmpty(first) Then settings.LastFolder = first
        settings.PaneFolders = RestorablePaneFolders(settings.PaneFolders)
    End Sub

    ''' <summary>
    ''' 選択が変わった（M1-26）。仮想リストでは、Shift での範囲の選択は VirtualItemsSelectionRangeChanged だけで届くので、両方を受ける。
    ''' 1 回の操作で何度も届くので、まとめて 1 回だけ数え直す。
    ''' </summary>
    Private Sub ItemList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ItemList1.SelectedIndexChanged, ItemList2.SelectedIndexChanged, ItemList3.SelectedIndexChanged
        ' アクティブでないペインの選択の変化（読み直して選択を戻したなど）は、ステータスバー・プレビューに映さない（アクティブにもしない。02 §5.1。M4-173）
        If PaneOf(sender) Is ActivePane Then ScheduleSelectionUpdate()
    End Sub

    Private Sub ItemList_VirtualItemsSelectionRangeChanged(sender As Object, e As ListViewVirtualItemsSelectionRangeChangedEventArgs) Handles ItemList1.VirtualItemsSelectionRangeChanged, ItemList2.VirtualItemsSelectionRangeChanged, ItemList3.VirtualItemsSelectionRangeChanged
        Dim pane As ExplorerPane = PaneOf(sender)
        ' Shift+クリック・全選択の範囲に入った見出しの行（候補表示・範囲の知らせ）は選ばない（M1-98）
        If e.IsSelected Then
            DeselectHeaderRows(pane, e.StartIndex, e.EndIndex)
        End If
        If pane Is ActivePane Then ScheduleSelectionUpdate()
    End Sub

    Private Sub ScheduleSelectionUpdate()
        If _selectionUpdatePending OrElse Not IsHandleCreated Then Return
        _selectionUpdatePending = True
        Try
            BeginInvoke(New MethodInvoker(AddressOf OnSelectionSettled))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
            _selectionUpdatePending = False
        End Try
    End Sub

    ''' <summary>選択が落ち着いた（1 回の操作でまとめて 1 回）。ステータスバーとプレビューを合わせる（M2-19）。</summary>
    Private Sub OnSelectionSettled()
        UpdateSelectionLabel()
        UpdatePreviewForSelection()
    End Sub

    ''' <summary>
    ''' ステータスバーに選択の数と、選んだファイルの大きさの合計を出す（標準エクスプローラと同じく「3 個の項目を選択  1.17 MB」。フォルダの大きさは数えない）。
    ''' </summary>
    Private Sub UpdateSelectionLabel()
        ' SelectedIndices の列挙は LVM_GETNEXTITEM を順に送る（1 万件の全選択で約 9 ms。M1-26 で測った）
        _selectionUpdatePending = False
        If IsDisposed Then Return
        If ActivePane.List.SelectedIndices.Count = 0 Then
            SelectionLabel.Text = ""
            Return
        End If
        Dim count As Integer
        Dim total As Long
        Dim hasFile As Boolean = MeasureSelection(count, total)
        SelectionLabel.Text = If(count = 0, "", String.Format("{0:N0} 個の項目を選択", count) & If(hasFile, "  " & SizeText.FormatTotal(total), ""))
    End Sub

    ''' <summary>
    ''' 選んだ項目の数（欄の見出しの行は数えない）と、ファイルの大きさの合計（フォルダは数えない）。ファイルが 1 つでもあれば True。
    ''' </summary>
    Private Function MeasureSelection(ByRef count As Integer, ByRef total As Long) As Boolean
        count = 0
        total = 0
        Dim hasFile As Boolean = False
        For Each index As Integer In ActivePane.List.SelectedIndices
            If ActivePane.IsShowingResults Then
                ' 欄の見出しの行（候補表示）は項目ではないので数えない
                If index >= ActivePane.ResultRows.Count OrElse ActivePane.ResultRows(index).Kind = Core.Search.SearchRowKind.Header Then Continue For
                count += 1
                If ActivePane.ResultRows(index).IsFolder Then Continue For
                total += ActivePane.ResultRows(index).Size
            Else
                If ActivePane.Contents Is Nothing OrElse index >= ActivePane.Contents.Entries.Count Then Continue For
                count += 1
                If ActivePane.Contents.Entries(index).IsDirectory Then Continue For
                total += ActivePane.Contents.Entries(index).Size
            End If
            hasFile = True
        Next
        Return hasFile
    End Function

    ''' <summary>フォーカスのある項目の名前（なければ Nothing）。</summary>
    Private Function FocusedEntryName(pane As ExplorerPane) As String
        ' 検索結果の行は、表示中のフォルダの項目ではない
        If pane.IsShowingResults Then Return Nothing
        Dim focusedItem As ListViewItem = pane.List.FocusedItem
        If focusedItem Is Nothing OrElse focusedItem.Index >= pane.Contents.Entries.Count Then Return Nothing
        Return pane.Contents.Entries(focusedItem.Index).Name
    End Function

    ''' <summary>名前の項目を選び、フォーカスを置いて見える位置へ動かす（選んだら True）。ない（消えた）ときは何もしない。</summary>
    Private Function SelectEntry(pane As ExplorerPane, name As String) As Boolean
        If name Is Nothing OrElse pane.IsShowingResults Then Return False
        For index As Integer = 0 To pane.Contents.Entries.Count - 1
            If String.Equals(pane.Contents.Entries(index).Name, name, StringComparison.OrdinalIgnoreCase) Then
                pane.List.SelectedIndices.Clear()
                pane.List.SelectedIndices.Add(index)
                pane.List.Items(index).Focused = True
                pane.List.EnsureVisible(index)
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>
    ''' 名前の項目をすべて選び、一覧の並びで最初の項目にフォーカスを置いて見える位置へ動かす（すべて選んだら True。作ったショートカット。M4-113）。1 つでも
    ''' 一覧になければ（まだ読み直しに出ていない）、何もせずに False（次の読み直しで選ぶ）。
    ''' </summary>
    Private Function SelectEntries(pane As ExplorerPane, names As IReadOnlyList(Of String)) As Boolean
        If names Is Nothing OrElse names.Count = 0 OrElse pane.IsShowingResults Then Return False
        If names.Count = 1 Then Return SelectEntry(pane, names(0))
        Dim indexes As New List(Of Integer)()
        For Each name As String In names
            Dim found As Integer = -1
            For index As Integer = 0 To pane.Contents.Entries.Count - 1
                If String.Equals(pane.Contents.Entries(index).Name, name, StringComparison.OrdinalIgnoreCase) Then
                    found = index
                    Exit For
                End If
            Next
            If found < 0 Then Return False
            indexes.Add(found)
        Next
        pane.List.SelectedIndices.Clear()
        For Each index As Integer In indexes
            pane.List.SelectedIndices.Add(index)
        Next
        Dim first As Integer = indexes.Min()
        pane.List.Items(first).Focused = True
        pane.List.EnsureVisible(first)
        Return True
    End Function

    ''' <summary>
    ''' 履歴の 1 項目。フォルダと、そこを離れたときにフォーカスのあった項目の名前。検索結果・候補の表示の項目（M1-89）は、その表示（searchView）と、
    ''' その表示を出していたときの表示中のフォルダ（path）。
    ''' </summary>
    Private NotInheritable Class HistoryEntry

        Friend Sub New(path As String, focusedName As String, Optional searchView As SearchView = Nothing)
            Me.Path = path
            Me.FocusedName = focusedName
            Me.SearchView = searchView
        End Sub

        Friend ReadOnly Property Path As String
        Friend ReadOnly Property FocusedName As String

        ''' <summary>検索結果・候補の表示（フォルダの項目なら Nothing）。</summary>
        Friend ReadOnly Property SearchView As SearchView

    End Class

    ''' <summary>
    ''' 表示中のフォルダの変更を監視する（02 §5.2、M1-22）。直下の項目の作成・削除・名前の変更・大きさ・更新日時・属性の変化で読み直す。
    ''' 監視を張るときはフォルダを開くので、UI スレッドの外で張る（切断した NAS で画面を止めない）。張れなかったら記録して、監視なしで続ける。
    ''' 一覧を読んでから監視を張るまでの間の変更は、次の変更まで反映されない（毎回読み直すと、移動のたびに列挙が 2 回になるため）。
    ''' isZip なら、path は表示中の zip ファイルで、zip のあるフォルダを監視し、その zip の変化（作成・削除・名前の変更・大きさ・更新日時）だけで読み直す
    ''' （02 §5.6。M4-106）。
    ''' </summary>
    Private Async Sub StartWatching(pane As ExplorerPane, path As String, Optional isZip As Boolean = False)
        StopWatching(pane)
        ' 表示中の場所かその祖先の名前を変える・移す・消す途中なら張らない（終えたら張り直す。02 §4.1。M4-159）
        If IsRelocating(path) Then Return
        ' 張り終えたら、始めたペインに付ける（その間にアクティブなペインを替えても。M4-172）
        pane.WatchedPath = path
        pane.WatchedIsZip = isZip
        Dim watcher As IO.FileSystemWatcher = Nothing
        Try
            watcher = Await Task.Run(Function() CreateWatcher(pane, path, isZip))
        Catch ex As Exception
            ' 想定内（長すぎるパス・切断・アクセス拒否・監視に対応しないファイルシステム）は Warning、それ以外は Error で記録する。
            ' どちらでも一覧は表示できているので、監視なしで続ける（監視は付随の機能なので、アプリは止めない）
            Dim expected As Boolean = TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is PlatformNotSupportedException
            AppServices.Log.Write(If(expected, LogLevel.Warning, LogLevel.Error), "フォルダの変更を監視できない: " & path, ex)
            If Not IsDisposed AndAlso String.Equals(path, pane.WatchedPath, StringComparison.OrdinalIgnoreCase) AndAlso isZip = pane.WatchedIsZip Then
                pane.WatchedPath = Nothing
                pane.WatchedIsZip = False
                ' 索引の状態（WatchStatusLabel。M1-61）とは別の欄に出す（フォルダを移るたびに、索引の監視・未接続の表示を消さないように。アクティブなペインのもの）
                SetWatchNotice(pane, If(isZip, "この zip の変更を監視していません", "このフォルダの変更を監視していません"))
            End If
            Return
        End Try
        ' 張っている間に別のフォルダへ移った・ウィンドウを閉じたら捨てる
        If IsDisposed OrElse Not String.Equals(path, pane.WatchedPath, StringComparison.OrdinalIgnoreCase) OrElse isZip <> pane.WatchedIsZip OrElse pane.FolderWatcher IsNot Nothing Then
            watcher.Dispose()
            Return
        End If
        ' 張っている間に、その場所かその祖先の名前を変え始めた・移し始めた・消し始めた（終えたら張り直す。M4-159）
        If IsRelocating(path) Then
            watcher.Dispose()
            pane.WatchedPath = Nothing
            pane.WatchedIsZip = False
            Return
        End If
        pane.FolderWatcher = watcher
        SetWatchNotice(pane, Nothing)
    End Sub

    ''' <summary>pane の監視の知らせを替える（ステータスバーには、アクティブなペインのものを出す。M4-172）。</summary>
    Private Sub SetWatchNotice(pane As ExplorerPane, notice As String)
        pane.WatchNotice = notice
        If pane Is ActivePane Then FolderWatchLabel.Text = If(notice, "")
    End Sub

    ''' <summary>
    ''' 監視を作って有効にする（フォルダを開く。UI スレッドから呼ばない）。イベントはスレッドプールで起きる。isZip なら、path（zip ファイル）のあるフォルダに張り、
    ''' その zip の知らせだけを受ける。
    ''' </summary>
    Private Function CreateWatcher(pane As ExplorerPane, path As String, isZip As Boolean) As IO.FileSystemWatcher
        Dim folder As String = If(isZip, FolderPath.GetParent(path), path)
        If folder Is Nothing Then Throw New ArgumentException("監視するフォルダがない: " & path)
        ' 長いパスのフォルダは、いちばん近い短い祖先に配下ごと張り、このフォルダに関わる知らせだけを受ける（FileSystemWatcher が長いパスに張れないため。04 §4.4）
        Dim scope As FolderWatchScope = FolderWatchScope.Create(folder)
        If scope Is Nothing Then Throw New IO.PathTooLongException("パスが長く、監視を張れる短い祖先がドライブの直下・共有しかないので張らない: " & folder)
        Dim watcher As New IO.FileSystemWatcher(scope.WatchPath) With {
            .IncludeSubdirectories = scope.IncludeSubdirectories,
            .NotifyFilter = IO.NotifyFilters.FileName Or IO.NotifyFilters.DirectoryName Or IO.NotifyFilters.Size Or IO.NotifyFilters.LastWrite Or IO.NotifyFilters.Attributes,
            .InternalBufferSize = 64 * 1024}
        Try
            Dim handler As IO.FileSystemEventHandler =
                Sub(sender, e)
                    Dim renamed As IO.RenamedEventArgs = TryCast(e, IO.RenamedEventArgs)
                    Dim oldPath As String = If(renamed Is Nothing, Nothing, renamed.OldFullPath)
                    If Not scope.Touches(e.ChangeType, e.FullPath, oldPath) Then Return
                    ' zip のあるフォルダのほかの項目の変化では、読み直さない
                    If isZip AndAlso Not String.Equals(e.FullPath, path, StringComparison.OrdinalIgnoreCase) AndAlso
                       Not String.Equals(oldPath, path, StringComparison.OrdinalIgnoreCase) Then Return
                    FolderWatcher_Changed(pane, sender, e)
                End Sub
            AddHandler watcher.Created, handler
            AddHandler watcher.Deleted, handler
            AddHandler watcher.Changed, handler
            AddHandler watcher.Renamed, Sub(sender, e) handler(sender, e)
            AddHandler watcher.Error, AddressOf FolderWatcher_Error
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch
            watcher.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>監視をやめる。予約した読み直し（タイマー）は止めない（張り直すときにも呼ぶため。Tick は表示中のフォルダを読み直す）。</summary>
    Private Sub StopWatching(pane As ExplorerPane)
        If pane.FolderWatcher IsNot Nothing Then
            pane.FolderWatcher.Dispose()
            pane.FolderWatcher = Nothing
        End If
        pane.WatchedPath = Nothing
        pane.WatchedIsZip = False
    End Sub

    ''' <summary>変更を受けた（スレッドプール）。UI スレッドで読み直しを予約する。</summary>
    Private Sub FolderWatcher_Changed(pane As ExplorerPane, sender As Object, e As IO.FileSystemEventArgs)
        ' プレビューに出しているファイルの変更なら、プレビューも読み直す（M2-44a）
        _previewReload.Notify(e)
        PostToUi(Sub() ScheduleRefresh(pane, sender))
    End Sub

    ''' <summary>
    ''' 監視が続けられなくなった（変更が多すぎて取りこぼした・切断）。読み直して、監視を張り直す。
    ''' </summary>
    Private Sub FolderWatcher_Error(sender As Object, e As IO.ErrorEventArgs)
        Dim watcher As IO.FileSystemWatcher = TryCast(sender, IO.FileSystemWatcher)
        AppServices.Log.Write(LogLevel.Warning, "フォルダの変更の監視でエラー: " & If(watcher Is Nothing, "", watcher.Path), e.GetException())
        PostToUi(
            Sub()
                ' 監視はペインごと。送り主の監視のペインを読み直す（古い監視なら捨てる。M4-172）
                Dim pane As ExplorerPane = _panes.FirstOrDefault(Function(candidate) candidate.FolderWatcher Is sender)
                If pane Is Nothing Then Return
                Dim path As String = pane.WatchedPath
                Dim isZip As Boolean = pane.WatchedIsZip
                StopWatching(pane)
                If path IsNot Nothing Then StartWatching(pane, path, isZip)
                ScheduleRefresh(pane, Nothing)
            End Sub)
    End Sub

    ''' <summary>最初のフォルダを開けなかったときに、%USERPROFILE% を開く（それも開けなかったなら、何もしない）。</summary>
    Private Sub OpenFallbackFolder(pane As ExplorerPane, failedPath As String, reason As Exception)
        Dim profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        If String.IsNullOrEmpty(profile) OrElse String.Equals(profile.TrimEnd("\"c), failedPath.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase) Then Return
        AppServices.Log.Write(LogLevel.Info, "最初のフォルダを開けなかったので、ユーザーのフォルダを開く: " & failedPath)
        ' 開き直すとステータスバーのエラーが消えるので、開き終えてから理由を出す（いつの間にか別のフォルダが開いたように見えないように）
        pane.PendingNotice = "開けなかったので、ユーザーのフォルダを開きました: " & failedPath & "（" & reason.Message & "）"
        NavigateTo(pane, profile)
    End Sub

    ''' <summary>
    ''' path の上のフォルダのうち、今もある一番近いものへ移る（表示中のフォルダが消えたとき。M1-22）。あるかどうかは UI スレッドの外で見る。
    ''' 見ている間に利用者が別のフォルダへ移ったら何もしない。どこも見つからなければ、今の表示とエラーの表示のままにする。
    ''' </summary>
    Private Async Sub NavigateToExistingAncestor(pane As ExplorerPane, path As String)
        ' 表示中のフォルダが消えたペインを移す（その間にアクティブなペインを替えても。M4-172）
        ' アクティブなペインを替えても続ける。そのペインで別の場所を出した・利用者が移り始めたらやめる（移動の版はアクティブでなくなると上がるので使わない）
        Dim shown As Integer = pane.FolderShownVersion
        Dim ancestor As String
        Try
            ancestor = Await Task.Run(Function() FindExistingAncestor(path))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "上のフォルダを探す途中で想定外のエラー: " & path, ex)
            Return
        End Try
        If ancestor Is Nothing OrElse IsDisposed OrElse shown <> pane.FolderShownVersion OrElse pane.LoadCancellation IsNot Nothing OrElse
           Not VisiblePanes.Contains(pane) Then Return
        AppServices.Log.Write(LogLevel.Info, "表示中のフォルダが見つからないので、上のフォルダへ移る: " & path & " → " & ancestor)
        NavigateTo(pane, ancestor)
    End Sub

    ''' <summary>ほかのスレッドから UI スレッドへ処理を渡す。ウィンドウが閉じていく途中なら捨てる。</summary>
    Private Sub PostToUi(action As Action)
        Try
            If IsHandleCreated AndAlso Not IsDisposed Then BeginInvoke(action)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 閉じる途中でハンドルがなくなった。読み直す必要もない
        End Try
    End Sub

    ''' <summary>
    ''' 読み直しを予約する。続けて変更が来ても、最初の変更から <see cref="WatchRefreshTimer"/> の間隔の後に 1 回だけ読み直す
    ''' （ログを書き続けるファイルなどがあっても、読み直しは間隔に 1 回に収まる）。古い監視からの知らせは捨てる。
    ''' </summary>
    Private Sub ScheduleRefresh(pane As ExplorerPane, sender As Object)
        ' 監視はペインごと。送り主の監視のペイン（sender が Nothing なら pane）に印を付ける。古い監視からの知らせは捨てる（M4-172）
        Dim target As ExplorerPane = If(sender Is Nothing, pane, _panes.FirstOrDefault(Function(candidate) candidate.FolderWatcher Is sender))
        If target Is Nothing Then Return
        target.RefreshPending = True
        If Not WatchRefreshTimer.Enabled Then WatchRefreshTimer.Start()
    End Sub

    Private Sub WatchRefreshTimer_Tick(sender As Object, e As EventArgs) Handles WatchRefreshTimer.Tick
        WatchRefreshTimer.Stop()
        ' 一覧の上で名前を編集している間・右クリックメニューを出している間は読み直さない（読み直すと編集が消える・メニューの項目と選択がずれる。終わってから
        ' 読み直す。M3-16・M3-24）
        If IsRenaming() OrElse _showingContextMenu Then
            WatchRefreshTimer.Start()
            Return
        End If
        ' 印の付いたペインを読み直す（見えていないペインの印は捨てる。M4-172）
        Dim visible As List(Of ExplorerPane) = VisiblePanes.ToList()
        For Each pane As ExplorerPane In _panes
            If Not pane.RefreshPending Then Continue For
            pane.RefreshPending = False
            If Not visible.Contains(pane) Then Continue For
            RefreshPaneFromWatcher(pane)
        Next
    End Sub

    ''' <summary>変更の監視の知らせで、ペイン pane を読み直す（M1-22）。</summary>
    Private Sub RefreshPaneFromWatcher(pane As ExplorerPane)
        ' 検索結果を出している間は読み直さず、フォルダ表示に戻ったときに読み直す（一覧を検索結果から替えないため。M1-85）
        If pane.IsShowingResults Then
            pane.FolderRefreshPending = True
            Return
        End If
        ' 利用者の移動で読み込み中なら読み直さない（移動を取り消さないため。移動した先は新しく読まれる）
        If pane.LoadCancellation IsNot Nothing OrElse String.IsNullOrEmpty(pane.Contents.Path) Then Return
        LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True, .Automatic = True})
    End Sub

    ''' <summary>読み直しの前の一覧の状態（選ばれていた項目の名前、フォーカスのある項目、一番上に見えていた項目）。</summary>
    Private NotInheritable Class ListViewState
        Friend ReadOnly Property SelectedNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Friend Property FocusedName As String
        Friend Property TopName As String
    End Class

    Private Function CaptureListViewState(pane As ExplorerPane) As ListViewState
        Dim state As New ListViewState() With {.FocusedName = FocusedEntryName(pane)}
        ' 検索結果の行は、表示中のフォルダの項目ではない
        If pane.IsShowingResults Then Return state
        For Each index As Integer In pane.List.SelectedIndices
            If index < pane.Contents.Entries.Count Then state.SelectedNames.Add(pane.Contents.Entries(index).Name)
        Next
        Dim top As ListViewItem = If(pane.Contents.Entries.Count > 0, pane.List.TopItem, Nothing)
        If top IsNot Nothing AndAlso top.Index < pane.Contents.Entries.Count Then state.TopName = pane.Contents.Entries(top.Index).Name
        Return state
    End Function

    ''' <summary>読み直した一覧に、前の状態を戻す（消えた項目は飛ばす）。</summary>
    Private Sub RestoreListViewState(pane As ExplorerPane, state As ListViewState)
        If pane.IsShowingResults Then Return
        Dim topIndex As Integer = -1
        Dim focusedIndex As Integer = -1
        pane.List.BeginUpdate()
        Try
            For index As Integer = 0 To pane.Contents.Entries.Count - 1
                Dim name As String = pane.Contents.Entries(index).Name
                If state.SelectedNames.Contains(name) Then pane.List.SelectedIndices.Add(index)
                If String.Equals(name, state.FocusedName, StringComparison.OrdinalIgnoreCase) Then focusedIndex = index
                If String.Equals(name, state.TopName, StringComparison.OrdinalIgnoreCase) Then topIndex = index
            Next
            If focusedIndex >= 0 Then pane.List.Items(focusedIndex).Focused = True
        Finally
            pane.List.EndUpdate()
        End Try
        If topIndex >= 0 Then pane.List.TopItem = pane.List.Items(topIndex)
    End Sub

    ''' <summary>開けなかったことをステータスバーに出す。一覧と表示中のフォルダ（CurrentFolder）は前のままにする。</summary>
    Private Sub ShowError(pane As ExplorerPane, path As String, ex As Exception)
        ' 壊れた zip・zip でない・分割された zip（02 §5.6。M4-106）
        Dim message As String = If(TypeOf ex Is IO.InvalidDataException, "zip として読めませんでした（" & ex.Message & "）: " & path,
                                   "開けません: " & path & "（" & ex.Message & "）")
        If pane IsNot ActivePane Then
            ' アクティブでないペインの知らせは、ペインに残してアクティブにしたときに出し、見出しに印を付ける（02 §5.1。M4-172）
            pane.ErrorNotice = message
            pane.HeaderNote = "（開けません）"
            UpdateTabTitle(pane)
            Return
        End If
        ' 検索結果から開けなかったときは、一覧は検索結果のままなので、件数も検索結果のまま（M1-89a）
        If Not pane.IsShowingResults Then ItemCountLabel.Text = String.Format("{0:N0} 個の項目", pane.Contents.Entries.Count)
        MessageLabel.Text = message
    End Sub

    ''' <summary>
    ''' pane のステータスバーの件数を書く（ステータスバーはアクティブなペインのもの。アクティブでないペインなら、ペインに残してアクティブにしたときに出す。
    ''' 02 §5.1。M4-172 のレビュー）。
    ''' </summary>
    Private Sub ShowCount(pane As ExplorerPane, text As String)
        If pane Is ActivePane Then ItemCountLabel.Text = text Else pane.CountText = text
    End Sub

    ''' <summary>
    ''' pane の知らせをステータスバーに出す（アクティブでないペインなら、ペインに残してアクティブにしたときに出す。02 §5.1。M4-172 のレビュー）。
    ''' </summary>
    Private Sub ShowPaneNotice(pane As ExplorerPane, text As String)
        If pane Is ActivePane Then MessageLabel.Text = text Else pane.PendingNotice = text
    End Sub

    ''' <summary>
    ''' 表示中のフォルダを contents にする。updateList が False なら、一覧（検索結果を出している）は替えず、表示中のフォルダ・題・パンくずだけを替える
    ''' （検索結果に戻る前に終わった読み込み。M1-85）。keepMessage なら、ステータスバーの知らせを残す（同じフォルダの読み直し。M3-13）。
    ''' </summary>
    Private Sub ShowContents(pane As ExplorerPane, contents As FolderContents, Optional updateList As Boolean = True, Optional keepMessage As Boolean = False)
        ' 検索結果からフォルダへ移った（項目を開いた、戻る・上へ、サイドバーなど）。検索結果をやめてフォルダ表示にする（02 §3.1 の表）
        If updateList AndAlso pane.IsShowingResults Then LeaveResultsForFolder(pane)
        ' 仮想リストは、項目の数が変わっても選択の番号を残すので、別のフォルダの項目が選ばれたままにならないように消す
        Dim active As Boolean = pane Is ActivePane
        If updateList Then
            pane.List.SelectedIndices.Clear()
            ' 同じフォルダの読み直し（変更の監視・F5・ファイル操作の後）では、操作の結果の知らせを残す（M3-13）。移動したとき（検索結果から同じフォルダへ
            ' 戻ったときも）は消す（知らせはアクティブなペインのもの。M4-172）
            If Not keepMessage AndAlso active Then MessageLabel.Text = ""
        End If
        ' ファイルごとのアイコンは、フォルダを移るたびに取り直す（前のフォルダの要求を捨て、失敗した結果も残さない）。キャッシュはウィンドウに 1 つなので、
        ' アクティブなペインで場所を替えたときだけ消し、ほかのペインの一覧も描き直して取り直させる（M4-172）
        If active Then
            _fileIcons.Clear()
            _pendingFileIcons.Clear()
            If _fileIconLoader IsNot Nothing Then _fileIconLoader.Reset()
            For Each other As ExplorerPane In VisiblePanes
                If other IsNot pane Then other.List.Invalidate()
            Next
        End If
        pane.Contents = contents
        ' 題はフォルダの名前（ドライブの直下・共有の根はパス）とアプリの名前・版（03 §4。M4-29）
        If active Then Text = Core.Startup.AppTitle.ForFolder(contents.Path, My.Application.Info.Version)
        UpdateTabTitle(pane)
        If updateList Then
            pane.List.VirtualListSize = contents.Entries.Count
            pane.List.Invalidate()
            ShowCount(pane, String.Format("{0:N0} 個の項目", contents.Entries.Count))
        End If
        If Not active Then Return
        _breadcrumbSegments = Breadcrumb.Split(contents.Path)
        LayoutBreadcrumb(pane)
        ' 読み直しで選択を戻しても、同じ項目の大きさが変わっただけでは選択の知らせが来ないことがあるので、数え直す
        If updateList Then ScheduleSelectionUpdate()
    End Sub

    ''' <summary>
    ''' アドレスバーにパンくずを並べる（03 §1.1、M1-17）。各階層のボタンのクリックでそこへ移動し、後ろの区切り（▸）で
    ''' その階層の中のフォルダを選べる（M1-18。今のフォルダの後ろにも付ける）。
    ''' 入りきらないときは、根元の側の階層から「«」のメニューにまとめる（今のフォルダはいつも見せる）。
    ''' 階層の数はフォルダによって変わるので、項目は実行時に作る。
    ''' </summary>
    Private Sub LayoutBreadcrumb(pane As ExplorerPane)
        If _breadcrumbMenuCancellation IsNot Nothing Then _breadcrumbMenuCancellation.Cancel()
        BreadcrumbToolStrip.SuspendLayout()
        Try
            For Each item As ToolStripItem In BreadcrumbToolStrip.Items.Cast(Of ToolStripItem)().ToList()
                item.Dispose()
            Next
            BreadcrumbToolStrip.Items.Clear()
            If _breadcrumbSegments.Count = 0 Then Return
            ' 階層ごとに、ボタンと後ろの区切りを 1 組にして並べる。幅は ToolStrip に入れてから測る（ToolStrip のフォントで測るため）
            Dim groups As New List(Of ToolStripItem())()
            For index As Integer = 0 To _breadcrumbSegments.Count - 1
                Dim nextName As String = If(index + 1 < _breadcrumbSegments.Count, _breadcrumbSegments(index + 1).Name, Nothing)
                Dim group As ToolStripItem() = {CreateBreadcrumbButton(_breadcrumbSegments(index)), CreateBreadcrumbSeparator(pane, _breadcrumbSegments(index), nextName)}
                BreadcrumbToolStrip.Items.AddRange(group)
                groups.Add(group)
            Next
            Dim available As Integer = BreadcrumbToolStrip.DisplayRectangle.Width
            Dim widths As List(Of Integer) = groups.Select(Function(group) group.Sum(Function(item) ItemWidth(item))).ToList()
            If widths.Sum() <= available Then Return
            ' 入りきらない。根元から隠して「«」のメニューにまとめる。今のフォルダ（最後の階層）は残す
            Dim overflow As New ToolStripDropDownButton("«") With {.AccessibleName = "上の階層", .ShowDropDownArrow = False, .ToolTipText = "上の階層"}
            BreadcrumbToolStrip.Items.Insert(0, overflow)
            Dim overflowWidth As Integer = ItemWidth(overflow)
            Dim hidden As Integer = 0
            While hidden < groups.Count - 1 AndAlso widths.Skip(hidden).Sum() + overflowWidth > available
                hidden += 1
            End While
            If hidden = 0 Then
                ' 階層が 1 つだけで狭いときなど。隠すものがなければ「«」は出さない
                overflow.Dispose()
                Return
            End If
            ' 隠した階層は、近いものを上にしてメニューに並べ、ボタンと区切りは捨てる
            For index As Integer = hidden - 1 To 0 Step -1
                Dim segment As BreadcrumbSegment = _breadcrumbSegments(index)
                Dim menuItem As New ToolStripMenuItem(segment.Name) With {.Tag = segment.Path, .ToolTipText = segment.Path}
                AddHandler menuItem.Click, AddressOf BreadcrumbItem_Click
                overflow.DropDownItems.Add(menuItem)
                For Each item As ToolStripItem In groups(index)
                    item.Dispose()
                Next
            Next
        Finally
            BreadcrumbToolStrip.ResumeLayout()
        End Try
    End Sub

    ''' <summary>
    ''' 階層の後ろの区切り（▸）。開くと、その階層の中のフォルダを並べる（M1-18）。nextName は、表示中のフォルダへ続く次の階層の名前
    ''' （チェックの印を付ける。今のフォルダの後ろなら Nothing）。中身は開くたびに読み直す。
    ''' </summary>
    Private Function CreateBreadcrumbSeparator(pane As ExplorerPane, segment As BreadcrumbSegment, nextName As String) As ToolStripDropDownButton
        Dim separator As New ToolStripDropDownButton("▸") With {
            .AccessibleName = segment.Name & " の中のフォルダ",
            .ShowDropDownArrow = False,
            .ToolTipText = segment.Name & " の中のフォルダ"}
        ' 項目がないとドロップダウンが開かないので、読み込み中の表示を入れておく
        separator.DropDownItems.Add(New ToolStripMenuItem("読み込み中…") With {.Enabled = False})
        AddHandler separator.DropDownOpening, Sub(sender, e) LoadBreadcrumbMenu(pane, separator, segment.Path, nextName)
        AddHandler separator.DropDownClosed,
            Sub(sender, e)
                ' 隣の区切りを続けて開いたとき、新しい読み込みを取り消さないように、自分のものだけを取り消す
                If _breadcrumbMenuOwner Is separator AndAlso _breadcrumbMenuCancellation IsNot Nothing Then _breadcrumbMenuCancellation.Cancel()
            End Sub
        Return separator
    End Function

    ''' <summary>
    ''' 区切りのドロップダウンに、path の中のフォルダを並べる。列挙は UI スレッドの外で行う（遅い NAS でも画面を止めない）。
    ''' 隠し・システムのフォルダは、一覧と同じく出さない。多いときは <see cref="MaxBreadcrumbMenuItems"/> 個までにする。
    ''' </summary>
    Private Async Sub LoadBreadcrumbMenu(pane As ExplorerPane, separator As ToolStripDropDownButton, path As String, nextName As String)
        If _breadcrumbMenuCancellation IsNot Nothing Then _breadcrumbMenuCancellation.Cancel()
        ' zip とその中の階層は、目録から並べる（02 §5.6。M4-106）
        If IsZipVirtual(pane, path, isFolder:=True) Then
            ShowArchiveBreadcrumbMenu(pane, separator, path, nextName)
            Return
        End If
        Dim source As New CancellationTokenSource()
        _breadcrumbMenuCancellation = source
        _breadcrumbMenuOwner = separator
        Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
        SetBreadcrumbMenuMessage(separator, "読み込み中…")
        Try
            Dim contents As FolderContents = Await Task.Run(Function() FolderContents.Load(_enumerator, path, showHidden, source.Token))
            If source.IsCancellationRequested OrElse separator.IsDisposed Then Return
            FillBreadcrumbMenu(separator, path, contents.Entries.Where(Function(entry) entry.IsDirectory).ToList(), nextName)
        Catch ex As OperationCanceledException
            ' 閉じた・並べ直した
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException
            ' 想定内（アクセス拒否・ない・切断）。メニューに出す
            AppServices.Log.Write(LogLevel.Warning, "区切りのメニューでフォルダを読めなかった: " & path, ex)
            If Not source.IsCancellationRequested AndAlso Not separator.IsDisposed Then SetBreadcrumbMenuMessage(separator, "開けません（" & ex.Message & "）")
        Catch ex As Exception
            ' 想定外。記録してメニューに出す（利用者の操作なので、アプリは止めない）
            AppServices.Log.Write(LogLevel.Error, "区切りのメニューを作る途中で想定外のエラー: " & path, ex)
            If Not source.IsCancellationRequested AndAlso Not separator.IsDisposed Then SetBreadcrumbMenuMessage(separator, "開けません（" & ex.Message & "）")
        Finally
            If _breadcrumbMenuCancellation Is source Then
                _breadcrumbMenuCancellation = Nothing
                _breadcrumbMenuOwner = Nothing
            End If
            source.Dispose()
        End Try
    End Sub

    ''' <summary>
    ''' 区切りのドロップダウンに、path の中のフォルダ folders を並べる（多いときは <see cref="MaxBreadcrumbMenuItems"/> 個まで。表示中のフォルダへ続く
    ''' 階層 nextName に印を付ける）。
    ''' </summary>
    Private Sub FillBreadcrumbMenu(separator As ToolStripDropDownButton, path As String, folders As List(Of FileEntry), nextName As String)
        If folders.Count = 0 Then
            SetBreadcrumbMenuMessage(separator, "（フォルダはありません）")
            Return
        End If
        Dim items As New List(Of ToolStripItem)()
        For Each folder As FileEntry In folders.Take(MaxBreadcrumbMenuItems)
            Dim folderPath As String = IO.Path.Combine(path, folder.Name)
            Dim menuItem As New ToolStripMenuItem(folder.Name) With {.Tag = folderPath, .ToolTipText = folderPath}
            ' 表示中のフォルダへ続く階層に印を付ける（標準エクスプローラは太字。フォントを作らずに済む印にした）
            menuItem.Checked = String.Equals(folder.Name, nextName, StringComparison.OrdinalIgnoreCase)
            AddHandler menuItem.Click, AddressOf BreadcrumbItem_Click
            items.Add(menuItem)
        Next
        If folders.Count > MaxBreadcrumbMenuItems Then
            items.Add(New ToolStripMenuItem(String.Format("ほか {0:N0} 個（フォルダを開いて見てください）", folders.Count - MaxBreadcrumbMenuItems)) With {.Enabled = False})
        End If
        ReplaceBreadcrumbMenuItems(separator, items)
    End Sub

    ''' <summary>ドロップダウンの中身を、押せない 1 行の知らせにする。</summary>
    Private Shared Sub SetBreadcrumbMenuMessage(separator As ToolStripDropDownButton, message As String)
        ReplaceBreadcrumbMenuItems(separator, {New ToolStripMenuItem(message) With {.Enabled = False}})
    End Sub

    Private Shared Sub ReplaceBreadcrumbMenuItems(separator As ToolStripDropDownButton, items As IEnumerable(Of ToolStripItem))
        Dim oldItems As List(Of ToolStripItem) = separator.DropDownItems.Cast(Of ToolStripItem)().ToList()
        separator.DropDown.SuspendLayout()
        Try
            separator.DropDownItems.Clear()
            separator.DropDownItems.AddRange(items.ToArray())
        Finally
            separator.DropDown.ResumeLayout()
        End Try
        For Each item As ToolStripItem In oldItems
            item.Dispose()
        Next
    End Sub

    Private Function CreateBreadcrumbButton(segment As BreadcrumbSegment) As ToolStripButton
        Dim button As New ToolStripButton(segment.Name) With {
            .DisplayStyle = ToolStripItemDisplayStyle.Text,
            .AccessibleName = segment.Name,
            .Tag = segment.Path,
            .ToolTipText = segment.Path}
        AddHandler button.Click, AddressOf BreadcrumbButton_Click
        AddHandler button.MouseDown, AddressOf BreadcrumbButton_MouseDown
        AddHandler button.MouseMove, AddressOf BreadcrumbButton_MouseMove
        AddHandler button.MouseUp, AddressOf BreadcrumbItem_MouseUp
        Return button
    End Function

    ''' <summary>パンくずの階層の中クリックで、その階層を新しいタブ（後ろ）で開く（M1-24・M4-20）。</summary>
    Private Sub BreadcrumbItem_MouseUp(sender As Object, e As MouseEventArgs)
        If e.Button = MouseButtons.Left Then _breadcrumbDragPath = Nothing
        Dim path As String = TryCast(DirectCast(sender, ToolStripItem).Tag, String)
        If e.Button = MouseButtons.Middle AndAlso path IsNot Nothing Then OpenFolderInNewTab(path, NavigationSource.None)
    End Sub

    ''' <summary>パンくずの階層のボタンを左ボタンで押した位置（スクリーンの座標。ドラッグを始めるかを決める。M4-99）。</summary>
    Private _breadcrumbDragStart As Point

    ''' <summary>
    ''' 左ボタンで押しているパンくずの階層のパス（離したら・ドラッグを始めたら Nothing。M4-99）。パンくずは読み直し・幅の変化で作り直されるので、
    ''' ボタンではなくここに持つ。
    ''' </summary>
    Private _breadcrumbDragPath As String

    ''' <summary>パンくずの階層をドラッグした（その後のクリックで、その階層へ移らない。次に押したとき・ドラッグの後にパンくずを作り直すときに消す。M4-99）。</summary>
    Private _breadcrumbDragged As Boolean

    ''' <summary>パンくずの階層のボタンを押した。左ボタンなら、ドラッグを始められるように、押した位置と階層のパスを覚える（M4-99）。</summary>
    Private Sub BreadcrumbButton_MouseDown(sender As Object, e As MouseEventArgs)
        _breadcrumbDragged = False
        _breadcrumbDragPath = If(e.Button = MouseButtons.Left, TryCast(DirectCast(sender, ToolStripItem).Tag, String), Nothing)
        ' zip とその中の階層はドラッグできない（クイックアクセスにピン留めできない。02 §5.6。M4-106）
        If _breadcrumbDragPath IsNot Nothing AndAlso IsZipVirtual(ActivePane, _breadcrumbDragPath, isFolder:=True) Then _breadcrumbDragPath = Nothing
        _breadcrumbDragStart = Control.MousePosition
    End Sub

    Private Sub BreadcrumbButton_MouseMove(sender As Object, e As MouseEventArgs)
        StartBreadcrumbDragIfMoved()
    End Sub

    ''' <summary>押したボタンの外へ出た後の動き（ToolStrip がマウスを捕まえているので、ToolStrip に来る。M4-99）。</summary>
    Private Sub BreadcrumbToolStrip_MouseMove(sender As Object, e As MouseEventArgs) Handles BreadcrumbToolStrip.MouseMove
        StartBreadcrumbDragIfMoved()
    End Sub

    ''' <summary>押したボタンの外で離した（ドラッグを始めずに終わった。M4-99）。</summary>
    Private Sub BreadcrumbToolStrip_MouseUp(sender As Object, e As MouseEventArgs) Handles BreadcrumbToolStrip.MouseUp
        If e.Button = MouseButtons.Left Then _breadcrumbDragPath = Nothing
    End Sub

    ''' <summary>
    ''' パンくずの階層を押したまま、OS のドラッグの距離を超えて動かしたら、その階層のフォルダをドラッグで渡す（02 §5.1。M4-99）。ファイルドロップ形式の
    ''' リンクだけを許す（ほかのアプリに落としてもフォルダはコピー・移動しない。標準エクスプローラのアドレスバーと同じ）。サイドバーのクイックアクセスの節に
    ''' 落とすとピン留めする（ピン留めはサイドバーが受けて行う）。一覧・パンくずに落とすと、入る先にショートカットを作る（アプリへのドロップ。M4-115・M4-156）。
    ''' ドラッグした後は、どこで離しても（Esc でやめても）その階層へ移らない（パンくずを作り直して、ボタンを押した状態も捨てる）。
    ''' </summary>
    Private Sub StartBreadcrumbDragIfMoved()
        Dim path As String = _breadcrumbDragPath
        If path Is Nothing Then Return
        If (Control.MouseButtons And MouseButtons.Left) = 0 Then
            _breadcrumbDragPath = Nothing
            Return
        End If
        Dim dragSize As Size = SystemInformation.DragSize
        Dim area As New Rectangle(_breadcrumbDragStart.X - dragSize.Width \ 2, _breadcrumbDragStart.Y - dragSize.Height \ 2, dragSize.Width, dragSize.Height)
        If area.Contains(Control.MousePosition) Then Return
        _breadcrumbDragPath = Nothing
        _breadcrumbDragged = True
        BreadcrumbToolStrip.DoDragDrop(New DataObject(DataFormats.FileDrop, New String() {path}), DragDropEffects.Link)
        If IsDisposed Then Return
        ' ボタンのイベントの中なので、作り直すのは後で（Esc でやめて、まだ押しているときも、離す前に作り直すので、クリックにならない）
        BeginInvoke(New MethodInvoker(
            Sub()
                _breadcrumbDragged = False
                LayoutBreadcrumb(ActivePane)
            End Sub))
    End Sub

    ''' <summary>パンくずの階層のボタンのクリック。ドラッグした後なら移らない（M4-99）。</summary>
    Private Sub BreadcrumbButton_Click(sender As Object, e As EventArgs)
        _breadcrumbDragPath = Nothing
        If _breadcrumbDragged Then
            _breadcrumbDragged = False
            Return
        End If
        BreadcrumbItem_Click(sender, e)
    End Sub

    Private Shared Function ItemWidth(item As ToolStripItem) As Integer
        Return item.GetPreferredSize(Size.Empty).Width + item.Margin.Horizontal
    End Function

    ''' <summary>
    ''' パンくずの階層・メニューの項目のクリック。移動するとパンくずを作り直す（開いているメニューも捨てる）ので、
    ''' クリックの処理とメニューが閉じ終わってから移動する。
    ''' </summary>
    Private Sub BreadcrumbItem_Click(sender As Object, e As EventArgs)
        Dim path As String = TryCast(DirectCast(sender, ToolStripItem).Tag, String)
        If path IsNot Nothing Then BeginInvoke(New Action(Of String)(Sub(target) NavigateTo(ActivePane, target)), path)
    End Sub

    ''' <summary>パンくずの空いた所（階層のボタンや区切りのない所）をクリックしたら、テキストで入力できるようにする（M1-19）。</summary>
    Private Sub BreadcrumbToolStrip_MouseDown(sender As Object, e As MouseEventArgs) Handles BreadcrumbToolStrip.MouseDown
        If e.Button = MouseButtons.Left AndAlso BreadcrumbToolStrip.GetItemAt(e.Location) Is Nothing Then BeginAddressEdit()
    End Sub

    ''' <summary>
    ''' アドレスバーをテキストの入力に切り替える（M1-19。Alt+D・Ctrl+L・F4 は M1-98）。表示中のフォルダのパスを入れて全体を選ぶ。
    ''' もう入力しているなら、打った文字は残して全体を選ぶ（標準エクスプローラと同じ）。
    ''' </summary>
    Friend Sub BeginAddressEdit()
        If AddressTextBox.Visible Then
            AddressTextBox.Focus()
            AddressTextBox.SelectAll()
            Return
        End If
        AddressTextBox.Text = PaneFolder(ActivePane)
        BreadcrumbToolStrip.Visible = False
        AddressTextBox.Visible = True
        AddressTextBox.Focus()
        AddressTextBox.SelectAll()
    End Sub

    ''' <summary>テキストの入力をやめて、パンくずに戻す（候補も閉じる）。</summary>
    Private Sub EndAddressEdit(pane As ExplorerPane)
        HideAddressCompletions(pane)
        If Not AddressTextBox.Visible Then Return
        ' フォーカスのある入力欄を隠すと、次のコントロール（検索ボックス）へ移って候補表示が出るので、先に一覧へ移す
        If AddressTextBox.Focused Then pane.List.Focus()
        AddressTextBox.Visible = False
        BreadcrumbToolStrip.Visible = True
    End Sub

    Private Sub AddressTextBox_KeyDown(sender As Object, e As KeyEventArgs) Handles AddressTextBox.KeyDown
        Select Case e.KeyCode
            Case Keys.Enter
                e.SuppressKeyPress = True
                CommitAddress()
            Case Keys.Escape
                e.SuppressKeyPress = True
                EndAddressEdit(ActivePane)
                ActivePane.List.Focus()
        End Select
    End Sub

    ''' <summary>ほかの所をクリックしたら、入力をやめる（標準エクスプローラと同じ。候補を押したときは続ける。M1-97）。</summary>
    Private Sub AddressTextBox_Leave(sender As Object, e As EventArgs) Handles AddressTextBox.Leave
        If AddressCompletionList.Focused Then Return
        EndAddressEdit(ActivePane)
    End Sub

    ''' <summary>
    ''' 入力したパスへ移る。環境変数を展開し、相対パスは表示中のフォルダから数える（Core の AddressInput）。パスとして読めないときは、入力を続けられるようにする。
    ''' </summary>
    Private Sub CommitAddress()
        HideAddressCompletions(ActivePane)
        Dim text As String = AddressTextBox.Text
        Dim folder As String = PaneFolder(ActivePane)
        Dim path As String = AddressInput.Resolve(text, If(String.IsNullOrEmpty(folder), Nothing, folder))
        If path Is Nothing Then
            MessageLabel.Text = "パスとして読めません: " & text
            Return
        End If
        EndAddressEdit(ActivePane)
        ActivePane.List.Focus()
        OpenAddress(path)
    End Sub

    ''' <summary>
    ''' 入力したパスを開く。フォルダならそこへ移り、ファイルならそのフォルダを開いてファイルを選ぶ。あるかどうかは UI スレッドの外で確かめる
    ''' （属性を見るだけなので、クラウドのみのファイルもダウンロードされない）。どちらでもなければステータスバーに出す。
    ''' </summary>
    Private Async Sub OpenAddress(path As String)
        Dim pane As ExplorerPane = ActivePane
        Dim version As Integer = pane.NavigationVersion
        Dim kind As AddressTarget
        Try
            kind = Await Task.Run(Function() PathKind(path))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "アドレスを確かめる途中で想定外のエラー: " & path, ex)
            If Not IsDisposed Then MessageLabel.Text = "開けません: " & path & "（" & ex.Message & "）"
            Return
        End Try
        ' 確かめている間に、利用者が別のフォルダへ移った・ペインを替えたら何もしない
        If IsDisposed OrElse version <> pane.NavigationVersion Then Return
        ' 移すのは、確かめ始めたペイン（版を確かめたので、ふだんはアクティブなペインのまま。M4-172 のレビュー）
        OpenCheckedAddress(pane, path, kind)
    End Sub

    ''' <summary>確かめたアドレスをペイン pane で開く（<see cref="OpenAddress"/> の続き）。</summary>
    Private Sub OpenCheckedAddress(pane As ExplorerPane, path As String, kind As AddressTarget)
        ' アドレスバーへの入力から移ったフォルダは、利用として数える（02 §4.3、M1-91。ファイルを入れたときは、そのファイルのあるフォルダ）
        Select Case kind
            Case AddressTarget.Folder
                NavigateTo(pane, path, NavigationSource.AddressBar)
            Case AddressTarget.File
                ' zip は、フォルダと同じく中へ移る（02 §5.6。M4-106）
                If Core.Archives.ArchivePath.IsZipName(path) Then
                    NavigateTo(pane, path, NavigationSource.AddressBar)
                    Return
                End If
                Dim parent As String = FolderPath.GetParent(path)
                If parent IsNot Nothing Then LoadFolder(pane, New FolderLoad(parent) With {.SelectName = IO.Path.GetFileName(path), .Usage = NavigationSource.AddressBar})
            Case Else
                ' ない・切断・アクセス拒否のときも、フォルダとして開いてみて、その結果（理由）をステータスバーに出す（zip の中のパスも、ここから移る）
                NavigateTo(pane, path, NavigationSource.AddressBar)
        End Select
    End Sub

    Private Enum AddressTarget
        ''' <summary>ない・読めない。</summary>
        Missing
        Folder
        File
    End Enum

    Private Shared Function PathKind(path As String) As AddressTarget
        Dim extended As String = LongPath.ToExtended(path)
        If IO.Directory.Exists(extended) Then Return AddressTarget.Folder
        If IO.File.Exists(extended) Then Return AddressTarget.File
        Return AddressTarget.Missing
    End Function

    ''' <summary>アドレスバーの幅が変わったら、入りきる階層を並べ直す。</summary>
    Private Sub BreadcrumbToolStrip_Resize(sender As Object, e As EventArgs) Handles BreadcrumbToolStrip.Resize
        ' フォームを作っている途中（InitializeComponent の中。ペインはまだない）にも来る（M4-181 の退行。M4-185a）
        If _panes Is Nothing Then Return
        LayoutBreadcrumb(ActivePane)
    End Sub

    ''' <summary>仮想リストの 1 行を作る（見えている行だけが呼ばれる）。</summary>
    Private Sub ItemList_RetrieveVirtualItem(sender As Object, e As RetrieveVirtualItemEventArgs) Handles ItemList1.RetrieveVirtualItem, ItemList2.RetrieveVirtualItem, ItemList3.RetrieveVirtualItem
        ' その一覧のペインの行（アクティブでないペインの一覧も描く。04 §3。M4-171）
        Dim pane As ExplorerPane = PaneOf(sender)
        RetrieveListItem(pane, e)
    End Sub

    Private Sub RetrieveListItem(pane As ExplorerPane, e As RetrieveVirtualItemEventArgs)
        If pane.IsShowingResults Then
            RetrieveResultItem(pane, e)
            Return
        End If
        If e.ItemIndex >= pane.Contents.Entries.Count Then
            ' 表示を替えている途中の問い合わせ（来ないはずだが、来ても落とさない）
            e.Item = New ListViewItem("")
            Return
        End If
        Dim entry As FileEntry = pane.Contents.Entries(e.ItemIndex)
        ' zip の中の項目は、拡張子からアイコンと種類を決める（ファイルごとのアイコンは取れない。02 §5.6。M4-106）
        Dim key As String = If(IsInZip(pane), IconKey.ForName(entry.Name, entry.IsDirectory, isCloudOnly:=True), IconKey.ForEntry(entry))
        Dim keyInfo As ShellIconInfo = KeyInfoFor(entry, key)
        ' 名前を変えている項目は、新しい名前で出す（変え終えるまで。アイコン・種類は読み直しで直す。M4-102）
        Dim name As String = entry.Name
        If _pendingRename IsNot Nothing Then name = If(PendingNameFor(IO.Path.Combine(pane.Contents.Path, entry.Name)), entry.Name)
        ' アイコンは名前の列を描くときに描く（行の高さを決める空白の絵を指し、システムのイメージリストの番号は Tag に持つ。M4-34a）
        Dim item As New ListViewItem(name) With {.ImageIndex = 0, .Tag = If(key IsNot Nothing, keyInfo.Index, PerFileIconIndex(pane, entry, keyInfo))}
        item.SubItems.Add(If(entry.LastWriteTimeUtc = DateTime.MinValue, "", entry.LastWriteTimeUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")))
        item.SubItems.Add(keyInfo.TypeName)
        item.SubItems.Add(FolderContents.FormatSize(entry))
        ' 隠し・システムの項目は、標準エクスプローラと同じく薄く出す（表示するのは Ctrl+H で切り替えたときだけ。M1-21）
        If entry.IsHidden OrElse entry.IsSystem Then item.ForeColor = SystemColors.GrayText
        e.Item = item
    End Sub

    ''' <summary>
    ''' 項目の、拡張子ごとのアイコンと種類の名前。key は <see cref="IconKey.ForEntry"/> の結果で、Nothing（ファイルごとに違う種類）なら
    ''' 拡張子のものを返す（種類の名前は、ファイルごとに違う種類でも拡張子のものを出す）。
    ''' </summary>
    Private Function KeyInfoFor(entry As FileEntry, key As String) As ShellIconInfo
        Return IconForKey(If(key, IO.Path.GetExtension(entry.Name).ToLowerInvariant()))
    End Function

    ''' <summary>
    ''' 拡張子ごとのアイコンと種類の名前（キャッシュ。ファイルに触れずに OS から取るので、UI スレッドで呼んでよい）。
    ''' </summary>
    Private Function IconForKey(key As String) As ShellIconInfo
        Dim info As ShellIconInfo = Nothing
        If Not _keyIcons.TryGetValue(key, info) Then
            info = ShellIcons.ForKey(key)
            _keyIcons(key) = info
        End If
        Return info
    End Function

    ''' <summary>
    ''' ファイルごとに違う種類（実行ファイル・ショートカットなど）のアイコンの番号。取れるまで拡張子のアイコンを出し、
    ''' 別のスレッドで取ったら描き直す（04 §9。クラウドのみのファイルは IconKey が拡張子のキーを返すので、ここには来ない）。
    ''' </summary>
    Private Function PerFileIconIndex(pane As ExplorerPane, entry As FileEntry, keyInfo As ShellIconInfo) As Integer
        Return PerFileIconIndex(pane, IO.Path.Combine(pane.Contents.Path, entry.Name), keyInfo)
    End Function

    Private Function PerFileIconIndex(pane As ExplorerPane, fullPath As String, keyInfo As ShellIconInfo) As Integer
        Dim index As Integer
        If _fileIcons.TryGetValue(fullPath, index) Then Return If(index >= 0, index, keyInfo.Index)
        If _pendingFileIcons.Add(fullPath) Then _fileIconLoader.Request(fullPath)
        Return keyInfo.Index
    End Function

    Private Sub FileIconLoaded(path As String, index As Integer)
        _pendingFileIcons.Remove(path)
        _fileIcons(path) = index
        ' どのペインの項目のアイコンかは分けないので、見えている一覧をすべて描き直す（M4-172）
        For Each pane As ExplorerPane In VisiblePanes
            pane.List.Invalidate()
        Next
    End Sub

    ''' <summary>
    ''' 列見出しのクリックで並べ替える（M1-13）。同じ列なら向きを変える。別の列は昇順から（更新日時だけは、新しいものを探すことが多いので新しい順から）。
    ''' フォルダは、どの順でもファイルより前に置く（<see cref="FolderSort"/>）。
    ''' </summary>
    Private Sub ItemList_ColumnClick(sender As Object, e As ColumnClickEventArgs) Handles ItemList1.ColumnClick, ItemList2.ColumnClick, ItemList3.ColumnClick
        ' 列の見出しは一覧のボタンの押下として届かないので、ここでそのペインをアクティブにする（名前を変えている間は並べ替えない。02 §5.1。M4-173）
        If Not ActivatePane(PaneOf(sender)) Then Return
        ' 検索結果は、すべての一致から列の順で選び直す（M1-85a）
        If ActivePane.IsShowingResults Then
            SortResultsBy(ActivePane.List.Columns(e.Column))
            Return
        End If
        Dim column As SortColumn = SortColumnOf(ActivePane.List.Columns(e.Column))
        If column = ActivePane.SortBy Then
            ActivePane.SortDescending = Not ActivePane.SortDescending
        Else
            ActivePane.SortBy = column
            ActivePane.SortDescending = column = SortColumn.Modified
        End If
        UpdateSortArrow(ActivePane)
        ResortCurrent(ActivePane)
    End Sub

    Private Function SortColumnOf(header As ColumnHeader) As SortColumn
        If header Is ActivePane.ModifiedColumn Then Return SortColumn.Modified
        If header Is ActivePane.TypeColumn Then Return SortColumn.Type
        If header Is ActivePane.SizeColumn Then Return SortColumn.Size
        Return SortColumn.Name
    End Function

    Private Function HeaderOf(pane As ExplorerPane, column As SortColumn) As ColumnHeader
        Select Case column
            Case SortColumn.Modified
                Return pane.ModifiedColumn
            Case SortColumn.Type
                Return pane.TypeColumn
            Case SortColumn.Size
                Return pane.SizeColumn
            Case Else
                Return pane.NameColumn
        End Select
    End Function

    Private Sub UpdateSortArrow(pane As ExplorerPane)
        ListViewSortArrow.Apply(pane.List, HeaderOf(pane, pane.SortBy), pane.SortDescending)
    End Sub

    ''' <summary>
    ''' contents を並べ替える。並べ替えは UI スレッドの外で行う（項目の多いフォルダでも画面を止めない）。
    ''' 種類の名前は OS から取るので、先に UI スレッドで項目ごとに引いておく（キャッシュは UI スレッドだけで使う）。
    ''' </summary>
    Private Async Function SortAsync(contents As FolderContents, column As SortColumn, descending As Boolean) As Task(Of FolderContents)
        Dim typeName As Func(Of FileEntry, String) = Nothing
        If column = SortColumn.Type Then
            ' FileEntry は参照で比べる（同じ中身の項目でも別のもの）
            Dim names As New Dictionary(Of FileEntry, String)(contents.Entries.Count)
            For Each entry As FileEntry In contents.Entries
                names(entry) = KeyInfoFor(entry, IconKey.ForEntry(entry)).TypeName
            Next
            typeName = Function(entry) names(entry)
        End If
        Return Await Task.Run(Function() contents.Sorted(column, descending, typeName))
    End Function

    ''' <summary>表示中の中身を、今の並べ替えの順に並べ直す。選択とフォーカスは同じ項目に残す。</summary>
    Private Async Sub ResortCurrent(pane As ExplorerPane)
        ' 検索結果の列での並べ替えは M1-85a（ここはフォルダの一覧だけ）
        If pane.IsShowingResults Then Return
        ' 並べ替えは始めたペインに出す（その間にアクティブなペインを替えても。M4-172）
        pane.SortVersion += 1
        Dim version As Integer = pane.SortVersion
        Dim contents As FolderContents = pane.Contents
        Dim sorted As FolderContents
        pane.SortingContents = contents
        Try
            sorted = Await SortAsync(contents, pane.SortBy, pane.SortDescending)
        Catch ex As Exception
            ' 想定外。記録して知らせ、一覧は前の順のままにする（利用者の操作なので、アプリは止めない）
            AppServices.Log.Write(LogLevel.Error, "並べ替えの途中で想定外のエラー: " & contents.Path, ex)
            If version = pane.SortVersion Then ShowPaneNotice(pane, "並べ替えられません（" & ex.Message & "）")
            Return
        Finally
            If version = pane.SortVersion Then pane.SortingContents = Nothing
        End Try
        ' 並べ替えている間に、別の並べ替えやフォルダの移動、検索結果への切り替えがあったら捨てる
        If version <> pane.SortVersion OrElse contents IsNot pane.Contents OrElse pane.IsShowingResults Then Return
        ShowResorted(pane, contents, sorted)
    End Sub

    ''' <summary>並べ替えた一覧をペイン pane に出す（<see cref="ResortCurrent"/> の続き。選択とフォーカスは同じ項目に残す）。</summary>
    Private Sub ShowResorted(pane As ExplorerPane, contents As FolderContents, sorted As FolderContents)
        Dim selected As New List(Of FileEntry)()
        For Each index As Integer In pane.List.SelectedIndices
            selected.Add(contents.Entries(index))
        Next
        Dim focusedItem As ListViewItem = pane.List.FocusedItem
        Dim focused As FileEntry = If(focusedItem IsNot Nothing, contents.Entries(focusedItem.Index), Nothing)
        pane.Contents = sorted
        Dim positions As New Dictionary(Of FileEntry, Integer)(sorted.Entries.Count)
        For index As Integer = 0 To sorted.Entries.Count - 1
            positions(sorted.Entries(index)) = index
        Next
        pane.List.BeginUpdate()
        Try
            If selected.Count > 0 AndAlso selected.Count = sorted.Entries.Count Then
                ' すべて選んでいたら、1 回で選び直す（10 万件で 1 件ずつ送って固まらないように。M1-98）
                NativeMethods.SetListViewSelection(pane.List.Handle, -1, True)
            Else
                pane.List.SelectedIndices.Clear()
                For Each entry As FileEntry In selected
                    pane.List.SelectedIndices.Add(positions(entry))
                Next
            End If
            If focused IsNot Nothing Then
                Dim focusedIndex As Integer = positions(focused)
                pane.List.Items(focusedIndex).Focused = True
                pane.List.EnsureVisible(focusedIndex)
            End If
        Finally
            pane.List.EndUpdate()
        End Try
        pane.List.Invalidate()
    End Sub

    ''' <summary>
    ''' ダブルクリック／Enter で開く（02 §5.3、M1-14）。フォーカスのある項目（選ばれているもの）を 1 つだけ開く
    ''' （複数を選んでいても、アプリをまとめて起こさない。07 §1 #12）。Ctrl・Shift・Alt を押しているときは何もしない
    ''' （検索結果の Ctrl+Enter〔場所を開く〕は ProcessCmdKey で受ける〔M1-89〕。Shift+Enter は M3-20、Alt+Enter は M3-22 で割り当てる。03 §5.2）。
    ''' </summary>
    Private Sub ItemList_ItemActivate(sender As Object, e As EventArgs) Handles ItemList1.ItemActivate, ItemList2.ItemActivate, ItemList3.ItemActivate
        ' ボタン・フォーカスでアクティブにしている（替えられなかったペインでは開かない。M4-173）
        If ModifierKeys <> Keys.None OrElse PaneOf(sender) IsNot ActivePane Then Return
        OpenFocusedSelection()
    End Sub

    ''' <summary>フォーカスのある項目（選ばれているもの）を開く（Enter・ダブルクリック・右クリックメニューの「開く」。M3-24）。</summary>
    Private Sub OpenFocusedSelection()
        Dim focusedItem As ListViewItem = ActivePane.List.FocusedItem
        If focusedItem Is Nothing OrElse Not focusedItem.Selected Then Return
        If ActivePane.IsShowingResults Then
            ' 検索結果・候補の行（見出しの行は開かない）
            If focusedItem.Index < ActivePane.ResultRows.Count Then OpenResult(ActivePane, ActivePane.ResultRows(focusedItem.Index))
            Return
        End If
        OpenEntry(ActivePane.Contents.Entries(focusedItem.Index))
    End Sub

    ''' <summary>
    ''' 項目を開く。フォルダならそこへ移動し、ファイルは関連付けられたアプリで開く（呼び出しは UI スレッドの外。Platform の ShellLauncher）。
    ''' クラウドのみのファイルも、利用者が開いたのでそのまま渡す（ダウンロードは OS に任せる）。
    ''' </summary>
    Private Sub OpenEntry(entry As FileEntry)
        OpenItem(ActivePane, IO.Path.Combine(ActivePane.Contents.Path, entry.Name), entry)
    End Sub

    ''' <summary>
    ''' fullPath の項目 entry を開く（<see cref="OpenEntry"/>。検索結果の行からも。M1-85）。fromSearch（検索結果・候補から開いた）なら、開けなかったときに
    ''' 見つからなければ索引から消して知らせる（02 §2.5 の「開けなかったとき」、M1-89a）。
    ''' 利用として数える（02 §4.3、M1-91）: ファイルは開けたらすぐ。フォルダは、検索結果からならすぐ、一覧からなら 3 秒表示してから。
    ''' indexPath は、開けなかったときに索引から消す項目のパス（候補の行を表示用の表記で開くとき。照合用の表記。07 §1 #315。Nothing なら fullPath）。
    ''' notice は、フォルダを出し終えたときにステータスバーに出す知らせ（表示用の表記で移れなかった。Nothing なら出さない）。
    ''' </summary>
    Private Async Sub OpenItem(pane As ExplorerPane, fullPath As String, entry As FileEntry, Optional fromSearch As Boolean = False,
                               Optional highlightTerms As IReadOnlyList(Of String) = Nothing, Optional indexPath As String = Nothing,
                               Optional notice As String = Nothing)
        ' zip は、フォルダと同じく中へ移る（zip の中の zip には入らない。02 §5.6。M4-106）
        Dim insideArchive As Boolean = IsZipInnerPath(pane, fullPath)
        Dim action As OpenActionKind = OpenAction.For(entry, AppServices.Settings.General.MarkdownExtensions, insideArchive)
        Dim source As NavigationSource = If(fromSearch, NavigationSource.SearchResult, NavigationSource.List)
        Dim failurePath As String = If(indexPath, fullPath)
        If action = OpenActionKind.Navigate OrElse action = OpenActionKind.OpenArchive Then
            If fromSearch Then
                ' 開けなかったら、見つからなければ索引から消す（zip の中の項目は索引にないので確かめない。M4-112）
                Dim failed As Action(Of Exception) = Nothing
                If Not insideArchive Then failed = Sub(ex) HandleSearchOpenFailure(pane, failurePath, ex)
                LoadFolder(pane, New FolderLoad(fullPath) With {.Failed = failed, .Usage = source, .Loaded = NoticeWhenLoaded(pane, notice)})
            Else
                NavigateTo(pane, fullPath, source)
            End If
            Return
        End If
        If insideArchive Then
            ' zip の中のファイルは、取り出してから開く（Markdown はビューワ、ほかは既定のアプリ。ショートカットもリンク先を解決せずに既定のアプリへ。02 §5.6。M4-108）
            Dim location As Core.Archives.ArchivePath = ArchiveLocationOf(pane, fullPath)
            If location IsNot Nothing AndAlso Not location.IsRoot Then
                OpenArchiveFile(location, entry.Size, inViewer:=action = OpenActionKind.OpenInViewer)
            End If
            Return
        End If
        If action = OpenActionKind.OpenInViewer Then
            ' Markdown はビューワで開く（02 §5.3・§7。M2-39。見つからない・読めないときは、ビューワが知らせる）
            OpenInViewer(fullPath, entry.Size, highlightTerms:=highlightTerms)
            Return
        End If
        Try
            If action = OpenActionKind.OpenShortcut AndAlso Await NavigateToShortcutTargetAsync(pane, fullPath, source) Then Return
            Await ShellLauncher.OpenAsync(fullPath, Handle)
            AppServices.RecordUsage(fullPath, False)
        Catch ex As Exception
            ' Win32Exception は想定内（ない・アクセス拒否・関連付けの失敗など）。OS がダイアログを出すこともあるが、記録とステータスバーにも残す
            If TypeOf ex Is ComponentModel.Win32Exception Then
                AppServices.Log.Write(LogLevel.Warning, "開けなかった: " & fullPath, ex)
            Else
                AppServices.Log.Write(LogLevel.Error, "開く途中で想定外のエラー: " & fullPath, ex)
            End If
            ' 長いパスを OS が扱えなかったときは、その旨を出す（01 §7.3。関連付けアプリが開けなかったときは成功が返るので、アプリ側の表示に任せる。M3-29a）
            If Not IsDisposed Then MessageLabel.Text = "開けません: " & entry.Name & "（" & If(ShellPathLimit.Describe(ex, {fullPath}), ex.Message) & "）"
            If fromSearch AndAlso Not IsDisposed AndAlso TypeOf ex Is ComponentModel.Win32Exception Then HandleSearchOpenFailure(pane, failurePath, ex)
        End Try
    End Sub

    ''' <summary>表示用の表記で開く操作の回数（確かめている間に、また開いたら、前の確かめの結果では開かない。07 §1 #315）。</summary>
    Private _displayOpenVersion As Integer

    ''' <summary>
    ''' クイックアクセスの表示用の表記 displayPath で開く（サイドバー・候補表示。02 §4.2、07 §1 #315）。照合用の表記 path と違えば、UI スレッドの外で、
    ''' 今も同じ場所を指すかを確かめてから、open に開く先を渡す（指さなければ path と知らせの文字を渡し、ステータスバーにも出す。フォルダを移る open は、
    ''' 出し終えたときにも知らせを出す〔移るとステータスバーを消すため〕）。確かめている間は、ステータスバーに「場所を確かめています」と出す。確かめている
    ''' 間に、また開いた・ウィンドウを閉じたなら開かない。movesHere（このウィンドウの表示を替える open）なら、ほかの場所へ移ったときも開かない（新しい
    ''' タブ・ウィンドウ・ビューワで開く open は、移っても開く）。同じ表記（ドライブ／ネットワークの項目など）なら、確かめずにすぐ開く。
    ''' </summary>
    Private Async Sub OpenDisplayPath(pane As ExplorerPane, displayPath As String, path As String, open As Action(Of String, String), Optional movesHere As Boolean = True)
        _displayOpenVersion += 1
        If String.IsNullOrEmpty(displayPath) OrElse String.Equals(displayPath, path, StringComparison.Ordinal) Then
            open(path, Nothing)
            Return
        End If
        Dim version As Integer = _displayOpenVersion
        Dim navigation As Integer = pane.NavigationVersion
        ' ネットワークが遅いと確かめに時間がかかるので、その間は知らせる（開いたら消す）
        Dim checking As String = "場所を確かめています: " & displayPath
        MessageLabel.Text = checking
        Try
            Dim target As String = Await AppServices.ChooseOpenPathAsync(displayPath, path)
            If IsDisposed Then Return
            If MessageLabel.Text = checking Then MessageLabel.Text = ""
            If version <> _displayOpenVersion OrElse (movesHere AndAlso navigation <> pane.NavigationVersion) Then Return
            Dim notice As String = Nothing
            If Not String.Equals(target, displayPath, StringComparison.Ordinal) Then
                AppServices.Log.Write(LogLevel.Info, "表示用の表記が別の場所を指すので、照合用の表記で開く: " & displayPath & " → " & target)
                notice = AppServices.DisplayPathFallbackNotice(target)
            End If
            ' このウィンドウの表示を替えるもの（movesHere）は、呼び出し元が確かめ始めたペインで開く（版を確かめたので、アクティブなペインのまま。アクティブな
            ' ペインを替えると離れるペインの版を上げる。M4-172 のレビュー）
            open(target, notice)
            If notice IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.Text = notice
        Catch ex As Exception
            ' 想定外（開く処理の途中など）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "表示用の表記で開く途中で想定外のエラー: " & displayPath, ex)
            If Not IsDisposed Then MessageLabel.Text = "開けませんでした（ログを確認してください）: " & displayPath
        End Try
    End Sub

    ''' <summary>フォルダを出し終えたときに、ステータスバーに notice を出す処理（LoadFolder の loaded に渡す。notice が Nothing なら Nothing）。</summary>
    Private Function NoticeWhenLoaded(pane As ExplorerPane, notice As String) As Action
        If notice Is Nothing Then Return Nothing
        ' 出し終えたペインの知らせ（アクティブでなければ、アクティブにしたときに出す。M4-172 のレビュー）
        Return Sub() ShowPaneNotice(pane, notice)
    End Function

    ''' <summary>
    ''' Markdown をビューワで開く（02 §7.3。M2-39。最後にアクティブだったビューワで開き、なければ新しく開く）。size（一覧・索引の大きさ）が 10MB を
    ''' 超えるときは、開く前に確かめる（02 §6.1）。開いたら利用として数える。
    ''' </summary>
    Friend Sub OpenInViewer(path As String, size As Long, Optional newWindow As Boolean = False, Optional fragment As String = Nothing,
                            Optional highlightTerms As IReadOnlyList(Of String) = Nothing)
        If IsDisposed OrElse String.IsNullOrEmpty(path) Then Return
        If Not HostForm.ConfirmLargeDocument(Me, path, size) OrElse IsDisposed Then Return
        Dim host As HostForm = My.Application.Host
        If host Is Nothing Then Return
        host.OpenViewer(path, newWindow, fragment, highlightTerms)
        AppServices.RecordUsage(path, False)
    End Sub

    ''' <summary>
    ''' このウィンドウを folder へ移し、selectName があればその項目を選ぶ（ビューワのリンク・「ファイルの場所を開く」から。02 §7.3。M2-40）。
    ''' 検索結果を出していれば、やめてフォルダを出す。一覧から開いたフォルダとして利用を数える。allowArchive が False（起動の引数）なら、zip の中のパスは
    ''' 見つからないパスと同じに扱う（02 §5.6）。
    ''' </summary>
    Friend Sub ShowLocation(folder As String, Optional selectName As String = Nothing, Optional allowArchive As Boolean = True)
        If IsDisposed OrElse String.IsNullOrEmpty(folder) Then Return
        LoadFolder(ActivePane, New FolderLoad(folder) With {.SelectName = selectName, .Usage = NavigationSource.List, .AllowArchive = allowArchive})
    End Sub

    ''' <summary>
    ''' ショートカットのリンク先がフォルダなら、そこへ移動して True を返す（02 §5.3、M1-15）。フォルダでない・読めないときは False
    ''' （呼び出し側が .lnk を OS に開かせる。壊れた .lnk やなくなったリンク先は、OS が知らせる）。
    ''' 解決している間（切断した NAS で数秒かかることがある）に利用者が別のフォルダへ移ったら、移動せずに True を返す。
    ''' </summary>
    Private Async Function NavigateToShortcutTargetAsync(pane As ExplorerPane, linkPath As String, source As NavigationSource) As Task(Of Boolean)
        Dim version As Integer = pane.NavigationVersion
        Dim target As ShortcutTarget
        Try
            target = Await ShellLinkResolver.ResolveAsync(linkPath)
        Catch ex As Exception
            ' 壊れている・アクセス拒否・ないなど（COM の HRESULT はいろいろな例外になる）。記録して、OS に .lnk を開かせ、OS の表示に任せる
            AppServices.Log.Write(LogLevel.Warning, "ショートカットを読めなかった: " & linkPath, ex)
            Return IsDisposed
        End Try
        ' 待っている間にウィンドウが閉じたら何もしない
        If IsDisposed Then Return True
        If target Is Nothing OrElse Not target.IsDirectory Then Return False
        ' 待っている間に利用者が別のフォルダへ移ったら、リンク先へは移らない（ファイルを指すものは、上で開かせている）
        ' リンク先のフォルダは、ショートカットを開いた元の種類で利用として数える（M1-91）
        If version = pane.NavigationVersion Then
            ' 移すのは、解決し始めたペイン（版を確かめたので、アクティブなペインのまま。M4-172 のレビュー）
            NavigateTo(pane, target.Path, source)
        End If
        Return True
    End Function

    ''' <summary>
    ''' 一覧で文字を打つと、その文字で始まる項目へ飛ぶ（02 §5.2、M1-20）。打った文字の受け取りと選び直しは ListView が行い、
    ''' 仮想リストでは探す先だけをここで答える（続けて打った文字は前の文字とつなげて、同じ文字を繰り返すと次の項目から探して渡してくる）。
    ''' </summary>
    Private Sub ItemList_SearchForVirtualItem(sender As Object, e As SearchForVirtualItemEventArgs) Handles ItemList1.SearchForVirtualItem, ItemList2.SearchForVirtualItem, ItemList3.SearchForVirtualItem
        Dim pane As ExplorerPane = PaneOf(sender)
        SearchListItem(pane, e)
    End Sub

    Private Sub SearchListItem(pane As ExplorerPane, e As SearchForVirtualItemEventArgs)
        ' 文字の検索には、いつも前方一致で答える。ListView の文字入力による検索は、IsPrefixSearch が False で届く（アプリで確かめた）。
        ' 完全一致の検索（FindItemWithText）は使っていない
        If Not e.IsTextSearch OrElse String.IsNullOrEmpty(e.Text) Then Return
        If pane.IsShowingResults Then
            ' 欄の見出しの行（候補表示）には飛ばない
            e.Index = TypeAhead.FindIndex(pane.ResultRows, Function(row) If(row.Kind = Core.Search.SearchRowKind.Header, "", row.Name), e.Text, e.StartIndex)
            Return
        End If
        e.Index = TypeAhead.FindIndex(pane.Contents.Entries, Function(entry) entry.Name, e.Text, e.StartIndex)
    End Sub

    ''' <summary>一覧のハンドルが作り直されたら、並べ替えの矢印を付け直す（アイコンのイメージリストは WinForms が付け直す）。</summary>
    Private Sub ItemList_HandleCreated(sender As Object, e As EventArgs) Handles ItemList1.HandleCreated, ItemList2.HandleCreated, ItemList3.HandleCreated
        Dim pane As ExplorerPane = PaneOf(sender)
        ListHandleCreated(pane)
    End Sub

    Private Sub ListHandleCreated(pane As ExplorerPane)
        ' 行の高さは OS から読んで合わせるので、ハンドルができ直したら測り直す（M4-34）
        pane.ListIconKey = Nothing
        ApplyListRowSpacing(pane)
        If pane.IsShowingResults Then
            UpdateResultSortArrow(pane)
        Else
            UpdateSortArrow(pane)
        End If
    End Sub

    Private Sub ExplorerForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        CancelPreviewInitialization()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then RemoveHandler service.StatusChanged, AddressOf IndexService_StatusChanged
        StopSearch()
        StopPins()
        StopUsageSections()
        SaveWindowState()
        WatchRefreshTimer.Stop()
        ' すべてのペインの読み込みと監視をやめる（M4-172）
        For Each pane As ExplorerPane In _panes
            If pane.LoadCancellation IsNot Nothing Then pane.LoadCancellation.Cancel()
            StopWatching(pane)
        Next
        StopTreeWatchers()
        If _dropImage IsNot Nothing Then _dropImage.Dispose()
        If _previewReload IsNot Nothing Then _previewReload.Dispose()
        If _breadcrumbMenuCancellation IsNot Nothing Then _breadcrumbMenuCancellation.Cancel()
        If _fileIconLoader IsNot Nothing Then _fileIconLoader.Dispose()
    End Sub

End Class
