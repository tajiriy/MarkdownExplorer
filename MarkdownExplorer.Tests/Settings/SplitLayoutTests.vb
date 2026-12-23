Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>エクスプローラの分割の位置とプレビューの大きさ、DPI の換算（04 §1。M1-01b・M4-81。M4-207 でフォームから移した）。</summary>
<TestClass>
Public Class SplitLayoutTests

    ''' <summary>96 DPI での値と画素は、丸めて換算する（150% は 144 DPI）。</summary>
    <TestMethod>
    Public Sub ConvertsBetweenLogicalAndDevice()
        Assert.AreEqual(300, SplitLayout.ToDevice(200, 144))
        Assert.AreEqual(200, SplitLayout.ToLogical(300, 144))
        Assert.AreEqual(200, SplitLayout.ToDevice(200, 96))
        ' ちょうど半分（12.5）は偶数へ丸める（Math.Round の既定。フォームにあったときと同じ）
        Assert.AreEqual(12, SplitLayout.ToDevice(10, 120))
        Assert.AreEqual(8, SplitLayout.ToLogical(10, 120))
    End Sub

    ''' <summary>分割の位置は両側の最小の大きさに収める。収まらないほど狭ければ -1。</summary>
    <TestMethod>
    Public Sub ClampsSplitterDistance()
        Assert.AreEqual(300, SplitLayout.ClampDistance(300, 1000, 4, 100, 200))
        Assert.AreEqual(100, SplitLayout.ClampDistance(20, 1000, 4, 100, 200))
        Assert.AreEqual(796, SplitLayout.ClampDistance(900, 1000, 4, 100, 200))
        Assert.AreEqual(-1, SplitLayout.ClampDistance(300, 250, 4, 100, 200))
        Assert.AreEqual(0, SplitLayout.ClampDistance(-5, 100, 4, 0, 0))
    End Sub

    ''' <summary>プレビューは、右なら覚えた幅、下なら覚えた高さ。下の高さが決まっていなければ領域の半分。</summary>
    <TestMethod>
    Public Sub ChoosesPreviewSize()
        Assert.AreEqual(450, SplitLayout.PreviewSize(1000, False, 300, 0, 144))
        Assert.AreEqual(300, SplitLayout.PreviewSize(1000, True, 300, 200, 144))
        Assert.AreEqual(500, SplitLayout.PreviewSize(1000, True, 300, 0, 144))
        Assert.AreEqual(500, SplitLayout.PreviewSize(1001, True, 300, -1, 96))
    End Sub

    <TestMethod>
    Public Sub HugeValuesDoNotOverflowAndSettingsAreClamped()
        Assert.AreEqual(Integer.MaxValue, SplitLayout.ToDevice(Integer.MaxValue, 192))
        Assert.AreEqual(99999999, SplitLayout.ToDevice(99999999, 96))
        Assert.AreEqual(5, SplitLayout.ToDevice(5, 0))
        Dim settings As New AppSettings()
        settings.Explorer.SidebarWidth = 99999999
        settings.Explorer.PreviewWidth = Integer.MaxValue
        settings.Explorer.ColumnWidths = New List(Of Integer) From {100, 99999999}
        settings.Viewer.FilePanelWidth = 99999999
        settings.Viewer.TocWidth = -5
        settings.Normalize()
        Assert.AreEqual(SplitLayout.MaxLogicalSize, settings.Explorer.SidebarWidth)
        Assert.AreEqual(SplitLayout.MaxLogicalSize, settings.Explorer.PreviewWidth)
        CollectionAssert.AreEqual({100, SplitLayout.MaxLogicalSize}, settings.Explorer.ColumnWidths)
        Assert.AreEqual(SplitLayout.MaxLogicalSize, settings.Viewer.FilePanelWidth)
        Assert.AreEqual(0, settings.Viewer.TocWidth)
    End Sub

End Class
