Namespace Tabs

    ''' <summary>フォルダの読み込みを始めるときの、移り方の種類からのする・しないの決め（<see cref="FolderShowPlan.ForLoadStart"/>。M4-352）。</summary>
    Public NotInheritable Class FolderLoadStartPlan

        Friend Sub New(refresh As Boolean, resultsAtStart As Boolean, paneIsActive As Boolean, restoresView As Boolean, reopensShownFolder As Boolean)
            ' 時間のかかるフォルダを読めた分から出すのは、移動だけ。履歴の検索結果へ戻るときは読み終えてから。全部出ている今のフォルダを開き直すときは、
            ' 途中の一覧に減らさない（02 §5.2。M4-385）
            ListsProgressively = Not refresh AndAlso Not restoresView AndAlso Not reopensShownFolder
            ' 読み直しでなければ（移動）: 移動の版を進め、名前を変えた・作った項目を選ぶ印を捨て、サイドバーのツリーを開く途中の動きをやめる（アクティブなペイン）
            BumpsNavigation = Not refresh
            ClearsSelectAfterReload = Not refresh
            CancelsSidebarReveal = Not refresh AndAlso paneIsActive
            ' 検索結果を出していない、アクティブなペインの移動の読み込み中は、件数のところに「読み込み中…」と出す
            ShowsLoadingCount = Not refresh AndAlso Not resultsAtStart AndAlso paneIsActive
        End Sub

        ''' <summary>移動の版を進める。</summary>
        Public ReadOnly Property BumpsNavigation As Boolean

        ''' <summary>名前を変えた・作った項目を選ぶ印を捨てる。</summary>
        Public ReadOnly Property ClearsSelectAfterReload As Boolean

        ''' <summary>前のフォルダまでツリーを開いている途中なら、やめる。</summary>
        Public ReadOnly Property CancelsSidebarReveal As Boolean

        ''' <summary>件数のところに「読み込み中…」と出す。</summary>
        Public ReadOnly Property ShowsLoadingCount As Boolean

        ''' <summary>読むのに時間がかかれば、読めた分から一覧に出す。</summary>
        Public ReadOnly Property ListsProgressively As Boolean

    End Class

    ''' <summary>読み込んだフォルダを出すとき、履歴をどう更新するか。</summary>
    Public Enum FolderHistoryUpdate
        ''' <summary>更新しない（タブの切り替え）。</summary>
        None
        ''' <summary>タブの表示を出し終えていた: 離れる表示（今の項目の名前と、検索結果・候補の表示）を残して、新しい項目を足す。</summary>
        FromShown
        ''' <summary>タブの表示を出す前に移った（一覧は前のタブのもの）: 今の項目はそのままにして移る。</summary>
        FromUnshown
    End Enum

    ''' <summary>読み込んだフォルダを一覧に出した後の、選び方・見せ方。</summary>
    Public Enum FolderFollowUp
        ''' <summary>一覧は検索結果のまま（範囲つきの検索結果は、下のフォルダが替わったら検索し直す）。</summary>
        KeepResultsList
        ''' <summary>履歴の検索結果・候補の表示を出し直す。</summary>
        RestoreSearchView
        ''' <summary>読み直し前の一覧の状態（選択・フォーカス・位置）を戻し、名前を変えた・作った項目を選ぶ。</summary>
        RestoreListState
        ''' <summary>選ぶ項目（渡された名前・離れる前の名前・来た道のフォルダ）を選ぶ。なければ先頭を見える位置にする。</summary>
        SelectEntry
    End Enum

    ''' <summary>読み込んだフォルダを出すときの入力（<see cref="FolderShowPlan.Decide"/>）。ペインと読み込みの要求の、決めに使う値だけ。</summary>
    Public Structure FolderShowInput

        ''' <summary>同じフォルダの読み直し（F5・変更の監視）。</summary>
        Public Property Refresh As Boolean

        ''' <summary>タブの切り替えによる表示の出し直し。</summary>
        Public Property TabSwitch As Boolean

        ''' <summary>タブの表示を出し終えていたか（出し直している途中は一覧が空で、離れる表示はない）。</summary>
        Public Property WasShown As Boolean

        ''' <summary>読み込みを始めたとき、検索結果を出していたか。</summary>
        Public Property ResultsAtStart As Boolean

        ''' <summary>読み込みを始めてから、検索結果の世代が替わった（検索結果の表示にし直した）か。</summary>
        Public Property ResultsGenerationChanged As Boolean

        ''' <summary>今、検索結果を出しているか。</summary>
        Public Property IsShowingResults As Boolean

        ''' <summary>読み込んだパスが、表示中のフォルダと同じか。</summary>
        Public Property SamePath As Boolean

        ''' <summary>履歴の検索結果・候補の表示へ戻る要求か。</summary>
        Public Property HasRestoreView As Boolean

        ''' <summary>ドライブの一覧（印の場所）か。</summary>
        Public Property IsDriveList As Boolean

    End Structure

    ''' <summary>
    ''' 読み込んだフォルダを一覧に出すときの分岐の決め（02 §3.1・§3.8・§5.1。<c>ExplorerForm.ShowLoadedFolder</c> から出した。M4-352）。入力 = 移り方の種類
    ''' （読み直し・タブの切り替え・履歴の戻り）と今の状態、出力 = すること（履歴・選ぶ項目・検索結果を残すか、など）。ここは決めるだけで、画面は触らない。
    ''' </summary>
    Public NotInheritable Class FolderShowPlan

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 読み込みを始めるときのする・しないを決める（paneIsActive はアクティブなペインか、restoresView は履歴の検索結果・候補へ戻る要求か、
        ''' reopensShownFolder は全部出ている今のフォルダを開き直すか）。
        ''' </summary>
        Public Shared Function ForLoadStart(refresh As Boolean, resultsAtStart As Boolean, paneIsActive As Boolean, Optional restoresView As Boolean = False,
                                            Optional reopensShownFolder As Boolean = False) As FolderLoadStartPlan
            Return New FolderLoadStartPlan(refresh, resultsAtStart, paneIsActive, restoresView, reopensShownFolder)
        End Function

        ''' <summary>入力から、することを決める。</summary>
        Public Shared Function Decide(input As FolderShowInput) As FolderShowPlan
            Dim plan As New FolderShowPlan()
            ' 上のフォルダへ移るなら来た道のフォルダを使う。フォルダの一覧から移ったときだけ（タブの切り替えと、表示を出す前は、離れるのが別のタブのフォルダ。
            ' 検索結果・候補から開いたのは、来た道を戻ったのではない）
            plan.UseCameFrom = Not (input.Refresh OrElse input.TabSwitch OrElse Not input.WasShown OrElse input.ResultsAtStart)
            ' 検索結果を出している間に終わった読み込みのうち、検索の前に始めたものと読み直しは、一覧を検索結果のまま、表示中のフォルダだけを替える（M1-85）
            plan.KeepResults = input.IsShowingResults AndAlso (input.Refresh OrElse Not input.ResultsAtStart OrElse input.ResultsGenerationChanged)
            plan.CaptureListViewState = input.Refresh AndAlso input.SamePath AndAlso Not plan.KeepResults
            plan.CaptureLeavingView = Not input.Refresh AndAlso Not plan.KeepResults AndAlso Not input.TabSwitch
            plan.UpdateList = Not plan.KeepResults
            plan.KeepMessage = input.Refresh AndAlso input.SamePath
            plan.MarksTabShown = Not input.Refresh
            plan.History = If(input.TabSwitch, FolderHistoryUpdate.None, If(input.WasShown, FolderHistoryUpdate.FromShown, FolderHistoryUpdate.FromUnshown))
            plan.ClearsPendingSearchView = Not input.Refresh
            plan.CountsUsage = Not input.Refresh AndAlso Not input.TabSwitch AndAlso Not input.IsDriveList
            plan.SelectsLeavingName = input.SamePath AndAlso Not input.TabSwitch
            plan.MayRevealInSidebar = Not input.Refresh AndAlso Not plan.KeepResults AndAlso Not input.HasRestoreView
            If plan.KeepResults Then
                plan.FollowUp = FolderFollowUp.KeepResultsList
            ElseIf input.HasRestoreView Then
                plan.FollowUp = FolderFollowUp.RestoreSearchView
            ElseIf plan.CaptureListViewState Then
                plan.FollowUp = FolderFollowUp.RestoreListState
            Else
                plan.FollowUp = FolderFollowUp.SelectEntry
            End If
            Return plan
        End Function

        ''' <summary>来た道のフォルダを求めて、選ぶ候補にする。</summary>
        Public Property UseCameFrom As Boolean

        ''' <summary>一覧は検索結果のまま、表示中のフォルダだけを替える。</summary>
        Public Property KeepResults As Boolean

        ''' <summary>読み直し前の一覧の状態（選択・フォーカス・位置）を写しておく。</summary>
        Public Property CaptureListViewState As Boolean

        ''' <summary>離れる検索結果・候補の表示を、履歴に残すために写す。</summary>
        Public Property CaptureLeavingView As Boolean

        ''' <summary>一覧を替える（検索結果を残すときは替えない）。</summary>
        Public Property UpdateList As Boolean

        ''' <summary>ステータスバーの知らせを残す（同じフォルダの読み直し）。</summary>
        Public Property KeepMessage As Boolean

        ''' <summary>タブの表示を出し終えたとする（読み直しでなければ）。</summary>
        Public Property MarksTabShown As Boolean

        ''' <summary>履歴の更新のしかた。</summary>
        Public Property History As FolderHistoryUpdate

        ''' <summary>作り直すのを待っていた検索結果・候補の表示を捨てる。</summary>
        Public Property ClearsPendingSearchView As Boolean

        ''' <summary>利用として数える。</summary>
        Public Property CountsUsage As Boolean

        ''' <summary>選ぶ名前が渡されていないとき、離れる前にフォーカスのあった項目の名前を使う（同じフォルダを開き直したとき）。使わなければ来た道のフォルダ。</summary>
        Public Property SelectsLeavingName As Boolean

        ''' <summary>サイドバーのツリーを表示したフォルダまで開く候補（ほかの条件は、画面の状態を見て決める）。</summary>
        Public Property MayRevealInSidebar As Boolean

        ''' <summary>一覧に出した後の選び方・見せ方。</summary>
        Public Property FollowUp As FolderFollowUp

    End Class

End Namespace
