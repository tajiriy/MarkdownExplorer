Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Tabs

' エクスプローラウィンドウのペインを並べる処理（02 §5.1、03 §1.5、04 §3。M4-173〜）: アクティブなペインの切り替え（M4-173）、並べ方・入れ替え・
' 起動と新しいウィンドウのペイン（M4-174）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ' ---- アクティブなペイン（M4-173） ----

    ''' <summary>
    ''' target をアクティブなペインにする（02 §5.1。04 §3）。名前を変えている間と、今のタブで見えていないペインには替えない。離れるペインで進んでいる
    ''' ウィンドウの検索の進みとアドレスの入力をやめ、検索の条件を離れるペインに残す（読み込みはやめない）。新しいペインの検索の条件を検索バーに戻し、
    ''' ウィンドウに 1 つの表示をそのペインの状態で書き直す（表示は読み直さない）。focusList なら、その一覧にフォーカスを置く。target がアクティブなペインに
    ''' なっていれば True。
    ''' </summary>
    Private Function ActivatePane(target As ExplorerPane, Optional focusList As Boolean = False) As Boolean
        If target Is Nothing OrElse IsDisposed Then Return False
        Dim position As Integer = PositionOf(target)
        If position < 0 OrElse position >= CurrentTab.Panes.Count Then Return False
        Dim leaving As ExplorerPane = ActivePane
        If target IsNot leaving Then
            ' 名前を変えている間は替えない（編集の結果を別の項目に当てないように。タブの操作と同じ。03 §5 の例外）。替えている途中に、フォーカスの移動
            ' （アドレスの入力をやめると一覧へ移す）から呼ばれても、重ねて替えない
            If IsRenaming() OrElse _switchingPane Then Return False
            Dim folder As String
            _switchingPane = True
            Try
                Using UsePane(leaving)
                    LeaveActivePane()
                End Using
                CurrentTab.ActiveIndex = position
                ' ほかのペインの処理の途中（入れ替えの中）なら、いちばん外の入れ替えを戻すときに、今のペインがアクティブなペインになる
                If _paneScopeDepth = 0 Then _pane = target
                Using UsePane(target)
                    folder = EnterActivePane()
                End Using
            Finally
                _switchingPane = False
            End Try
            UpdatePaneHeaders()
            ' 表示中のフォルダまでサイドバーのツリーを開く（設定で ON のとき。フォルダ表示のときだけ。02 §4.1）
            If folder IsNot Nothing Then
                RevealInSidebarTree(folder)
            Else
                CancelSidebarReveal()
            End If
        End If
        If focusList AndAlso Not target.List.Focused Then target.List.Focus()
        Return True
    End Function

    ''' <summary>アクティブなペインを替えている途中か（<see cref="ActivatePane"/> を重ねない）。</summary>
    Private _switchingPane As Boolean

    ''' <summary>アクティブなペイン（今のペイン）から離れる（<see cref="ActivatePane"/> の前半。今のペインはまだアクティブ）。</summary>
    Private Sub LeaveActivePane()
        Dim paneTab As PaneTab = CurrentPaneTab
        Dim query As String = SearchBox.Text
        ' 入力はあるが、その結果を出す前に離れた（入力の待ち・検索の途中・索引と本文索引の待ち・知らせだけの表示）なら、戻ったときに検索し直す（タブと同じ）
        Dim shown As Boolean = IsShowingResults AndAlso Not _pane.ShowingCandidates AndAlso String.Equals(_pane.ShownQuery, query, StringComparison.Ordinal) AndAlso
                               Not SearchDelayTimer.Enabled AndAlso Not _searchPending AndAlso Not _searchWaitingForIndex AndAlso Not _searchWaitingForFullText
        If Not String.IsNullOrWhiteSpace(query) AndAlso Not shown Then paneTab.SearchAgain = True
        paneTab.SavedSearch = New TabSearchState(query, _searchMode, SelectedScope, RegexButton.Checked, FullPathButton.Checked)
        ' ウィンドウの検索の進み（入力の待ち・検索・打ってすぐ Enter の待ち・索引と本文索引の待ち・作っている候補）とアドレスの入力をやめる（出している結果の
        ' 抜粋は続ける。フォルダの読み込みはやめない）
        SearchDelayTimer.Stop()
        If _searchRunner IsNot Nothing Then _searchRunner.Cancel()
        _fullTextRunner.Cancel()
        CancelZipSearch()
        _searchPending = False
        _searchWaitingForIndex = False
        _searchWaitingForFullText = False
        _openWhenReady = False
        _candidatesVersion += 1
        EndAddressEdit()
        CancelClickRename()
        ' 離れたペインで待っていた利用者の移動（アドレスの確かめ・ショートカットの先など）は、古い結果で移らない。3 秒の決まりの利用も数えない
        BumpNavigation(_pane)
        _pane.ActiveVersion += 1
        ' 候補表示のまま離れたら、フォルダ表示に戻す（ほかの所を操作した。02 §3.1 の表。フォーカスの移り先を見る SearchOrList_Leave は、もう新しいペインを
        ' 見るので、ここで戻す）
        If _pane.ShowingCandidates Then LeaveResults()
        ' ステータスバーの件数は、またアクティブにしたときに出す
        _pane.CountText = ItemCountLabel.Text
    End Sub

    ''' <summary>
    ''' 今のペイン（アクティブになった）の状態で、検索バーとウィンドウに 1 つの表示を書き直す（<see cref="ActivatePane"/> の後半）。結果を出す前に離れていた・
    ''' 検索し直しの印があれば、検索し直す。サイドバーのツリーを開くフォルダ（フォルダ表示でなければ Nothing）を返す。
    ''' </summary>
    Private Function EnterActivePane() As String
        Dim paneTab As PaneTab = CurrentPaneTab
        Dim saved As TabSearchState = If(paneTab.SavedSearch, NewTabSearch())
        paneTab.SavedSearch = Nothing
        ApplyTabSearch(saved)
        Dim path As String = _pane.Contents.Path
        Text = If(String.IsNullOrEmpty(path), Core.Startup.AppTitle.Format(Nothing, My.Application.Info.Version),
                  Core.Startup.AppTitle.ForFolder(path, My.Application.Info.Version))
        UpdateTabTitle()
        _breadcrumbSegments = Breadcrumb.Split(path)
        LayoutBreadcrumb()
        UpdateNavigationButtons()
        ItemCountLabel.Text = If(_pane.CountText, "")
        FolderWatchLabel.Text = If(_pane.WatchNotice, "")
        ' 知らせ: アクティブでない間に開けなかった知らせか、出し終えたときの知らせ（読み込んでいる途中なら、出し終えたときの知らせは出し終えたときに出す）
        Dim notice As String = _pane.ErrorNotice
        _pane.ErrorNotice = Nothing
        If notice Is Nothing AndAlso _pane.LoadCancellation Is Nothing Then
            notice = _pane.PendingNotice
            _pane.PendingNotice = Nothing
        End If
        MessageLabel.Text = If(notice, "")
        _showingSearchMessage = False
        ' 選択の数とプレビューは、このペインで選んでいる項目のもの
        ScheduleSelectionUpdate()
        ' 作り直すのを待っていた履歴の表示、検索し直しの印（02 §5.1。M4-172）
        Dim pendingView As SearchView = _pane.PendingSearchView
        _pane.PendingSearchView = Nothing
        If pendingView IsNot Nothing Then
            paneTab.SearchAgain = False
            RestoreSearchView(pendingView)
        ElseIf paneTab.SearchAgain Then
            paneTab.SearchAgain = False
            If Not String.IsNullOrWhiteSpace(SearchBox.Text) Then RunSearch()
        End If
        If IsShowingResults OrElse _pane.Archive IsNot Nothing OrElse String.IsNullOrEmpty(path) Then Return Nothing
        Return path
    End Function

    ''' <summary>
    ''' 始めたペイン pane が今のタブで見えていれば pane、見えていなければ（待っている間に並べ方を減らした・タブを替えた）アクティブなペイン（終えた後の表示の
    ''' 直しを、隠したペインに当てて読み直さない。M4-175 のレビュー）。
    ''' </summary>
    Private Function ShownPaneOr(pane As ExplorerPane) As ExplorerPane
        Return If(VisiblePanes.Contains(pane), pane, ActivePane)
    End Function

    ''' <summary>次（forward）・前のペインをアクティブにして、その一覧にフォーカスを置く（F6／Shift+F6。端では反対の端へ。ペインが 1 つなら何もしない。02 §5.1）。</summary>
    Private Sub ActivateAdjacentPane(forward As Boolean)
        Dim count As Integer = CurrentTab.Panes.Count
        If count < 2 OrElse IsRenaming() Then Return
        Dim index As Integer = TabStripLayout.NextIndex(count, CurrentTab.ActiveIndex, forward)
        If index >= 0 Then ActivatePane(_panes(index), focusList:=True)
    End Sub

    ''' <summary>ペインの見出しの色を、アクティブかどうかに合わせる（アクティブなものは強調の色の地に白い文字、ほかは淡い灰色の地。03 §1.5）。</summary>
    Private Sub UpdatePaneHeaders()
        Dim active As ExplorerPane = ActivePane
        For Each pane As ExplorerPane In _panes
            Dim isActive As Boolean = pane Is active
            pane.Header.BackColor = If(isActive, SystemColors.Highlight, SystemColors.Control)
            pane.Header.ForeColor = If(isActive, SystemColors.HighlightText, SystemColors.ControlText)
        Next
    End Sub

    ''' <summary>
    ''' ペインの見出しを押した。そのペインをアクティブにする。フォーカスがほかのペインの一覧にあれば、このペインの一覧へ移す（キーが、アクティブでない一覧に
    ''' 効かないように）。検索ボックスなど、ペインの外にあれば移さない（03 §1.5）。
    ''' </summary>
    Private Sub PaneHeader_MouseDown(sender As Object, e As MouseEventArgs) Handles PaneHeader1.MouseDown, PaneHeader2.MouseDown, PaneHeader3.MouseDown
        Dim pane As ExplorerPane = _panes.FirstOrDefault(Function(candidate) candidate.Header Is sender)
        If pane Is Nothing Then Return
        ActivatePane(pane, focusList:=_panes.Any(Function(other) other IsNot pane AndAlso other.Host.ContainsFocus))
    End Sub

    ' ---- 並べ方・入れ替え（M4-174） ----

    ''' <summary>分割に当てている並べ方（タブを切り替えたとき、同じなら分割の位置を保つ）。</summary>
    Private _shownLayout As PaneLayout = PaneLayout.One

    ''' <summary>
    ''' 並べ方 layout を分割に当てる（ペインの数・向き・見出し。03 §1.5）。equalize か、並べ方が替わったなら、ペインの大きさを等分にする。見えなくなった
    ''' ペインの処理（読み込み・並べ替え・監視・抜粋）をやめる。
    ''' </summary>
    Private Sub ApplyPaneLayout(layout As PaneLayout, equalize As Boolean)
        Dim count As Integer = PaneLayouts.PaneCount(layout)
        Dim orientation As Orientation = If(PaneLayouts.IsStacked(layout), Orientation.Horizontal, Orientation.Vertical)
        Dim changed As Boolean = layout <> _shownLayout
        ' 隠すペインにフォーカスがあれば、先にアクティブなペインの一覧へ移す（隠したコントロールのフォーカスは、ほかの一覧へ移ってしまうため）
        If _panes.Skip(count).Any(Function(pane) pane.Host.ContainsFocus) AndAlso PositionOf(ActivePane) < count Then ActivePane.List.Focus()
        _switchingPane = True
        Try
            PaneSplit.Panel2Collapsed = count < 2
            PaneSplit2.Panel2Collapsed = count < 3
            If count >= 2 Then PaneSplit.Orientation = orientation
            If count >= 3 Then PaneSplit2.Orientation = orientation
        Finally
            _switchingPane = False
        End Try
        For Each pane As ExplorerPane In _panes
            pane.Header.Visible = count >= 2
        Next
        If equalize OrElse changed Then EqualizePaneSplits(count)
        _shownLayout = layout
        For i As Integer = count To _panes.Length - 1
            HidePane(_panes(i))
        Next
    End Sub

    ''' <summary>並べたペインの大きさを等分にする（分割が小さすぎる〔最小化しているなど〕ときは、そのまま）。</summary>
    Private Sub EqualizePaneSplits(count As Integer)
        If count < 2 Then Return
        SetSplitterDistance(PaneSplit, (SplitLength(PaneSplit) - PaneSplit.SplitterWidth * (count - 1)) \ count)
        If count >= 3 Then SetSplitterDistance(PaneSplit2, (SplitLength(PaneSplit2) - PaneSplit2.SplitterWidth) \ 2)
    End Sub

    ''' <summary>
    ''' 見えなくなったペインの処理をやめる（読み込み・並べ替え・監視・抜粋・知らせ。後ろのタブ・閉じたペインには監視を張らない。02 §5.1。04 §3）。一覧は空に
    ''' して、また出すときに前の表示が見えないようにする（出すときは読み直す）。検索結果・候補の行も手放す（並べ方を減らしたペインに大きな結果を持ち続け
    ''' ない。タブの表示は履歴に残してあり、出すときにそこから作り直す。M4-176）。
    ''' </summary>
    Private Sub HidePane(pane As ExplorerPane)
        BumpNavigation(pane)
        If pane.LoadCancellation IsNot Nothing Then pane.LoadCancellation.Cancel()
        pane.PendingHistoryIndex = -1
        pane.SortVersion += 1
        pane.RefreshPending = False
        pane.SnippetWanted.Clear()
        pane.PendingNotice = Nothing
        pane.ErrorNotice = Nothing
        pane.HeaderNote = Nothing
        pane.PendingSearchView = Nothing
        pane.SelectAfterReload = Nothing
        pane.TabShown = False
        If pane.List.VirtualListSize > 0 Then
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
        End If
        ' 行の数を 0 にしてから行を手放す（仮想リストに、範囲の外を引かせない）
        If pane.ResultRows IsNot Nothing Then
            pane.ResultRows = Nothing
            pane.ResultSortBy = Core.Search.SearchSortColumn.Relevance
            pane.ResultSortDescending = False
            pane.ShowingCandidates = False
            pane.ShownQuery = Nothing
            pane.ShownSearch = Nothing
            pane.ShownWithoutQuickAccess = False
            pane.ShownFullTextQuery = Nothing
            pane.FullTextProgressRow = Nothing
        End If
        Using UsePane(pane)
            ApplyListColumns(ListColumns.Folder)
            StopWatching()
        End Using
    End Sub

    ''' <summary>ペインのメニューを開く。今のタブの並べ方に印を付け、名前を変えている間は淡くする（入れ替えはペインが 1 つのときも淡く。03 §1.1）。</summary>
    Private Sub PaneLayoutButton_DropDownOpening(sender As Object, e As EventArgs) Handles PaneLayoutButton.DropDownOpening
        Dim renaming As Boolean = IsRenaming()
        For Each item As ToolStripMenuItem In {PaneOneItem, PaneTwoSideItem, PaneTwoStackItem, PaneThreeSideItem, PaneThreeStackItem}
            item.Checked = LayoutOfItem(item) = CurrentTab.Layout
            item.Enabled = Not renaming
        Next
        SwapPanesItem.Enabled = Not renaming AndAlso CurrentTab.Panes.Count >= 2
    End Sub

    ''' <summary>ペインのメニューの項目の並べ方。</summary>
    Private Function LayoutOfItem(item As ToolStripItem) As PaneLayout
        If item Is PaneTwoSideItem Then Return PaneLayout.TwoSideBySide
        If item Is PaneTwoStackItem Then Return PaneLayout.TwoStacked
        If item Is PaneThreeSideItem Then Return PaneLayout.ThreeSideBySide
        If item Is PaneThreeStackItem Then Return PaneLayout.ThreeStacked
        Return PaneLayout.One
    End Function

    Private Sub PaneLayoutItem_Click(sender As Object, e As EventArgs) Handles PaneOneItem.Click, PaneTwoSideItem.Click, PaneTwoStackItem.Click, PaneThreeSideItem.Click, PaneThreeStackItem.Click
        ChangePaneLayout(LayoutOfItem(DirectCast(sender, ToolStripItem)))
    End Sub

    Private Sub SwapPanesItem_Click(sender As Object, e As EventArgs) Handles SwapPanesItem.Click
        SwapPanes()
    End Sub

    ''' <summary>
    ''' 今のタブの並べ方を layout にする（02 §5.1）。最後に選んだ並べ方として設定に覚える。増やしたペインには、アクティブなペインの表示中のフォルダ（検索結果・
    ''' 候補表示なら下のフォルダ）を出す（履歴はそのフォルダだけ、検索の条件は新しいタブと同じ）。減らすと後ろのペインから閉じ（表示と履歴は捨てる）、
    ''' アクティブなペインを閉じたら、残った最後のペインをアクティブにする。大きさは等分に戻す。
    ''' </summary>
    Private Sub ChangePaneLayout(layout As PaneLayout)
        If IsRenaming() Then Return
        Dim tab As ExplorerTab = CurrentTab
        Dim oldCount As Integer = tab.Panes.Count
        Dim newCount As Integer = PaneLayouts.PaneCount(layout)
        ' 増やすペインに出すフォルダ（最初のフォルダを読み終える前など、まだなければ増やさない。新しいタブと同じ）
        Dim folder As String = TabFolder()
        If newCount > oldCount AndAlso String.IsNullOrEmpty(folder) Then Return
        If newCount < oldCount Then
            Dim active As Integer = PaneLayouts.ActiveAfterResize(tab.ActiveIndex, newCount)
            If active <> tab.ActiveIndex AndAlso Not ActivatePane(_panes(active), focusList:=ActivePane.Host.ContainsFocus) Then Return
            tab.Panes.RemoveRange(newCount, oldCount - newCount)
        End If
        AppServices.Settings.Explorer.PaneLayout = layout
        tab.Layout = layout
        ApplyPaneLayout(layout, equalize:=True)
        For i As Integer = oldCount To newCount - 1
            Dim paneTab As New PaneTab()
            paneTab.History.Visit(New HistoryEntry(folder, Nothing))
            paneTab.SavedSearch = NewTabSearch()
            tab.Panes.Add(paneTab)
            Using UsePane(_panes(i))
                ShowInactivePaneOfTab(tab, paneTab)
            End Using
        Next
        UpdatePaneHeaders()
        RenumberPaneHeaders()
    End Sub

    ''' <summary>
    ''' アクティブなペインと次のペイン（最後のペインなら最初のペイン）の位置を入れ替える（表示・履歴・検索の条件・列の幅と並べ方ごと。アクティブなペインは
    ''' 移った先でもアクティブのまま。02 §5.1）。入れ物のパネルの親を入れ替え、ペインと今のタブのペインの状態の並びを入れ替える。
    ''' </summary>
    Private Sub SwapPanes()
        If IsRenaming() Then Return
        Dim tab As ExplorerTab = CurrentTab
        Dim a As Integer = tab.ActiveIndex
        Dim b As Integer = PaneLayouts.SwapPartner(tab.Panes.Count, a)
        If b < 0 Then Return
        Dim moving As ExplorerPane = _panes(a)
        Dim other As ExplorerPane = _panes(b)
        Dim slotA As Control = moving.Host.Parent
        Dim slotB As Control = other.Host.Parent
        Dim hadFocus As Boolean = moving.Host.ContainsFocus
        ' 入れ物を外すと、フォーカスがほかの一覧へ移ることがある。その間はアクティブなペインを替えない
        _switchingPane = True
        Try
            slotA.SuspendLayout()
            slotB.SuspendLayout()
            slotA.Controls.Remove(moving.Host)
            slotB.Controls.Remove(other.Host)
            slotA.Controls.Add(other.Host)
            slotB.Controls.Add(moving.Host)
            slotA.ResumeLayout(True)
            slotB.ResumeLayout(True)
            _panes(a) = other
            _panes(b) = moving
            Dim state As PaneTab = tab.Panes(a)
            tab.Panes(a) = tab.Panes(b)
            tab.Panes(b) = state
            tab.ActiveIndex = b
        Finally
            _switchingPane = False
        End Try
        If _paneScopeDepth = 0 Then _pane = ActivePane
        UpdatePaneHeaders()
        RenumberPaneHeaders()
        If hadFocus Then moving.List.Focus()
    End Sub

    ''' <summary>見えているペインの見出しの番号と名前を書き直す（入れ替えた・増やした後）。</summary>
    Private Sub RenumberPaneHeaders()
        For Each pane As ExplorerPane In VisiblePanes.ToList()
            Using UsePane(pane)
                UpdateTabTitle()
            End Using
        Next
    End Sub

    ''' <summary>
    ''' tab のアクティブでないペイン paneTab の今の項目を、今のペインに出し直す（タブの切り替え・ペインを増やした・起動。戻ると同じ経路）。入力はあるが
    ''' 結果を出す前に離れていた（表示を残していない）か、検索し直しの印があれば、出し終えた後に印を付け、アクティブにしたときに検索し直す（出し終える前に
    ''' アクティブにしたなら、出し終えたときに検索し直す）。読み込めなければ、そのペインの場所の空の一覧と知らせ。
    ''' </summary>
    Private Sub ShowInactivePaneOfTab(tab As ExplorerTab, paneTab As PaneTab)
        Dim entry As HistoryEntry = paneTab.History.Current
        Dim saved As TabSearchState = If(paneTab.SavedSearch, NewTabSearch())
        paneTab.SavedSearch = saved
        Dim searchAgain As Boolean = Not String.IsNullOrWhiteSpace(saved.Query) AndAlso
                                     (paneTab.SearchAgain OrElse entry.SearchView Is Nothing OrElse SearchConditionsChanged(saved, entry.SearchView))
        ' 印は出し終えたときに付け直す（出し終える前にアクティブにしても、前の表示の場所で検索しない）
        paneTab.SearchAgain = False
        _pane.TabShown = False
        ' 見出しは、読み終えるまで行き先の名前にしておく（前の表示の名前を残さない）
        _pane.Header.Text = String.Format("{0}: {1}", PositionOf(_pane) + 1, TabTitles.ForFolder(entry.Path))
        LoadFolder(entry.Path, paneTab.History.Index, entry.FocusedName, restoreView:=entry.SearchView, tabSwitch:=True,
                   loaded:=Sub() If searchAgain AndAlso tab Is CurrentTab Then SearchAgainAfterShown(saved),
                   failed:=Sub(ex) If tab Is CurrentTab Then ShowUnreachableTab(entry, searchAgain, saved, TabFocus.List))
    End Sub

    ' ---- 起動と新しいウィンドウ（M4-174） ----

    ''' <summary>新しいウィンドウのペイン（開いたウィンドウの今のタブを写したもの。Nothing なら起動と同じく設定から。02 §5.1。07 §1 の 428）。</summary>
    Private _initialPanes As PaneStart

    ''' <summary>新しいウィンドウで出すペイン（並べ方・位置ごとのフォルダ・アクティブなペインの位置）。</summary>
    Private NotInheritable Class PaneStart

        Friend Sub New(layout As PaneLayout, folders As List(Of String), activeIndex As Integer)
            Me.Layout = layout
            Me.Folders = folders
            Me.ActiveIndex = activeIndex
        End Sub

        Friend ReadOnly Property Layout As PaneLayout
        Friend ReadOnly Property Folders As List(Of String)
        Friend ReadOnly Property ActiveIndex As Integer

    End Class

    ''' <summary>今のタブのペインを、新しいウィンドウに写すもの（フォルダは各ペインの新しいタブと同じフォルダ）。</summary>
    Private Function CurrentPaneStart() As PaneStart
        Return New PaneStart(CurrentTab.Layout, PaneFolders(), CurrentTab.ActiveIndex)
    End Function

    ''' <summary>今のタブの位置ごとのフォルダ（新しいタブ・新しいウィンドウに写す。検索結果・候補表示なら下のフォルダ。<see cref="TabFolder"/>）。</summary>
    Private Function PaneFolders() As List(Of String)
        Dim folders As New List(Of String)()
        For Each pane As ExplorerPane In VisiblePanes.ToList()
            Using UsePane(pane)
                folders.Add(TabFolder())
            End Using
        Next
        Return folders
    End Function

    ''' <summary>
    ''' 起動・新しいウィンドウのペインを用意する（Load で、最初のフォルダ activeFolder を読む前に）。新しいウィンドウは開いたウィンドウの今のタブの並べ方と
    ''' フォルダ（activeFolder はアクティブなペインの位置）、起動は最後に選んだ並べ方で、ペイン 1 に activeFolder、ペイン 2・3 に覚えたフォルダ（なければ
    ''' activeFolder）。アクティブでないペインは、ここで読み始める。
    ''' </summary>
    Private Sub StartPanes(activeFolder As String)
        Dim layout As PaneLayout
        Dim folders As List(Of String)
        Dim active As Integer
        If _initialPanes IsNot Nothing Then
            layout = _initialPanes.Layout
            folders = _initialPanes.Folders
            active = _initialPanes.ActiveIndex
        Else
            layout = AppServices.Settings.Explorer.PaneLayout
            folders = New List(Of String) From {activeFolder}
            folders.AddRange(AppServices.Settings.Explorer.PaneFolders)
            active = 0
        End If
        _initialPanes = Nothing
        Dim tab As ExplorerTab = CurrentTab
        Dim count As Integer = PaneLayouts.PaneCount(layout)
        tab.Layout = layout
        For i As Integer = 1 To count - 1
            tab.Panes.Add(New PaneTab())
        Next
        tab.ActiveIndex = Math.Max(0, Math.Min(active, count - 1))
        _pane = ActivePane
        ApplyPaneLayout(layout, equalize:=True)
        UpdatePaneHeaders()
        Dim shown As List(Of String) = PaneLayouts.FoldersForPanes(count, tab.ActiveIndex, activeFolder, folders)
        For i As Integer = 0 To count - 1
            If i = tab.ActiveIndex Then Continue For
            Dim paneTab As PaneTab = tab.Panes(i)
            paneTab.History.Visit(New HistoryEntry(shown(i), Nothing))
            paneTab.SavedSearch = NewTabSearch()
            Using UsePane(_panes(i))
                ShowInactivePaneOfTab(tab, paneTab)
            End Using
        Next
    End Sub

    ''' <summary>
    ''' 閉じるときに覚えるペイン 2・3 のフォルダ（選んでいたタブにあるペインの分だけ書き換え、ない位置は前の値を残す。zip の中なら zip のあるフォルダ。
    ''' 02 §5.1。07 §1 の 428）。
    ''' </summary>
    Private Function RestorablePaneFolders(previous As List(Of String)) As List(Of String)
        Dim shown As New List(Of String)()
        For i As Integer = 0 To CurrentTab.Panes.Count - 1
            shown.Add(If(i = 0, Nothing, RestorableFolderAt(i)))
        Next
        Return PaneLayouts.RememberedFolders(previous, shown)
    End Function

    ''' <summary>
    ''' 今のタブの位置 position のペインの、前回のフォルダとして覚える場所（表示中のフォルダ。zip の中なら zip のあるフォルダ。<see cref="RestorableFolder"/>）。
    ''' タブを切り替えて出し直している途中なら、一覧はまだ前のタブのものなので、そのペインの履歴の今の項目（zip の中らしい場所なら、名前で決めた zip のある
    ''' フォルダ。M4-174 のレビュー）。
    ''' </summary>
    Private Function RestorableFolderAt(position As Integer) As String
        Dim pane As ExplorerPane = _panes(position)
        Dim history As NavigationHistory(Of HistoryEntry) = CurrentTab.Panes(position).History
        If Not pane.TabShown AndAlso history.Index >= 0 Then
            Dim path As String = history.Current.Path
            Dim zip As Core.Archives.ArchivePath = Core.Archives.ArchivePath.TrySplit(path, Function(candidate) True)
            Return If(zip Is Nothing, path, FolderPath.GetParent(zip.ZipPath))
        End If
        If pane.Archive IsNot Nothing Then Return FolderPath.GetParent(pane.Archive.ZipPath)
        Return pane.Contents.Path
    End Function

End Class
