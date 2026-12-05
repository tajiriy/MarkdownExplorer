Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Tabs

' エクスプローラウィンドウのタブ（02 §5.1。04 §3。07 §1 #252。M4-18〜）。一覧・検索バー・プレビューなどのコントロールはウィンドウに 1 組だけ持ち、
' タブ（ExplorerTab）は状態だけを持つ（戻る／進むの履歴と、後ろにある間の検索の条件・最後にフォーカスがあった場所）。今の表示は、今のタブの履歴の
' 今の項目（HistoryEntry。検索結果・候補表示は SearchView）として持つ。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>このウィンドウのタブ（左から順）。</summary>
    Private ReadOnly _tabs As New List(Of ExplorerTab)()

    ''' <summary>今のタブ（初めて使うときに 1 つ目のタブを作る）。</summary>
    Private _currentTab As ExplorerTab

    ''' <summary>今のタブ。</summary>
    Private ReadOnly Property CurrentTab As ExplorerTab
        Get
            If _currentTab Is Nothing Then
                _currentTab = New ExplorerTab()
                _tabs.Add(_currentTab)
            End If
            Return _currentTab
        End Get
    End Property

    ''' <summary>履歴の中で、行を持っておく検索結果・候補の表示の数（新しいものから。古いものは行を手放し、出し直すときに作り直す）。</summary>
    Private Const MaxSearchViewsWithRows As Integer = 10

    ''' <summary>
    ''' 履歴の古い検索結果・候補の表示の行を手放す（1 つで最大 1,000 行。07 §1 #83）。ウィンドウのすべてのタブの履歴を合わせて数え（今のタブから、
    ''' 新しいものから順に）、各タブの今の表示は数えない（後ろのタブへ切り替えたときに、検索し直さないように。02 §5.1）。
    ''' </summary>
    Private Sub TrimSearchViews()
        Dim kept As Integer = 0
        Dim ordered As New List(Of ExplorerTab) From {CurrentTab}
        ordered.AddRange(_tabs.Where(Function(tab) tab IsNot _currentTab))
        For Each tab As ExplorerTab In ordered
            Dim history As NavigationHistory(Of HistoryEntry) = tab.History
            For i As Integer = history.Count - 1 To 0 Step -1
                If i = history.Index Then Continue For
                Dim view As SearchView = history(i).SearchView
                If view Is Nothing OrElse view.Rows Is Nothing Then Continue For
                kept += 1
                If kept > MaxSearchViewsWithRows Then view.DropRows()
            Next
        Next
    End Sub

    ' ---- タブの帯と、開く・切り替える・閉じる（M4-19） ----

    ''' <summary>最初のタブを帯に出す（Load で）。</summary>
    Private Sub InitializeTabs()
        TabBar.InsertTab(0, New TabStripItem("", Nothing, CurrentTab))
        TabBar.SelectedIndex = 0
        UpdateTabTitle()
    End Sub

    ''' <summary>
    ''' 今のタブの見出しとヒントを、今の表示に合わせる（フォルダを出した・検索結果・候補表示に入った・出た）。searchText は、検索結果の行がまだない
    ''' 知らせの表示（索引の読み込み中など）のときの入力。
    ''' </summary>
    Private Sub UpdateTabTitle(Optional searchText As String = Nothing)
        If _currentTab Is Nothing Then Return
        Dim index As Integer = _tabs.IndexOf(_currentTab)
        If index < 0 OrElse index >= TabBar.Tabs.Count Then Return
        Dim title As String
        Dim tip As String
        If _showingCandidates Then
            title = TabTitles.Candidates
            tip = TabTitles.Candidates
        ElseIf _shownQuery IsNot Nothing OrElse Not String.IsNullOrWhiteSpace(searchText) Then
            ' 検索結果（_shownQuery は、検索結果を出している間だけある）
            Dim query As String = If(_shownQuery, searchText)
            title = TabTitles.ForSearch(query)
            Dim scope As Integer = CInt(QueryScope(query))
            tip = title & "（範囲: " & If(scope >= 0 AndAlso scope < ScopeComboBox.Items.Count, ScopeComboBox.Items(scope).ToString(), ScopeComboBox.Text) & "）"
        Else
            title = TabTitles.ForFolder(CurrentFolder)
            tip = CurrentFolder
        End If
        TabBar.UpdateTab(index, title, tip)
    End Sub

    ''' <summary>新しいタブ（Ctrl+T・＋）。今のタブのフォルダを出し、検索ボックスにフォーカスを置く（候補は出さない。02 §5.1）。</summary>
    Private Sub OpenNewTab()
        Dim path As String = CurrentFolder
        If String.IsNullOrEmpty(path) OrElse IsRenaming() Then Return
        SaveCurrentTab()
        Dim tab As New ExplorerTab()
        tab.History.Visit(New HistoryEntry(path, Nothing))
        tab.SavedSearch = NewTabSearch()
        tab.LastFocus = TabFocus.SearchBox
        Dim index As Integer = _tabs.IndexOf(_currentTab) + 1
        _tabs.Insert(index, tab)
        TabBar.InsertTab(index, New TabStripItem(TabTitles.ForFolder(path), path, tab))
        ShowTab(tab)
    End Sub

    ''' <summary>新しいタブの検索の条件（モードは新しいウィンドウと同じ、範囲は前回の範囲、正規表現・フルパスは OFF、クエリは空。02 §5.1）。</summary>
    Private Shared Function NewTabSearch() As TabSearchState
        Dim search As Core.Settings.SearchSettings = AppServices.Settings.Search
        Return New TabSearchState("", search.InitialMode, search.LastScope, False, False)
    End Function

    ''' <summary>今のタブから最後に後ろへ開いたタブ（続けて開いたタブを、開いた順に右へ並べる。タブを切り替えたら忘れる）。</summary>
    Private _lastBackgroundTab As ExplorerTab

    ''' <summary>
    ''' フォルダを新しいタブに後ろで開く（フォルダの中クリック・Ctrl+Enter・右クリックの「新しいタブで開く」・プレビューのフォルダへのリンクの中クリック。
    ''' 02 §5.1・§5.3。M4-20）。今のタブはそのまま。同じタブから続けて開いたタブは、前に開いたタブの右に入れる。後ろのタブは読み込まない（出したときに読む）。
    ''' 利用は開いた元の種類で数える（すぐ数えるものは今、3 秒の決まりのものは、そのタブを出してから。07 §1 #81）。
    ''' </summary>
    Private Sub OpenFolderInNewTab(path As String, source As NavigationSource)
        If String.IsNullOrEmpty(path) OrElse IsRenaming() Then Return
        Dim tab As New ExplorerTab()
        tab.History.Visit(New HistoryEntry(path, Nothing))
        tab.SavedSearch = NewTabSearch()
        Dim after As ExplorerTab = If(_lastBackgroundTab IsNot Nothing AndAlso _tabs.Contains(_lastBackgroundTab), _lastBackgroundTab, CurrentTab)
        Dim index As Integer = _tabs.IndexOf(after) + 1
        _tabs.Insert(index, tab)
        TabBar.InsertTab(index, New TabStripItem(TabTitles.ForFolder(path), path, tab))
        _lastBackgroundTab = tab
        Select Case UsagePolicy.TimingOf(source)
            Case UsageTiming.Immediately
                AppServices.RecordUsage(path, True)
            Case UsageTiming.AfterDwell
                tab.PendingUsage = source
        End Select
    End Sub

    ''' <summary>次（forward）・前のタブへ（Ctrl+Tab・Ctrl+PageDown／Ctrl+Shift+Tab・Ctrl+PageUp。端では反対の端へ）。</summary>
    Private Sub SwitchToAdjacentTab(forward As Boolean)
        If _tabs.Count < 2 Then Return
        Dim index As Integer = TabStripLayout.NextIndex(_tabs.Count, _tabs.IndexOf(CurrentTab), forward)
        If index >= 0 Then SwitchToTab(_tabs(index))
    End Sub

    ''' <summary>tab へ切り替える。今のタブで進んでいる処理を取り消し、今の表示・検索の条件・フォーカスの場所を残してから出す。</summary>
    Private Sub SwitchToTab(tab As ExplorerTab)
        If tab Is Nothing OrElse tab Is CurrentTab OrElse Not _tabs.Contains(tab) Then Return
        ' 一覧で名前を変えている間は切り替えない（一覧が替わると、編集の結果を別の項目に当ててしまう）
        If IsRenaming() Then Return
        SaveCurrentTab()
        ShowTab(tab)
    End Sub

    ''' <summary>tab を閉じる（Ctrl+W・×・中クリック）。最後のタブならウィンドウを閉じる（確かめない）。今のタブなら、右（なければ左）のタブを出す。</summary>
    Private Sub CloseTab(tab As ExplorerTab)
        If tab Is Nothing OrElse Not _tabs.Contains(tab) OrElse IsRenaming() Then Return
        If _tabs.Count <= 1 Then
            Close()
            Return
        End If
        If tab Is CurrentTab Then
            Dim index As Integer = _tabs.IndexOf(tab)
            Dim neighbor As ExplorerTab = _tabs(If(index + 1 < _tabs.Count, index + 1, index - 1))
            SaveCurrentTab()
            RemoveTab(tab)
            ShowTab(neighbor)
        Else
            RemoveTab(tab)
            TabBar.SelectedIndex = _tabs.IndexOf(CurrentTab)
        End If
    End Sub

    Private Sub RemoveTab(tab As ExplorerTab)
        Dim index As Integer = _tabs.IndexOf(tab)
        If index < 0 Then Return
        ' 続けて後ろに開いた最後のタブを閉じたら、その左のタブ（今のタブより右にあるもの）の右へ、次のタブを入れる
        If tab Is _lastBackgroundTab Then
            _lastBackgroundTab = If(index - 1 > _tabs.IndexOf(CurrentTab), _tabs(index - 1), Nothing)
        End If
        _tabs.RemoveAt(index)
        TabBar.RemoveTabAt(index)
    End Sub

    ''' <summary>
    ''' 今のタブで進んでいる処理（入力の待ち・検索・打ってすぐ Enter の待ち・フォルダの読み込み・アドレスの入力）を取り消し、今の表示を履歴の今の項目に、
    ''' 検索の条件とフォーカスの場所をタブに残す（02 §5.1。04 §3）。
    ''' </summary>
    Private Sub SaveCurrentTab()
        Dim tab As ExplorerTab = CurrentTab
        tab.LastFocus = FocusedPlace()
        CancelTabWork()
        Dim history As NavigationHistory(Of HistoryEntry) = tab.History
        If history.Index >= 0 AndAlso _tabShown Then
            Dim current As HistoryEntry = history.Current
            Dim view As SearchView = CaptureSearchView()
            If view Is Nothing Then
                history.ReplaceCurrent(New HistoryEntry(current.Path, If(IsShowingResults, current.FocusedName, FocusedEntryName()), Nothing))
            ElseIf current.SearchView IsNot Nothing Then
                history.ReplaceCurrent(New HistoryEntry(current.Path, current.FocusedName, view))
            Else
                ' フォルダの項目の上に検索結果を出していた（フォルダの項目はそのまま、表示をすぐ後ろに入れる。「戻る」でフォルダへ戻れ、進む履歴も残る）
                history.InsertAfterCurrent(New HistoryEntry(current.Path, Nothing, view))
            End If
        End If
        tab.SavedSearch = New TabSearchState(SearchBox.Text, _searchMode, SelectedScope, RegexButton.Checked, FullPathButton.Checked)
        TrimSearchViews()
    End Sub

    ''' <summary>今のタブで進んでいる処理を取り消す（版の番号を進め、待ちをやめる）。</summary>
    Private Sub CancelTabWork()
        SearchDelayTimer.Stop()
        CancelSearches()
        _searchPending = False
        _searchWaitingForIndex = False
        _searchWaitingForFullText = False
        _openWhenReady = False
        _candidatesVersion += 1
        _navigationVersion += 1
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        _pendingHistoryIndex = -1
        EndAddressEdit()
    End Sub

    ''' <summary>tab を今のタブにして出す（検索の条件を戻し、履歴の今の項目を、戻ると同じ経路で出し直し、最後にフォーカスがあった場所へ戻す）。</summary>
    Private Sub ShowTab(tab As ExplorerTab)
        _currentTab = tab
        _lastBackgroundTab = Nothing
        TabBar.SelectedIndex = _tabs.IndexOf(tab)
        Dim saved As TabSearchState = If(tab.SavedSearch, NewTabSearch())
        tab.SavedSearch = Nothing
        ApplyTabSearch(saved)
        Dim entry As HistoryEntry = tab.History.Current
        ' 検索の入力はあるが、表示を残していない（結果を待っていた・索引の読み込み中の知らせ）なら、フォルダを出した後で検索し直す
        Dim searchAgain As Boolean = entry.SearchView Is Nothing AndAlso Not String.IsNullOrWhiteSpace(saved.Query)
        Dim query As String = saved.Query
        Dim place As TabFocus = tab.LastFocus
        ' フォーカスは、出し終えた後にも戻す（前のタブの検索結果をやめるときに、検索ボックスから一覧へ移るため）
        _tabShown = False
        LoadFolder(entry.Path, tab.History.Index, entry.FocusedName, restoreView:=entry.SearchView, tabSwitch:=True,
                   loaded:=Sub()
                               If tab IsNot _currentTab Then Return
                               ' 後ろに開いたときの、3 秒の決まりの利用は、出してから数える（M4-20）
                               If tab.PendingUsage <> NavigationSource.None Then
                                   NoteNavigation(entry.Path, tab.PendingUsage)
                                   tab.PendingUsage = NavigationSource.None
                               End If
                               If searchAgain Then SearchQueryAgain(query)
                               RestoreFocus(place)
                           End Sub,
                   failed:=Sub(ex) If tab Is _currentTab Then ShowUnreachableTab(entry, searchAgain, query, place))
        RestoreFocus(place)
        UpdateNavigationButtons()
    End Sub

    ''' <summary>検索の条件をコントロールに戻す（検索し直さない。モード・範囲は、最後に使ったものとしては覚えない）。</summary>
    Private Sub ApplyTabSearch(search As TabSearchState)
        _restoringTab = True
        Try
            _suppressSearch = True
            Try
                SearchBox.Text = search.Query
            Finally
                _suppressSearch = False
            End Try
            ShowSearchMode(search.Mode)
            SetScopeWithoutRemembering(search.Scope)
            RegexButton.Checked = search.Regex
            FullPathButton.Checked = search.FullPath
        Finally
            _restoringTab = False
        End Try
    End Sub

    ''' <summary>
    ''' 切り替えたタブのフォルダを読み込めなかった（消えた・切断・アクセス拒否。知らせは LoadFolder がステータスバーに出す）。前のタブの表示を残さず、
    ''' そのタブの場所の空の一覧を出す（検索結果の表示を残していれば、それを出す。戻る・上へ・F5 で続けられる）。履歴はそのまま。
    ''' </summary>
    Private Sub ShowUnreachableTab(entry As HistoryEntry, searchAgain As Boolean, query As String, place As TabFocus)
        StopWatching()
        ' 後ろに開いたときの利用は、読み込めなかった表示では数えない
        CurrentTab.PendingUsage = NavigationSource.None
        ShowContents(New FolderContents(entry.Path, New List(Of FileEntry)()), keepMessage:=True)
        _tabShown = True
        If entry.SearchView IsNot Nothing Then
            RestoreSearchView(entry.SearchView)
        ElseIf searchAgain Then
            SearchQueryAgain(query)
        End If
        UpdateNavigationButtons()
        RestoreFocus(place)
    End Sub

    ''' <summary>タブに残していた入力で、検索し直す（フォルダを出した後。検索結果をやめたときに入力が消えるので、入れ直す）。</summary>
    Private Sub SearchQueryAgain(query As String)
        _suppressSearch = True
        Try
            SearchBox.Text = query
        Finally
            _suppressSearch = False
        End Try
        RunSearch()
    End Sub

    ''' <summary>
    ''' 今のタブの表示を出し終えたか（タブを切り替えて、そのタブの表示を読み込んでいる間は False。その間の一覧・検索結果は前のタブのものなので、
    ''' 離れるときに今のタブの履歴へ書かない）。
    ''' </summary>
    Private _tabShown As Boolean = True

    ''' <summary>タブの検索の条件をコントロールに戻している間 True（条件の変更で検索し直さない）。</summary>
    Private _restoringTab As Boolean

    ''' <summary>今フォーカスのある場所。</summary>
    Private Function FocusedPlace() As TabFocus
        If SearchBox.Focused Then Return TabFocus.SearchBox
        If SidebarTree.Focused Then Return TabFocus.Sidebar
        If AddressTextBox.Focused OrElse AddressCompletionList.Focused Then Return TabFocus.AddressBar
        If PreviewView.ContainsFocus Then Return TabFocus.Preview
        Return TabFocus.List
    End Function

    ''' <summary>タブで最後にフォーカスがあった場所へ戻す（アドレスの入力は続けないので一覧。プレビューを出していなければ一覧）。</summary>
    Private Sub RestoreFocus(place As TabFocus)
        Select Case place
            Case TabFocus.SearchBox
                SearchBox.Focus()
            Case TabFocus.Sidebar
                SidebarTree.Focus()
            Case TabFocus.Preview
                If PreviewView.Visible AndAlso _previewReady Then PreviewView.Focus() Else ItemList.Focus()
            Case Else
                ItemList.Focus()
        End Select
    End Sub

    Private Sub TabBar_SelectRequested(sender As Object, e As TabStripEventArgs) Handles TabBar.SelectRequested
        SwitchToTab(TabAt(e.Index))
    End Sub

    Private Sub TabBar_CloseRequested(sender As Object, e As TabStripEventArgs) Handles TabBar.CloseRequested
        CloseTab(TabAt(e.Index))
    End Sub

    Private Sub TabBar_NewTabRequested(sender As Object, e As EventArgs) Handles TabBar.NewTabRequested
        OpenNewTab()
    End Sub

    ''' <summary>帯の中のドラッグで並べ替えた。タブの並びを帯に合わせる。</summary>
    Private Sub TabBar_TabMoved(sender As Object, e As TabMovedEventArgs) Handles TabBar.TabMoved
        _tabs.Clear()
        _tabs.AddRange(TabBar.Tabs.Select(Function(item) DirectCast(item.Tag, ExplorerTab)))
    End Sub

    Private Function TabAt(index As Integer) As ExplorerTab
        If index < 0 OrElse index >= TabBar.Tabs.Count Then Return Nothing
        Return TryCast(TabBar.Tabs(index).Tag, ExplorerTab)
    End Function

    ' ---- タブの右クリックメニュー（M4-21） ----

    ''' <summary>右クリックしたタブ（メニューを出している間）。</summary>
    Private _menuTab As ExplorerTab

    ''' <summary>右クリックしたタブを覚え、使えない項目を淡くする。タブの外・名前を変えている間は出さない。</summary>
    Private Sub TabMenu_Opening(sender As Object, e As ComponentModel.CancelEventArgs) Handles TabMenu.Opening
        Dim index As Integer = TabBar.ContextTabIndex
        _menuTab = TabAt(index)
        If _menuTab Is Nothing OrElse IsRenaming() Then
            e.Cancel = True
            Return
        End If
        CloseOtherTabsMenuItem.Enabled = _tabs.Count > 1
        CloseTabsToRightMenuItem.Enabled = index < _tabs.Count - 1
    End Sub

    ''' <summary>メニューを閉じたら、右クリックしたタブを放す（項目の Click は Closed の前後どちらでも来るので、後に回して放す）。</summary>
    Private Sub TabMenu_Closed(sender As Object, e As ToolStripDropDownClosedEventArgs) Handles TabMenu.Closed
        If IsHandleCreated Then BeginInvoke(New MethodInvoker(Sub() _menuTab = Nothing))
    End Sub

    Private Sub CloseTabMenuItem_Click(sender As Object, e As EventArgs) Handles CloseTabMenuItem.Click
        CloseTab(_menuTab)
    End Sub

    Private Sub CloseOtherTabsMenuItem_Click(sender As Object, e As EventArgs) Handles CloseOtherTabsMenuItem.Click
        CloseOtherTabs(_menuTab)
    End Sub

    Private Sub CloseTabsToRightMenuItem_Click(sender As Object, e As EventArgs) Handles CloseTabsToRightMenuItem.Click
        CloseTabsToRight(_menuTab)
    End Sub

    Private Sub DuplicateTabMenuItem_Click(sender As Object, e As EventArgs) Handles DuplicateTabMenuItem.Click
        DuplicateTab(_menuTab)
    End Sub

    ''' <summary>keep のほかのタブを閉じる（keep が今のタブでなければ、先に keep へ切り替える）。</summary>
    Private Sub CloseOtherTabs(keep As ExplorerTab)
        If keep Is Nothing OrElse Not _tabs.Contains(keep) OrElse IsRenaming() Then Return
        If keep IsNot CurrentTab Then SwitchToTab(keep)
        If keep IsNot CurrentTab Then Return
        For Each tab As ExplorerTab In _tabs.Where(Function(candidate) candidate IsNot keep).ToList()
            RemoveTab(tab)
        Next
        TabBar.SelectedIndex = _tabs.IndexOf(CurrentTab)
    End Sub

    ''' <summary>anchor より右のタブを閉じる（今のタブが右にあれば、先に anchor へ切り替える）。</summary>
    Private Sub CloseTabsToRight(anchor As ExplorerTab)
        Dim index As Integer = _tabs.IndexOf(anchor)
        If index < 0 OrElse IsRenaming() Then Return
        Dim closing As List(Of ExplorerTab) = _tabs.Skip(index + 1).ToList()
        If closing.Count = 0 Then Return
        If closing.Contains(CurrentTab) Then SwitchToTab(anchor)
        If closing.Contains(CurrentTab) Then Return
        For Each tab As ExplorerTab In closing
            RemoveTab(tab)
        Next
        TabBar.SelectedIndex = _tabs.IndexOf(CurrentTab)
    End Sub

    ''' <summary>
    ''' source を複製して、すぐ右に入れて出す（表示・戻る／進むの履歴・検索の条件をすべて写す。02 §5.1）。今のタブなら、今の表示と条件を先に残してから写す。
    ''' </summary>
    Private Sub DuplicateTab(source As ExplorerTab)
        If source Is Nothing OrElse Not _tabs.Contains(source) OrElse IsRenaming() Then Return
        If source Is CurrentTab Then SaveCurrentTab()
        Dim copy As ExplorerTab = source.Duplicate()
        Dim index As Integer = _tabs.IndexOf(source) + 1
        _tabs.Insert(index, copy)
        Dim item As TabStripItem = TabBar.Tabs(index - 1)
        TabBar.InsertTab(index, New TabStripItem(item.Text, item.ToolTipText, copy))
        ' 今のタブを複製したときは、表示と条件を残し終えているので、そのまま出す
        If source Is CurrentTab Then ShowTab(copy) Else SwitchToTab(copy)
        TrimSearchViews()
    End Sub

    ''' <summary>タブで最後にフォーカスがあった場所（切り替えたら、そこへ戻す。初めて表示するタブは一覧）。</summary>
    Private Enum TabFocus
        List
        SearchBox
        Sidebar
        Preview
        AddressBar
    End Enum

    ''' <summary>後ろにあるタブの検索の条件（今のタブでは、検索バーのコントロールが持つ）。</summary>
    Private NotInheritable Class TabSearchState

        Friend Sub New(query As String, mode As SearchMode, scope As SearchScope, regex As Boolean, fullPath As Boolean)
            Me.Query = query
            Me.Mode = mode
            Me.Scope = scope
            Me.Regex = regex
            Me.FullPath = fullPath
        End Sub

        Friend ReadOnly Property Query As String
        Friend ReadOnly Property Mode As SearchMode
        Friend ReadOnly Property Scope As SearchScope
        Friend ReadOnly Property Regex As Boolean
        Friend ReadOnly Property FullPath As Boolean

    End Class

    ''' <summary>
    ''' エクスプローラのタブ 1 つの状態（02 §5.1）。戻る／進むの履歴（今の項目が今の表示）と、後ろにある間の検索の条件・最後にフォーカスがあった場所。
    ''' </summary>
    Private NotInheritable Class ExplorerTab

        ''' <summary>戻る／進むの履歴（M1-16）。履歴は移動に成功したときだけ進める。</summary>
        Friend ReadOnly Property History As New NavigationHistory(Of HistoryEntry)()

        ''' <summary>後ろにある間の検索の条件（今のタブなら Nothing）。</summary>
        Friend Property SavedSearch As TabSearchState

        ''' <summary>最後にフォーカスがあった場所。</summary>
        Friend Property LastFocus As TabFocus = TabFocus.List

        ''' <summary>後ろに開いたタブの、出したときに数える利用（開いた元の種類。3 秒の決まりのもの。なければ None。M4-20）。</summary>
        Friend Property PendingUsage As NavigationSource = NavigationSource.None

        ''' <summary>複製（履歴・検索の条件・最後のフォーカスの場所を写す。検索結果の表示は、行を手放しても互いに響かないよう別の入れ物にする。M4-21）。</summary>
        Friend Function Duplicate() As ExplorerTab
            Dim copy As New ExplorerTab()
            For i As Integer = 0 To History.Count - 1
                Dim entry As HistoryEntry = History(i)
                copy.History.Visit(New HistoryEntry(entry.Path, entry.FocusedName, If(entry.SearchView Is Nothing, Nothing, entry.SearchView.Copy())))
            Next
            If History.Index >= 0 Then copy.History.MoveTo(History.Index)
            copy.SavedSearch = SavedSearch
            copy.LastFocus = LastFocus
            Return copy
        End Function

    End Class

End Class
