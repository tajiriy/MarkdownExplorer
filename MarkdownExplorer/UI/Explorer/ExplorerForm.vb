Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Tabs
Imports MarkdownExplorer.Platform

''' <summary>
''' エクスプローラウィンドウ（03 §1）。配置はデザイナ（ExplorerForm.Designer.vb）にあり、ここにはイベントの処理と表示のロジックだけを書く。
''' このファイルには、組み立てとペインの引き当て・起動・索引の状態・フォルダへの移動と読み込み・履歴・キー・ステータスバー・一覧の表示を置き、
''' ほかの機能は部分クラスのファイル（ExplorerForm.&lt;機能&gt;.vb）に置く。どの機能がどのファイルにあるかは 04 §3 の地図（M4-211）。
''' </summary>
Public Class ExplorerForm

    ' ---- 組み立てとペインの引き当て（04 §3） ----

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

    ''' <summary>ほかのスレッドから UI スレッドへ処理を渡す。ウィンドウが閉じていく途中なら捨てる。</summary>
    Private Sub PostToUi(action As Action)
        UiPost.Post(Me, action)
    End Sub

    ' ---- 起動（03 §1。02 §2.2） ----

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
            Return Not IsDisposed AndAlso Not _closeAfterShortcuts AndAlso Not _closeAfterZipJob AndAlso Not _closingAfterFileOperation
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
            pane.ApplyRowSpacing(LogicalToDeviceUnits(RowSpacing))
        Next
        _fileIconLoader = New PerFileIconLoader(AddressOf FileIconLoaded)
        For Each pane As ExplorerPane In _panes
            pane.UpdateSortArrow()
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
        ' 窓が最初から拡大率の違うモニターにあれば（OS は DPI の変化を知らせない）、知らせを自分で送って WinForms に拡大させる（窓の中心を保って大きさを合わせる）。
        ' 保存した位置を入れる前に合わせる（入れた位置が別のモニターなら、その後は OS の本物の知らせで替わる。M4-370）
        DpiHandles.SyncToMonitor(Me)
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
        Dim startPane As PaneTab = CurrentTab.ActivePane
        startPane.StartFolder = firstFolder
        ' 最初の読み込みを終える前に離れても、戻ったときに同じ指定で読み直せるように覚える
        startPane.StartSelectName = If(InitialFolder Is Nothing, Nothing, InitialSelection)
        startPane.StartUsage = InitialSource
        startPane.StartAllowArchive = InitialAllowsArchive
        LoadFolder(ActivePane, New FolderLoad(firstFolder) With {.SelectName = If(InitialFolder Is Nothing, Nothing, InitialSelection), .Usage = InitialSource, .AllowArchive = InitialAllowsArchive})
        ' 開いたときのフォーカス（02 §3.1）。検索ボックスなら候補を出す（フォーカスしただけでは出さないので、ここで出す。M4-01）。フォルダは読み込んだ後も、Esc で見られる
        ActiveControl = If(FocusSearchOnStart, DirectCast(SearchBox, Control), ActivePane.List)
        If FocusSearchOnStart Then ShowCandidates(ActivePane)
        ' Markdown から起動して名前索引の読み込みを遅らせていたら、ここで始める（索引の知らせを受ける用意をした後。04 §10、M2-57）
        AppServices.EnsureIndexStarted()
        ' 右クリックの「VS Code で開く」を出すかを決めるため、VS Code を裏で探し始める（プロセスで 1 回。02 §5.4。M4-97）
        AppServices.FindVsCodeAsync()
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

    ' ---- ステータスバーの索引の状態（02 §2.5、03 §1 の (6)） ----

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

    ' ---- フォルダへの移動と読み込み（02 §5.2。M1-11・M4-182） ----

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
        ' ドライブの一覧はフォルダではないので数えない（02 §5.7。後ろのタブで開いたときもここを通る）
        If DriveListLocation.IsPath(path) Then Return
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

        ''' <summary>そのフォルダに移ったときに呼ぶ（読んでいる途中の一覧で移ったら、そのとき。<see cref="Loaded"/> より先）。</summary>
        Friend Property FirstShown As Action

        ''' <summary>読んでいる途中の一覧でこのフォルダに移った（02 §5.2。M4-385。続き〔<see cref="Loaded"/>〕は、利用者が一覧を使った後に走る）。</summary>
        Friend Property ShownPartially As Boolean

        ''' <summary>False（起動の引数）なら、zip の中のパスは見つからないパスと同じに扱う（M4-106）。</summary>
        Friend Property AllowArchive As Boolean = True

        ''' <summary>変更の監視による読み直し（クラウドのみの zip を読まない）。</summary>
        Friend Property Automatic As Boolean

        ''' <summary>読み直しを、利用者の移動の読み込み中でも始める（F5・読み込みの続きの読み直し。B-EX-06）。</summary>
        Friend Property Force As Boolean

    End Class

    ''' <summary>
    ''' ペイン pane に、request のフォルダを読み込んで表示する。列挙は UI スレッドの外で行い、前の読み込みは取り消す。
    ''' 開けない（アクセス拒否・ない・切断）ときは、記録してステータスバーに出し、表示も履歴も前のままにする。
    ''' </summary>
    Private Async Sub LoadFolder(pane As ExplorerPane, request As FolderLoad)
        ' 読み込みは、始めたペインに出す（読み込んでいる間にアクティブなペインを替えても続ける。04 §3。M4-172）
        Dim reopensShown As Boolean = pane.TabShown AndAlso Not pane.ContentsIncomplete AndAlso String.Equals(request.Path, pane.Contents.Path, StringComparison.OrdinalIgnoreCase)
        Dim startPlan As FolderLoadStartPlan = FolderShowPlan.ForLoadStart(request.Refresh, pane.IsShowingResults, pane Is ActivePane,
                                                                           restoresView:=request.RestoreView IsNot Nothing, reopensShownFolder:=reopensShown)
        If startPlan.BumpsNavigation Then BumpNavigation(pane)
        ' 名前を変えた・作った項目を選ぶのは、そのフォルダの読み直しだけ（ほかへ移ったら捨てる。M3-16・M3-17）
        If startPlan.ClearsSelectAfterReload Then pane.SelectAfterReload = Nothing
        ' 前のフォルダまでツリーを開いている途中なら、やめる（M4-161a）
        If startPlan.CancelsSidebarReveal Then CancelSidebarReveal()
        ' 読み直しは、利用者の移動の読み込みを取り消さない（F5・読み込みの続きの読み直しを除く。移動した先は新しく読まれる。B-EX-06）
        If Not RefreshPolicy.MayStart(request.Refresh, request.Force, pane.LoadCancellation IsNot Nothing AndAlso Not pane.LoadIsRefresh) Then
            ' 途中まで出しているフォルダは、読み終えた後に読み直す（M4-385）
            If pane.ContentsIncomplete Then pane.ChangedWhileLoading = True
            Return
        End If
        pane.PendingHistoryIndex = request.HistoryIndex
        If pane.LoadCancellation IsNot Nothing Then pane.LoadCancellation.Cancel()
        Dim source As New CancellationTokenSource()
        pane.LoadCancellation = source
        pane.LoadIsRefresh = request.Refresh
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
        ' 検索結果を出しているときに始めた移動（検索結果から開いた、戻る・サイドバーなど）か（終わったら検索結果をやめる。M1-85）
        Dim resultsAtStart As Boolean = pane.IsShowingResults
        Dim resultsGenerationAtStart As Integer = pane.ResultsGeneration
        If startPlan.ShowsLoadingCount Then ItemCountLabel.PlainText = "読み込み中…"
        ' 利用者の移動で、時間がかかれば読めた分から出す（02 §5.2。M4-385）
        Dim progressive As ProgressiveLoad = Nothing
        If startPlan.ListsProgressively Then
            progressive = New ProgressiveLoad With {.Pane = pane, .Request = request, .Cancellation = source.Token, .ResultsAtStart = resultsAtStart,
                                                    .ResultsGenerationAtStart = resultsGenerationAtStart, .Watch = watch}
        End If
        Try
            Dim location As LoadedLocation = Await LoadLocationAsync(pane, request.Path, showHidden, source.Token, request.AllowArchive, allowDownload:=Not request.Automatic,
                                                                     listing:=If(progressive Is Nothing, Nothing, ListingProgressFor(progressive)))
            Dim contents As FolderContents = location.Contents
            ' 読み込めた（届いた）ので記録する（右クリックで OS 標準のメニューを出してよいか。04 §14。M3-28。zip の中なら、zip のあるフォルダ。ドライブの
            ' 一覧は場所ではないので記録しない。02 §5.7）
            If Not DriveListLocation.IsPath(request.Path) Then AppServices.Reachability.Record(If(location.Archive Is Nothing, request.Path, FolderPath.GetParent(location.Archive.ZipPath)))
            If source.IsCancellationRequested Then Return
            ' 読んだ直後は名前の昇順。ほかの順で表示しているなら、その順に並べ替える
            Dim column As SortColumn = pane.SortBy
            Dim descending As Boolean = pane.SortDescending
            If column <> SortColumn.Name OrElse descending Then
                contents = Await SortAsync(contents, column, descending)
                If source.IsCancellationRequested Then Return
            End If
            ' 途中まで出していて、名前の編集中・右クリックメニューの間・マウスで操作している途中なら、終わってから全部を出す（一覧を入れ替えると、編集が消える・メニューの項目がずれる）
            Do While progressive IsNot Nothing AndAlso progressive.Shown AndAlso (IsRenaming() OrElse _showingContextMenu OrElse IsPointerBusy(pane))
                Await Task.Delay(200)
                If source.IsCancellationRequested Then Return
            Loop
            ' ここからは同期の処理。始めたペインに出す
            If progressive IsNot Nothing Then progressive.Finished = True
            If progressive IsNot Nothing AndAlso progressive.Shown Then
                CompleteProgressiveLoad(progressive, contents, column, descending)
            Else
                ShowLoadedFolder(pane, request, location, contents, column, descending, resultsAtStart, resultsGenerationAtStart, watch)
            End If
            ' 読んでいる間に隠し・システムの項目の表示を切り替えていたら、読み直す（切り替えたときに、読み込み中のほかのペインは読み直さない。
            ' 移る途中の読み込みを、前のフォルダの読み直しで消さないように。M4-176）
            If showHidden <> AppServices.Settings.Explorer.ShowHidden AndAlso pane.TabShown AndAlso Not pane.IsShowingResults AndAlso
               Not String.IsNullOrEmpty(pane.Contents.Path) Then LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True, .Force = True})
        Catch ex As OperationCanceledException
            ' 新しい移動に取って代わられた
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is IO.InvalidDataException
            ' 想定内（アクセス拒否・ない・切断・パスの形が不正・zip として読めない）。標準エクスプローラと同じく、前のフォルダの表示のまま知らせる
            If source.IsCancellationRequested Then Return
            If progressive IsNot Nothing Then progressive.Finished = True
            If progressive IsNot Nothing AndAlso progressive.Shown Then
                ReportIncompleteLoad(progressive, LogLevel.Warning, ex)
                Return
            End If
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
            ' 途中まで出していたフォルダからの移動に失敗したら、残った表示を読み直して全部を出す（M4-385）
            Dim reloadIncomplete As Boolean = pane.ContentsIncomplete AndAlso Not String.Equals(request.Path, pane.Contents.Path, StringComparison.OrdinalIgnoreCase)
            If reloadIncomplete AndAlso pane.IsShowingResults Then pane.FolderRefreshPending = True
            If (reloadShown OrElse reloadIncomplete) AndAlso pane.LoadCancellation Is source AndAlso pane.TabShown AndAlso Not pane.IsShowingResults Then
                LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True, .Force = True})
            End If
        Catch ex As Exception
            ' 想定外。記録して知らせ、「読み込み中」のままにしない（利用者の操作なので、アプリは止めない）
            If source.IsCancellationRequested Then Return
            If progressive IsNot Nothing Then progressive.Finished = True
            If progressive IsNot Nothing AndAlso progressive.Shown Then
                ReportIncompleteLoad(progressive, LogLevel.Error, ex)
                Return
            End If
            AppServices.Log.Write(LogLevel.Error, "フォルダを開く途中で想定外のエラー: " & request.Path, ex)
            ShowError(pane, request.Path, ex)
            ' 出し直している途中なら、空のまま残さない（M4-184）
            ShowUnshownPane(pane)
        Finally
            If pane.LoadCancellation Is source Then
                pane.LoadCancellation = Nothing
                pane.PendingHistoryIndex = -1
                If pane.ContentsIncomplete Then EndAbandonedIncompleteLoad(pane)
            End If
            source.Dispose()
        End Try
    End Sub

    ''' <summary>
    ''' 読み込んだ場所をペイン pane に出す（<see cref="LoadFolder"/> の続き。pane は読み込みを始めたペイン。ウィンドウに 1 つの表示は、アクティブなペインの
    ''' ときだけ書く。04 §3。M4-172）。partialList なら contents は読んでいる途中のもので、読み終えてからする処理（<see cref="FinishShownFolder"/>）は
    ''' <see cref="CompleteProgressiveLoad"/> がする（M4-385）。
    ''' </summary>
    Private Sub ShowLoadedFolder(pane As ExplorerPane, request As FolderLoad, location As LoadedLocation, contents As FolderContents, column As SortColumn,
                                 descending As Boolean, resultsAtStart As Boolean, resultsGenerationAtStart As Integer, watch As Stopwatch,
                                 Optional partialList As Boolean = False)
        ' 読み込み中の一覧から移るときは、選ぶはずで読めていなかった項目を、離れた項目とする（M4-385）
        Dim leavingName As String = If(pane.FocusedEntryName(), pane.SelectWhenLoaded)
        Dim samePath As Boolean = String.Equals(request.Path, pane.Contents.Path, StringComparison.OrdinalIgnoreCase)
        ' タブの表示を出し終えていたか（出し直している途中〔一覧は空〕に移ったなら、離れる表示はない。M4-184）
        Dim wasShown As Boolean = pane.TabShown
        ' 移り方の種類と今の状態から、することを決める（履歴・選ぶ項目・検索結果を残すか。Core の FolderShowPlan。M4-352）
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(New FolderShowInput With {
            .Refresh = request.Refresh, .TabSwitch = request.TabSwitch, .WasShown = wasShown, .ResultsAtStart = resultsAtStart,
            .ResultsGenerationChanged = resultsGenerationAtStart <> pane.ResultsGeneration, .IsShowingResults = pane.IsShowingResults,
            .SamePath = samePath, .HasRestoreView = request.RestoreView IsNot Nothing, .IsDriveList = DriveListLocation.IsPath(request.Path)})
        ' 上のフォルダ（祖先）へ移るなら、来た道のフォルダの名前（パンくず・アドレスバー・サイドバーなどで移ったときに選ぶ。標準エクスプローラと同じ。
        ' 02 §5.1。M4-59）。フォルダの一覧から移ったときだけ使う（タブの切り替えと、切り替えたタブの表示を出す前は、表示していたのが別のタブの
        ' フォルダなので使わない。検索結果・候補から開いたのは、来た道を戻ったのではないので使わない）。ドライブの一覧へ移るなら、前の場所のあるドライブ・
        ' 共有の行（02 §5.7。M4-272）
        Dim cameFrom As String = Nothing
        If plan.UseCameFrom Then
            cameFrom = If(DriveListLocation.IsPath(request.Path), DriveListLocation.RowToward(pane.Contents.Path, DriveSpaceRoots()),
                          FolderPath.GetChildToward(request.Path, pane.Contents.Path))
        End If
        ' 検索結果を出している間に終わった読み込みのうち、検索の前に始めたもの（起動時の最初のフォルダなど）と読み直しは、
        ' 一覧を検索結果のまま、表示中のフォルダだけを替える（利用者の入力の後に、裏の読み込みで検索結果を消さない。M1-85）
        Dim keepResults As Boolean = plan.KeepResults
        Dim view As ListViewState = If(plan.CaptureListViewState, pane.CaptureListViewState(), Nothing)
        ' 検索結果・候補から移るなら、その表示を履歴に残す（「戻る」で出し直す。02 §3.8、M1-89）
        Dim leavingView As SearchView = If(plan.CaptureLeavingView, CaptureSearchView(pane), Nothing)
        ' zip の中の場所は、一覧と一緒に替える（ほかの zip・ふだんのフォルダから入ったかで、利用を数えるかと一覧に出さない項目の知らせを決める。M4-106。
        ' 出し直している途中の zip の中らしい場所は、名前で決めただけなので、そこから入ったとはしない。M4-184）
        Dim previousZip As String = If(pane.Archive Is Nothing OrElse Not wasShown, Nothing, pane.Archive.ZipPath)
        ' zip の中の名前の索引が、このペインの前の目録から作ったものなら手放す（ほかのペインの zip の索引は残す。M4-186）
        If pane.ArchiveCatalog IsNot Nothing AndAlso pane.ArchiveCatalog IsNot location.Catalog Then ReleaseZipSearchIndexOf(pane.ArchiveCatalog)
        pane.Archive = location.Archive
        pane.ArchiveCatalog = location.Catalog
        Dim enteredZip As Boolean = pane.Archive IsNot Nothing AndAlso Not String.Equals(previousZip, pane.Archive.ZipPath, StringComparison.OrdinalIgnoreCase)
        ' 移ったら（読み直しでなければ）出し終えたとする（見出しの「（読み込み中）」は、出すときに消す。M4-184）
        If plan.MarksTabShown Then pane.TabShown = True
        ShowContents(pane, contents, updateList:=plan.UpdateList, keepMessage:=plan.KeepMessage)
        If Not samePath Then pane.FolderShownVersion += 1
        ' 読み込めたので、見出しの「開けません」の印と、その知らせを消す（M4-172）
        pane.ErrorNotice = Nothing
        If pane.HeaderNote IsNot Nothing Then
            pane.HeaderNote = Nothing
            UpdateTabTitle(pane)
        End If
        If partialList Then
            ' 読み込み中の印（ペインの見出し。このペインへのペイン間のコピー・移動も止まる）
            pane.ContentsIncomplete = True
            pane.HeaderNote = LoadingNote
            UpdateTabTitle(pane)
            ShowLoadingProgress(pane)
        End If
        ' ドライブの一覧（印の場所）は、フォルダとして扱わない（右クリックメニューの空打ち・利用の記録・索引の補正・変更の監視をしない。02 §5.7。M4-270）
        Dim driveList As Boolean = DriveListLocation.IsPath(request.Path)
        Select Case plan.History
            Case FolderHistoryUpdate.FromShown
                UpdateHistory(pane, request.Path, request.HistoryIndex, leavingName, leavingView, keepResults)
            Case FolderHistoryUpdate.FromUnshown
                ' タブを切り替えて、そのタブの表示を出す前に移った（一覧は前のタブのもの）。今の項目はそのままにして移る
                ' （履歴が空なら、最初のフォルダを読み直した場合。新しい移動として足す。B-EX-02）
                Dim paneHistory As NavigationHistory(Of HistoryEntry) = PaneTabOf(pane).History
                UpdateHistory(pane, request.Path, request.HistoryIndex, If(paneHistory.Index >= 0, paneHistory.Current.FocusedName, Nothing), Nothing, keepResults:=True)
        End Select
        ' 作り直すのを待っていた検索結果・候補の表示は、ほかの所へ移ったら捨てる（M4-172 のレビュー）
        If plan.ClearsPendingSearchView Then pane.PendingSearchView = Nothing
        ' 利用として数える（移った操作の種類による。02 §4.3、M1-91。タブの切り替えは数えない）
        If plan.CountsUsage Then NoteNavigation(pane, request.Path, request.Usage, enteredZip)
        If plan.FollowUp = FolderFollowUp.KeepResultsList Then
            ' 一覧は検索結果のまま。範囲が「このフォルダ以下」の検索結果なら、下のフォルダが替わったので検索し直す（07 §1 #83）
            If Not samePath AndAlso Not pane.ShowingCandidates AndAlso pane.ShownQuery IsNot Nothing AndAlso QueryScope(pane.ShownQuery) <> SearchScope.All Then
                ' 検索バーはアクティブなペインのもの。アクティブでないペインは、アクティブにしたときに検索し直す（M4-172）
                If pane Is ActivePane Then RunSearch(pane) Else PaneTabOf(pane).SearchAgain = True
            End If
        ElseIf plan.FollowUp = FolderFollowUp.RestoreSearchView Then
            ' 履歴の検索結果・候補の表示へ戻った。そのときの行をそのまま出し直す
            RestoreSearchView(pane, request.RestoreView)
        ElseIf plan.FollowUp = FolderFollowUp.RestoreListState Then
            pane.RestoreListViewState(view)
            ' 名前を変えた・作った項目を選ぶ（M3-16・M3-17）
            ApplyReloadSelection(pane, request.Path)
        Else
            ' 選ぶ項目を渡されなければ、同じフォルダを開き直したときはフォーカスのあった項目を、上のフォルダへ移ったときは来た道のフォルダを選んで、
            ' 見える位置へ動かす（上へ・戻るは、呼び出し元が名前を渡す）
            ' 選ぶ項目がなければ、先頭の行を見える位置にする（前のフォルダのスクロール位置を残さない。B-EX-04）
            Dim selectName As String = If(request.SelectName, If(plan.SelectsLeavingName, leavingName, cameFrom))
            If Not pane.SelectEntry(selectName) AndAlso pane.RowCount > 0 Then
                pane.List.EnsureVisible(0)
                ' まだ読めていないかもしれないので、出たときに選ぶ
                If partialList Then pane.SelectWhenLoaded = selectName
            End If
        End If
        UpdateNavigationButtons(pane)
        ' サイドバーのツリーを、表示したフォルダまで開く（設定で ON のとき。検索結果・候補・zip の中では開かない。アクティブなペインだけ。02 §4.1。M4-161a）
        If plan.MayRevealInSidebar AndAlso pane.Archive Is Nothing AndAlso Not pane.IsShowingResults AndAlso pane Is ActivePane Then RevealInSidebarTree(request.Path)
        If driveList Then
            ' ドライブの一覧は見張らない（前のフォルダの監視をやめる）
            StopWatching(pane)
        Else
            ' zip の中なら、zip ファイルを見張る（zip のあるフォルダを監視する。02 §5.6）
            Dim watchTarget As String = If(pane.Archive Is Nothing, request.Path, pane.Archive.ZipPath)
            If Not String.Equals(watchTarget, pane.WatchedPath, StringComparison.OrdinalIgnoreCase) OrElse (pane.Archive IsNot Nothing) <> pane.WatchedIsZip Then
                StartWatching(pane, watchTarget, isZip:=pane.Archive IsNot Nothing)
            End If
        End If
        If pane.PendingNotice IsNot Nothing Then
            ShowPendingNotice(pane)
        ElseIf enteredZip AndAlso Not keepResults AndAlso pane.ArchiveCatalog IsNot Nothing AndAlso pane.ArchiveCatalog.UnlistedCount > 0 AndAlso pane Is ActivePane Then
            ' 一覧に出さない項目があれば、zip に入ったときに知らせる（02 §5.6）
            MessageLabel.PlainText = String.Format("{0:N0} 個の項目は一覧に出していません（名前が Windows で使えない・重なっている）", pane.ArchiveCatalog.UnlistedCount)
        End If
        ' 並べ替えている間に列見出しがクリックされていたら、その順に並べ直す（ドライブの一覧は、行を作るときに並べている）
        If Not driveList AndAlso (column <> pane.SortBy OrElse descending <> pane.SortDescending) Then ResortCurrent(pane)
        If request.FirstShown IsNot Nothing Then request.FirstShown.Invoke()
        If Not partialList Then FinishShownFolder(pane, request, contents, watch)
    End Sub

    ''' <summary>pane の、出し終えたときの知らせを出す（アクティブでないペインの知らせは、アクティブにしたときに出す。M4-172）。</summary>
    Private Sub ShowPendingNotice(pane As ExplorerPane)
        If pane.PendingNotice Is Nothing OrElse pane IsNot ActivePane Then Return
        MessageLabel.PlainText = pane.PendingNotice
        pane.PendingNotice = Nothing
    End Sub

    ''' <summary>
    ''' フォルダの全部を一覧に出し終えたときの、最後の処理（<see cref="ShowLoadedFolder"/> と、途中まで出していたときの
    ''' <see cref="CompleteProgressiveLoad"/>）。logNote は記録に添える。
    ''' </summary>
    Private Sub FinishShownFolder(pane As ExplorerPane, request As FolderLoad, contents As FolderContents, watch As Stopwatch, Optional logNote As String = "")
        ' zip の中とドライブの一覧は、フォルダではない
        If pane.Archive Is Nothing AndAlso Not DriveListLocation.IsPath(request.Path) Then
            ' 最初の右クリックを速くするため、起動後に 1 回だけ、右クリックメニューを裏で作っておく（M3-24。zip の中には OS 標準のメニューを出さない）
            WarmUpContextMenu(contents)
            ' 表示したフォルダの直下を、索引にも反映する（閲覧時補正。02 §2.5、M1-59。サービスが裏で列挙し直して当てるので、待たない。zip の中は索引の外）
            Dim service As IndexService = AppServices.Index
            If service IsNot Nothing Then
                ' 結果は待たない（補正は例外を投げず、失敗はサービスが記録する）
                Dim ignored As Task = service.CorrectFolderAsync(request.Path)
            End If
        End If
        ' 01 §7.1 の「フォルダ表示」の測り方（移動の操作 → 一覧に全項目が並ぶ）に合わせて、描き終えるまでを測る
        pane.List.Update()
        AppServices.Log.Write(LogLevel.Debug, String.Format("フォルダを表示した: {0}、{1:N0} 件、{2:F0} ms{3}", request.Path, contents.Entries.Count,
                                                            watch.Elapsed.TotalMilliseconds, logNote))
        If request.Loaded IsNot Nothing Then request.Loaded.Invoke()
    End Sub

    ' ---- 履歴（戻る・進む・上へ。03 §1.1。M1-16） ----

    ''' <summary>移動に成功したら、ペイン pane の履歴を進める（規則は Core の <see cref="PaneTab.RecordNavigation"/>）。</summary>
    Private Sub UpdateHistory(pane As ExplorerPane, path As String, historyIndex As Integer, leavingName As String, leavingView As SearchView, keepResults As Boolean)
        ' 挟んだ表示は、今の項目を移した後で数える（各タブの今の項目は数えないため）
        If PaneTabOf(pane).RecordNavigation(path, historyIndex, leavingName, leavingView, keepResults) Then TrimSearchViews()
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

    ''' <summary>
    ''' 上のフォルダへ（Alt+↑）。いたフォルダを選んだ状態にする。ドライブの直下と UNC の共有からは、ドライブの一覧へ移り、そのドライブ・共有の行を選ぶ
    ''' （標準エクスプローラの「PC」と同じ。02 §5.1・§5.7。M4-272）。ドライブの一覧より上には行かない。
    ''' </summary>
    Private Sub GoUp()
        ' タブを出し直している途中は、履歴の今の項目から数える（M4-184）
        Dim folder As String = PaneFolder(ActivePane)
        Dim parent As String = DriveListLocation.UpTarget(folder)
        If parent Is Nothing Then Return
        ' ドライブの一覧の行は、来た道の行として ShowLoadedFolder が選ぶ
        LoadFolder(ActivePane, New FolderLoad(parent) With {.SelectName = If(DriveListLocation.IsPath(parent), Nothing, FolderPath.GetName(folder))})
    End Sub

    Private Sub UpdateNavigationButtons(pane As ExplorerPane)
        ' ボタンはアクティブなペインのもの（M4-172）
        If pane IsNot ActivePane Then Return
        BackButton.Enabled = PaneTabOf(pane).History.CanGoBack
        ForwardButton.Enabled = PaneTabOf(pane).History.CanGoForward
        UpButton.Enabled = DriveListLocation.UpTarget(PaneFolder(pane)) IsNot Nothing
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

    ' ---- キーとウィンドウのメッセージ（03 §5） ----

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
        ' ツリーの削除のキー（Delete・Ctrl+D・Shift+Delete）の押し続け（キーのリピート）は捨てる。続けて消えて、兄弟・親のフォルダまで消えないように（B-EX-08）。
        ' リピートは、WM_KEYDOWN の lParam のビット 30（前に押されていた）で分かる
        If (msg.LParam.ToInt64() And &H40000000L) <> 0 AndAlso SidebarTree.Focused AndAlso
           (keyData = Keys.Delete OrElse keyData = (Keys.Control Or Keys.D) OrElse keyData = (Keys.Shift Or Keys.Delete)) Then Return True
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
            ' ドライブの一覧は、隠しファイルにかかわらない（02 §5.7。M4-276）
            If pane.IsShowingResults OrElse Not pane.TabShown OrElse pane.LoadCancellation IsNot Nothing OrElse String.IsNullOrEmpty(pane.Contents.Path) OrElse
               pane.IsShowingDrives Then Continue For
            LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = pane IsNot ActivePane})
        Next
        ' ツリーで開いているフォルダも、隠しフォルダの表示に合わせて読み直す（02 §4.1。M4-161）
        RefreshOpenSidebarFolders()
    End Sub

    ' ---- ステータスバーの選択と知らせ（03 §1 の (6)。M1-26） ----

    ''' <summary>選択の表示を更新する予約があるか（続けて届く選択の変化を、1 回の数え直しにまとめる。M1-26）。</summary>
    Private _selectionUpdatePending As Boolean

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
            SelectionLabel.PlainText = ""
            Return
        End If
        Dim count As Integer
        Dim total As Long
        Dim hasFile As Boolean = MeasureSelection(count, total)
        SelectionLabel.PlainText = If(count = 0, "", String.Format("{0:N0} 個の項目を選択", count) & If(hasFile, "  " & SizeText.FormatTotal(total), ""))
    End Sub

    ''' <summary>
    ''' 選んだ項目の数（欄の見出しの行は数えない）と、ファイルの大きさの合計（フォルダは数えない）。ファイルが 1 つでもあれば True。
    ''' </summary>
    Private Function MeasureSelection(ByRef count As Integer, ByRef total As Long) As Boolean
        count = 0
        total = 0
        Dim hasFile As Boolean = False
        For Each index As Integer In ActivePane.List.SelectedIndices
            If ActivePane.IsShowingDrives Then
                ' ドライブの一覧の行は、数だけを数える（大きさの合計は出さない。02 §5.7）
                If index < ActivePane.DriveRows.Count Then count += 1
                Continue For
            End If
            If ActivePane.IsShowingResults Then
                ' 欄の見出しの行（候補表示）は項目ではないので数えない
                If index >= ActivePane.ResultRows.Count OrElse ActivePane.ResultRows(index).Kind = Core.Search.SearchRowKind.Header Then Continue For
                count += 1
                If ActivePane.ResultRows(index).IsFolder Then Continue For
                total = SizeText.AddSaturating(total, ActivePane.ResultRows(index).Size)
            Else
                If ActivePane.Contents Is Nothing OrElse index >= ActivePane.Contents.Entries.Count Then Continue For
                count += 1
                If ActivePane.Contents.Entries(index).IsDirectory Then Continue For
                total = SizeText.AddSaturating(total, ActivePane.Contents.Entries(index).Size)
            End If
            hasFile = True
        Next
        Return hasFile
    End Function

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
        If Not pane.IsShowingResults Then ItemCountLabel.PlainText = String.Format("{0:N0} 個の項目", pane.RowCount)
        MessageLabel.PlainText = message
    End Sub

    ''' <summary>
    ''' pane のステータスバーの件数を書く（ステータスバーはアクティブなペインのもの。アクティブでないペインなら、ペインに残してアクティブにしたときに出す。
    ''' 02 §5.1。M4-172 のレビュー）。
    ''' </summary>
    Private Sub ShowCount(pane As ExplorerPane, text As String)
        If pane Is ActivePane Then ItemCountLabel.PlainText = text Else pane.CountText = text
    End Sub

    ''' <summary>
    ''' pane の知らせをステータスバーに出す（アクティブでないペインなら、ペインに残してアクティブにしたときに出す。02 §5.1。M4-172 のレビュー）。
    ''' </summary>
    Private Sub ShowPaneNotice(pane As ExplorerPane, text As String)
        If pane Is ActivePane Then MessageLabel.PlainText = text Else pane.PendingNotice = text
    End Sub

    ' ---- 一覧の表示（仮想リスト・行の高さ・アイコン・並べ替え・打って飛ぶ。M1-12〜） ----

    ''' <summary>サイドバー・一覧の行の間に足す高さ（96 DPI での値。行を少し空ける。03 §4。M4-34）。</summary>
    Private Const RowSpacing As Integer = 4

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
                pane.ApplyRowSpacing(LogicalToDeviceUnits(RowSpacing))
            End Sub))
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
            If Not keepMessage AndAlso active Then MessageLabel.PlainText = ""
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
        If pane.ContentsIncomplete Then ClearLoadingNotice()
        pane.ClearIncomplete()
        ' ドライブの一覧（印の場所）なら、行を作る（02 §5.7。M4-270。検索結果を出したままなら、検索結果をやめたときに作り直す）
        pane.DriveRows = If(DriveListLocation.IsPath(contents.Path), BuildDriveRows(pane), Nothing)
        ' 題はフォルダの名前（ドライブの直下・共有の根はパス）とアプリの名前・版（03 §4。M4-29）
        If active Then Text = Core.Startup.AppTitle.ForFolder(contents.Path, My.Application.Info.Version)
        UpdateTabTitle(pane)
        If updateList Then
            ' 列はフォルダの一覧かドライブの一覧（同じなら替えない）。行の数を替えてから並べ替えの矢印を付け直す
            ApplyListColumns(pane, If(pane.DriveRows IsNot Nothing, ListColumns.Drives, ListColumns.Folder))
            pane.List.VirtualListSize = pane.RowCount
            pane.List.Invalidate()
            pane.UpdateSortArrow()
            ShowCount(pane, String.Format("{0:N0} 個の項目", pane.RowCount))
        End If
        If Not active Then Return
        _breadcrumbSegments = Breadcrumb.Split(contents.Path)
        LayoutBreadcrumb(pane)
        ' 読み直しで選択を戻しても、同じ項目の大きさが変わっただけでは選択の知らせが来ないことがあるので、数え直す
        If updateList Then ScheduleSelectionUpdate()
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
        If pane.DriveRows IsNot Nothing Then
            ' ドライブの一覧の行（02 §5.7。M4-270）
            e.Item = If(e.ItemIndex < pane.DriveRows.Count, DriveListItem(pane.DriveRows(e.ItemIndex)), New ListViewItem(""))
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
        If _pendingRename IsNot Nothing Then name = If(PendingNameFor(JoinEntryPath(pane.Contents.Path, entry.Name)), entry.Name)
        ' アイコンは名前の列を描くときに描く（行の高さを決める空白の絵を指し、システムのイメージリストの番号は Tag に持つ。M4-34a）
        Dim item As New ListViewItem(name) With {.ImageIndex = 0, .Tag = If(key IsNot Nothing, keyInfo.Index, PerFileIconIndex(pane, entry, keyInfo))}
        item.SubItems.Add(If(entry.LastWriteTimeUtc = DateTime.MinValue, "", entry.LastWriteTimeUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")))
        item.SubItems.Add(keyInfo.TypeName)
        item.SubItems.Add(FolderContents.FormatSize(entry))
        ' 隠し・システムの項目は、標準エクスプローラと同じく薄く出す（表示するのは Ctrl+H で切り替えたときだけ。M1-21）
        If entry.IsHidden OrElse entry.IsSystem Then item.ForeColor = SystemColors.GrayText
        e.Item = item
    End Sub

    ' アイコン（M1-12）: 拡張子ごとのキャッシュと、ファイルごとに取ったもの
    Private ReadOnly _keyIcons As New Dictionary(Of String, ShellIconInfo)(StringComparer.Ordinal)
    Private ReadOnly _fileIcons As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _pendingFileIcons As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _fileIconLoader As PerFileIconLoader

    ''' <summary>
    ''' 項目の、拡張子ごとのアイコンと種類の名前。key は <see cref="IconKey.ForEntry"/> の結果で、Nothing（ファイルごとに違う種類）なら
    ''' 拡張子のものを返す（種類の名前は、ファイルごとに違う種類でも拡張子のものを出す）。
    ''' </summary>
    Private Function KeyInfoFor(entry As FileEntry, key As String) As ShellIconInfo
        Return IconForKey(If(key, IconKey.ExtensionOf(entry.Name).ToLowerInvariant()))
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
        Return PerFileIconIndex(pane, JoinEntryPath(pane.Contents.Path, entry.Name), keyInfo)
    End Function

    ''' <summary>フォルダと項目の名前をつなぐ（<see cref="IO.Path.Combine(String, String)"/> は、<c>"</c>・<c>&lt;</c>・<c>&gt;</c>・<c>|</c> を含む名前で例外を出すため。B-EX-12 (g)）。</summary>
    Private Shared Function JoinEntryPath(folder As String, name As String) As String
        If String.IsNullOrEmpty(folder) Then Return name
        Return If(folder.EndsWith("\", StringComparison.Ordinal), folder & name, folder & "\" & name)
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
        ' ドライブの一覧は、ドライブの一覧の並べ方で並べ直す（フォルダの一覧の並べ方は替えない。02 §5.7。M4-271）
        If ActivePane.IsShowingDrives Then
            ActivePane.SortDrivesByHeader(ActivePane.List.Columns(e.Column))
            RefreshDriveList(ActivePane)
            Return
        End If
        ActivePane.SortByHeader(ActivePane.List.Columns(e.Column))
        ResortCurrent(ActivePane)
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
        ' 検索結果の列での並べ替えは M1-85a、ドライブの一覧は行を作るときに並べる（ここはフォルダの一覧だけ）
        If pane.IsShowingResults OrElse pane.DriveRows IsNot Nothing Then Return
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
        If version <> pane.SortVersion OrElse contents IsNot pane.Contents OrElse pane.IsShowingResults OrElse pane.DriveRows IsNot Nothing Then Return
        pane.ShowResorted(contents, sorted)
    End Sub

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
        If pane.IsShowingDrives Then
            ' ドライブの一覧は、表示名で当てる（02 §5.7。M4-273）
            e.Index = TypeAhead.FindIndex(pane.DriveRows, Function(row) row.Name, e.Text, e.StartIndex)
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
        pane.ApplyRowSpacing(LogicalToDeviceUnits(RowSpacing))
        If pane.IsShowingResults Then
            UpdateResultSortArrow(pane)
        Else
            pane.UpdateSortArrow()
        End If
    End Sub

    ' ---- 閉じる ----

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
        If _sidebarTips IsNot Nothing Then _sidebarTips.Dispose()
    End Sub

End Class
