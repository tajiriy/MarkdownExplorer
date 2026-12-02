Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>検索結果の列の順の並び（02 §3.7、M1-85a）。すべての一致から、その列の順で上位を選び直す。</summary>
<TestClass>
Public Class ColumnSortTests

    Private Shared Function CreateIndex() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim alpha As Integer = index.Add(root, "x-alpha", EntryFlags.Directory, 0US, 0, 0)
        Dim beta As Integer = index.Add(root, "x-beta10", EntryFlags.Directory, 0US, 0, 0)
        index.Add(root, "x-beta2", EntryFlags.Directory, 0US, 0, 0)
        index.Add(alpha, "x10.txt", EntryFlags.None, 0US, 300, New DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc())
        index.Add(alpha, "x2.txt", EntryFlags.None, 0US, 100, New DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc())
        index.Add(beta, "x1.md", EntryFlags.None, 0US, 100, New DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc())
        index.Add(beta, "y-x.md", EntryFlags.None, 0US, 200, New DateTime(2026, 1, 4, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc())
        Return index
    End Function

    Private Shared Function Names(index As NameIndex, column As SearchSortColumn, descending As Boolean, Optional limit As Integer = 1000,
                                  Optional mode As SearchMode = SearchMode.All) As String()
        Dim options As New SearchOptions With {.SortColumn = column, .SortDescending = descending, .Limit = limit, .Mode = mode}
        Return NameSearcher.Search(index, SearchQuery.Parse("x"), options).Top.Select(Function(hit) index.GetName(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>名前順（数を数として比べる）。フォルダは、どの向きでもファイルより前。</summary>
    <TestMethod>
    Public Sub SortsByNameWithFoldersFirst()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"x-alpha", "x-beta2", "x-beta10", "x1.md", "x2.txt", "x10.txt", "y-x.md"}, Names(index, SearchSortColumn.Name, False))
        CollectionAssert.AreEqual({"x-beta10", "x-beta2", "x-alpha", "y-x.md", "x10.txt", "x2.txt", "x1.md"}, Names(index, SearchSortColumn.Name, True))
    End Sub

    ''' <summary>更新日時・サイズ。同じ値なら名前順（昇順）。上位は、表示の上限で切る前のすべての一致から選ぶ。</summary>
    <TestMethod>
    Public Sub SortsByModifiedAndSizeAcrossAllHits()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"x1.md", "y-x.md"}, Names(index, SearchSortColumn.Modified, True, limit:=2, mode:=SearchMode.Files), "新しい順の上位 2 件")
        CollectionAssert.AreEqual({"x2.txt", "x10.txt"}, Names(index, SearchSortColumn.Modified, False, limit:=2, mode:=SearchMode.Files), "古い順の上位 2 件")
        CollectionAssert.AreEqual({"x1.md", "x2.txt", "y-x.md", "x10.txt"}, Names(index, SearchSortColumn.Size, False, mode:=SearchMode.Files), "同じ大きさは名前順")
        CollectionAssert.AreEqual({"x10.txt", "y-x.md", "x1.md", "x2.txt"}, Names(index, SearchSortColumn.Size, True, mode:=SearchMode.Files), "降順でも同じ大きさは名前の昇順")
    End Sub

    ''' <summary>場所（親のフォルダのパス）の順。同じ場所なら名前順。ルートのフォルダの場所は、ルートのパスの名前より前。</summary>
    <TestMethod>
    Public Sub SortsByLocation()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"x2.txt", "x10.txt", "x1.md", "y-x.md"}, Names(index, SearchSortColumn.Location, False, mode:=SearchMode.Files))
        CollectionAssert.AreEqual({"x1.md", "y-x.md", "x2.txt", "x10.txt"}, Names(index, SearchSortColumn.Location, True, mode:=SearchMode.Files))
        Dim withRoots As NameIndex = CreateIndex()
        withRoots.Add(-1, "E:\a\x-root", EntryFlags.Directory, 1US, 0, 0)
        withRoots.Add(-1, "E:\b\x-root", EntryFlags.Directory, 2US, 0, 0)
        Dim options As New SearchOptions With {.SortColumn = SearchSortColumn.Location, .Mode = SearchMode.Folders}
        Dim paths As String() = NameSearcher.Search(withRoots, SearchQuery.Parse("x-root"), options).Top.Select(Function(hit) withRoots.GetFullPath(hit.EntryIndex)).ToArray()
        CollectionAssert.AreEqual({"E:\a\x-root", "E:\b\x-root"}, paths)
    End Sub

    ''' <summary>
    ''' 場所の順は、フォルダの木の順（同じ親の中は名前順で、深さ優先）。パスの文字の順とは違い、フォルダの中のフォルダはそのフォルダのすぐ後に来る
    ''' （a\b は a-c より前）。索引が変わったら順位を求め直す（木の形の版）。
    ''' </summary>
    <TestMethod>
    Public Sub LocationFollowsTreeOrderAndIndexChanges()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim a As Integer = index.Add(root, "a", EntryFlags.Directory, 0US, 0, 0)
        Dim ac As Integer = index.Add(root, "a-c", EntryFlags.Directory, 0US, 0, 0)
        Dim ab As Integer = index.Add(a, "b", EntryFlags.Directory, 0US, 0, 0)
        index.Add(ac, "f1.txt", EntryFlags.None, 0US, 1, 0)
        index.Add(ab, "f2.txt", EntryFlags.None, 0US, 1, 0)
        index.Add(a, "f3.txt", EntryFlags.None, 0US, 1, 0)
        Dim options As New SearchOptions With {.SortColumn = SearchSortColumn.Location, .Mode = SearchMode.Files}
        Dim order As Func(Of String()) = Function() NameSearcher.Search(index, SearchQuery.Parse(".txt"), options).Top.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray()
        CollectionAssert.AreEqual({"D:\a\f3.txt", "D:\a\b\f2.txt", "D:\a-c\f1.txt"}, order())
        ' a の前に来る名前のフォルダを足すと、そのフォルダの中が先頭に来る（前に求めた順位を使い回さない）
        index.Add(index.Add(root, "0", EntryFlags.Directory, 0US, 0, 0), "f0.txt", EntryFlags.None, 0US, 1, 0)
        CollectionAssert.AreEqual({"D:\0\f0.txt", "D:\a\f3.txt", "D:\a\b\f2.txt", "D:\a-c\f1.txt"}, order())
    End Sub

    ''' <summary>列の値も名前も同じ（別のフォルダの同じ名前）なら、昇順でも降順でも索引の順（並びを 1 つに決める）。</summary>
    <TestMethod>
    Public Sub BreaksTiesByIndexOrder()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim first As Integer = index.Add(index.Add(root, "p", EntryFlags.Directory, 0US, 0, 0), "A.txt", EntryFlags.None, 0US, 10, 0)
        Dim second As Integer = index.Add(index.Add(root, "q", EntryFlags.Directory, 0US, 0, 0), "A.txt", EntryFlags.None, 0US, 10, 0)
        For Each descending As Boolean In {False, True}
            For Each column As SearchSortColumn In {SearchSortColumn.Name, SearchSortColumn.Size, SearchSortColumn.Modified}
                Dim options As New SearchOptions With {.SortColumn = column, .SortDescending = descending, .Mode = SearchMode.Files}
                Dim order As Integer() = NameSearcher.Search(index, SearchQuery.Parse("a.txt"), options).Top.Select(Function(hit) hit.EntryIndex).ToArray()
                CollectionAssert.AreEqual({first, second}, order, column.ToString() & If(descending, " 降順", " 昇順"))
            Next
        Next
    End Sub

    ''' <summary>関連度順の並べ方には使えない（HitRanker で並べる）。既定は関連度順。</summary>
    <TestMethod>
    Public Sub RelevanceIsDefault()
        Assert.AreEqual(SearchSortColumn.Relevance, New SearchOptions().SortColumn)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() New ColumnRanker(CreateIndex(), SearchSortColumn.Relevance, False))
    End Sub

End Class
