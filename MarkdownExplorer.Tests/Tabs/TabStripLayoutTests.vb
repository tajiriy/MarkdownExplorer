Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>タブの帯の幅と位置の計算（02 §5.1。M4-17）。</summary>
<TestClass>
Public Class TabStripLayoutTests

    ''' <summary>入るなら、文字に合わせた幅（最小〜最大に収める）。</summary>
    <TestMethod>
    Public Sub KeepsPreferredWidthsWhenTheyFit()
        CollectionAssert.AreEqual(New Integer() {60, 120, 200}, TabStripLayout.Widths({40, 120, 300}, 1000, 60, 200))
        CollectionAssert.AreEqual(New Integer() {100, 100}, TabStripLayout.Widths({100, 100}, 200, 60, 200), "ちょうど入る")
        Assert.AreEqual(0, TabStripLayout.Widths(New Integer() {}, 100, 60, 200).Length)
    End Sub

    ''' <summary>入らなければ、長いタブから同じ幅に縮める（短いタブはそのまま）。</summary>
    <TestMethod>
    Public Sub ShrinksLongTabsFirst()
        ' 80 + 200 + 200 = 480 > 400 → 80 はそのまま、残り 320 を 2 つで 160 ずつ
        CollectionAssert.AreEqual(New Integer() {80, 160, 160}, TabStripLayout.Widths({80, 200, 200}, 400, 60, 200))
        ' 全部が同じ幅まで縮む
        CollectionAssert.AreEqual(New Integer() {100, 100, 100}, TabStripLayout.Widths({150, 200, 180}, 300, 60, 200))
        Assert.IsTrue(TabStripLayout.Total(TabStripLayout.Widths({150, 200, 180, 90}, 333, 60, 200)) <= 333)
    End Sub

    ''' <summary>最小の幅より小さくしない（そのときは合計が見える幅を超える＝送る）。</summary>
    <TestMethod>
    Public Sub StopsAtMinimumWidth()
        Dim widths As Integer() = TabStripLayout.Widths({200, 200, 200, 200}, 200, 60, 200)
        CollectionAssert.AreEqual(New Integer() {60, 60, 60, 60}, widths)
        Assert.AreEqual(240, TabStripLayout.Total(widths))
        CollectionAssert.AreEqual(New Integer() {60, 60}, TabStripLayout.Widths({200, 200}, 0, 60, 200), "見える幅がない")
    End Sub

    ''' <summary>引数の検査。見える幅が負なら 0 として扱う。</summary>
    <TestMethod>
    Public Sub ValidatesArguments()
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() TabStripLayout.Widths(Nothing, 100, 60, 200))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() TabStripLayout.Widths({100}, 100, 0, 200))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() TabStripLayout.Widths({100}, 100, 80, 60))
        CollectionAssert.AreEqual(New Integer() {60, 60}, TabStripLayout.Widths({100, 150}, -50, 60, 200))
        Assert.AreEqual(0, TabStripLayout.LeftOf(Nothing, 3))
        Assert.AreEqual(0, TabStripLayout.Total(Nothing))
    End Sub

    ''' <summary>どの組でも、縮めた合計は見える幅を超えない（最小の幅で入らないときを除く）。縮めても順は変わらない。</summary>
    <TestMethod>
    Public Sub ShrunkWidthsFitAvailable()
        Dim random As New Random(20261205)
        For trial As Integer = 1 To 500
            Dim count As Integer = random.Next(1, 12)
            Dim preferred As New List(Of Integer)()
            For i As Integer = 1 To count
                preferred.Add(random.Next(10, 400))
            Next
            Dim available As Integer = random.Next(0, 2000)
            Dim widths As Integer() = TabStripLayout.Widths(preferred, available, 60, 220)
            Dim total As Integer = TabStripLayout.Total(widths)
            If 60 * count <= available Then Assert.IsTrue(total <= available, "試行 " & trial)
            For i As Integer = 0 To count - 1
                Assert.IsTrue(widths(i) >= 60 AndAlso widths(i) <= 220, "試行 " & trial)
                For j As Integer = 0 To count - 1
                    If preferred(i) <= preferred(j) Then Assert.IsTrue(widths(i) <= widths(j), "試行 " & trial)
                Next
            Next
        Next
    End Sub

    ''' <summary>位置からタブを引く・タブの左端。</summary>
    <TestMethod>
    Public Sub FindsTabsByPosition()
        Dim widths As Integer() = {100, 50, 80}
        Assert.AreEqual(0, TabStripLayout.IndexAt(widths, 0))
        Assert.AreEqual(0, TabStripLayout.IndexAt(widths, 99))
        Assert.AreEqual(1, TabStripLayout.IndexAt(widths, 100))
        Assert.AreEqual(2, TabStripLayout.IndexAt(widths, 229))
        Assert.AreEqual(-1, TabStripLayout.IndexAt(widths, 230))
        Assert.AreEqual(-1, TabStripLayout.IndexAt(widths, -1))
        Assert.AreEqual(150, TabStripLayout.LeftOf(widths, 2))
        Assert.AreEqual(230, TabStripLayout.LeftOf(widths, 3))
    End Sub

    ''' <summary>送る量: 範囲に収め、選んだタブが見えるように、いちばん少なく動かす。</summary>
    <TestMethod>
    Public Sub ScrollsToShowTab()
        Dim widths As Integer() = {100, 100, 100, 100, 100}
        Assert.AreEqual(0, TabStripLayout.ClampOffset(widths, -10, 250))
        Assert.AreEqual(250, TabStripLayout.ClampOffset(widths, 999, 250))
        Assert.AreEqual(0, TabStripLayout.ClampOffset(widths, 30, 600), "全部見えるなら送らない")
        Assert.AreEqual(150, TabStripLayout.EnsureVisible(widths, 3, 0, 250), "右のタブ: 右端をそろえる")
        Assert.AreEqual(100, TabStripLayout.EnsureVisible(widths, 1, 150, 250), "左のタブ: 左端をそろえる")
        Assert.AreEqual(120, TabStripLayout.EnsureVisible(widths, 2, 120, 250), "見えていれば動かさない")
        Assert.AreEqual(120, TabStripLayout.EnsureVisible(widths, 9, 120, 250), "ないタブは範囲に収めるだけ")
        Assert.AreEqual(200, TabStripLayout.EnsureVisible(widths, 2, 0, 50), "見える幅より広いタブは、左端をそろえる")
        Assert.AreEqual(400, TabStripLayout.EnsureVisible(widths, 4, 0, 0), "見える幅が 0（左端をそろえる）")
    End Sub

    ''' <summary>ドラッグの移し先は指の下のタブ（左の外は先頭、右の外は末尾）。</summary>
    <TestMethod>
    Public Sub FindsDragTarget()
        Dim widths As Integer() = {100, 50, 80}
        Assert.AreEqual(0, TabStripLayout.MoveTarget(widths, -5))
        Assert.AreEqual(1, TabStripLayout.MoveTarget(widths, 120))
        Assert.AreEqual(2, TabStripLayout.MoveTarget(widths, 500))
        Assert.AreEqual(-1, TabStripLayout.MoveTarget(New Integer() {}, 10))
    End Sub

    ''' <summary>次・前のタブは端で回る。</summary>
    <TestMethod>
    Public Sub CyclesTabs()
        Assert.AreEqual(1, TabStripLayout.NextIndex(3, 0, True))
        Assert.AreEqual(0, TabStripLayout.NextIndex(3, 2, True))
        Assert.AreEqual(2, TabStripLayout.NextIndex(3, 0, False))
        Assert.AreEqual(0, TabStripLayout.NextIndex(1, 0, True))
        Assert.AreEqual(-1, TabStripLayout.NextIndex(0, 0, True))
        Assert.AreEqual(0, TabStripLayout.NextIndex(3, -1, False))
    End Sub

End Class
