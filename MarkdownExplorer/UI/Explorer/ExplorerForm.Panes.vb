Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Tabs

' エクスプローラウィンドウのペインを並べる処理（02 §5.1、03 §1.5、04 §3。M4-173〜）: アクティブなペインの切り替え。XML コメントは ExplorerForm.vb の側に
' だけ書く（部分クラスでは 1 つだけ）。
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

End Class
