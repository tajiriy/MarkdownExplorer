Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>本文の表示の倍率（M2-45）。</summary>
<TestClass>
Public Class ZoomLevelsTests

    ''' <summary>決まった段階を 1 つずつ上下する。端ではそのまま。段階の間の値は、その向きで次の段階へ。</summary>
    <TestMethod>
    Public Sub StepsThroughLevels()
        Assert.AreEqual(1.1, ZoomLevels.Step(1.0, True))
        Assert.AreEqual(0.9, ZoomLevels.Step(1.0, False))
        Assert.AreEqual(1.25, ZoomLevels.Step(1.1, True))
        Assert.AreEqual(5.0, ZoomLevels.Step(5.0, True), "上の端")
        Assert.AreEqual(0.25, ZoomLevels.Step(0.25, False), "下の端")
        Assert.AreEqual(1.25, ZoomLevels.Step(1.2, True), "段階の間から上へ")
        Assert.AreEqual(1.1, ZoomLevels.Step(1.2, False), "段階の間から下へ")
        Assert.AreEqual(1.25, ZoomLevels.Step(1.1000001, True), "丸めの誤差は同じ段階とみなす")
        Assert.AreEqual(0.33, ZoomLevels.Step(0.5, False))
        ' 100% から上げて下げると戻る
        Dim value As Double = ZoomLevels.Normal
        For n As Integer = 1 To 5
            value = ZoomLevels.Step(value, True)
        Next
        Assert.AreEqual(2.0, value)
        For n As Integer = 1 To 5
            value = ZoomLevels.Step(value, False)
        Next
        Assert.IsTrue(ZoomLevels.IsNormal(value))
    End Sub

    ''' <summary>範囲に収め、数でなければ 100%。表示は整数の百分率。</summary>
    <TestMethod>
    Public Sub ClampsAndDescribes()
        Assert.AreEqual(0.25, ZoomLevels.Clamp(0.1))
        Assert.AreEqual(5.0, ZoomLevels.Clamp(10))
        Assert.AreEqual(1.0, ZoomLevels.Clamp(Double.NaN))
        Assert.AreEqual(1.0, ZoomLevels.Clamp(Double.PositiveInfinity))
        Assert.AreEqual(5.0, ZoomLevels.Step(Double.MaxValue, True))
        Assert.AreEqual("125%", ZoomLevels.Describe(1.25))
        Assert.AreEqual("33%", ZoomLevels.Describe(0.33))
        Assert.AreEqual("67%", ZoomLevels.Describe(0.67))
        Assert.AreEqual("100%", ZoomLevels.Describe(1.0000001))
        Assert.IsTrue(ZoomLevels.IsNormal(0.999))
        Assert.IsFalse(ZoomLevels.IsNormal(1.1))
    End Sub

End Class
