Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Tabs
Imports MarkdownExplorer.Platform

' 読むのに時間のかかるフォルダは、読めた分から一覧に出す（02 §5.2。M4-385）
Partial Public Class ExplorerForm

    ''' <summary>
    ''' 利用者の移動で始めたフォルダの読み込み 1 回の、途中経過（<see cref="LoadFolder"/> が作る。UI スレッドだけで使う）。途中の中身が届いたら、初めはその
    ''' フォルダに移り、続きは一覧に項目を足す。
    ''' </summary>
    Private NotInheritable Class ProgressiveLoad

        Friend Pane As ExplorerPane
        Friend Request As FolderLoad
        Friend Cancellation As Threading.CancellationToken
        Friend ResultsAtStart As Boolean
        Friend ResultsGenerationAtStart As Integer
        Friend Watch As Stopwatch

        ''' <summary>途中の中身でそのフォルダに移った。</summary>
        Friend Shown As Boolean

        ''' <summary>読み終えた・失敗した（この後に届いた途中の中身は捨てる）。</summary>
        Friend Finished As Boolean

        ''' <summary>届いた途中の中身の番号（並べ替えを待つ間に次が届いたら、古いほうを捨てる）。</summary>
        Friend Sequence As Integer

    End Class

    Private Const PartialSearchNotice As String = "読み込み中のフォルダは、読めた分から探しています（読み終えたら探し直します）"
    Private Const LoadingRefusalNotice As String = "フォルダを読み込み中なので、この操作はまだできません"
    Private Const LoadingReloadNotice As String = "フォルダを読み込み中です（読み終えた後に読み直します）"

    ''' <summary>
    ''' 途中まで出している pane の一覧には、表示中のフォルダを書き換える操作をしない（02 §5.2。読み終えるまで、結果が一覧に出ないため）。断るなら知らせて
    ''' True。検索結果・候補の行への操作は断らない。
    ''' </summary>
    Private Function RefuseWhileLoading(pane As ExplorerPane) As Boolean
        If Not pane.ContentsIncomplete OrElse pane.IsShowingResults Then Return False
        MessageLabel.PlainText = LoadingRefusalNotice
        Return True
    End Function

    ''' <summary>
    ''' pane の一覧をマウスで操作している途中か（ボタンを押している・押してからダブルクリックの時間内）。その間は行を動かさない（押した項目と違う項目が
    ''' 開く・動くのを防ぐ）。
    ''' </summary>
    Private Shared Function IsPointerBusy(pane As ExplorerPane) As Boolean
        Return MouseButtons <> MouseButtons.None OrElse
               (pane.SinceMouseDown IsNot Nothing AndAlso pane.SinceMouseDown.ElapsedMilliseconds <= SystemInformation.DoubleClickTime)
    End Function

    Private Sub ItemList_MouseDownForLoading(sender As Object, e As MouseEventArgs) Handles ItemList1.MouseDown, ItemList2.MouseDown, ItemList3.MouseDown
        PaneOf(sender).SinceMouseDown = Stopwatch.StartNew()
    End Sub

    ''' <summary>load の途中の中身を受け取る知らせ（<see cref="FolderContents.Load"/> に渡す。UI スレッドで作る）。</summary>
    Private Function ListingProgressFor(load As ProgressiveLoad) As ListingProgress
        Dim poster As IProgress(Of FolderContents) = New Progress(Of FolderContents)(Sub(contents) ShowPartialFolder(load, contents))
        Return New ListingProgress(Sub(contents) poster.Report(contents))
    End Function

    Private Function IsEnded(load As ProgressiveLoad) As Boolean
        Return load.Finished OrElse load.Cancellation.IsCancellationRequested OrElse IsDisposed
    End Function

    ''' <summary>読んでいる途中の中身 contents（名前の順）を出す。</summary>
    Private Async Sub ShowPartialFolder(load As ProgressiveLoad, contents As FolderContents)
        If IsEnded(load) Then Return
        load.Sequence += 1
        Dim sequence As Integer = load.Sequence
        Dim pane As ExplorerPane = load.Pane
        Try
            Dim column As SortColumn = pane.SortBy
            Dim descending As Boolean = pane.SortDescending
            If column <> SortColumn.Name OrElse descending Then contents = Await SortAsync(contents, column, descending)
            ' 名前の編集中・右クリックメニューの間・マウスで操作している途中は一覧を替えない（次の知らせか、読み終えたときに出す）
            If IsEnded(load) OrElse sequence <> load.Sequence OrElse IsRenaming() OrElse _showingContextMenu OrElse (load.Shown AndAlso IsPointerBusy(pane)) Then Return
            ' 並べ替えを待つ間に並べ方を替えていたら、次の知らせで出す
            If column <> pane.SortBy OrElse descending <> pane.SortDescending Then Return
            If Not load.Shown Then
                load.Shown = True
                load.Request.ShownPartially = True
                AppServices.Reachability.Record(load.Request.Path)
                ShowLoadedFolder(pane, load.Request, New LoadedLocation(contents, Nothing, Nothing), contents, column, descending, load.ResultsAtStart,
                                 load.ResultsGenerationAtStart, load.Watch, partialList:=True)
            Else
                UpdateIncompleteList(pane, contents)
                ShowLoadingProgress(pane)
            End If
        Catch ex As Exception
            ' 想定外。読み込みは続ける（読み終えたときに出す）
            AppServices.Log.Write(LogLevel.Error, "読み込み中のフォルダの表示で想定外のエラー: " & load.Request.Path, ex)
        End Try
    End Sub

    ''' <summary>読み込み中の間だけの知らせを消す（「ここまでに読めた項目を選びました」は、全部は選ばれていないわけなので残す）。</summary>
    Private Sub ClearLoadingNotice()
        Select Case MessageLabel.PlainText
            Case PartialSearchNotice, LoadingRefusalNotice, LoadingReloadNotice
                MessageLabel.PlainText = ""
        End Select
    End Sub

    ''' <summary>ステータスバーの件数の所に、読み込み中の件数を出す（検索結果を出している間は、検索結果の件数のまま）。</summary>
    Private Sub ShowLoadingProgress(pane As ExplorerPane)
        If Not pane.IsShowingResults Then ShowCount(pane, String.Format("読み込み中… {0:N0} 個の項目", pane.RowCount))
    End Sub

    ''' <summary>
    ''' 途中まで出している一覧を contents に替える。選択とフォーカスは同じ項目に残す。一番上を見ていれば先頭のまま、下を見ていれば一番上の項目を保つ
    ''' （上に項目が入っても、見ている所が流れないように）。
    ''' </summary>
    Private Sub UpdateIncompleteList(pane As ExplorerPane, contents As FolderContents)
        If pane.IsShowingResults Then
            ' 一覧は検索結果のまま。表示中のフォルダの中身だけを替える（検索結果をやめたら、これを出す）
            pane.Contents = contents
            Return
        End If
        Dim view As ListViewState = pane.CaptureListViewState()
        Dim atTop As Boolean = view.TopName Is Nothing OrElse String.Equals(view.TopName, pane.RowKeyAt(0), StringComparison.OrdinalIgnoreCase)
        If atTop Then view.TopName = Nothing
        ' Shift+クリックの範囲の起点も、同じ項目に残す（起点は行の番号なので、上に項目が入るとずれる）
        Dim markKey As String = pane.RowKeyAt(NativeMethods.GetListViewSelectionMark(pane.List.Handle))
        pane.List.BeginUpdate()
        Try
            pane.List.SelectedIndices.Clear()
            pane.Contents = contents
            pane.List.VirtualListSize = pane.RowCount
            pane.RestoreListViewState(view)
            Dim mark As Integer = pane.IndexOfRowKey(markKey)
            If mark >= 0 Then NativeMethods.SetListViewSelectionMark(pane.List.Handle, mark)
        Finally
            pane.List.EndUpdate()
        End Try
        pane.List.Invalidate()
        ' 移ったときに選ぶ項目（来た道のフォルダなど）がまだ出ていなかったら、出たときに選ぶ。その前に利用者が選ぶか、下へ動かしたら、やめる
        If pane.SelectWhenLoaded IsNot Nothing Then
            If pane.List.SelectedIndices.Count > 0 OrElse Not atTop OrElse pane.SelectEntry(pane.SelectWhenLoaded) Then pane.SelectWhenLoaded = Nothing
        End If
        If pane Is ActivePane Then ScheduleSelectionUpdate()
    End Sub

    ''' <summary>途中まで出していたフォルダを読み終えた。全部を出して、読み終えてからする処理をする。</summary>
    Private Sub CompleteProgressiveLoad(load As ProgressiveLoad, contents As FolderContents, column As SortColumn, descending As Boolean)
        Dim pane As ExplorerPane = load.Pane
        Dim changed As Boolean = pane.ChangedWhileLoading
        UpdateIncompleteList(pane, contents)
        pane.ClearIncomplete()
        If Not pane.IsShowingResults Then ShowCount(pane, String.Format("{0:N0} 個の項目", pane.RowCount))
        pane.HeaderNote = Nothing
        UpdateTabTitle(pane)
        ClearLoadingNotice()
        ' 読み込み中にアクティブにしたペインの知らせ
        ShowPendingNotice(pane)
        ' 途中の中身から作った検索結果は、全部の中身で探し直す
        If pane.IsShowingResults AndAlso pane.ResultsFromPartialListing AndAlso Not pane.ShowingCandidates Then SearchPartialResultsAgain(pane)
        If column <> pane.SortBy OrElse descending <> pane.SortDescending Then ResortCurrent(pane)
        FinishShownFolder(pane, load.Request, contents, load.Watch, "（読めた分から出した）")
        ' 読んでいる間に変更・読み直しの頼みがあったら、読み直す
        If changed Then ScheduleRefresh(pane, Nothing)
    End Sub

    ''' <summary>読み込み中の一覧から作った検索結果を、探し直す（アクティブでないペインは、アクティブにしたときに）。</summary>
    Private Sub SearchPartialResultsAgain(pane As ExplorerPane)
        If pane Is ActivePane Then RunSearch(pane) Else PaneTabOf(pane).SearchAgain = True
    End Sub

    ''' <summary>
    ''' タブを出し直した読み込み request の続きで、残した条件 saved で検索し直す。途中の一覧で出した後に、利用者が検索の入力を打ち替えていたら、
    ''' 残した条件で上書きしない（M4-385）。
    ''' </summary>
    Private Sub SearchAgainAfterLoad(pane As ExplorerPane, request As FolderLoad, saved As TabSearchState)
        If request.ShownPartially Then
            Dim current As String = If(pane Is ActivePane, SearchBox.Text, PaneTabOf(pane).SavedSearch?.Query)
            If current <> saved.Query Then Return
        End If
        SearchAgainAfterShown(pane, saved)
    End Sub

    ''' <summary>読み切れなかったフォルダの一覧に、「途中まで」の印を付ける（ペインの見出しと件数）。</summary>
    Private Sub ShowAsPartial(pane As ExplorerPane)
        pane.HeaderNote = If(pane Is ActivePane, Nothing, "（途中まで）")
        UpdateTabTitle(pane)
        If Not pane.IsShowingResults Then ShowCount(pane, String.Format("{0:N0} 個の項目（途中まで）", pane.RowCount))
    End Sub

    ''' <summary>
    ''' 途中の一覧のまま、読み込みが何も残っていない（読み直しも失敗した・取り消した）ので、途中の状態を終える。件数には「途中まで」を付ける。
    ''' </summary>
    Private Sub EndAbandonedIncompleteLoad(pane As ExplorerPane)
        pane.ClearIncomplete()
        If Not IsDisposed Then ShowAsPartial(pane)
    End Sub

    ''' <summary>途中まで出したフォルダを読み切れなかった（切断など）。一覧は読めた分のまま知らせる。</summary>
    Private Sub ReportIncompleteLoad(load As ProgressiveLoad, level As LogLevel, ex As Exception)
        Dim pane As ExplorerPane = load.Pane
        pane.ClearIncomplete()
        AppServices.Log.Write(level, "フォルダを途中までしか読めなかった: " & load.Request.Path, ex)
        ' タブの切り替えの続き（残した条件の検索し直し）は、読めた分に対して行う
        If load.Request.TabSwitch AndAlso load.Request.Loaded IsNot Nothing Then load.Request.Loaded.Invoke()
        Dim message As String = "途中までしか読めませんでした: " & load.Request.Path & "（" & ex.Message & "）"
        If pane Is ActivePane Then MessageLabel.PlainText = message Else pane.ErrorNotice = message
        ShowAsPartial(pane)
        ' 読んでいる途中でフォルダが消えたら、残っている上のフォルダへ移る（表示中のフォルダが消えたときと同じ）
        If TypeOf ex Is IO.DirectoryNotFoundException Then NavigateToExistingAncestor(pane, load.Request.Path)
    End Sub

End Class
