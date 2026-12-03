Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess

' エクスプローラウィンドウのサイドバーの「よく使う」の節（02 §4.3、03 §1 の (3)。M1-96）。利用の記録（app.db）から UI スレッドの外で読み、変わったら読み直す
' （ほかのウィンドウで使ったときも）。場所の有無の確かめとアイコンは、ピンと同じもの（ExplorerForm.Sidebar.vb）を使う。
Partial Public Class ExplorerForm

    ''' <summary>サイドバーの「よく使う」の節。</summary>
    Private _frequentNode As TreeNode

    ''' <summary>変わったら読み直すために見ている、よく使うの置き場所（ウィンドウを閉じたら外す）。</summary>
    Private _watchedUsage As UsageStore

    ''' <summary>よく使うを読み直した回数（読み直している間に、また変わったら、古い結果を出さない）。</summary>
    Private _frequentVersion As Integer

    ''' <summary>名前の編集の間に、よく使うの読み直しを頼まれた。</summary>
    Private _frequentReloadPending As Boolean

    ''' <summary>利用者が「よく使う」の節を閉じている（読み直しても開かない）。</summary>
    Private _frequentCollapsed As Boolean

    ''' <summary>よく使う・最近使ったの節を組み立てている間は True（そのときの開閉は、利用者の操作として覚えない）。</summary>
    Private _buildingUsageSections As Boolean

    ''' <summary>今出している、よく使うの並び（種類と場所。同じなら作り直さない。使うたびに読み直すので、ちらつかせない）。</summary>
    Private _shownFrequent As String

    ''' <summary>よく使うの場所の有無を最後に確かめ始めた時刻（並びが同じなら、間を空けて確かめ直す）。</summary>
    Private _frequentCheckedAt As DateTime = DateTime.MinValue

    ''' <summary>
    ''' 並びが変わらないとき、場所の有無を確かめ直すまでの間隔（使うたびに読み直すので、そのたびに止まった NAS を待たない。変わった並びは、すぐ確かめる）。
    ''' </summary>
    Private Shared ReadOnly UsageRecheckInterval As TimeSpan = TimeSpan.FromSeconds(30)

    ''' <summary>サイドバーに「よく使う」の節を足す（ピン留めの節の下）。</summary>
    Private Sub AddFrequentSection()
        _frequentNode = New TreeNode(FrequentHeader(AppServices.Settings.Explorer.FrequentKind)) With {.ImageIndex = 0, .SelectedImageIndex = 0}
        SidebarTree.Nodes.Insert(SidebarTree.Nodes.IndexOf(_pinsNode) + 1, _frequentNode)
    End Sub

    ''' <summary>app.db を開き終えたら、よく使うを出し、変わったら読み直す（usage が Nothing なら、読み込めなかった旨を出す）。</summary>
    Private Sub StartFrequent(usage As UsageStore)
        If usage Is Nothing Then
            ShowSectionMessage(_frequentNode, "読み込めませんでした（ログを確認してください）")
            Return
        End If
        _watchedUsage = usage
        AddHandler _watchedUsage.Changed, AddressOf Usage_Changed
        LoadFrequent()
    End Sub

    ''' <summary>よく使うの変更を見るのをやめる（ウィンドウを閉じたとき）。</summary>
    Private Sub StopFrequent()
        If _watchedUsage IsNot Nothing Then RemoveHandler _watchedUsage.Changed, AddressOf Usage_Changed
        _watchedUsage = Nothing
        ' 読み直し・確かめの途中の結果を捨てる
        _frequentVersion += 1
    End Sub

    ''' <summary>よく使うが変わった（使ったとき・外したとき。変えたスレッドから届く）。</summary>
    Private Sub Usage_Changed(sender As Object, e As EventArgs)
        PostToUi(AddressOf LoadFrequent)
    End Sub

    ''' <summary>
    ''' よく使うを UI スレッドの外で読み（設定の種類で絞り、ピン留め済みと「よく使うから外す」とした場所を除いて上位 15 件。02 §4.3）、節を作り直してから、
    ''' 場所の有無を確かめる。
    ''' </summary>
    Private Async Sub LoadFrequent()
        Dim usage As UsageStore = _watchedUsage
        If usage Is Nothing OrElse IsDisposed Then Return
        If _editingSidebar Then
            ' 名前を編集している間は作り直さない（編集を終えたら読み直す）
            _frequentReloadPending = True
            Return
        End If
        _frequentReloadPending = False
        _frequentVersion += 1
        Dim version As Integer = _frequentVersion
        Dim kind As UsageKind = AppServices.Settings.Explorer.FrequentKind
        Dim pins As PinStore = _watchedPins
        Dim entries As List(Of UsageEntry)
        Try
            entries = Await Task.Run(Function() QuickAccessCandidates.SelectFrequent(usage, kind, pins))
        Catch ex As Exception
            ' データベースを読めなかった（使用中など）。前の表示のまま
            AppServices.Log.Write(LogLevel.Warning, "よく使うを読めなかった", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _frequentVersion Then Return
        Dim rebuilt As Boolean = ShowFrequent(kind, entries)
        If Not rebuilt AndAlso DateTime.UtcNow - _frequentCheckedAt < UsageRecheckInterval Then Return
        _frequentCheckedAt = DateTime.UtcNow
        CheckSidebarLocations(entries.Select(Function(entry) entry.Path).ToList(), Function() version = _frequentVersion)
    End Sub

    ''' <summary>
    ''' 「よく使う」の節を作り直す（02 §4.3）。スコアの高い順に、名前（同じ名前が並ぶときは親のフォルダの名前を添える）で出し、ヒントにパスを出す。
    ''' 並びが前と同じなら作り直さない（False を返す）。選んでいた項目は選び直す（なくなっていたら、同じ位置の項目を選ぶ）。
    ''' </summary>
    Private Function ShowFrequent(kind As UsageKind, entries As List(Of UsageEntry)) As Boolean
        _frequentNode.Text = FrequentHeader(kind)
        Dim shown As String = kind.ToString() & vbLf & String.Join(vbLf, entries.Select(Function(entry) If(entry.IsFolder, "d", "f") & entry.Path))
        If shown = _shownFrequent Then Return False
        _shownFrequent = shown
        Dim selected As TreeNode = SidebarTree.SelectedNode
        Dim selectedIndex As Integer = If(selected IsNot Nothing AndAlso selected.Parent Is _frequentNode, selected.Index, -1)
        Dim selectedPath As String = If(selectedIndex >= 0, SidebarEntryPath(selected), Nothing)
        Dim names As Dictionary(Of String, Integer) = entries.GroupBy(Function(entry) LocationName(entry.Path), StringComparer.OrdinalIgnoreCase).
            ToDictionary(Function(group) group.Key, Function(group) group.Count(), StringComparer.OrdinalIgnoreCase)
        SidebarTree.BeginUpdate()
        _buildingUsageSections = True
        Try
            _frequentNode.Nodes.Clear()
            If entries.Count = 0 Then
                _frequentNode.Nodes.Add(New TreeNode(FrequentEmptyText(kind)) With {
                    .ForeColor = SystemColors.GrayText, .ImageIndex = 0, .SelectedImageIndex = 0,
                    .ToolTipText = "フォルダへ移ったり、ファイルを開いたりすると、よく使う場所がここに上がります"})
            End If
            Dim reselected As TreeNode = Nothing
            For Each entry As UsageEntry In entries
                Dim name As String = LocationName(entry.Path)
                Dim label As String = If(names(name) > 1, name & "（" & ParentName(entry.Path) & "）", name)
                Dim node As New TreeNode(label) With {.Tag = New SidebarEntry(entry.Path, entry.IsFolder, NavigationSource.Frequent, label)}
                Dim status As LocationStatus
                ApplyLocationStatus(node, If(_locationStatuses.TryGetValue(entry.Path, status), status, LocationStatus.Available))
                SetSidebarIcon(node, IconKeyOf(entry.Path, entry.IsFolder))
                _frequentNode.Nodes.Add(node)
                If selectedPath IsNot Nothing AndAlso String.Equals(entry.Path, selectedPath, StringComparison.OrdinalIgnoreCase) Then reselected = node
            Next
            If _frequentCollapsed Then _frequentNode.Collapse() Else _frequentNode.Expand()
            If reselected Is Nothing AndAlso selectedIndex >= 0 AndAlso _frequentNode.Nodes.Count > 0 Then
                ' 選んでいた項目が消えた（外した・ピン留めした）。同じ位置の項目を選ぶ（続けて外せるように）
                reselected = _frequentNode.Nodes(Math.Min(selectedIndex, _frequentNode.Nodes.Count - 1))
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

    ''' <summary>node が「よく使う」の項目か。</summary>
    Private Function IsFrequentNode(node As TreeNode) As Boolean
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        Return _watchedUsage IsNot Nothing AndAlso entry IsNot Nothing AndAlso entry.Source = NavigationSource.Frequent
    End Function

    ''' <summary>右クリックメニューの、よく使うの項目（種類の切替・外す）を出すか隠す（よく使うの節で開いたときだけ出す）。</summary>
    Private Sub ShowFrequentMenuItems(inFrequent As Boolean, node As TreeNode)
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

    Private Sub HideFrequentMenuItem_Click(sender As Object, e As EventArgs) Handles HideFrequentMenuItem.Click
        If SidebarTree.SelectedNode IsNot Nothing Then HideFrequent(SidebarTree.SelectedNode)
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
                MessageLabel.Text = "よく使うから外しました: " & entry.Path
            Else
                ' ほかのウィンドウで履歴を消していた。今の並びに戻す
                MessageLabel.Text = "よく使うに見つからないので、外しませんでした: " & entry.Path
                LoadFrequent()
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "よく使うから外せなかった: " & entry.Path, ex)
            If Not IsDisposed Then MessageLabel.Text = "よく使うから外せませんでした（" & ex.Message & "）"
        End Try
    End Sub

    ''' <summary>「よく使う」の節を開閉した（利用者の操作のときだけ覚え、読み直しても、その開閉を保つ。ウィンドウを閉じたら忘れる）。</summary>
    Private Sub SidebarTree_SectionExpandOrCollapse(sender As Object, e As TreeViewEventArgs) Handles SidebarTree.AfterExpand, SidebarTree.AfterCollapse
        If _buildingUsageSections OrElse e.Node IsNot _frequentNode Then Return
        _frequentCollapsed = Not e.Node.IsExpanded
    End Sub

End Class
