Imports MarkdownExplorer.Core.Export
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>PDF 出力のプレビューのページの配置（03 §2.2、04 §7.3。M4-41）。</summary>
<TestClass>
Public Class PdfPreviewLayoutTests

    ''' <summary>A4 縦のページ（DIP）。</summary>
    Private Shared ReadOnly A4 As New PageExtent(800, 1100)

    Private Shared Function Pages(count As Integer, Optional extent As PageExtent? = Nothing) As IReadOnlyList(Of PageExtent)
        Return Enumerable.Repeat(If(extent, A4), count).ToList()
    End Function

    ''' <summary>幅に合わせる: いちばん広いページを、表示の幅から周りの余白を引いた幅にする。ページは縦に、間を空けて並ぶ。</summary>
    <TestMethod>
    Public Sub FitWidthStacksPages()
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 420, 300, PreviewZoom.FitWidth, 10, 8)
        Assert.AreEqual(0.5, layout.Scale, 0.000001)
        Assert.AreEqual(3, layout.PageCount)
        AssertBounds(10, 10, 400, 550, layout.PageBounds(0))
        AssertBounds(10, 568, 400, 550, layout.PageBounds(1))
        AssertBounds(10, 1126, 400, 550, layout.PageBounds(2))
        Assert.AreEqual(420, layout.ContentWidth)
        Assert.AreEqual(1686, layout.ContentHeight, "余白 + 3 ページ + 間 2 つ + 余白")
        Assert.AreEqual(1386, layout.MaxScroll)
        Assert.AreEqual(0, layout.ClampScroll(-5))
        Assert.AreEqual(1386, layout.ClampScroll(5000))
    End Sub

    ''' <summary>ページ全体: 幅と高さの両方に収まる拡大率にし、ページを中央に置く。</summary>
    <TestMethod>
    Public Sub FitPageCentersSmallerPages()
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(2), 620, 570, PreviewZoom.FitPage, 10, 10)
        Assert.AreEqual(0.5, layout.Scale, 0.000001, "高さ 550 / 1100")
        AssertBounds(110, 10, 400, 550, layout.PageBounds(0))
        AssertBounds(110, 570, 400, 550, layout.PageBounds(1))
        Assert.AreEqual(620, layout.ContentWidth)
        ' 横向きのページは幅で決まる
        Dim landscape As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(1, New PageExtent(1100, 800)), 570, 600, PreviewZoom.FitPage, 10, 10)
        Assert.AreEqual(0.5, landscape.Scale, 0.000001)
        AssertBounds(10, 10, 550, 400, landscape.PageBounds(0))
    End Sub

    ''' <summary>大きさの違うページは、それぞれ中央に置く。拡大率はいちばん広いページで決める。</summary>
    <TestMethod>
    Public Sub MixedPageSizes()
        Dim mixed As New List(Of PageExtent) From {A4, New PageExtent(400, 500)}
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(mixed, 420, 300, PreviewZoom.FitWidth, 10, 8)
        AssertBounds(10, 10, 400, 550, layout.PageBounds(0))
        AssertBounds(110, 568, 200, 250, layout.PageBounds(1))
    End Sub

    ''' <summary>見えているページと今のページ（表示にかかる高さがいちばん大きいページ）。</summary>
    <TestMethod>
    Public Sub VisibleAndCurrentPages()
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 420, 300, PreviewZoom.FitWidth, 10, 8)
        AssertRange(0, 0, layout.VisiblePages(0))
        Assert.AreEqual(0, layout.CurrentPage(0))
        ' 上端 400〜700: 1 ページ目に 160、2 ページ目に 132
        AssertRange(0, 1, layout.VisiblePages(400))
        Assert.AreEqual(0, layout.CurrentPage(400))
        ' 上端 450〜750: 1 ページ目に 110、2 ページ目に 182
        Assert.AreEqual(1, layout.CurrentPage(450))
        ' 上端が間（560〜568）にかかる
        AssertRange(1, 1, layout.VisiblePages(560))
        AssertRange(2, 2, layout.VisiblePages(1386))
        Assert.AreEqual(2, layout.CurrentPage(1386))
    End Sub

    ''' <summary>位置の往復: 同じ配置なら同じ位置に戻る。拡大率が変わっても、同じページの同じ割合に戻る。</summary>
    <TestMethod>
    Public Sub AnchorRoundTrips()
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 420, 300, PreviewZoom.FitWidth, 10, 8)
        For Each scrollY As Integer In {0, 5, 10, 300, 560, 565, 568, 900, 1386}
            Assert.AreEqual(scrollY, layout.ScrollFor(layout.AnchorAt(scrollY)), "位置 " & scrollY.ToString())
        Next
        Dim anchor As PreviewAnchor = layout.AnchorAt(568 + 275)
        Assert.AreEqual(1, anchor.PageIndex)
        Assert.AreEqual(0.5, anchor.Fraction, 0.000001)
        Dim wider As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 820, 300, PreviewZoom.FitWidth, 10, 8)
        ' 2 ページ目の上端 1118（10 + 1100 + 8）+ 半分 550
        Assert.AreEqual(1668, wider.ScrollFor(anchor))
        ' 最初のページの上の余白は負の割合
        Assert.IsTrue(layout.AnchorAt(5).Fraction < 0)
    End Sub

    ''' <summary>作り直してページが減ったら、最後のページの上端に戻す。位置は全体に収める。</summary>
    <TestMethod>
    Public Sub AnchorOnFewerPages()
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(2), 420, 300, PreviewZoom.FitWidth, 10, 8)
        Assert.AreEqual(568, layout.ScrollFor(New PreviewAnchor(5, 0.7)))
        Assert.AreEqual(layout.MaxScroll, layout.ScrollFor(New PreviewAnchor(1, 0.99)), "全体に収める")
        Assert.AreEqual(10, layout.ScrollFor(New PreviewAnchor(-3, 0)), "負の番号は最初のページ")
        Assert.AreEqual(10, layout.ScrollFor(New PreviewAnchor(0, Double.NaN)), "割合が数でなければページの上端")
    End Sub

    ''' <summary>ページがない・表示がとても小さいときも、例外にしない。</summary>
    <TestMethod>
    Public Sub EmptyAndTinyViews()
        Dim empty As PdfPreviewLayout = PdfPreviewLayout.Create(New List(Of PageExtent)(), 400, 300, PreviewZoom.FitWidth, 10, 8)
        Assert.AreEqual(0, empty.PageCount)
        Assert.AreEqual(0, empty.ContentHeight)
        Assert.AreEqual(0, empty.MaxScroll)
        Assert.IsTrue(empty.VisiblePages(0).IsEmpty)
        Assert.AreEqual(-1, empty.CurrentPage(0))
        Assert.AreEqual(0, empty.ScrollFor(empty.AnchorAt(0)))
        Dim tiny As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(2), 0, 0, PreviewZoom.FitPage, 10, 8)
        Assert.IsTrue(tiny.PageBounds(0).Width >= 1 AndAlso tiny.PageBounds(0).Height >= 1)
        Assert.IsTrue(tiny.Scale > 0)
        Assert.IsTrue(tiny.ContentWidth >= 0)
        Assert.AreEqual(400, empty.ContentWidth, "ページがなければ表示の幅")
        Dim narrow As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(1), 5, 300, PreviewZoom.FitWidth, 10, 8)
        Assert.IsTrue(narrow.ContentWidth >= 5, "表示の幅より小さくしない")
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PdfPreviewLayout.Create(Nothing, 400, 300, PreviewZoom.FitWidth, 10, 8))
    End Sub

    ''' <summary>大きさが数でない・極端なページ、負の余白・間も例外にしない（0・1 として扱う）。</summary>
    <TestMethod>
    Public Sub OddInputs()
        Dim odd As New List(Of PageExtent) From {New PageExtent(Double.NaN, Double.PositiveInfinity), A4, New PageExtent(-5, 0)}
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(odd, 420, 300, PreviewZoom.FitWidth, 10, 8)
        Assert.AreEqual(0.5, layout.Scale, 0.000001, "使えるページで拡大率を決める")
        AssertBounds(209, 10, 1, 1, layout.PageBounds(0))
        AssertBounds(10, 19, 400, 550, layout.PageBounds(1))
        Dim huge As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3000, New PageExtent(800, 1.0E+300)), 420, 300, PreviewZoom.FitWidth, 10, 8)
        Assert.IsTrue(huge.ContentHeight > 0 AndAlso huge.ContentHeight <= Integer.MaxValue \ 2, "整数があふれない")
        Assert.IsTrue(huge.ClampScroll(Integer.MaxValue) <= huge.MaxScroll)
        Dim negative As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(2), 420, 300, PreviewZoom.FitWidth, -5, -3)
        AssertBounds(0, 0, 420, 578, negative.PageBounds(0))
        AssertBounds(0, 578, 420, 578, negative.PageBounds(1))
    End Sub

    ''' <summary>今のページ: 見えている高さが同じなら前のページ。最後のページより下・表示の高さが 0 なら、上端より前の最後のページ。</summary>
    <TestMethod>
    Public Sub CurrentPageEdges()
        Dim layout As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 420, 300, PreviewZoom.FitWidth, 10, 8)
        ' 上端 414〜714: 1 ページ目に 146、2 ページ目に 146
        Assert.AreEqual(0, layout.CurrentPage(414))
        Assert.AreEqual(2, layout.CurrentPage(5000))
        Dim flat As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 420, 0, PreviewZoom.FitWidth, 10, 8)
        Assert.IsTrue(flat.VisiblePages(0).IsEmpty)
        Assert.AreEqual(0, flat.CurrentPage(0))
        Assert.AreEqual(1, flat.CurrentPage(600))
    End Sub

    ''' <summary>幅に合わせる → ページ全体に替えても、同じページの同じ割合に戻る。</summary>
    <TestMethod>
    Public Sub AnchorAcrossZoomModes()
        Dim fitWidth As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 420, 300, PreviewZoom.FitWidth, 10, 8)
        Dim anchor As PreviewAnchor = fitWidth.AnchorAt(568 + 137)
        Assert.AreEqual(1, anchor.PageIndex)
        Dim fitPage As PdfPreviewLayout = PdfPreviewLayout.Create(Pages(3), 420, 300, PreviewZoom.FitPage, 10, 8)
        ' 高さ 280（280 / 1100）、2 ページ目の上端 298、割合 137 / 550 ≒ 0.249 → 298 + 70
        Assert.AreEqual(280, fitPage.PageBounds(1).Height)
        Assert.AreEqual(298, fitPage.PageBounds(1).Y)
        Assert.AreEqual(368, fitPage.ScrollFor(anchor))
    End Sub

    Private Shared Sub AssertBounds(x As Integer, y As Integer, width As Integer, height As Integer, actual As PreviewPageBounds)
        Assert.AreEqual(x, actual.X, "X")
        Assert.AreEqual(y, actual.Y, "Y")
        Assert.AreEqual(width, actual.Width, "Width")
        Assert.AreEqual(height, actual.Height, "Height")
    End Sub

    Private Shared Sub AssertRange(first As Integer, last As Integer, actual As PreviewPageRange)
        Assert.IsFalse(actual.IsEmpty)
        Assert.AreEqual(first, actual.First, "First")
        Assert.AreEqual(last, actual.Last, "Last")
    End Sub

End Class
