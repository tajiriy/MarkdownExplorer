Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Viewer

''' <summary>
''' Markdown クイックオープン（Ctrl+P。02 §7.4・03 §2.1。M2-52）。名前索引で Markdown だけを探し（照合・正規化・並びは名前検索と同じ。モードは Markdown、
''' 範囲は全体）、上位 <see cref="MaxResults"/> 件を出す。入力が空のときは、よく使う・最近使った Markdown を出す。Enter で開き（<see cref="Chosen"/>）、
''' Esc・ほかのウィンドウへ移ると閉じる。配置と表示文字列はデザイナにあり、ここには表示のロジックだけを書く。
''' </summary>
Public Class QuickOpenForm

    ''' <summary>出す件数の上限。</summary>
    Friend Const MaxResults As Integer = 50

    ''' <summary>一覧の「名前」「場所」の列の幅（96 DPI・既定のフォントでの値）。</summary>
    Private Const NameColumnWidth As Integer = 200
    Private Const LocationColumnWidth As Integer = 330

    ''' <summary>
    ''' 選んだ文書を開く（パスと大きさと、ステータスバーに出す知らせ〔なければ Nothing。表示用の表記で開けなかったとき。07 §1 #315〕。開く前に呼ぶ側が
    ''' 大きい文書を確かめる）。開く前にビューワが設定する。
    ''' </summary>
    Friend Property Chosen As Action(Of String, Long, String)

    ''' <summary>
    ''' 表示中の文書のフォルダ（先頭の <c>./</c> で、このフォルダの直下を探す。02 §3.4、M4-05）。文書がなければ Nothing（<c>./</c> は外して全体を探す）。
    ''' 開く前にビューワが設定する。
    ''' </summary>
    Friend Property DocumentFolder As String

    ''' <summary>
    ''' 先頭の <c>./</c> を使えないときの知らせ（zip の中の文書を出している間。根の zip は索引に入っていない。02 §5.6。M4-108a）。Nothing なら、
    ''' <see cref="DocumentFolder"/> のとおりにする。開く前にビューワが設定する。
    ''' </summary>
    Friend Property ScopeUnavailableText As String

    ''' <summary>一覧に出している行（一覧の行と同じ順）。</summary>
    Private _rows As New List(Of SearchResultRow)()

    ''' <summary>名前検索（索引を作り直したら作り直す）。</summary>
    Private _runner As NameSearchRunner
    Private _runnerStore As IndexStore

    ''' <summary>並びに使う利用実績・ピンの写し（作れなければ Nothing。並びは名前の一致だけになる）。</summary>
    Private _quickAccess As QuickAccessSnapshot

    ''' <summary>表示を作り直した回数（古い結果は出さない）。</summary>
    Private _version As Integer

    ''' <summary>索引の読み込みを待っている（読み込み終えたら、同じ入力で探す）。</summary>
    Private _waitingForIndex As Boolean

    ''' <summary>開く文書を選んで閉じる途中（ほかのウィンドウへ移ったことで、もう一度閉じない）。</summary>
    Private _closing As Boolean

    ''' <summary>今の入力の結果を待っている（その間の Enter では、前の入力の行を開かない）。</summary>
    Private _pending As Boolean

    ''' <summary>結果を待つ間に Enter を押した（結果が出たら、選んだ行を開く）。</summary>
    Private _openWhenReady As Boolean

    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる。子の Load より前に当てる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
    End Sub

    Private Sub QuickOpenForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 窓が最初から拡大率の違うモニターにあれば、DPI の変化の知らせを自分で送って、WinForms に拡大させる（位置の中心は保つ。M4-371）
        DpiHandles.SyncToMonitor(Me)
        ' 開いたビューワの本文の上の中ほどに出す（持ち主が拡大率の違うモニターにあれば、移った後の大きさでもう一度置く）
        DpiHandles.PlaceAcrossMonitors(Me, AddressOf PlaceOverOwner)
        ' 一覧の列の幅は、WinForms が DPI にも画面のフォントで広げた配置にも合わせないので、置いた後の DPI で合わせる（04 §1）
        ApplyColumnWidths()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then AddHandler service.Loaded, AddressOf IndexService_Loaded
        ' Markdown から起動して名前索引の読み込みを遅らせていたら、スナップショットの読み込みだけを始める（04 §10、M2-57）
        AppServices.EnsureIndexLoaded()
        LoadQuickAccess()
        ShowCandidates()
    End Sub

    ''' <summary>持ち主（ビューワ）の本文の上の中ほどに置く。字下げは持ち主の DPI で決める（持ち主のモニターでの画素）。</summary>
    Private Sub PlaceOverOwner()
        If Owner Is Nothing Then Return
        Dim client As Rectangle = Owner.RectangleToScreen(Owner.ClientRectangle)
        Location = New Point(client.Left + Math.Max(0, (client.Width - Width) \ 2), client.Top + Owner.LogicalToDeviceUnits(32))
    End Sub

    ''' <summary>一覧の列の幅を、今の DPI・画面のフォントに合わせる（WinForms は合わせない。96 DPI・既定のフォントでの値で持つ）。</summary>
    Private Sub ApplyColumnWidths()
        NameColumn.Width = UiFonts.LayoutUnits(Me, NameColumnWidth)
        LocationColumn.Width = UiFonts.LayoutUnits(Me, LocationColumnWidth)
    End Sub

    ''' <summary>フォームの DPI が変わった。フォームの拡大の後で列の幅を合わせ直す（このイベントは拡大の前に来る）。</summary>
    Private Sub QuickOpenForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed Then ApplyColumnWidths()))
    End Sub

    Private Sub QuickOpenForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        SearchTimer.Stop()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then RemoveHandler service.Loaded, AddressOf IndexService_Loaded
        If _runner IsNot Nothing Then
            _runner.Dispose()
            _runner = Nothing
        End If
    End Sub

    ''' <summary>ほかのウィンドウへ移った（ビューワをクリックしたなど）。閉じる。</summary>
    Private Sub QuickOpenForm_Deactivate(sender As Object, e As EventArgs) Handles MyBase.Deactivate
        If _closing Then Return
        _closing = True
        Close()
    End Sub

    ''' <summary>並びに使う利用実績・ピンの写しを、UI スレッドの外で作る（できたら、打っている入力で探し直す）。</summary>
    Private Async Sub LoadQuickAccess()
        Try
            Dim pending As Task(Of AppServices.QuickAccessStartup) = AppServices.QuickAccess
            If pending Is Nothing Then Return
            Dim startup As AppServices.QuickAccessStartup = Await pending
            If startup.Ranking Is Nothing OrElse IsDisposed Then Return
            Dim snapshot As QuickAccessSnapshot = Await Task.Run(Function() startup.Ranking.GetSnapshot())
            If IsDisposed Then Return
            _quickAccess = snapshot
            If QueryBox.Text.Trim().Length > 0 Then RunSearch()
        Catch ex As Exception
            ' データベースを読めなかった（使用中など）。名前の一致だけで並べる
            AppServices.Log.Write(LogLevel.Warning, "クイックオープン: 並びに使う利用実績・ピンを読めなかった", ex)
        End Try
    End Sub

    Private Sub QueryBox_TextChanged(sender As Object, e As EventArgs) Handles QueryBox.TextChanged
        SearchTimer.Stop()
        SearchTimer.Start()
    End Sub

    Private Sub SearchTimer_Tick(sender As Object, e As EventArgs) Handles SearchTimer.Tick
        SearchTimer.Stop()
        RunSearch()
    End Sub

    ''' <summary>入力で探す（UI スレッド）。空なら候補を出す。今の入力の結果だけを出す。</summary>
    Private Async Sub RunSearch()
        If IsDisposed Then Return
        Dim text As String = QueryBox.Text
        _waitingForIndex = False
        If String.IsNullOrWhiteSpace(text) Then
            ShowCandidates()
            Return
        End If
        _version += 1
        Dim version As Integer = _version
        _pending = True
        ' 先頭の ./ は、表示中の文書のフォルダの直下を探す（ほかの解析より先に外す。02 §3.4、M4-05）
        Dim queryText As String = Nothing
        Dim scoped As Boolean = ScopePrefix.TryStrip(text, queryText)
        If scoped AndAlso ScopeUnavailableText IsNot Nothing Then
            ' zip の中の文書では、./ は使えない（全体を探さずに知らせる。M4-108a）
            If _runner IsNot Nothing Then _runner.Cancel()
            _pending = False
            _openWhenReady = False
            ShowRows(New List(Of SearchResultRow)(), ScopeUnavailableText)
            Return
        End If
        Dim childrenOnly As Boolean = scoped AndAlso DocumentFolder IsNot Nothing
        Dim query As SearchQuery = SearchQuery.Parse(queryText)
        ' 語が残らない入力（`!` だけなど）は、直前の表示を残す（名前検索と同じ）
        If query.IsEmpty Then
            _pending = False
            _openWhenReady = False
            Return
        End If
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        If store Is Nothing Then
            ' 索引の読み込みを待つ（読み込み終えたら、同じ入力で探す。02 §7.4）
            If _runner IsNot Nothing Then _runner.Cancel()
            _waitingForIndex = service IsNot Nothing
            ShowRows(New List(Of SearchResultRow)(), If(service Is Nothing, "名前索引を使えません（ログを確認してください）", "索引を読み込み中…（読み込みが終わったら探します）"))
            Return
        End If
        If store IsNot _runnerStore Then
            If _runner IsNot Nothing Then _runner.Dispose()
            _runner = New NameSearchRunner(store)
            _runnerStore = store
        End If
        Dim runner As NameSearchRunner = _runner
        ' 照合・並びは名前検索と同じ（02 §7.4。あいまい一致は、部分一致の後ろに続ける。区切りの見出しは出さない）
        Dim options As New SearchOptions With {.Mode = SearchMode.Markdown, .MarkdownExtensions = AppServices.Settings.General.MarkdownExtensions.ToArray(),
                                               .QuickAccess = _quickAccess, .Fuzzy = AppServices.Settings.Search.FuzzySearch,
                                               .ScopePath = If(childrenOnly, DocumentFolder, Nothing), .ScopeChildrenOnly = childrenOnly}
        Dim unavailableRoots As HashSet(Of UShort) = service.GetUnavailableRootIds()
        Dim started As Task(Of Tuple(Of List(Of SearchResultRow), Integer, ScopeCoverage)) = Nothing
        Try
            ' 表示用の行は、検索と同じ読み取りのロックの中で作る（項目の番号をロックの外へ持ち越さない）
            started = runner.Start(query, options,
                                   Function(index As NameIndex, result As NameSearchResult)
                                       Dim items As List(Of SearchResultRow) = SearchResultRows.Create(index, result, query, options.QuickAccess, unavailableRoots:=unavailableRoots).
                                           Where(Function(row) row.Kind = SearchRowKind.Item AndAlso Not row.IsFolder).Take(MaxResults).ToList()
                                       ' 先頭の ./ のとき、文書のフォルダが索引のどこまでにあるか（対象外なら、見つからないのではなく探せないと知らせる。M4-23）。
                                       ' .md から起動して、まだルートを決めていない間は判定できないので、知らせない
                                       Dim coverage As ScopeCoverage = If(childrenOnly AndAlso service.IsRootLayoutReady, service.GetScopeCoverage(index, DocumentFolder), ScopeCoverage.Indexed)
                                       Return Tuple.Create(items, result.TotalCount, coverage)
                                   End Function)
            Dim found As Tuple(Of List(Of SearchResultRow), Integer, ScopeCoverage) = Await started
            If IsDisposed OrElse version <> _version OrElse Not runner.IsCurrent(started) Then Return
            Dim rows As List(Of SearchResultRow) = found.Item1
            Dim status As String
            If rows.Count = 0 AndAlso found.Item3 = ScopeCoverage.NotIndexed Then
                status = "この文書のフォルダは索引の対象外です（「./」は索引の中のフォルダを探します）"
            ElseIf rows.Count = 0 AndAlso found.Item3 = ScopeCoverage.Partial Then
                status = "見つかりません（この文書のフォルダは、一部だけが索引の対象です）"
            ElseIf rows.Count = 0 Then
                status = "見つかりません"
            ElseIf found.Item2 > rows.Count Then
                status = "上位 " & rows.Count & " 件（全 " & found.Item2.ToString("N0") & " 件）"
            Else
                status = rows.Count & " 件"
            End If
            If rows.Count > 0 AndAlso found.Item3 = ScopeCoverage.Partial Then status &= "（この文書のフォルダは、一部だけが索引の対象です）"
            ShowRows(rows, status)
        Catch ex As OperationCanceledException
            ' 次の入力で取り消した
        Catch ex As ObjectDisposedException When IsDisposed
            ' 閉じた
        Catch ex As SearchPatternException
            ' 正規表現（re:）が正しくない（打っている途中のことも多いので、記録しない。M3-32）
            If Not IsDisposed AndAlso version = _version Then ShowRows(New List(Of SearchResultRow)(), "正規表現が正しくありません（" & If(ex.InnerException, CType(ex, Exception)).Message & "）")
        Catch ex As Text.RegularExpressions.RegexMatchTimeoutException
            ' 正規表現の照合が時間の上限を超えた（M3-32）
            AppServices.Log.Write(LogLevel.Info, "クイックオープン: 正規表現の照合が時間の上限を超えたので、やめた: " & text)
            If Not IsDisposed AndAlso version = _version Then ShowRows(New List(Of SearchResultRow)(), "正規表現の照合に時間がかかりすぎるので、やめました")
        Catch ex As Exception
            ' 索引が使えなくなったなど。記録して知らせ、入力は続けられるようにする
            AppServices.Log.Write(LogLevel.Error, "クイックオープン: 探せなかった: " & text, ex)
            If Not IsDisposed AndAlso version = _version Then ShowRows(New List(Of SearchResultRow)(), "探せません（" & ex.Message & "）")
        End Try
    End Sub

    ''' <summary>入力が空のときの候補（よく使う・最近使った Markdown）を出す。データベースと索引は UI スレッドの外で読む。</summary>
    Private Async Sub ShowCandidates()
        _version += 1
        Dim version As Integer = _version
        _pending = True
        If _runner IsNot Nothing Then _runner.Cancel()
        Dim extensions As String() = AppServices.Settings.General.MarkdownExtensions.ToArray()
        Dim rows As List(Of SearchResultRow)
        Try
            rows = Await Task.Run(Function() BuildCandidateRows(extensions))
        Catch ex As Exception
            ' データベース・索引を読めなかった（記録して、候補なしで続ける）
            AppServices.Log.Write(LogLevel.Warning, "クイックオープン: 候補を作れなかった", ex)
            rows = New List(Of SearchResultRow)()
        End Try
        If IsDisposed OrElse version <> _version OrElse QueryBox.Text.Trim().Length > 0 Then Return
        ShowRows(rows, If(rows.Count = 0, "名前を打って探します（よく使う・最近使った Markdown はまだありません）", "よく使う・最近使った Markdown"))
    End Sub

    ''' <summary>候補の行を作る（UI スレッドの外で呼ぶ）。利用実績を読めないときは空。</summary>
    Private Shared Function BuildCandidateRows(extensions As String()) As List(Of SearchResultRow)
        Dim pending As Task(Of AppServices.QuickAccessStartup) = AppServices.QuickAccess
        If pending Is Nothing Then Return New List(Of SearchResultRow)()
        Dim startup As AppServices.QuickAccessStartup = pending.Result
        If startup.Usage Is Nothing OrElse startup.Recent Is Nothing Then Return New List(Of SearchResultRow)()
        ' 起動している間は並びを保つ（02 §4.3、M4-07）
        Dim candidates As List(Of CandidatePath) = QuickOpenCandidates.SelectFrom(startup.Usage, startup.Recent, extensions, MaxResults, AppServices.QuickAccessOrders)
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        Dim unavailableRoots As HashSet(Of UShort) = If(service Is Nothing, Nothing, service.GetUnavailableRootIds())
        Return If(store Is Nothing, SearchResultRows.FromCandidates(Nothing, candidates),
                  store.Read(Function(index As NameIndex) SearchResultRows.FromCandidates(index, candidates, unavailableRoots)))
    End Function

    ''' <summary>行を一覧に出し、先頭を選ぶ。未接続のルートの中の行・見つからない行は、灰色にする。</summary>
    Private Sub ShowRows(rows As List(Of SearchResultRow), status As String)
        _rows = rows
        ResultList.BeginUpdate()
        Try
            ResultList.Items.Clear()
            For Each row As SearchResultRow In rows
                ' 入力が空のときの候補は、表示用の表記で出す（07 §1 #315。入力で探した結果は索引の表記）
                Dim item As New ListViewItem(row.Name) With {.ToolTipText = If(row.DisplayPath, row.FullPath)}
                item.SubItems.Add(If(row.DisplayLocation, ""))
                If row.Status = SearchRowStatus.RootUnavailable OrElse row.Status = SearchRowStatus.Unavailable OrElse row.Status = SearchRowStatus.Missing Then
                    item.ForeColor = SystemColors.GrayText
                End If
                ResultList.Items.Add(item)
            Next
            If ResultList.Items.Count > 0 Then
                ResultList.Items(0).Selected = True
                ResultList.Items(0).Focused = True
            End If
        Finally
            ResultList.EndUpdate()
        End Try
        StatusLabel.Text = If(status, "")
        _pending = False
        ' 結果を待つ間に Enter を押していたら、選んだ行（先頭）を開く
        If _openWhenReady Then
            _openWhenReady = False
            If rows.Count > 0 Then OpenSelected()
        End If
    End Sub

    ''' <summary>索引を読み込み終えた（索引の作業のスレッドから）。待っていたら、同じ入力で探す。</summary>
    Private Sub IndexService_Loaded(sender As Object, e As EventArgs)
        If Not _waitingForIndex OrElse IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(
                Sub()
                    If IsDisposed OrElse Not _waitingForIndex Then Return
                    RunSearch()
                End Sub))
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>選んでいる行の番号（なければ -1）。</summary>
    Private Function SelectedIndex() As Integer
        Return If(ResultList.SelectedIndices.Count = 0, -1, ResultList.SelectedIndices(0))
    End Function

    ''' <summary>選んでいる行を delta だけ動かす（端で止まる）。</summary>
    Private Sub MoveSelection(delta As Integer)
        Dim count As Integer = ResultList.Items.Count
        If count = 0 Then Return
        Dim index As Integer = Math.Max(0, Math.Min(count - 1, Math.Max(SelectedIndex(), 0) + delta))
        ResultList.Items(index).Selected = True
        ResultList.Items(index).Focused = True
        ResultList.EnsureVisible(index)
    End Sub

    ''' <summary>
    ''' 選んでいる文書を開いて、閉じる。打った後の待ちの間・結果を待つ間は、前の入力の行を開かず、今の入力の結果が出てから先頭（選んだ行）を開く。
    ''' 灰色の行（未接続のルートの中・見つからない）も開き、読めなければビューワが知らせる。候補の行に表示用の表記があれば、閉じてから、その表記が今も
    ''' 同じ場所を指すかを UI スレッドの外で確かめて開く（指さなければ照合用の表記で開いて知らせる。02 §4.2、07 §1 #315）。
    ''' </summary>
    Private Sub OpenSelected()
        If SearchTimer.Enabled Then
            SearchTimer.Stop()
            _openWhenReady = True
            RunSearch()
            Return
        End If
        If _pending Then
            _openWhenReady = True
            Return
        End If
        Dim index As Integer = SelectedIndex()
        If index < 0 OrElse index >= _rows.Count Then Return
        Dim row As SearchResultRow = _rows(index)
        Dim chosen As Action(Of String, Long, String) = Me.Chosen
        _closing = True
        Close()
        If chosen Is Nothing Then Return
        If row.DisplayPath Is Nothing Then
            chosen(row.FullPath, row.Size, Nothing)
        Else
            OpenDisplayPath(chosen, row)
        End If
    End Sub

    ''' <summary>
    ''' 候補の行を、表示用の表記で開く（今も同じ場所を指すかを UI スレッドの外で確かめてから。指さなければ照合用の表記で開いて、その知らせを渡す。
    ''' 07 §1 #315）。クイックオープンは閉じた後なので、画面には触れない。
    ''' </summary>
    Private Shared Async Sub OpenDisplayPath(chosen As Action(Of String, Long, String), row As SearchResultRow)
        Try
            Dim target As String = Await AppServices.ChooseOpenPathAsync(row.DisplayPath, row.FullPath)
            Dim notice As String = Nothing
            If Not String.Equals(target, row.DisplayPath, StringComparison.Ordinal) Then
                AppServices.Log.Write(LogLevel.Info, "クイックオープン: 表示用の表記が別の場所を指すので、照合用の表記で開く: " & row.DisplayPath & " → " & target)
                notice = AppServices.DisplayPathFallbackNotice(target)
            End If
            chosen(target, row.Size, notice)
        Catch ex As Exception
            ' 想定外（開く処理の途中など）。記録する（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "クイックオープン: 表示用の表記で開く途中で想定外のエラー: " & row.DisplayPath, ex)
        End Try
    End Sub

    ''' <summary>↑↓・PageUp/PageDown は一覧の選択を動かし、Enter で開き、Esc で閉じる（入力の欄にフォーカスがあっても効く）。</summary>
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.Escape
                _closing = True
                Close()
                Return True
            Case Keys.Enter
                OpenSelected()
                Return True
            Case Keys.Down
                MoveSelection(1)
                Return True
            Case Keys.Up
                MoveSelection(-1)
                Return True
            Case Keys.PageDown
                MoveSelection(10)
                Return True
            Case Keys.PageUp
                MoveSelection(-10)
                Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Sub ResultList_ItemActivate(sender As Object, e As EventArgs) Handles ResultList.ItemActivate
        OpenSelected()
    End Sub

End Class
