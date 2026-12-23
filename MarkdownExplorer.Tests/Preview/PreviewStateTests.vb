Imports System.Threading
Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>プレビューの版と状態の持ち主（RF-04。M4-351）。状態の移りを確かめる。</summary>
<TestClass>
Public Class PreviewStateTests

    Private Shared Function Item(path As String) As PreviewTarget
        Return PreviewTarget.ForItem(path, False, 10, DateTime.MinValue, New String() {".md"})
    End Function

    <TestMethod>
    Public Sub StartsEmpty()
        Dim state As New PreviewState()
        Assert.AreEqual(0, state.Version)
        Assert.IsFalse(state.Retry)
        Assert.IsFalse(state.IsLoading)
        Assert.IsTrue(state.IsHandoffFinished)
        Assert.AreEqual(PreviewKind.None, state.Target.Kind)
        Assert.AreEqual(PreviewKind.None, state.ShownTarget.Kind)
    End Sub

    <TestMethod>
    Public Sub AdvanceMakesOldVersionsStale()
        Dim state As New PreviewState()
        Dim first As Integer = state.Advance()
        Assert.IsTrue(state.IsCurrent(first))
        Dim second As Integer = state.Advance()
        Assert.AreEqual(first + 1, second)
        Assert.IsFalse(state.IsCurrent(first), "新しい読み込みを始めたら、前の結果は捨てる")
        Assert.IsTrue(state.IsCurrent(second))
    End Sub

    <TestMethod>
    Public Sub BeginSelectionClearsRetryAndSetsTarget()
        Dim state As New PreviewState()
        state.Retry = True
        Dim target As PreviewTarget = Item("C:\a.md")
        Dim version As Integer = state.BeginSelection(target)
        Assert.IsFalse(state.Retry)
        Assert.AreSame(target, state.Target)
        Assert.AreEqual(state.Version, version)
    End Sub

    <TestMethod>
    Public Sub BeginSelectionForgetsShownTargetWhileHandoffUnfinished()
        ' 渡したが出し終えていない間に別の項目へ移ると、出していないことにする（戻したときに読み直す。B-EX-01）
        Dim state As New PreviewState()
        Dim first As PreviewTarget = Item("C:\a.md")
        Dim version As Integer = state.BeginSelection(first)
        state.Hand(first, version)
        Assert.AreSame(first, state.ShownTarget)
        state.BeginSelection(Item("C:\b.md"))
        Assert.IsNull(state.ShownTarget)
    End Sub

    <TestMethod>
    Public Sub BeginSelectionKeepsShownTargetWhenHandoffFinished()
        Dim state As New PreviewState()
        Dim first As PreviewTarget = Item("C:\a.md")
        Dim version As Integer = state.BeginSelection(first)
        state.Hand(first, version)
        state.Complete(version)
        state.BeginSelection(Item("C:\b.md"))
        Assert.AreSame(first, state.ShownTarget)
    End Sub

    <TestMethod>
    Public Sub StaleCompleteDoesNotFinishHandoff()
        Dim state As New PreviewState()
        Dim first As PreviewTarget = Item("C:\a.md")
        Dim version As Integer = state.BeginSelection(first)
        state.Hand(first, version)
        state.Advance()
        state.Complete(version)
        Assert.IsFalse(state.IsHandoffFinished)
    End Sub

    <TestMethod>
    Public Sub BeginSelectionForgetsShownTargetAfterStaleComplete()
        ' 渡した後に版が進み、古い版の「出し終えた」が届いても、出し終えたことにはならない。次に選ぶと、出していないことにする（B-EX-01）
        Dim state As New PreviewState()
        Dim first As PreviewTarget = Item("C:\a.md")
        Dim version As Integer = state.BeginSelection(first)
        state.Hand(first, version)
        state.Advance()
        state.Complete(version)
        state.BeginSelection(Item("C:\b.md"))
        Assert.IsNull(state.ShownTarget)
    End Sub

    <TestMethod>
    Public Sub BeginSelectionKeepsShownTargetWhenNothingWasHanded()
        ' 何も渡していない（出し終わりを待っていない）ときは、出した項目の覚えを消さない
        Dim state As New PreviewState()
        Dim shown As PreviewTarget = Item("C:\a.md")
        state.ShownTarget = shown
        state.BeginSelection(Item("C:\b.md"))
        Assert.AreSame(shown, state.ShownTarget)
    End Sub

    <TestMethod>
    Public Sub ShowSerialAdvances()
        Dim state As New PreviewState()
        Dim before As Integer = state.ShowSerial
        state.NextShowSerial()
        Assert.AreEqual(before + 1, state.ShowSerial)
    End Sub

    <TestMethod>
    Public Sub LoadingEndsOnlyForTheSameVersion()
        Dim state As New PreviewState()
        state.BeginLoading(3)
        Assert.IsTrue(state.IsLoading)
        state.BeginLoading(4)
        state.EndLoading(3)
        Assert.IsTrue(state.IsLoading, "後から始めた読み込みの印を、前の読み込みの終わりで消さない")
        state.EndLoading(4)
        Assert.IsFalse(state.IsLoading)
    End Sub

    <TestMethod>
    Public Sub AutoReloadRemembersCurrentVersion()
        Dim state As New PreviewState()
        Dim version As Integer = state.Advance()
        Assert.IsFalse(state.IsAutoReload(version))
        state.MarkAutoReload()
        Assert.IsTrue(state.IsAutoReload(version))
        Dim next2 As Integer = state.Advance()
        Assert.IsFalse(state.IsAutoReload(next2))
    End Sub

    <TestMethod>
    Public Sub BeginConversionCancelsThePreviousOne()
        Dim state As New PreviewState()
        Dim first As CancellationToken = state.BeginConversion()
        Assert.IsFalse(first.IsCancellationRequested)
        Dim second As CancellationToken = state.BeginConversion()
        Assert.IsTrue(first.IsCancellationRequested)
        Assert.IsFalse(second.IsCancellationRequested)
        state.CancelConversion()
        Assert.IsTrue(second.IsCancellationRequested)
    End Sub

    <TestMethod>
    Public Sub CancelConversionWithoutOneIsHarmless()
        Dim state As New PreviewState()
        state.CancelConversion()
        state.CancelConversion()
    End Sub

End Class
