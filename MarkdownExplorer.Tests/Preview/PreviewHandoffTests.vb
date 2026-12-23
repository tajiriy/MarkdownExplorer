Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>プレビューの「渡した版」と「出し終えた版」（B-EX-01。M4-324）。</summary>
<TestClass>
Public Class PreviewHandoffTests

    <TestMethod>
    Public Sub NothingHandedIsFinished()
        Assert.IsTrue(New PreviewHandoff().IsFinished)
    End Sub

    <TestMethod>
    Public Sub HandedButNotCompletedIsNotFinished()
        Dim handoff As New PreviewHandoff()
        handoff.Hand(3)
        Assert.IsFalse(handoff.IsFinished, "読み込み中。別の項目へ移ると結果は捨てられる")
    End Sub

    <TestMethod>
    Public Sub CompletingCurrentVersionFinishes()
        Dim handoff As New PreviewHandoff()
        handoff.Hand(3)
        handoff.Complete(3, 3)
        Assert.IsTrue(handoff.IsFinished)
    End Sub

    <TestMethod>
    Public Sub StaleCompletionDoesNotFinish()
        ' 渡した版 3 の結果が届く前に、別の項目（版 4）へ移った。遅れて来た完了は、出し終えたことにしない
        Dim handoff As New PreviewHandoff()
        handoff.Hand(3)
        handoff.Complete(3, 4)
        Assert.IsFalse(handoff.IsFinished)
    End Sub

    <TestMethod>
    Public Sub CompletionOfAnotherVersionIsIgnored()
        Dim handoff As New PreviewHandoff()
        handoff.Hand(5)
        handoff.Complete(3, 3)
        Assert.IsFalse(handoff.IsFinished)
    End Sub

    <TestMethod>
    Public Sub HandingAgainStartsOver()
        Dim handoff As New PreviewHandoff()
        handoff.Hand(3)
        handoff.Complete(3, 3)
        handoff.Hand(6)
        Assert.IsFalse(handoff.IsFinished, "次の渡しは、出し終えるまで読み込み中")
        handoff.Complete(6, 6)
        Assert.IsTrue(handoff.IsFinished)
    End Sub

End Class
