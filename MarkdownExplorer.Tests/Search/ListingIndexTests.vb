Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>読み込み済みの一覧から作る一時の名前索引（範囲「このフォルダ直下」で、フォルダが索引の対象外のとき。02 §3.3、M4-04）。</summary>
<TestClass>
Public Class ListingIndexTests

    Private Shared ReadOnly Modified As New DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc)

    Private Shared Function Listing() As FolderContents
        Return New FolderContents("e:\USB\docs\", New List(Of FileEntry) From {
            New FileEntry("sub", FileAttributes.Directory, 0, Modified),
            New FileEntry("spec.md", FileAttributes.Normal, 120, Modified),
            New FileEntry("Spec-old.md", FileAttributes.Normal, 80, Modified.AddDays(-1)),
            New FileEntry("specification.txt", FileAttributes.Hidden, 10, Modified),
            New FileEntry("readme.txt", FileAttributes.Normal, 5, Modified)})
    End Function

    Private Shared Function Found(index As NameIndex, text As String, Optional mode As SearchMode = SearchMode.All) As String()
        Dim options As New SearchOptions With {.ScopePath = "E:\usb\docs", .ScopeChildrenOnly = True, .Mode = mode}
        Dim result As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse(text), options)
        Assert.IsFalse(result.ScopeNotIndexed)
        Return result.Hits.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>一覧の項目が、フォルダの直下として名前検索にかかる（照合・モード・ext: は名前検索と同じ。フォルダ自身は出さない）。</summary>
    <TestMethod>
    Public Sub SearchesListedItemsLikeNameIndex()
        Dim index As NameIndex = ListingIndex.Create(Listing(), New TextNormalizer(True))
        CollectionAssert.AreEquivalent({"E:\USB\docs\spec.md", "E:\USB\docs\Spec-old.md", "E:\USB\docs\specification.txt"}, Found(index, "spec"))
        CollectionAssert.AreEqual({"E:\USB\docs\sub"}, Found(index, "!zzz", SearchMode.Folders))
        CollectionAssert.AreEquivalent({"E:\USB\docs\spec.md", "E:\USB\docs\Spec-old.md"}, Found(index, "spec ext:md"))
        CollectionAssert.AreEqual({"E:\USB\docs\readme.txt"}, Found(index, "readme"))
        Assert.AreEqual(0, Found(index, "docs").Length, "フォルダ自身は出さない")
    End Sub

    ''' <summary>大きさ・更新日時・属性を、スキャンと同じ形で持つ（検索結果の行に出す）。</summary>
    <TestMethod>
    Public Sub KeepsSizeTimeAndFlags()
        Dim index As NameIndex = ListingIndex.Create(Listing(), New TextNormalizer(True))
        Dim spec As Integer = index.FindPath("E:\USB\docs\spec.md")
        Assert.IsTrue(spec >= 0)
        Assert.AreEqual(120L, index.GetSize(spec))
        Assert.AreEqual(Modified.ToFileTimeUtc(), index.GetLastWriteTime(spec))
        Assert.IsTrue(index.IsDirectory(index.FindPath("E:\USB\docs\sub")))
        Assert.AreEqual(EntryFlags.Hidden, index.GetFlags(index.FindPath("E:\USB\docs\specification.txt")) And EntryFlags.Hidden)
    End Sub

    ''' <summary>ルートの形にできないパスなら Nothing。</summary>
    <TestMethod>
    Public Sub ReturnsNothingForUnusablePath()
        Assert.IsNull(ListingIndex.Create(New FolderContents("relative\path", New List(Of FileEntry)()), New TextNormalizer(True)))
    End Sub

    ''' <summary>あいまい一致・並べ方も名前検索と同じ（あいまい一致は部分一致の後ろ。列の順で並べられる）。</summary>
    <TestMethod>
    Public Sub FuzzyAndSortWorkLikeNameSearch()
        Dim index As NameIndex = ListingIndex.Create(Listing(), New TextNormalizer(True))
        Dim fuzzy As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("spcf"),
                                                            New SearchOptions With {.ScopePath = "E:\usb\docs", .ScopeChildrenOnly = True, .Fuzzy = True})
        CollectionAssert.AreEqual({"E:\USB\docs\specification.txt"}, fuzzy.Top.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray())
        Assert.AreEqual(MatchQuality.Fuzzy, fuzzy.Top(0).Quality)
        Dim bySize As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("spec"),
                                                             New SearchOptions With {.ScopePath = "E:\usb\docs", .ScopeChildrenOnly = True, .SortColumn = SearchSortColumn.Size})
        CollectionAssert.AreEqual({"specification.txt", "Spec-old.md", "spec.md"}, bySize.Top.Select(Function(hit) index.GetName(hit.EntryIndex)).ToArray(), "大きさの小さい順")
    End Sub

    ''' <summary>ドライブの直下・共有を根にできる。空の一覧も使える。一覧の中の Nothing は飛ばす。</summary>
    <TestMethod>
    Public Sub HandlesDriveShareAndEmptyListings()
        Dim drive As NameIndex = ListingIndex.Create(New FolderContents("c:\", New List(Of FileEntry) From {New FileEntry("a.md", FileAttributes.Normal, 1, Modified)}),
                                                     New TextNormalizer(True))
        CollectionAssert.AreEqual({"C:\a.md"}, NameSearcher.Search(drive, SearchQuery.Parse("a"), New SearchOptions With {.ScopePath = "C:\", .ScopeChildrenOnly = True}).
                                  Hits.Select(Function(hit) drive.GetFullPath(hit.EntryIndex)).ToArray())
        Dim share As NameIndex = ListingIndex.Create(New FolderContents("\\nas\share", New List(Of FileEntry) From {
                                                         Nothing, New FileEntry("b.md", FileAttributes.Normal, 1, Modified)}),
                                                     New TextNormalizer(True))
        Assert.AreEqual(2, share.Count, "根と b.md だけ")
        CollectionAssert.AreEqual({"\\nas\share\b.md"}, NameSearcher.Search(share, SearchQuery.Parse("b"), New SearchOptions With {.ScopePath = "\\NAS\share", .ScopeChildrenOnly = True}).
                                  Hits.Select(Function(hit) share.GetFullPath(hit.EntryIndex)).ToArray())
        Dim empty As NameIndex = ListingIndex.Create(New FolderContents("D:\empty", New List(Of FileEntry)()), New TextNormalizer(True))
        Assert.AreEqual(0, NameSearcher.Search(empty, SearchQuery.Parse("!zzz"), New SearchOptions With {.ScopePath = "D:\empty", .ScopeChildrenOnly = True}).Hits.Count)
    End Sub

End Class
