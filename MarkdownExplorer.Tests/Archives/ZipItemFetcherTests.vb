Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' zip の中のファイルを使うときの取り出し（ZipItemFetcher）・配信（ServedFileReader.ReadArchived）・待ち合わせの受け渡し（ZipLockHandoff）・プレビューの
''' 上限（ArchivePreview）・「インターネットから来た」印（Platform の ZoneIdentifier）のテスト（02 §5.6。04 §15。M4-108）。一時フォルダの中だけで確かめる。
''' </summary>
<TestClass>
Public Class ZipItemFetcherTests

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
        For Each file As String In Directory.GetFiles(extended, "*", SearchOption.AllDirectories)
            IO.File.SetAttributes(file, FileAttributes.Normal)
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

    ''' <summary>最後に <see cref="NewFetcher"/> で作ったものが、目録を読んだ回数。</summary>
    Private _reads As Integer

    ''' <summary>一時フォルダの置き場に取り出す窓口（marks があれば、取り出したファイルを数える）。</summary>
    Private Function NewFetcher(reader As IFileEntryReader, Optional marks As List(Of String) = Nothing) As ZipItemFetcher
        _reads = 0
        Dim catalogs As New ZipCatalogCache(Function(p)
                                                _reads += 1
                                                Return ZipCatalog.Read(p, Encoding.UTF8)
                                            End Function)
        Dim afterExtract As Action(Of String, String) = Nothing
        If marks IsNot Nothing Then afterExtract = Sub(zipPath, extracted) marks.Add(extracted)
        Return New ZipItemFetcher(catalogs, reader, New ZipCache(Path.Combine(_folder, "run-1", "zip"), afterExtract))
    End Function

    ''' <summary>取り出して、置き場のパスを返す（2 回目は取り出さない）。大文字小文字の違うパスでも見つかる。</summary>
    <TestMethod>
    Public Sub ExtractsItemsOnDemand()
        Dim zip As String = WriteZip("a.zip", "docs/a.md", "# a", "img.png", "png")
        Dim marks As New List(Of String)()

        Dim fetcher As ZipItemFetcher = NewFetcher(New MarkdownExplorer.Platform.FileAttributesReader(), marks)
        Dim result As ZipFetchResult = fetcher.Fetch(ArchivePath.Create(zip, "DOCS/A.MD"), 1024, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(ZipFetchKind.Extracted, result.Kind)
        Assert.AreEqual("docs/a.md", result.Entry.Name)
        Assert.AreEqual("# a", File.ReadAllText(result.Path))
        StringAssert.StartsWith(result.Path, Path.Combine(_folder, "run-1", "zip"))
        Dim again As ZipFetchResult = fetcher.Fetch(ArchivePath.Create(zip, "docs/a.md"), 1024, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(result.Path, again.Path)
        Assert.AreEqual(1, marks.Count, "取り出したときのままなら、取り出し直さない")
        Assert.AreEqual(1, _reads, "目録は覚えたものを使う")
    End Sub

    ''' <summary>「開く」の取り出し（markReadOnly）は読み取り専用にする（上書き保存で黙って失わせない）。取り出し直すとき、変えられていた写しは上書きせず隣に残す（B-ZP-02）。</summary>
    <TestMethod>
    Public Sub OpenedCopyIsReadOnlyAndModifiedCopyIsKept()
        Dim zip As String = WriteZip("a.zip", "docs/a.txt", "original")
        Dim fetcher As ZipItemFetcher = NewFetcher(New MarkdownExplorer.Platform.FileAttributesReader())
        Dim location As ArchivePath = ArchivePath.Create(zip, "docs/a.txt")

        Dim preview As ZipFetchResult = fetcher.Fetch(location, 1024, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(CType(0, FileAttributes), File.GetAttributes(preview.Path) And FileAttributes.ReadOnly, "プレビューの取り出しは読み取り専用にしない")
        Dim opened As ZipFetchResult = fetcher.Fetch(location, 1024, allowCloudOnly:=False, CancellationToken.None, markReadOnly:=True)
        Assert.AreEqual(preview.Path, opened.Path)
        Assert.AreEqual(FileAttributes.ReadOnly, File.GetAttributes(opened.Path) And FileAttributes.ReadOnly, "取り出したままの写しにも付ける")

        ' 開いたアプリで変えた（読み取り専用を外して書いた）ものは、取り出し直しても上書きしない
        File.SetAttributes(opened.Path, FileAttributes.Normal)
        File.WriteAllText(opened.Path, "edited by user")
        Dim again As ZipFetchResult = fetcher.Fetch(location, 1024, allowCloudOnly:=False, CancellationToken.None, markReadOnly:=True)
        Assert.AreEqual("original", File.ReadAllText(again.Path))
        Assert.AreEqual(FileAttributes.ReadOnly, File.GetAttributes(again.Path) And FileAttributes.ReadOnly)
        Dim keptPath As String = Path.Combine(Path.GetDirectoryName(again.Path), "a (変更された写し).txt")
        Assert.AreEqual("edited by user", File.ReadAllText(keptPath))
        Assert.AreEqual(CType(0, FileAttributes), File.GetAttributes(keptPath) And FileAttributes.ReadOnly)
    End Sub

    ''' <summary>わけ（パスワード付き）は大きさより先に見る。大きさの上限を超えたら取り出さない。どちらも置き場に何も作らない。</summary>
    <TestMethod>
    Public Sub RefusesBeforeCheckingSizeAndLeavesNothing()
        Dim zip As String = Path.Combine(_folder, "r.zip")
        File.WriteAllBytes(zip, New RawZip().Add("secret.md", "0123456789", flags:=ZipEntryInfo.FlagEncrypted).Add("big.md", "0123456789").Build())

        Dim fetcher As ZipItemFetcher = NewFetcher(New MarkdownExplorer.Platform.FileAttributesReader())
        Dim refused As ZipFetchResult = fetcher.Fetch(ArchivePath.Create(zip, "secret.md"), 1, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(ZipFetchKind.Refused, refused.Kind)
        Assert.AreEqual(ZipExtractProblem.Encrypted, refused.Problem)
        Dim large As ZipFetchResult = fetcher.Fetch(ArchivePath.Create(zip, "big.md"), 9, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(ZipFetchKind.TooLarge, large.Kind)
        Assert.AreEqual(10L, large.Entry.UncompressedSize)
        Assert.IsNull(large.Path)
        Assert.IsFalse(Directory.Exists(Path.Combine(_folder, "run-1")))
        Assert.AreEqual(ZipFetchKind.Extracted, fetcher.Fetch(ArchivePath.Create(zip, "big.md"), 10, allowCloudOnly:=False, CancellationToken.None).Kind, "上限と同じなら取り出す")
    End Sub

    ''' <summary>クラウドのみの zip は、許されていなければ目録も読まない。許されていれば読んで取り出す。</summary>
    <TestMethod>
    Public Sub ReadsCloudOnlyZipOnlyWhenAllowed()
        Dim zip As String = WriteZip("c.zip", "a.md", "# a")

        Dim fetcher As ZipItemFetcher = NewFetcher(New CloudReader() With {.CloudPath = zip})
        Dim skipped As ZipFetchResult = fetcher.Fetch(ArchivePath.Create(zip, "a.md"), 1024, allowCloudOnly:=False, CancellationToken.None)
        Assert.AreEqual(ZipFetchKind.CloudOnly, skipped.Kind)
        Assert.IsNull(skipped.Entry)
        Assert.AreEqual(0, _reads)
        Assert.AreEqual(ZipFetchKind.Extracted, fetcher.Fetch(ArchivePath.Create(zip, "a.md"), 1024, allowCloudOnly:=True, CancellationToken.None).Kind)
        Assert.AreEqual(1, _reads)
    End Sub

    ''' <summary>ないもの（zip・中のファイル・フォルダを指すパス・zip の根）は断る。</summary>
    <TestMethod>
    Public Sub ReportsMissingItems()
        Dim zip As String = WriteZip("a.zip", "docs/a.md", "# a")

        Dim fetcher As ZipItemFetcher = NewFetcher(New MarkdownExplorer.Platform.FileAttributesReader())
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() fetcher.Fetch(ArchivePath.Create(zip, "none.md"), 1024, False, CancellationToken.None))
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() fetcher.Fetch(ArchivePath.Create(zip, "docs"), 1024, False, CancellationToken.None), "フォルダ")
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() fetcher.Fetch(ArchivePath.Create(Path.Combine(_folder, "none.zip"), "a.md"), 1024, False, CancellationToken.None))
        Assert.ThrowsExactly(Of ArgumentException)(Function() fetcher.Fetch(ArchivePath.Create(zip, ""), 1024, False, CancellationToken.None))
    End Sub

    ''' <summary>
    ''' 配信（ReadArchived）: 取り出して読む。zip を書き直している間は待たずに代わりの画像、クラウドのみの zip も代わりの画像（取り出さない）、取り出さない項目は
    ''' ファイルでない扱い、大きいものは TooLarge。
    ''' </summary>
    <TestMethod>
    Public Sub ServesImagesInsideZip()
        Dim zip As String = Path.Combine(_folder, "i.zip")
        File.WriteAllBytes(zip, New RawZip().Add("img/a.png", "png!").Add("img/secret.png", "x", flags:=ZipEntryInfo.FlagEncrypted).Build())

        Dim reader As New MarkdownExplorer.Platform.FileAttributesReader()
        Dim fetcher As ZipItemFetcher = NewFetcher(reader)
        Dim locks As New ZipLocks()
        Dim image As ArchivePath = ArchivePath.Create(zip, "img/a.png")
        Dim served As ServedFile = ServedFileReader.ReadArchived(image, fetcher, locks, reader, 1024)
        Assert.AreEqual(ServedFileKind.Read, served.Kind)
        Assert.AreEqual("png!", Encoding.UTF8.GetString(served.Bytes))
        Assert.AreEqual(ServedFileKind.TooLarge, ServedFileReader.ReadArchived(image, fetcher, locks, reader, 3).Kind)
        Assert.AreEqual(ServedFileKind.NotFile, ServedFileReader.ReadArchived(ArchivePath.Create(zip, "img/secret.png"), fetcher, locks, reader, 1024).Kind)
        Using writing As IDisposable = locks.EnterWriteAsync(zip, CancellationToken.None).Result
            Dim busy As ServedFile = ServedFileReader.ReadArchived(image, fetcher, locks, reader, 1024)
            Assert.AreEqual(ServedFileKind.Unavailable, busy.Kind)
            Assert.AreEqual(ServedFileReader.ArchiveBusyPlaceholder, busy.Placeholder)
        End Using
        Dim cloudFetcher As ZipItemFetcher = NewFetcher(New CloudReader() With {.CloudPath = zip})
        Dim cloud As ServedFile = ServedFileReader.ReadArchived(image, cloudFetcher, locks, reader, 1024)
        Assert.AreEqual(ServedFileKind.Unavailable, cloud.Kind)
        Assert.AreEqual(ServedFileReader.ArchiveCloudOnlyPlaceholder, cloud.Placeholder)
        Assert.AreEqual(0, locks.Count, "読み終えたら放す")
    End Sub

    ''' <summary>
    ''' 待ち合わせの受け渡し: 作業が使い始める前に呼び出し側が手放せば、そこで放して作業は使えない。使い始めていれば、呼び出し側が手放しても、作業が終える
    ''' まで放さない。
    ''' </summary>
    <TestMethod>
    Public Sub HandsLockToWorkUntilItFinishes()
        Dim locks As New ZipLocks()
        Dim early As New ZipLockHandoff(locks.EnterReadAsync("a.zip", CancellationToken.None).Result)
        early.Abandon()
        Assert.IsFalse(early.TryClaim(), "手放した後は使えない")
        Assert.IsFalse(locks.IsWriting("a.zip"))
        Assert.AreEqual(0, locks.Count)

        Dim claimed As New ZipLockHandoff(locks.EnterReadAsync("a.zip", CancellationToken.None).Result)
        Assert.IsTrue(claimed.TryClaim())
        claimed.Abandon()
        Dim writer As Task(Of IDisposable) = locks.EnterWriteAsync("a.zip", CancellationToken.None)
        Assert.IsFalse(writer.Wait(200), "作業が使っている間は、書き直しを待たせる")
        claimed.Release()
        Assert.IsTrue(writer.Wait(TimeSpan.FromSeconds(10)))
        writer.Result.Dispose()
        Assert.AreEqual(0, locks.Count)
    End Sub

    ''' <summary>プレビューで取り出す上限: 16 MB と種類ごとの上限の小さいほう（Markdown・テキストは表示の上限）。わけの文。</summary>
    <TestMethod>
    Public Sub LimitsPreviewExtraction()
        Const mb As Long = 1024L * 1024
        Assert.AreEqual(mb, ArchivePreview.LimitFor(PreviewKind.Markdown, mb))
        Assert.AreEqual(16 * mb, ArchivePreview.LimitFor(PreviewKind.Text, 64 * mb))
        Assert.AreEqual(16 * mb, ArchivePreview.LimitFor(PreviewKind.Image, mb))
        Assert.AreEqual(16 * mb, ArchivePreview.LimitFor(PreviewKind.Pdf, mb))
        StringAssert.Contains(ArchivePreview.TooLargeNote(20 * mb, 16 * mb), "16 MB")
        Assert.AreEqual("パスワード付きの項目なので、中を表示できません。", ArchivePreview.RefusedNote(ZipExtractProblem.Encrypted))
        Assert.AreEqual("この圧縮方式には対応していません。", ArchivePreview.RefusedNote(ZipExtractProblem.UnsupportedMethod))
        Assert.IsNull(ArchivePreview.RefusedNote(ZipExtractProblem.None))
    End Sub

    ''' <summary>zip の中の項目のプレビューの対象: 種類は拡張子で決め、パスは zip の中のパスの形。zip の根は受け付けない。</summary>
    <TestMethod>
    Public Sub MakesPreviewTargetsForArchiveItems()
        Dim markdown As String() = {".md"}
        Dim location As ArchivePath = ArchivePath.Create("C:\work\a.zip", "docs/a.md")
        Dim target As PreviewTarget = PreviewTarget.ForArchiveItem(location, False, 10, DateTime.MinValue, markdown)
        Assert.AreEqual(PreviewKind.Markdown, target.Kind)
        Assert.AreEqual("C:\work\a.zip\docs\a.md", target.Path)
        Assert.AreSame(location, target.Archive)
        Assert.IsFalse(target.IsCloudOnly)
        Assert.AreEqual(PreviewKind.Folder, PreviewTarget.ForArchiveItem(ArchivePath.Create("C:\work\a.zip", "docs"), True, 0, DateTime.MinValue, markdown).Kind)
        Assert.IsTrue(PreviewTarget.ForArchiveItem(ArchivePath.Create("C:\work\a.zip", "x.lnk"), False, 1, DateTime.MinValue, markdown).IsShortcut)
        Assert.IsNull(PreviewTarget.ForItem("C:\work\b.md", False, 1, DateTime.MinValue, markdown).Archive)
        Assert.ThrowsExactly(Of ArgumentException)(Function() PreviewTarget.ForArchiveItem(ArchivePath.Create("C:\work\a.zip", ""), True, 0, DateTime.MinValue, markdown))
    End Sub

    ''' <summary>「インターネットから来た」印: zip にあれば取り出したファイルに写し、なければ何もしない（Platform。NTFS の一時フォルダで）。</summary>
    <TestMethod>
    Public Sub CopiesZoneIdentifierMark()
        Dim zip As String = WriteZip("m.zip", "a.md", "# a")
        Dim plain As String = WriteZip("p.zip", "a.md", "# a")
        Dim mark As Byte() = Encoding.ASCII.GetBytes("[ZoneTransfer]" & vbCrLf & "ZoneId=3" & vbCrLf)
        MarkdownExplorer.Platform.ZoneIdentifier.WriteMark(zip, mark)
        Dim marked As String = Path.Combine(_folder, "marked.md")
        Dim unmarked As String = Path.Combine(_folder, "unmarked.md")
        File.WriteAllText(marked, "x")
        File.WriteAllText(unmarked, "x")
        MarkdownExplorer.Platform.ZoneIdentifier.CopyMark(zip, marked)
        MarkdownExplorer.Platform.ZoneIdentifier.CopyMark(plain, unmarked)
        CollectionAssert.AreEqual(mark, MarkdownExplorer.Platform.ZoneIdentifier.ReadMark(marked))
        Assert.IsNull(MarkdownExplorer.Platform.ZoneIdentifier.ReadMark(unmarked))
        Assert.AreEqual("x", File.ReadAllText(marked), "本体の中身は変えない")
    End Sub

End Class
