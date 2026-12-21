Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class BreadcrumbTests

    Private Shared Function Describe(path As String) As String()
        Return Breadcrumb.Split(path).Select(Function(segment) segment.Name & "=" & segment.Path).ToArray()
    End Function

    <TestMethod>
    Public Sub SplitsDrivePath()
        CollectionAssert.AreEqual({"C:=C:\", "Users=C:\Users", "me=C:\Users\me"}, Describe("C:\Users\me"))
        CollectionAssert.AreEqual({"C:=C:\", "Users=C:\Users"}, Describe("C:\Users\"))
        CollectionAssert.AreEqual({"C:=C:\"}, Describe("C:\"))
        CollectionAssert.AreEqual({"D:=D:\", "x=d:\x"}, Describe("d:\x"))
        CollectionAssert.AreEqual({"C:=C:\", "a=C:\a"}, Describe("\\?\C:\a"))
    End Sub

    <TestMethod>
    Public Sub SplitsUncPath()
        CollectionAssert.AreEqual({"\\server\share=\\server\share", "a=\\server\share\a", "b=\\server\share\a\b"}, Describe("\\server\share\a\b"))
        CollectionAssert.AreEqual({"\\server\share=\\server\share"}, Describe("\\server\share\"))
    End Sub

    ''' <summary>ドライブの一覧の印は「ドライブ／ネットワーク」の 1 階層（02 §5.7。M4-266）。</summary>
    <TestMethod>
    Public Sub SplitsDriveListMarker()
        CollectionAssert.AreEqual({DriveListLocation.DisplayName & "=" & DriveListLocation.Path}, Describe(DriveListLocation.Path))
        CollectionAssert.AreEqual({DriveListLocation.DisplayName & "=" & DriveListLocation.Path}, Describe(DriveListLocation.Path.ToLowerInvariant()))
    End Sub

    <TestMethod>
    Public Sub NotAbsoluteIsEmpty()
        Assert.AreEqual(0, Breadcrumb.Split(Nothing).Count)
        Assert.AreEqual(0, Breadcrumb.Split("").Count)
        Assert.AreEqual(0, Breadcrumb.Split("a\b").Count)
        Assert.AreEqual(0, Breadcrumb.Split("\\server").Count)
    End Sub

    ''' <summary>入りきらない階層は根元の側から隠し、今のフォルダ（最後の階層）はいつも残す（M1-17。M4-206）。</summary>
    <TestMethod>
    Public Sub HidesRootSideSegmentsThatDoNotFit()
        Dim widths As New List(Of Integer) From {30, 40, 50, 60}
        Assert.AreEqual(0, Breadcrumb.HiddenCount(widths, 180, 20))
        Assert.AreEqual(1, Breadcrumb.HiddenCount(widths, 179, 20))
        Assert.AreEqual(1, Breadcrumb.HiddenCount(widths, 170, 20))
        Assert.AreEqual(2, Breadcrumb.HiddenCount(widths, 130, 20))
        Assert.AreEqual(3, Breadcrumb.HiddenCount(widths, 50, 20))
        Assert.AreEqual(0, Breadcrumb.HiddenCount(New List(Of Integer) From {300}, 100, 20))
        Assert.AreEqual(0, Breadcrumb.HiddenCount(New List(Of Integer)(), 0, 20))
    End Sub

End Class
