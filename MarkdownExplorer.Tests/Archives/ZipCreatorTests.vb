Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の作成（「ZIP ファイルに圧縮する」。02 §5.6。04 §15。M4-105）。</summary>
<TestClass>
Public Class ZipCreatorTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Not Directory.Exists(_folder) Then Return
        For Each file As String In Directory.GetFiles(_folder, "*", SearchOption.AllDirectories)
            IO.File.SetAttributes(file, FileAttributes.Normal)
        Next
        Directory.Delete(_folder, True)
    End Sub

    Private Function WriteFile(relativePath As String, content As String, Optional lastWriteTimeUtc As DateTime? = Nothing) As String
        Dim path As String = IO.Path.Combine(_folder, relativePath)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
        IO.File.WriteAllText(path, content, New UTF8Encoding(False))
        If lastWriteTimeUtc.HasValue Then IO.File.SetLastWriteTimeUtc(path, lastWriteTimeUtc.Value)
        Return path
    End Function

    Private Shared Function PlanOf(ParamArray sources As String()) As ZipCreationPlan
        Return ZipCreator.Plan(sources, New FileAttributesReader(), New Win32DirectoryEnumerator(), Nothing, CancellationToken.None)
    End Function

    Private Function CreateZip(fileName As String, ParamArray sources As String()) As String
        Return New ZipCreator(NullLog.Instance).Create(PlanOf(sources), _folder, fileName, Nothing, CancellationToken.None)
    End Function

    ''' <summary>zip の項目の名前と中身（フォルダは Nothing）。</summary>
    Private Shared Function ReadEntries(zip As String) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Using archive As ZipArchive = ZipFile.OpenRead(zip)
            For Each entry As ZipArchiveEntry In archive.Entries
                If entry.FullName.EndsWith("/", StringComparison.Ordinal) Then
                    result.Add(entry.FullName, Nothing)
                Else
                    Using reader As New StreamReader(entry.Open(), Encoding.UTF8)
                        result.Add(entry.FullName, reader.ReadToEnd())
                    End Using
                End If
            Next
        End Using
        Return result
    End Function

    ''' <summary>フォルダに残ったもの（zip と一時ファイル）の名前。</summary>
    Private Function LeftoverNames() As String()
        Return Directory.GetFiles(_folder).Select(Function(path) IO.Path.GetFileName(path)).
            Where(Function(name) name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) OrElse name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).ToArray()
    End Function

    ''' <summary>zip の名前は、ファイルなら最後の拡張子を除き、フォルダならそのまま（名前の編集の初めの選択と同じ）。</summary>
    <TestMethod>
    Public Sub NamesZipLikeRenameSelection()
        Assert.AreEqual("a.zip", ZipCreator.ZipNameFor("a.txt", False))
        Assert.AreEqual("a.tar.zip", ZipCreator.ZipNameFor("a.tar.gz", False))
        Assert.AreEqual("docs.zip", ZipCreator.ZipNameFor("docs", True))
        Assert.AreEqual("my.folder.zip", ZipCreator.ZipNameFor("my.folder", True))
        Assert.AreEqual(".gitignore.zip", ZipCreator.ZipNameFor(".gitignore", False))
        Assert.AreEqual("README.zip", ZipCreator.ZipNameFor("README", False))
    End Sub

    ''' <summary>ファイル 1 つを圧縮する（中身・更新日時・UTF-8 の印のない ASCII の名前）。</summary>
    <TestMethod>
    Public Sub CompressesSingleFile()
        Dim written As New DateTime(2026, 12, 10, 3, 15, 20, DateTimeKind.Utc)
        Dim source As String = WriteFile("a.txt", "hello", written)
        Dim zip As String = CreateZip("a.zip", source)
        Assert.AreEqual(IO.Path.Combine(_folder, "a.zip"), zip)
        Dim entries As Dictionary(Of String, String) = ReadEntries(zip)
        CollectionAssert.AreEqual({"a.txt"}, entries.Keys.ToArray())
        Assert.AreEqual("hello", entries("a.txt"))
        Using archive As ZipArchive = ZipFile.OpenRead(zip)
            Assert.AreEqual(written.ToLocalTime(), archive.Entries(0).LastWriteTime.DateTime)
        End Using
        Using stream As FileStream = IO.File.OpenRead(zip)
            Dim entry As ZipEntryInfo = ZipCatalog.Read(stream, Encoding.GetEncoding(932)).Entries(0)
            Assert.AreEqual(ZipEntryInfo.MethodDeflate, entry.Method)
        End Using
        CollectionAssert.AreEquivalent({"a.zip"}, LeftoverNames())
    End Sub

    ''' <summary>フォルダは配下をすべて入れる（空のフォルダ・隠し・日本語の名前も。日本語の名前には UTF-8 の印）。</summary>
    <TestMethod>
    Public Sub CompressesFolderWithEverythingInside()
        WriteFile("docs\日本語のメモ.md", "# メモ")
        Dim hidden As String = WriteFile("docs\.secret", "s")
        IO.File.SetAttributes(hidden, FileAttributes.Hidden)
        Directory.CreateDirectory(IO.Path.Combine(_folder, "docs\sub\empty"))
        WriteFile("docs\sub\b.txt", "b")
        Dim zip As String = CreateZip("docs.zip", IO.Path.Combine(_folder, "docs"))
        Dim entries As Dictionary(Of String, String) = ReadEntries(zip)
        CollectionAssert.AreEquivalent({"docs/", "docs/日本語のメモ.md", "docs/.secret", "docs/sub/", "docs/sub/empty/", "docs/sub/b.txt"}, entries.Keys.ToArray())
        Assert.AreEqual("# メモ", entries("docs/日本語のメモ.md"))
        Using stream As FileStream = IO.File.OpenRead(zip)
            Dim catalog As ZipCatalog = ZipCatalog.Read(stream, Encoding.GetEncoding(932))
            Dim japanese As ZipEntryInfo = catalog.Entries.Single(Function(entry) entry.Name = "docs/日本語のメモ.md")
            Assert.AreNotEqual(0, japanese.Flags And ZipEntryInfo.FlagUtf8)
            ' フォルダは配下より先
            Dim names As List(Of String) = catalog.Entries.Select(Function(entry) entry.Name).ToList()
            Assert.IsTrue(names.IndexOf("docs/sub/") < names.IndexOf("docs/sub/b.txt"))
        End Using
    End Sub

    ''' <summary>複数の項目は zip の根に並べる。同じ名前の項目（隠しも）があれば「 (2)」…を付ける。</summary>
    <TestMethod>
    Public Sub CompressesSeveralItemsAndAvoidsExistingNames()
        Dim first As String = WriteFile("a.txt", "1")
        WriteFile("b\c.txt", "2")
        Dim taken As String = WriteFile("a.zip", "")
        Dim hiddenTaken As String = WriteFile("a (2).zip", "")
        IO.File.SetAttributes(hiddenTaken, FileAttributes.Hidden)
        Dim zip As String = CreateZip("a.zip", first, IO.Path.Combine(_folder, "b"))
        Assert.AreEqual(IO.Path.Combine(_folder, "a (3).zip"), zip)
        CollectionAssert.AreEquivalent({"a.txt", "b/", "b/c.txt"}, ReadEntries(zip).Keys.ToArray())
        Assert.AreEqual(0L, New FileInfo(taken).Length)
    End Sub

    ''' <summary>ジャンクション・シンボリックリンクのフォルダの中には降りない（空のフォルダとして入れる）。クラウドのみのファイルを数える。</summary>
    <TestMethod>
    Public Sub PlansWithoutFollowingReparsePointsAndCountsCloudOnly()
        Dim fake As New FakeDirectoryEnumerator()
        fake.AddFolder("C:\w\docs")
        fake.AddFile("C:\w\docs\a.md", 10)
        fake.AddFile("C:\w\docs\cloud.md", 20, FileAttributes.Archive Or CType(&H400000, FileAttributes))
        fake.AddFolder("C:\w\docs\link", FileAttributes.ReparsePoint)
        fake.AddFile("C:\w\docs\link\inside.md", 30)
        fake.AddFolder("C:\w\docs\sub")
        fake.AddFile("C:\w\docs\sub\offline.txt", 40, FileAttributes.Archive Or FileAttributes.Offline)
        fake.AddFile("C:\w\top.txt", 5)
        Dim plan As ZipCreationPlan = ZipCreator.Plan({"C:\w\docs", "C:\w\top.txt"}, fake, fake, Nothing, CancellationToken.None)
        CollectionAssert.AreEquivalent({"docs/", "docs/a.md", "docs/cloud.md", "docs/link/", "docs/sub/", "docs/sub/offline.txt", "top.txt"},
                                       plan.Items.Select(Function(item) item.EntryName).ToArray())
        Assert.AreEqual(4, plan.FileCount)
        Assert.AreEqual(75L, plan.TotalBytes)
        Assert.AreEqual(2, plan.CloudOnlyCount)
    End Sub

    ''' <summary>取り消したら、zip も一時ファイルも残らない。</summary>
    <TestMethod>
    Public Sub CancelLeavesNothing()
        Dim source As String = WriteFile("big.txt", New String("x"c, 300000))
        Dim plan As ZipCreationPlan = PlanOf(source)
        Using cancellation As New CancellationTokenSource()
            Dim progress As New ImmediateProgress(Sub(value) cancellation.Cancel())
            Assert.ThrowsExactly(Of OperationCanceledException)(
                Sub() Call New ZipCreator(NullLog.Instance).Create(plan, _folder, "big.zip", progress, cancellation.Token))
        End Using
        Assert.AreEqual(0, LeftoverNames().Length)
    End Sub

    ''' <summary>読めないファイルがあれば失敗し（どのファイルかを持つ）、zip も一時ファイルも残らない。</summary>
    <TestMethod>
    Public Sub UnreadableFileFailsAndCleansUp()
        WriteFile("docs\a.txt", "a")
        Dim locked As String = WriteFile("docs\locked.txt", "b")
        Dim plan As ZipCreationPlan = PlanOf(IO.Path.Combine(_folder, "docs"))
        Using lockHandle As New FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
            Dim failure As ZipSourceException = Assert.ThrowsExactly(Of ZipSourceException)(
                Sub() Call New ZipCreator(NullLog.Instance).Create(plan, _folder, "docs.zip", Nothing, CancellationToken.None))
            Assert.AreEqual(locked, failure.SourcePath)
        End Using
        Assert.AreEqual(0, LeftoverNames().Length)
    End Sub

    ''' <summary>作った zip に隠し属性がない（置き換えでも、置き換えられずに移したときも）。古い一時ファイルを消す。</summary>
    <TestMethod>
    Public Sub CreatedZipIsNotHiddenEvenWithoutReplace()
        Dim source As String = WriteFile("a.txt", "hello")
        Dim stale As String = WriteFile(".a.zip.0123abcd.tmp", "old")
        IO.File.SetAttributes(stale, FileAttributes.Hidden)
        Dim notTemporary As String = WriteFile(".a.zip.notours.tmp", "keep")
        IO.File.SetAttributes(notTemporary, FileAttributes.Hidden)
        Dim zip As String = CreateZip("a.zip", source)
        Assert.AreEqual(0, IO.File.GetAttributes(zip) And FileAttributes.Hidden)
        Assert.IsFalse(IO.File.Exists(stale))
        Assert.IsTrue(IO.File.Exists(notTemporary))

        ' 置き換えに対応しない場所（偽物の置き換えが失敗する）では、押さえた空のファイルを消してから移す
        Dim replaceCalls As Integer = 0
        Dim creator As New ZipCreator(NullLog.Instance, Sub(temporary, target)
                                                             replaceCalls += 1
                                                             Throw New IOException("置き換えに対応していません。")
                                                         End Sub)
        Dim moved As String = creator.Create(PlanOf(source), _folder, "b.zip", Nothing, CancellationToken.None)
        Assert.AreEqual(1, replaceCalls)
        Assert.AreEqual(IO.Path.Combine(_folder, "b.zip"), moved)
        Assert.AreEqual(0, IO.File.GetAttributes(moved) And FileAttributes.Hidden)
        Assert.AreEqual("hello", ReadEntries(moved)("a.txt"))
        CollectionAssert.AreEquivalent({"a.zip", "b.zip", ".a.zip.notours.tmp"}, LeftoverNames())
    End Sub

    ''' <summary>zip の先頭の印（PK 03 04）で始まる、書きかけの zip に見えるファイル。</summary>
    Private Function WriteZipLike(relativePath As String) As String
        Dim path As String = WriteFile(relativePath, "")
        IO.File.WriteAllBytes(path, New Byte() {&H50, &H4B, 3, 4, 0, 0, 0})
        Return path
    End Function

    ''' <summary>
    ''' 圧縮の途中でアプリが落ちて残った、ほかの zip の名前の置き去り（隠しの一時ファイルと、名前を押さえた空のファイル）は、次に別の zip を作るときに片付ける。
    ''' 新しいもの（書いている途中かもしれない）・隠しでないもの・開かれているもの・空でない zip は残す（B-ZP-11）。
    ''' </summary>
    <TestMethod>
    Public Sub CleansAbandonedFilesOfOtherZips()
        Dim source As String = WriteFile("a.txt", "hello")
        Dim old As DateTime = DateTime.UtcNow - ZipCreator.AbandonedAge - TimeSpan.FromMinutes(1)
        Dim crashedTemp As String = WriteZipLike(".crashed.zip.0123abcd.tmp")
        Dim crashedPlaceholder As String = WriteFile("crashed.zip", "")
        Dim freshTemp As String = WriteZipLike(".fresh.zip.0123abce.tmp")
        Dim freshPlaceholder As String = WriteFile("fresh.zip", "")
        Dim visibleTemp As String = WriteFile(".visible.zip.0123abcf.tmp", "keep")
        Dim busyTemp As String = WriteZipLike(".busy.zip.0123abd0.tmp")
        Dim busyPlaceholder As String = WriteFile("busy.zip", "")
        Dim realZip As String = WriteFile("real.zip", "not empty")
        Dim realTemp As String = WriteZipLike(".real.zip.0123abd1.tmp")
        For Each path As String In {crashedTemp, crashedPlaceholder, busyTemp, busyPlaceholder, realTemp, visibleTemp}
            IO.File.SetLastWriteTimeUtc(path, old)
        Next
        For Each path As String In {crashedTemp, freshTemp, busyTemp, realTemp}
            IO.File.SetAttributes(path, FileAttributes.Hidden)
        Next
        Using held As New FileStream(busyTemp, FileMode.Open, FileAccess.Read, FileShare.None)
            Dim zip As String = CreateZip("new.zip", source)
            Assert.IsTrue(IO.File.Exists(zip))
        End Using
        Assert.IsFalse(IO.File.Exists(crashedTemp), "置き去りの一時ファイルは消す")
        Assert.IsFalse(IO.File.Exists(crashedPlaceholder), "名前を押さえたまま空のファイルも消す")
        Assert.IsTrue(IO.File.Exists(freshTemp), "新しい一時ファイルは書いている途中かもしれない")
        Assert.IsTrue(IO.File.Exists(freshPlaceholder))
        Assert.IsTrue(IO.File.Exists(visibleTemp), "隠しでないものは触らない")
        Assert.IsTrue(IO.File.Exists(busyTemp), "開かれているものは消せない")
        Assert.IsTrue(IO.File.Exists(busyPlaceholder), "一時ファイルを消せなかったなら、空のファイルも残す")
        Assert.IsFalse(IO.File.Exists(realTemp))
        Assert.IsTrue(IO.File.Exists(realZip), "空でない zip は消さない")
    End Sub

    ''' <summary>置き去りの片付けは、このアプリが作ったものだけを消す: 中身が zip でない隠しの一時ファイル（ほかのアプリのもの）と、.zip で終わらない名前の空のファイルは残す。</summary>
    <TestMethod>
    Public Sub AbandonedCleanupOnlyTouchesFilesLookingLikeOurZips()
        Dim source As String = WriteFile("a.txt", "hello")
        Dim old As DateTime = DateTime.UtcNow - ZipCreator.AbandonedAge - TimeSpan.FromMinutes(1)
        ' (a) 中身が zip でない隠しの一時ファイルと、同じ名前の空のファイル
        Dim foreignTemp As String = WriteFile(".notes.0123abcd.tmp", "not a zip")
        Dim notes As String = WriteFile("notes", "")
        ' (b) 消える組
        Dim ours As String = WriteZipLike(".a.zip.0123abcd.tmp")
        Dim oursPlaceholder As String = WriteFile("a.zip", "")
        ' (c) 一時ファイルは zip だが、名前を押さえたファイルが空でない
        Dim ours2 As String = WriteZipLike(".c.zip.0123abce.tmp")
        Dim realC As String = WriteFile("c.zip", "content")
        ' (d) 5 分以内
        Dim fresh As String = WriteZipLike(".d.zip.0123abcf.tmp")
        Dim freshPlaceholder As String = WriteFile("d.zip", "")
        ' 40 文字に切り詰める長さの名前は、一時ファイルは消すが空のファイルは消さない（.zip で終わらない）
        Dim longStem As String = New String("x"c, 40)
        Dim truncatedTemp As String = WriteZipLike("." & longStem & ".0123abd0.tmp")
        Dim truncatedPlaceholder As String = WriteFile(longStem, "")
        For Each path As String In {foreignTemp, notes, ours, oursPlaceholder, ours2, realC, truncatedTemp, truncatedPlaceholder}
            IO.File.SetLastWriteTimeUtc(path, old)
        Next
        For Each path As String In {foreignTemp, ours, ours2, fresh, truncatedTemp}
            IO.File.SetAttributes(path, FileAttributes.Hidden)
        Next
        CreateZip("new.zip", source)
        Assert.IsTrue(IO.File.Exists(foreignTemp), "(a) 中身が zip でないものは消さない")
        Assert.IsTrue(IO.File.Exists(notes), "(a) 空のファイルは消さない")
        Assert.IsFalse(IO.File.Exists(ours), "(b)")
        Assert.IsFalse(IO.File.Exists(oursPlaceholder), "(b)")
        Assert.IsFalse(IO.File.Exists(ours2))
        Assert.IsTrue(IO.File.Exists(realC), "(c) 空でない zip は残す")
        Assert.IsTrue(IO.File.Exists(fresh), "(d)")
        Assert.IsTrue(IO.File.Exists(freshPlaceholder), "(d)")
        Assert.IsFalse(IO.File.Exists(truncatedTemp))
        Assert.IsTrue(IO.File.Exists(truncatedPlaceholder), ".zip で終わらない名前の空のファイルは消さない")
    End Sub

    ''' <summary>一時ファイルの名前の形（ワイルドカードの短い名前の一致を除く）と、DOS の日時の範囲。</summary>
    <TestMethod>
    Public Sub ChecksTemporaryNamesAndDosRange()
        Dim name As String = ZipCreator.TemporaryName("a.zip")
        Assert.IsTrue(ZipCreator.IsTemporaryName(name, ".a.zip."))
        Assert.IsFalse(ZipCreator.IsTemporaryName(".a.zip.0123abcd.tmpx", ".a.zip."))
        Assert.IsFalse(ZipCreator.IsTemporaryName(".a.zip.0123abcg.tmp", ".a.zip."))
        Assert.IsTrue(ZipCreator.TemporaryName(New String("あ"c, 60) & ".zip").StartsWith("." & New String("あ"c, 40) & ".", StringComparison.Ordinal))
        Assert.AreEqual(New DateTime(1980, 1, 1), ZipCreator.ToDosRange(New DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)))
        Assert.AreEqual(New DateTime(1980, 1, 1), ZipCreator.ToDosRange(DateTime.MinValue))
        Assert.AreEqual(New DateTime(2107, 12, 31, 23, 59, 58), ZipCreator.ToDosRange(New DateTime(2200, 1, 1, 0, 0, 0, DateTimeKind.Utc)))
    End Sub

    ''' <summary>呼んだスレッドですぐ受ける進み具合（Progress(Of T) は UI の文脈に送るので、テストでは使わない）。</summary>
    Private NotInheritable Class ImmediateProgress
        Implements IProgress(Of ZipProgress)

        Private ReadOnly _handler As Action(Of ZipProgress)

        Public Sub New(handler As Action(Of ZipProgress))
            _handler = handler
        End Sub

        Public Sub Report(value As ZipProgress) Implements IProgress(Of ZipProgress).Report
            _handler(value)
        End Sub

    End Class

End Class
