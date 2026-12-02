Imports System.Threading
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

    ''' <summary>検索を使い始める（ウィンドウを開いたとき）。</summary>
    Private Sub StartSearch()
        Dim service As IndexService = AppServices.Index
        If service IsNot Nothing Then AddHandler service.Loaded, AddressOf IndexService_Loaded
        ' 最後に使ったモードで始める（02 §3.2 の「前回のモード」。M1-84b）
        ShowSearchMode(AppServices.Settings.Search.LastMode)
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
            ' クエリを消した。候補表示（M1-86）までは、表示中のフォルダのまま（検索の知らせだけを消す）
            If _searchRunner IsNot Nothing Then _searchRunner.Cancel()
            If _showingSearchMessage Then ShowSearchMessage("")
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
                                               .QuickAccess = Volatile.Read(_quickAccessSnapshot)}
        ' 次の検索のために、写しを新しくしておく（変わっていなければ、作り直さずに今の写しが返る）
        RefreshQuickAccessSnapshot()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim started As Task(Of SearchSummary) = Nothing
        Try
            ' 始めるところも Try の中に置く（Async Sub の例外は、受け取り手がなくアプリを落とすため）
            started = runner.Start(query, options, Function(index As NameIndex, result As NameSearchResult) New SearchSummary(result))
            Dim summary As SearchSummary = Await started
            If IsDisposed OrElse Not runner.IsCurrent(started) Then Return
            ShowSearchSummary(summary, watch.Elapsed)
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

    ''' <summary>検索の結果を表示する（一覧への表示は M1-85）。</summary>
    Private Sub ShowSearchSummary(summary As SearchSummary, elapsed As TimeSpan)
        ShowSearchMessage(String.Format(Globalization.CultureInfo.CurrentCulture, "{0:N0} / {1:N0} 件（{2:N0} ms）",
                                        summary.ShownCount, summary.TotalCount, elapsed.TotalMilliseconds))
    End Sub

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
    Private NotInheritable Class SearchSummary

        Public Sub New(result As NameSearchResult)
            TotalCount = result.TotalCount
            ShownCount = result.Top.Count
        End Sub

        ''' <summary>一致した項目の総数。</summary>
        Public ReadOnly Property TotalCount As Integer

        ''' <summary>表示する件数（表示の上限まで）。</summary>
        Public ReadOnly Property ShownCount As Integer

    End Class

End Class
