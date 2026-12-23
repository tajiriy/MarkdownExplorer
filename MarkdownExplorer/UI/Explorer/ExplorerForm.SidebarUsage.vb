Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Settings

' エクスプローラウィンドウのサイドバーの「よく使う」「最近使った」の節（02 §4.3・§4.4、03 §1 の (3)。M1-96・M1-96a）。利用の記録（app.db）から
' UI スレッドの外で読み、変わったら読み直す（ほかのウィンドウで使ったときも）。場所の有無の確かめとアイコンは、ピンと同じもの（ExplorerForm.Sidebar.vb）を使う。
' 節はウィンドウを開いたときは閉じておき、設定で出さない節はサイドバーから外す（02 §4.1。43 回目の要望。M4-278・M4-280）。
Partial Public Class ExplorerForm

    ''' <summary>サイドバーの「よく使う」の節。</summary>
    Private _frequentNode As TreeNode

    ''' <summary>サイドバーの「最近使った」の節。</summary>
    Private _recentNode As TreeNode

    ''' <summary>変わったら読み直すために見ている、よく使うの置き場所（ウィンドウを閉じたら外す）。</summary>
    Private _watchedUsage As UsageStore

    ''' <summary>変わったら読み直すために見ている、最近使ったの置き場所（ウィンドウを閉じたら外す）。</summary>
    Private _watchedRecent As RecentStore

    ''' <summary>よく使う・最近使ったを読み直した回数（読み直している間に、また変わったら、古い結果を出さない）。</summary>
    Private _frequentVersion As Integer
    Private _recentVersion As Integer
    Private _frequentCheckId As Integer
    ''' <summary>利用者が畳んだ「クイックアクセス」「ドライブ／ネットワーク」の節（読み直しで開き直さない）。</summary>
    Private _pinsCollapsed As Boolean
    Private _drivesCollapsed As Boolean
    Private _recentCheckId As Integer

    ''' <summary>名前の編集の間に、よく使う・最近使ったの読み直しを頼まれた。</summary>
    Private _frequentReloadPending As Boolean
    Private _recentReloadPending As Boolean

    ''' <summary>
    ''' 「よく使う」「最近使った」の節を閉じている（読み直しても開かない）。ウィンドウを開いたときは閉じておく（開閉は設定に覚えない。02 §4.1。
    ''' 07 §1 #462。M4-278）。
    ''' </summary>
    Private _frequentCollapsed As Boolean = True
    Private _recentCollapsed As Boolean = True

    ''' <summary>よく使う・最近使ったの節を組み立てている間は True（そのときの開閉は、利用者の操作として覚えない）。</summary>
    Private _buildingUsageSections As Boolean

    ''' <summary>今出している、よく使う・最近使ったの並び（同じなら作り直さない。使うたびに読み直すので、ちらつかせない）。</summary>
    Private _shownFrequent As String
    Private _shownRecent As String

    ''' <summary>よく使う・最近使ったの場所の有無を最後に確かめ始めた時刻（並びが同じなら、間を空けて確かめ直す）。</summary>
    Private _frequentCheckedAt As DateTime = DateTime.MinValue
    Private _recentCheckedAt As DateTime = DateTime.MinValue

    ''' <summary>
    ''' 並びが変わらないとき、場所の有無を確かめ直すまでの間隔（使うたびに読み直すので、そのたびに止まった NAS を待たない。変わった並びは、すぐ確かめる）。
    ''' </summary>
    Private Shared ReadOnly UsageRecheckInterval As TimeSpan = TimeSpan.FromSeconds(30)

    ''' <summary>よく使う・最近使ったが空のときのヒント。</summary>
    Private Const UsageEmptyTip As String = "フォルダへ移ったり、ファイルを開いたりすると、ここに上がります"

    ''' <summary>サイドバーに「よく使う」「最近使った」の節を足す（ピン留めの節の下。設定で出さない節は置かない。M4-280）。</summary>
    Private Sub AddUsageSections()
        _frequentNode = New TreeNode(FrequentHeader(AppServices.Settings.Explorer.FrequentKind)) With {.ImageIndex = 0, .SelectedImageIndex = 0}
        _recentNode = New TreeNode(RecentHeader(AppServices.Settings.Explorer.RecentKind)) With {.ImageIndex = 0, .SelectedImageIndex = 0}
        PlaceUsageSections()
        SetSectionIcon(_frequentNode, FrequentShellName)
        SetSectionIcon(_recentNode, RecentShellName())
    End Sub

    ''' <summary>
    ''' 「よく使う」「最近使った」の節を、設定（サイドバーに出すか。02 §4.1・§10。M4-280）に合わせて、ピン留めの節の下にこの順で置くか、サイドバーから外す。
    ''' 外した節のノードは捨てずに持ち（中身と開閉も残る）、読み込まない（<see cref="LoadFrequent"/>・<see cref="LoadRecent"/>。場所の有無も確かめない。
    ''' 07 §1 #463）。置き直した節は、呼び出し側が読み直す。
    ''' </summary>
    Private Sub PlaceUsageSections()
        Dim explorer As ExplorerSettings = AppServices.Settings.Explorer
        Dim index As Integer = SidebarTree.Nodes.IndexOf(_pinsNode) + 1
        If PlaceUsageSection(_frequentNode, explorer.ShowFrequentSection, index) Then index += 1
        PlaceUsageSection(_recentNode, explorer.ShowRecentSection, index)
        ' 外した節の、読み直し・確かめの途中の結果を捨てる
        If Not explorer.ShowFrequentSection Then _frequentVersion += 1
        If Not explorer.ShowRecentSection Then _recentVersion += 1
    End Sub

    ''' <summary>show なら section をサイドバーの index の位置に置き（置いてあればそのまま）、でなければ外す。置いてあれば True。</summary>
    Private Function PlaceUsageSection(section As TreeNode, show As Boolean, index As Integer) As Boolean
        If show Then
            If section.TreeView Is Nothing Then SidebarTree.Nodes.Insert(index, section)
            Return True
        End If
        If section.TreeView IsNot Nothing Then
            ' 外す項目のヒントを残さない（M4-225）
            _sidebarTips?.Hide()
            section.Remove()
        End If
        Return False
    End Function

    ''' <summary>section（よく使う・最近使ったの節）をサイドバーに置いているか（設定で出さない節は外している。M4-280）。</summary>
    Private Shared Function IsSectionPlaced(section As TreeNode) As Boolean
        Return section IsNot Nothing AndAlso section.TreeView IsNot Nothing
    End Function

    ''' <summary>
    ''' app.db を開き終えたら、よく使う・最近使ったを出し、変わったら読み直す（Nothing なら、読み込めなかった旨を出す）。
    ''' </summary>
    Private Sub StartUsageSections(usage As UsageStore, recent As RecentStore)
        If usage Is Nothing Then
            ShowSectionMessage(_frequentNode, "読み込めませんでした（ログを確認してください）")
        Else
            _watchedUsage = usage
            AddHandler _watchedUsage.Changed, AddressOf Usage_Changed
            LoadFrequent()
        End If
        If recent Is Nothing Then
            ShowSectionMessage(_recentNode, "読み込めませんでした（ログを確認してください）")
        Else
            _watchedRecent = recent
            AddHandler _watchedRecent.Changed, AddressOf Recent_Changed
            LoadRecent()
        End If
    End Sub

    ''' <summary>よく使う・最近使ったの変更を見るのをやめる（ウィンドウを閉じたとき）。</summary>
    Private Sub StopUsageSections()
        If _watchedUsage IsNot Nothing Then RemoveHandler _watchedUsage.Changed, AddressOf Usage_Changed
        If _watchedRecent IsNot Nothing Then RemoveHandler _watchedRecent.Changed, AddressOf Recent_Changed
        _watchedUsage = Nothing
        _watchedRecent = Nothing
        ' 読み直し・確かめの途中の結果を捨てる
        _frequentVersion += 1
        _recentVersion += 1
    End Sub

    ''' <summary>よく使うが変わった（使ったとき・外したとき。変えたスレッドから届く）。</summary>
    Private Sub Usage_Changed(sender As Object, e As EventArgs)
        PostToUi(AddressOf LoadFrequent)
    End Sub

    ''' <summary>最近使ったが変わった（使ったとき・消したとき。変えたスレッドから届く）。</summary>
    Private Sub Recent_Changed(sender As Object, e As EventArgs)
        PostToUi(AddressOf LoadRecent)
    End Sub

    ''' <summary>
    ''' よく使うを UI スレッドの外で読み（設定の種類で絞り、ピン留め済みと「よく使うから外す」とした場所を除いて、設定の件数〔既定 15 件〕。02 §4.3）、
    ''' 節を作り直してから、
    ''' 場所の有無を確かめる。
    ''' </summary>
    Private Async Sub LoadFrequent()
        Dim usage As UsageStore = _watchedUsage
        ' 設定で出さない節は読み込まない（置き直したときに読む。M4-280）
        If usage Is Nothing OrElse IsDisposed OrElse Not IsSectionPlaced(_frequentNode) Then Return
        If SidebarEditing() Then
            ' 名前を編集している間は作り直さない（編集を終えたら読み直す）
            _frequentReloadPending = True
            Return
        End If
        _frequentReloadPending = False
        _frequentVersion += 1
        Dim version As Integer = _frequentVersion
        Dim kind As UsageKind = AppServices.Settings.Explorer.FrequentKind
        Dim count As Integer = AppServices.Settings.QuickAccess.FrequentCount
        Dim pins As PinStore = _watchedPins
        Dim entries As List(Of UsageEntry)
        Try
            ' 起動している間は並びを保つ（新しく上位に入った場所は末尾。02 §4.3、M4-07）
            entries = Await Task.Run(Function() QuickAccessCandidates.SelectFrequent(usage, kind, pins, count, AppServices.QuickAccessOrders))
        Catch ex As Exception
            ' データベースを読めなかった（使用中など）。前の表示のまま
            AppServices.Log.Write(LogLevel.Warning, "よく使うを読めなかった", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _frequentVersion Then Return
        _frequentNode.Text = FrequentHeader(kind)
        Dim items As List(Of Tuple(Of String, Boolean, String)) = entries.Select(Function(entry) Tuple.Create(entry.Path, entry.IsFolder, entry.DisplayPath)).ToList()
        Dim rebuilt As Boolean = ShowUsageSection(_frequentNode, _shownFrequent, items, NavigationSource.Frequent, FrequentEmptyText(kind), _frequentCollapsed)
        If Not rebuilt AndAlso DateTime.UtcNow - _frequentCheckedAt < UsageRecheckInterval Then Return
        _frequentCheckedAt = DateTime.UtcNow
        ' 確かめの有効は、確かめを始めた回で決める（並びの変わらない読み直しで版が進んでも、始めた確かめの結果を捨てない。B-EX-11 (a)。M4-326）
        _frequentCheckId += 1
        Dim checkId As Integer = _frequentCheckId
        CheckSidebarLocations(items.Select(Function(item) item.Item1).ToList(), Function() checkId = _frequentCheckId)
    End Sub

    ''' <summary>
    ''' 最近使ったを UI スレッドの外で読み（設定の種類で絞り、使った順に、設定の件数〔既定 20 件〕。02 §4.4。よく使う・ピンに出した場所も除かない。
    ''' 07 §1 #90）、節を作り直してから、場所の有無を確かめる。
    ''' </summary>
    Private Async Sub LoadRecent()
        Dim recent As RecentStore = _watchedRecent
        If recent Is Nothing OrElse IsDisposed OrElse Not IsSectionPlaced(_recentNode) Then Return
        If SidebarEditing() Then
            _recentReloadPending = True
            Return
        End If
        _recentReloadPending = False
        _recentVersion += 1
        Dim version As Integer = _recentVersion
        Dim kind As UsageKind = AppServices.Settings.Explorer.RecentKind
        Dim count As Integer = AppServices.Settings.QuickAccess.RecentCount
        Dim entries As List(Of RecentEntry)
        Try
            ' 起動している間は並びを保つ（新しく使った場所は末尾。02 §4.4、M4-07）
            entries = Await Task.Run(Function() QuickAccessCandidates.SelectRecent(recent, kind, count, AppServices.QuickAccessOrders))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "最近使ったを読めなかった", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _recentVersion Then Return
        _recentNode.Text = RecentHeader(kind)
        Dim items As List(Of Tuple(Of String, Boolean, String)) = entries.Select(Function(entry) Tuple.Create(entry.Path, entry.IsFolder, entry.DisplayPath)).ToList()
        Dim rebuilt As Boolean = ShowUsageSection(_recentNode, _shownRecent, items, NavigationSource.Recent, RecentEmptyText(kind), _recentCollapsed)
        If Not rebuilt AndAlso DateTime.UtcNow - _recentCheckedAt < UsageRecheckInterval Then Return
        _recentCheckedAt = DateTime.UtcNow
        _recentCheckId += 1
        Dim checkId As Integer = _recentCheckId
        CheckSidebarLocations(items.Select(Function(item) item.Item1).ToList(), Function() checkId = _recentCheckId)
    End Sub

    ''' <summary>
    ''' 「よく使う」「最近使った」の節を作り直す（items は場所〔照合用の表記〕とフォルダか、表示用の表記）。名前（同じ名前が並ぶときは親のフォルダの名前を
    ''' 添える）で出し、ヒントにパスを出す（どちらも表示用の表記。07 §1 #315）。
    ''' 並びが前と同じなら作り直さない（False を返す。shown に今の並びを覚える）。選んでいた項目は選び直す（なくなっていたら、同じ位置の項目を選ぶ）。
    ''' </summary>
    Private Function ShowUsageSection(section As TreeNode, ByRef shown As String, items As List(Of Tuple(Of String, Boolean, String)), source As NavigationSource,
                                      emptyText As String, collapsed As Boolean) As Boolean
        ' 表示用の表記が替わったとき（ほかの表記で使った）も作り直す
        Dim key As String = emptyText & vbLf & String.Join(vbLf, items.Select(Function(item) If(item.Item2, "d", "f") & item.Item1 & vbTab & item.Item3))
        If key = shown Then Return False
        shown = key
        Dim selected As TreeNode = SidebarTree.SelectedNode
        Dim selectedIndex As Integer = If(selected IsNot Nothing AndAlso selected.Parent Is section, selected.Index, -1)
        Dim selectedPath As String = If(selectedIndex >= 0, SidebarEntryPath(selected), Nothing)
        Dim names As Dictionary(Of String, Integer) = items.GroupBy(Function(item) LocationName(item.Item3), StringComparer.OrdinalIgnoreCase).
            ToDictionary(Function(group) group.Key, Function(group) group.Count(), StringComparer.OrdinalIgnoreCase)
        ' 作り直す前にヒントを消す（出していた項目がなくなっても、ヒントは残るため。M4-225）
        _sidebarTips?.Hide()
        SidebarTree.BeginUpdate()
        _buildingUsageSections = True
        Try
            section.Nodes.Clear()
            If items.Count = 0 Then
                section.Nodes.Add(New TreeNode(emptyText) With {
                    .ForeColor = SystemColors.GrayText, .ImageIndex = 0, .SelectedImageIndex = 0, .ToolTipText = UsageEmptyTip})
            End If
            Dim reselected As TreeNode = Nothing
            For Each item As Tuple(Of String, Boolean, String) In items
                Dim name As String = LocationName(item.Item3)
                Dim label As String = If(names(name) > 1, name & "（" & ParentName(item.Item3) & "）", name)
                Dim node As New TreeNode(label) With {.Tag = New SidebarEntry(item.Item1, item.Item2, source, label, displayPath:=item.Item3)}
                Dim status As LocationStatus
                ApplyLocationStatus(node, If(_locationStatuses.TryGetValue(item.Item1, status), status, LocationStatus.Available))
                SetSidebarIcon(node, IconKeyOf(item.Item1, item.Item2))
                section.Nodes.Add(node)
                If selectedPath IsNot Nothing AndAlso String.Equals(item.Item1, selectedPath, StringComparison.OrdinalIgnoreCase) Then reselected = node
            Next
            If collapsed Then section.Collapse() Else section.Expand()
            If reselected Is Nothing AndAlso selectedIndex >= 0 AndAlso section.Nodes.Count > 0 Then
                ' 選んでいた項目が消えた（外した・消した・ピン留めした）。同じ位置の項目を選ぶ（続けて外せるように）
                reselected = section.Nodes(Math.Min(selectedIndex, section.Nodes.Count - 1))
            End If
            If reselected IsNot Nothing Then SidebarTree.SelectedNode = reselected
        Finally
            _buildingUsageSections = False
            SidebarTree.EndUpdate()
        End Try
        Return True
    End Function

    ''' <summary>サイドバーの項目の場所（ピン・よく使う・最近使ったでなければ Nothing）。</summary>
    Private Shared Function SidebarEntryPath(node As TreeNode) As String
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Return If(entry Is Nothing, Nothing, entry.Path)
    End Function

    ''' <summary>親のフォルダの名前（同じ名前の項目を見分けるため。親がなければパスのまま）。</summary>
    Private Shared Function ParentName(path As String) As String
        Dim parent As String = FolderPath.GetParent(path)
        Return If(String.IsNullOrEmpty(parent), path, LocationName(parent))
    End Function

    ''' <summary>「よく使う」の節の見出し（すべてでなければ、出している種類を添える）。</summary>
    Private Shared Function FrequentHeader(kind As UsageKind) As String
        Select Case kind
            Case UsageKind.Folders
                Return "よく使う（フォルダ）"
            Case UsageKind.Files
                Return "よく使う（ファイル）"
            Case Else
                Return "よく使う"
        End Select
    End Function

    ''' <summary>「よく使う」に出すものがないときの行。</summary>
    Private Shared Function FrequentEmptyText(kind As UsageKind) As String
        Select Case kind
            Case UsageKind.Folders
                Return "（よく使うフォルダはまだありません）"
            Case UsageKind.Files
                Return "（よく使うファイルはまだありません）"
            Case Else
                Return "（まだありません）"
        End Select
    End Function

    ''' <summary>「最近使った」の節の見出し（すべてでなければ、出している種類を添える。M4-60）。</summary>
    Private Shared Function RecentHeader(kind As UsageKind) As String
        Select Case kind
            Case UsageKind.Folders
                Return "最近使った（フォルダ）"
            Case UsageKind.Files
                Return "最近使った（ファイル）"
            Case Else
                Return "最近使った"
        End Select
    End Function

    ''' <summary>「最近使った」に出すものがないときの行。</summary>
    Private Shared Function RecentEmptyText(kind As UsageKind) As String
        Select Case kind
            Case UsageKind.Folders
                Return "（最近使ったフォルダはまだありません）"
            Case UsageKind.Files
                Return "（最近使ったファイルはまだありません）"
            Case Else
                Return "（まだありません）"
        End Select
    End Function

    ''' <summary>node が「よく使う」の項目か。</summary>
    Private Function IsFrequentNode(node As TreeNode) As Boolean
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Return _watchedUsage IsNot Nothing AndAlso entry IsNot Nothing AndAlso entry.Source = NavigationSource.Frequent
    End Function

    ''' <summary>node が「最近使った」の項目か。</summary>
    Private Function IsRecentNode(node As TreeNode) As Boolean
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Return _watchedRecent IsNot Nothing AndAlso entry IsNot Nothing AndAlso entry.Source = NavigationSource.Recent
    End Function

    ''' <summary>
    ''' 右クリックメニューの、よく使う・最近使ったの項目を出すか隠す。よく使うの節では種類の切替（と、項目なら外す）、最近使ったの節では種類の切替
    ''' （M4-60）と履歴の消去（と、項目なら 1 件の削除）を出す。
    ''' </summary>
    Private Sub ShowUsageMenuItems(inFrequent As Boolean, inRecent As Boolean, node As TreeNode)
        Dim kind As UsageKind = AppServices.Settings.Explorer.FrequentKind
        FrequentAllMenuItem.Visible = inFrequent
        FrequentFoldersMenuItem.Visible = inFrequent
        FrequentFilesMenuItem.Visible = inFrequent
        FrequentAllMenuItem.Checked = kind = UsageKind.All
        FrequentFoldersMenuItem.Checked = kind = UsageKind.Folders
        FrequentFilesMenuItem.Checked = kind = UsageKind.Files
        Dim canHide As Boolean = inFrequent AndAlso IsFrequentNode(node)
        FrequentMenuSeparator.Visible = canHide
        HideFrequentMenuItem.Visible = canHide
        Dim recentKind As UsageKind = AppServices.Settings.Explorer.RecentKind
        RecentAllMenuItem.Visible = inRecent
        RecentFoldersMenuItem.Visible = inRecent
        RecentFilesMenuItem.Visible = inRecent
        RecentMenuSeparator.Visible = inRecent
        RecentAllMenuItem.Checked = recentKind = UsageKind.All
        RecentFoldersMenuItem.Checked = recentKind = UsageKind.Folders
        RecentFilesMenuItem.Checked = recentKind = UsageKind.Files
        ' よく使う・最近使ったの項目は、ここからもピン留めできる（キーボードでも。02 §4.3、M1-98b）
        PinEntryMenuItem.Visible = _watchedPins IsNot Nothing AndAlso (canHide OrElse (inRecent AndAlso IsRecentNode(node)))
        RemoveRecentMenuItem.Visible = inRecent AndAlso IsRecentNode(node)
        ClearRecentMenuItem.Visible = inRecent
    End Sub

    ''' <summary>
    ''' 「よく使う」に出す種類を切り替える（02 §4.3 の「すべて／フォルダ／ファイル」）。設定に覚え（どのウィンドウでも共通。保存は設定の保存で行う）、
    ''' 開いているウィンドウの節をすべて出し直す。
    ''' </summary>
    Private Sub FrequentKindMenuItem_Click(sender As Object, e As EventArgs) Handles FrequentAllMenuItem.Click, FrequentFoldersMenuItem.Click, FrequentFilesMenuItem.Click
        Dim kind As UsageKind = If(sender Is FrequentFoldersMenuItem, UsageKind.Folders, If(sender Is FrequentFilesMenuItem, UsageKind.Files, UsageKind.All))
        If AppServices.Settings.Explorer.FrequentKind = kind Then Return
        AppServices.Settings.Explorer.FrequentKind = kind
        For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
            window.LoadFrequent()
        Next
    End Sub

    ''' <summary>
    ''' 「最近使った」に出す種類を切り替える（02 §4.4 の「すべて／フォルダ／ファイル」。M4-60）。よく使うと同じく設定に覚え、開いているウィンドウの節を
    ''' すべて出し直す。候補表示には効かない。
    ''' </summary>
    Private Sub RecentKindMenuItem_Click(sender As Object, e As EventArgs) Handles RecentAllMenuItem.Click, RecentFoldersMenuItem.Click, RecentFilesMenuItem.Click
        Dim kind As UsageKind = If(sender Is RecentFoldersMenuItem, UsageKind.Folders, If(sender Is RecentFilesMenuItem, UsageKind.Files, UsageKind.All))
        If AppServices.Settings.Explorer.RecentKind = kind Then Return
        AppServices.Settings.Explorer.RecentKind = kind
        For Each window As ExplorerForm In Application.OpenForms.OfType(Of ExplorerForm)().ToList()
            window.LoadRecent()
        Next
    End Sub

    ''' <summary>
    ''' クイックアクセスの設定（表示件数・半減期。02 §10）を適用した: よく使う・最近使ったの節と、出していれば候補表示を、新しい件数で出し直す（M3-36）。
    ''' 節をサイドバーに出すかも合わせる（外す・置き直す。M4-280）。
    ''' </summary>
    Friend Sub QuickAccessSettingsChanged()
        If IsDisposed Then Return
        PlaceUsageSections()
        LoadFrequent()
        LoadRecent()
        If ActivePane.ShowingCandidates AndAlso String.IsNullOrWhiteSpace(SearchBox.Text) Then ShowCandidates(ActivePane, SelectedResultPath(ActivePane))
    End Sub

    ''' <summary>
    ''' よく使う・最近使ったの項目をピン留めする（「未分類」の最後へ）。表示用の表記が今も同じ場所を指せば、その表記でピン留めする（新しいピンがその表記で
    ''' 出る。指さなければ照合用の表記で。07 §1 #315）。
    ''' </summary>
    Private Sub PinEntryMenuItem_Click(sender As Object, e As EventArgs) Handles PinEntryMenuItem.Click
        Dim pins As PinStore = _watchedPins
        ' メニューを開いた項目（開いている間に作り直しても、その行き先をピン留めする）
        Dim entry As SidebarEntry = _menuEntry
        If pins Is Nothing OrElse entry Is Nothing Then Return
        RunPinAction(
            Function(resolve)
                Dim items As New List(Of Tuple(Of String, Boolean)) From {Tuple.Create(UsagePolicy.ChooseOpenPath(entry.DisplayPath, entry.Path, resolve), entry.IsFolder)}
                Return PinActions.Add(pins, items, Nothing, resolve)
            End Function)
    End Sub

    Private Sub HideFrequentMenuItem_Click(sender As Object, e As EventArgs) Handles HideFrequentMenuItem.Click
        If SidebarTree.SelectedNode IsNot Nothing Then HideFrequent(SidebarTree.SelectedNode)
    End Sub

    Private Sub RemoveRecentMenuItem_Click(sender As Object, e As EventArgs) Handles RemoveRecentMenuItem.Click
        If SidebarTree.SelectedNode IsNot Nothing Then RemoveRecent(SidebarTree.SelectedNode)
    End Sub

    Private Sub ClearRecentMenuItem_Click(sender As Object, e As EventArgs) Handles ClearRecentMenuItem.Click
        ' メニューが閉じてから確かめる（メニューのクリックの処理の中で、確かめの画面を出したまま待たない）
        BeginInvoke(New MethodInvoker(AddressOf ClearRecent))
    End Sub

    ''' <summary>
    ''' よく使うから外す（02 §4.3。右クリック・Delete。確かめない）。以後、よく使う（サイドバー・候補）に出さない（検索の並びには、利用実績として数え続ける）。
    ''' app.db には UI スレッドの外で書き、節は変更の知らせで読み直す。
    ''' </summary>
    Private Async Sub HideFrequent(node As TreeNode)
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Dim usage As UsageStore = _watchedUsage
        If entry Is Nothing OrElse entry.Source <> NavigationSource.Frequent OrElse usage Is Nothing Then Return
        Try
            Dim hidden As Boolean = Await Task.Run(Function() usage.SetHidden(entry.Path, True))
            If IsDisposed Then Return
            If hidden Then
                MessageLabel.PlainText = "よく使うから外しました: " & entry.DisplayPath
            Else
                ' ほかのウィンドウで履歴を消していた。今の並びに戻す
                MessageLabel.PlainText = "よく使うに見つからないので、外しませんでした: " & entry.DisplayPath
                LoadFrequent()
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "よく使うから外せなかった: " & entry.Path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "よく使うから外せませんでした（" & ex.Message & "）"
        End Try
    End Sub

    ''' <summary>
    ''' 最近使ったから 1 件を消す（02 §4.4、07 §1 #57。右クリック・Delete。確かめない。よく使うの記録はそのまま）。節は変更の知らせで読み直す。
    ''' </summary>
    Private Async Sub RemoveRecent(node As TreeNode)
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Dim recent As RecentStore = _watchedRecent
        If entry Is Nothing OrElse entry.Source <> NavigationSource.Recent OrElse recent Is Nothing Then Return
        Try
            Dim removed As Boolean = Await Task.Run(Function() recent.Remove(entry.Path))
            If IsDisposed Then Return
            If removed Then
                MessageLabel.PlainText = "最近使ったから削除しました: " & entry.DisplayPath
            Else
                ' ほかのウィンドウで消していた。今の並びに戻す
                MessageLabel.PlainText = "最近使ったに見つからないので、削除しませんでした: " & entry.DisplayPath
                LoadRecent()
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "最近使ったから削除できなかった: " & entry.Path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "最近使ったから削除できませんでした（" & ex.Message & "）"
        End Try
    End Sub

    ''' <summary>
    ''' 最近使った履歴をすべて消す（02 §4.4 の「履歴を消去」。確かめてから。よく使う・ピンはそのまま）。節は変更の知らせで読み直す。
    ''' </summary>
    Private Async Sub ClearRecent()
        Dim recent As RecentStore = _watchedRecent
        If recent Is Nothing Then Return
        If MessageBox.Show(Me, "最近使った履歴をすべて消去しますか？" & vbCrLf & "（よく使う・ピン留めはそのままです）", "最近使った履歴の消去",
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
            Return
        End If
        Try
            Await Task.Run(Sub() recent.Clear())
            ' 起動中の並び（04 §11・07 §1 #256）も捨てる（設定の画面の消去と同じ。M4-24）
            AppServices.QuickAccessOrders.Reset()
            If Not IsDisposed Then MessageLabel.PlainText = "最近使った履歴を消去しました"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "最近使った履歴を消去できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "最近使った履歴を消去できませんでした（" & ex.Message & "）"
        End Try
    End Sub

    ''' <summary>
    ''' 「よく使う」「最近使った」の節を開閉した（利用者の操作のときだけ覚え、読み直しても、その開閉を保つ。ウィンドウを閉じたら忘れ、次のウィンドウは
    ''' 閉じて始める。M4-278）。
    ''' </summary>
    Private Sub SidebarTree_SectionExpandOrCollapse(sender As Object, e As TreeViewEventArgs) Handles SidebarTree.AfterExpand, SidebarTree.AfterCollapse
        If _buildingUsageSections Then Return
        If e.Node Is _frequentNode Then _frequentCollapsed = Not e.Node.IsExpanded
        If e.Node Is _recentNode Then _recentCollapsed = Not e.Node.IsExpanded
        ' クイックアクセス・ドライブ／ネットワークの節も、利用者が畳んだら読み直しで開き直さない（B-EX-11 (e)）
        If e.Node Is _pinsNode Then _pinsCollapsed = Not e.Node.IsExpanded
        If e.Node Is _drivesNode Then _drivesCollapsed = Not e.Node.IsExpanded
    End Sub

End Class
