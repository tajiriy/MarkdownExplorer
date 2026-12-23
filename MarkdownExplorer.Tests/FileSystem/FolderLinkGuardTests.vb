Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>フォルダの一覧のプレビューが、リンクのフォルダを選んだだけでほかの共有へ出ないこと（04 §7.1。M4-365。S-11）。偽の <see cref="ILinkProbe"/> で確かめる。</summary>
<TestClass>
Public Class FolderLinkGuardTests

    Private NotInheritable Class FakeProbe
        Implements ILinkProbe

        Public ReadOnly Map As New Dictionary(Of String, LinkProbeResult)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Asked As New List(Of String)

        Public Function Probe(path As String) As LinkProbeResult Implements ILinkProbe.Probe
            Asked.Add(path)
            Dim value As LinkProbeResult = Nothing
            If Map.TryGetValue(path, value) Then Return value
            Return LinkProbeResult.Plain
        End Function

    End Class

    Private Shared Function NewCheck(probe As FakeProbe) As ShareLeaveCheck
        Return New ShareLeaveCheck(probe, Function(p) p.StartsWith("\\", StringComparison.Ordinal))
    End Function

    <TestMethod>
    Public Sub LinkFolderToUncLeaves()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\share") = LinkProbeResult.ToLink("\\nas\share", False)
        Assert.IsTrue(FolderLinkGuard.LeavesToAnotherShare(NewCheck(probe), "C:\docs\share"))
        CollectionAssert.AreEqual({"C:\docs\share"}, probe.Asked, "選んだフォルダ自身だけを、親を文書のフォルダとして調べる")
    End Sub

    <TestMethod>
    Public Sub PlainFolderAndLocalJunctionAreRead()
        Dim probe As New FakeProbe()
        Assert.IsFalse(FolderLinkGuard.LeavesToAnotherShare(NewCheck(probe), "C:\docs\sub"))
        probe.Map("C:\docs\junc") = LinkProbeResult.ToLink("D:\pics", False)
        Assert.IsFalse(FolderLinkGuard.LeavesToAnotherShare(NewCheck(probe), "C:\docs\junc"))
    End Sub

    <TestMethod>
    Public Sub TrailingSeparatorIsIgnored()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\share") = LinkProbeResult.ToLink("\\nas\share", False)
        Assert.IsTrue(FolderLinkGuard.LeavesToAnotherShare(NewCheck(probe), "C:\docs\share\"))
    End Sub

    <TestMethod>
    Public Sub DriveRootIsNotChecked()
        Dim probe As New FakeProbe()
        Assert.IsFalse(FolderLinkGuard.LeavesToAnotherShare(NewCheck(probe), "C:\"))
        Assert.AreEqual(0, probe.Asked.Count)
    End Sub

    <TestMethod>
    Public Sub FolderOnNetworkIsNotChecked()
        Dim probe As New FakeProbe()
        probe.Map("\\nas\share\a") = LinkProbeResult.ToLink("\\other\x", False)
        Assert.IsFalse(FolderLinkGuard.LeavesToAnotherShare(NewCheck(probe), "\\nas\share\a"))
    End Sub

    <TestMethod>
    Public Sub EmptyPathIsNotChecked()
        Assert.IsFalse(FolderLinkGuard.LeavesToAnotherShare(NewCheck(New FakeProbe()), ""))
    End Sub

End Class
