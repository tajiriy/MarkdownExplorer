Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Tabs

' エクスプローラウィンドウのタブ（02 §5.1。04 §3。07 §1 #252。M4-18〜）。一覧・検索バー・プレビューなどのコントロールはウィンドウに 1 組だけ持ち、
' タブ（ExplorerTab）は状態だけを持つ（ペインごとの状態〔PaneTab: 戻る／進むの履歴と、後ろにある間の検索の条件・最後にフォーカスがあった場所〕の並び。
' M4-165）。今の表示は、ペインの状態の履歴の今の項目（HistoryEntry。検索結果・候補表示は SearchView）として持つ。XML コメントは ExplorerForm.vb の側に
' だけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' このウィンドウのタブの並び（左から順）と、今のタブ・続けて後ろに開いた最後のタブ（入れる位置・閉じたときに出すタブの規則は Core。M4-25）。
    ''' 帯（TabBar）のタブの並びは、いつもこれと同じにする。
    ''' </summary>
    Private ReadOnly _tabList As New TabList(Of ExplorerTab)(New ExplorerTab())

    ''' <summary>今のタブ。</summary>
    Private ReadOnly Property CurrentTab As ExplorerTab
        Get
            Return _tabList.Current
        End Get
    End Property

    ''' <summary>
    ''' 今のタブの、pane の位置の状態（履歴・検索の条件など。M4-165）。pane は今のタブで見えている位置のペイン（見えていない位置には状態がない。04 §3。
    ''' M4-181）。
    ''' </summary>
    Private Function PaneTabOf(pane As ExplorerPane) As PaneTab
        Return CurrentTab.Panes(PositionOf(pane))
    End Function

    ''' <summary>履歴の中で、行を持っておく検索結果・候補の表示の数（新しいものから。古いものは行を手放し、出し直すときに作り直す）。</summary>
    Private Const MaxSearchViewsWithRows As Integer = 10

    ''' <summary>
    ''' 履歴の古い検索結果・候補の表示の行を手放す（1 つで最大 1,000 行。07 §1 #83）。ウィンドウのすべてのタブ・ペインの履歴を合わせて数え（今のタブから、
    ''' 新しいものから順に）、各ペインの今の表示は数えない（後ろのタブへ切り替えたときに、検索し直さないように。02 §5.1）。
    ''' </summary>
    Private Sub TrimSearchViews()
        Dim kept As Integer = 0
        Dim ordered As New List(Of ExplorerTab) From {CurrentTab}
        ordered.AddRange(_tabList.OthersOf(CurrentTab))
        For Each tab As ExplorerTab In ordered
            For Each pane As PaneTab In tab.Panes
                Dim history As NavigationHistory(Of HistoryEntry) = pane.History
                For i As Integer = history.Count - 1 To 0 Step -1
                    If i = history.Index Then Continue For
                    Dim view As SearchView = history(i).SearchView
                    If view Is Nothing OrElse view.Rows Is Nothing Then Continue For
                    kept += 1
                    If kept > MaxSearchViewsWithRows Then view.DropRows()
                Next
            Next
        Next
    End Sub

    ' ---- タブの帯と、開く・切り替える・閉じる（M4-19） ----

    ''' <summary>最初のタブを帯に出す（Load で）。</summary>
    Private Sub InitializeTabs()
        TabBar.InsertTab(0, New TabStripItem("", Nothing, CurrentTab))
        TabBar.SelectedIndex = 0
        UpdateTabTitle(ActivePane)
        UpdatePaneHeaders()
    End Sub

    ''' <summary>
    ''' 今のタブの見出しとヒントを、今の表示に合わせる（フォルダを出した・検索結果・候補表示に入った・出た）。searchText は、検索結果の行がまだない
    ''' 知らせの表示（索引の読み込み中など）のときの入力。
    ''' </summary>
    Private Sub UpdateTabTitle(pane As ExplorerPane, Optional searchText As String = Nothing)
        Dim title As String
        Dim tip As String
        If pane.ShowingCandidates Then
            title = TabTitles.Candidates
            tip = TabTitles.Candidates
        ElseIf pane.ShownQuery IsNot Nothing OrElse Not String.IsNullOrWhiteSpace(searchText) Then
            ' 検索結果（ペインの ShownQuery は、検索結果を出している間だけある）
            Dim query As String = If(pane.ShownQuery, searchText)
            title = TabTitles.ForSearch(query)
            Dim scope As Integer = CInt(QueryScope(query))
            tip = title & "（範囲: " & If(scope >= 0 AndAlso scope < ScopeComboBox.Items.Count, ScopeComboBox.Items(scope).ToString(), ScopeComboBox.Text) & "）"
        Else
            Dim folder As String = PaneFolder(pane)
            title = TabTitles.ForFolder(folder)
            tip = folder
        End If
        ' ペインの見出しも同じ（番号を付ける。ペインが 2 つ以上のときだけ見える。02 §5.1。M4-172）。タブを出し直している途中は「（読み込み中）」（M4-184）
        Dim note As String = If(pane.HeaderNote, If(pane.TabShown, Nothing, LoadingNote))
        pane.Header.Text = String.Format("{0}: {1}{2}", PositionOf(pane) + 1, title, note)
        If Not String.Equals(pane.HeaderTip, tip, StringComparison.Ordinal) Then
            pane.HeaderTip = tip
            PaneHeaderToolTip.SetToolTip(pane.Header, tip)
        End If
        pane.List.AccessibleName = String.Format("ペイン {0}: {1}", PositionOf(pane) + 1, title)
        ' タブの名前は、アクティブなペインのもの
        If pane IsNot ActivePane Then Return
        Dim index As Integer = _tabList.IndexOf(CurrentTab)
        If index < 0 OrElse index >= TabBar.Tabs.Count Then Return
        TabBar.UpdateTab(index, title, tip)
    End Sub

    ''' <summary>
    ''' ペイン pane の場所（表示中のフォルダ。検索結果・候補表示のときは下のフォルダ）。タブを出し直している途中（<see cref="BlankPane"/>。一覧は空）は、
    ''' そのペインの履歴の今の項目（新しいタブ・新しいウィンドウ・ペインを増やすときのフォルダ、アドレスバーと題、F5・上へ・ピン留め・ターミナル・パスの
    ''' コピー・検索の範囲もこれを使う。07 §1 の 432。M4-184）。隠したペイン（今のタブで見えていない位置。状態がない）は、手放した表示の場所（空）。
    ''' </summary>
    Private Function PaneFolder(pane As ExplorerPane) As String
        If Not pane.TabShown AndAlso PositionOf(pane) < CurrentTab.Panes.Count AndAlso PaneTabOf(pane).History.Index >= 0 Then Return PaneTabOf(pane).History.Current.Path
        Return pane.Contents.Path
    End Function

    ''' <summary>
    ''' 新しいタブ（Ctrl+T・＋）。今のタブと同じ並べ方で、各ペインに今のタブのそのペインのフォルダを出し、検索ボックスにフォーカスを置く（候補は出さない。
    ''' 02 §5.1）。
    ''' </summary>
    Private Sub OpenNewTab()
        Dim path As String = PaneFolder(ActivePane)
        If String.IsNullOrEmpty(path) OrElse IsRenaming() Then Return
        Dim folders As List(Of String) = PaneFolders()
        SaveCurrentTab()
        Dim tab As ExplorerTab = NewTabLikeCurrent(folders, path)
        tab.ActivePane.LastFocus = TabFocus.SearchBox
        Dim index As Integer = _tabList.InsertAfterCurrent(tab)
        TabBar.InsertTab(index, New TabStripItem(TabTitles.ForFolder(path), path, tab))
        ShowTab(tab)
    End Sub

    ''' <summary>
    ''' 今のタブと同じ並べ方・アクティブなペインの位置の新しいタブ（M4-174）。アクティブなペインには activeFolder、ほかのペインには folders（今のタブの位置ごとの
    ''' フォルダ。<see cref="PaneFolders"/>）のフォルダを出す。検索の条件は、どのペインも新しいタブと同じ。
    ''' </summary>
    Private Function NewTabLikeCurrent(folders As List(Of String), activeFolder As String) As ExplorerTab
        Dim source As ExplorerTab = CurrentTab
        Dim tab As New ExplorerTab()
        tab.Layout = source.Layout
        For i As Integer = 1 To source.Panes.Count - 1
            tab.Panes.Add(New PaneTab())
        Next
        tab.ActiveIndex = source.ActiveIndex
        Dim shown As List(Of String) = PaneLayouts.FoldersForPanes(tab.Panes.Count, tab.ActiveIndex, activeFolder, folders)
        For i As Integer = 0 To tab.Panes.Count - 1
            tab.Panes(i).History.Visit(New HistoryEntry(shown(i), Nothing))
            tab.Panes(i).SavedSearch = NewTabSearch()
        Next
        Return tab
    End Function

    ''' <summary>新しいタブの検索の条件（モードは新しいウィンドウと同じ、範囲は前回の範囲、正規表現・フルパスは OFF、クエリは空。02 §5.1）。</summary>
    Private Shared Function NewTabSearch() As TabSearchState
        Dim search As Core.Settings.SearchSettings = AppServices.Settings.Search
        Return New TabSearchState("", search.InitialMode, search.LastScope, False, False)
    End Function

    ''' <summary>
    ''' フォルダを新しいタブに後ろで開く（フォルダの中クリック・Ctrl+Enter・右クリックの「新しいタブで開く」・プレビューのフォルダへのリンクの中クリック。
    ''' 02 §5.1・§5.3。M4-20）。今のタブはそのまま。同じタブから続けて開いたタブは、前に開いたタブの右に入れる。後ろのタブは読み込まない（出したときに読む）。
    ''' 利用は、そのタブを出して読み込めたときに、開いた元の種類で数える（すぐ数えるものは読み込めたとき、3 秒の決まりのものはそこから。
    ''' 開いただけで出さずに閉じたタブ・読み込めなかったタブは数えない。07 §1 #81・#252。M4-25）。タブは今のタブと同じ並べ方で、開いたフォルダは
    ''' アクティブなペインの位置に、ほかのペインには今のタブのそのペインのフォルダを出す（M4-174）。
    ''' </summary>
    Private Sub OpenFolderInNewTab(path As String, source As NavigationSource)
        If String.IsNullOrEmpty(path) OrElse IsRenaming() Then Return
        Dim tab As ExplorerTab = NewTabLikeCurrent(PaneFolders(), path)
        If UsagePolicy.TimingOf(source) <> UsageTiming.Never Then tab.ActivePane.PendingUsage = source
        Dim index As Integer = _tabList.InsertBackground(tab)
        TabBar.InsertTab(index, New TabStripItem(TabTitles.ForFolder(path), path, tab))
    End Sub

    ''' <summary>次（forward）・前のタブへ（Ctrl+Tab・Ctrl+PageDown／Ctrl+Shift+Tab・Ctrl+PageUp。端では反対の端へ）。</summary>
    Private Sub SwitchToAdjacentTab(forward As Boolean)
        If _tabList.Count < 2 Then Return
        Dim index As Integer = TabStripLayout.NextIndex(_tabList.Count, _tabList.IndexOf(CurrentTab), forward)
        If index >= 0 Then SwitchToTab(_tabList.Items(index))
    End Sub

    ''' <summary>tab へ切り替える。今のタブで進んでいる処理を取り消し、今の表示・検索の条件・フォーカスの場所を残してから出す。</summary>
    Private Sub SwitchToTab(tab As ExplorerTab)
        If tab Is Nothing OrElse tab Is CurrentTab OrElse Not _tabList.Contains(tab) Then Return
        ' 一覧で名前を変えている間は切り替えない（一覧が替わると、編集の結果を別の項目に当ててしまう）
        If IsRenaming() Then Return
        SaveCurrentTab()
        ShowTab(tab)
    End Sub

    ''' <summary>tab を閉じる（Ctrl+W・×・中クリック）。最後のタブならウィンドウを閉じる（確かめない）。今のタブなら、右（なければ左）のタブを出す。</summary>
    Private Sub CloseTab(tab As ExplorerTab)
        If tab Is Nothing OrElse Not _tabList.Contains(tab) OrElse IsRenaming() Then Return
        If _tabList.Count <= 1 Then
            Close()
            Return
        End If
        If tab Is CurrentTab Then
            Dim neighbor As ExplorerTab = _tabList.NextAfterClosing(tab)
            SaveCurrentTab()
            ' 今のタブは並びから除けないので、先に出すタブを今のタブにしてから除く（帯の選択は、除くと外れるので ShowTab で付け直す）
            _tabList.Select(neighbor)
            RemoveTab(tab)
            ShowTab(neighbor)
        Else
            RemoveTab(tab)
            TabBar.SelectedIndex = _tabList.IndexOf(CurrentTab)
        End If
    End Sub

    ''' <summary>tab を並びと帯から除く（今のタブでないこと）。</summary>
    Private Sub RemoveTab(tab As ExplorerTab)
        Dim index As Integer = _tabList.Remove(tab)
        If index >= 0 Then TabBar.RemoveTabAt(index)
    End Sub

    ''' <summary>
    ''' 今のタブで進んでいる処理（入力の待ち・検索・打ってすぐ Enter の待ち・フォルダの読み込み・アドレスの入力）を取り消し、見えているペインごとに今の
    ''' 表示を履歴の今の項目に、アクティブなペインの検索の条件とフォーカスの場所をタブに残す（ほかのペインの検索の条件は、離れたときに残している。02 §5.1。
    ''' 04 §3）。
    ''' </summary>
    Private Sub SaveCurrentTab()
        Dim active As PaneTab = CurrentTab.ActivePane
        active.LastFocus = FocusedPlace()
        CancelTabWork()
        For Each pane As ExplorerPane In VisiblePanes.ToList()
            SavePaneView(pane)
        Next
        active.SavedSearch = New TabSearchState(SearchBox.Text, _searchMode, SelectedScope, RegexButton.Checked, FullPathButton.Checked)
        TrimSearchViews()
    End Sub

    ''' <summary>ペイン pane の表示を、そのペインの履歴の今の項目に残す（<see cref="SaveCurrentTab"/>）。</summary>
    Private Sub SavePaneView(pane As ExplorerPane)
        Dim history As NavigationHistory(Of HistoryEntry) = PaneTabOf(pane).History
        ' 検索結果・候補の表示を作り直すのを待っている（アクティブでない間に、行を手放した表示へ戻った）なら、履歴の今の項目はそのまま（M4-172 のレビュー）
        If history.Index >= 0 AndAlso pane.TabShown AndAlso pane.PendingSearchView Is Nothing Then
            Dim current As HistoryEntry = history.Current
            Dim view As SearchView = CaptureSearchView(pane)
            If view Is Nothing Then
                history.ReplaceCurrent(New HistoryEntry(current.Path, If(pane.IsShowingResults, current.FocusedName, FocusedEntryName(pane)), Nothing))
            ElseIf current.SearchView IsNot Nothing Then
                history.ReplaceCurrent(New HistoryEntry(current.Path, current.FocusedName, view))
            Else
                ' フォルダの項目の上に検索結果を出していた（フォルダの項目はそのまま、表示をすぐ後ろに入れる。「戻る」でフォルダへ戻れ、進む履歴も残る）
                history.InsertAfterCurrent(New HistoryEntry(current.Path, Nothing, view))
            End If
        End If
    End Sub

    ''' <summary>今のタブで進んでいる処理を取り消す（版の番号を進め、待ちをやめる）。</summary>
    Private Sub CancelTabWork()
        SearchDelayTimer.Stop()
        CancelSearches(ActivePane)
        _searchPending = False
        _searchWaitingForIndex = False
        _searchWaitingForFullText = False
        _openWhenReady = False
        _candidatesVersion += 1
        ' タブを替えるので、すべてのペインの移動と読み込みをやめ、前のタブの表示の知らせと見出しの印を捨てる（M4-172）
        For Each pane As ExplorerPane In _panes
            BumpNavigation(pane)
            If pane.LoadCancellation IsNot Nothing Then pane.LoadCancellation.Cancel()
            pane.PendingHistoryIndex = -1
            pane.PendingNotice = Nothing
            pane.ErrorNotice = Nothing
            pane.HeaderNote = Nothing
        Next
        EndAddressEdit(ActivePane)
    End Sub

    ''' <summary>
    ''' tab を今のタブにして出す（ペインの並べ方を当て、検索の条件を戻し、ペインごとに履歴の今の項目を、戻ると同じ経路で出し直し、最後にフォーカスが
    ''' あった場所へ戻す）。
    ''' </summary>
    Private Sub ShowTab(tab As ExplorerTab)
        _tabList.Select(tab)
        TabBar.SelectedIndex = _tabList.IndexOf(tab)
        ' ペインの並べ方はタブごと（同じ並べ方なら分割の位置を保ち、替われば等分にする。02 §5.1。M4-174）
        ApplyPaneLayout(tab.Layout, equalize:=False)
        UpdatePaneHeaders()
        ' アクティブでないペインの表示を出し直す（検索バー・フォーカスには触れない。M4-174）
        For i As Integer = 0 To tab.Panes.Count - 1
            If i = tab.ActiveIndex Then Continue For
            ShowInactivePane(_panes(i), tab, tab.Panes(i))
        Next
        Dim pane As PaneTab = tab.ActivePane
        Dim saved As TabSearchState = If(pane.SavedSearch, NewTabSearch())
        pane.SavedSearch = Nothing
        ApplyTabSearch(saved)
        Dim entry As HistoryEntry = pane.History.Current
        ' 検索の入力はあるが、表示を残していない（結果を待っていた・索引の読み込み中の知らせ）か、表示の後で条件を替えて結果を出す前に離れたか、検索し直しの
        ' 印があれば、フォルダ（表示）を出した後で、残した条件で検索し直す（M4-179）
        Dim searchAgain As Boolean = Not String.IsNullOrWhiteSpace(saved.Query) AndAlso
                                     (pane.SearchAgain OrElse entry.SearchView Is Nothing OrElse SearchConditionsChanged(saved, entry.SearchView))
        pane.SearchAgain = False
        Dim place As TabFocus = pane.LastFocus
        ' 出すのは、このタブのアクティブなペイン（読み終えるまでにほかのペインをアクティブにしても、続きはこのペインに当てる）
        Dim active As ExplorerPane = ActivePane
        ' 出し終えるまで一覧を空にする（07 §1 の 432。M4-184）。フォーカスは、出し終えた後にも戻す
        BlankPane(active)
        LoadFolder(active, New FolderLoad(entry.Path) With {.HistoryIndex = pane.History.Index, .SelectName = entry.FocusedName, .RestoreView = entry.SearchView, .TabSwitch = True, .Loaded = Sub()
                               If tab IsNot CurrentTab Then Return
                               ' 後ろに開いたときの利用は、出して読み込めてから数える（M4-20・M4-25）
                               If pane.PendingUsage <> NavigationSource.None Then
                                   NoteNavigation(active, entry.Path, pane.PendingUsage)
                                   pane.PendingUsage = NavigationSource.None
                               End If
                               ' 検索バーとフォーカスはアクティブなペインのもの（読み込んでいる間にほかのペインをアクティブにしたら、検索し直すのは
                               ' アクティブにしたとき。M4-172 のレビュー）
                               If searchAgain Then SearchAgainAfterShown(active, saved)
                               If active Is ActivePane Then RestoreFocus(active, place)
                           End Sub, .Failed = Sub(ex) If tab Is CurrentTab Then ShowUnreachableTab(active, entry, searchAgain, saved, place)})
        RestoreFocus(active, place)
        UpdateNavigationButtons(active)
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
    ''' 切り替えたタブのフォルダを読み込めなかった（消えた・切断・アクセス拒否。知らせは LoadFolder がステータスバーに出す）。そのタブの場所の空の一覧を出す
    ''' （検索結果の表示を残していれば、それを出す。戻る・上へ・F5 で続けられる）。履歴はそのまま。place があれば、アクティブなペインのフォーカスをそこへ戻す。
    ''' </summary>
    Private Sub ShowUnreachableTab(pane As ExplorerPane, entry As HistoryEntry, searchAgain As Boolean, search As TabSearchState, place As TabFocus?)
        StopWatching(pane)
        ' 後ろに開いたときの利用は、読み込めなかった表示では数えない
        PaneTabOf(pane).PendingUsage = NavigationSource.None
        ' zip の中らしい場所（名前が .zip の要素がある）なら、zip の中として扱う（読めていないので、ファイルに触れずに名前で決める。zip の中で使えない
        ' 操作を、シェル・OS に渡さないため。02 §5.6。M4-106）
        pane.Archive = Core.Archives.ArchivePath.TrySplit(entry.Path, Function(candidate) True)
        If pane.ArchiveCatalog IsNot Nothing Then ReleaseZipSearchIndexOf(pane.ArchiveCatalog)
        pane.ArchiveCatalog = Nothing
        ' 出し終えたとしてから出す（見出しの「（読み込み中）」を消す）
        pane.TabShown = True
        ShowContents(pane, New FolderContents(entry.Path, New List(Of FileEntry)()), keepMessage:=True)
        ' 検索結果の表示を残していれば出し、条件を替えて離れていたなら、その後で残した条件で検索し直す（読み込めたときと同じ。M4-179 のタスクのレビュー）
        If entry.SearchView IsNot Nothing Then RestoreSearchView(pane, entry.SearchView)
        If searchAgain Then SearchAgainAfterShown(pane, search)
        UpdateNavigationButtons(pane)
        If pane Is ActivePane AndAlso place.HasValue Then RestoreFocus(pane, place.Value)
    End Sub

    ''' <summary>
    ''' 出し直している途中のペイン pane（タブの表示を出し終えていない）の読み込みが失敗した（出し終える前にほかの場所へ移り、そこを読み込めなかったなど）。
    ''' タブを読み込めなかったときと同じく、履歴の今の項目の空の一覧を出して、出し終えたとする（フォーカスは替えない。07 §1 の 432。M4-184）。
    ''' 離れる前の条件では検索し直さない（ほかの場所へ移ったのは利用者が新しく選んだことなので、そちらを先にする。読み込めたときも同じ。M4-186）。
    ''' </summary>
    Private Sub ShowUnshownPane(pane As ExplorerPane)
        If pane.TabShown OrElse Not VisiblePanes.Contains(pane) OrElse PaneTabOf(pane).History.Index < 0 Then Return
        ShowUnreachableTab(pane, PaneTabOf(pane).History.Current, False, Nothing, Nothing)
    End Sub

    ''' <summary>
    ''' 出し直したペイン pane で、離れたときに残していた条件 search（入力・モード・範囲・ボタン）で検索し直す（タブを出した後）。アクティブなペインなら今、
    ''' そうでなければ、条件をペインに残して印を付け、アクティブにしたときに検索し直す（検索結果をやめたときと、履歴の表示を出したときに条件が替わるので、
    ''' 戻し直す。M4-172・M4-174・M4-179）。
    ''' </summary>
    Private Sub SearchAgainAfterShown(pane As ExplorerPane, search As TabSearchState)
        If pane Is ActivePane Then
            ApplyTabSearch(search)
            RunSearch(pane)
            Return
        End If
        PaneTabOf(pane).SavedSearch = search
        PaneTabOf(pane).SearchAgain = True
    End Sub

    ''' <summary>
    ''' 離れたときに残した検索の条件 saved が、履歴の表示 view を作ったときの条件と違うか（検索結果を出した後で条件を替え、新しい結果を出す前に離れた。
    ''' 候補表示なら、入力があれば違う〔入力して、結果を出す前に離れた〕。M4-179）。
    ''' </summary>
    Private Shared Function SearchConditionsChanged(saved As TabSearchState, view As SearchView) As Boolean
        If view.Candidates Then Return Not String.IsNullOrWhiteSpace(saved.Query)
        Return Not String.Equals(saved.Query, view.Query, StringComparison.Ordinal) OrElse saved.Mode <> view.Mode OrElse
               (view.ScopeIndex >= 0 AndAlso CInt(saved.Scope) <> view.ScopeIndex) OrElse saved.Regex <> view.Regex OrElse saved.FullPath <> view.FullPath
    End Function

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

    ''' <summary>
    ''' タブで最後にフォーカスがあった場所へ戻す（アドレスの入力は続けないので一覧。プレビュー・サイドバー〔M4-88〕を出していなければ一覧）。
    ''' </summary>
    Private Sub RestoreFocus(pane As ExplorerPane, place As TabFocus)
        Select Case place
            Case TabFocus.SearchBox
                SearchBox.Focus()
            Case TabFocus.Sidebar
                If SidebarVisible Then SidebarTree.Focus() Else pane.List.Focus()
            Case TabFocus.Preview
                If PreviewView.Visible AndAlso _previewReady Then PreviewView.Focus() Else pane.List.Focus()
            Case Else
                pane.List.Focus()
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
        _tabList.Reorder(TabBar.Tabs.Select(Function(item) DirectCast(item.Tag, ExplorerTab)))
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
        CloseOtherTabsMenuItem.Enabled = _tabList.Count > 1
        CloseTabsToRightMenuItem.Enabled = _tabList.RightOf(_menuTab).Count > 0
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
        If keep Is Nothing OrElse Not _tabList.Contains(keep) OrElse IsRenaming() Then Return
        If keep IsNot CurrentTab Then SwitchToTab(keep)
        If keep IsNot CurrentTab Then Return
        For Each tab As ExplorerTab In _tabList.OthersOf(keep)
            RemoveTab(tab)
        Next
        TabBar.SelectedIndex = _tabList.IndexOf(CurrentTab)
    End Sub

    ''' <summary>anchor より右のタブを閉じる（今のタブが右にあれば、先に anchor へ切り替える）。</summary>
    Private Sub CloseTabsToRight(anchor As ExplorerTab)
        If Not _tabList.Contains(anchor) OrElse IsRenaming() Then Return
        Dim closing As List(Of ExplorerTab) = _tabList.RightOf(anchor)
        If closing.Count = 0 Then Return
        If closing.Contains(CurrentTab) Then SwitchToTab(anchor)
        If closing.Contains(CurrentTab) Then Return
        For Each tab As ExplorerTab In closing
            RemoveTab(tab)
        Next
        TabBar.SelectedIndex = _tabList.IndexOf(CurrentTab)
    End Sub

    ''' <summary>
    ''' source を複製して、すぐ右に入れて出す（表示・戻る／進むの履歴・検索の条件をすべて写す。02 §5.1）。今のタブなら、今の表示と条件を先に残してから写す。
    ''' </summary>
    Private Sub DuplicateTab(source As ExplorerTab)
        If source Is Nothing OrElse Not _tabList.Contains(source) OrElse IsRenaming() Then Return
        If source Is CurrentTab Then SaveCurrentTab()
        Dim copy As ExplorerTab = source.Duplicate()
        Dim index As Integer = _tabList.InsertAfter(source, copy)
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
    ''' エクスプローラのタブ 1 つの状態（02 §5.1）。ペインの並べ方、ペインごとの状態（<see cref="PaneTab"/>）の並びと、アクティブなペインの位置
    ''' （M4-165・M4-174）。
    ''' </summary>
    Private NotInheritable Class ExplorerTab

        ''' <summary>first は最初のペインの状態（Nothing なら空の状態）。</summary>
        Friend Sub New(Optional first As PaneTab = Nothing)
            Panes.Add(If(first, New PaneTab()))
        End Sub

        ''' <summary>ペインごとの状態（左〔上〕から順。1 つ以上）。</summary>
        Friend ReadOnly Property Panes As New List(Of PaneTab)()

        ''' <summary>アクティブなペインの位置（<see cref="Panes"/> の添え字）。</summary>
        Friend Property ActiveIndex As Integer

        ''' <summary>ペインの並べ方（ペインの数は <see cref="Panes"/> の数と同じ。M4-174）。</summary>
        Friend Property Layout As Core.Settings.PaneLayout = Core.Settings.PaneLayout.One

        ''' <summary>アクティブなペインの状態。</summary>
        Friend ReadOnly Property ActivePane As PaneTab
            Get
                Return Panes(ActiveIndex)
            End Get
        End Property

        ''' <summary>複製（並べ方・ペインごとの状態とアクティブなペインの位置を写す。M4-21）。</summary>
        Friend Function Duplicate() As ExplorerTab
            Dim copy As New ExplorerTab(Panes(0).Duplicate())
            For i As Integer = 1 To Panes.Count - 1
                copy.Panes.Add(Panes(i).Duplicate())
            Next
            copy.Layout = Layout
            copy.ActiveIndex = ActiveIndex
            Return copy
        End Function

    End Class

    ''' <summary>
    ''' タブの中の、ペイン 1 つの状態（02 §5.1。M4-165）。戻る／進むの履歴（今の項目が今の表示）と、後ろにある間の検索の条件・最後にフォーカスがあった場所。
    ''' </summary>
    Private NotInheritable Class PaneTab

        ''' <summary>戻る／進むの履歴（M1-16）。履歴は移動に成功したときだけ進める。</summary>
        Friend ReadOnly Property History As New NavigationHistory(Of HistoryEntry)()

        ''' <summary>後ろにある間の検索の条件（今のタブのアクティブなペインなら Nothing）。</summary>
        Friend Property SavedSearch As TabSearchState

        ''' <summary>最後にフォーカスがあった場所。</summary>
        Friend Property LastFocus As TabFocus = TabFocus.List

        ''' <summary>後ろに開いたタブの、出したときに数える利用（開いた元の種類。3 秒の決まりのもの。なければ None。M4-20）。</summary>
        Friend Property PendingUsage As NavigationSource = NavigationSource.None

        ''' <summary>
        ''' アクティブでない間に、検索し直しが要るようになった（範囲が「このフォルダ以下・直下」の結果で下のフォルダが替わった・結果を出す前に離れた）。
        ''' アクティブにしたときに、残した検索の条件で検索し直す（02 §5.1。M4-172）。
        ''' </summary>
        Friend Property SearchAgain As Boolean

        ''' <summary>
        ''' 複製（履歴・検索の条件・最後のフォーカスの場所・検索し直しの印を写す。検索結果の表示は、行を手放しても互いに響かないよう別の入れ物にする。M4-21）。
        ''' </summary>
        Friend Function Duplicate() As PaneTab
            Dim copy As New PaneTab()
            For i As Integer = 0 To History.Count - 1
                Dim entry As HistoryEntry = History(i)
                copy.History.Visit(New HistoryEntry(entry.Path, entry.FocusedName, If(entry.SearchView Is Nothing, Nothing, entry.SearchView.Copy())))
            Next
            If History.Index >= 0 Then copy.History.MoveTo(History.Index)
            copy.SavedSearch = SavedSearch
            copy.LastFocus = LastFocus
            copy.SearchAgain = SearchAgain
            Return copy
        End Function

    End Class

End Class
