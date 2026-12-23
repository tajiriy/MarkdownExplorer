Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Logging
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' zip の中の書き直し（削除・名前の変更・足す・置き換え・空のフォルダとファイル。02 §5.6。04 §15。07 §1 の 348。M4-110）。標準エクスプローラ・7-Zip で
''' 作った zip の代わりに、同じ形（データ記述子・0x7075・NTFS の時刻の拡張・AES の方式 99）を手で組んで確かめる（07 §1 の 356）。
''' </summary>
<TestClass>
Public Class ZipRewriterTests

    Private Shared ReadOnly ShiftJis As Encoding = Encoding.GetEncoding(932)

    Private _folder As String
    Private _testFolder As TestFolder

    <TestInitialize>
    Public Sub CreateFolder()
        _testFolder = New TestFolder()
        _folder = _testFolder.Path
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If _testFolder IsNot Nothing Then _testFolder.Dispose()
    End Sub

    Private Function WriteBytes(name As String, bytes As Byte()) As String
        Dim path As String = IO.Path.Combine(_folder, name)
        IO.File.WriteAllBytes(path, bytes)
        Return path
    End Function

    Private Function WriteSource(name As String, content As String) As String
        Dim path As String = IO.Path.Combine(_folder, "src", name)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
        IO.File.WriteAllText(path, content, New UTF8Encoding(False))
        Return path
    End Function

    ''' <summary>ZipArchive で zip を作る（seekable なら大きさをローカルヘッダーに書き、そうでなければデータ記述子を書く）。名前の末尾が / ならフォルダ。</summary>
    Private Function CreateZip(name As String, seekable As Boolean, ParamArray entries As String()) As String
        Using memory As New MemoryStream()
            Dim target As Stream = If(seekable, CType(memory, Stream), New WriteOnlyStream(memory))
            Using archive As New ZipArchive(target, ZipArchiveMode.Create, True)
                For Each entryName As String In entries
                    Dim entry As ZipArchiveEntry = archive.CreateEntry(entryName)
                    If entryName.EndsWith("/", StringComparison.Ordinal) Then Continue For
                    Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                        writer.Write("中身: " & entryName & " " & New String("x"c, 200))
                    End Using
                Next
            End Using
            Return WriteBytes(name, memory.ToArray())
        End Using
    End Function

    Private Shared Function CatalogOf(zip As String) As ZipCatalog
        Return ZipCatalog.Read(zip, ShiftJis)
    End Function

    Private Shared Sub Rewrite(zip As String, changes As ZipChanges, Optional rewriter As ZipRewriter = Nothing, Optional replacing As Action = Nothing)
        Dim target As ZipRewriter = If(rewriter, New ZipRewriter(NullLog.Instance, ShiftJis))
        target.Rewrite(zip, CatalogOf(zip).Fingerprint, changes, Nothing, CancellationToken.None, replacing)
    End Sub

    ''' <summary>ZipArchive で読んだ項目の名前と中身（フォルダは Nothing）。</summary>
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

    ''' <summary>項目ごとの、ローカルヘッダーから次の項目（か目録）の前までのバイト列（名前は目録の名前）。</summary>
    Private Shared Function LocalRecords(zip As String) As Dictionary(Of String, Byte())
        Dim catalog As ZipCatalog = CatalogOf(zip)
        Dim bytes As Byte() = IO.File.ReadAllBytes(zip)
        Dim ordered As List(Of ZipEntryInfo) = catalog.Entries.OrderBy(Function(entry) entry.LocalHeaderOffset).ToList()
        Dim result As New Dictionary(Of String, Byte())(StringComparer.Ordinal)
        For index As Integer = 0 To ordered.Count - 1
            Dim start As Long = ordered(index).LocalHeaderOffset
            Dim finish As Long = If(index + 1 < ordered.Count, ordered(index + 1).LocalHeaderOffset, catalog.CentralDirectoryOffset)
            result.Add(ordered(index).Name, bytes.Skip(CInt(start)).Take(CInt(finish - start)).ToArray())
        Next
        Return result
    End Function

    ''' <summary>ローカルヘッダーの固定部・名前・拡張を除いた、中身とデータ記述子のバイト列。</summary>
    Private Shared Function DataOf(record As Byte()) As Byte()
        Dim nameLength As Integer = record(26) Or (CInt(record(27)) << 8)
        Dim extraLength As Integer = record(28) Or (CInt(record(29)) << 8)
        Return record.Skip(30 + nameLength + extraLength).ToArray()
    End Function

    ''' <summary>ローカルヘッダーの拡張。</summary>
    Private Shared Function LocalExtraOf(record As Byte()) As Byte()
        Dim nameLength As Integer = record(26) Or (CInt(record(27)) << 8)
        Dim extraLength As Integer = record(28) Or (CInt(record(29)) << 8)
        Return record.Skip(30 + nameLength).Take(extraLength).ToArray()
    End Function

    ''' <summary>中央ディレクトリの項目の拡張。</summary>
    Private Shared Function CentralExtraOf(entry As ZipEntryInfo) As Byte()
        Dim record As Byte() = entry.CentralRecord
        Dim nameLength As Integer = record(28) Or (CInt(record(29)) << 8)
        Dim extraLength As Integer = record(30) Or (CInt(record(31)) << 8)
        Return record.Skip(46 + nameLength).Take(extraLength).ToArray()
    End Function

    ''' <summary>拡張の並びにある id の一覧。</summary>
    Private Shared Function ExtraIds(extra As Byte()) As List(Of Integer)
        Dim result As New List(Of Integer)()
        Dim position As Integer = 0
        While position + 4 <= extra.Length
            result.Add(extra(position) Or (CInt(extra(position + 1)) << 8))
            position += 4 + (extra(position + 2) Or (CInt(extra(position + 3)) << 8))
        End While
        Return result
    End Function

    ''' <summary>フォルダ（直下）の隠しファイル（一時ファイル・退避先）の名前。</summary>
    Private Function HiddenFiles() As String()
        Return Directory.GetFiles(_folder).Where(Function(path) (IO.File.GetAttributes(path) And FileAttributes.Hidden) <> 0).
            Select(Function(path) IO.Path.GetFileName(path)).ToArray()
    End Function

    ''' <summary>削除・名前の変更（フォルダごと）・空のフォルダ・ファイルを足す・置き換える・空のファイル。ZipArchive で読み直して中身が一致する。</summary>
    <TestMethod>
    Public Sub AppliesChanges()
        Dim zip As String = CreateZip("a.zip", True, "README.md", "docs/", "docs/guide.md", "docs/sub/deep.md", "notes.txt")
        Dim added As String = WriteSource("added.md", "# 足した")
        Dim replacement As String = WriteSource("readme-new.md", "# 置き換えた")
        IO.File.SetLastWriteTimeUtc(added, New DateTime(2024, 5, 6, 7, 8, 10, DateTimeKind.Utc))
        Dim changes As New ZipChanges()
        changes.Delete("notes.txt")
        changes.Rename("docs", "manual")
        changes.AddFolder("empty")
        changes.AddFile("added.md", added)
        changes.AddFile("README.md", replacement)
        changes.AddEmptyFile("manual\blank.txt")
        Dim reports As New List(Of ZipProgress)()
        Call New ZipRewriter(NullLog.Instance, ShiftJis).Rewrite(zip, CatalogOf(zip).Fingerprint, changes, New SynchronousProgress(AddressOf reports.Add), CancellationToken.None)
        ' 書き終えたら、間引かずに全体を終えた進み具合を知らせる
        Assert.IsTrue(reports.Count > 0)
        Assert.IsTrue(reports.Last().TotalBytes > 0)
        Assert.AreEqual(reports.Last().TotalBytes, reports.Last().DoneBytes)

        Dim entries As Dictionary(Of String, String) = ReadEntries(zip)
        CollectionAssert.AreEquivalent({"manual/", "manual/guide.md", "manual/sub/deep.md", "empty/", "added.md", "README.md", "manual/blank.txt"}, entries.Keys.ToArray())
        Assert.AreEqual("# 足した", entries("added.md"))
        Assert.AreEqual("# 置き換えた", entries("README.md"))
        Assert.AreEqual("", entries("manual/blank.txt"))
        Assert.AreEqual("中身: docs/guide.md " & New String("x"c, 200), entries("manual/guide.md"))
        Dim catalog As ZipCatalog = CatalogOf(zip)
        Dim addedEntry As ZipEntryInfo = catalog.FindFile("added.md")
        Assert.AreEqual(ZipEntryInfo.MethodDeflate, addedEntry.Method)
        Assert.AreEqual(New DateTime(2024, 5, 6, 7, 8, 10, DateTimeKind.Utc).ToLocalTime(), addedEntry.LastWriteTime)
        Assert.AreEqual(ZipEntryInfo.MethodStored, catalog.FindFile("manual/blank.txt").Method)
        Assert.AreEqual(0, HiddenFiles().Length)
    End Sub

    ''' <summary>削除は、フォルダの配下と、Windows のパスとして同じ（大文字小文字だけ違う）項目もまとめて消す。ない項目は断って、元の zip を変えない。</summary>
    <TestMethod>
    Public Sub DeletesFolderWithCaseVariants()
        Dim zip As String = WriteBytes("a.zip", New RawZip().Add("Docs/a.txt", "a").Add("docs/b.txt", "b").Add("DOCS.txt", "c").Add("keep.txt", "k").Build())
        Dim changes As New ZipChanges()
        changes.Delete("docs")
        Rewrite(zip, changes)
        CollectionAssert.AreEquivalent({"DOCS.txt", "keep.txt"}, ReadEntries(zip).Keys.ToArray())

        Dim before As Byte() = IO.File.ReadAllBytes(zip)
        Dim missing As New ZipChanges()
        missing.Delete("nothing.txt")
        Dim ex As ZipRewriteException = Assert.ThrowsExactly(Of ZipRewriteException)(Sub() Rewrite(zip, missing))
        Assert.AreEqual(ZipRewriteProblem.NotFound, ex.Problem)
        CollectionAssert.AreEqual(before, IO.File.ReadAllBytes(zip))
    End Sub

    ''' <summary>名前の変更は、同じ名前の項目があれば断り、大文字小文字だけの変更はできる。足す先がフォルダ・ファイルの中なら断り、あるフォルダを足しても増えない。</summary>
    <TestMethod>
    Public Sub RefusesConflictingNames()
        Dim zip As String = WriteBytes("a.zip", New RawZip().Add("a.txt", "a").Add("b.txt", "b").Add("docs/c.txt", "c").Build())
        Dim source As String = WriteSource("x.txt", "x")
        Dim cases As New List(Of Action(Of ZipChanges)) From {
            Sub(changes) changes.Rename("a.txt", "B.txt"),
            Sub(changes) changes.AddFile("docs", source),
            Sub(changes) changes.AddFolder("a.txt"),
            Sub(changes) changes.AddFile("a.txt/inner.txt", source)}
        For Each change As Action(Of ZipChanges) In cases
            Dim changes As New ZipChanges()
            change(changes)
            Assert.AreEqual(ZipRewriteProblem.NameExists, Assert.ThrowsExactly(Of ZipRewriteException)(Sub() Rewrite(zip, changes)).Problem)
        Next
        Assert.ThrowsExactly(Of ArgumentException)(Sub() Call New ZipChanges().Rename("a.txt", "x/y.txt"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() Call New ZipChanges().AddFolder("CON"))
        ' 足す項目のパスは、途中の要素も名前として付けられるもの（「..」・Windows が使う名前・使えない文字・末尾のピリオドと空白を断る）
        For Each invalid As String In {"a/../b.txt", "../b.txt", "CON/x.txt", "a:b/x.txt", "x./y.txt", "x /y.txt"}
            Dim path As String = invalid
            Assert.ThrowsExactly(Of ArgumentException)(Sub() Call New ZipChanges().AddFile(path, source), path)
            Assert.ThrowsExactly(Of ArgumentException)(Sub() Call New ZipChanges().AddFolder(path), path)
            Assert.ThrowsExactly(Of ArgumentException)(Sub() Call New ZipChanges().AddEmptyFile(path), path)
        Next

        Dim renamed As New ZipChanges()
        renamed.Rename("a.txt", "A.txt")
        renamed.AddFolder("DOCS")
        Rewrite(zip, renamed)
        CollectionAssert.AreEquivalent({"A.txt", "b.txt", "docs/c.txt"}, ReadEntries(zip).Keys.ToArray())
    End Sub

    ''' <summary>ZipArchive がデータ記述子を書いた zip: 変えない項目はバイト列のまま、名前を変えた項目も中身とデータ記述子はそのまま写す。</summary>
    <TestMethod>
    Public Sub CopiesEntriesWithDataDescriptors()
        Dim zip As String = CreateZip("a.zip", False, "a.txt", "b.txt", "c.txt")
        Dim before As Dictionary(Of String, Byte()) = LocalRecords(zip)
        Assert.IsTrue(CatalogOf(zip).Entries.All(Function(entry) (entry.Flags And ZipEntryInfo.FlagDataDescriptor) <> 0))
        Dim changes As New ZipChanges()
        changes.Delete("b.txt")
        changes.Rename("c.txt", "d.txt")
        Rewrite(zip, changes)

        Dim after As Dictionary(Of String, Byte()) = LocalRecords(zip)
        CollectionAssert.AreEqual(before("a.txt"), after("a.txt"))
        CollectionAssert.AreEqual(DataOf(before("c.txt")), DataOf(after("d.txt")))
        Dim entries As Dictionary(Of String, String) = ReadEntries(zip)
        CollectionAssert.AreEquivalent({"a.txt", "d.txt"}, entries.Keys.ToArray())
        Assert.AreEqual("中身: c.txt " & New String("x"c, 200), entries("d.txt"))
    End Sub

    ''' <summary>
    ''' 印のない 12 バイトのデータ記述子（一部のツールが書く形。最後の項目は目録の直前で終わる）: 変えない項目はバイト列のまま（記述子の後ろの 4 バイトを
    ''' 写し込まない）、名前を変えた項目も中身と記述子をそのまま写す。
    ''' </summary>
    <TestMethod>
    Public Sub CopiesUnsignedDataDescriptors()
        Dim raw As New RawZip()
        raw.AddRaw(Encoding.UTF8.GetBytes("a.txt"), Encoding.UTF8.GetBytes("first"), ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodStored, dataDescriptor:=True, descriptorSignature:=False)
        raw.AddRaw(Encoding.UTF8.GetBytes("b.txt"), Encoding.UTF8.GetBytes("second"), ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodStored, dataDescriptor:=True)
        raw.AddRaw(Encoding.UTF8.GetBytes("c.txt"), Encoding.UTF8.GetBytes("third"), ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodStored, dataDescriptor:=True, descriptorSignature:=False)
        Dim zip As String = WriteBytes("a.zip", raw.Build())
        Dim before As Dictionary(Of String, Byte()) = LocalRecords(zip)
        Assert.AreEqual(5 + 12, DataOf(before("a.txt")).Length)
        Assert.AreEqual(5 + 12, DataOf(before("c.txt")).Length)
        Dim changes As New ZipChanges()
        changes.Rename("c.txt", "d.txt")
        changes.AddEmptyFile("e.txt")
        Rewrite(zip, changes)

        Dim after As Dictionary(Of String, Byte()) = LocalRecords(zip)
        CollectionAssert.AreEqual(before("a.txt"), after("a.txt"))
        CollectionAssert.AreEqual(before("b.txt"), after("b.txt"))
        CollectionAssert.AreEqual(DataOf(before("c.txt")), DataOf(after("d.txt")))
        Dim entries As Dictionary(Of String, String) = ReadEntries(zip)
        CollectionAssert.AreEquivalent({"a.txt", "b.txt", "d.txt", "e.txt"}, entries.Keys.ToArray())
        Assert.AreEqual("first", entries("a.txt"))
        Assert.AreEqual("third", entries("d.txt"))
    End Sub

    ''' <summary>
    ''' 手で組んだ形（ローカルにだけある NTFS の時刻の拡張・0x7075・パスワード付きの AES〔方式 99・0x9901〕・印つきのデータ記述子）とコメント: 変えない項目は
    ''' バイト列のまま写し、名前を変えた項目は 0x7075 だけを外し（ほかの拡張・フラグ・方式は変えない）、コメントが残る。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsToolSpecificForms()
        Dim ntfs As Byte() = RawZip.Extra(&HA, New Byte(31) {})
        ' 0x7075: 版 1・元の名前の CRC-32・名前「u」。0x9901: AE-2・「AE」・AES-256・本当の方式（Deflate）
        Dim unicodePath As Byte() = RawZip.Extra(&H7075, {1, 0, 0, 0, 0, &H75})
        Dim aes As Byte() = RawZip.Extra(&H9901, {2, 0, &H41, &H45, 3, 8, 0})
        Dim raw As New RawZip()
        raw.AddRaw(Encoding.UTF8.GetBytes("plain.txt"), Encoding.UTF8.GetBytes("plain"), ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodStored, localExtra:=ntfs)
        raw.AddRaw(Encoding.UTF8.GetBytes("unicode.txt"), Encoding.UTF8.GetBytes("unicode"), 0, ZipEntryInfo.MethodStored, localExtra:=unicodePath.Concat(ntfs).ToArray(),
                   centralExtra:=unicodePath)
        raw.AddRaw(Encoding.UTF8.GetBytes("secret.bin"), {1, 2, 3, 4, 5, 6, 7, 8, 9, 10}, ZipEntryInfo.FlagEncrypted, 99, localExtra:=aes, centralExtra:=aes)
        raw.AddRaw(Encoding.UTF8.GetBytes("dd.txt"), Encoding.UTF8.GetBytes("descriptor"), 0, ZipEntryInfo.MethodStored, dataDescriptor:=True)
        raw.Comment = Encoding.ASCII.GetBytes("zip comment")
        Dim zip As String = WriteBytes("a.zip", raw.Build())
        Dim before As Dictionary(Of String, Byte()) = LocalRecords(zip)
        Dim changes As New ZipChanges()
        changes.Rename("unicode.txt", "renamed.txt")
        changes.Rename("secret.bin", "hidden.bin")
        changes.AddEmptyFile("new.txt")
        Rewrite(zip, changes)

        Dim after As Dictionary(Of String, Byte()) = LocalRecords(zip)
        CollectionAssert.AreEqual(before("plain.txt"), after("plain.txt"))
        CollectionAssert.AreEqual(before("dd.txt"), after("dd.txt"))
        CollectionAssert.AreEqual(DataOf(before("unicode.txt")), DataOf(after("renamed.txt")))
        CollectionAssert.AreEqual({&HA}, ExtraIds(LocalExtraOf(after("renamed.txt"))))
        CollectionAssert.AreEqual(DataOf(before("secret.bin")), DataOf(after("hidden.bin")))
        CollectionAssert.AreEqual(aes, LocalExtraOf(after("hidden.bin")))
        Dim catalog As ZipCatalog = CatalogOf(zip)
        Assert.AreEqual(0, CentralExtraOf(catalog.FindFile("renamed.txt")).Length)
        Dim hidden As ZipEntryInfo = catalog.FindFile("hidden.bin")
        Assert.AreEqual(99, hidden.Method)
        Assert.AreEqual(ZipEntryInfo.FlagEncrypted Or ZipEntryInfo.FlagUtf8, hidden.Flags)
        CollectionAssert.AreEqual(aes, CentralExtraOf(hidden))
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("zip comment"), catalog.Comment)
        ' パスワード付きの項目は ZipArchive では開けないので、データ記述子の項目だけを読む
        Using archive As ZipArchive = ZipFile.OpenRead(zip), reader As New StreamReader(archive.GetEntry("dd.txt").Open(), Encoding.UTF8)
            Assert.AreEqual("descriptor", reader.ReadToEnd())
        End Using
    End Sub

    ''' <summary>日本語の名前は UTF-8 の印つきで書く（UTF-8 の印のない Shift_JIS の名前の項目の名前を変えたときも）。</summary>
    <TestMethod>
    Public Sub WritesNamesAsUtf8()
        Dim zip As String = WriteBytes("a.zip", New RawZip().AddRaw(ShiftJis.GetBytes("資料/古い名前.txt"), Encoding.UTF8.GetBytes("old"), 0, ZipEntryInfo.MethodStored).Build())
        Dim changes As New ZipChanges()
        changes.Rename("資料/古い名前.txt", "新しい名前.txt")
        changes.AddFile("日本語/メモ.md", WriteSource("memo.md", "メモ"))
        Rewrite(zip, changes)

        Dim catalog As ZipCatalog = CatalogOf(zip)
        For Each entry As ZipEntryInfo In catalog.Entries
            Assert.AreEqual(ZipEntryInfo.FlagUtf8, entry.Flags And ZipEntryInfo.FlagUtf8, entry.Name)
        Next
        Dim entries As Dictionary(Of String, String) = ReadEntries(zip)
        CollectionAssert.AreEquivalent({"資料/新しい名前.txt", "日本語/メモ.md"}, entries.Keys.ToArray())
        Assert.AreEqual("メモ", entries("日本語/メモ.md"))
    End Sub

    ''' <summary>途中で失敗（足すファイルがない）・取り消しても、元の zip はバイト単位で同じで、一時ファイルが残らない。</summary>
    <TestMethod>
    Public Sub LeavesZipOnFailureAndCancel()
        Dim zip As String = CreateZip("a.zip", True, "a.txt", "b.txt")
        Dim before As Byte() = IO.File.ReadAllBytes(zip)
        Dim failing As New ZipChanges()
        failing.Delete("a.txt")
        failing.AddFile("missing.txt", Path.Combine(_folder, "src", "missing.txt"))
        Dim replacingCount As Integer = 0
        Assert.ThrowsExactly(Of ZipSourceException)(Sub() Rewrite(zip, failing, replacing:=Sub() replacingCount += 1))
        CollectionAssert.AreEqual(before, IO.File.ReadAllBytes(zip))
        Assert.AreEqual(0, HiddenFiles().Length)

        Using cancellation As New CancellationTokenSource()
            Dim changes As New ZipChanges()
            changes.Delete("a.txt")
            Dim progress As New SynchronousProgress(Sub(value) cancellation.Cancel())
            Assert.ThrowsExactly(Of OperationCanceledException)(
                Sub() Call New ZipRewriter(NullLog.Instance, ShiftJis).Rewrite(zip, CatalogOf(zip).Fingerprint, changes, progress, cancellation.Token,
                                                                               Sub() replacingCount += 1))
        End Using
        CollectionAssert.AreEqual(before, IO.File.ReadAllBytes(zip))
        Assert.AreEqual(0, HiddenFiles().Length)
        ' 取り消しを受ける間は、置き換えの合図を出さない
        Assert.AreEqual(0, replacingCount)

        ' 置き換えの合図は、取り消しを受けなくなってから 1 回だけ（置き換える前）
        Dim done As New ZipChanges()
        done.Delete("a.txt")
        Dim replacedBefore As Boolean = False
        Dim signaling As New ZipRewriter(NullLog.Instance, ShiftJis,
                                         Sub(temporary, target, backup)
                                             replacedBefore = replacingCount > 0
                                             IO.File.Replace(temporary, target, backup, True)
                                         End Sub)
        Rewrite(zip, done, signaling, Sub() replacingCount += 1)
        Assert.AreEqual(1, replacingCount)
        Assert.IsTrue(replacedBefore)
        CollectionAssert.AreEquivalent({"b.txt"}, ReadEntries(zip).Keys.ToArray())
    End Sub

    ''' <summary>置き換えが zip を退避先へ移した後に失敗する（ERROR_UNABLE_TO_MOVE_REPLACEMENT_2 の形）と、元の zip を戻して失敗として知らせる。退避先もないときは一時ファイルを移して成功として扱う。</summary>
    <TestMethod>
    Public Sub RestoresZipWhenReplaceFails()
        Dim zip As String = CreateZip("a.zip", True, "a.txt", "b.txt")
        Dim before As Byte() = IO.File.ReadAllBytes(zip)
        Dim movedAway As New ZipRewriter(NullLog.Instance, ShiftJis,
                                         Sub(temporary, target, backup)
                                             IO.File.Move(target, backup)
                                             Throw New IOException("置き換えられませんでした。", &H80070499)
                                         End Sub)
        Dim changes As New ZipChanges()
        changes.Delete("a.txt")
        Assert.ThrowsExactly(Of IOException)(Sub() Rewrite(zip, changes, movedAway))
        CollectionAssert.AreEqual(before, IO.File.ReadAllBytes(zip))
        Assert.AreEqual(0, HiddenFiles().Length)
        Assert.AreEqual(FileAttributes.Archive, IO.File.GetAttributes(zip))

        Dim deleted As New ZipRewriter(NullLog.Instance, ShiftJis,
                                       Sub(temporary, target, backup)
                                           IO.File.Delete(target)
                                           Throw New IOException("置き換えられませんでした。", &H80070498)
                                       End Sub)
        ' zip の名前のファイルも退避先もなく、一時ファイル（書き直した zip）だけがあるときは、それを zip の名前に移して成功として扱う（例外を出さない）
        Rewrite(zip, changes, deleted)
        CollectionAssert.AreEquivalent({"b.txt"}, ReadEntries(zip).Keys.ToArray())
        Assert.AreEqual(0, HiddenFiles().Length)
        Assert.AreEqual(FileAttributes.Archive, IO.File.GetAttributes(zip))

        ' IOException 以外で失敗しても、一時ファイルを残さない
        Dim afterDelete As Byte() = IO.File.ReadAllBytes(zip)
        Dim unexpected As New ZipRewriter(NullLog.Instance, ShiftJis, Sub(temporary, target, backup) Throw New NotSupportedException("置き換えられませんでした。"))
        Dim more As New ZipChanges()
        more.Delete("b.txt")
        Assert.ThrowsExactly(Of NotSupportedException)(Sub() Rewrite(zip, more, unexpected))
        CollectionAssert.AreEqual(afterDelete, IO.File.ReadAllBytes(zip))
        Assert.AreEqual(0, HiddenFiles().Length)
    End Sub

    ''' <summary>置き換えが失敗し、zip の名前のファイルも退避先もなく、一時ファイルだけがあるとき、書き直した zip を名前に移して成功として扱う。</summary>
    <TestMethod>
    Public Sub TreatsAsSuccessWhenRewrittenZipIsMovedToNameAfterReplaceFails()
        Dim zip As String = CreateZip("a.zip", True, "a.txt", "b.txt")
        Dim lost As New ZipRewriter(NullLog.Instance, ShiftJis,
                                    Sub(temporary, target, backup)
                                        IO.File.Delete(target)
                                        Throw New IOException("置き換えられませんでした。", &H80070498)
                                    End Sub)
        Dim changes As New ZipChanges()
        changes.Delete("a.txt")
        Rewrite(zip, changes, lost)
        CollectionAssert.AreEquivalent({"b.txt"}, ReadEntries(zip).Keys.ToArray())
        Assert.AreEqual(0, HiddenFiles().Length)
        Assert.AreEqual(FileAttributes.Archive, IO.File.GetAttributes(zip))
    End Sub

    ''' <summary>
    ''' フォルダの名前を変えるとき、配下に、読んだ文字から元のバイト列に戻らない名前（UTF-8 の印のない名前の壊れた並び）があれば断る（書き直すと文字化けが確定する。
    ''' B-ZP-05）。戻る名前だけなら変えられる。
    ''' </summary>
    <TestMethod>
    Public Sub RefusesRenamingFoldersWithNamesThatDoNotRoundTrip()
        Dim brokenName As Byte() = Encoding.ASCII.GetBytes("dir/").Concat({CByte(&H81), CByte(&H20)}).Concat(Encoding.ASCII.GetBytes(".txt")).ToArray()
        Dim bytes As Byte() = New RawZip().Add("ok/a.txt", "a").AddRaw(brokenName, Encoding.ASCII.GetBytes("b"), 0, ZipEntryInfo.MethodStored).Build()
        Dim zip As String = WriteBytes("a.zip", bytes)
        Dim before As Byte() = IO.File.ReadAllBytes(zip)

        Dim refuse As New ZipChanges()
        refuse.Rename("dir", "dir2")
        Dim failure As ZipRewriteException = Assert.ThrowsExactly(Of ZipRewriteException)(Sub() Rewrite(zip, refuse))
        Assert.AreEqual(ZipRewriteProblem.NameNotPreserved, failure.Problem)
        CollectionAssert.AreEqual(before, IO.File.ReadAllBytes(zip), "断ったときは zip を変えない")

        Dim allowed As New ZipChanges()
        allowed.Rename("ok", "ok2")
        Rewrite(zip, allowed)
        CollectionAssert.Contains(ReadEntries(zip).Keys.ToList(), "ok2/a.txt")
    End Sub

    ''' <summary>
    ''' 本物の <c>File.Replace</c> で、退避先（元の zip）が置き換えの後に隠し属性を持つとは限らない（B-ZP-04）。退避先を消せなくても（ここでは、ほかが開いたまま）、
    ''' 次に書き直すときの片付け（隠しのものだけを消す）の対象になるよう、置き換えの直後に退避先へ隠し属性を付ける。
    ''' </summary>
    <TestMethod>
    Public Sub HidesBackupLeftBehindAfterRealReplace()
        Dim zip As String = CreateZip("a.zip", True, "a.txt", "b.txt")
        Dim held As FileStream = Nothing
        Dim leftBackup As String = Nothing
        Dim attributesRightAfterReplace As FileAttributes
        Dim rewriter As New ZipRewriter(NullLog.Instance, ShiftJis,
                                        Sub(temporary, target, backup)
                                            IO.File.Replace(temporary, target, backup, True)
                                            attributesRightAfterReplace = IO.File.GetAttributes(backup)
                                            leftBackup = backup
                                            ' 消せないように、削除を許さずに開いたままにする
                                            held = New FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                                        End Sub)
        Dim changes As New ZipChanges()
        changes.Delete("a.txt")
        Try
            Rewrite(zip, changes, rewriter)
            Assert.IsNotNull(leftBackup)
            Assert.IsTrue(IO.File.Exists(leftBackup), "削除できないので残る")
            Assert.AreEqual(FileAttributes.Hidden, IO.File.GetAttributes(leftBackup) And FileAttributes.Hidden, "残った退避先は隠し属性を持つ（片付けの対象）。置き換え直後は " & attributesRightAfterReplace.ToString())
        Finally
            If held IsNot Nothing Then held.Dispose()
        End Try
        ' 次に同じ zip を書き直すとき、残った退避先を片付ける
        Dim more As New ZipChanges()
        more.Delete("b.txt")
        Rewrite(zip, more)
        Assert.IsFalse(IO.File.Exists(leftBackup))
    End Sub

    ''' <summary>書き直した zip の属性は元の zip と同じ（一時ファイルの隠し属性が残らない）。古い一時ファイル・退避先は消す。</summary>
    <TestMethod>
    Public Sub KeepsAttributesAndRemovesStaleFiles()
        Dim zip As String = CreateZip("a.zip", True, "a.txt", "b.txt")
        IO.File.SetAttributes(zip, FileAttributes.Archive Or FileAttributes.NotContentIndexed)
        Dim stale As String() = {".a.zip.0123abcd.tmp", ".a.zip.89abcdef.bak"}
        For Each name As String In stale
            IO.File.SetAttributes(WriteBytes(name, {0}), FileAttributes.Hidden)
        Next
        Dim visible As String = WriteBytes(".a.zip.fedcba98.tmp", {0})
        Dim changes As New ZipChanges()
        changes.Delete("a.txt")
        Rewrite(zip, changes)
        Assert.AreEqual(FileAttributes.Archive Or FileAttributes.NotContentIndexed, IO.File.GetAttributes(zip))
        Assert.AreEqual(0, HiddenFiles().Length)
        Assert.IsTrue(IO.File.Exists(visible))
    End Sub

    ''' <summary>zip64 の zip・書き直すと 65,535 個になる zip・一覧を出した後に変わった zip・読み取り専用の zip・ほかのアプリが書いている zip は断る。</summary>
    <TestMethod>
    Public Sub RefusesUnsupportedZips()
        Dim zip64 As String = WriteBytes("zip64.zip", New RawZip With {.Zip64 = True}.Add("a.txt", "a").Build())
        Dim changes As New ZipChanges()
        changes.AddEmptyFile("new.txt")
        Assert.AreEqual(ZipRewriteProblem.Zip64, Assert.ThrowsExactly(Of ZipRewriteException)(Sub() Rewrite(zip64, changes)).Problem)

        Dim many As New RawZip()
        For index As Integer = 1 To ZipRewriter.MaxEntries
            many.Add("f" & index.ToString("D5", Globalization.CultureInfo.InvariantCulture))
        Next
        Dim full As String = WriteBytes("full.zip", many.Build())
        Assert.AreEqual(ZipRewriteProblem.NeedsZip64, Assert.ThrowsExactly(Of ZipRewriteException)(Sub() Rewrite(full, changes)).Problem)

        Dim zip As String = CreateZip("a.zip", True, "a.txt")
        Dim before As Byte() = IO.File.ReadAllBytes(zip)
        Dim rewriter As New ZipRewriter(NullLog.Instance, ShiftJis)
        Assert.AreEqual(ZipRewriteProblem.Changed,
                        Assert.ThrowsExactly(Of ZipRewriteException)(Sub() rewriter.Rewrite(zip, "0000", changes, Nothing, CancellationToken.None)).Problem)
        Using writer As New FileStream(zip, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)
            Assert.AreEqual(ZipRewriteProblem.InUse, Assert.ThrowsExactly(Of ZipRewriteException)(Sub() Rewrite(zip, changes)).Problem)
        End Using
        IO.File.SetAttributes(zip, FileAttributes.ReadOnly)
        Assert.AreEqual(ZipRewriteProblem.ReadOnlyZip, Assert.ThrowsExactly(Of ZipRewriteException)(Sub() Rewrite(zip, changes)).Problem)
        CollectionAssert.AreEqual(before, IO.File.ReadAllBytes(zip))
        Assert.AreEqual(0, HiddenFiles().Length)
    End Sub

    ''' <summary>zip の写しを書く（transforms は目録の名前 → 変換）。</summary>
    Private Shared Sub WriteCopy(zip As String, destination As String, transforms As Dictionary(Of String, Action(Of Stream, Stream)),
                                 Optional token As CancellationToken = Nothing)
        Using source As New FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim catalog As ZipCatalog = ZipCatalog.Read(source, ShiftJis)
            Dim map As New Dictionary(Of ZipEntryInfo, Action(Of Stream, Stream))()
            For Each pair As KeyValuePair(Of String, Action(Of Stream, Stream)) In transforms
                map.Add(catalog.Entries.First(Function(entry) entry.Name = pair.Key), pair.Value)
            Next
            Call New ZipRewriter(NullLog.Instance, ShiftJis).WriteCopy(source, catalog, destination, map, token)
        End Using
    End Sub

    ''' <summary>中身（UTF-8 の文字列）を読み切り、大文字にして書く変換。</summary>
    Private Shared Sub ToUpper(input As Stream, output As Stream)
        Dim text As String
        Using reader As New StreamReader(input, New UTF8Encoding(False), False, 4096, True)
            text = reader.ReadToEnd()
        End Using
        Dim bytes As Byte() = New UTF8Encoding(False).GetBytes(text.ToUpperInvariant())
        output.Write(bytes, 0, bytes.Length)
    End Sub

    ''' <summary>
    ''' 写し: 変換した項目は、展開した中身を変換に通したものを Deflate で書き（名前・更新日時は元のまま、データ記述子のビットを外す）、ほかの項目
    ''' （データ記述子つきも）はバイト列のまま写す。ZipArchive で読める。zip のコメントも写す。元の zip は変えない。
    ''' </summary>
    <TestMethod>
    Public Sub WriteCopyTransformsEntries()
        Dim zip As String = CreateZip("a.zip", False, "xl/worksheets/sheet1.xml", "docs/", "docs/keep.xml", "keep.bin")
        Dim before As Byte() = IO.File.ReadAllBytes(zip)
        Dim destination As String = Path.Combine(_folder, "copy", "book.xlsx")
        WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"xl/worksheets/sheet1.xml", AddressOf ToUpper}})

        CollectionAssert.AreEqual(before, IO.File.ReadAllBytes(zip))
        Dim entries As Dictionary(Of String, String) = ReadEntries(destination)
        CollectionAssert.AreEqual({"xl/worksheets/sheet1.xml", "docs/", "docs/keep.xml", "keep.bin"}, entries.Keys.ToArray())
        Assert.AreEqual(("中身: xl/worksheets/sheet1.xml " & New String("x"c, 200)).ToUpperInvariant(), entries("xl/worksheets/sheet1.xml"))
        Assert.AreEqual("中身: docs/keep.xml " & New String("x"c, 200), entries("docs/keep.xml"))

        Dim original As ZipCatalog = CatalogOf(zip)
        Dim copy As ZipCatalog = CatalogOf(destination)
        Dim transformed As ZipEntryInfo = copy.FindFile("xl/worksheets/sheet1.xml")
        Assert.AreEqual(ZipEntryInfo.MethodDeflate, transformed.Method)
        Assert.AreEqual(0, transformed.Flags And ZipEntryInfo.FlagDataDescriptor)
        Assert.AreEqual(original.FindFile("xl/worksheets/sheet1.xml").LastWriteTime, transformed.LastWriteTime)
        Dim originalRecords As Dictionary(Of String, Byte()) = LocalRecords(zip)
        Dim copyRecords As Dictionary(Of String, Byte()) = LocalRecords(destination)
        Assert.AreEqual(0, (copyRecords("xl/worksheets/sheet1.xml")(6) Or (CInt(copyRecords("xl/worksheets/sheet1.xml")(7)) << 8)) And ZipEntryInfo.FlagDataDescriptor)
        For Each name As String In {"docs/", "docs/keep.xml", "keep.bin"}
            CollectionAssert.AreEqual(originalRecords(name), copyRecords(name), name)
        Next

        ' 圧縮していない項目も変換でき、コメントは写す
        Dim stored As String = WriteBytes("stored.zip", New RawZip With {.Comment = Encoding.ASCII.GetBytes("note")}.Add("a.xml", "<a/>").Add("b.xml", "<b/>").Build())
        Dim storedCopy As String = Path.Combine(_folder, "stored-copy.zip")
        WriteCopy(stored, storedCopy, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"a.xml", AddressOf ToUpper}})
        Dim storedEntries As Dictionary(Of String, String) = ReadEntries(storedCopy)
        Assert.AreEqual("<A/>", storedEntries("a.xml"))
        Assert.AreEqual("<b/>", storedEntries("b.xml"))
        Assert.AreEqual(ZipEntryInfo.MethodDeflate, CatalogOf(storedCopy).FindFile("a.xml").Method)
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("note"), CatalogOf(storedCopy).Comment)
    End Sub

    ''' <summary>
    ''' 写さない: zip64 の zip、変換する項目がパスワード付き・ほかの方式（写すだけの項目は写す）、書く先がすでにある（そのファイルは変えない）。
    ''' </summary>
    <TestMethod>
    Public Sub WriteCopyRefusesUnsupportedEntries()
        Dim noTransforms As New Dictionary(Of String, Action(Of Stream, Stream))()
        Dim zip64 As String = WriteBytes("zip64.zip", New RawZip With {.Zip64 = True}.Add("a.xml", "a").Build())
        Dim destination As String = Path.Combine(_folder, "copy.zip")
        Assert.AreEqual(ZipRewriteProblem.Zip64, Assert.ThrowsExactly(Of ZipRewriteException)(Sub() WriteCopy(zip64, destination, noTransforms)).Problem)
        Assert.IsFalse(IO.File.Exists(destination))

        Dim zip As String = WriteBytes("a.zip", New RawZip().Add("locked.xml", "a", flags:=ZipEntryInfo.FlagEncrypted).Add("aes.xml", "b", method:=99).Add("plain.xml", "c").Build())
        Assert.AreEqual(ZipExtractProblem.Encrypted,
                        Assert.ThrowsExactly(Of ZipExtractException)(
                            Sub() WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"locked.xml", AddressOf ToUpper}})).Problem)
        Assert.AreEqual(ZipExtractProblem.UnsupportedMethod,
                        Assert.ThrowsExactly(Of ZipExtractException)(
                            Sub() WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"aes.xml", AddressOf ToUpper}})).Problem)
        Assert.IsFalse(IO.File.Exists(destination))
        WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"plain.xml", AddressOf ToUpper}})
        Dim records As Dictionary(Of String, Byte()) = LocalRecords(destination)
        CollectionAssert.AreEqual(LocalRecords(zip)("locked.xml"), records("locked.xml"))
        CollectionAssert.AreEqual(LocalRecords(zip)("aes.xml"), records("aes.xml"))

        Dim existing As String = WriteBytes("existing.zip", Encoding.ASCII.GetBytes("keep"))
        Assert.ThrowsExactly(Of IOException)(Sub() WriteCopy(zip, existing, noTransforms))
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("keep"), IO.File.ReadAllBytes(existing))
    End Sub

    ''' <summary>
    ''' 書きかけを消す: 中身が CRC-32 と合わない（InvalidDataException）、変換が中身を読み切らない（InvalidOperationException）、取り消し
    ''' （OperationCanceledException）。
    ''' </summary>
    <TestMethod>
    Public Sub WriteCopyDeletesPartialOutput()
        Dim bytes As Byte() = New RawZip().Add("a.xml", "<sheet>abc</sheet>").Add("b.xml", "<b/>").Build()
        Dim marker As Integer = Encoding.ASCII.GetString(bytes).IndexOf("abc", StringComparison.Ordinal)
        bytes(marker) = AscW("z"c)
        Dim corrupt As String = WriteBytes("corrupt.zip", bytes)
        Dim destination As String = Path.Combine(_folder, "copy.zip")
        Assert.ThrowsExactly(Of InvalidDataException)(
            Sub() WriteCopy(corrupt, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"a.xml", AddressOf ToUpper}}))
        Assert.IsFalse(IO.File.Exists(destination))

        Dim zip As String = CreateZip("a.zip", True, "a.xml", "b.xml")
        Dim readOne As Action(Of Stream, Stream) =
            Sub(input, output)
                Dim first(0) As Byte
                Assert.AreEqual(1, input.Read(first, 0, 1))
                output.Write(first, 0, 1)
            End Sub
        Assert.ThrowsExactly(Of InvalidOperationException)(
            Sub() WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"a.xml", readOne}}))
        Assert.IsFalse(IO.File.Exists(destination))

        Using cancellation As New CancellationTokenSource()
            Dim cancel As Action(Of Stream, Stream) =
                Sub(input, output)
                    cancellation.Cancel()
                    ToUpper(input, output)
                End Sub
            Assert.ThrowsExactly(Of OperationCanceledException)(
                Sub() WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"a.xml", cancel}}, cancellation.Token))
        End Using
        Assert.IsFalse(IO.File.Exists(destination))
    End Sub

    ''' <summary>
    ''' 写しの変換: 変換が読む側を閉じても読み切りを確かめる、何も書かない変換は空の項目になる。目録より大きく展開される項目・大きさが目録と合わない項目は
    ''' InvalidDataException、フォルダの項目の変換は ArgumentException（書きかけを残さない）。
    ''' </summary>
    <TestMethod>
    Public Sub WriteCopyChecksTransformedEntries()
        Dim zip As String = CreateZip("a.zip", True, "a.xml", "b.xml", "docs/")
        Dim destination As String = Path.Combine(_folder, "copy.zip")
        Dim closing As Action(Of Stream, Stream) =
            Sub(input, output)
                Dim text As String
                Using reader As New StreamReader(input, New UTF8Encoding(False))
                    text = reader.ReadToEnd()
                End Using
                Dim bytes As Byte() = New UTF8Encoding(False).GetBytes(text.ToUpperInvariant())
                output.Write(bytes, 0, bytes.Length)
            End Sub
        Dim nothingWritten As Action(Of Stream, Stream) =
            Sub(input, output)
                input.CopyTo(Stream.Null)
            End Sub
        WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"a.xml", closing}, {"b.xml", nothingWritten}})
        Dim entries As Dictionary(Of String, String) = ReadEntries(destination)
        Assert.AreEqual(("中身: a.xml " & New String("x"c, 200)).ToUpperInvariant(), entries("a.xml"))
        Assert.AreEqual("", entries("b.xml"))
        Assert.AreEqual(0L, CatalogOf(destination).FindFile("b.xml").UncompressedSize)
        IO.File.Delete(destination)

        Assert.ThrowsExactly(Of ArgumentException)(
            Sub() WriteCopy(zip, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{"docs/", AddressOf ToUpper}}))
        Assert.IsFalse(IO.File.Exists(destination))

        ' 方式は Deflate で、目録の大きさは圧縮したデータの長さ（展開すると、1000 バイト・5 バイトになる）
        Dim bomb As Byte() = Deflate(New String("a"c, 1000))
        Dim mismatch As Byte() = Deflate("hello")
        Dim bad As String = WriteBytes("bad.zip", New RawZip().
            AddRaw(Encoding.UTF8.GetBytes("bomb.xml"), bomb, ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodDeflate).
            AddRaw(Encoding.UTF8.GetBytes("short.xml"), mismatch, ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodDeflate).Build())
        Assert.IsTrue(bomb.Length < 1000 AndAlso mismatch.Length <> 5)
        For Each name As String In {"bomb.xml", "short.xml"}
            Assert.ThrowsExactly(Of InvalidDataException)(
                Sub() WriteCopy(bad, destination, New Dictionary(Of String, Action(Of Stream, Stream)) From {{name, AddressOf ToUpper}}), name)
            Assert.IsFalse(IO.File.Exists(destination), name)
        Next
    End Sub

    ''' <summary>text を UTF-8 にして Deflate で圧縮したバイト列。</summary>
    Private Shared Function Deflate(text As String) As Byte()
        Using memory As New MemoryStream()
            Using deflater As New DeflateStream(memory, CompressionMode.Compress, True)
                Dim bytes As Byte() = Encoding.UTF8.GetBytes(text)
                deflater.Write(bytes, 0, bytes.Length)
            End Using
            Return memory.ToArray()
        End Using
    End Function

    ''' <summary>位置を変えられない、書くだけのストリーム（ZipArchive にデータ記述子を書かせる。位置は読める。.NET Framework の ZipArchive が読むため）。</summary>
    Private NotInheritable Class WriteOnlyStream
        Inherits Stream

        Private ReadOnly _inner As Stream

        Public Sub New(inner As Stream)
            _inner = inner
        End Sub

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property

        Public Overrides Property Position As Long
            Get
                Return _inner.Position
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Sub Flush()
            _inner.Flush()
        End Sub

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Throw New NotSupportedException()
        End Function

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            _inner.Write(buffer, offset, count)
        End Sub

    End Class

    ''' <summary>呼ばれたスレッドですぐに知らせる進み具合（<see cref="Progress(Of T)"/> は同期コンテキストに送るので使わない）。</summary>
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
