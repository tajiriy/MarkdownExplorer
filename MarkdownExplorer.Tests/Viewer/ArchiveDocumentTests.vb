Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' ビューワの zip の中の文書（ArchiveDocument）と、ファイルパネルの Markdown を含むフォルダ（ZipCatalog.ChildFoldersContaining）のテスト（02 §5.6。
''' 04 §15。M4-108a）。一時フォルダの中だけで確かめる。
''' </summary>
<TestClass>
Public Class ArchiveDocumentTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        Dim extended As String = LongPath.ToExtended(_folder)
        If Not Directory.Exists(extended) Then Return
        For Each item As String In Directory.GetFiles(extended, "*", SearchOption.AllDirectories)
            File.SetAttributes(item, FileAttributes.Normal)
        Next
        Directory.Delete(extended, True)
    End Sub

    ''' <summary>ZipArchive で zip を作る（項目の名前と中身の組）。</summary>
    Private Function WriteZip(fileName As String, ParamArray items As String()) As String
        Dim zip As String = Path.Combine(_folder, fileName)
        Using stream As New FileStream(zip, FileMode.Create), archive As New ZipArchive(stream, ZipArchiveMode.Create, False)
            For index As Integer = 0 To items.Length - 1 Step 2
                Dim entry As ZipArchiveEntry = archive.CreateEntry(items(index))
                Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                    writer.Write(items(index + 1))
                End Using
            Next
        End Using
        Return zip
    End Function

    ''' <summary>本物の属性を読み、CloudPath だけをクラウドのみにして返す読み手。</summary>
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

    Private Function NewFetcher(reader As IFileEntryReader) As ZipItemFetcher
        Dim catalogs As New ZipCatalogCache(Function(p) ZipCatalog.Read(p, Encoding.UTF8))
        Return New ZipItemFetcher(catalogs, reader, New ZipCache(Path.Combine(_folder, "run-1", "zip")))
    End Function

    ''' <summary>zip の中の文書を取り出して読む（文字コード・大きさ・更新日時は取り出したファイルのもの）。</summary>
    <TestMethod>
    Public Sub ReadsDocumentInsideZip()
        Dim zip As String = WriteZip("a.zip", "docs/a.md", "# 見出し")
        Dim reader As New MarkdownExplorer.Platform.FileAttributesReader()

        Dim read As DocumentRead = ArchiveDocument.Read(NewFetcher(reader), ArchivePath.Create(zip, "docs/a.md"), reader, ViewerDocument.MaxBytes, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(DocumentReadKind.Read, read.Kind)
        Assert.AreEqual("# 見出し", read.Text)
        Assert.AreEqual(CLng(Encoding.UTF8.GetByteCount("# 見出し")), read.Size)
        Assert.AreNotEqual(DateTime.MinValue, read.LastWriteTimeUtc)
    End Sub

    ''' <summary>大きすぎる文書は取り出さない。クラウドのみの zip は許されたときだけ読む。パスワード付きの項目は断る。ないものは見つからない。</summary>
    <TestMethod>
    Public Sub ReportsLargeCloudOnlyRefusedAndMissing()
        Dim zip As String = Path.Combine(_folder, "r.zip")
        File.WriteAllBytes(zip, New RawZip().Add("secret.md", "0123456789", flags:=ZipEntryInfo.FlagEncrypted).Add("big.md", "0123456789").Build())
        Dim reader As New MarkdownExplorer.Platform.FileAttributesReader()
        Dim fetcher As ZipItemFetcher = NewFetcher(reader)

        Dim large As DocumentRead = ArchiveDocument.Read(fetcher, ArchivePath.Create(zip, "big.md"), reader, 9, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(DocumentReadKind.TooLarge, large.Kind)
        Assert.AreEqual(10L, large.Size)
        Assert.IsFalse(Directory.Exists(Path.Combine(_folder, "run-1")), "大きすぎる文書は取り出さない")

        Dim refused As ZipExtractException = Assert.ThrowsExactly(Of ZipExtractException)(
            Sub() ArchiveDocument.Read(fetcher, ArchivePath.Create(zip, "secret.md"), reader, 1024, allowCloudOnly:=False, CancellationToken.None))
        Assert.AreEqual(ZipExtractProblem.Encrypted, refused.Problem)
        Assert.IsInstanceOfType(refused, GetType(IOException))

        Assert.ThrowsExactly(Of FileNotFoundException)(
            Sub() ArchiveDocument.Read(fetcher, ArchivePath.Create(zip, "none.md"), reader, 1024, allowCloudOnly:=False, CancellationToken.None))

        Dim cloudZip As String = WriteZip("c.zip", "a.md", "# a")
        Dim cloud As New CloudReader() With {.CloudPath = cloudZip}
        Dim cloudFetcher As ZipItemFetcher = NewFetcher(cloud)
        Dim skipped As DocumentRead = ArchiveDocument.Read(cloudFetcher, ArchivePath.Create(cloudZip, "a.md"), cloud, 1024, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(DocumentReadKind.CloudOnly, skipped.Kind)
        Dim downloaded As DocumentRead = ArchiveDocument.Read(cloudFetcher, ArchivePath.Create(cloudZip, "a.md"), cloud, 1024, allowCloudOnly:=True, CancellationToken.None)
        Assert.AreEqual(DocumentReadKind.Read, downloaded.Kind)
        Assert.AreEqual("# a", downloaded.Text)
    End Sub

    ''' <summary>zip の中でありうるかは、パスの形（途中の要素の名前が .zip で終わる）だけで見る。</summary>
    <TestMethod>
    Public Sub TellsPathsThatMayBeInZip()
        Assert.IsTrue(ArchiveDocument.MayBeInZip("C:\work\a.zip\docs\a.md"))
        Assert.IsTrue(ArchiveDocument.MayBeInZip("\\server\share\B.ZIP\a.md"))
        Assert.IsFalse(ArchiveDocument.MayBeInZip("C:\work\docs\a.md"))
        Assert.IsFalse(ArchiveDocument.MayBeInZip("C:\work\a.zipx\a.md"))
        Assert.IsFalse(ArchiveDocument.MayBeInZip(Nothing))
    End Sub

    ''' <summary>
    ''' ファイルパネルに出すフォルダは、配下（どの深さでも）に Markdown があるもの（拡張子の大文字小文字は区別しない）。目録に項目のないフォルダも見る。
    ''' 直下のファイルは数えない。
    ''' </summary>
    <TestMethod>
    Public Sub FindsFoldersContainingMarkdown()
        Dim zip As String = WriteZip("p.zip",
                                     "top.md", "#",
                                     "docs/guide.MD", "#",
                                     "deep/a/b/c/note.markdown", "#",
                                     "images/pic.png", "png",
                                     "empty/", "",
                                     "mixed/readme.txt", "t",
                                     "mixed/sub/x.md", "#")
        Dim catalog As ZipCatalog = ZipCatalog.Read(zip, Encoding.UTF8)
        Dim extensions As String() = {".md", ".markdown"}

        Dim root As HashSet(Of String) = catalog.ChildFoldersContaining(ArchivePath.Create(zip, ""), extensions)
        CollectionAssert.AreEquivalent({"docs", "deep", "mixed"}, root.ToArray())
        Assert.IsTrue(root.Contains("DOCS"), "大文字小文字は区別しない")
        CollectionAssert.AreEquivalent({"sub"}, catalog.ChildFoldersContaining(ArchivePath.Create(zip, "mixed"), extensions).ToArray())
        Assert.AreEqual(0, catalog.ChildFoldersContaining(ArchivePath.Create(zip, "images"), extensions).Count)
        Assert.AreEqual(0, catalog.ChildFoldersContaining(ArchivePath.Create(zip, "none"), extensions).Count, "ないフォルダは空")
        Assert.AreEqual(0, catalog.ChildFoldersContaining(ArchivePath.Create(zip, ""), New String() {}).Count, "拡張子がなければ空")
    End Sub

End Class
