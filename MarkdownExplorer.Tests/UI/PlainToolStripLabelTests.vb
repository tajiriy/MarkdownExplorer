Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>`&` をそのまま出すツールバーのラベル（B-EX-13。M4-366。部品を作るだけで、窓は出さない）。</summary>
<TestClass>
Public Class PlainToolStripLabelTests

    <TestMethod>
    Public Sub PlainTextIsEscapedInTextThatIsDrawn()
        Dim label As New PlainToolStripLabel()
        label.PlainText = "D:\A&B\100%&.md"
        Assert.AreEqual("D:\A&&B\100%&&.md", label.Text, "描画に渡る値では、アクセスキーの印にならないよう 2 つにする")
    End Sub

    <TestMethod>
    Public Sub PlainTextReturnsOriginal()
        Dim label As New PlainToolStripLabel()
        label.PlainText = "C:\a&b\&&c"
        Assert.AreEqual("C:\a&b\&&c", label.PlainText)
    End Sub

    <TestMethod>
    Public Sub NothingAndEmptyAreEmpty()
        Dim label As New PlainToolStripLabel()
        label.PlainText = Nothing
        Assert.AreEqual("", label.PlainText)
        Assert.AreEqual("", label.Text)
    End Sub

End Class