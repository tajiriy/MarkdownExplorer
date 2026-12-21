Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ドライブの一覧の行と並べ替え（02 §5.7。M4-267）。</summary>
<TestClass>
Public Class DriveListRowTests

    Private Const GB As Long = 1024L * 1024L * 1024L

    Private Shared Function Row(root As String, order As Integer, Optional space As DriveSpace = Nothing, Optional typeName As String = Nothing,
                                Optional state As DriveSpaceState = DriveSpaceState.Known) As DriveListRow
        Return New DriveListRow(root, root, typeName, -1, space, If(space Is Nothing AndAlso state = DriveSpaceState.Known, DriveSpaceState.Unavailable, state), order)
    End Function

    <TestMethod>
    Public Sub WritesColumns()
        Dim known As New DriveListRow("C:\", "ローカル ディスク (C:)", "ローカル ディスク", 8, New DriveSpace(133L * GB, 239L * GB), DriveSpaceState.Known, 0)
        Assert.AreEqual("ローカル ディスク", known.TypeText)
        Assert.AreEqual("239 GB", known.TotalText)
        Assert.AreEqual("133 GB", known.FreeText)
        Assert.IsTrue(known.CanPreview)
        Assert.IsNull(known.PreviewNote)

        Dim drive As New DriveListRow("E:\", "E:", Nothing, -1, Nothing, DriveSpaceState.Pending, 1)
        Assert.AreEqual("ドライブ", drive.TypeText, "種類を取れるまで")
        Assert.AreEqual("", drive.TotalText)
        Assert.AreEqual("", drive.FreeText)
        Assert.IsFalse(drive.CanPreview)
        Assert.AreEqual("確認中…", drive.PreviewNote)

        Dim share As New DriveListRow("\\nas\share", "\\nas\share", "", -1, Nothing, DriveSpaceState.Unavailable, 2)
        Assert.AreEqual("ネットワークの共有", share.TypeText)
        Assert.AreEqual("開けません（ディスクがないか、つながりません）", share.PreviewNote)

        Dim optical As New DriveListRow("D:\", "DVD ドライブ (D:)", "CD ドライブ", 3, Nothing, DriveSpaceState.Optical, 3)
        Assert.IsFalse(optical.CanPreview)
        Assert.AreEqual("CD・DVD は、開くと中を出します", optical.PreviewNote)

        Assert.AreEqual("", New DriveListRow("F:\", Nothing, Nothing, -1, Nothing, DriveSpaceState.Pending, 4).Name)
        Assert.ThrowsExactly(Of ArgumentException)(Function() New DriveListRow("", "x", Nothing, -1, Nothing, DriveSpaceState.Pending, 0))
    End Sub

    ''' <summary>CD・DVD の空きは Nothing で返るので、種類を確かめるまでは「取れなかった」にしない。</summary>
    <TestMethod>
    Public Sub DecidesState()
        Dim space As New DriveSpace(1L, 2L)
        Assert.AreEqual(DriveSpaceState.Pending, DriveListRow.StateOf(Nothing, False, False, False))
        Assert.AreEqual(DriveSpaceState.Pending, DriveListRow.StateOf(Nothing, True, False, False), "種類がまだ")
        Assert.AreEqual(DriveSpaceState.Pending, DriveListRow.StateOf(Nothing, False, True, False), "答えがまだ")
        Assert.AreEqual(DriveSpaceState.Unavailable, DriveListRow.StateOf(Nothing, True, True, False))
        Assert.AreEqual(DriveSpaceState.Known, DriveListRow.StateOf(space, True, True, False))
        Assert.AreEqual(DriveSpaceState.Known, DriveListRow.StateOf(space, True, False, False), "空きがあれば種類を待たない")
        Assert.AreEqual(DriveSpaceState.Optical, DriveListRow.StateOf(Nothing, True, True, True))
        Assert.AreEqual(DriveSpaceState.Optical, DriveListRow.StateOf(Nothing, False, True, True), "CD・DVD は答えを待たない")
    End Sub

    <TestMethod>
    Public Sub KeepsSpaceOnlyWhenKnown()
        ' 前に取った空きが残ったまま、取れなかった・CD・DVD と分かった行は、合計と空きを空け、並べ替えでは後ろに置く（M4-276）
        Dim space As New DriveSpace(10L * GB, 100L * GB)
        For Each state As DriveSpaceState In {DriveSpaceState.Pending, DriveSpaceState.Unavailable, DriveSpaceState.Optical}
            Dim row As New DriveListRow("E:\", "E:", Nothing, -1, space, state, 0)
            Assert.IsNull(row.Space, state.ToString())
            Assert.AreEqual("", row.TotalText, state.ToString())
            Assert.AreEqual("", row.FreeText, state.ToString())
        Next
        Dim rows As New List(Of DriveListRow) From {
            New DriveListRow("D:\", "D:", Nothing, -1, space, DriveSpaceState.Optical, 0), Row("C:\", 1, New DriveSpace(50L * GB, 200L * GB))}
        CollectionAssert.AreEqual({"C:\", "D:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Total, False)))
        CollectionAssert.AreEqual({"C:\", "D:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Total, True)))
    End Sub

    <TestMethod>
    Public Sub ZeroTotalIsUnavailable()
        ' 合計が 0 の場所は空きを作らず、答えが届いて種類も分かれば「取れない」行（02 §5.7）
        Dim space As DriveSpace = DriveSpace.FromQuery(0UL, 0UL)
        Assert.IsNull(space)
        Assert.AreEqual(DriveSpaceState.Unavailable, DriveListRow.StateOf(space, True, True, False))
    End Sub

    <TestMethod>
    Public Sub WritesSpaceTexts()
        Dim space As New DriveSpace(1250L * GB, 1900L * GB)
        Assert.AreEqual("1.22 TB", space.FreeText)
        Assert.AreEqual("1.85 TB", space.TotalText)
    End Sub

    Private Shared Function Roots(rows As List(Of DriveListRow)) As String()
        Return rows.Select(Function(item) item.Root).ToArray()
    End Function

    <TestMethod>
    Public Sub SortsByNameInSidebarOrder()
        Dim rows As New List(Of DriveListRow) From {Row("Z:\", 2), Row("C:\", 0), Row("\\nas\a", 3), Row("D:\", 1)}
        CollectionAssert.AreEqual({"C:\", "D:\", "Z:\", "\\nas\a"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Name, False)))
        CollectionAssert.AreEqual({"\\nas\a", "Z:\", "D:\", "C:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Name, True)))
    End Sub

    <TestMethod>
    Public Sub SortsByTypeThenSidebarOrder()
        Dim rows As New List(Of DriveListRow) From {
            Row("C:\", 0, typeName:="ローカル ディスク"), Row("D:\", 1, typeName:="CD ドライブ"), Row("E:\", 2, typeName:="ローカル ディスク"), Row("\\nas\a", 3)}
        ' 共有は「ネットワークの共有」
        CollectionAssert.AreEqual({"D:\", "\\nas\a", "C:\", "E:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Type, False)))
        CollectionAssert.AreEqual({"C:\", "E:\", "\\nas\a", "D:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Type, True)), "同じ値はサイドバーの順のまま")
    End Sub

    <TestMethod>
    Public Sub SortsBySpaceWithUnknownLast()
        Dim rows As New List(Of DriveListRow) From {
            Row("C:\", 0, New DriveSpace(10L * GB, 100L * GB)), Row("D:\", 1), Row("E:\", 2, New DriveSpace(50L * GB, 60L * GB)),
            Row("F:\", 3, New DriveSpace(10L * GB, 100L * GB)), Row("G:\", 4, state:=DriveSpaceState.Pending)}
        CollectionAssert.AreEqual({"E:\", "C:\", "F:\", "D:\", "G:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Total, False)))
        CollectionAssert.AreEqual({"C:\", "F:\", "E:\", "D:\", "G:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Total, True)), "分からない行は逆順でも後ろ")
        CollectionAssert.AreEqual({"C:\", "F:\", "E:\", "D:\", "G:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Free, False)))
        CollectionAssert.AreEqual({"E:\", "C:\", "F:\", "D:\", "G:\"}, Roots(DriveListSort.Sort(rows, DriveListColumn.Free, True)))
    End Sub

    <TestMethod>
    Public Sub SortRejectsNothing()
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() DriveListSort.Sort(Nothing, DriveListColumn.Name, False))
    End Sub

End Class
