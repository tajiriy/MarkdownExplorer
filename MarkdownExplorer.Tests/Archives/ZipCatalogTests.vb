Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の目録の読み取り（02 §5.6。04 §15。M4-104）。</summary>
<TestClass>
Public Class ZipCatalogTests

    Private Shared ReadOnly ShiftJis As Encoding = Encoding.GetEncoding(932)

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

    ''' <summary>ZipArchive で zip を作る（names の末尾が / ならフォルダ。中身は名前の文字）。nameEncoding が Nothing なら .NET の既定〔ASCII でない名前は UTF-8 の印〕。</summary>
    Private Function MakeZip(nameEncoding As Encoding, ParamArray names As String()) As String
        Dim zip As String = Path.Combine(_folder, Guid.NewGuid().ToString("N") & ".zip")
        Using stream As New FileStream(zip, FileMode.CreateNew), archive As New ZipArchive(stream, ZipArchiveMode.Create, False, nameEncoding)
            For Each name As String In names
                Dim entry As ZipArchiveEntry = archive.CreateEntry(name)
                entry.LastWriteTime = New DateTimeOffset(2026, 12, 10, 9, 30, 0, TimeSpan.FromHours(9))
                If Not name.EndsWith("/", StringComparison.Ordinal) Then
                    Using writer As New StreamWriter(entry.Open())
                        writer.Write(name)
                    End Using
                End If
            Next
        End Using
        Return zip
    End Function

    ''' <summary>source を写し、offset から values を書いたもの。</summary>
    Private Shared Function Patched(source As Byte(), offset As Integer, ParamArray values As Byte()) As Byte()
        Dim result As Byte() = CType(source.Clone(), Byte())
        Buffer.BlockCopy(values, 0, result, offset, values.Length)
        Return result
    End Function

    Private Shared Function ReadBytes(bytes As Byte()) As ZipCatalog
        Using stream As New MemoryStream(bytes)
            Return ZipCatalog.Read(stream, ShiftJis)
        End Using
    End Function

    Private Shared Function Names(contents As FolderContents) As String()
        Return contents.Entries.Select(Function(entry) entry.Name).ToArray()
    End Function

    Private Shared Function Root(zip As String) As ArchivePath
        Return ArchivePath.Create(zip, "")
    End Function

    ''' <summary>.NET が作った zip（日本語の名前は UTF-8 の印付き）の目録を読み、根の一覧はフォルダが先で名前の順、大きさは展開後の大きさ。</summary>
    <TestMethod>
    Public Sub ReadsZipCreatedByDotNet()
        Dim zip As String = MakeZip(Nothing, "説明.txt", "docs/", "docs/仕様.md", "a.txt")
        Dim catalog As ZipCatalog = ZipCatalog.Read(zip, ShiftJis)

        Assert.AreEqual(4, catalog.Entries.Count)
        Assert.IsFalse(catalog.IsZip64)
        Assert.AreEqual(0, catalog.UnlistedCount)
        Dim rootList As FolderContents = catalog.ListFolder(Root(zip))
        CollectionAssert.AreEqual({"docs", "a.txt", "説明.txt"}, Names(rootList))
        Assert.AreEqual(zip, rootList.Path)
        Assert.IsTrue(rootList.Entries(0).IsDirectory)
        Assert.AreEqual(CLng(Encoding.UTF8.GetByteCount("説明.txt")), rootList.Entries(2).Size)
        Dim docs As FolderContents = catalog.ListFolder(ArchivePath.Create(zip, "docs"))
        CollectionAssert.AreEqual({"仕様.md"}, Names(docs))
        Assert.AreEqual(zip & "\docs", docs.Path)
        Assert.AreEqual(New DateTime(2026, 12, 10, 9, 30, 0, DateTimeKind.Local).ToUniversalTime(), docs.Entries(0).LastWriteTimeUtc)
    End Sub

    ''' <summary>UTF-8 の印のない名前は渡したエンコーディング（Shift_JIS）で、印のある名前は UTF-8 で読む。</summary>
    <TestMethod>
    Public Sub ReadsLegacyNamesWithGivenEncoding()
        Dim zip As String = MakeZip(ShiftJis, "日本語/ソース.txt", "表.md")
        Dim catalog As ZipCatalog = ZipCatalog.Read(zip, ShiftJis)
        Assert.IsTrue(catalog.Entries.All(Function(entry) (entry.Flags And ZipEntryInfo.FlagUtf8) = 0))
        CollectionAssert.AreEqual({"日本語", "表.md"}, Names(catalog.ListFolder(Root(zip))))
        ' 「ソ」の 2 バイト目は \（0x5C）。区切りとみなさない
        CollectionAssert.AreEqual({"ソース.txt"}, Names(catalog.ListFolder(ArchivePath.Create(zip, "日本語"))))

        Dim mixed As Byte() = New RawZip().AddRaw(ShiftJis.GetBytes("表.md"), New Byte() {}, 0, 0).Add("中.md").Build()
        CollectionAssert.AreEqual({"中.md", "表.md"}, ReadBytes(mixed).Entries.Select(Function(entry) entry.Name).OrderBy(Function(name) name, StringComparer.Ordinal).ToArray())
    End Sub

    ''' <summary>目録に項目のないフォルダを補い、その更新日時は配下の新しいもの。</summary>
    <TestMethod>
    Public Sub AddsImplicitFolders()
        Dim older As Integer = &H5A2A ' 2025-01-10
        Dim newer As Integer = &H5A4A ' 2025-02-10
        Dim catalog As ZipCatalog = ReadBytes(New RawZip().Add("docs/a.md", dosDate:=older).Add("docs/sub/b.md", dosDate:=newer).Build())
        Dim zip As String = "C:\x\a.zip"
        Dim rootList As FolderContents = catalog.ListFolder(Root(zip))
        CollectionAssert.AreEqual({"docs"}, Names(rootList))
        Assert.AreEqual(New DateTime(2025, 2, 10, 12, 0, 0, DateTimeKind.Local).ToUniversalTime(), rootList.Entries(0).LastWriteTimeUtc)
        CollectionAssert.AreEqual({"sub", "a.md"}, Names(catalog.ListFolder(ArchivePath.Create(zip, "docs"))))
        Assert.IsTrue(catalog.FolderExists("docs/sub"))
        Assert.IsTrue(catalog.FolderExists(""))
        Assert.IsFalse(catalog.FolderExists("docs/a.md"))
        Assert.IsNotNull(catalog.FindFile("DOCS/SUB/B.MD"))
        Assert.IsNull(catalog.FindFile("docs"))
        Assert.IsNull(catalog.ListFolder(ArchivePath.Create(zip, "docs/a.md")))
        Assert.IsNull(catalog.ListFolder(ArchivePath.Create(zip, "none")))
    End Sub

    ''' <summary>大文字小文字だけが違うフォルダは、先に出てきた名前にまとめる。\ の区切りも / とみなす。</summary>
    <TestMethod>
    Public Sub MergesFoldersDifferingInCase()
        Dim catalog As ZipCatalog = ReadBytes(New RawZip().Add("A/x.txt").Add("a/y.txt").Add("b\c\d.txt").Build())
        Dim zip As String = "C:\x\a.zip"
        CollectionAssert.AreEqual({"A", "b"}, Names(catalog.ListFolder(Root(zip))))
        CollectionAssert.AreEqual({"x.txt", "y.txt"}, Names(catalog.ListFolder(ArchivePath.Create(zip, "a"))))
        CollectionAssert.AreEqual({"d.txt"}, Names(catalog.ListFolder(ArchivePath.Create(zip, "b/c"))))
        Assert.AreEqual("b/c/d.txt", catalog.Entries(2).Name)
    End Sub

    ''' <summary>zip の外へ出るパス・使えない文字の名前・同じパスの 2 つ目・フォルダと同じ名前のファイルは一覧に出さない（目録には残す）。</summary>
    <TestMethod>
    Public Sub LeavesUnsafeAndDuplicateNamesUnlisted()
        Dim catalog As ZipCatalog = ReadBytes(New RawZip().
            Add("../evil.txt").Add("/abs.txt").Add("C:/drive.txt").Add("a<b.txt").Add("ok/../../x.txt").
            Add("same.txt").Add("SAME.txt").
            Add("d").Add("d/inner.txt").
            Add("CON.txt").Add("trail.").Build())
        Assert.AreEqual(11, catalog.Entries.Count)
        Assert.AreEqual(7, catalog.UnlistedCount)
        CollectionAssert.AreEqual({"d", "CON.txt", "same.txt", "trail."}, Names(catalog.ListFolder(Root("C:\x\a.zip"))))
    End Sub

    ''' <summary>同じ名前のファイルとフォルダは、並びの順によらずフォルダを出す（配下のないフォルダの項目でも）。</summary>
    <TestMethod>
    Public Sub PrefersFolderOverFileWithSameName()
        Dim catalog As ZipCatalog = ReadBytes(New RawZip().Add("e").Add("E/").Add("f/").Add("f").Build())
        Assert.AreEqual(2, catalog.UnlistedCount)
        Dim contents As FolderContents = catalog.ListFolder(Root("C:\x\a.zip"))
        CollectionAssert.AreEqual({"e", "f"}, Names(contents))
        Assert.IsTrue(contents.Entries.All(Function(entry) entry.IsDirectory))
        Assert.IsTrue(catalog.FolderExists("e"))
        Assert.IsNull(catalog.FindFile("f"))
    End Sub

    ''' <summary>フラグ・方式・暗号化・データ記述子・外部属性を読む。</summary>
    <TestMethod>
    Public Sub ReadsFlagsAndMethod()
        Dim catalog As ZipCatalog = ReadBytes(New RawZip().
            Add("plain.txt", "abc").
            Add("secret.txt", "xyz", flags:=ZipEntryInfo.FlagEncrypted).
            Add("deflate64.bin", "123", method:=9).Build())
        Dim plain As ZipEntryInfo = catalog.Entries(0)
        Assert.IsFalse(plain.IsEncrypted)
        Assert.IsTrue(plain.IsSupportedMethod)
        Assert.AreEqual(Crc32.Compute(Encoding.UTF8.GetBytes("abc")), plain.Crc32)
        Assert.AreEqual(3L, plain.CompressedSize)
        Assert.AreEqual(0L, plain.LocalHeaderOffset)
        Assert.IsTrue(catalog.Entries(1).IsEncrypted)
        Assert.IsFalse(catalog.Entries(2).IsSupportedMethod)
    End Sub

    ''' <summary>空の zip（終わりの印だけ）と、zip のコメント。</summary>
    <TestMethod>
    Public Sub ReadsEmptyZipAndComment()
        Dim empty As ZipCatalog = ReadBytes(New RawZip().Build())
        Assert.AreEqual(0, empty.Entries.Count)
        Assert.AreEqual(0, empty.ListFolder(Root("C:\x\a.zip")).Entries.Count)

        Dim commentBytes As Byte() = Encoding.ASCII.GetBytes("comment with PK" & ChrW(5) & ChrW(6) & " inside")
        Dim withComment As ZipCatalog = ReadBytes(New RawZip() With {.Comment = commentBytes}.Add("a.txt").Build())
        Assert.AreEqual(1, withComment.Entries.Count)
        CollectionAssert.AreEqual(commentBytes, withComment.Comment)
    End Sub

    ''' <summary>zip64 の終わりの印と項目の拡張を読む。</summary>
    <TestMethod>
    Public Sub ReadsZip64()
        Dim catalog As ZipCatalog = ReadBytes(New RawZip() With {.Zip64 = True}.Add("a.txt", "hello").Add("b/c.txt", "world!").Build())
        Assert.IsTrue(catalog.IsZip64)
        Assert.AreEqual(2, catalog.Entries.Count)
        Assert.IsTrue(catalog.Entries(1).UsesZip64)
        Assert.AreEqual(6L, catalog.Entries(1).UncompressedSize)
        Assert.IsTrue(catalog.Entries(1).LocalHeaderOffset > 0)
        CollectionAssert.AreEqual({"b", "a.txt"}, Names(catalog.ListFolder(Root("C:\x\a.zip"))))
    End Sub

    ''' <summary>形の違う zip（zip でない・途中で切れた・目録の位置が違う・目録の印が違う）は InvalidDataException。</summary>
    <TestMethod>
    Public Sub RejectsMalformedZips()
        Dim good As Byte() = New RawZip().Add("a.txt", "hello").Add("b.txt", "world").Build()
        Dim cases As New List(Of Byte())()
        cases.Add(Encoding.UTF8.GetBytes("これは zip ではありません。これは zip ではありません。"))
        cases.Add(good.Take(good.Length - 10).ToArray())
        Dim badOffset As Byte() = CType(good.Clone(), Byte())
        badOffset(badOffset.Length - 6) = &HFF ' 目録の位置の下位バイト（範囲の外へ）
        cases.Add(badOffset)
        Dim badSignature As Byte() = CType(good.Clone(), Byte())
        Dim centralOffset As Integer = CInt(ZipCatalog.UInt32At(good, good.Length - 6))
        badSignature(centralOffset) = &H0
        cases.Add(badSignature)
        cases.Add(New Byte() {&H50, &H4B})
        ' 2 つ目の項目が 1 つ目と同じ位置を指す（重なった項目）
        Dim overlapping As Byte() = CType(good.Clone(), Byte())
        Dim secondRecord As Integer = centralOffset + 46 + "a.txt".Length
        For index As Integer = 0 To 3
            overlapping(secondRecord + 42 + index) = 0
        Next
        cases.Add(overlapping)
        Dim endOffset As Integer = good.Length - 22
        cases.Add(Patched(good, endOffset + 4, 1, 0)) ' 分割された zip（ディスク番号が 0 でない）
        cases.Add(Patched(good, endOffset + 8, 3, 0, 3, 0)) ' 項目の数が目録より多い
        cases.Add(Patched(good, endOffset + 12, &HFF, &HFF, &HFF, &HFF)) ' zip64 の値なのに zip64 の印がない
        cases.Add(Patched(good, endOffset + 16, CByte((centralOffset + 10) And &HFF), CByte((centralOffset + 10) >> 8))) ' 目録が終わりの印に食い込む
        cases.Add(Patched(good, centralOffset + 20, &HFF, &HFF, &HFF, &HFF)) ' 項目の大きさが zip64 の値なのに zip64 の拡張がない
        cases.Add(Patched(good, centralOffset + 28, &HFF, &HFF)) ' 名前が目録の外へはみ出す
        cases.Add(Patched(good, centralOffset + 30, &HFF, &HFF)) ' 拡張が目録の外へはみ出す
        ' zip64 の zip の壊れ方
        Dim zip64 As Byte() = New RawZip() With {.Zip64 = True}.Add("a.txt", "hello").Add("b.txt", "world").Build()
        Dim locator As Integer = zip64.Length - 22 - 20
        Dim zip64End As Integer = CInt(ZipCatalog.Int64At(zip64, locator + 8))
        Dim zip64Central As Integer = CInt(ZipCatalog.Int64At(zip64, zip64End + 48))
        cases.Add(Patched(zip64, locator + 8, &HFF, &HFF, &HFF, &H7F)) ' zip64 の終わりの印の位置が範囲の外
        cases.Add(Patched(zip64, zip64End, 0)) ' zip64 の終わりの印の署名が違う
        cases.Add(Patched(zip64, zip64End + 16, &HFF, &HFF, &HFF, &HFF)) ' ディスク番号が 0xFFFFFFFF
        cases.Add(Patched(zip64, zip64End + 20, &HFF, &HFF, &HFF, &HFF)) ' 目録のディスク番号が 0xFFFFFFFF
        cases.Add(Patched(Patched(zip64, zip64End + 24, &H80, &H84, &H1E), zip64End + 32, &H80, &H84, &H1E)) ' 項目の数が上限（100 万）を超える
        cases.Add(Patched(zip64, zip64End + 40, 0, 0, 0, &H12)) ' 目録の大きさが上限（256MB）を超える
        cases.Add(Patched(zip64, zip64Central + 46 + "a.txt".Length + 2, 8)) ' 項目の zip64 の拡張が短い
        cases.Add(Patched(zip64, zip64Central + 46 + "a.txt".Length, 9)) ' 項目の zip64 の拡張がない（別の拡張になっている）
        For Each bytes As Byte() In cases
            Assert.ThrowsExactly(Of InvalidDataException)(Sub() ReadBytes(bytes))
        Next
    End Sub

    ''' <summary>終わりの印の件数の欄より多く項目がある zip（zip64 なしで 65,536 個以上を書いたもの・細工したもの）は、残りの項目も読む（B-ZP-01）。zip64 は件数を信じて、余りがあれば断る。</summary>
    <TestMethod>
    Public Sub ReadsEntriesBeyondDeclaredCount()
        Dim good As Byte() = New RawZip().Add("a.txt", "hello").Add("b.txt", "world").Add("c.txt", "!").Build()
        Dim endOffset As Integer = good.Length - 22
        ' 件数の欄を 1 にする（ディスク上・全体の 2 か所）。中央ディレクトリの大きさは変えない
        Dim catalog As ZipCatalog = ReadBytes(Patched(good, endOffset + 8, 1, 0, 1, 0))
        Assert.AreEqual(3, catalog.Entries.Count)
        CollectionAssert.AreEqual({"a.txt", "b.txt", "c.txt"}, Names(catalog.ListFolder(Root("C:\x\a.zip"))))

        Dim zip64 As Byte() = New RawZip() With {.Zip64 = True}.Add("a.txt", "hello").Add("b.txt", "world").Build()
        Dim locator As Integer = zip64.Length - 22 - 20
        Dim zip64End As Integer = CInt(ZipCatalog.Int64At(zip64, locator + 8))
        Dim shortened As Byte() = Patched(Patched(zip64, zip64End + 24, 1), zip64End + 32, 1)
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() ReadBytes(shortened))
    End Sub

    ''' <summary>展開後の大きさがあり得ない値の項目（Deflate で圧縮後の 1032 倍超・Stored で圧縮後より大きい）は、壊れた zip として断る（B-ZP-06）。</summary>
    <TestMethod>
    Public Sub RejectsImplausibleSizes()
        Dim good As Byte() = New RawZip().Add("a.txt", "hello").Build()
        Dim endOffset As Integer = good.Length - 22
        Dim centralOffset As Integer = CInt(ZipCatalog.UInt32At(good, endOffset + 16))
        Dim huge As Byte() = Patched(good, centralOffset + 24, &HFF, &HFF, &HFF, &H7F)
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() ReadBytes(huge)) ' Stored なのに圧縮後より大きい
        Dim deflated As Byte() = Patched(huge, centralOffset + 10, 8, 0)
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() ReadBytes(deflated))
        Assert.IsTrue(ZipCatalog.IsPlausibleSize(8, 100, 100000))
        Assert.IsFalse(ZipCatalog.IsPlausibleSize(8, 100, 1000000))
        Assert.IsFalse(ZipCatalog.IsPlausibleSize(99, 1, Long.MaxValue))
        Assert.IsTrue(ZipCatalog.IsPlausibleSize(99, 1, 1L << 30))
    End Sub

    ''' <summary>長すぎる・深すぎる・要素が長すぎるパスは一覧に出さない（S-30）。ふつうの深さは出す。</summary>
    <TestMethod>
    Public Sub LeavesTooLongOrTooDeepPathsUnlisted()
        Dim deep As String = String.Join("/", Enumerable.Repeat("d", ZipCatalog.MaxDepth)) & "/f.txt"
        Dim fine As String = String.Join("/", Enumerable.Repeat("d", 20)) & "/f.txt"
        Dim longSegment As String = New String("x"c, 256) & "/f.txt"
        Dim longPath As String = String.Join("/", Enumerable.Repeat(New String("y"c, 200), 170)) & "/f.txt"
        Dim bytes As Byte() = New RawZip().Add(fine).Add(deep).Add(longSegment).Add(longPath).Add("ok.txt").Build()
        Dim catalog As ZipCatalog = ReadBytes(bytes)
        Assert.AreEqual(5, catalog.Entries.Count)
        Assert.AreEqual(3, catalog.UnlistedCount)
        Assert.IsNotNull(catalog.FindFile(fine))
        Assert.IsNotNull(catalog.FindFile("ok.txt"))
        Assert.IsNull(catalog.FindFile(deep))
        Assert.IsFalse(catalog.FolderExists(New String("x"c, 256)))
    End Sub

    ''' <summary>目録の指紋は、同じ zip では同じで、目録・コメントが変わると変わる（中身のデータだけでは変わらない）。</summary>
    <TestMethod>
    Public Sub FingerprintFollowsCentralDirectory()
        Dim zip As Byte() = New RawZip().Add("a.txt", "hello").Build()
        Dim first As String = ReadBytes(zip).Fingerprint
        Assert.AreEqual(64, first.Length)
        Assert.AreEqual(first, ReadBytes(CType(zip.Clone(), Byte())).Fingerprint)
        Assert.AreNotEqual(first, ReadBytes(New RawZip().Add("b.txt", "hello").Build()).Fingerprint)
        Assert.AreNotEqual(first, ReadBytes(New RawZip() With {.Comment = New Byte() {65}}.Add("a.txt", "hello").Build()).Fingerprint)
        Dim dataChanged As Byte() = CType(zip.Clone(), Byte())
        dataChanged(30 + "a.txt".Length) = CByte(AscW("j"c))
        Assert.AreEqual(first, ReadBytes(dataChanged).Fingerprint)
    End Sub

    ''' <summary>中のパスとその配下の項目（大文字小文字を区別しない。名前の前の一致だけでは含めない）。</summary>
    <TestMethod>
    Public Sub ListsEntriesUnderPath()
        Dim catalog As ZipCatalog = ReadBytes(New RawZip().Add("docs/").Add("docs/a.md").Add("DOCS/b.md").Add("docs2/c.md").Add("x.txt").Build())
        CollectionAssert.AreEqual({"docs/", "docs/a.md", "DOCS/b.md"}, catalog.EntriesUnder("docs").Select(Function(entry) entry.Name).ToArray())
        CollectionAssert.AreEqual({"x.txt"}, catalog.EntriesUnder("X.TXT").Select(Function(entry) entry.Name).ToArray())
        Assert.AreEqual(5, catalog.EntriesUnder("").Count)
    End Sub

    ''' <summary>DOS の日時（形の違う値は 1980-01-01）。</summary>
    <TestMethod>
    Public Sub ConvertsDosDateTime()
        Assert.AreEqual(New DateTime(2025, 1, 10, 12, 0, 0, DateTimeKind.Local), ZipCatalog.DosToDateTime(&H6000, &H5A2A))
        Assert.AreEqual(New DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Local), ZipCatalog.DosToDateTime(0, 0))
        Assert.AreEqual(New DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Local), ZipCatalog.DosToDateTime(&HFFFF, &H5A2A))
    End Sub

    ''' <summary>CRC-32 の既知の値。</summary>
    <TestMethod>
    Public Sub ComputesCrc32()
        Assert.AreEqual(&HCBF43926UI, Crc32.Compute(Encoding.ASCII.GetBytes("123456789")))
        Assert.AreEqual(0UI, Crc32.Compute(New Byte() {}))
        Dim crc As New Crc32()
        Dim bytes As Byte() = Encoding.ASCII.GetBytes("123456789")
        crc.Append(bytes, 0, 4)
        crc.Append(bytes, 4, 5)
        Assert.AreEqual(&HCBF43926UI, crc.Value)
    End Sub

End Class
