Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の目録を覚える（ZipCatalogCache）と、zip の中の一覧の読み込み（ZipBrowser）のテスト（02 §5.6。04 §15。M4-106）。</summary>
<TestClass>
Public Class ZipBrowserTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    ''' <summary>ZipArchive で zip を作る（names の末尾が / ならフォルダ。中身は名前の文字）。</summary>
    Private Shared Sub WriteZip(zip As String, ParamArray names As String())
        Using stream As New FileStream(zip, FileMode.Create), archive As New ZipArchive(stream, ZipArchiveMode.Create, False)
            For Each name As String In names
                Dim entry As ZipArchiveEntry = archive.CreateEntry(name)
                If Not name.EndsWith("/", StringComparison.Ordinal) Then
                    Using writer As New StreamWriter(entry.Open())
                        writer.Write(name)
                    End Using
                End If
            Next
        End Using
    End Sub

    ''' <summary>メモリの上の zip の目録（覚える処理のテスト用）。</summary>
    Private Shared Function CatalogOf(ParamArray names As String()) As ZipCatalog
        Using stream As New MemoryStream()
            Using archive As New ZipArchive(stream, ZipArchiveMode.Create, True)
                For Each name As String In names
                    archive.CreateEntry(name)
                Next
            End Using
            stream.Position = 0
            Return ZipCatalog.Read(stream, Encoding.UTF8)
        End Using
    End Function

    Private Shared Function Names(contents As FolderContents) As String()
        Return contents.Entries.Select(Function(entry) entry.Name).ToArray()
    End Function

    ''' <summary>本物の属性を読み、cloudPath だけをクラウドのみにして返す読み手（読んだ回数を数える）。</summary>
    Private NotInheritable Class CloudReader
        Implements IFileEntryReader

        Private ReadOnly _inner As IFileEntryReader = New MarkdownExplorer.Platform.FileAttributesReader()

        Public Property CloudPath As String

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            Dim entry As FileEntry = _inner.GetEntry(path)
            If Not String.Equals(path, CloudPath, StringComparison.OrdinalIgnoreCase) Then Return entry
            Return New FileEntry(entry.Name, entry.Attributes Or CType(&H400000, FileAttributes), entry.Size, entry.LastWriteTimeUtc)
        End Function

    End Class

    ''' <summary>大きさと更新日時が同じ間は読み直さない。どちらかが変われば読み直す。パスの大文字小文字は区別しない。</summary>
    <TestMethod>
    Public Sub ReadsAgainOnlyWhenZipChanges()
        Dim reads As Integer = 0
        Dim cache As New ZipCatalogCache(Function(path)
                                             reads += 1
                                             Return CatalogOf("a.md")
                                         End Function)
        Dim time As New DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc)
        Dim first As ZipCatalog = cache.GetOrRead("C:\w\a.zip", 100, time)
        Assert.AreSame(first, cache.GetOrRead("C:\W\A.ZIP", 100, time))
        Assert.AreSame(first, cache.TryGet("c:\w\a.zip", 100, time))
        Assert.AreEqual(1, reads)
        Assert.IsNull(cache.TryGet("C:\w\a.zip", 101, time), "大きさが違えば覚えたものを返さない")
        Assert.AreNotSame(first, cache.GetOrRead("C:\w\a.zip", 101, time))
        Assert.AreEqual(2, reads)
        cache.GetOrRead("C:\w\a.zip", 101, time.AddSeconds(2))
        Assert.AreEqual(3, reads, "更新日時が違えば読み直す")
        Assert.AreEqual(1, cache.Count, "同じ zip は 1 つだけ覚える")
    End Sub

    ''' <summary>覚える数を超えたら、使っていないものから捨てる。F5 では忘れる。読めなかったものは覚えない。</summary>
    <TestMethod>
    Public Sub ForgetsLeastRecentlyUsedAndFailures()
        Dim reads As New List(Of String)()
        Dim cache As New ZipCatalogCache(Function(path)
                                             reads.Add(path)
                                             If path.EndsWith("bad.zip", StringComparison.Ordinal) Then Throw New InvalidDataException("zip として読めません。")
                                             Return CatalogOf("x.md")
                                         End Function, capacity:=2)
        Dim time As DateTime = DateTime.UtcNow
        cache.GetOrRead("C:\a.zip", 1, time)
        cache.GetOrRead("C:\b.zip", 1, time)
        Assert.IsNotNull(cache.TryGet("C:\a.zip", 1, time))
        cache.GetOrRead("C:\c.zip", 1, time)
        Assert.AreEqual(2, cache.Count)
        Assert.IsNull(cache.TryGet("C:\b.zip", 1, time), "最後に使ったのが古いものを捨てる")
        Assert.IsNotNull(cache.TryGet("C:\a.zip", 1, time))
        cache.Forget("C:\A.zip")
        Assert.IsNull(cache.TryGet("C:\a.zip", 1, time))
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() cache.GetOrRead("C:\bad.zip", 1, time))
        Assert.IsNull(cache.TryGet("C:\bad.zip", 1, time))
        Assert.AreEqual(1, cache.Count)
    End Sub

    ''' <summary>zip のファイルの中だけを zip とみなす（名前が .zip のフォルダ・ない zip は分けない）。</summary>
    <TestMethod>
    Public Sub SplitsOnlyAtZipFiles()
        Dim zip As String = Path.Combine(_folder, "a.zip")
        WriteZip(zip, "docs/a.md")
        Directory.CreateDirectory(Path.Combine(_folder, "x.zip", "sub"))
        Dim browser As New ZipBrowser(New ZipCatalogCache(Function(p) ZipCatalog.Read(p, Encoding.UTF8)), New MarkdownExplorer.Platform.FileAttributesReader())
        Dim location As ArchivePath = browser.Split(Path.Combine(zip, "docs"))
        Assert.IsNotNull(location)
        Assert.AreEqual(zip, location.ZipPath)
        Assert.AreEqual("docs", location.InnerPath)
        Assert.IsTrue(browser.Split(zip).IsRoot)
        Assert.IsNull(browser.Split(Path.Combine(_folder, "x.zip", "sub")))
        Assert.IsNull(browser.Split(Path.Combine(_folder, "none.zip", "docs")))
        Assert.IsNull(browser.Split(_folder))
    End Sub

    ''' <summary>目録から中のフォルダの一覧を作り（目録にないフォルダも補う）、変わらない間は覚えた目録を使う。zip が変われば読み直す。</summary>
    <TestMethod>
    Public Sub ListsFoldersAndReadsAgainAfterChange()
        Dim zip As String = Path.Combine(_folder, "a.zip")
        WriteZip(zip, "docs/a.md", "docs/sub/b.md", "c.txt")
        Dim reads As Integer = 0
        Dim cache As New ZipCatalogCache(Function(p)
                                             reads += 1
                                             Return ZipCatalog.Read(p, Encoding.UTF8)
                                         End Function)
        Dim browser As New ZipBrowser(cache, New MarkdownExplorer.Platform.FileAttributesReader())
        Dim root As ZipFolderListing = browser.List(ArchivePath.Create(zip, ""))
        CollectionAssert.AreEqual({"docs", "c.txt"}, Names(root.Contents))
        Assert.AreEqual(zip, root.Contents.Path)
        Dim docs As ZipFolderListing = browser.List(ArchivePath.Create(zip, "docs"))
        CollectionAssert.AreEqual({"sub", "a.md"}, Names(docs.Contents))
        Assert.AreEqual(Path.Combine(zip, "docs"), docs.Contents.Path)
        Assert.AreSame(root.Catalog, docs.Catalog)
        Assert.AreEqual(1, reads, "中のフォルダを移るたびに読み直さない")
        WriteZip(zip, "other.md")
        File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddMinutes(1))
        CollectionAssert.AreEqual({"other.md"}, Names(browser.List(ArchivePath.Create(zip, "")).Contents))
        Assert.AreEqual(2, reads)
    End Sub

    ''' <summary>中のフォルダ・zip がない（ファイルを指す・消えた）なら DirectoryNotFoundException、zip として読めなければ InvalidDataException。</summary>
    <TestMethod>
    Public Sub ReportsMissingFoldersAndUnreadableZips()
        Dim zip As String = Path.Combine(_folder, "a.zip")
        WriteZip(zip, "docs/a.md")
        Dim bad As String = Path.Combine(_folder, "bad.zip")
        File.WriteAllText(bad, "not a zip")
        Dim browser As New ZipBrowser(New ZipCatalogCache(Function(p) ZipCatalog.Read(p, Encoding.UTF8)), New MarkdownExplorer.Platform.FileAttributesReader())
        Assert.ThrowsExactly(Of DirectoryNotFoundException)(Function() browser.List(ArchivePath.Create(zip, "none")))
        Assert.ThrowsExactly(Of DirectoryNotFoundException)(Function() browser.List(ArchivePath.Create(zip, "docs/a.md")))
        Assert.ThrowsExactly(Of InvalidDataException)(Function() browser.List(ArchivePath.Create(bad, "")))
        File.Delete(zip)
        Assert.ThrowsExactly(Of DirectoryNotFoundException)(Function() browser.List(ArchivePath.Create(zip, "docs")))
    End Sub

    ''' <summary>クラウドのみの zip は、目録を読む前に知らせる（覚えた目録を使うときは知らせない）。</summary>
    <TestMethod>
    Public Sub NotifiesBeforeDownloadingCloudOnlyZip()
        Dim zip As String = Path.Combine(_folder, "cloud.zip")
        WriteZip(zip, "a.md")
        Dim browser As New ZipBrowser(New ZipCatalogCache(Function(p) ZipCatalog.Read(p, Encoding.UTF8)), New CloudReader() With {.CloudPath = zip})
        Dim notices As Integer = 0
        browser.List(ArchivePath.Create(zip, ""), Sub() notices += 1)
        browser.List(ArchivePath.Create(zip, ""), Sub() notices += 1)
        Assert.AreEqual(1, notices)
    End Sub

    ''' <summary>消えた中のフォルダの上のうち、今もある一番近いフォルダ（なければ根）。根・zip がないときは Nothing。</summary>
    <TestMethod>
    Public Sub FindsNearestExistingFolderInsideZip()
        Dim zip As String = Path.Combine(_folder, "a.zip")
        WriteZip(zip, "a/b/c.md")
        Dim browser As New ZipBrowser(New ZipCatalogCache(Function(p) ZipCatalog.Read(p, Encoding.UTF8)), New MarkdownExplorer.Platform.FileAttributesReader())
        Assert.AreEqual(Path.Combine(zip, "a\b"), browser.FindExistingFolder(ArchivePath.Create(zip, "a/b/gone/deeper")))
        Assert.AreEqual(zip, browser.FindExistingFolder(ArchivePath.Create(zip, "gone/deeper")))
        Assert.IsNull(browser.FindExistingFolder(ArchivePath.Create(zip, "")))
        Assert.IsNull(browser.FindExistingFolder(ArchivePath.Create(Path.Combine(_folder, "none.zip"), "a")))
    End Sub

    ''' <summary>クラウドのみの zip は、目録を覚えていなければ、移る先を探すために読まない（覚えていれば、それで探す）。</summary>
    <TestMethod>
    Public Sub DoesNotReadCloudOnlyZipToFindExistingFolder()
        Dim zip As String = Path.Combine(_folder, "cloud.zip")
        WriteZip(zip, "a/b/c.md")
        Dim reads As Integer = 0
        Dim cache As New ZipCatalogCache(Function(p)
                                             reads += 1
                                             Return ZipCatalog.Read(p, Encoding.UTF8)
                                         End Function)
        Dim browser As New ZipBrowser(cache, New CloudReader() With {.CloudPath = zip})
        Assert.IsNull(browser.FindExistingFolder(ArchivePath.Create(zip, "a/gone")))
        Assert.AreEqual(0, reads, "クラウドのみの zip を読まない")
        browser.List(ArchivePath.Create(zip, ""), Sub()
                                                  End Sub)
        Assert.AreEqual(1, reads)
        Assert.AreEqual(Path.Combine(zip, "a"), browser.FindExistingFolder(ArchivePath.Create(zip, "a/gone")))
        Assert.AreEqual(1, reads, "覚えた目録で探す")
    End Sub

    ''' <summary>
    ''' リンク先の項目（M4-108）: zip の中は目録から（フォルダ・ファイルの大きさ。大文字小文字は区別しない）、zip 自身・ふつうのパスは属性から（場所は Nothing）。
    ''' ないものは FileNotFoundException。
    ''' </summary>
    <TestMethod>
    Public Sub GetsLinkTargetsInsideZip()
        Dim zip As String = Path.Combine(_folder, "a.zip")
        WriteZip(zip, "docs/a.md", "docs/sub/", "img.png")
        Dim plain As String = Path.Combine(_folder, "b.md")
        File.WriteAllText(plain, "b")
        Dim browser As New ZipBrowser(New ZipCatalogCache(Function(p) ZipCatalog.Read(p, Encoding.UTF8)), New MarkdownExplorer.Platform.FileAttributesReader())
        Dim location As ArchivePath = Nothing
        Dim item As FileEntry = browser.GetItem(Path.Combine(zip, "DOCS", "a.md"), location)
        Assert.IsFalse(item.IsDirectory)
        Assert.AreEqual(CLng("docs/a.md".Length), item.Size)
        Assert.AreEqual(zip, location.ZipPath)
        Assert.AreEqual("DOCS/a.md", location.InnerPath)
        Assert.IsTrue(browser.GetItem(Path.Combine(zip, "docs", "sub"), location).IsDirectory)
        Assert.IsTrue(browser.GetItem(Path.Combine(zip, "docs"), location).IsDirectory, "目録に項目のないフォルダ")
        Dim self As FileEntry = browser.GetItem(zip, location)
        Assert.IsFalse(self.IsDirectory, "zip 自身はファイル")
        Assert.IsNull(location)
        Assert.AreEqual(1L, browser.GetItem(plain, location).Size)
        Assert.IsNull(location)
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() browser.GetItem(Path.Combine(zip, "none.md"), location))
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() browser.GetItem(Path.Combine(_folder, "none.md"), location))
    End Sub

End Class
