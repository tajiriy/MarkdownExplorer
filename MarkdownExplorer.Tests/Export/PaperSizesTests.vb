Imports MarkdownExplorer.Core.Export
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>PDF 出力の用紙の大きさと名前（02 §7.6。M4-39）。</summary>
<TestClass>
Public Class PaperSizesTests

    ''' <summary>縦向きの大きさ（mm。B 判は JIS）。</summary>
    <TestMethod>
    Public Sub PortraitSizes()
        AssertSize(210, 297, PaperSizes.Portrait(PaperKind.A4))
        AssertSize(297, 420, PaperSizes.Portrait(PaperKind.A3))
        AssertSize(148, 210, PaperSizes.Portrait(PaperKind.A5))
        AssertSize(257, 364, PaperSizes.Portrait(PaperKind.B4))
        AssertSize(182, 257, PaperSizes.Portrait(PaperKind.B5))
        AssertSize(215.9, 279.4, PaperSizes.Portrait(PaperKind.Letter))
        AssertSize(215.9, 355.6, PaperSizes.Portrait(PaperKind.Legal))
    End Sub

    ''' <summary>横向きは幅と高さを入れ替える。</summary>
    <TestMethod>
    Public Sub LandscapeSwaps()
        AssertSize(210, 297, PaperSizes.SizeOf(PaperKind.A4, PageOrientation.Portrait))
        AssertSize(297, 210, PaperSizes.SizeOf(PaperKind.A4, PageOrientation.Landscape))
        AssertSize(279.4, 215.9, PaperSizes.SizeOf(PaperKind.Letter, PageOrientation.Landscape))
    End Sub

    ''' <summary>一覧の順と名前。一覧にはすべての用紙がある。</summary>
    <TestMethod>
    Public Sub KindsAndNames()
        CollectionAssert.AreEqual(New PaperKind() {PaperKind.A3, PaperKind.A4, PaperKind.A5, PaperKind.B4, PaperKind.B5, PaperKind.Letter, PaperKind.Legal},
                                  PaperSizes.Kinds.ToArray())
        CollectionAssert.AreEquivalent([Enum].GetValues(GetType(PaperKind)).Cast(Of PaperKind)().ToArray(), PaperSizes.Kinds.ToArray())
        Assert.AreEqual("A4", PaperSizes.DisplayName(PaperKind.A4))
        Assert.AreEqual("B5（JIS）", PaperSizes.DisplayName(PaperKind.B5))
        Assert.AreEqual("B4（JIS）", PaperSizes.DisplayName(PaperKind.B4))
        Assert.AreEqual("レター", PaperSizes.DisplayName(PaperKind.Letter))
        Assert.AreEqual("リーガル", PaperSizes.DisplayName(PaperKind.Legal))
    End Sub

    Private Shared Sub AssertSize(width As Double, height As Double, actual As PaperSize)
        Assert.AreEqual(width, actual.WidthMillimeters, 0.0001)
        Assert.AreEqual(height, actual.HeightMillimeters, 0.0001)
    End Sub

End Class
