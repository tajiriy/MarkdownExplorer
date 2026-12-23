Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>読み直しをいつ始めるか（B-EX-03・B-EX-06。M4-325）。</summary>
<TestClass>
Public Class RefreshPolicyTests

    <TestMethod>
    Public Sub WatcherLoadsWhenIdle()
        Assert.AreEqual(WatcherRefreshAction.Load, RefreshPolicy.ForWatcher(showingResults:=False, loading:=False, loadIsRefresh:=False, hasFolder:=True))
        Assert.AreEqual(WatcherRefreshAction.Skip, RefreshPolicy.ForWatcher(False, False, False, hasFolder:=False))
    End Sub

    <TestMethod>
    Public Sub WatcherWaitsForResultsToClose()
        Assert.AreEqual(WatcherRefreshAction.AfterResults, RefreshPolicy.ForWatcher(showingResults:=True, loading:=True, loadIsRefresh:=True, hasFolder:=True))
    End Sub

    <TestMethod>
    Public Sub WatcherDoesNotCancelUsersMove()
        Assert.AreEqual(WatcherRefreshAction.Skip, RefreshPolicy.ForWatcher(False, loading:=True, loadIsRefresh:=False, hasFolder:=True))
    End Sub

    <TestMethod>
    Public Sub WatcherNoticeDuringRefreshIsKept()
        Assert.AreEqual(WatcherRefreshAction.Again, RefreshPolicy.ForWatcher(False, loading:=True, loadIsRefresh:=True, hasFolder:=True))
    End Sub

    <TestMethod>
    Public Sub RefreshDoesNotCancelUsersMoveExceptWhenForced()
        Assert.IsFalse(RefreshPolicy.MayStart(isRefresh:=True, force:=False, userLoadInProgress:=True))
        Assert.IsTrue(RefreshPolicy.MayStart(True, force:=True, userLoadInProgress:=True))
        Assert.IsTrue(RefreshPolicy.MayStart(True, False, userLoadInProgress:=False))
        Assert.IsTrue(RefreshPolicy.MayStart(isRefresh:=False, force:=False, userLoadInProgress:=True), "利用者の移動は、いつでも始める")
    End Sub

End Class
