Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの検索（02 §3、03 §1.2。M1-84〜）。検索ボックスの入力から名前検索を走らせ、結果を受け取る。
' 検索は NameSearchRunner がバックグラウンドで索引の読み取りのロックの中で行い、ここでは UI スレッドで始め・受け取る
' （受け取ったら、今の検索かを確かめてから使う）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>名前検索を走らせるもの（索引の置き場所ごと。置き場所が替わったら作り直す）と、その置き場所。</summary>
    Private _searchRunner As NameSearchRunner
    Private _searchStore As IndexStore

    ''' <summary>索引の読み込みを待っている入力があるか（読み込みが終わったら同じクエリで検索する。02 §3.1）。</summary>
    Private _searchWaitingForIndex As Boolean

    ''' <summary>
    ''' 利用実績・ピンの写し（02 §3.7 のグループ 1。<see cref="QuickAccessRanking.GetSnapshot"/>）。作るときにデータベースを読むので、
    ''' UI スレッドの外で作っておき、検索ではそのときある写しを使う（Volatile で読み書きする）。
    ''' </summary>
    Private _quickAccessSnapshot As QuickAccessSnapshot

    ''' <summary>写しを作り直している最中なら 1。</summary>
    Private _quickAccessRefreshing As Integer

    ''' <summary>
    ''' 写しを作れなかった時刻（Stopwatch の Ticks。0 なら失敗していない）。失敗が続くときは、しばらく頼み直さず、記録も最初の 1 回だけにする
    ''' （入力のたびにデータベースを読み直し、ログを膨らませないため）。
    ''' </summary>
    Private _quickAccessFailedAt As Long

    ''' <summary>写しを作れなかった後、頼み直すまで待つ時間。</summary>
    Private Shared ReadOnly QuickAccessRetryInterval As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>検索をやめた（ウィンドウを閉じた）。閉じた後に届いた呼び出しでは検索しない。</summary>
    Private _searchStopped As Boolean

    ''' <summary>ステータスバーの知らせが、検索のもの（件数・読み込み中など）か。クエリを消したときに、検索のものだけを消すため。</summary>
    Private _showingSearchMessage As Boolean

    ''' <summary>検索モード（02 §3.2。M1-84a）。本文（全文検索）は M3 で足す。</summary>
    Private _searchMode As SearchMode = SearchMode.All

    ''' <summary>一覧に出している検索結果の行（フォルダ表示のときは Nothing。M1-85）。</summary>
    Private _resultRows As List(Of SearchResultRow)

    ''' <summary>検索ボックスの入力をコードで変えている間は True（その変化では検索しない）。</summary>
    Private _suppressSearch As Boolean

    ''' <summary>検索結果を出している間に、表示中のフォルダが変わった（フォルダ表示に戻ったら読み直す。M1-85）。</summary>
    Private _folderRefreshPending As Boolean

    ''' <summary>場所の列の、列の幅の表（_logicalColumnWidths）での位置（デザイナで最後に置いた列。フォルダ表示では一覧から外す）。</summary>
    Private _locationColumnIndex As Integer = -1

    ''' <summary>一致箇所を強調する太字（一覧のフォントから作る。DPI が変わってフォントが替わったら作り直す）。</summary>
    Private _boldListFont As Font
    Private _boldListFontBase As Font

    ''' <summary>検索結果の並べ方（関連度順か、列の順。M1-85a）。検索結果の表示をやめたら関連度順に戻す。</summary>
    Private _resultSortColumn As SearchSortColumn = SearchSortColumn.Relevance
    Private _resultSortDescending As Boolean

    ''' <summary>検索結果に入った回数（検索結果に入る前に始めたフォルダの読み込みを見分ける。M1-85）。</summary>
    Private _resultsGeneration As Integer

    ''' <summary>検索結果を出しているか（M1-85）。</summary>
    Private ReadOnly Property IsShowingResults As Boolean
        Get
            Return _resultRows IsNot Nothing
        End Get
    End Property

    ''' <summary>検索を使い始める（ウィンドウを開いたとき）。</summary>
    Private Sub StartSearch()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then AddHandler service.Loaded, AddressOf IndexService_Loaded
        ' 最後に使ったモードで始める（02 §3.2 の「前回のモード」。M1-84b）
        ShowSearchMode(AppServices.Settings.Search.LastMode)
        ' 場所の列は、検索結果のときだけ出す（列の幅の表での位置は、デザイナの並びのまま覚えておく）
        _locationColumnIndex = ItemList.Columns.IndexOf(LocationColumn)
        ItemList.Columns.Remove(LocationColumn)
        RefreshQuickAccessSnapshot()
    End Sub

    ''' <summary>検索をやめる（ウィンドウを閉じたとき）。</summary>
    Private Sub StopSearch()
        _searchStopped = True
        SearchDelayTimer.Stop()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then RemoveHandler service.Loaded, AddressOf IndexService_Loaded
        If _searchRunner IsNot Nothing Then _searchRunner.Dispose()
        _searchRunner = Nothing
        _searchStore = Nothing
        If _boldListFont IsNot Nothing Then _boldListFont.Dispose()
        _boldListFont = Nothing
    End Sub

    Private Sub AllModeButton_Click(sender As Object, e As EventArgs) Handles AllModeButton.Click
        SetSearchMode(SearchMode.All)
    End Sub

    Private Sub FolderModeButton_Click(sender As Object, e As EventArgs) Handles FolderModeButton.Click
        SetSearchMode(SearchMode.Folders)
    End Sub

    Private Sub FileModeButton_Click(sender As Object, e As EventArgs) Handles FileModeButton.Click
        SetSearchMode(SearchMode.Files)
    End Sub

    Private Sub MarkdownModeButton_Click(sender As Object, e As EventArgs) Handles MarkdownModeButton.Click
        SetSearchMode(SearchMode.Markdown)
    End Sub

    ''' <summary>
    ''' 検索モードを切り替える（02 §3.2）。最後に使ったモードとして設定に覚え（すべてのウィンドウで共通。保存は設定の保存で行う。M1-84b）、
    ''' 入力があれば待たずに検索し直す。
    ''' </summary>
    Private Sub SetSearchMode(mode As SearchMode)
        ShowSearchMode(mode)
        AppServices.Settings.Search.LastMode = mode
        SearchDelayTimer.Stop()
        ' 変換中なら、確定を待ってから検索する（入力の待ちと同じ）。空の入力も RunSearch が後始末する
        If NativeMethods.IsComposing(SearchBox.Handle) Then
            SearchDelayTimer.Start()
            Return
        End If
        RunSearch()
    End Sub

    ''' <summary>モードを、検索し直さずにボタンへ映す。</summary>
    Private Sub ShowSearchMode(mode As SearchMode)
        _searchMode = mode
        AllModeButton.Checked = mode = SearchMode.All
        FolderModeButton.Checked = mode = SearchMode.Folders
        FileModeButton.Checked = mode = SearchMode.Files
        MarkdownModeButton.Checked = mode = SearchMode.Markdown
    End Sub

    ''' <summary>入力が変わった。入力が止まってから（約 30 ms。02 §3.1）検索する。</summary>
    Private Sub SearchBox_TextChanged(sender As Object, e As EventArgs) Handles SearchBox.TextChanged
        If _suppressSearch Then Return
        SearchDelayTimer.Stop()
        SearchDelayTimer.Start()
    End Sub

    Private Sub SearchDelayTimer_Tick(sender As Object, e As EventArgs) Handles SearchDelayTimer.Tick
        SearchDelayTimer.Stop()
        ' 日本語入力の変換中は検索しない。確定したときに入力の変化が届かない IME もあるので、変換が終わるまで同じ間隔で確かめ直す
        If NativeMethods.IsComposing(SearchBox.Handle) Then
            SearchDelayTimer.Start()
            Return
        End If
        RunSearch()
    End Sub

    ''' <summary>索引を読み込み終えた（作業のスレッドから）。読み込みを待っている入力があれば、同じクエリで検索する（02 §3.1）。</summary>
    Private Sub IndexService_Loaded(sender As Object, e As EventArgs)
        PostToUi(
            Sub()
                If _searchWaitingForIndex Then RunSearch()
            End Sub)
    End Sub

    ''' <summary>検索ボックスの入力で検索する（UI スレッド）。結果は、今の検索のものだけを表示する。</summary>
    Private Async Sub RunSearch()
        If _searchStopped OrElse IsDisposed Then Return
        Dim text As String = SearchBox.Text
        _searchWaitingForIndex = False
        If String.IsNullOrWhiteSpace(text) Then
            ' クエリを消した。候補表示（M1-86）までは、表示中のフォルダに戻す（検索の知らせも消す）
            If _searchRunner IsNot Nothing Then _searchRunner.Cancel()
            If _showingSearchMessage Then ShowSearchMessage("")
            If IsShowingResults Then LeaveResults()
            Return
        End If
        Dim query As SearchQuery = SearchQuery.Parse(text)
        ' 語が残らない入力（`!`・`ext:` だけなど）は、直前の表示を残し、検索し直さない（02 §3.1、07 §1 #55）
        If query.IsEmpty Then Return
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        If store Is Nothing Then
            If _searchRunner IsNot Nothing Then _searchRunner.Cancel()
            _searchWaitingForIndex = service IsNot Nothing
            ShowSearchMessage(If(service Is Nothing, "名前索引を使えません（ログを確認してください）", "索引を読み込み中…"))
            Return
        End If
        If store IsNot _searchStore Then
            ' 索引を作り直した（壊れたなど）。新しい置き場所で検索する
            If _searchRunner IsNot Nothing Then _searchRunner.Dispose()
            _searchRunner = New NameSearchRunner(store)
            _searchStore = store
        End If
        Dim runner As NameSearchRunner = _searchRunner
        ' Markdown の拡張子は、検索の途中で設定が変わっても影響しないよう写して渡す
        Dim options As New SearchOptions With {.Mode = _searchMode, .MarkdownExtensions = AppServices.Settings.General.MarkdownExtensions.ToArray(),
                                               .QuickAccess = Volatile.Read(_quickAccessSnapshot),
                                               .SortColumn = _resultSortColumn, .SortDescending = _resultSortDescending}
        ' 次の検索のために、写しを新しくしておく（変わっていなければ、作り直さずに今の写しが返る）
        RefreshQuickAccessSnapshot()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim started As Task(Of SearchPresentation) = Nothing
        Try
            ' 始めるところも Try の中に置く（Async Sub の例外は、受け取り手がなくアプリを落とすため）。表示用の行は、検索と同じ読み取りのロックの中で作る
            started = runner.Start(query, options,
                                   Function(index As NameIndex, result As NameSearchResult)
                                       Return New SearchPresentation(SearchResultRows.Create(index, result, query, options.QuickAccess), result.TotalCount)
                                   End Function)
            Dim presentation As SearchPresentation = Await started
            If IsDisposed OrElse Not runner.IsCurrent(started) Then Return
            ShowResults(presentation, watch)
        Catch ex As OperationCanceledException
            ' 次の入力で取り消した
        Catch ex As ObjectDisposedException When _searchStopped OrElse IsDisposed
            ' ウィンドウを閉じた
        Catch ex As NotSupportedException
            ' まだ扱えない種類の語。今は re: だけ（M3-32 で正規表現を足したら、この知らせは要らなくなる）
            If Not IsDisposed AndAlso started IsNot Nothing AndAlso runner.IsCurrent(started) Then ShowSearchMessage("正規表現（re:）はまだ使えません")
        Catch ex As Exception
            ' 索引が使えなくなった（作り直しを待つ）など。記録して知らせ、入力は続けられるようにする
            AppServices.Log.Write(LogLevel.Error, "名前検索に失敗した: " & text, ex)
            If Not IsDisposed AndAlso started IsNot Nothing AndAlso runner.IsCurrent(started) Then ShowSearchMessage("検索できません（" & ex.Message & "）")
        End Try
    End Sub

    ''' <summary>
    ''' 検索の結果を一覧に出す（02 §3.1・§3.8、03 §1.2、M1-85）。先頭を選び、件数と所要時間（検索を始めてから一覧を描き終えるまで。01 §7.1）を
    ''' ステータスバーに出す。フォーカスは検索ボックスのまま（続けて入力できる）。
    ''' </summary>
    Private Sub ShowResults(presentation As SearchPresentation, watch As Stopwatch)
        If Not IsShowingResults Then EnterResults()
        If _showingSearchMessage Then ShowSearchMessage("")
        ItemList.BeginUpdate()
        Try
            ' 行の数を 0 にしてから行を替える（前の行の数のまま新しい行を引かれて、範囲の外を読まないように）
            ItemList.SelectedIndices.Clear()
            ItemList.VirtualListSize = 0
            _resultRows = presentation.Rows
            ItemList.VirtualListSize = _resultRows.Count
            If _resultRows.Count > 0 Then
                ItemList.SelectedIndices.Add(0)
                ItemList.Items(0).Focused = True
                ItemList.EnsureVisible(0)
            End If
        Finally
            ItemList.EndUpdate()
        End Try
        UpdateResultSortArrow()
        ItemList.Invalidate()
        ItemList.Update()
        ItemCountLabel.Text = String.Format(Globalization.CultureInfo.CurrentCulture, "{0:N0} / {1:N0} 件（{2:N0} ms）{3}",
                                            _resultRows.Count, presentation.TotalCount, watch.Elapsed.TotalMilliseconds, ResultSortText())
        ScheduleSelectionUpdate()
    End Sub

    ''' <summary>一覧を検索結果の形にする（場所の列を名前の次に出し、並べ替えの矢印を消す。関連度順。並べ替えは M1-85a）。</summary>
    Private Sub EnterResults()
        _resultsGeneration += 1
        ' 進めているフォルダの一覧の並べ替えは捨てる（終わっても検索結果の一覧に当てない）
        _sortVersion += 1
        ItemList.SelectedIndices.Clear()
        ItemList.Columns.Add(LocationColumn)
        LocationColumn.Width = ToDevice(_logicalColumnWidths(_locationColumnIndex))
        LocationColumn.DisplayIndex = 1
        ListViewSortArrow.Apply(ItemList, Nothing, False)
    End Sub

    ''' <summary>
    ''' 検索結果の列見出しのクリック（02 §3.7、M1-85a）。名前・場所・更新日時・サイズの列で、すべての一致からその列の順で上位を選び直す（検索し直す）。
    ''' 同じ列をもう一度押すと向きを変え、3 回目で関連度順に戻す（「関連度順に戻す」。07 §1 #74）。最初の向きはフォルダの一覧と同じく昇順
    ''' （更新日時だけは新しい順）。種類の列では並べ替えない。
    ''' </summary>
    Private Sub SortResultsBy(header As ColumnHeader)
        Dim column As SearchSortColumn
        If header Is NameColumn Then
            column = SearchSortColumn.Name
        ElseIf header Is LocationColumn Then
            column = SearchSortColumn.Location
        ElseIf header Is ModifiedColumn Then
            column = SearchSortColumn.Modified
        ElseIf header Is SizeColumn Then
            column = SearchSortColumn.Size
        Else
            Return
        End If
        Dim firstDescending As Boolean = column = SearchSortColumn.Modified
        If column <> _resultSortColumn Then
            _resultSortColumn = column
            _resultSortDescending = firstDescending
        ElseIf _resultSortDescending = firstDescending Then
            _resultSortDescending = Not firstDescending
        Else
            _resultSortColumn = SearchSortColumn.Relevance
            _resultSortDescending = False
        End If
        UpdateResultSortArrow()
        SearchDelayTimer.Stop()
        RunSearch()
    End Sub

    ''' <summary>検索結果の並べ方を、列見出しの矢印に映す（関連度順なら矢印なし）。</summary>
    Private Sub UpdateResultSortArrow()
        Dim header As ColumnHeader = Nothing
        Select Case _resultSortColumn
            Case SearchSortColumn.Name
                header = NameColumn
            Case SearchSortColumn.Location
                header = LocationColumn
            Case SearchSortColumn.Modified
                header = ModifiedColumn
            Case SearchSortColumn.Size
                header = SizeColumn
        End Select
        ListViewSortArrow.Apply(ItemList, header, _resultSortDescending)
    End Sub

    ''' <summary>ステータスバーの件数の後ろに添える並べ方（関連度順なら空）。</summary>
    Private Function ResultSortText() As String
        Select Case _resultSortColumn
            Case SearchSortColumn.Name
                Return "・名前順"
            Case SearchSortColumn.Location
                Return "・場所順"
            Case SearchSortColumn.Modified
                Return "・更新日時順"
            Case SearchSortColumn.Size
                Return "・サイズ順"
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary>
    ''' 検索結果をやめて、表示中のフォルダの一覧に戻す（M1-85。候補表示は M1-86）。結果を出している間に表示中のフォルダが変わっていたら読み直す。
    ''' 検索結果の並べ方は関連度順に戻す（M1-85a）。
    ''' </summary>
    Private Sub LeaveResults()
        _resultSortColumn = SearchSortColumn.Relevance
        _resultSortDescending = False
        ItemList.BeginUpdate()
        Try
            ' 行の数を 0 にしてからフォルダの項目に替える（検索結果の行の数のままフォルダの項目を引かれて、範囲の外を読まないように）
            ItemList.SelectedIndices.Clear()
            ItemList.VirtualListSize = 0
            _resultRows = Nothing
            ItemList.Columns.Remove(LocationColumn)
            ItemList.VirtualListSize = _contents.Entries.Count
        Finally
            ItemList.EndUpdate()
        End Try
        ItemList.Invalidate()
        UpdateSortArrow()
        ItemCountLabel.Text = String.Format("{0:N0} 個の項目", _contents.Entries.Count)
        ScheduleSelectionUpdate()
        If _folderRefreshPending Then
            _folderRefreshPending = False
            ScheduleRefresh(Nothing)
        End If
    End Sub

    ''' <summary>
    ''' 検索結果から別のフォルダの表示へ移る（項目を開いてフォルダへ移動したなど。02 §3.1 の表）。クエリを消し、検索結果をやめる
    ''' （フォルダは移った先を読むので、前のフォルダは読み直さない）。
    ''' </summary>
    Private Sub LeaveResultsForFolder()
        _suppressSearch = True
        Try
            SearchBox.Text = ""
        Finally
            _suppressSearch = False
        End Try
        SearchDelayTimer.Stop()
        If _searchRunner IsNot Nothing Then _searchRunner.Cancel()
        If _showingSearchMessage Then ShowSearchMessage("")
        _folderRefreshPending = False
        LeaveResults()
    End Sub

    ''' <summary>検索結果の 1 行を作る（仮想リスト。列の並びは一覧の列の順: 名前、更新日時、種類、サイズ、場所）。</summary>
    Private Sub RetrieveResultItem(e As RetrieveVirtualItemEventArgs)
        If e.ItemIndex >= _resultRows.Count Then
            ' 行を替えている途中の問い合わせ（行の数を先に 0 にしているので来ないはずだが、来ても落とさない）
            e.Item = New ListViewItem("")
            Return
        End If
        Dim row As SearchResultRow = _resultRows(e.ItemIndex)
        Dim typeName As String = Nothing
        Dim item As New ListViewItem(row.Name) With {.ImageIndex = ResultIconIndex(row, typeName)}
        item.SubItems.Add(If(row.LastWriteTimeUtc = DateTime.MinValue, "", row.LastWriteTimeUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")))
        item.SubItems.Add(typeName)
        item.SubItems.Add(FolderContents.FormatSize(row.Size, row.IsFolder))
        item.SubItems.Add(row.Location)
        If (row.Flags And (EntryFlags.Hidden Or EntryFlags.System)) <> 0 Then item.ForeColor = SystemColors.GrayText
        e.Item = item
    End Sub

    ''' <summary>検索結果の行のアイコンの番号と種類の名前（フォルダの一覧と同じく、拡張子ごとのキャッシュか、ファイルごとに取ったもの）。</summary>
    Private Function ResultIconIndex(row As SearchResultRow, ByRef typeName As String) As Integer
        Dim key As String = IconKey.ForName(row.Name, row.IsFolder, (row.Flags And EntryFlags.CloudOnly) <> 0)
        Dim info As ShellIconInfo = IconForKey(If(key, IO.Path.GetExtension(row.Name).ToLowerInvariant()))
        typeName = info.TypeName
        If key IsNot Nothing Then Return info.Index
        Return PerFileIconIndex(row.FullPath, info)
    End Function

    ''' <summary>検索結果の行を開く（フォルダの一覧と同じ開き方。02 §3.8・§5.3）。</summary>
    Private Sub OpenResult(row As SearchResultRow)
        Dim attributes As IO.FileAttributes = If(row.IsFolder, IO.FileAttributes.Directory, IO.FileAttributes.Normal)
        OpenItem(row.FullPath, New FileEntry(row.Name, attributes, row.Size, row.LastWriteTimeUtc))
    End Sub

    ''' <summary>一覧の行を描く（自分で描くのは、検索結果の名前の列だけ。ほかは OS に任せる）。</summary>
    Private Sub ItemList_DrawColumnHeader(sender As Object, e As DrawListViewColumnHeaderEventArgs) Handles ItemList.DrawColumnHeader
        e.DrawDefault = True
    End Sub

    Private Sub ItemList_DrawItem(sender As Object, e As DrawListViewItemEventArgs) Handles ItemList.DrawItem
        ' フォルダ表示は OS に描かせる（列ごとの知らせも来ない）。検索結果は列ごとに描く
        e.DrawDefault = Not IsShowingResults
    End Sub

    Private Sub ItemList_DrawSubItem(sender As Object, e As DrawListViewSubItemEventArgs) Handles ItemList.DrawSubItem
        If Not IsShowingResults OrElse e.ColumnIndex <> 0 OrElse e.ItemIndex >= _resultRows.Count Then
            e.DrawDefault = True
            Return
        End If
        DrawResultName(e, _resultRows(e.ItemIndex))
    End Sub

    ''' <summary>
    ''' 検索結果の名前の列を描く: アイコン、名前（一致箇所を太字・強調の色に。02 §3.8、03 §1.2）、ピンの別名に一致した語があれば別名を添える
    ''' （「名前 — 別名」。別名の中の一致箇所も強調する）。選んだ行は、OS が描くほかの列と同じ色にする。
    ''' </summary>
    Private Sub DrawResultName(e As DrawListViewSubItemEventArgs, row As SearchResultRow)
        Dim graphics As Graphics = e.Graphics
        Dim bounds As Rectangle = e.Bounds
        Dim selected As Boolean = e.Item.Selected
        Dim active As Boolean = selected AndAlso ItemList.Focused
        Dim background As Color = If(selected, If(active, SystemColors.Highlight, SystemColors.Control), ItemList.BackColor)
        Using brush As New SolidBrush(background)
            graphics.FillRectangle(brush, bounds)
        End Using
        Dim iconSize As Size = SystemInformation.SmallIconSize
        Dim x As Integer = bounds.X + LogicalToDeviceUnits(4)
        ShellIcons.DrawSmallIcon(graphics, e.Item.ImageIndex, x, bounds.Y + (bounds.Height - iconSize.Height) \ 2, active)
        x += iconSize.Width + LogicalToDeviceUnits(4)
        Dim normal As Color = If(active, SystemColors.HighlightText, e.Item.ForeColor)
        Dim emphasis As Color = If(active, SystemColors.HighlightText, SystemColors.HotTrack)
        Dim muted As Color = If(active, SystemColors.HighlightText, SystemColors.GrayText)
        Dim state As Drawing2D.GraphicsState = graphics.Save()
        Try
            graphics.SetClip(bounds)
            x = DrawSegments(graphics, row.Name, row.NameHighlights, x, bounds, normal, emphasis)
            If row.Alias IsNot Nothing Then
                x = DrawSegments(graphics, " — ", Array.Empty(Of TextRange)(), x, bounds, muted, muted)
                DrawSegments(graphics, row.Alias, row.AliasHighlights, x, bounds, muted, emphasis)
            End If
        Finally
            graphics.Restore(state)
        End Try
        ' 名前の列は自分で描くので、フォーカスの枠も描く（一覧にフォーカスがあるときだけ）
        If e.Item.Focused AndAlso ItemList.Focused Then ControlPaint.DrawFocusRectangle(graphics, bounds)
    End Sub

    ''' <summary>text を、強調する範囲だけ太字・強調の色で、x から左詰めに描く。描き終えた右端を返す。</summary>
    Private Function DrawSegments(graphics As Graphics, text As String, highlights As IReadOnlyList(Of TextRange), x As Integer, bounds As Rectangle,
                                  normal As Color, emphasis As Color) As Integer
        Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix
        Dim bold As Font = BoldListFont()
        Dim position As Integer = 0
        Dim index As Integer = 0
        While position < text.Length AndAlso x < bounds.Right
            Dim isHighlight As Boolean = index < highlights.Count AndAlso highlights(index).Start <= position
            Dim [end] As Integer = If(isHighlight, Math.Min(text.Length, highlights(index).Start + highlights(index).Length),
                                     If(index < highlights.Count, Math.Min(text.Length, highlights(index).Start), text.Length))
            If [end] <= position Then
                index += 1
                Continue While
            End If
            Dim segment As String = text.Substring(position, [end] - position)
            Dim font As Font = If(isHighlight, bold, ItemList.Font)
            Dim area As New Rectangle(x, bounds.Y, Math.Max(0, bounds.Right - x), bounds.Height)
            TextRenderer.DrawText(graphics, segment, font, area, If(isHighlight, emphasis, normal), flags)
            x += TextRenderer.MeasureText(graphics, segment, font, New Size(Integer.MaxValue, bounds.Height), flags).Width
            position = [end]
            If isHighlight Then index += 1
        End While
        Return x
    End Function

    ''' <summary>一致箇所を強調する太字（一覧のフォントが替わったら作り直す）。</summary>
    Private Function BoldListFont() As Font
        If _boldListFont Is Nothing OrElse _boldListFontBase IsNot ItemList.Font Then
            If _boldListFont IsNot Nothing Then _boldListFont.Dispose()
            _boldListFont = New Font(ItemList.Font, FontStyle.Bold)
            _boldListFontBase = ItemList.Font
        End If
        Return _boldListFont
    End Function

    ''' <summary>ステータスバーに検索の知らせを出す（空なら消す）。</summary>
    Private Sub ShowSearchMessage(message As String)
        MessageLabel.Text = message
        _showingSearchMessage = message.Length > 0
    End Sub

    ''' <summary>
    ''' 利用実績・ピンの写しを、UI スレッドの外で新しくする（データベースを読むことがあるため）。作り直している最中なら何もしない。
    ''' クイックアクセスのデータベースを開けなかったときは、写しなし（並びは一致の質だけで決める）。
    ''' </summary>
    Private Sub RefreshQuickAccessSnapshot()
        Dim failedAt As Long = Interlocked.Read(_quickAccessFailedAt)
        If failedAt <> 0 AndAlso Stopwatch.GetTimestamp() - failedAt < QuickAccessRetryInterval.TotalSeconds * Stopwatch.Frequency Then Return
        If Interlocked.Exchange(_quickAccessRefreshing, 1) <> 0 Then Return
        Task.Run(
            Async Function()
                Try
                    Dim startup As AppServices.QuickAccessStartup = Await AppServices.QuickAccess
                    If startup.Ranking IsNot Nothing Then Volatile.Write(_quickAccessSnapshot, startup.Ranking.GetSnapshot())
                    Interlocked.Exchange(_quickAccessFailedAt, 0)
                Catch ex As Exception
                    ' データベースを読めなかった（使用中など）。前の写しのまま検索し、しばらくしてからもう一度作る（続けて失敗したら記録しない）
                    If Interlocked.Exchange(_quickAccessFailedAt, Stopwatch.GetTimestamp()) = 0 Then
                        AppServices.Log.Write(LogLevel.Warning, "検索の並びに使う利用実績・ピンを読めなかった", ex)
                    End If
                Finally
                    Interlocked.Exchange(_quickAccessRefreshing, 0)
                End Try
            End Function)
    End Sub

    ''' <summary>検索の結果のうち、表示に使うもの（索引の読み取りのロックの中で作る。項目の番号はロックの外へ持ち越さない）。</summary>
    Private NotInheritable Class SearchPresentation

        Public Sub New(rows As List(Of SearchResultRow), totalCount As Integer)
            Me.Rows = rows
            Me.TotalCount = totalCount
        End Sub

        ''' <summary>表示する行（並べた順。表示の上限まで）。</summary>
        Public ReadOnly Property Rows As List(Of SearchResultRow)

        ''' <summary>一致した項目の総数。</summary>
        Public ReadOnly Property TotalCount As Integer

    End Class

End Class
