Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>「結果を待って開く」状態の移り（02 §3.1。M4-352）。</summary>
<TestClass>
Public Class OpenWhenReadyTests

    <TestMethod>
    Public Sub StartsNotWaiting()
        Dim wait As New OpenWhenReady()
        Assert.IsFalse(wait.IsWaiting)
        Assert.IsFalse(wait.OpensLocation)
        Assert.IsNull(wait.LastCancelReason)
    End Sub

    <TestMethod>
    Public Sub BeginKeepsLocationAndTime()
        Dim wait As New OpenWhenReady()
        wait.Begin(True, 1234L)
        Assert.IsTrue(wait.IsWaiting)
        Assert.IsTrue(wait.OpensLocation)
        Assert.AreEqual(1234L, wait.RequestedAt)
    End Sub

    <TestMethod>
    Public Sub CompleteEndsWaitingButKeepsLocation()
        Dim wait As New OpenWhenReady()
        wait.Begin(True, 5L)
        wait.Complete()
        Assert.IsFalse(wait.IsWaiting)
        ' 結果を開くときに、場所を開くかを読む
        Assert.IsTrue(wait.OpensLocation)
    End Sub

    <TestMethod>
    Public Sub CancelEndsWaitingAndRemembersReason()
        Dim wait As New OpenWhenReady()
        wait.Begin(False, 5L)
        wait.Cancel(OpenWaitCancelReason.InputChanged)
        Assert.IsFalse(wait.IsWaiting)
        Assert.AreEqual(OpenWaitCancelReason.InputChanged, wait.LastCancelReason.Value)
    End Sub

    <TestMethod>
    Public Sub CancelWhenNotWaitingIsHarmless()
        Dim wait As New OpenWhenReady()
        wait.Cancel(OpenWaitCancelReason.SearchBoxLeft)
        Assert.IsFalse(wait.IsWaiting)
    End Sub

    <TestMethod>
    Public Sub BeginAgainReplacesLocationAndTime()
        Dim wait As New OpenWhenReady()
        wait.Begin(True, 1L)
        wait.Cancel(OpenWaitCancelReason.EnterPressed)
        wait.Begin(False, 9L)
        Assert.IsTrue(wait.IsWaiting)
        Assert.IsFalse(wait.OpensLocation)
        Assert.AreEqual(9L, wait.RequestedAt)
    End Sub

End Class
