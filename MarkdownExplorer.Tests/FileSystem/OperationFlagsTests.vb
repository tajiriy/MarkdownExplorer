Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>操作中の旗（M4-360d）。</summary>
<TestClass>
Public Class OperationFlagsTests

    <TestMethod>
    Public Sub StartsIdle()
        Dim flags As New OperationFlags()
        Assert.IsFalse(flags.AnyActive)
        For Each kind As OperationKind In [Enum].GetValues(GetType(OperationKind))
            Assert.IsFalse(flags.IsActive(kind))
        Next
    End Sub

    <TestMethod>
    Public Sub BeginAndFinishOneKind()
        Dim flags As New OperationFlags()
        flags.Begin(OperationKind.Transfer)
        Assert.IsTrue(flags.IsActive(OperationKind.Transfer))
        Assert.IsFalse(flags.IsActive(OperationKind.Zip))
        Assert.IsTrue(flags.AnyActive)
        flags.Finish(OperationKind.Transfer)
        Assert.IsFalse(flags.AnyActive)
    End Sub

    <TestMethod>
    Public Sub FinishingOneKindKeepsTheOthers()
        Dim flags As New OperationFlags()
        flags.Begin(OperationKind.Shortcut)
        flags.Begin(OperationKind.Checking)
        flags.Finish(OperationKind.Checking)
        Assert.IsTrue(flags.IsActive(OperationKind.Shortcut))
        Assert.IsTrue(flags.AnyActive)
        flags.Finish(OperationKind.Shortcut)
        Assert.IsFalse(flags.AnyActive)
    End Sub

    <TestMethod>
    Public Sub FlagsDoNotCountNesting()
        ' 今までの Boolean と同じ: Begin を 2 回しても、Finish 1 回で下りる
        Dim flags As New OperationFlags()
        flags.Begin(OperationKind.Transfer)
        flags.Begin(OperationKind.Transfer)
        flags.Finish(OperationKind.Transfer)
        Assert.IsFalse(flags.AnyActive)
    End Sub

    <TestMethod>
    Public Sub FinishWithoutBeginIsHarmless()
        Dim flags As New OperationFlags()
        flags.Finish(OperationKind.Zip)
        Assert.IsFalse(flags.AnyActive)
    End Sub

    <TestMethod>
    Public Sub SetActiveFollowsTheValue()
        Dim flags As New OperationFlags()
        flags.SetActive(OperationKind.Zip, True)
        Assert.IsTrue(flags.IsActive(OperationKind.Zip))
        flags.SetActive(OperationKind.Zip, False)
        Assert.IsFalse(flags.AnyActive)
    End Sub

End Class
