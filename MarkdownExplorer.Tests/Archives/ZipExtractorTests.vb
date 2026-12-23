Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の項目の取り出し（<see cref="ZipExtractor"/>）と置き場（<see cref="ZipCache"/>）（02 §5.6。04 §15。M4-107）。一時フォルダの中だけで確かめる。</summary>
<TestClass>
Public Class ZipExtractorTests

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

    Private Function WriteZipBytes(name As String, bytes As Byte()) As String
        Dim path As String = IO.Path.Combine(_folder, name)
        IO.File.WriteAllBytes(path, bytes)
        Return path
    End Function

    Private Shared Function CatalogOf(zip As String) As ZipCatalog
        Return ZipCatalog.Read(zip, Encoding.UTF8)
    End Function

    Private Shared Function EntryOf(zip As String, name As String) As ZipEntryInfo
        Return CatalogOf(zip).Entries.First(Function(entry) entry.Name = name)
    End Function

    ''' <summary>.NET の ZipArchive（Deflate）で、項目 name に content を書いた zip を作る。</summary>
    Private Function WriteDeflatedZip(fileName As String, name As String, content As String, lastWriteTime As DateTime) As String
        Dim path As String = IO.Path.Combine(_folder, fileName)
        Using archive As ZipArchive = ZipFile.Open(path, ZipArchiveMode.Create)
            Dim entry As ZipArchiveEntry = archive.CreateEntry(name, CompressionLevel.Optimal)
            entry.LastWriteTime = New DateTimeOffset(lastWriteTime)
            Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                writer.Write(content)
            End Using
        End Using
        Return path
    End Function

    Private Shared Function Deflate(text As String) As Byte()
        Using buffer As New MemoryStream()
            Using deflater As New DeflateStream(buffer, CompressionLevel.Optimal, True)
                Dim bytes As Byte() = Encoding.UTF8.GetBytes(text)
                deflater.Write(bytes, 0, bytes.Length)
            End Using
            Return buffer.ToArray()
        End Using
    End Function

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

    Private Shared Sub AssertNothingLeft(target As String)
        Assert.IsFalse(IO.File.Exists(LongPath.ToExtended(target)), "取り出した先を残さない: " & target)
        Assert.IsFalse(IO.File.Exists(LongPath.ToExtended(ZipExtractor.PartialPathOf(target))), "書きかけを残さない: " & target)
    End Sub

    ''' <summary>
    ''' Deflate（.NET の ZipArchive）とそのまま（手で組む）の項目を取り出すと中身が一致し、更新日時は zip の中のものになる。書いた大きさを知らせる。
    ''' 長いパスにも書ける。読み取り専用の同じ名前のファイルは置き換える。書きかけは残らない。
    ''' </summary>
    <TestMethod>
    Public Sub ExtractsStoredAndDeflatedEntries()
        Dim big As String = String.Concat(Enumerable.Repeat("あいうえお abc ", 20000))
        Dim time As New DateTime(2024, 3, 4, 5, 6, 8, DateTimeKind.Local)
        Dim deflated As String = WriteDeflatedZip("deflate.zip", "docs/big.txt", big, time)
        Dim entry As ZipEntryInfo = EntryOf(deflated, "docs/big.txt")
        Assert.AreEqual(ZipEntryInfo.MethodDeflate, entry.Method)
        Assert.AreEqual(time, entry.LastWriteTime)
        Dim target As String = Path.Combine(_folder, New String("d"c, 120), New String("e"c, 120), "big.txt")
        Dim total As Long = 0
        ZipExtractor.Extract(deflated, entry, target, CancellationToken.None, Sub(count) total += count)
        Assert.AreEqual(big, IO.File.ReadAllText(LongPath.ToExtended(target), Encoding.UTF8))
        Assert.AreEqual(entry.UncompressedSize, total)
        Assert.AreEqual(time.ToUniversalTime(), IO.File.GetLastWriteTimeUtc(LongPath.ToExtended(target)))
        Assert.IsFalse(IO.File.Exists(LongPath.ToExtended(ZipExtractor.PartialPathOf(target))))

        Dim stored As String = WriteZipBytes("stored.zip", New RawZip().Add("a.md", "# 見出し").Build())
        Dim storedEntry As ZipEntryInfo = EntryOf(stored, "a.md")
        Assert.AreEqual(ZipEntryInfo.MethodStored, storedEntry.Method)
        Dim storedTarget As String = Path.Combine(_folder, "out", "a.md")
        Directory.CreateDirectory(Path.GetDirectoryName(storedTarget))
        IO.File.WriteAllText(storedTarget, "old")
        IO.File.SetAttributes(storedTarget, FileAttributes.ReadOnly)
        ZipExtractor.Extract(stored, storedEntry, storedTarget, CancellationToken.None)
        Assert.AreEqual("# 見出し", IO.File.ReadAllText(storedTarget, Encoding.UTF8))
        Assert.AreEqual(New DateTime(2025, 1, 10, 12, 0, 0, DateTimeKind.Local).ToUniversalTime(), IO.File.GetLastWriteTimeUtc(storedTarget))
    End Sub

    ''' <summary>CRC が合わない・目録の大きさより大きく展開される（zip 爆弾）・ローカルヘッダーの印がない中身は止め、取り出した先も書きかけも残さない。</summary>
    <TestMethod>
    Public Sub StopsOnCorruptContent()
        Dim bytes As Byte() = New RawZip().Add("a.txt", "hello world").Build()
        Dim index As Integer = IndexOf(bytes, Encoding.UTF8.GetBytes("hello world"))
        bytes(index) = CByte(AscW("j"c))
        Dim crc As String = WriteZipBytes("crc.zip", bytes)
        Dim target As String = Path.Combine(_folder, "out", "a.txt")
        Dim crcError As InvalidDataException = Assert.ThrowsExactly(Of InvalidDataException)(Sub() ZipExtractor.Extract(crc, EntryOf(crc, "a.txt"), target, CancellationToken.None))
        StringAssert.Contains(crcError.Message, "CRC")
        AssertNothingLeft(target)

        ' 宣言の大きさ（圧縮後の大きさと同じにする）より、ずっと大きく展開される Deflate の中身
        Dim compressed As Byte() = Deflate(New String("a"c, 200000))
        Dim bomb As String = WriteZipBytes("bomb.zip", New RawZip().AddRaw(Encoding.UTF8.GetBytes("bomb.txt"), compressed, ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodDeflate).Build())
        Dim bombEntry As ZipEntryInfo = EntryOf(bomb, "bomb.txt")
        Assert.AreEqual(CLng(compressed.Length), bombEntry.UncompressedSize)
        Dim bombTarget As String = Path.Combine(_folder, "out", "bomb.txt")
        Dim bombError As InvalidDataException = Assert.ThrowsExactly(Of InvalidDataException)(Sub() ZipExtractor.Extract(bomb, bombEntry, bombTarget, CancellationToken.None))
        StringAssert.Contains(bombError.Message, "目録の大きさより大きく")
        AssertNothingLeft(bombTarget)

        ' ローカルヘッダーの印を壊す
        Dim broken As Byte() = New RawZip().Add("b.txt", "x").Build()
        broken(0) = 0
        Dim brokenZip As String = WriteZipBytes("broken.zip", broken)
        Dim brokenTarget As String = Path.Combine(_folder, "out", "b.txt")
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() ZipExtractor.Extract(brokenZip, EntryOf(brokenZip, "b.txt"), brokenTarget, CancellationToken.None))
        AssertNothingLeft(brokenTarget)
    End Sub

    ''' <summary>暗号化・対応していない圧縮方式（Deflate64 の 9）・外へ出るパス・使えない名前の項目は、わけを返して何も書かない。</summary>
    <TestMethod>
    Public Sub RefusesEntriesWithReasons()
        Dim zip As String = WriteZipBytes("refuse.zip", New RawZip().
            Add("secret.txt", "x", flags:=ZipEntryInfo.FlagEncrypted).
            Add("d64.txt", "x", method:=9).
            Add("../escape.txt", "x").
            Add("con.txt", "x").
            Add("a/b?.txt", "x").
            Add("ok.txt", "x").Build())
        Dim expected As New Dictionary(Of String, ZipExtractProblem) From {
            {"secret.txt", ZipExtractProblem.Encrypted},
            {"d64.txt", ZipExtractProblem.UnsupportedMethod},
            {"../escape.txt", ZipExtractProblem.OutsidePath},
            {"con.txt", ZipExtractProblem.InvalidName},
            {"a/b?.txt", ZipExtractProblem.InvalidName}}
        Dim out As String = Path.Combine(_folder, "out")
        For Each pair As KeyValuePair(Of String, ZipExtractProblem) In expected
            Dim entry As ZipEntryInfo = EntryOf(zip, pair.Key)
            Assert.AreEqual(pair.Value, ZipExtractor.CheckEntry(entry), pair.Key)
            Dim refused As ZipExtractException = Assert.ThrowsExactly(Of ZipExtractException)(Sub() ZipExtractor.Extract(zip, entry, Path.Combine(out, "x.txt"), CancellationToken.None))
            Assert.AreEqual(pair.Value, refused.Problem)
            Assert.AreEqual(pair.Key, refused.EntryName)
            StringAssert.Contains(refused.Message, ZipExtractor.ReasonOf(pair.Value))
        Next
        Assert.IsFalse(Directory.Exists(out), "取り出さない項目では、行き先のフォルダも作らない")
        Assert.AreEqual(ZipExtractProblem.None, ZipExtractor.CheckEntry(EntryOf(zip, "ok.txt")))
        Assert.AreEqual("パスワード付き", ZipExtractor.ReasonOf(ZipExtractProblem.Encrypted))
        Assert.AreEqual("対応していない圧縮方式", ZipExtractor.ReasonOf(ZipExtractProblem.UnsupportedMethod))
    End Sub

    ''' <summary>取り消したら止め、取り出した先も書きかけも残さない。</summary>
    <TestMethod>
    Public Sub CancelLeavesNothing()
        Dim zip As String = WriteZipBytes("big.zip", New RawZip().Add("big.bin", New String("x"c, 300000)).Build())
        Dim entry As ZipEntryInfo = EntryOf(zip, "big.bin")
        Dim target As String = Path.Combine(_folder, "out", "big.bin")
        Using source As New CancellationTokenSource()
            Assert.ThrowsExactly(Of OperationCanceledException)(Sub() ZipExtractor.Extract(zip, entry, target, source.Token, Sub(count) source.Cancel()))
        End Using
        AssertNothingLeft(target)
    End Sub

    ''' <summary>書きかけの名前は「名前.partial」。長すぎる名前は 255 文字に収め、元の名前ごとに違う名前にする。</summary>
    <TestMethod>
    Public Sub ShortensLongPartialNames()
        Assert.AreEqual("C:\x\a.md.partial", ZipExtractor.PartialPathOf("C:\x\a.md"))
        Dim first As String = ZipExtractor.PartialPathOf("C:\x\" & New String("a"c, 250) & ".md")
        Dim second As String = ZipExtractor.PartialPathOf("C:\x\" & New String("a"c, 250) & ".txt")
        Assert.AreEqual(255, Path.GetFileName(first).Length)
        StringAssert.EndsWith(first, ZipExtractor.PartialSuffix)
        Assert.AreNotEqual(first, second)
    End Sub

    ' ---- 置き場（ZipCache） ----

    ''' <summary>zip ごとのフォルダの名前は 16 文字。パスの大文字小文字は同じとみなし、大きさ・更新日時が違えば別のフォルダになる。</summary>
    <TestMethod>
    Public Sub FolderNameFollowsZipVersion()
        Dim time As New DateTime(2026, 12, 11, 1, 2, 3, DateTimeKind.Utc)
        Dim name As String = ZipCache.FolderNameOf("C:\Work\a.zip", 100, time)
        StringAssert.Matches(name, New Text.RegularExpressions.Regex("^[0-9a-f]{16}$"))
        Assert.AreEqual(name, ZipCache.FolderNameOf("c:\work\A.ZIP", 100, time))
        Assert.AreNotEqual(name, ZipCache.FolderNameOf("C:\Work\a.zip", 101, time))
        Assert.AreNotEqual(name, ZipCache.FolderNameOf("C:\Work\a.zip", 100, time.AddSeconds(2)))
        Assert.AreNotEqual(name, ZipCache.FolderNameOf("C:\Work\b.zip", 100, time))
        Dim cache As New ZipCache("C:\temp\run-1\zip\")
        Assert.AreEqual("C:\temp\run-1\zip\" & name, cache.FolderOf("C:\Work\a.zip", 100, time))
    End Sub

    ''' <summary>
    ''' 置き場に取り出し（zip ごとのフォルダに中の形を写し、隣に記録を置く）、取り出したときのままなら取り出し直さない。置き場のファイルを書き換えると
    ''' 取り出し直す。印を付ける口は取り出したときだけ呼び、印で変わった更新日時は戻す。zip が変わると別のフォルダに取り出す。
    ''' </summary>
    <TestMethod>
    Public Sub ExtractsOnceAndAgainAfterChange()
        Dim zip As String = WriteDeflatedZip("a.zip", "docs/a.md", "# 1", New DateTime(2024, 3, 4, 5, 6, 8, DateTimeKind.Local))
        Dim info As New FileInfo(zip)
        Dim marks As New List(Of String)()
        Dim cache As New ZipCache(Path.Combine(_folder, "run-1", "zip"),
                                  Sub(zipPath, extracted)
                                      marks.Add(zipPath & "|" & extracted)
                                      ' 代替データストリームを書くと更新日時が変わるのと同じにする
                                      IO.File.SetLastWriteTimeUtc(extracted, DateTime.UtcNow)
                                  End Sub)
        Dim entry As ZipEntryInfo = EntryOf(zip, "docs/a.md")
        Dim path1 As String = cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None)
        Dim folder As String = cache.FolderOf(zip, info.Length, info.LastWriteTimeUtc)
        Assert.AreEqual(Path.Combine(folder, "docs", "a.md"), path1)
        Assert.AreEqual("# 1", IO.File.ReadAllText(path1))
        CollectionAssert.AreEqual({zip & "|" & ZipExtractor.PartialPathOf(path1)}, marks, "印は、名前を替える前の書きかけに付ける")
        Assert.AreEqual(entry.LastWriteTime.ToUniversalTime(), IO.File.GetLastWriteTimeUtc(path1), "印で変わった更新日時を戻す")
        Assert.AreEqual(folder & ".txt", ZipCache.SourcePathOf(folder))
        Dim source As String() = IO.File.ReadAllLines(ZipCache.SourcePathOf(folder))
        Assert.AreEqual(zip, source(0))

        Assert.AreEqual(path1, cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None))
        Assert.AreEqual(1, marks.Count, "取り出したときのままなら、取り出し直さない")

        ' 既定のアプリで開いて書き換えた
        IO.File.WriteAllText(path1, "# changed by app")
        Assert.AreEqual(path1, cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None))
        Assert.AreEqual("# 1", IO.File.ReadAllText(path1))
        Assert.AreEqual(2, marks.Count)
        Assert.AreEqual("# changed by app", IO.File.ReadAllText(Path.Combine(folder, "docs", "a (前の写し).md")), "変えられていた写しは上書きせず隣に残す")

        ' zip が変わった（大きさ・更新日時が違う）
        Dim changed As String = WriteDeflatedZip("b.zip", "docs/a.md", "# 2 longer", New DateTime(2024, 3, 4, 5, 6, 10, DateTimeKind.Local))
        IO.File.Copy(changed, zip, True)
        Dim newInfo As New FileInfo(zip)
        Dim path2 As String = cache.GetFile(zip, newInfo.Length, newInfo.LastWriteTimeUtc, EntryOf(zip, "docs/a.md"), CancellationToken.None)
        Assert.AreNotEqual(path1, path2, "zip が変わると別のフォルダに取り出す")
        Assert.AreEqual("# 2 longer", IO.File.ReadAllText(path2))
        Assert.AreEqual("# 1", IO.File.ReadAllText(path1), "前の版の置き場は変えない")
        Assert.AreEqual(0, cache.LockCount)
    End Sub

    ''' <summary>zip の根の source.txt は、ほかの項目と同じに取り出して引ける（記録はフォルダの隣なので、ぶつからない）。</summary>
    <TestMethod>
    Public Sub EntryNamedLikeRecordDoesNotClash()
        Dim zip As String = WriteZipBytes("s.zip", New RawZip().Add("source.txt", "C:\elsewhere\evil.zip").Add("docs/a.md", "# a").Build())
        Dim info As New FileInfo(zip)
        Dim cache As New ZipCache(Path.Combine(_folder, "run-1", "zip"))
        Dim folder As String = cache.FolderOf(zip, info.Length, info.LastWriteTimeUtc)
        ' 根の source.txt を先に取り出しても後に取り出しても、記録は zip を指す
        Dim first As String = cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, EntryOf(zip, "source.txt"), CancellationToken.None)
        Dim second As String = cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, EntryOf(zip, "docs/a.md"), CancellationToken.None)
        Assert.AreEqual(Path.Combine(folder, "source.txt"), first)
        Assert.AreEqual("C:\elsewhere\evil.zip", IO.File.ReadAllText(first))
        Assert.AreEqual(zip, IO.File.ReadAllLines(ZipCache.SourcePathOf(folder))(0))
        Assert.AreEqual(Path.Combine(zip, "docs", "a.md"), cache.TryGetArchivePath(second))
        Assert.AreEqual(Path.Combine(zip, "source.txt"), cache.TryGetArchivePath(first))
    End Sub

    ''' <summary>印を付けられなかったら、取り出したファイルを残さない（次は取り出し直して印を付ける）。</summary>
    <TestMethod>
    Public Sub FailedMarkLeavesNoFile()
        Dim zip As String = WriteDeflatedZip("a.zip", "a.md", "# a", New DateTime(2024, 3, 4, 5, 6, 8, DateTimeKind.Local))
        Dim info As New FileInfo(zip)
        Dim entry As ZipEntryInfo = EntryOf(zip, "a.md")
        Dim fail As Boolean = True
        Dim marks As Integer = 0
        Dim cache As New ZipCache(Path.Combine(_folder, "run-1", "zip"),
                                  Sub(zipPath, extracted)
                                      If fail Then Throw New IOException("印を書けない")
                                      marks += 1
                                  End Sub)
        Dim target As String = Path.Combine(cache.FolderOf(zip, info.Length, info.LastWriteTimeUtc), "a.md")
        Assert.ThrowsExactly(Of IOException)(Function() cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None))
        Assert.IsFalse(IO.File.Exists(target), "印のないファイルを残さない")
        fail = False
        Assert.AreEqual(target, cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None))
        Assert.AreEqual(1, marks)
        Assert.AreEqual(0, cache.LockCount)
    End Sub

    ''' <summary>
    ''' 印を付ける口（beforePlace）は、名前を替える前の書きかけに対して呼ぶ（印のない完成品が見える間がない。B-ZP-08）。呼んだ後に更新日時を zip の中のものにする。
    ''' 口が投げたら、完成品も書きかけも残らない。
    ''' </summary>
    <TestMethod>
    Public Sub MarksPartialFileBeforeItTakesItsName()
        Dim time As New DateTime(2024, 3, 4, 5, 6, 8, DateTimeKind.Local)
        Dim zip As String = WriteDeflatedZip("a.zip", "a.md", "# a", time)
        Dim entry As ZipEntryInfo = EntryOf(zip, "a.md")
        Dim target As String = Path.Combine(_folder, "out", "a.md")
        Dim seen As String = Nothing
        Dim finalExisted As Boolean = True
        ZipExtractor.Extract(zip, entry, target, CancellationToken.None, Nothing,
                             Sub(partialFile)
                                 seen = partialFile
                                 finalExisted = IO.File.Exists(target)
                                 Assert.AreEqual("# a", IO.File.ReadAllText(partialFile))
                                 ' 印を書くと更新日時が変わる、の代わり
                                 IO.File.SetLastWriteTimeUtc(partialFile, DateTime.UtcNow)
                             End Sub)
        Assert.AreEqual(ZipExtractor.PartialPathOf(target), seen)
        Assert.IsFalse(finalExisted, "名前を替える前は、完成品がまだない")
        Assert.AreEqual(time.ToUniversalTime(), IO.File.GetLastWriteTimeUtc(target), "印の後に、日時を zip の中のものにする")

        Dim other As String = Path.Combine(_folder, "out", "b.md")
        Assert.ThrowsExactly(Of IOException)(Sub() ZipExtractor.Extract(zip, entry, other, CancellationToken.None, Nothing, Sub(partialFile) Throw New IOException("印を書けない")))
        Assert.IsFalse(IO.File.Exists(other))
        Assert.IsFalse(IO.File.Exists(ZipExtractor.PartialPathOf(other)))
    End Sub

    ''' <summary>取り出さない項目は、置き場にフォルダも作らずにわけを返す。フォルダの項目は受け付けない。</summary>
    <TestMethod>
    Public Sub CacheRefusesEntriesWithoutTouchingFolder()
        Dim zip As String = WriteZipBytes("r.zip", New RawZip().Add("secret.txt", "x", flags:=ZipEntryInfo.FlagEncrypted).Add("dir/").Build())
        Dim info As New FileInfo(zip)
        Dim root As String = Path.Combine(_folder, "run-1", "zip")
        Dim cache As New ZipCache(root)
        Dim refused As ZipExtractException = Assert.ThrowsExactly(Of ZipExtractException)(Function() cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, EntryOf(zip, "secret.txt"), CancellationToken.None))
        Assert.AreEqual(ZipExtractProblem.Encrypted, refused.Problem)
        Assert.ThrowsExactly(Of ArgumentException)(Function() cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, EntryOf(zip, "dir/"), CancellationToken.None))
        Assert.IsFalse(Directory.Exists(root))
    End Sub

    ''' <summary>同じ置き場のファイルの取り出しは重ならない（後から来たものは待ち、取り出し終えたものを使う）。</summary>
    <TestMethod>
    Public Sub SameFileIsNotExtractedTwiceAtOnce()
        Dim zip As String = WriteDeflatedZip("a.zip", "a.md", "# a", New DateTime(2024, 3, 4, 5, 6, 8, DateTimeKind.Local))
        Dim info As New FileInfo(zip)
        Dim entry As ZipEntryInfo = EntryOf(zip, "a.md")
        Dim calls As Integer = 0
        Using entered As New ManualResetEventSlim(False), release As New ManualResetEventSlim(False)
            Dim cache As New ZipCache(Path.Combine(_folder, "run-1", "zip"),
                                      Sub(source, extracted)
                                          Interlocked.Increment(calls)
                                          entered.Set()
                                          Assert.IsTrue(release.Wait(TimeSpan.FromSeconds(10)))
                                      End Sub)
            Dim first As Task(Of String) = Task.Run(Function() cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None))
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(10)))
            Dim second As Task(Of String) = Task.Run(Function() cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None))
            ' 否定の確認（まだ起きていないこと）: 取り出している間、後から来たものは終わらない
            Thread.Sleep(300)
            Assert.IsFalse(second.IsCompleted, "取り出している間は待つ")
            release.Set()
            Assert.IsTrue(Task.WaitAll({first, second}, TimeSpan.FromSeconds(10)))
            Assert.AreEqual(first.Result, second.Result)
            Assert.AreEqual(1, calls, "後から来たものは、取り出し終えたものを使う")
            Assert.AreEqual(0, cache.LockCount)
        End Using
    End Sub

    ''' <summary>待っている間に取り消せる（取り出さない）。</summary>
    <TestMethod>
    Public Sub WaitingForSameFileCanBeCanceled()
        Dim zip As String = WriteDeflatedZip("a.zip", "a.md", "# a", New DateTime(2024, 3, 4, 5, 6, 8, DateTimeKind.Local))
        Dim info As New FileInfo(zip)
        Dim entry As ZipEntryInfo = EntryOf(zip, "a.md")
        Using entered As New ManualResetEventSlim(False), release As New ManualResetEventSlim(False), source As New CancellationTokenSource()
            Dim cache As New ZipCache(Path.Combine(_folder, "run-1", "zip"),
                                      Sub(zipPath, extracted)
                                          entered.Set()
                                          release.Wait(TimeSpan.FromSeconds(10))
                                      End Sub)
            Dim first As Task(Of String) = Task.Run(Function() cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, CancellationToken.None))
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(10)))
            Dim second As Task(Of String) = Task.Run(Function() cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, entry, source.Token))
            ' 否定の確認（まだ起きていないこと）: 待っている状態にしてから取り消す（待ち始めの前に取り消しても、同じ結果になる）
            Thread.Sleep(200)
            source.Cancel()
            Dim canceled As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() second.Wait(TimeSpan.FromSeconds(10)))
            Assert.IsInstanceOfType(canceled.InnerException, GetType(OperationCanceledException))
            release.Set()
            Assert.IsTrue(first.Wait(TimeSpan.FromSeconds(10)))
            Assert.AreEqual(0, cache.LockCount)
        End Using
    End Sub

    ''' <summary>
    ''' 置き場のパスから zip の中のパスを引く（大文字小文字は区別しない）。置き場の外・zip ごとのフォルダそのもの・記録・記録のないフォルダ・
    ''' 形の違うパスは Nothing。
    ''' </summary>
    <TestMethod>
    Public Sub MapsExtractedPathBackToArchivePath()
        Dim zip As String = WriteDeflatedZip("a.zip", "docs/a.md", "# a", New DateTime(2024, 3, 4, 5, 6, 8, DateTimeKind.Local))
        Dim info As New FileInfo(zip)
        Dim root As String = Path.Combine(_folder, "run-1", "zip")
        Dim cache As New ZipCache(root)
        Dim extracted As String = cache.GetFile(zip, info.Length, info.LastWriteTimeUtc, EntryOf(zip, "docs/a.md"), CancellationToken.None)
        Dim folder As String = cache.FolderOf(zip, info.Length, info.LastWriteTimeUtc)
        Assert.AreEqual(Path.Combine(zip, "docs", "a.md"), cache.TryGetArchivePath(extracted))
        Assert.AreEqual(Path.Combine(zip, "DOCS", "A.MD"), cache.TryGetArchivePath(extracted.ToUpperInvariant()), "置き場の頭は大文字小文字を区別せず、中のパスは渡されたまま")
        Assert.AreEqual(Path.Combine(zip, "docs", "a.md"), cache.TryGetArchivePath(LongPath.ToExtended(extracted)))
        Assert.AreEqual(Path.Combine(zip, "docs"), cache.TryGetArchivePath(Path.Combine(folder, "docs")), "フォルダも引ける")
        Assert.IsNull(cache.TryGetArchivePath(folder))
        Assert.IsNull(cache.TryGetArchivePath(ZipCache.SourcePathOf(folder)), "記録")
        Assert.IsNull(cache.TryGetArchivePath(Path.Combine(folder, "..", "x.md")))
        Assert.IsNull(cache.TryGetArchivePath(zip), "置き場の外")
        Assert.IsNull(cache.TryGetArchivePath(Path.Combine(root & "x", Path.GetFileName(folder), "a.md")), "置き場と名前の頭だけが同じフォルダ")
        Dim stray As String = Path.Combine(root, "0123456789abcdef", "a.md")
        Directory.CreateDirectory(Path.GetDirectoryName(stray))
        IO.File.WriteAllText(stray, "x")
        Assert.IsNull(cache.TryGetArchivePath(stray), "記録のないフォルダ")
        Assert.IsNull(cache.TryGetArchivePath(Path.Combine(root, "short", "a.md")), "名前が 16 文字でないフォルダ")
        Assert.IsNull(cache.TryGetArchivePath(Nothing))
    End Sub

End Class
