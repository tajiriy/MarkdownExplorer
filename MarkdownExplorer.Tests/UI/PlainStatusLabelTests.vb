Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>`&` をそのまま出すステータスバーのラベル（B-EX-13。M4-326。部品を作るだけで、窓は出さない）。</summary>
<TestClass>
Public Class PlainStatusLabelTests

    <TestMethod>
    Public Sub PlainTextIsEscapedInTextThatIsDrawn()
        Dim label As New PlainStatusLabel()
        label.PlainText = "A&B 100%&"
        Assert.AreEqual("A&&B 100%&&", label.Text, "描画に渡る値では、アクセスキーの印にならないよう 2 つにする")
    End Sub

    <TestMethod>
    Public Sub PlainTextReturnsOriginal()
        Dim label As New PlainStatusLabel()
        label.PlainText = "C:\a&b\&&c"
        Assert.AreEqual("C:\a&b\&&c", label.PlainText)
    End Sub

    <TestMethod>
    Public Sub NothingAndEmptyAreEmpty()
        Dim label As New PlainStatusLabel()
        label.PlainText = Nothing
        Assert.AreEqual("", label.PlainText)
        Assert.AreEqual("", label.Text)
        label.PlainText = "x"
        label.PlainText = ""
        Assert.AreEqual("", label.Text)
    End Sub

    <TestMethod>
    Public Sub TextWithoutAmpersandIsUnchanged()
        Dim label As New PlainStatusLabel()
        label.PlainText = "3 個の項目"
        Assert.AreEqual("3 個の項目", label.Text)
        Assert.AreEqual("3 個の項目", label.PlainText)
    End Sub

End Class
