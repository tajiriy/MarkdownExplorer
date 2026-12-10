Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ビューワのファイルパネル（02 §7.2。M2-43）。</summary>
<TestClass>
Public Class FilePanelListingTests

    Private Shared ReadOnly Extensions As String() = {".md", ".markdown"}

    Private Shared Function Folder(name As String) As FileEntry
        Return New FileEntry(name, FileAttributes.Directory, 0, DateTime.MinValue)
    End Function

    Private Shared Function File(name As String, Optional size As Long = 1) As FileEntry
        Return New FileEntry(name, FileAttributes.Archive, size, DateTime.MinValue)
    End Function

    ''' <summary>サブフォルダと Markdown のファイルを、並びのまま出す（ほかのファイルは出さない）。絞り込みがなければ、サブフォルダはすべて。</summary>
    <TestMethod>
    Public Sub ListsFoldersAndMarkdown()
        Dim entries As FileEntry() = {Folder("images"), Folder("notes"), File("README.md"), File("spec.MARKDOWN"), File("data.txt"), File("md")}
        Dim items As List(Of FilePanelItem) = FilePanelListing.Build(entries, Extensions, Nothing)
        CollectionAssert.AreEqual({"images", "notes", "README.md", "spec.MARKDOWN"}, items.Select(Function(item) item.Name).ToArray())
        CollectionAssert.AreEqual({True, True, False, False}, items.Select(Function(item) item.IsFolder).ToArray())
        ' 索引で絞り込めるときは、Markdown を含むサブフォルダだけ（大文字小文字は区別しない）
        Dim filtered As List(Of FilePanelItem) = FilePanelListing.Build(entries, Extensions, New List(Of String) From {"NOTES"})
        CollectionAssert.AreEqual({"notes", "README.md", "spec.MARKDOWN"}, filtered.Select(Function(item) item.Name).ToArray())
        Assert.AreEqual(2, FilePanelListing.Build(entries, Nothing, Nothing).Count, "拡張子がなければフォルダだけ")
        ' ファイルの大きさを持つ（ビューワで開く前の大きさの確かめ。M3-00e）。フォルダは 0
        Dim sized As List(Of FilePanelItem) = FilePanelListing.Build({Folder("docs"), File("big.md", 20L * 1024 * 1024)}, Extensions, Nothing)
        CollectionAssert.AreEqual({0L, 20L * 1024 * 1024}, sized.Select(Function(item) item.Size).ToArray())
        ' クラウドのみの印を持つ（キーで選んだだけでは開かない。M4-100）。フォルダは持たない
        Dim cloud As List(Of FilePanelItem) = FilePanelListing.Build(
            {New FileEntry("online", FileAttributes.Directory Or CType(&H400000, FileAttributes), 0, DateTime.MinValue),
             New FileEntry("cloud.md", FileAttributes.Archive Or CType(&H400000, FileAttributes), 5, DateTime.MinValue),
             New FileEntry("offline.md", FileAttributes.Offline, 5, DateTime.MinValue),
             File("local.md")}, Extensions, Nothing)
        CollectionAssert.AreEqual({False, True, True, False}, cloud.Select(Function(item) item.IsCloudOnly).ToArray())
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() FilePanelListing.Build(Nothing, Extensions, Nothing))
    End Sub

    ''' <summary>
    ''' フォルダをビューワで開いたときに最初に出す文書（02 §7.3。M4-101）: README.md を大文字小文字によらず先に、なければ並びの先頭のファイル。フォルダは
    ''' 選ばない。ファイルがなければ Nothing。
    ''' </summary>
    <TestMethod>
    Public Sub ChoosesInitialDocument()
        Dim withReadme As List(Of FilePanelItem) = FilePanelListing.Build({Folder("README.md"), Folder("images"), File("a.md"), File("readme.MD"), File("z.md")}, Extensions, Nothing)
        Assert.AreEqual("readme.MD", FilePanelListing.InitialDocument(withReadme).Name, "README.md が先（同じ名前のフォルダは選ばない）")
        Dim withoutReadme As List(Of FilePanelItem) = FilePanelListing.Build({Folder("docs"), File("02-spec.md"), File("01-intro.markdown"), File("README.txt")}, Extensions, Nothing)
        Assert.AreEqual("02-spec.md", FilePanelListing.InitialDocument(withoutReadme).Name, "なければ並びの先頭のファイル")
        ' README.markdown は README.md ではない（プレビューと同じ名前だけ）
        Dim otherReadme As List(Of FilePanelItem) = FilePanelListing.Build({File("guide.md"), File("README.markdown")}, Extensions, Nothing)
        Assert.AreEqual("guide.md", FilePanelListing.InitialDocument(otherReadme).Name)
        Assert.IsNull(FilePanelListing.InitialDocument(FilePanelListing.Build({Folder("a"), Folder("b"), File("x.txt")}, Extensions, Nothing)), "フォルダだけなら Nothing")
        Assert.IsNull(FilePanelListing.InitialDocument(New List(Of FilePanelItem)()))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() FilePanelListing.InitialDocument(Nothing))
    End Sub

    ''' <summary>
    ''' 索引から、配下（孫以下・入れ子のルートを含む）に Markdown があるサブフォルダを求める。直下のファイル・削除済みの行・ほかの拡張子は数えない。
    ''' </summary>
    <TestMethod>
    Public Sub FindsChildFoldersContainingMarkdown()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 1US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 1US, 0, 0)
        Dim a As Integer = index.Add(docs, "a", EntryFlags.Directory, 1US, 0, 0)
        Dim deep As Integer = index.Add(a, "deep", EntryFlags.Directory, 1US, 0, 0)
        index.Add(deep, "x.MD", EntryFlags.None, 1US, 1, 0)
        Dim b As Integer = index.Add(docs, "b", EntryFlags.Directory, 1US, 0, 0)
        index.Add(b, "y.txt", EntryFlags.None, 1US, 1, 0)
        Dim c As Integer = index.Add(docs, "c", EntryFlags.Directory, 1US, 0, 0)
        Dim removed As Integer = index.Add(c, "z.md", EntryFlags.None, 1US, 1, 0)
        index.Delete(removed)
        index.Add(docs, "e", EntryFlags.Directory, 1US, 0, 0)
        index.Add(docs, "top.md", EntryFlags.None, 1US, 1, 0)
        ' 入れ子のルート（docs\e の中）の Markdown は、e の配下として数える
        Dim nested As Integer = index.Add(-1, RootPath.Normalize("C:\docs\e\inner"), EntryFlags.Directory, 2US, 0, 0)
        index.Add(nested, "w.markdown", EntryFlags.None, 2US, 1, 0)
        Dim found As HashSet(Of String) = index.ChildFoldersContaining(docs, Extensions)
        CollectionAssert.AreEquivalent({"a", "e"}, found.ToArray())
        Assert.AreEqual(0, index.ChildFoldersContaining(docs, New String() {}).Count, "拡張子がなければ空")
        Assert.AreEqual(0, index.ChildFoldersContaining(index.FindPath("C:\docs\top.md"), Extensions).Count, "ファイルの行なら空")
        CollectionAssert.AreEquivalent({"docs"}, index.ChildFoldersContaining(root, Extensions).ToArray())
    End Sub

End Class
