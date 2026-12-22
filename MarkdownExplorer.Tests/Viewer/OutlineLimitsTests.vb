Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>目次・ファイルパネルの件数の上限と、目次の同じ判定（M4-328。B-VW-01）。</summary>
<TestClass>
Public Class OutlineLimitsTests

    Private Shared Function Items(count As Integer) As List(Of OutlineItem)
        Dim list As New List(Of OutlineItem)()
        For index As Integer = 1 To count
            list.Add(New OutlineItem(1, "見出し" & index, "id-" & index, index))
        Next
        Return list
    End Function

    <TestMethod>
    Public Sub OutlineWithinLimitIsKept()
        Dim omitted As Integer = -1
        Dim source As List(Of OutlineItem) = Items(OutlineLimits.MaxOutlineItems)
        Dim result As IReadOnlyList(Of OutlineItem) = OutlineLimits.LimitOutline(source, omitted)
        Assert.AreSame(source, result)
        Assert.AreEqual(0, omitted)
    End Sub

    <TestMethod>
    Public Sub OutlineOverLimitIsCut()
        Dim omitted As Integer
        Dim result As IReadOnlyList(Of OutlineItem) = OutlineLimits.LimitOutline(Items(OutlineLimits.MaxOutlineItems + 7), omitted)
        Assert.AreEqual(OutlineLimits.MaxOutlineItems, result.Count)
        Assert.AreEqual(7, omitted)
        Assert.AreEqual("id-1", result(0).Id)
        Assert.AreEqual("id-" & OutlineLimits.MaxOutlineItems, result(result.Count - 1).Id)
        Assert.IsNull(OutlineLimits.LimitOutline(Nothing, omitted))
        Assert.AreEqual(0, omitted)
    End Sub

    <TestMethod>
    Public Sub SameOutlineComparesLevelTextAndId()
        Assert.IsTrue(OutlineLimits.SameOutline(Nothing, Nothing))
        Assert.IsFalse(OutlineLimits.SameOutline(Nothing, Items(0)))
        Assert.IsTrue(OutlineLimits.SameOutline(Items(3), Items(3)))
        Assert.IsFalse(OutlineLimits.SameOutline(Items(3), Items(4)))
        Dim changed As List(Of OutlineItem) = Items(3)
        changed(1) = New OutlineItem(2, "見出し2", "id-2", 2)
        Assert.IsFalse(OutlineLimits.SameOutline(Items(3), changed), "段が違う")
        changed(1) = New OutlineItem(1, "別", "id-2", 2)
        Assert.IsFalse(OutlineLimits.SameOutline(Items(3), changed), "文字が違う")
        changed(1) = New OutlineItem(1, "見出し2", "id-x", 2)
        Assert.IsFalse(OutlineLimits.SameOutline(Items(3), changed), "id が違う")
        changed(1) = New OutlineItem(1, "見出し2", "id-2", 99)
        Assert.IsTrue(OutlineLimits.SameOutline(Items(3), changed), "行だけが違うものは同じ")
    End Sub

    <TestMethod>
    Public Sub PanelItemsAreCutPerFolder()
        Dim source As New List(Of FilePanelItem)()
        For index As Integer = 1 To 12
            source.Add(New FilePanelItem("f" & index & ".md", False))
        Next
        Dim omitted As Integer
        Dim result As IReadOnlyList(Of FilePanelItem) = OutlineLimits.LimitPanelItems(source, omitted, 10)
        Assert.AreEqual(10, result.Count)
        Assert.AreEqual(2, omitted)
        Assert.AreSame(source, OutlineLimits.LimitPanelItems(source, omitted, 12))
        Assert.AreEqual(0, omitted)
        Assert.AreEqual("（ほか 1,234 件）", OutlineLimits.PanelOmittedText(1234))
        Assert.AreEqual("（以下は省略: 5 件）", OutlineLimits.OutlineOmittedText(5))
    End Sub

End Class
