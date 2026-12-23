Imports MarkdownExplorer.Core.Startup
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>起動の引数からホストがすることの決定表（M4-357b）。</summary>
<TestClass>
Public Class LaunchPlannerTests

    Private Shared ReadOnly Extensions As String() = {".md", ".markdown"}
    Private Const Base As String = "C:\base"

    Private Shared Function Parse(ParamArray args As String()) As LaunchRequest
        Return LaunchArguments.Parse(args, Base, Extensions)
    End Function

    <TestMethod>
    Public Sub KindsMapToActions()
        Assert.AreEqual(LaunchAction.OpenDocument, LaunchPlanner.Decide(Parse("C:\a\b.md"), True, 0, 0).Action)
        Assert.AreEqual(LaunchAction.OpenLocation, LaunchPlanner.Decide(Parse("C:\a"), True, 0, 0).Action)
        ' zip の中のパスも、引数の上では場所（開くときに allowArchive:=False で見つからないパスと同じにする）
        Assert.AreEqual(LaunchAction.OpenLocation, LaunchPlanner.Decide(Parse("C:\a\b.zip\c"), False, 1, 0).Action)
        Assert.AreEqual(LaunchAction.Reject, LaunchPlanner.Decide(Parse("\\.\pipe\x"), True, 0, 0).Action)
        Assert.AreEqual(LaunchAction.ShowExplorer, LaunchPlanner.Decide(Parse(), True, 0, 0).Action)
    End Sub

    <TestMethod>
    Public Sub NoTarget_ReuseUnlessNewWindow()
        Assert.IsTrue(LaunchPlanner.Decide(Parse(), False, 1, 0).ReuseExplorer)
        Assert.IsFalse(LaunchPlanner.Decide(Parse("--new-window"), False, 1, 0).ReuseExplorer)
    End Sub

    ''' <summary>
    ''' 診断用のコマンドは、2 つ目の起動では記録だけにする。先頭が --diag- の起動は単一インスタンスの判定を通らない（M4-378）ので、これは、古い版の exe から渡ってきたときと、
    ''' 先頭以外に --diag- がある起動のための規則。
    ''' </summary>
    <TestMethod>
    Public Sub Diagnostics_OnlyFirstLaunchActs()
        Dim diag As LaunchRequest = Parse("--diag-scan", "C:\")
        Assert.AreEqual(LaunchAction.None, LaunchPlanner.Decide(diag, False, 1, 0).Action)
        Assert.AreEqual(LaunchAction.ShowExplorer, LaunchPlanner.Decide(diag, True, 0, 0).Action)
        Assert.AreEqual("診断用のコマンドは、起動中のアプリでは使わない: --diag-scan C:\", LaunchPlanner.Decide(diag, False, 1, 0).LogIgnored)
    End Sub

    <TestMethod>
    Public Sub IgnoredArguments_AreLogged()
        Assert.IsNull(LaunchPlanner.Decide(Parse("C:\a"), True, 0, 0).LogIgnored)
        Assert.AreEqual("起動の引数のうち使わなかったもの: --foo C:\b", LaunchPlanner.Decide(Parse("C:\a", "--foo", "C:\b"), True, 0, 0).LogIgnored)
    End Sub

    <TestMethod>
    Public Sub Reject_OpensStartupExplorerOnlyWhenNoWindow()
        Dim rejected As LaunchRequest = Parse("\\.\pipe\x")
        Assert.AreEqual(LaunchTargetKind.Rejected, rejected.Kind)
        ' 最初の起動は常に開く
        Assert.IsTrue(LaunchPlanner.Decide(rejected, True, 2, 1).OpenStartupExplorer)
        ' 2 つ目の起動は、見えるウィンドウも確かめ中の引数もないときだけ
        Assert.IsTrue(LaunchPlanner.Decide(rejected, False, 0, 0).OpenStartupExplorer)
        Assert.IsFalse(LaunchPlanner.Decide(rejected, False, 1, 0).OpenStartupExplorer)
        Assert.IsFalse(LaunchPlanner.Decide(rejected, False, 0, 1).OpenStartupExplorer)
    End Sub

    <TestMethod>
    Public Sub QueueAndClose_Rules()
        Assert.IsTrue(LaunchPlanner.ShouldQueue(False))
        Assert.IsFalse(LaunchPlanner.ShouldQueue(True))
        Assert.IsTrue(LaunchPlanner.ShouldCloseHost(False, False, True, 0, 0))
        Assert.IsFalse(LaunchPlanner.ShouldCloseHost(True, False, True, 0, 0))
        Assert.IsFalse(LaunchPlanner.ShouldCloseHost(False, True, True, 0, 0))
        Assert.IsFalse(LaunchPlanner.ShouldCloseHost(False, False, False, 0, 0))
        Assert.IsFalse(LaunchPlanner.ShouldCloseHost(False, False, True, 1, 0))
        Assert.IsFalse(LaunchPlanner.ShouldCloseHost(False, False, True, 0, 1))
    End Sub

End Class
