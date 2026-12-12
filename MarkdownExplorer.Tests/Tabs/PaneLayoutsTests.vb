Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ペインの並べ方（02 §5.1。M4-170）。</summary>
<TestClass>
Public Class PaneLayoutsTests

    ''' <summary>並べ方ごとのペインの数と向き。</summary>
    <TestMethod>
    Public Sub CountsAndOrientation()
        Assert.AreEqual(1, PaneLayouts.PaneCount(PaneLayout.One))
        Assert.AreEqual(2, PaneLayouts.PaneCount(PaneLayout.TwoSideBySide))
        Assert.AreEqual(2, PaneLayouts.PaneCount(PaneLayout.TwoStacked))
        Assert.AreEqual(3, PaneLayouts.PaneCount(PaneLayout.ThreeSideBySide))
        Assert.AreEqual(3, PaneLayouts.PaneCount(PaneLayout.ThreeStacked))
        Assert.AreEqual(1, PaneLayouts.PaneCount(CType(99, PaneLayout)), "知らない値は 1 つ")
        Assert.IsFalse(PaneLayouts.IsStacked(PaneLayout.One))
        Assert.IsFalse(PaneLayouts.IsStacked(PaneLayout.TwoSideBySide))
        Assert.IsTrue(PaneLayouts.IsStacked(PaneLayout.TwoStacked))
        Assert.IsFalse(PaneLayouts.IsStacked(PaneLayout.ThreeSideBySide))
        Assert.IsTrue(PaneLayouts.IsStacked(PaneLayout.ThreeStacked))
        Assert.AreEqual(5, PaneLayouts.All.Count)
        Assert.IsTrue(PaneLayouts.All.All(Function(layout) PaneLayouts.PaneCount(layout) <= PaneLayouts.MaxPanes))
    End Sub

    ''' <summary>名前から読む。大文字小文字・前後の空白は区別せず、空・知らない名前は 1 つ。</summary>
    <TestMethod>
    Public Sub ParsesNames()
        Assert.AreEqual(PaneLayout.ThreeStacked, PaneLayouts.Parse("ThreeStacked"))
        Assert.AreEqual(PaneLayout.TwoSideBySide, PaneLayouts.Parse(" twosidebyside "))
        Assert.AreEqual(PaneLayout.One, PaneLayouts.Parse(Nothing))
        Assert.AreEqual(PaneLayout.One, PaneLayouts.Parse(""))
        Assert.AreEqual(PaneLayout.One, PaneLayouts.Parse("FourGrid"))
        For Each layout As PaneLayout In PaneLayouts.All
            Assert.AreEqual(layout, PaneLayouts.Parse(layout.ToString()))
        Next
    End Sub

    ''' <summary>入れ替える相手は次のペイン（最後なら最初）。1 つ以下・範囲の外は -1。</summary>
    <TestMethod>
    Public Sub SwapPartnerIsNextPane()
        Assert.AreEqual(1, PaneLayouts.SwapPartner(2, 0))
        Assert.AreEqual(0, PaneLayouts.SwapPartner(2, 1))
        Assert.AreEqual(2, PaneLayouts.SwapPartner(3, 1))
        Assert.AreEqual(0, PaneLayouts.SwapPartner(3, 2))
        Assert.AreEqual(-1, PaneLayouts.SwapPartner(1, 0))
        Assert.AreEqual(-1, PaneLayouts.SwapPartner(3, 3))
        Assert.AreEqual(-1, PaneLayouts.SwapPartner(3, -1))
    End Sub

    ''' <summary>減らしたら、アクティブなペインが閉じたときは残った最後のペイン。増やしたら同じ位置。</summary>
    <TestMethod>
    Public Sub ActiveAfterResizeStaysInRange()
        Assert.AreEqual(1, PaneLayouts.ActiveAfterResize(2, 2))
        Assert.AreEqual(0, PaneLayouts.ActiveAfterResize(2, 1))
        Assert.AreEqual(1, PaneLayouts.ActiveAfterResize(1, 3))
        Assert.AreEqual(0, PaneLayouts.ActiveAfterResize(-1, 2))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PaneLayouts.ActiveAfterResize(0, 0))
    End Sub

End Class
