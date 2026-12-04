Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class NavigationHistoryTests

    <TestMethod>
    Public Sub BackAndForward()
        Dim history As New NavigationHistory(Of String)()
        Assert.AreEqual(-1, history.Index)
        Assert.IsFalse(history.CanGoBack)
        Assert.IsFalse(history.CanGoForward)
        history.Visit("a")
        history.Visit("b")
        history.Visit("c")
        Assert.AreEqual("c", history.Current)
        Assert.IsTrue(history.CanGoBack)
        Assert.IsFalse(history.CanGoForward)
        history.MoveTo(history.Index - 1)
        Assert.AreEqual("b", history.Current)
        Assert.IsTrue(history.CanGoForward)
        history.MoveTo(history.Index + 1)
        Assert.AreEqual("c", history.Current)
    End Sub

    ''' <summary>戻った後で別の場所へ移ると、進む側の項目は捨てる。</summary>
    <TestMethod>
    Public Sub VisitAfterBackDropsForward()
        Dim history As New NavigationHistory(Of String)()
        history.Visit("a")
        history.Visit("b")
        history.Visit("c")
        history.MoveTo(0)
        history.Visit("d")
        Assert.AreEqual(2, history.Count)
        Assert.AreEqual("a", history(0))
        Assert.AreEqual("d", history.Current)
        Assert.IsFalse(history.CanGoForward)
    End Sub

    <TestMethod>
    Public Sub DropsOldestBeyondMaxCount()
        Dim history As New NavigationHistory(Of Integer)(3)
        For value As Integer = 1 To 5
            history.Visit(value)
        Next
        Assert.AreEqual(3, history.Count)
        Assert.AreEqual(3, history(0))
        Assert.AreEqual(5, history.Current)
        Assert.AreEqual(2, history.Index)
    End Sub

    <TestMethod>
    Public Sub ReplaceCurrentAndGuards()
        Dim history As New NavigationHistory(Of String)()
        Assert.ThrowsExactly(Of InvalidOperationException)(
            Sub()
                history.ReplaceCurrent("x")
            End Sub)
        history.Visit("a")
        history.ReplaceCurrent("a2")
        Assert.AreEqual("a2", history.Current)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Sub()
                history.MoveTo(1)
            End Sub)
    End Sub

End Class

<TestClass>
Public Class FolderPathTests

    <TestMethod>
    Public Sub ParentOfDrivePaths()
        Assert.AreEqual("C:\a", FolderPath.GetParent("C:\a\b"))
        Assert.AreEqual("C:\a", FolderPath.GetParent("C:\a\b\"))
        Assert.AreEqual("C:\", FolderPath.GetParent("C:\a"))
        Assert.AreEqual("C:\", FolderPath.GetParent("C:/a"))
        Assert.IsNull(FolderPath.GetParent("C:\"))
        Assert.IsNull(FolderPath.GetParent("C:"))
        Assert.AreEqual("C:\a", FolderPath.GetParent("\\?\C:\a\b"))
    End Sub

    ''' <summary>UNC は共有（\\server\share）より上には上がらない。</summary>
    <TestMethod>
    Public Sub ParentOfUncPaths()
        Assert.AreEqual("\\server\share\a", FolderPath.GetParent("\\server\share\a\b"))
        Assert.AreEqual("\\server\share", FolderPath.GetParent("\\server\share\a"))
        Assert.AreEqual("\\server\share", FolderPath.GetParent("\\server\share\a\"))
        Assert.IsNull(FolderPath.GetParent("\\server\share"))
        Assert.IsNull(FolderPath.GetParent("\\server\share\"))
        Assert.IsNull(FolderPath.GetParent("\\server"))
        Assert.AreEqual("\\server\share", FolderPath.GetParent("\\?\UNC\server\share\a"))
    End Sub

    <TestMethod>
    Public Sub NotAbsoluteHasNoParent()
        Assert.IsNull(FolderPath.GetParent(Nothing))
        Assert.IsNull(FolderPath.GetParent(""))
        Assert.IsNull(FolderPath.GetParent("a\b"))
        Assert.IsNull(FolderPath.GetParent("C:a"))
        Assert.IsNull(FolderPath.GetParent("\\.\pipe\x"))
    End Sub

    <TestMethod>
    Public Sub NameIsLastSegment()
        Assert.AreEqual("b", FolderPath.GetName("C:\a\b"))
        Assert.AreEqual("b", FolderPath.GetName("C:\a\b\"))
        Assert.AreEqual("a", FolderPath.GetName("\\server\share\a"))
        Assert.IsNull(FolderPath.GetName("C:\"))
        Assert.IsNull(FolderPath.GetName("\\server\share"))
    End Sub

    ''' <summary>選んだフォルダの配下と、重なったパスを除く（元の順と形を保つ。区切りの位置まで見るので、名前が前方一致するだけのものは残す）。</summary>
    <TestMethod>
    Public Sub RemoveNestedKeepsOnlyOutermost()
        Dim result As List(Of String) = FolderPath.RemoveNested({"C:\a\b\x.md", "C:\a", "C:\ab\y.md", "c:\A\", "\\server\share\d", "\\server\share\d\e", "rel\x"})
        CollectionAssert.AreEqual({"C:\a", "C:\ab\y.md", "\\server\share\d", "rel\x"}, result)
        CollectionAssert.AreEqual({"C:\a\b", "C:\a\c"}, FolderPath.RemoveNested({"C:\a\b", "C:\a\c"}), "兄弟はそのまま")
        CollectionAssert.AreEqual({"C:\"}, FolderPath.RemoveNested({"C:\", "C:\a"}), "ドライブの直下の配下")
    End Sub

End Class
