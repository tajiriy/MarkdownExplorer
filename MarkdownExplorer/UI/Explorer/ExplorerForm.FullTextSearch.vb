Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite

' エクスプローラウィンドウの本文検索（本文モード。02 §3.9、03 §1.2。M3-08）。検索は本文索引を別の接続で読み、名前索引の読み取りのロックの中で並べて行にする
' （Core の FullTextSearch）。抜粋は、一覧に見えている行（とその前後）の分だけ、後から作る。どちらもバックグラウンドで行い、新しい入力で取り消す。
' 一覧の列は、フォルダ表示・名前検索の結果・本文検索の結果で足し外しする。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>一覧の列の組み合わせ。</summary>
    Private Enum ListColumns
        ''' <summary>フォルダ表示: 名前・更新日時・種類・サイズ（この順。フォルダの一覧の行は、この並びで作る）。</summary>
        Folder
        ''' <summary>名前検索の結果・候補: フォルダ表示の列と場所（場所は名前の次に出す）。</summary>
        NameResults
        ''' <summary>本文検索の結果: 名前・抜粋・場所・更新日時（03 §1.2。同じ名前の Markdown が多いため場所も残す）。</summary>
        Body
        ''' <summary>ドライブ／ネットワークの一覧: 名前・種類・合計サイズ・空き領域（02 §5.7。M4-269）。</summary>
        Drives
    End Enum

    ''' <summary>本文検索を走らせるもの（新しい入力で前の検索を取り消す）と、抜粋を作るもの。</summary>
    Private ReadOnly _fullTextRunner As New LatestTaskRunner()
    Private ReadOnly _snippetRunner As New LatestTaskRunner()

    ''' <summary>本文索引のサービスが始まるのを待っている入力があるか（始まったら同じクエリで検索する）。</summary>
    Private _searchWaitingForFullText As Boolean

    ''' <summary>本文索引の進み具合の表示を直す予定がある（続けて届く知らせを間引く）。</summary>
    Private _fullTextStatusPending As Integer

    ''' <summary>本文索引の進み具合の表示を直す間隔。</summary>
    Private Shared ReadOnly FullTextStatusInterval As TimeSpan = TimeSpan.FromMilliseconds(250)

    ''' <summary>抜粋を、見えている行の前後にどれだけ先に作っておくか（スクロールしたときに空欄を見せないため）。</summary>
    Private Const SnippetMargin As Integer = 10

    ''' <summary>1 回に抜粋を作る行の数の上限。</summary>
    Private Const SnippetBatch As Integer = 80

    ' ---- 列 ----

    ''' <summary>一覧の列を入れ替えている（<see cref="ApplyListColumns"/>。その間の列の幅の通知は、利用者が変えた幅として覚えない）。</summary>
    Private _applyingListColumns As Boolean

    ''' <summary>
    ''' 一覧の列を layout にする（同じなら何もしない）。名前の列のほかはいったん外し、並びの順に足し直す（フォルダの一覧の行は、名前・更新日時・種類・サイズの
    ''' 順で作るので、その順を保つ）。幅はデザイナの並びでの位置に覚えた値で、表示の順は列の組み合わせごとに決める。
    ''' </summary>
    Private Sub ApplyListColumns(pane As ExplorerPane, layout As ListColumns)
        If layout = pane.ShownColumns Then Return
        pane.ShownColumns = layout
        Dim wanted As ColumnHeader()
        Dim order As ColumnHeader()
        Select Case layout
            Case ListColumns.NameResults
                wanted = {pane.NameColumn, pane.ModifiedColumn, pane.TypeColumn, pane.SizeColumn, pane.LocationColumn}
                order = {pane.NameColumn, pane.LocationColumn, pane.ModifiedColumn, pane.TypeColumn, pane.SizeColumn}
            Case ListColumns.Body
                wanted = {pane.NameColumn, pane.ModifiedColumn, pane.LocationColumn, pane.SnippetColumn}
                order = {pane.NameColumn, pane.SnippetColumn, pane.LocationColumn, pane.ModifiedColumn}
            Case ListColumns.Drives
                wanted = {pane.NameColumn, pane.TypeColumn, pane.TotalColumn, pane.FreeColumn}
                order = wanted
            Case Else
                wanted = {pane.NameColumn, pane.ModifiedColumn, pane.TypeColumn, pane.SizeColumn}
                order = wanted
        End Select
        pane.List.BeginUpdate()
        _applyingListColumns = True
        Try
            For i As Integer = pane.List.Columns.Count - 1 To 1 Step -1
                pane.List.Columns.RemoveAt(i)
            Next
            For Each column As ColumnHeader In wanted.Skip(1)
                ' 幅は足す前に当てる。足した列は、外したときとは別の幅で作られることがあり、足した直後の幅の通知を覚えると、覚えた幅をその幅で
                ' 上書きしてしまう（場所の列が抜粋の列の幅に、合計サイズの列が空き領域の列の幅になっていた。M4-275a）
                Dim slot As Integer = Array.IndexOf(pane.DesignerColumns, column)
                If slot >= 0 AndAlso slot < pane.LogicalColumnWidths.Length Then column.Width = ToDevice(pane.LogicalColumnWidths(slot))
                pane.List.Columns.Add(column)
                ' 念のため、足した後にも当てる
                If slot >= 0 AndAlso slot < pane.LogicalColumnWidths.Length Then column.Width = ToDevice(pane.LogicalColumnWidths(slot))
            Next
            For i As Integer = 0 To order.Length - 1
                order(i).DisplayIndex = i
            Next
        Finally
            ' EndUpdate の描き直しで遅れて届く幅の通知も覚えないように、フラグは後で戻す
            pane.List.EndUpdate()
            _applyingListColumns = False
        End Try
    End Sub

    ''' <summary>検索結果の行の、列 column の文字（仮想リストの行を作るときに、一覧の列の並びに合わせて使う）。</summary>
    Private Function ResultCellText(pane As ExplorerPane, row As SearchResultRow, column As ColumnHeader, typeName As String) As String
        If column Is pane.ModifiedColumn Then
            ' 見つからない・未接続の場所は、更新日時の列（分からないので空く）にその旨を出す（候補表示。M1-86・M1-98a）。検索結果の未接続のルートの項目は、
            ' 索引の更新日時のまま薄く出す
            Select Case row.Status
                Case SearchRowStatus.NotIndexed
                    Return "確認中…"
                Case SearchRowStatus.Missing
                    Return "見つかりません"
                Case SearchRowStatus.Unavailable
                    Return "未接続"
                Case SearchRowStatus.RootUnavailable
                    Return If(pane.ShowingCandidates, "未接続", FormatResultTime(row))
                Case Else
                    Return FormatResultTime(row)
            End Select
        ElseIf column Is pane.TypeColumn Then
            Return typeName
        ElseIf column Is pane.SizeColumn Then
            Return FolderContents.FormatSize(row.Size, row.IsFolder)
        ElseIf column Is pane.LocationColumn Then
            ' 候補の行に表示用の表記があれば、その親（07 §1 #315）
            Return row.DisplayLocation
        ElseIf column Is pane.SnippetColumn Then
            Return If(row.SnippetText, "")
        End If
        Return ""
    End Function

    ' ---- 検索 ----

    ''' <summary>名前検索・本文検索・zip の中の検索・抜粋の作成を取り消す（クエリを消した・別の表示へ移ったなど）。</summary>
    Private Sub CancelSearches(pane As ExplorerPane)
        CancelSearchRunners()
        CancelSnippets(pane)
    End Sub

    ''' <summary>名前検索・本文検索・zip の中の検索を取り消す（抜粋の作成は続ける）。</summary>
    Private Sub CancelSearchRunners()
        If _searchRunner IsNot Nothing Then _searchRunner.Cancel()
        _fullTextRunner.Cancel()
        CancelZipSearch()
    End Sub

    ''' <summary>
    ''' ウィンドウの検索の進み（入力の待ち・名前検索・本文検索・zip の中の検索・打ってすぐ Enter の待ち・索引と本文索引の待ち・作っている候補）を
    ''' まとめて取り消す（タブの切り替え・アクティブなペインの切り替え・履歴の検索結果の出し直し）。keepSnippets なら、抜粋の作成は続ける（アクティブな
    ''' ペインを替えるとき。抜粋は見えているペインの分を作り続ける。04 §3）。
    ''' </summary>
    Private Sub StopSearchProgress(pane As ExplorerPane, Optional keepSnippets As Boolean = False)
        SearchDelayTimer.Stop()
        If keepSnippets Then CancelSearchRunners() Else CancelSearches(pane)
        _searchPending = False
        _searchWaitingForIndex = False
        _searchWaitingForFullText = False
        _openWait.Cancel(OpenWaitCancelReason.SearchProgressStopped)
        _candidatesVersion += 1
    End Sub

    ''' <summary>抜粋の作成をやめる（一覧の行が替わる）。</summary>
    Private Sub CancelSnippets(pane As ExplorerPane)
        pane.SnippetWanted.Clear()
        ' 作っているのがほかのペインの抜粋なら、続ける（行が替わるのはこのペインだけ。M4-172 のレビュー）
        If _snippetPane Is Nothing OrElse _snippetPane Is pane Then _snippetRunner.Cancel()
        If Not SnippetsWanted() Then SnippetTimer.Stop()
    End Sub

    ''' <summary>
    ''' 本文モードの検索（02 §3.9。UI スレッド）。除外でない語がなければ直前の表示を残す。名前索引・本文索引の準備を待つ間は、一覧に知らせを出し、
    ''' 準備ができたら同じクエリで検索する。結果は、今の検索のものだけを出す。
    ''' </summary>
    Private Async Sub RunFullTextSearch(pane As ExplorerPane, text As String)
        ' 先頭の ./ は、ほかの解析より先に外す（02 §3.4、M4-05）
        Dim rangeKind As SearchScope = QueryScope(text)
        Dim query As FullTextQuery = FullTextQuery.Parse(QueryText(text), AppServices.Settings.Search.UnifyKana)
        ' 除外の語だけ・語が残らない入力は、直前の表示を残す（02 §3.1・§3.9。07 §1 #181）
        If query.IsVacuous Then Return
        If RefuseScopedSearchInZip(pane, rangeKind, ZipScopeFullTextNotice) Then Return
        If _searchRunner IsNot Nothing Then _searchRunner.Cancel()
        CancelZipSearch()
        CancelSnippets(pane)
        _searchWaitingForFullText = False
        ' 本文検索の結果にはサイズの列がないので、名前検索でサイズ順にしていたら関連度順に戻す（並べ方の表示と食い違わないように）
        If pane.ResultSortBy = SearchSortColumn.Size Then
            pane.ResultSortBy = SearchSortColumn.Relevance
            pane.ResultSortDescending = False
        End If
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        Dim fullText As FullTextService = AppServices.FullText
        If store Is Nothing OrElse fullText Is Nothing Then
            _fullTextRunner.Cancel()
            _searchPending = False
            _openWait.Cancel(OpenWaitCancelReason.FullTextUnavailable)
            Dim message As String
            If service Is Nothing Then
                message = "名前索引を使えません（ログを確認してください）"
            ElseIf store Is Nothing Then
                _searchWaitingForIndex = True
                message = "索引を読み込み中…（読み込みが終わったら検索します）"
            ElseIf AppServices.FullTextFailed Then
                message = "本文索引を使えません（ログを確認してください）"
            Else
                _searchWaitingForFullText = True
                message = "本文索引を準備中…（準備ができたら検索します）"
            End If
            ShowListMessage(pane, message)
            Return
        End If
        Dim quickAccess As QuickAccessSnapshot = Volatile.Read(_quickAccessSnapshot)
        RefreshQuickAccessSnapshot()
        Dim scope As String = SearchScopePath(pane, rangeKind)
        Dim target As New FullTextTarget(AppServices.Settings.General.MarkdownExtensions.ToArray(), service.GetFullTextRootIds())
        Dim request As New FullTextSearchRequest(query) With {
            .Scope = scope,
            .ScopeChildrenOnly = rangeKind = SearchScope.Children,
            .Limit = AppServices.Settings.Search.ResultLimit,
            .SortColumn = pane.ResultSortBy,
            .SortDescending = pane.ResultSortDescending,
            .QuickAccess = quickAccess,
            .UnavailableRoots = service.GetUnavailableRootIds(),
            .Target = target,
            .NameCoverage = Function(index As NameIndex) service.GetScopeCoverage(index, scope)}
        Dim database As FullTextDatabase = fullText.Database
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim started As Task(Of FullTextSearchResult) = Nothing
        _searchPending = True
        Try
            started = _fullTextRunner.Start(Function(token) FullTextSearch.Run(database, store, request, token))
            Dim result As FullTextSearchResult = Await started
            If IsDisposed OrElse Not _fullTextRunner.IsCurrent(started) Then Return
            _searchPending = False
            ShowFullTextResults(pane, result, watch, text, query, quickAccess Is Nothing, target.HasRoots, fullText.GetProgress())
        Catch ex As OperationCanceledException
            ' 次の入力で取り消した（次の検索が待ちの印を引き継ぐ）
        Catch ex As ObjectDisposedException When _searchStopped OrElse IsDisposed
            ' ウィンドウを閉じた
        Catch ex As Exception
            ' 本文索引を読めなかった（使用中・壊れたなど）。記録して知らせ、入力は続けられるようにする。壊れていたら、その起動で 1 回だけ作り直す（M3-51）
            AppServices.Log.Write(LogLevel.Error, "本文検索に失敗した: " & text, ex)
            Dim rebuilding As Boolean = fullText.ReportFailure(ex)
            If Not IsDisposed AndAlso (started Is Nothing OrElse _fullTextRunner.IsCurrent(started)) Then
                SearchFailed()
                Dim message As String
                If rebuilding Then
                    message = "本文索引が壊れていたので、作り直しています（作り終えるまで、本文検索の結果は欠けます）"
                ElseIf FullTextDatabase.IsCorruption(ex) Then
                    ' 作り直しの途中か、作り直しても直らなかった（作り直すのは起動ごとに 1 回だけ）
                    message = "本文索引が壊れています（作り直しの途中でなければ、設定の索引で「本文索引の再構築...」を押してください）"
                Else
                    message = "本文検索できません（" & ex.Message & "）"
                End If
                ShowSearchMessage(message)
            End If
        End Try
    End Sub

    ''' <summary>
    ''' 本文検索の結果を一覧に出す（02 §3.9。名前検索の結果と同じ出し方に、本文検索の知らせと列を加える）。知らせは、索引のルートがない・本文索引が ON の
    ''' ルートがない・範囲が本文索引の対象外／一部だけ・本文索引を作成中。
    ''' </summary>
    Private Sub ShowFullTextResults(pane As ExplorerPane, result As FullTextSearchResult, watch As Stopwatch, text As String, query As FullTextQuery, withoutQuickAccess As Boolean,
                                    hasFullTextRoots As Boolean, progress As FullTextProgress)
        Dim notices As New List(Of SearchResultRow)()
        Dim notice As String = NoRootsNotice()
        If notice Is Nothing AndAlso Not hasFullTextRoots Then notice = "本文索引が ON のルートがありません（設定の索引で、ルートの本文索引を ON にできます）。"
        If notice Is Nothing Then notice = If(DriveListScopeNotice(pane, text), FullTextScopeNotice(result.Coverage))
        If notice IsNot Nothing Then notices.Add(SearchResultRow.Header(notice))
        pane.FullTextProgressRow = Nothing
        If hasFullTextRoots AndAlso progress.IsBusy Then
            pane.FullTextProgressRow = SearchResultRow.Header(ProgressNotice(progress))
            notices.Add(pane.FullTextProgressRow)
        End If
        pane.ShownFullTextQuery = query
        ShowResultRows(pane, result.Rows, notices, result.TotalCount, watch, text, withoutQuickAccess, ListColumns.Body)
    End Sub

    ''' <summary>範囲の本文索引の状況を、結果の上に出す知らせにする（対象なら Nothing。02 §3.9）。</summary>
    Private Shared Function FullTextScopeNotice(coverage As ScopeCoverage) As String
        Select Case coverage
            Case ScopeCoverage.NotIndexed
                Return "このフォルダは本文索引の対象外です。範囲を「全体」にすると、本文索引の中を探せます。"
            Case ScopeCoverage.Partial
                Return "このフォルダは一部だけが本文索引の対象です（中にある、本文索引が ON のルートの中だけを探しました）。"
            Case Else
                Return Nothing
        End Select
    End Function

    ''' <summary>「本文索引を作成中」の知らせ（02 §3.9）。</summary>
    Private Shared Function ProgressNotice(progress As FullTextProgress) As String
        If progress.Stopped Then
            Return String.Format(Globalization.CultureInfo.CurrentCulture, ProgressNoticePrefix & "（書き込みに続けて失敗したので止めています。{0:N0}／{1:N0} 件）。結果は一部です。ディスクの空きを確かめ、設定の索引のページの再構築をしてください。", progress.Done, progress.Total)
        End If
        Return String.Format(Globalization.CultureInfo.CurrentCulture, ProgressNoticePrefix & "（{0:N0}／{1:N0} 件）。結果は一部です。", progress.Done, progress.Total)
    End Function

    ''' <summary>「本文索引を作成中」の知らせの頭（履歴から出し直した行の中から、その知らせの行を見つけるのに使う）。</summary>
    Private Const ProgressNoticePrefix As String = "本文索引を作成中"

    ''' <summary>
    ''' 履歴から出し直した本文検索の結果に「作成中」の知らせの行があれば、それを今の知らせの行として持ち直し、今の進み具合で書き直す（終わっていれば消す）。
    ''' </summary>
    Private Sub AdoptProgressRow(pane As ExplorerPane)
        pane.FullTextProgressRow = pane.ResultRows.FirstOrDefault(Function(row) row.Kind = SearchRowKind.Header AndAlso row.Name.StartsWith(ProgressNoticePrefix, StringComparison.Ordinal))
        If pane.FullTextProgressRow IsNot Nothing Then UpdateProgressRow(pane, CurrentFullTextProgress())
    End Sub

    ''' <summary>本文索引の今の進み具合（本文索引を使えなければ 0／0）。</summary>
    Private Shared Function CurrentFullTextProgress() As FullTextProgress
        Dim fullText As FullTextService = AppServices.FullText
        Return If(fullText Is Nothing, New FullTextProgress(0, 0), fullText.GetProgress())
    End Function

    ' ---- 抜粋 ----

    ''' <summary>抜粋のない本文検索の結果の行を、一覧が描こうとした（少し待ってから、見えている行の前後の分をまとめて作る）。</summary>
    Private Sub RequestSnippet(pane As ExplorerPane, row As SearchResultRow)
        If row.DocumentId <= 0 OrElse row.SnippetText IsNot Nothing OrElse pane.ShownFullTextQuery Is Nothing Then Return
        If pane.SnippetWanted.Add(row) AndAlso Not SnippetTimer.Enabled Then SnippetTimer.Start()
    End Sub

    Private Sub SnippetTimer_Tick(sender As Object, e As EventArgs) Handles SnippetTimer.Tick
        SnippetTimer.Stop()
        ' 作っている最中なら、終えてから続ける（作る処理は 1 本なので、ほかのペインの分で打ち切らない）
        If _snippetPane IsNot Nothing Then Return
        ' 見えているペインのうち、描こうとした行のあるものから（アクティブなペインを先に。M4-172 のレビュー）
        Dim pane As ExplorerPane = If(ActivePane.SnippetWanted.Count > 0, ActivePane, VisiblePanes.FirstOrDefault(Function(candidate) candidate.SnippetWanted.Count > 0))
        If pane Is Nothing Then Return
        CreateSnippets(pane)
        ' 作る行がなかった（行が替わっていた）なら、ほかのペインの分を続ける
        If _snippetPane Is Nothing AndAlso SnippetsWanted() Then SnippetTimer.Start()
    End Sub

    ''' <summary>抜粋を作っているペイン（作っていなければ Nothing）。</summary>
    Private _snippetPane As ExplorerPane

    ''' <summary>見えているペインに、抜粋を作るのを待つ行があるか。</summary>
    Private Function SnippetsWanted() As Boolean
        Return VisiblePanes.Any(Function(pane) pane.SnippetWanted.Count > 0)
    End Function

    ''' <summary>
    ''' 描こうとした行と、その前後 <see cref="SnippetMargin"/> 行のうち、抜粋のない行の抜粋を、UI スレッドの外で作って付ける（一度に <see cref="SnippetBatch"/> 行まで。
    ''' 残りは続けて作る）。作っている間に一覧の行が替わったら付けない。
    ''' </summary>
    Private Async Sub CreateSnippets(pane As ExplorerPane)
        If IsDisposed OrElse pane.SnippetWanted.Count = 0 Then Return
        Dim fullText As FullTextService = AppServices.FullText
        If pane.ResultRows Is Nothing OrElse pane.ShownFullTextQuery Is Nothing OrElse fullText Is Nothing Then
            ' 作れない。待つ行を捨てる（残すと、ほかのペインの分を続けるときに、このペインの分を待ち続ける。描くときにまた頼む。M4-172 のレビュー）
            pane.SnippetWanted.Clear()
            Return
        End If
        ' 抜粋は頼んだペインの行に付ける（作っている間にアクティブなペインを替えても。M4-172）
        Dim rows As List(Of SearchResultRow) = pane.ResultRows
        Dim positions As New List(Of Integer)()
        For i As Integer = 0 To rows.Count - 1
            If pane.SnippetWanted.Contains(rows(i)) Then positions.Add(i)
        Next
        pane.SnippetWanted.Clear()
        If positions.Count = 0 Then Return
        Dim targets As New List(Of SearchResultRow)()
        For i As Integer = Math.Max(0, positions.Min() - SnippetMargin) To Math.Min(rows.Count - 1, positions.Max() + SnippetMargin)
            Dim row As SearchResultRow = rows(i)
            If row.DocumentId > 0 AndAlso row.SnippetText Is Nothing Then targets.Add(row)
            If targets.Count >= SnippetBatch Then Exit For
        Next
        If targets.Count = 0 Then Return
        Dim query As FullTextQuery = pane.ShownFullTextQuery
        Dim database As FullTextDatabase = fullText.Database
        Dim ids As List(Of Long) = targets.Select(Function(row) row.DocumentId).ToList()
        Dim started As Task(Of Dictionary(Of Long, FullTextSnippet)) = Nothing
        Try
            _snippetPane = pane
            started = _snippetRunner.Start(
                Function(token)
                    Using connection As SqliteConnection = database.OpenReadConnection()
                        Return FullTextSnippets.Create(connection, query, ids, token)
                    End Using
                End Function)
            Dim snippets As Dictionary(Of Long, FullTextSnippet) = Await started
            If IsDisposed OrElse Not _snippetRunner.IsCurrent(started) OrElse pane.ResultRows IsNot rows Then Return
            For Each row As SearchResultRow In targets
                Dim snippet As FullTextSnippet = Nothing
                ' 本文索引から消えた文書（作っている間に消えた）は、空の抜粋にする（作り直しを繰り返さない）
                If snippets.TryGetValue(row.DocumentId, snippet) Then
                    row.SetSnippet(snippet.Text, snippet.Highlights)
                Else
                    row.SetSnippet("", Array.Empty(Of TextRange)())
                End If
            Next
            pane.List.Invalidate()
        Catch ex As OperationCanceledException
            ' 新しい検索・別の表示で取り消した。描こうとした行は、また描くときに頼み直す
        Catch ex As ObjectDisposedException When _searchStopped OrElse IsDisposed
            ' ウィンドウを閉じた
        Catch ex As Exception
            ' 本文索引を読めなかった。記録して、抜粋は空欄のまま（同じ失敗を繰り返さないよう、これらの行は空の抜粋にする）
            AppServices.Log.Write(LogLevel.Warning, "本文検索の抜粋を作れなかった", ex)
            ' 壊れていたら、その起動で 1 回だけ作り直す（M3-51）
            fullText.ReportFailure(ex)
            If Not IsDisposed AndAlso pane.ResultRows Is rows Then
                For Each row As SearchResultRow In targets
                    If row.SnippetText Is Nothing Then row.SetSnippet("", Array.Empty(Of TextRange)())
                Next
                pane.List.Invalidate()
            End If
        Finally
            If _snippetPane Is pane Then _snippetPane = Nothing
            ' 作っている間に描こうとした行があれば（どのペインでも）、続けて作る（M4-172 のレビュー）
            If Not IsDisposed AndAlso Not _searchStopped AndAlso SnippetsWanted() Then SnippetTimer.Start()
        End Try
    End Sub

    ' ---- 本文索引の進み具合 ----

    ''' <summary>本文索引のサービスが始まった・進み具合が変わった（作業のスレッドから）。間を空けて、UI スレッドで表示を直す。</summary>
    Private Sub AppServices_FullTextProgressChanged(sender As Object, e As EventArgs)
        If Interlocked.Exchange(_fullTextStatusPending, 1) <> 0 Then Return
        Task.Delay(FullTextStatusInterval).ContinueWith(
            Sub(done)
                Interlocked.Exchange(_fullTextStatusPending, 0)
                PostToUi(AddressOf UpdateFullTextStatus)
            End Sub)
    End Sub

    ''' <summary>
    ''' 本文索引の進み具合を、ステータスバーと本文検索の結果の「作成中」の知らせに映す（取り込みが終われば知らせの行を消す）。本文索引の準備を待っていた
    ''' 入力があれば検索する。
    ''' </summary>
    Private Sub UpdateFullTextStatus()
        If IsDisposed OrElse _searchStopped Then Return
        Dim fullText As FullTextService = AppServices.FullText
        Dim progress As FullTextProgress = CurrentFullTextProgress()
        FullTextStatusLabel.Text = If(progress.IsBusy,
                                      String.Format(Globalization.CultureInfo.CurrentCulture, If(progress.Stopped, "本文索引を作成中（書き込みの失敗で停止中。{0:N0}／{1:N0} 件）", "本文索引を作成中（{0:N0}／{1:N0} 件）"),
                                                    progress.Done, progress.Total), "")
        ' 本文索引の準備を待っていた入力は、検索バーのもの（アクティブなペインで検索する）
        Dim searchNow As Boolean = _searchWaitingForFullText AndAlso (fullText IsNot Nothing OrElse AppServices.FullTextFailed)
        ' 「作成中」の知らせの行は、見えているペインごとに書き直す（アクティブなペインで検索し直すなら、その結果が出すので書かない。M4-172 のレビュー）
        For Each pane As ExplorerPane In VisiblePanes.ToList()
            If searchNow AndAlso pane Is ActivePane Then Continue For
            UpdateProgressRow(pane, progress)
        Next
        If searchNow Then
            _searchWaitingForFullText = False
            RunSearch(ActivePane)
        End If
    End Sub

    ''' <summary>ペイン pane の本文検索の結果の「作成中」の知らせの行を、progress で書き直す（取り込みが終わっていれば消す）。</summary>
    Private Sub UpdateProgressRow(pane As ExplorerPane, progress As FullTextProgress)
        If pane.FullTextProgressRow Is Nothing OrElse pane.ResultRows Is Nothing Then Return
        Dim position As Integer = pane.ResultRows.IndexOf(pane.FullTextProgressRow)
        If position < 0 Then
            pane.FullTextProgressRow = Nothing
            Return
        End If
        If progress.IsBusy Then
            ' 行を差し替えて、件数を書き直す（行の数は変えないので、選択はそのまま）
            pane.FullTextProgressRow = SearchResultRow.Header(ProgressNotice(progress))
            pane.ResultRows(position) = pane.FullTextProgressRow
            pane.List.Invalidate()
            Return
        End If
        ' 取り込みが終わった。知らせの行を消す（選んでいた行を選んだまま、見ていた位置も保つ）
        pane.FullTextProgressRow = Nothing
        ' 選んでいた行は、複数でもすべて選んだまま残す（B-EX-12 (f)。M4-327）
        Dim selectedRows As New List(Of SearchResultRow)()
        For Each selectedIndex As Integer In pane.List.SelectedIndices
            If selectedIndex < pane.ResultRows.Count Then selectedRows.Add(pane.ResultRows(selectedIndex))
        Next
        Dim focusedRow As SearchResultRow = Nothing
        If pane.List.FocusedItem IsNot Nothing AndAlso pane.List.FocusedItem.Index < pane.ResultRows.Count Then focusedRow = pane.ResultRows(pane.List.FocusedItem.Index)
        Dim top As Integer = If(pane.List.VirtualListSize > 0 AndAlso pane.List.TopItem IsNot Nothing, pane.List.TopItem.Index, 0)
        Dim kept As New List(Of SearchResultRow)(pane.ResultRows)
        kept.RemoveAt(position)
        pane.List.BeginUpdate()
        Try
            pane.List.SelectedIndices.Clear()
            pane.List.VirtualListSize = 0
            pane.ResultRows = kept
            pane.List.VirtualListSize = kept.Count
            Dim firstIndex As Integer = -1
            For Each row As SearchResultRow In selectedRows
                Dim index As Integer = kept.IndexOf(row)
                If index < 0 Then Continue For
                pane.List.SelectedIndices.Add(index)
                If firstIndex < 0 Then firstIndex = index
            Next
            Dim focusedIndex As Integer = If(focusedRow Is Nothing, -1, kept.IndexOf(focusedRow))
            If focusedIndex < 0 Then focusedIndex = firstIndex
            If focusedIndex >= 0 Then pane.List.Items(focusedIndex).Focused = True
            ' 消した行より後ろを見ていたなら、1 行ずれる
            Dim newTop As Integer = Math.Min(If(top > position, top - 1, top), kept.Count - 1)
            If newTop >= 0 Then pane.List.TopItem = pane.List.Items(newTop)
        Finally
            pane.List.EndUpdate()
        End Try
        pane.List.Invalidate()
    End Sub

End Class
