Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search

' エクスプローラウィンドウで zip の中を名前で探す（02 §5.6 の「検索」。04 §15。M4-112）。範囲が「このフォルダ以下」「このフォルダ直下」なら、索引の代わりに
' 一覧を出したときの zip の目録から作った名前索引（ZipCatalog.CreateNameIndex）を、名前検索と同じ照合・並びで絞る。結果の行は zip の中のパスで、
' zip の中の項目と同じく開く・取り出す（シェル・OS・索引には渡さない）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>zip の中で名前を探している検索の取り消し（探していなければ Nothing）。次の入力・ほかの検索・検索をやめたときに取り消す。</summary>
    Private _zipSearchCancel As CancellationTokenSource

    ''' <summary>
    ''' zip の中で名前を探す索引（目録・かなの同一視の設定・索引）。同じ目録と設定の間は使い回す（打つたびに作り直さない）。作業のスレッドで作り、読む。
    ''' </summary>
    Private _zipSearchIndex As Tuple(Of ZipCatalog, Boolean, NameIndex)

    ''' <summary>同じ索引を 2 つの検索が同時に読まないように、作業のスレッドで順に探す（取り消した前の検索は、すぐ終わる）。</summary>
    Private ReadOnly _zipSearchLock As New Object()

    ''' <summary>zip の中の項目を、検索結果から変えようとしたときの知らせ（削除・名前の変更。07 §1 の 358）。</summary>
    Private Const ZipResultEditNotice As String = "検索結果からは、zip の中の項目を変えられません（場所を開く〔Ctrl+Enter〕と、zip の中で変えられます）"

    ''' <summary>zip の中で名前を探している検索を取り消す。</summary>
    Private Sub CancelZipSearch()
        Dim cancel As CancellationTokenSource = _zipSearchCancel
        _zipSearchCancel = Nothing
        ' 裏の検索が token を使い続けうるので、Dispose はしない（時計を持たないので放っておいてよい）
        If cancel IsNot Nothing Then cancel.Cancel()
    End Sub

    ''' <summary>
    ''' 表示中の zip の中を、範囲 scope（「このフォルダ以下」「このフォルダ直下」）で名前で探す（02 §5.6。M4-112）。索引の代わりに、一覧を出したときの目録
    ''' （zip を読み直さない。zip が変わっていれば、結果をやめたときに一覧を読み直す）から作った名前索引で、名前検索と同じ照合・並び・あいまい一致で絞る。
    ''' 利用実績・ピンの写しは使わない（zip の中の項目は数えない）。目録を読めていなければ、探さずに知らせる。text は検索ボックスの文字、query は解析したもの。
    ''' </summary>
    Private Async Sub RunZipSearch(pane As ExplorerPane, text As String, query As SearchQuery, scope As SearchScope)
        CancelSearches(pane)
        _searchWaitingForIndex = False
        Dim folder As ArchivePath = pane.Archive
        Dim catalog As ZipCatalog = pane.ArchiveCatalog
        If folder Is Nothing OrElse catalog Is Nothing Then
            _searchPending = False
            _openWhenReady = False
            ShowListMessage(pane, "zip の中を読めていないので、探せません（F5 で読み直せます）")
            Return
        End If
        Dim options As New SearchOptions With {.Mode = _searchMode, .MarkdownExtensions = AppServices.Settings.General.MarkdownExtensions.ToArray(),
                                               .SortColumn = pane.ResultSortBy, .SortDescending = pane.ResultSortDescending,
                                               .ScopePath = folder.FullPath, .ScopeChildrenOnly = scope = SearchScope.Children,
                                               .Fuzzy = AppServices.Settings.Search.FuzzySearch, .FullPath = FullPathMode,
                                               .Limit = AppServices.Settings.Search.ResultLimit}
        Dim unifyKana As Boolean = AppServices.Settings.Search.UnifyKana
        Dim zipPath As String = folder.ZipPath
        Dim cancel As New CancellationTokenSource()
        _zipSearchCancel = cancel
        Dim token As CancellationToken = cancel.Token
        Dim watch As Stopwatch = Stopwatch.StartNew()
        _searchPending = True
        Try
            ' 始めるところも Try の中に置く（Async Sub の例外は、受け取り手がなくアプリを落とすため）
            Dim presentation As SearchPresentation = Await Task.Run(
                Function()
                    SyncLock _zipSearchLock
                        token.ThrowIfCancellationRequested()
                        Dim index As NameIndex = ZipSearchIndexFor(catalog, zipPath, unifyKana, token)
                        If index Is Nothing Then Return Nothing
                        Dim result As NameSearchResult = NameSearcher.Search(index, query, options, token)
                        Return New SearchPresentation(SearchResultRows.Create(index, result, query, cancellationToken:=token, fullPathMode:=options.FullPath),
                                                      result.TotalCount, ScopeCoverage.Indexed)
                    End SyncLock
                End Function, token)
            If IsDisposed OrElse _zipSearchCancel IsNot cancel Then Return
            _zipSearchCancel = Nothing
            _searchPending = False
            If presentation Is Nothing Then
                ' zip のパスが索引の形にならない（来ないはず）
                _openWhenReady = False
                ShowListMessage(pane, "この zip の中は探せません")
                Return
            End If
            ShowResults(pane, presentation, watch, text, withoutQuickAccess:=False, inZip:=True)
        Catch ex As OperationCanceledException
            ' 次の入力・ほかの検索で取り消した（次の検索が待ちの印を引き継ぐ）
        Catch ex As SearchPatternException
            ' 正規表現（re:）が正しくない（打っている途中のことも多いので、記録しない。名前検索と同じ）
            If Not IsDisposed AndAlso _zipSearchCancel Is cancel Then
                _zipSearchCancel = Nothing
                SearchFailed()
                ShowSearchMessage("正規表現が正しくありません（" & If(ex.InnerException, CType(ex, Exception)).Message & "）")
            End If
        Catch ex As Text.RegularExpressions.RegexMatchTimeoutException
            AppServices.Log.Write(LogLevel.Info, "正規表現の照合が時間の上限を超えたので、zip の中の検索をやめた: " & text)
            If Not IsDisposed AndAlso _zipSearchCancel Is cancel Then
                _zipSearchCancel = Nothing
                SearchFailed()
                ShowSearchMessage("正規表現の照合に時間がかかりすぎるので、やめました（パターンを見直してください）")
            End If
        Catch ex As Exception
            ' 想定外（名前が長すぎるなどで索引を作れない）。記録して知らせ、入力は続けられるようにする
            AppServices.Log.Write(LogLevel.Error, "zip の中を名前で探せなかった: " & zipPath & "（" & text & "）", ex)
            If Not IsDisposed AndAlso _zipSearchCancel Is cancel Then
                _zipSearchCancel = Nothing
                SearchFailed()
                ShowSearchMessage("zip の中を探せません（" & ex.Message & "）")
            End If
        End Try
    End Sub

    ''' <summary>
    ''' catalog（zipPath の目録）から作った、zip の中で名前を探す索引（作業のスレッドで、_zipSearchLock の中で呼ぶ）。同じ目録・設定なら前のものを返す。
    ''' 作っている間も token で取り消せる（打ち直した次の検索を待たせない）。
    ''' </summary>
    Private Function ZipSearchIndexFor(catalog As ZipCatalog, zipPath As String, unifyKana As Boolean, token As CancellationToken) As NameIndex
        Dim cached As Tuple(Of ZipCatalog, Boolean, NameIndex) = Volatile.Read(_zipSearchIndex)
        If cached IsNot Nothing AndAlso cached.Item1 Is catalog AndAlso cached.Item2 = unifyKana Then Return cached.Item3
        Dim created As NameIndex = catalog.CreateNameIndex(zipPath, New TextNormalizer(unifyKana), token)
        Volatile.Write(_zipSearchIndex, Tuple.Create(catalog, unifyKana, created))
        Return created
    End Function

    ''' <summary>
    ''' 表示中の zip の目録が catalog（zip の外なら Nothing）に替わった。ほかの目録から作った索引なら手放す（zip を離れた後や読み直した後に、前の索引を
    ''' 次に探すまで持ち続けない）。UI スレッドで呼ぶ（作業のスレッドの待ち合わせは取らない。その間に作り終えた索引は、次に探すときに替わる）。
    ''' </summary>
    Private Sub ReleaseZipSearchIndex(catalog As ZipCatalog)
        Dim cached As Tuple(Of ZipCatalog, Boolean, NameIndex) = Volatile.Read(_zipSearchIndex)
        If cached IsNot Nothing AndAlso cached.Item1 IsNot catalog Then Interlocked.CompareExchange(Of Tuple(Of ZipCatalog, Boolean, NameIndex))(_zipSearchIndex, Nothing, cached)
    End Sub

    ''' <summary>zip の中の名前の索引が目録 catalog から作ったものなら手放す（その目録を出していたペインを隠した。M4-183）。UI スレッドで呼ぶ。</summary>
    Private Sub ReleaseZipSearchIndexOf(catalog As ZipCatalog)
        Dim cached As Tuple(Of ZipCatalog, Boolean, NameIndex) = Volatile.Read(_zipSearchIndex)
        If cached IsNot Nothing AndAlso cached.Item1 Is catalog Then Interlocked.CompareExchange(Of Tuple(Of ZipCatalog, Boolean, NameIndex))(_zipSearchIndex, Nothing, cached)
    End Sub

    ''' <summary>検索結果の行 row が、表示中の zip の中の項目か（zip の中で名前を探した結果の行。M4-112）。見出しの行は False。</summary>
    Private Function IsZipResultRow(pane As ExplorerPane, row As SearchResultRow) As Boolean
        Return row IsNot Nothing AndAlso row.Kind = SearchRowKind.Item AndAlso IsZipInnerPath(pane, row.FullPath)
    End Function

    ''' <summary>検索結果を出していて、選んでいる行に zip の中の項目があるか（シェル・OS・索引に渡す操作を断るため。M4-112）。</summary>
    Private ReadOnly Property ZipResultsSelected As Boolean
        Get
            If Not ActivePane.IsShowingResults OrElse ActivePane.Archive Is Nothing Then Return False
            For Each index As Integer In ActivePane.List.SelectedIndices
                If index < ActivePane.ResultRows.Count AndAlso IsZipResultRow(ActivePane, ActivePane.ResultRows(index)) Then Return True
            Next
            Return False
        End Get
    End Property

End Class
