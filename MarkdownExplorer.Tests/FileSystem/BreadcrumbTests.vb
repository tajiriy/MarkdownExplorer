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

    <TestMethod>
    Public Sub NotAbsoluteIsEmpty()
        Assert.AreEqual(0, Breadcrumb.Split(Nothing).Count)
        Assert.AreEqual(0, Breadcrumb.Split("").Count)
        Assert.AreEqual(0, Breadcrumb.Split("a\b").Count)
        Assert.AreEqual(0, Breadcrumb.Split("\\server").Count)
    End Sub

End Class
