Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Tabs

' エクスプローラウィンドウの、表示中のフォルダかその祖先の名前を変える・移す・消すときの扱い（02 §4.1。M4-159）: その前に一覧とプレビューの変更の監視を
' 外し（見張っていると、Windows が祖先の名前の変更・移動・削除を断る）、終えたら表示を移す（名前を変えた・移したら新しいパスの同じ場所へ、消したら消した
' フォルダの親へ。標準エクスプローラと同じ。履歴は足さずに今の項目を差し替える）。移さなければ、外した監視を張り直す。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' 名前を変える・移す・消す途中の項目のうち、表示中の場所・監視しているフォルダのそのものか祖先のもの（重なってもよい。その間は、その下に一覧とプレビューの
    ''' 監視を張らない）。
    ''' </summary>
    Private ReadOnly _relocating As New List(Of String)()

    ''' <summary>名前を変えた・移した・消した後に、表示を移すかを確かめている数（その間は、ファイル操作の後の読み直しをしない。移す先を読むため）。</summary>
    Private _relocationFollows As Integer

    ''' <summary>place が、名前を変える・移す・消す途中の項目そのものか、その配下か。</summary>
    Private Function IsRelocating(place As String) As Boolean
        If String.IsNullOrEmpty(place) Then Return False
        Return _relocating.Any(Function(path) FolderPath.IsSameOrUnder(place, path))
    End Function

    ''' <summary>
    ''' 名前を変える・移す・消す前に呼ぶ（ドラッグで渡す前も）。paths のうち、表示中の場所（zip の中なら zip の中の場所）・一覧の監視・プレビューの監視の
    ''' しているフォルダの、そのものか祖先のものを覚え、当たった監視を外す。当たらなければ Nothing（終えたら <see cref="EndRelocation"/> に渡す）。
    ''' </summary>
    Private Function BeginRelocation(paths As IEnumerable(Of String)) As List(Of String)
        ' 見えているペインのどれかの場所（タブを出し直している途中は、履歴の今の項目。M4-184）・監視（M4-172）
        Dim watched As New List(Of String)()
        For Each pane As ExplorerPane In VisiblePanes
            Dim place As String = PaneFolder(pane)
            If Not String.IsNullOrEmpty(place) Then watched.Add(place)
            If pane.WatchedPath IsNot Nothing Then watched.Add(pane.WatchedPath)
        Next
        Dim previewFolder As String = If(_previewReload Is Nothing, Nothing, _previewReload.Folder)
        If previewFolder IsNot Nothing Then watched.Add(previewFolder)
        Dim held As List(Of String) = paths.Where(Function(path) path IsNot Nothing AndAlso watched.Any(Function(place) FolderPath.IsSameOrUnder(place, path))).ToList()
        If held.Count = 0 Then Return Nothing
        _relocating.AddRange(held)
        ' プレビューの監視は、外したら張り直さない（検索結果で次に項目を選んだときに張る。WatchPreview）
        For Each pane As ExplorerPane In VisiblePanes
            If pane.WatchedPath Is Nothing OrElse Not IsRelocating(pane.WatchedPath) Then Continue For
            AppServices.Log.Write(LogLevel.Info, "表示中のフォルダかその祖先の名前を変える・移す・消すので、一覧の変更の監視を外す: " & String.Join(", ", held))
            StopWatching(pane)
        Next
        If previewFolder IsNot Nothing AndAlso IsRelocating(previewFolder) Then _previewReload.StopWatching()
        Return held
    End Function

    ''' <summary>
    ''' <see cref="BeginRelocation"/> で覚えた held を外す（Nothing なら何もしない）。rewatch なら、外した監視を張り直す（外している間の変化も映すので、表示中の場所を
    ''' 読み直す。読めなければ、今までどおり残っている上のフォルダへ移る）。
    ''' </summary>
    Private Sub EndRelocation(held As List(Of String), rewatch As Boolean)
        If held Is Nothing Then Return
        For Each path As String In held
            _relocating.Remove(path)
        Next
        If rewatch Then RewatchAfterRelocation()
    End Sub

    ''' <summary>外していた一覧の監視を、見えているペインごとに張り直す（M4-172）。</summary>
    Private Sub RewatchAfterRelocation()
        If IsDisposed Then Return
        For Each pane As ExplorerPane In VisiblePanes.ToList()
            RewatchPaneAfterRelocation(pane)
        Next
    End Sub

    ''' <summary>外していたペイン pane の一覧の監視を張り直す（表示中の場所を読み直す。ほかの名前の変更・移動・削除の途中なら、それを終えたときに張り直す）。</summary>
    Private Sub RewatchPaneAfterRelocation(pane As ExplorerPane)
        If IsDisposed OrElse pane.FolderWatcher IsNot Nothing OrElse pane.WatchedPath IsNot Nothing Then Return
        Dim current As String = pane.Contents.Path
        ' ドライブの一覧は、監視しないので張り直さない（02 §5.7。M4-276）
        If String.IsNullOrEmpty(current) OrElse IsRelocating(current) OrElse DriveListLocation.IsPath(current) Then Return
        LoadFolder(pane, New FolderLoad(current) With {.Refresh = True})
    End Sub

    ''' <summary>
    ''' 名前を変え終えた・移し終えた・消し終えた（取り消し・失敗でも）ときに呼ぶ。held を外し、changes（元のパス → 新しいパス。消したなら Nothing）のうち、表示中の
    ''' 場所かその祖先で、もう元の場所にないものがあれば、表示を移す（<see cref="FollowRelocatedFolder"/>）。移さなければ、外した監視を張り直す。held が Nothing
    ''' （表示中の場所に関わらない）なら何もしない。確かめは UI スレッドの外で行い、その間は、ファイル操作の後の読み直しをしない（呼び出し元は、このすぐ後に
    ''' <see cref="AfterFileOperation"/> を呼んでよい）。
    ''' </summary>
    Private Async Sub FollowRelocation(held As List(Of String), changes As IEnumerable(Of KeyValuePair(Of String, String)))
        If held Is Nothing Then Return
        EndRelocation(held, rewatch:=False)
        _relocationFollows += 1
        Try
            ' 呼び出し元が続けて呼ぶ AfterFileOperation の後で読む（表示を移さず、すぐ張り直すときも、読み直しが 2 回にならないように）
            Await Task.Yield()
            If IsDisposed Then Return
            ' 見えているペインごとに見る（M4-172。タブを出し直している途中のペインは、履歴の今の項目。M4-184）
            Dim panes As List(Of ExplorerPane) = VisiblePanes.ToList()
            Dim currents As List(Of String) = panes.Select(Function(shown) PaneFolder(shown)).ToList()
            Dim candidates As List(Of KeyValuePair(Of String, String)) =
                changes.Where(Function(change) change.Key IsNot Nothing AndAlso
                                               currents.Any(Function(current) Not String.IsNullOrEmpty(current) AndAlso FolderPath.IsSameOrUnder(current, change.Key))).ToList()
            Dim gone As New List(Of KeyValuePair(Of String, String))()
            If candidates.Count > 0 Then
                ' もう元の場所にないものだけ（取り消した・失敗した・上書きの確かめで飛ばした項目は、元の場所に残る）
                gone = Await Task.Run(Function() candidates.Where(Function(change) Not ItemExists(change.Key)).ToList())
                If IsDisposed Then Return
            End If
            For index As Integer = 0 To panes.Count - 1
                Dim pane As ExplorerPane = panes(index)
                Dim current As String = currents(index)
                Dim destination As String = Nothing
                ' 確かめている間にほかへ移った・ペインを閉じたら、移さない
                If VisiblePanes.Contains(pane) AndAlso Not String.IsNullOrEmpty(current) AndAlso String.Equals(current, PaneFolder(pane), StringComparison.OrdinalIgnoreCase) Then
                    Dim mine As List(Of KeyValuePair(Of String, String)) = gone.Where(Function(change) FolderPath.IsSameOrUnder(current, change.Key)).ToList()
                    If mine.Count > 0 Then
                        ' いちばん外側の変更で移す（入れ子の変更が一緒に来たとき）
                        Dim change As KeyValuePair(Of String, String) = mine.OrderBy(Function(item) FolderPath.Normalize(item.Key).Length).First()
                        destination = If(change.Value Is Nothing, FolderPath.GetParent(change.Key), FolderPath.Relocate(current, change.Key, change.Value))
                    End If
                End If
                If Not VisiblePanes.Contains(pane) Then Continue For
                If destination IsNot Nothing Then
                    FollowRelocatedFolder(pane, current, destination)
                Else
                    RewatchPaneAfterRelocation(pane)
                End If
            Next
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）。監視は張り直しておく
            AppServices.Log.Write(LogLevel.Error, "名前を変えた・移した・消したフォルダの後で、表示を移せなかった", ex)
            If Not IsDisposed Then RewatchAfterRelocation()
        Finally
            _relocationFollows -= 1
        End Try
    End Sub

    ''' <summary>
    ''' 表示を current から destination へ移す（名前を変えた・移した・消したフォルダの中を表示していた。02 §4.1）。履歴は足さずに今の項目を差し替え、利用には
    ''' 数えない。フォルダ表示では、フォーカスのあった項目を選ぶ（名前を変えた・移したときは、同じ項目がある）。検索結果・候補を出しているときは、一覧はその
    ''' ままで、表示中のフォルダだけを替える。タブを出し直している途中のペインは、差し替えた履歴の今の項目を、戻ると同じ経路で出し直す（M4-184）。
    ''' </summary>
    Private Sub FollowRelocatedFolder(pane As ExplorerPane, current As String, destination As String)
        AppServices.Log.Write(LogLevel.Info, "表示中のフォルダかその祖先の名前を変えた・移した・消したので、表示を移す: " & current & " → " & destination)
        Dim history As NavigationHistory(Of HistoryEntry) = PaneTabOf(pane).History
        If history.Index >= 0 Then
            Dim entry As HistoryEntry = history.Current
            history.ReplaceCurrent(New HistoryEntry(destination, entry.FocusedName, entry.SearchView))
        End If
        If Not pane.TabShown AndAlso history.Index >= 0 Then
            Dim entry As HistoryEntry = history.Current
            LoadFolder(pane, New FolderLoad(destination) With {.HistoryIndex = history.Index, .SelectName = entry.FocusedName, .RestoreView = entry.SearchView})
        ElseIf pane.IsShowingResults Then
            LoadFolder(pane, New FolderLoad(destination) With {.Refresh = True})
        Else
            LoadFolder(pane, New FolderLoad(destination) With {.SelectName = pane.FocusedEntryName()})
        End If
    End Sub

End Class
