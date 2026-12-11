Imports System.IO
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の中で名前を探す索引（<see cref="ZipCatalog.CreateNameIndex"/>。範囲・深さ・パスを含む語・フルパス。02 §5.6。M4-112）。</summary>
<TestClass>
Public Class ZipSearchIndexTests

    Private Const ZipPath As String = "c:\work\a.zip"

    Private Shared Function CatalogOf(raw As RawZip) As ZipCatalog
        Using stream As New MemoryStream(raw.Build())
            Return ZipCatalog.Read(stream, Encoding.UTF8)
        End Using
    End Function

    Private Shared Function Sample() As NameIndex
        Dim catalog As ZipCatalog = CatalogOf(New RawZip().
            Add("guide.md", "root guide").
            Add("docs/").
            Add("docs/guide.md", "docs guide").
            Add("docs/sub/guide-old.md", "old").
            Add("notes/x.txt", "x").
            Add("deep/a/b/guide.txt", "deep").
            Add("../evil-guide.md", "evil").
            Add("bad?guide.md", "bad"))
        Return catalog.CreateNameIndex(ZipPath, New TextNormalizer(True))
    End Function

    Private Shared Function Found(index As NameIndex, text As String, scope As String, childrenOnly As Boolean, Optional fullPath As Boolean = False,
                                  Optional mode As SearchMode = SearchMode.All) As String()
        Dim options As New SearchOptions With {.ScopePath = scope, .ScopeChildrenOnly = childrenOnly, .FullPath = fullPath, .Mode = mode}
        Dim result As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse(text), options)
        Assert.IsFalse(result.ScopeNotIndexed, "範囲のフォルダが索引にある")
        Return result.Top.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>
    ''' 範囲は zip の中のパスで絞る（以下・直下。範囲のフォルダ自身は出さない）。同じ名前なら zip の根から浅い順。目録に項目のないフォルダも出し、一覧に
    ''' 出さない項目（zip の外へ出るパス・使えない文字）は出さない。
    ''' </summary>
    <TestMethod>
    Public Sub SearchesInsideScopeByDepth()
        Dim index As NameIndex = Sample()
        Dim below As String() = Found(index, "guide", "C:\work\a.zip", False)
        CollectionAssert.AreEquivalent({"C:\work\a.zip\guide.md", "C:\work\a.zip\docs\guide.md", "C:\work\a.zip\docs\sub\guide-old.md", "C:\work\a.zip\deep\a\b\guide.txt"}, below)
        Assert.IsTrue(Array.IndexOf(below, "C:\work\a.zip\guide.md") < Array.IndexOf(below, "C:\work\a.zip\docs\guide.md"), "同じ名前なら浅い順")
        CollectionAssert.AreEqual({"C:\work\a.zip\guide.md"}, Found(index, "guide", "C:\WORK\A.ZIP", True))
        CollectionAssert.AreEqual({"C:\work\a.zip\docs\guide.md"}, Found(index, "guide", "C:\work\a.zip\DOCS", True))
        CollectionAssert.AreEquivalent({"C:\work\a.zip\docs\guide.md", "C:\work\a.zip\docs\sub\guide-old.md"}, Found(index, "guide", "C:\work\a.zip\docs", False))
        CollectionAssert.AreEquivalent({"C:\work\a.zip\docs", "C:\work\a.zip\docs\sub", "C:\work\a.zip\notes", "C:\work\a.zip\deep", "C:\work\a.zip\deep\a", "C:\work\a.zip\deep\a\b"},
                                       Found(index, "!zzz", "C:\work\a.zip", False, mode:=SearchMode.Folders))
        Assert.AreEqual(0, Found(index, "evil", "C:\work\a.zip", False).Length)
        Assert.AreEqual(0, Found(index, "bad", "C:\work\a.zip", False).Length)
    End Sub

    ''' <summary>パスを含む語・除く語・フルパスの照合は、zip の中のパス（C:\work\a.zip\docs\guide.md）に当たる。</summary>
    <TestMethod>
    Public Sub MatchesPathTermsAgainstArchivePaths()
        Dim index As NameIndex = Sample()
        CollectionAssert.AreEqual({"C:\work\a.zip\docs\sub\guide-old.md"}, Found(index, "sub\guide", "C:\work\a.zip", False))
        CollectionAssert.AreEquivalent({"C:\work\a.zip\guide.md", "C:\work\a.zip\deep\a\b\guide.txt"}, Found(index, "guide !docs\", "C:\work\a.zip", False))
        Assert.AreEqual(0, Found(index, "a.zip guide", "C:\work\a.zip", False).Length, "名前には a.zip がない")
        Assert.AreEqual(4, Found(index, "a.zip guide", "C:\work\a.zip", False, fullPath:=True).Length, "フルパスなら zip のパスにも当たる")
    End Sub

    ''' <summary>大きさは展開後の大きさ、更新日時は一覧と同じ（FILETIME）。フォルダの印だけを付ける。zip のパスがルートの形にできなければ Nothing。</summary>
    <TestMethod>
    Public Sub KeepsSizeTimeAndFolderFlags()
        Dim index As NameIndex = Sample()
        Dim guide As Integer = index.FindPath("C:\work\a.zip\docs\guide.md")
        Assert.IsTrue(guide >= 0)
        Assert.AreEqual(CLng("docs guide".Length), index.GetSize(guide))
        Assert.AreEqual(ZipCatalog.DosToDateTime(&H6000, &H5A2A).ToUniversalTime().ToFileTimeUtc(), index.GetLastWriteTime(guide))
        Assert.AreEqual(EntryFlags.None, index.GetFlags(guide))
        Assert.IsTrue(index.IsDirectory(index.FindPath("C:\work\a.zip\deep\a")), "目録に項目のないフォルダ")
        Assert.AreEqual(ZipCatalog.DosToDateTime(&H6000, &H5A2A).ToUniversalTime().ToFileTimeUtc(), index.GetLastWriteTime(index.FindPath("C:\work\a.zip\deep")))
        Assert.IsNull(CatalogOf(New RawZip().Add("a.md")).CreateNameIndex("a.zip", New TextNormalizer(True)))
    End Sub

    ''' <summary>取り消したら、索引を作り終えずに OperationCanceledException を投げる。</summary>
    <TestMethod>
    Public Sub StopsWhenCanceled()
        Dim catalog As ZipCatalog = CatalogOf(New RawZip().Add("a.md", "a").Add("docs/b.md", "b"))
        Using cancel As New CancellationTokenSource()
            cancel.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Sub() catalog.CreateNameIndex(ZipPath, New TextNormalizer(True), cancel.Token))
        End Using
        Assert.IsTrue(catalog.CreateNameIndex(ZipPath, New TextNormalizer(True), CancellationToken.None).FindPath("C:\work\a.zip\docs\b.md") >= 0)
    End Sub

End Class
