Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>読み込んだフォルダを出すときの分岐の決め（M4-352。ExplorerForm.ShowLoadedFolder から出した）。</summary>
<TestClass>
Public Class FolderShowPlanTests

    ''' <summary>ふつうの移動（フォルダの一覧から別のフォルダへ。タブの表示は出し終えている）の入力。</summary>
    Private Shared Function Move() As FolderShowInput
        Return New FolderShowInput With {.WasShown = True}
    End Function

    <TestMethod>
    Public Sub PlainMoveFollowsCameFromAndCountsUsage()
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(Move())
        Assert.IsTrue(plan.UseCameFrom)
        Assert.IsFalse(plan.KeepResults)
        Assert.IsFalse(plan.CaptureListViewState)
        Assert.IsTrue(plan.CaptureLeavingView)
        Assert.IsTrue(plan.UpdateList)
        Assert.IsFalse(plan.KeepMessage)
        Assert.IsTrue(plan.MarksTabShown)
        Assert.AreEqual(FolderHistoryUpdate.FromShown, plan.History)
        Assert.IsTrue(plan.ClearsPendingSearchView)
        Assert.IsTrue(plan.CountsUsage)
        Assert.IsTrue(plan.MayRevealInSidebar)
        Assert.AreEqual(FolderFollowUp.SelectEntry, plan.FollowUp)
    End Sub

    <TestMethod>
    Public Sub MoveFromResultsDoesNotUseCameFromButSavesTheView()
        Dim input As FolderShowInput = Move()
        input.ResultsAtStart = True
        input.IsShowingResults = True
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.IsFalse(plan.UseCameFrom)
        ' 検索結果から開いた移動は、検索結果をやめて移る（世代が同じ）
        Assert.IsFalse(plan.KeepResults)
        Assert.IsTrue(plan.CaptureLeavingView)
    End Sub

    <TestMethod>
    Public Sub LoadStartedBeforeSearchKeepsResults()
        Dim input As FolderShowInput = Move()
        input.ResultsAtStart = False
        input.IsShowingResults = True
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.IsTrue(plan.KeepResults)
        Assert.IsFalse(plan.UpdateList)
        Assert.IsFalse(plan.CaptureLeavingView)
        Assert.IsFalse(plan.MayRevealInSidebar)
        Assert.AreEqual(FolderFollowUp.KeepResultsList, plan.FollowUp)
    End Sub

    <TestMethod>
    Public Sub ResultsGenerationChangeKeepsResults()
        Dim input As FolderShowInput = Move()
        input.ResultsAtStart = True
        input.IsShowingResults = True
        input.ResultsGenerationChanged = True
        Assert.IsTrue(FolderShowPlan.Decide(input).KeepResults)
    End Sub

    <TestMethod>
    Public Sub ResultsAreNotKeptWhenNotShowingThem()
        Dim input As FolderShowInput = Move()
        input.ResultsAtStart = False
        input.IsShowingResults = False
        Assert.IsFalse(FolderShowPlan.Decide(input).KeepResults)
    End Sub

    <TestMethod>
    Public Sub RefreshOfSameFolderRestoresListStateAndKeepsMessage()
        Dim input As FolderShowInput = Move()
        input.Refresh = True
        input.SamePath = True
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.IsFalse(plan.UseCameFrom)
        Assert.IsTrue(plan.CaptureListViewState)
        Assert.IsTrue(plan.KeepMessage)
        Assert.IsFalse(plan.MarksTabShown)
        Assert.IsFalse(plan.ClearsPendingSearchView)
        Assert.IsFalse(plan.CountsUsage)
        Assert.IsFalse(plan.CaptureLeavingView)
        Assert.IsFalse(plan.MayRevealInSidebar)
        Assert.AreEqual(FolderFollowUp.RestoreListState, plan.FollowUp)
    End Sub

    <TestMethod>
    Public Sub RefreshOfOtherPathSelectsEntryWithoutKeepingMessage()
        Dim input As FolderShowInput = Move()
        input.Refresh = True
        input.SamePath = False
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.IsFalse(plan.CaptureListViewState)
        Assert.IsFalse(plan.KeepMessage)
        Assert.AreEqual(FolderFollowUp.SelectEntry, plan.FollowUp)
    End Sub

    <TestMethod>
    Public Sub RefreshWhileShowingResultsKeepsThem()
        Dim input As FolderShowInput = Move()
        input.Refresh = True
        input.IsShowingResults = True
        input.ResultsAtStart = True
        input.SamePath = True
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.IsTrue(plan.KeepResults)
        Assert.IsFalse(plan.CaptureListViewState)
        Assert.AreEqual(FolderFollowUp.KeepResultsList, plan.FollowUp)
    End Sub

    <TestMethod>
    Public Sub TabSwitchSkipsHistoryUsageAndCameFrom()
        Dim input As FolderShowInput = Move()
        input.TabSwitch = True
        input.SamePath = True
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.AreEqual(FolderHistoryUpdate.None, plan.History)
        Assert.IsFalse(plan.CountsUsage)
        Assert.IsFalse(plan.UseCameFrom)
        Assert.IsFalse(plan.CaptureLeavingView)
        Assert.IsFalse(plan.SelectsLeavingName)
        Assert.IsTrue(plan.MarksTabShown)
    End Sub

    <TestMethod>
    Public Sub MoveBeforeTabWasShownUsesUnshownHistoryAndNoCameFrom()
        Dim input As New FolderShowInput With {.WasShown = False}
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.AreEqual(FolderHistoryUpdate.FromUnshown, plan.History)
        Assert.IsFalse(plan.UseCameFrom)
    End Sub

    <TestMethod>
    Public Sub RestoreViewWinsOverListStateAndDisablesSidebarReveal()
        Dim input As FolderShowInput = Move()
        input.HasRestoreView = True
        Dim plan As FolderShowPlan = FolderShowPlan.Decide(input)
        Assert.AreEqual(FolderFollowUp.RestoreSearchView, plan.FollowUp)
        Assert.IsFalse(plan.MayRevealInSidebar)
        ' 履歴へ戻るときも、読み直しの状態は写さない（読み直しではない）
        Assert.IsFalse(plan.CaptureListViewState)
    End Sub

    <TestMethod>
    Public Sub SameFolderOpenedAgainSelectsLeavingName()
        Dim input As FolderShowInput = Move()
        input.SamePath = True
        Assert.IsTrue(FolderShowPlan.Decide(input).SelectsLeavingName)
    End Sub

    <TestMethod>
    Public Sub DriveListIsNotCountedAsUsage()
        Dim input As FolderShowInput = Move()
        input.IsDriveList = True
        Assert.IsFalse(FolderShowPlan.Decide(input).CountsUsage)
    End Sub

    <TestMethod>
    Public Sub LoadStartPlanForMoveAndRefresh()
        Dim move As FolderLoadStartPlan = FolderShowPlan.ForLoadStart(refresh:=False, resultsAtStart:=False, paneIsActive:=True)
        Assert.IsTrue(move.BumpsNavigation)
        Assert.IsTrue(move.ClearsSelectAfterReload)
        Assert.IsTrue(move.CancelsSidebarReveal)
        Assert.IsTrue(move.ShowsLoadingCount)

        Dim refresh As FolderLoadStartPlan = FolderShowPlan.ForLoadStart(refresh:=True, resultsAtStart:=False, paneIsActive:=True)
        Assert.IsFalse(refresh.BumpsNavigation)
        Assert.IsFalse(refresh.ClearsSelectAfterReload)
        Assert.IsFalse(refresh.CancelsSidebarReveal)
        Assert.IsFalse(refresh.ShowsLoadingCount)
    End Sub

    <TestMethod>
    Public Sub LoadStartPlanForInactivePaneAndResults()
        Dim inactive As FolderLoadStartPlan = FolderShowPlan.ForLoadStart(refresh:=False, resultsAtStart:=False, paneIsActive:=False)
        Assert.IsTrue(inactive.BumpsNavigation)
        Assert.IsFalse(inactive.CancelsSidebarReveal)
        Assert.IsFalse(inactive.ShowsLoadingCount)
        Dim results As FolderLoadStartPlan = FolderShowPlan.ForLoadStart(refresh:=False, resultsAtStart:=True, paneIsActive:=True)
        Assert.IsTrue(results.CancelsSidebarReveal)
        Assert.IsFalse(results.ShowsLoadingCount)
    End Sub

    <TestMethod>
    Public Sub LoadStartPlanListsProgressivelyOnlyForNewListing()
        Assert.IsTrue(FolderShowPlan.ForLoadStart(refresh:=False, resultsAtStart:=False, paneIsActive:=True).ListsProgressively)
        Assert.IsTrue(FolderShowPlan.ForLoadStart(refresh:=False, resultsAtStart:=True, paneIsActive:=False).ListsProgressively)
        Assert.IsFalse(FolderShowPlan.ForLoadStart(refresh:=True, resultsAtStart:=False, paneIsActive:=True).ListsProgressively)
        Assert.IsFalse(FolderShowPlan.ForLoadStart(False, False, True, restoresView:=True).ListsProgressively)
        Assert.IsFalse(FolderShowPlan.ForLoadStart(False, False, True, reopensShownFolder:=True).ListsProgressively)
    End Sub

End Class
