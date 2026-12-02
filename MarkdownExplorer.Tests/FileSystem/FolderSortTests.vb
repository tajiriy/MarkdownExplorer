Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FolderSortTests

    Private Shared Function File(name As String, size As Long, day As Integer) As FileEntry
        Return New FileEntry(name, FileAttributes.Archive, size, New DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc))
    End Function

    Private Shared Function Folder(name As String) As FileEntry
        Return New FileEntry(name, FileAttributes.Directory, 0, New DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc))
    End Function

    Private Shared Function Names(entries As IEnumerable(Of FileEntry)) As String()
        Return entries.Select(Function(entry) entry.Name).ToArray()
    End Function

    <TestMethod>
    Public Sub NaturalOrderForNumbers()
        Dim sorted As String() = {"file10.md", "file2.md", "File1.md", "file02.md"}.OrderBy(Function(name) name, NaturalStringComparer.Instance).ToArray()
        CollectionAssert.AreEqual({"File1.md", "file2.md", "file02.md", "file10.md"}, sorted)
        Assert.IsTrue(NaturalStringComparer.Instance.Compare("a99999999999999999999", "a100000000000000000000") < 0, "大きな数でもあふれない")
    End Sub

    ''' <summary>同じに見えるもの（先頭の 0、大文字小文字）にも順序を決める。全角の数字は数として扱わない。</summary>
    <TestMethod>
    Public Sub NaturalOrderIsTotal()
        Dim comparer As NaturalStringComparer = NaturalStringComparer.Instance
        Assert.IsTrue(comparer.Compare("file0", "file00") < 0)
        Assert.IsTrue(comparer.Compare("file00", "file0") > 0)
        Assert.IsTrue(comparer.Compare("x1y", "x01y") < 0)
        Assert.AreNotEqual(0, comparer.Compare("Readme.md", "README.md"))
        Assert.AreEqual(-comparer.Compare("Readme.md", "README.md"), comparer.Compare("README.md", "Readme.md"))
        Assert.AreEqual(0, comparer.Compare("a1", "a1"))
        Assert.IsTrue(comparer.Compare("a", "a1") < 0)
        Assert.IsTrue(comparer.Compare("a1b", "a1") > 0)
        ' 全角の「１０」は 1 文字ずつ比べる（「２」より前）
        Assert.IsTrue(comparer.Compare("第１０", "第２") < 0)
    End Sub

    <TestMethod>
    Public Sub FoldersStayFirstInBothDirections()
        Dim entries As FileEntry() = {File("b.md", 10, 1), Folder("z"), File("a.md", 5, 2), Folder("a")}
        CollectionAssert.AreEqual({"a", "z", "a.md", "b.md"}, Names(FolderSort.Sort(entries, SortColumn.Name, False)))
        CollectionAssert.AreEqual({"z", "a", "b.md", "a.md"}, Names(FolderSort.Sort(entries, SortColumn.Name, True)))
    End Sub

    <TestMethod>
    Public Sub SortsBySizeModifiedAndType()
        Dim entries As FileEntry() = {File("small.txt", 1, 3), File("big.md", 100, 1), File("mid.md", 50, 2)}
        CollectionAssert.AreEqual({"small.txt", "mid.md", "big.md"}, Names(FolderSort.Sort(entries, SortColumn.Size, False)))
        CollectionAssert.AreEqual({"big.md", "mid.md", "small.txt"}, Names(FolderSort.Sort(entries, SortColumn.Modified, False)))
        CollectionAssert.AreEqual({"small.txt", "mid.md", "big.md"}, Names(FolderSort.Sort(entries, SortColumn.Modified, True)))
        ' 種類が同じなら名前の順
        CollectionAssert.AreEqual({"big.md", "mid.md", "small.txt"}, Names(FolderSort.Sort(entries, SortColumn.Type, False)))
    End Sub

    <TestMethod>
    Public Sub TypeUsesGivenTypeName()
        Dim entries As FileEntry() = {File("a.md", 1, 1), File("b.txt", 1, 1)}
        Dim typeName As Func(Of FileEntry, String) = Function(entry) If(entry.Name.EndsWith(".md", StringComparison.Ordinal), "Z マークダウン", "A テキスト")
        CollectionAssert.AreEqual({"b.txt", "a.md"}, Names(FolderSort.Sort(entries, SortColumn.Type, False, typeName)))
    End Sub

End Class
