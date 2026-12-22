Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>実体のないものを書き出すときの上限（S-24。M4-323）。</summary>
<TestClass>
Public Class VirtualDropLimitsTests

    ''' <summary>件数・合計の大きさ・空きの順に確かめる。上限ちょうどは書ける。</summary>
    <TestMethod>
    Public Sub ChecksCountSizeAndFreeSpace()
        Assert.AreEqual(VirtualDropProblem.None, VirtualDropLimits.Check(VirtualDropLimits.MaxItems, VirtualDropLimits.MaxTotalBytes, Nothing))
        Assert.AreEqual(VirtualDropProblem.TooManyItems, VirtualDropLimits.Check(VirtualDropLimits.MaxItems + 1, 0, Nothing))
        Assert.AreEqual(VirtualDropProblem.TooLarge, VirtualDropLimits.Check(1, VirtualDropLimits.MaxTotalBytes + 1, Nothing))
        Assert.AreEqual(VirtualDropProblem.NoSpace, VirtualDropLimits.Check(1, 1000, 999L))
        Assert.AreEqual(VirtualDropProblem.None, VirtualDropLimits.Check(1, 1000, 1000L))
        For Each problem As VirtualDropProblem In {VirtualDropProblem.TooManyItems, VirtualDropProblem.TooLarge, VirtualDropProblem.NoSpace}
            Assert.AreNotEqual("", VirtualDropLimits.Describe(problem))
        Next
        Assert.AreEqual("", VirtualDropLimits.Describe(VirtualDropProblem.None))
    End Sub

    ''' <summary>書きながら数える合計が上限を超える項目は書けない。</summary>
    <TestMethod>
    Public Sub CountsRunningTotal()
        Assert.IsTrue(VirtualDropLimits.CanWrite(0, VirtualDropLimits.MaxTotalBytes))
        Assert.IsFalse(VirtualDropLimits.CanWrite(1, VirtualDropLimits.MaxTotalBytes))
        Assert.IsFalse(VirtualDropLimits.CanWrite(0, -1))
    End Sub

End Class
