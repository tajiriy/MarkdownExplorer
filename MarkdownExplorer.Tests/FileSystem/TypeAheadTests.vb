Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class TypeAheadTests

    Private Shared ReadOnly Names As String() = {"Apple", "banana", "Berry", "cherry", "blue.md"}

    <TestMethod>
    Public Sub FindsPrefixIgnoringCase()
        Assert.AreEqual(0, TypeAhead.FindIndex(Names, "a", 0))
        Assert.AreEqual(1, TypeAhead.FindIndex(Names, "B", 0))
        Assert.AreEqual(2, TypeAhead.FindIndex(Names, "ber", 0))
        Assert.AreEqual(4, TypeAhead.FindIndex(Names, "blu", 0))
    End Sub

    ''' <summary>start から探し、末尾まで行ったら先頭へ戻る（同じ文字を続けて打つと次の項目へ進む）。</summary>
    <TestMethod>
    Public Sub WrapsAroundFromStart()
        Assert.AreEqual(2, TypeAhead.FindIndex(Names, "b", 2))
        Assert.AreEqual(4, TypeAhead.FindIndex(Names, "b", 3))
        Assert.AreEqual(1, TypeAhead.FindIndex(Names, "b", 5))
        Assert.AreEqual(0, TypeAhead.FindIndex(Names, "app", 3))
        Assert.AreEqual(0, TypeAhead.FindIndex(Names, "a", -1))
    End Sub

    ''' <summary>項目から名前を取り出して探す形（一覧で使う）。</summary>
    <TestMethod>
    Public Sub FindsInItemsByName()
        Dim entries As FileEntry() = Names.Select(Function(name) New FileEntry(name, IO.FileAttributes.Archive, 1, DateTime.UtcNow)).ToArray()
        Assert.AreEqual(3, TypeAhead.FindIndex(entries, Function(entry) entry.Name, "ch", 0))
        Assert.AreEqual(4, TypeAhead.FindIndex(entries, Function(entry) entry.Name, "b", 3))
    End Sub

    <TestMethod>
    Public Sub NotFoundOrEmpty()
        Assert.AreEqual(-1, TypeAhead.FindIndex(Names, "z", 0))
        Assert.AreEqual(-1, TypeAhead.FindIndex(Names, "", 0))
        Assert.AreEqual(-1, TypeAhead.FindIndex(New String() {}, "a", 0))
    End Sub

End Class
