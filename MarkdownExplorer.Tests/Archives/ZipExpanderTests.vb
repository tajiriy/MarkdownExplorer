Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>すべて展開・zip の中の項目のコピーの取り出し（<see cref="ZipExpander"/>。02 §5.6。04 §15。M4-109）。一時フォルダの中だけで確かめる。</summary>
<TestClass>
Public Class ZipExpanderTests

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
            IO.File.SetAttributes(item, FileAttributes.Normal)
        Next
        Directory.Delete(extended, True)
    End Sub

    Private Function WriteZipBytes(name As String, bytes As Byte()) As String
        Dim zipPath As String = Path.Combine(_folder, name)
        IO.File.WriteAllBytes(zipPath, bytes)
        Return zipPath
    End Function

    ''' <summary>.NET の ZipArchive（Deflate）で、names の項目（末尾が / ならフォルダ）を書いた zip を作る。ファイルの中身は名前。</summary>
    Private Function WriteZip(fileName As String, ParamArray names As String()) As String
        Dim zipPath As String = Path.Combine(_folder, fileName)
        Using archive As ZipArchive = ZipFile.Open(zipPath, ZipArchiveMode.Create)
            For Each name As String In names
                Dim entry As ZipArchiveEntry = archive.CreateEntry(name, CompressionLevel.Optimal)
                entry.LastWriteTime = New DateTimeOffset(New DateTime(2024, 5, 6, 7, 8, 10))
                If name.EndsWith("/", StringComparison.Ordinal) Then Continue For
                Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                    writer.Write("content of " & name)
                End Using
            Next
        End Using
        Return zipPath
    End Function

    Private Shared Function CatalogOf(zipPath As String) As ZipCatalog
        Return ZipCatalog.Read(zipPath, Encoding.UTF8)
    End Function

    ''' <summary>展開するフォルダの名前: zip の名前から .zip を除き、末尾のピリオド・空白を除く。使えない名前になるときは決まった名前。</summary>
    <TestMethod>
    Public Sub NamesFolderAfterZip()
        Assert.AreEqual("a", ZipExpander.FolderNameFor("a.zip"))
        Assert.AreEqual("Report", ZipExpander.FolderNameFor("Report.ZIP"))
        Assert.AreEqual("my.docs", ZipExpander.FolderNameFor("my.docs.zip"))
        Assert.AreEqual("x", ZipExpander.FolderNameFor("x .zip"))
        Assert.AreEqual("資料 (2)", ZipExpander.FolderNameFor("資料 (2).zip"))
        Assert.AreEqual(ZipExpander.FallbackFolderName, ZipExpander.FolderNameFor(".zip"))
        Assert.AreEqual(ZipExpander.FallbackFolderName, ZipExpander.FolderNameFor("CON.zip"))
    End Sub

    ''' <summary>同じ名前の項目（フォルダ・ファイル）があれば「 (2)」「 (3)」…を付けて作る（拡張子のように見える部分の後ろに付ける）。</summary>
    <TestMethod>
    Public Sub CreatesFolderAvoidingExistingNames()
        Assert.AreEqual(Path.Combine(_folder, "a"), New ZipExpander(NullLog.Instance).CreateFolder(_folder, "a"))
        Assert.IsTrue(Directory.Exists(Path.Combine(_folder, "a")))
        IO.File.WriteAllText(Path.Combine(_folder, "a (2)"), "file")
        Assert.AreEqual(Path.Combine(_folder, "a (3)"), New ZipExpander(NullLog.Instance).CreateFolder(_folder, "a"))
        Directory.CreateDirectory(Path.Combine(_folder, "my.docs"))
        Assert.AreEqual(Path.Combine(_folder, "my.docs (2)"), New ZipExpander(NullLog.Instance).CreateFolder(_folder, "my.docs"))
        ' 仮のフォルダ（乱数の名前）は残らない
        CollectionAssert.AreEquivalent({"a", "a (2)", "a (3)", "my.docs", "my.docs (2)"}, Directory.GetFileSystemEntries(_folder).Select(Function(entry) Path.GetFileName(entry)).ToArray())
    End Sub

    ''' <summary>すべて展開: ファイル・中のフォルダ・空のフォルダを取り出し、更新日時を zip の中のものにし、取り出したファイルごとに口を呼び、最後に全量を知らせる。</summary>
    <TestMethod>
    Public Sub ExpandsEverything()
        Dim zipPath As String = WriteZip("a.zip", "README.md", "docs/guide.md", "docs/sub/deep.txt", "empty/")
        Dim plan As ZipExpansionPlan = ZipExpander.PlanAll(CatalogOf(zipPath))
        Assert.AreEqual(3, plan.Files.Count)
        Assert.AreEqual(0, plan.SkippedTotal)
        Assert.IsNull(ZipExpander.SkipNotice(plan))
        CollectionAssert.AreEqual({"docs", "empty", "docs\sub"}, plan.Folders.ToArray())
        Dim destination As String = New ZipExpander(NullLog.Instance).CreateFolder(_folder, ZipExpander.FolderNameFor("a.zip"))
        Dim marked As New List(Of String)()
        Dim reports As New List(Of ZipProgress)()
        Dim progress As New SynchronousProgress(Sub(value) reports.Add(value))
        Call New ZipExpander(NullLog.Instance).Expand(zipPath, plan, destination, progress, CancellationToken.None, Sub(path) marked.Add(path))

        Assert.AreEqual("content of README.md", IO.File.ReadAllText(Path.Combine(destination, "README.md")))
        Assert.AreEqual("content of docs/guide.md", IO.File.ReadAllText(Path.Combine(destination, "docs\guide.md")))
        Assert.AreEqual("content of docs/sub/deep.txt", IO.File.ReadAllText(Path.Combine(destination, "docs\sub\deep.txt")))
        Assert.IsTrue(Directory.Exists(Path.Combine(destination, "empty")))
        Assert.AreEqual(New DateTime(2024, 5, 6, 7, 8, 10), IO.File.GetLastWriteTime(Path.Combine(destination, "docs\guide.md")))
        Assert.AreEqual(3, marked.Count)
        Assert.IsTrue(marked.Contains(ZipExtractor.PartialPathOf(Path.Combine(destination, "docs\sub\deep.txt"))), "印は、名前を替える前の書きかけに付ける")
        Assert.AreEqual(plan.TotalBytes, reports.Last().DoneBytes)
        Assert.AreEqual(plan.TotalBytes, reports.Last().TotalBytes)
        Assert.AreEqual(0, Directory.GetFiles(destination, "*.partial", SearchOption.AllDirectories).Length)
    End Sub

    ''' <summary>
    ''' 取り出さない項目（外へ出るパス・使えない名前・パスワード付き・対応していない方式・大文字小文字だけ違う 2 つ目・フォルダと同じ名前のファイル）を
    ''' 数えて飛ばし、ほかは取り出す。展開先の外には書かない。
    ''' </summary>
    <TestMethod>
    Public Sub SkipsUnsafeAndOverlappingEntries()
        Dim zipPath As String = WriteZipBytes("mixed.zip", New RawZip().
            Add("ok.txt", "ok").
            Add("../evil.txt", "evil").
            Add("CON", "reserved").
            Add("secret.txt", "secret", flags:=ZipEntryInfo.FlagEncrypted).
            Add("lzma.bin", "lzma", method:=14).
            Add("Dup.txt", "first").
            Add("dup.txt", "second").
            Add("x", "file named like a folder").
            Add("x/y.txt", "inside").Build())
        Dim plan As ZipExpansionPlan = ZipExpander.PlanAll(CatalogOf(zipPath))
        Assert.AreEqual(1, plan.SkippedCount(ZipSkipReason.OutsidePath))
        Assert.AreEqual(1, plan.SkippedCount(ZipSkipReason.InvalidName))
        Assert.AreEqual(1, plan.SkippedCount(ZipSkipReason.Encrypted))
        Assert.AreEqual(1, plan.SkippedCount(ZipSkipReason.UnsupportedMethod))
        Assert.AreEqual(2, plan.SkippedCount(ZipSkipReason.Overlapping))
        Assert.AreEqual(6, plan.SkippedTotal)
        Assert.AreEqual("6 個の項目は取り出せませんでした（zip の外を指すパス 1・Windows で使えない名前 1・Windows のパスとして重なる項目 2・パスワード付き 1・" &
                        "対応していない圧縮方式 1）", ZipExpander.SkipNotice(plan))
        CollectionAssert.AreEqual({"ok.txt", "Dup.txt", "x\y.txt"}, plan.Files.Select(Function(file) file.RelativePath).ToArray())

        Dim destination As String = New ZipExpander(NullLog.Instance).CreateFolder(_folder, "mixed")
        Call New ZipExpander(NullLog.Instance).Expand(zipPath, plan, destination, Nothing, CancellationToken.None)
        Assert.AreEqual("first", IO.File.ReadAllText(Path.Combine(destination, "Dup.txt")))
        Assert.AreEqual("inside", IO.File.ReadAllText(Path.Combine(destination, "x\y.txt")))
        Assert.IsFalse(IO.File.Exists(Path.Combine(_folder, "evil.txt")))
        Assert.AreEqual(3, Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Length)
    End Sub

    ''' <summary>
    ''' コピー: 中のフォルダの直下の、選んだ名前の項目（フォルダは配下も）だけを、そのフォルダからの相対パスで取り出す。選んだもののうち取り出すものは、渡した順。
    ''' 中に取り出すものがない選んだフォルダも作る。
    ''' </summary>
    <TestMethod>
    Public Sub PlansSelectedItems()
        Dim zipPath As String = WriteZipBytes("items.zip", New RawZip().
            Add("README.md", "readme").
            Add("docs/a.md", "a").
            Add("docs/sub/b.md", "b").
            Add("docs/locked/secret.md", "secret", flags:=ZipEntryInfo.FlagEncrypted).
            Add("docs/../../escape.md", "escape").
            Add("other/c.md", "c").Build())
        Dim catalog As ZipCatalog = CatalogOf(zipPath)

        Dim root As ZipExpansionPlan = ZipExpander.PlanItems(catalog, "", {"docs", "README.md"})
        CollectionAssert.AreEqual({"docs", "README.md"}, root.TopLevel.ToArray())
        CollectionAssert.AreEqual({"README.md", "docs\a.md", "docs\sub\b.md"}, root.Files.Select(Function(file) file.RelativePath).ToArray())
        Assert.AreEqual(1, root.SkippedCount(ZipSkipReason.Encrypted))
        Assert.AreEqual(1, root.SkippedCount(ZipSkipReason.OutsidePath))
        Assert.IsFalse(root.Files.Any(Function(file) file.RelativePath.StartsWith("other", StringComparison.Ordinal)))

        Dim inner As ZipExpansionPlan = ZipExpander.PlanItems(catalog, "docs", {"sub", "locked", "missing"})
        CollectionAssert.AreEqual({"sub", "locked"}, inner.TopLevel.ToArray())
        CollectionAssert.AreEqual({"sub\b.md"}, inner.Files.Select(Function(file) file.RelativePath).ToArray())
        Dim destination As String = Path.Combine(_folder, "copy", "1234abcd")
        Call New ZipExpander(NullLog.Instance).Expand(zipPath, inner, destination, Nothing, CancellationToken.None)
        Assert.AreEqual("b", IO.File.ReadAllText(Path.Combine(destination, "sub\b.md")))
        Assert.IsTrue(Directory.Exists(Path.Combine(destination, "locked")))
        Assert.AreEqual(0, Directory.GetFiles(Path.Combine(destination, "locked")).Length)
    End Sub

    ''' <summary>
    ''' 検索結果からのコピー（M4-112）: 別々のフォルダの項目を、それぞれの名前で取り出す（フォルダは配下も、相対パスは項目の名前から）。名前が前の項目と同じ
    ''' 項目は重なる項目として除き、選んだフォルダの中の項目を一緒に選んだときは、外側のフォルダとして取り出す。根・同じパスの 2 つ目は無視する。
    ''' </summary>
    <TestMethod>
    Public Sub PlansPathsFromDifferentFolders()
        Dim zipPath As String = WriteZipBytes("paths.zip", New RawZip().
            Add("README.md", "readme").
            Add("docs/a.md", "a").
            Add("docs/sub/b.md", "b").
            Add("docs/sub/empty/").
            Add("docs/locked/secret.md", "secret", flags:=ZipEntryInfo.FlagEncrypted).
            Add("other/a.md", "other a").
            Add("other/c.md", "c").Build())
        Dim catalog As ZipCatalog = CatalogOf(zipPath)

        Dim plan As ZipExpansionPlan = ZipExpander.PlanPaths(catalog, {"docs/sub", "other/c.md", "README.md", "OTHER/A.MD", "docs/a.md", "", "docs/sub"})
        CollectionAssert.AreEqual({"sub", "c.md", "README.md", "A.MD"}, plan.TopLevel.ToArray(), "渡した順。後から来た docs/a.md は other/a.md と名前が重なる")
        CollectionAssert.AreEquivalent({"sub\b.md", "c.md", "README.md", "A.MD"}, plan.Files.Select(Function(file) file.RelativePath).ToArray())
        CollectionAssert.AreEqual({"sub", "sub\empty"}, plan.Folders.ToArray())
        Assert.AreEqual(1, plan.SkippedCount(ZipSkipReason.Overlapping))
        Assert.AreEqual(1, plan.SkippedTotal)

        Dim destination As String = Path.Combine(_folder, "copy", "5678efgh")
        Call New ZipExpander(NullLog.Instance).Expand(zipPath, plan, destination, Nothing, CancellationToken.None)
        Assert.AreEqual("b", IO.File.ReadAllText(Path.Combine(destination, "sub\b.md")))
        Assert.AreEqual("other a", IO.File.ReadAllText(Path.Combine(destination, "A.MD")))
        Assert.IsTrue(Directory.Exists(Path.Combine(destination, "sub\empty")))

        ' 中の項目を一緒に選んでも、外側のフォルダとして取り出す。取り出せない項目は数える
        Dim nested As ZipExpansionPlan = ZipExpander.PlanPaths(catalog, {"docs", "docs/sub/b.md"})
        CollectionAssert.AreEqual({"docs"}, nested.TopLevel.ToArray())
        CollectionAssert.AreEquivalent({"docs\a.md", "docs\sub\b.md"}, nested.Files.Select(Function(file) file.RelativePath).ToArray())
        Assert.AreEqual(1, nested.SkippedCount(ZipSkipReason.Encrypted))

        ' 中の項目の名前は押さえないので、ほかのフォルダの同じ名前の項目と重ならない（渡した順によらない）
        Dim innerFirst As ZipExpansionPlan = ZipExpander.PlanPaths(catalog, {"docs", "docs/a.md", "other/a.md"})
        CollectionAssert.AreEqual({"docs", "a.md"}, innerFirst.TopLevel.ToArray())
        Assert.AreEqual(0, innerFirst.SkippedCount(ZipSkipReason.Overlapping))
        Dim innerLast As ZipExpansionPlan = ZipExpander.PlanPaths(catalog, {"other/a.md", "docs/a.md", "docs"})
        CollectionAssert.AreEqual({"a.md", "docs"}, innerLast.TopLevel.ToArray())
        CollectionAssert.AreEquivalent({"a.md", "docs\a.md", "docs\sub\b.md"}, innerLast.Files.Select(Function(file) file.RelativePath).ToArray())
        Assert.AreEqual(0, innerLast.SkippedCount(ZipSkipReason.Overlapping))

        ' 同じフォルダの項目なら、PlanItems と同じ計画
        Dim same As ZipExpansionPlan = ZipExpander.PlanPaths(catalog, {"docs/sub", "docs/locked"})
        Dim items As ZipExpansionPlan = ZipExpander.PlanItems(catalog, "docs", {"sub", "locked"})
        CollectionAssert.AreEqual(items.TopLevel.ToArray(), same.TopLevel.ToArray())
        CollectionAssert.AreEqual(items.Folders.ToArray(), same.Folders.ToArray())
        CollectionAssert.AreEqual(items.Files.Select(Function(file) file.RelativePath).ToArray(), same.Files.Select(Function(file) file.RelativePath).ToArray())
        Assert.AreEqual(items.SkippedTotal, same.SkippedTotal)
    End Sub

    ''' <summary>取り消し・壊れた中身・口の失敗では、取り出す先のフォルダをまるごと消して、例外をそのまま投げる。</summary>
    <TestMethod>
    Public Sub RemovesDestinationOnCancelAndFailure()
        Dim zipPath As String = WriteZip("a.zip", "one.txt", "two/three.txt")
        Dim plan As ZipExpansionPlan = ZipExpander.PlanAll(CatalogOf(zipPath))
        Dim expander As New ZipExpander(NullLog.Instance)

        Dim canceled As String = New ZipExpander(NullLog.Instance).CreateFolder(_folder, "canceled")
        Using cancellation As New CancellationTokenSource()
            cancellation.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Sub() expander.Expand(zipPath, plan, canceled, Nothing, cancellation.Token))
        End Using
        Assert.IsFalse(Directory.Exists(canceled))

        Dim failed As String = New ZipExpander(NullLog.Instance).CreateFolder(_folder, "failed")
        Dim calls As Integer = 0
        Assert.ThrowsExactly(Of IOException)(
            Sub() expander.Expand(zipPath, plan, failed, Nothing, CancellationToken.None,
                                  Sub(path)
                                      calls += 1
                                      If calls = 2 Then Throw New IOException("印を書けない")
                                  End Sub))
        Assert.IsFalse(Directory.Exists(failed))

        ' 中身を壊した zip（目録の CRC と合わない）
        Dim broken As String = WriteZipBytes("broken.zip", New RawZip().Add("good.txt", "good").Add("bad.txt", "original").Build())
        Dim brokenPlan As ZipExpansionPlan = ZipExpander.PlanAll(CatalogOf(broken))
        Dim bytes As Byte() = IO.File.ReadAllBytes(broken)
        Dim at As Integer = IndexOf(bytes, Encoding.UTF8.GetBytes("original"))
        bytes(at) = AscW("O"c)
        IO.File.WriteAllBytes(broken, bytes)
        Dim corrupt As String = New ZipExpander(NullLog.Instance).CreateFolder(_folder, "corrupt")
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() expander.Expand(broken, brokenPlan, corrupt, Nothing, CancellationToken.None))
        Assert.IsFalse(Directory.Exists(corrupt))
    End Sub

    ''' <summary>空き容量の知らせ: 足りなければ大きさを添え、足りる・分からないときは出さない。</summary>
    <TestMethod>
    Public Sub TellsWhenSpaceIsShort()
        Assert.IsNull(ZipExpander.SpaceNotice(100, 100))
        Assert.IsNull(ZipExpander.SpaceNotice(100, Nothing))
        Assert.AreEqual("空き容量が足りません（展開後 1.17 MB・空き 512 KB）", ZipExpander.SpaceNotice(1230000, 512 * 1024))
    End Sub

    Private Shared Function IndexOf(haystack As Byte(), needle As Byte()) As Integer
        For start As Integer = 0 To haystack.Length - needle.Length
            Dim found As Boolean = True
            For offset As Integer = 0 To needle.Length - 1
                If haystack(start + offset) <> needle(offset) Then
                    found = False
                    Exit For
                End If
            Next
            If found Then Return start
        Next
        Return -1
    End Function

    ''' <summary>呼んだスレッドで、すぐに受ける IProgress（Progress(Of T) は同期コンテキストに送るので、テストでは使わない）。</summary>
    Private NotInheritable Class SynchronousProgress
        Implements IProgress(Of ZipProgress)

        Private ReadOnly _report As Action(Of ZipProgress)

        Public Sub New(report As Action(Of ZipProgress))
            _report = report
        End Sub

        Public Sub Report(value As ZipProgress) Implements IProgress(Of ZipProgress).Report
            _report(value)
        End Sub

    End Class

End Class
