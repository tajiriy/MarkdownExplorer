Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>簡易編集のための読み書き（02 §7.7、04 §7.4。M4-48）。一時フォルダの中のファイルだけを使う。</summary>
<TestClass>
Public Class EditableFileTests

    ''' <summary>項目の情報は実際のファイルから読み、指定したパスだけ属性を足す（リパースポイントの再現）。</summary>
    Private NotInheritable Class EntryReader
        Implements IFileEntryReader

        Public ReadOnly ExtraAttributes As New Dictionary(Of String, FileAttributes)(StringComparer.OrdinalIgnoreCase)

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            If Directory.Exists(path) Then Return New FileEntry(IO.Path.GetFileName(path), FileAttributes.Directory, 0, DateTime.MinValue)
            Dim info As New FileInfo(path)
            If Not info.Exists Then Throw New FileNotFoundException("ない", path)
            Dim extra As FileAttributes = 0
            ExtraAttributes.TryGetValue(path, extra)
            Return New FileEntry(info.Name, info.Attributes Or extra, info.Length, info.LastWriteTimeUtc)
        End Function

    End Class

    Private _folder As String
    Private _entries As EntryReader

    <TestInitialize>
    Public Sub Initialize()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
        _entries = New EntryReader()
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        If Directory.Exists(_folder) Then
            For Each file As String In Directory.GetFiles(_folder, "*", SearchOption.AllDirectories)
                IO.File.SetAttributes(file, FileAttributes.Normal)
            Next
            Directory.Delete(_folder, True)
        End If
    End Sub

    Private Function WriteFile(name As String, bytes As Byte()) As String
        Dim path As String = IO.Path.Combine(_folder, name)
        File.WriteAllBytes(path, bytes)
        Return path
    End Function

    Private Shared Function Concat(a As Byte(), b As Byte()) As Byte()
        Dim result(a.Length + b.Length - 1) As Byte
        Buffer.BlockCopy(a, 0, result, 0, a.Length)
        Buffer.BlockCopy(b, 0, result, a.Length, b.Length)
        Return result
    End Function

    Private Shared ReadOnly Sample As String = "# 見出し" & vbCrLf & vbCrLf & "本文 1,280 件" & vbLf & "😀 絵文字" & vbCrLf

    ''' <summary>書き戻せる文字コードは、読んで、同じ文字コードで書き戻すと元のバイト列になる（改行は読んだまま）。</summary>
    <TestMethod>
    Public Sub ReadsAndEncodesEachWritableEncoding()
        Dim cases As New List(Of Tuple(Of TextEncodingKind, Byte(), String)) From {
            Tuple.Create(TextEncodingKind.Utf8, New UTF8Encoding(False).GetBytes(Sample), Sample),
            Tuple.Create(TextEncodingKind.Utf8Bom, Concat(New Byte() {&HEF, &HBB, &HBF}, New UTF8Encoding(False).GetBytes(Sample)), Sample),
            Tuple.Create(TextEncodingKind.Utf16LittleEndian, Concat(New Byte() {&HFF, &HFE}, New UnicodeEncoding(False, False).GetBytes(Sample)), Sample),
            Tuple.Create(TextEncodingKind.Utf16BigEndian, Concat(New Byte() {&HFE, &HFF}, New UnicodeEncoding(True, False).GetBytes(Sample)), Sample),
            Tuple.Create(TextEncodingKind.ShiftJis, Encoding.GetEncoding(932).GetBytes("日本語の文書" & vbCrLf & "２行目"), "日本語の文書" & vbCrLf & "２行目"),
            Tuple.Create(TextEncodingKind.Utf8, New Byte() {}, "")}
        For Each item As Tuple(Of TextEncodingKind, Byte(), String) In cases
            Dim path As String = WriteFile(item.Item1.ToString() & ".md", item.Item2)
            Dim read As EditableRead = EditableFile.Read(path, _entries)
            Assert.AreEqual(EditableReadKind.Read, read.Kind, item.Item1.ToString())
            Assert.AreEqual(item.Item1, read.Encoding, item.Item1.ToString())
            Assert.AreEqual(item.Item3, read.Text, item.Item1.ToString())
            Assert.AreEqual(CLng(item.Item2.Length), read.Size)
            Assert.AreEqual(FileStamp.FromBytes(item.Item2), read.Stamp)
            CollectionAssert.AreEqual(item.Item2, EditableFile.Encode(read.Text, read.Encoding).Bytes, item.Item1.ToString())
        Next
    End Sub

    ''' <summary>中身の印は、大きさと SHA-256 で比べる（同じ大きさでも中身が違えば違う）。</summary>
    <TestMethod>
    Public Sub StampsByContent()
        Dim a As FileStamp = FileStamp.FromBytes(Encoding.UTF8.GetBytes("abc"))
        Assert.AreEqual(a, FileStamp.FromBytes(Encoding.UTF8.GetBytes("abc")))
        Assert.AreNotEqual(a, FileStamp.FromBytes(Encoding.UTF8.GetBytes("abd")))
        Assert.AreEqual(3L, a.Size)
        Assert.AreEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", a.Hash)
        Assert.AreNotEqual(a, New FileStamp())
    End Sub

    ''' <summary>そのままの形で書き戻せないものは編集させない（置換文字で読んだもの・Shift_JIS の重複した文字・UTF-16 の対のないサロゲート・読み取り専用）。</summary>
    <TestMethod>
    Public Sub RefusesFilesThatCannotRoundTrip()
        ' UTF-8 でも Shift_JIS でもない（置換文字で読む。0x81 の後の 0x20 は、どちらでも正しくない）
        Dim broken As EditableRead = EditableFile.Read(WriteFile("broken.md", New Byte() {&H41, &H81, &H20, &H42}), _entries)
        Assert.AreEqual(EditableReadKind.Unsupported, broken.Kind)
        Assert.IsNull(broken.Text)
        ' BOM 付きの UTF-8 の中に読めないバイト（置換文字で読む）
        Assert.AreEqual(EditableReadKind.Unsupported, EditableFile.Read(WriteFile("bom.md", New Byte() {&HEF, &HBB, &HBF, &H41, &H81, &H20, &H42}), _entries).Kind)
        ' Shift_JIS の NEC 選定 IBM 拡張文字（0xED40）は、書き戻すと IBM 拡張文字（0xFA5C）になる
        Assert.AreEqual(EditableReadKind.Unsupported, EditableFile.Read(WriteFile("nec.md", New Byte() {&H82, &HA0, &HED, &H40}), _entries).Kind)
        ' UTF-16 の対のないサロゲート
        Assert.AreEqual(EditableReadKind.Unsupported, EditableFile.Read(WriteFile("surrogate.md", New Byte() {&HFF, &HFE, &H3D, &HD8, &H41, &H0}), _entries).Kind)
        ' 文字ではない（BOM のない UTF-16 を含む）・フォルダ
        Assert.AreEqual(EditableReadKind.NotText, EditableFile.Read(WriteFile("binary.md", New Byte() {&H41, &H0, &H42, &H0}), _entries).Kind)
        Assert.AreEqual(EditableReadKind.NotFile, EditableFile.Read(_folder, _entries).Kind)
        ' 読み取り専用
        Dim locked As String = WriteFile("locked.md", Encoding.UTF8.GetBytes("元"))
        File.SetAttributes(locked, FileAttributes.ReadOnly)
        Dim lockedRead As EditableRead = EditableFile.Read(locked, _entries)
        Assert.AreEqual(EditableReadKind.ReadOnly, lockedRead.Kind)
        StringAssert.Contains(EditableFile.RefusalText(lockedRead), "読み取り専用")
        Assert.IsNotNull(EditableFile.RefusalText(broken))
    End Sub

    ''' <summary>10MB を超えるものは読まない。</summary>
    <TestMethod>
    Public Sub RefusesLargeFiles()
        Dim path As String = WriteFile("large.md", New Byte(CInt(EditableFile.MaxBytes)) {})
        Dim read As EditableRead = EditableFile.Read(path, _entries)
        Assert.AreEqual(EditableReadKind.TooLarge, read.Kind)
        Assert.AreEqual(EditableFile.MaxBytes + 1, read.Size)
        StringAssert.Contains(EditableFile.RefusalText(read), "10 MB")
    End Sub

    ''' <summary>Shift_JIS で表せない文字は、バイト列を作らず、最初のその文字と位置を返す（サロゲートペアは 2 つで 1 文字）。</summary>
    <TestMethod>
    Public Sub ReportsUnrepresentableCharacters()
        Dim emoji As EncodedText = EditableFile.Encode("日本語😀と♥", TextEncodingKind.ShiftJis)
        Assert.IsNull(emoji.Bytes)
        Assert.AreEqual(3, emoji.UnrepresentableIndex)
        Assert.AreEqual("😀", emoji.Unrepresentable)
        Dim heart As EncodedText = EditableFile.Encode("ab♥", TextEncodingKind.ShiftJis)
        Assert.AreEqual(2, heart.UnrepresentableIndex)
        Assert.AreEqual("♥", heart.Unrepresentable)
        StringAssert.Contains(EditableFile.UnrepresentableText(heart, TextEncodingKind.ShiftJis), "Shift_JIS")
        ' 表せるときは位置は -1
        Assert.AreEqual(-1, EditableFile.Encode("日本語", TextEncodingKind.ShiftJis).UnrepresentableIndex)
        ' UTF-8 でも対のないサロゲートは表せない
        Assert.IsNull(EditableFile.Encode("a" & ChrW(&HD83D) & "b", TextEncodingKind.Utf8).Bytes)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() EditableFile.Encode("a", TextEncodingKind.Utf8WithReplacement))
    End Sub

    ''' <summary>保存は、一時ファイルに書いてから置き換え、一時ファイルを残さず、書いたバイト列の印を返す。</summary>
    <TestMethod>
    Public Sub WritesByReplacing()
        Dim path As String = WriteFile("a.md", Encoding.UTF8.GetBytes("長い元の文書の中身です"))
        Dim read As EditableRead = EditableFile.Read(path, _entries)
        Dim bytes As Byte() = Encoding.UTF8.GetBytes("短い")
        Dim written As EditableWrite = EditableFile.Write(path, bytes, _entries, read.Stamp, force:=False, resolveTarget:=Nothing)
        Assert.AreEqual(EditableWriteOutcome.Saved, written.Outcome)
        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path))
        Assert.AreEqual(FileStamp.FromBytes(bytes), written.Stamp)
        Assert.AreEqual(1, Directory.GetFiles(_folder).Length)
        ' 続けて、保存した印で保存できる
        Assert.AreEqual(EditableWriteOutcome.Saved, EditableFile.Write(path, Encoding.UTF8.GetBytes("次"), _entries, written.Stamp, False, Nothing).Outcome)
    End Sub

    ''' <summary>リパースポイントのファイルは、Platform が求めた最後のパス（リンク先）で置き換える（リンクの側のパスは置き換えない）。</summary>
    <TestMethod>
    Public Sub WritesLinkTargets()
        Dim link As String = WriteFile("link.md", Encoding.UTF8.GetBytes("リンク"))
        Directory.CreateDirectory(Path.Combine(_folder, "real"))
        Dim target As String = WriteFile(Path.Combine("real", "target.md"), Encoding.UTF8.GetBytes("リンク"))
        _entries.ExtraAttributes(link) = FileAttributes.ReparsePoint
        Dim read As EditableRead = EditableFile.Read(link, _entries)
        Dim asked As New List(Of String)()
        Dim written As EditableWrite = EditableFile.Write(link, Encoding.UTF8.GetBytes("直した"), _entries, read.Stamp, False,
                                                          Function(p)
                                                              asked.Add(p)
                                                              Return target
                                                          End Function)
        Assert.AreEqual(EditableWriteOutcome.Saved, written.Outcome)
        CollectionAssert.AreEqual({link}, asked)
        Assert.AreEqual("直した", File.ReadAllText(target, Encoding.UTF8))
        Assert.AreEqual("リンク", File.ReadAllText(link, Encoding.UTF8))
        ' 求められなければ、そのパスで置き換える
        Dim plain As EditableWrite = EditableFile.Write(link, Encoding.UTF8.GetBytes("そのまま"), _entries, read.Stamp, False, Function(p) Nothing)
        Assert.AreEqual(EditableWriteOutcome.Saved, plain.Outcome)
        Assert.AreEqual("そのまま", File.ReadAllText(link, Encoding.UTF8))
    End Sub

    ''' <summary>読んだ後に中身が変わっていたら（大きさ・更新日時が同じでも）、書かない。上書きを選んだら書く。</summary>
    <TestMethod>
    Public Sub DoesNotOverwriteChangedFiles()
        Dim path As String = WriteFile("a.md", Encoding.UTF8.GetBytes("元の中身"))
        Dim read As EditableRead = EditableFile.Read(path, _entries)
        Dim time As DateTime = File.GetLastWriteTimeUtc(path)
        ' 同じ大きさ・同じ更新日時で中身だけ違う（NAS の属性のキャッシュ・FAT の 2 秒の細かさで見落とす形）
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("別の中身"))
        File.SetLastWriteTimeUtc(path, time)
        Dim refused As EditableWrite = EditableFile.Write(path, Encoding.UTF8.GetBytes("直した"), _entries, read.Stamp, False, Nothing)
        Assert.AreEqual(EditableWriteOutcome.Changed, refused.Outcome)
        Assert.AreEqual("別の中身", File.ReadAllText(path, Encoding.UTF8))
        Assert.AreEqual(EditableWriteOutcome.Saved, EditableFile.Write(path, Encoding.UTF8.GetBytes("直した"), _entries, read.Stamp, True, Nothing).Outcome)
        Assert.AreEqual("直した", File.ReadAllText(path, Encoding.UTF8))
    End Sub

    ''' <summary>消されたファイルは作り直さない（保存し直すを選んだら作る）。読み取り専用のファイルには書けない（例外を投げ、中身は変えない）。</summary>
    <TestMethod>
    Public Sub HandlesMissingAndReadOnlyFiles()
        Dim path As String = WriteFile("a.md", Encoding.UTF8.GetBytes("元"))
        Dim read As EditableRead = EditableFile.Read(path, _entries)
        File.Delete(path)
        Assert.AreEqual(EditableWriteOutcome.Missing, EditableFile.Write(path, Encoding.UTF8.GetBytes("x"), _entries, read.Stamp, False, Nothing).Outcome)
        Assert.IsFalse(File.Exists(path))
        Assert.AreEqual(EditableWriteOutcome.Saved, EditableFile.Write(path, Encoding.UTF8.GetBytes("x"), _entries, read.Stamp, True, Nothing).Outcome)
        Assert.AreEqual("x", File.ReadAllText(path, Encoding.UTF8))
        Dim locked As String = WriteFile("b.md", Encoding.UTF8.GetBytes("元"))
        Dim lockedRead As EditableRead = EditableFile.Read(locked, _entries)
        File.SetAttributes(locked, FileAttributes.ReadOnly)
        Assert.ThrowsExactly(Of UnauthorizedAccessException)(Sub() EditableFile.Write(locked, Encoding.UTF8.GetBytes("x"), _entries, lockedRead.Stamp, False, Nothing))
        Assert.AreEqual("元", File.ReadAllText(locked, Encoding.UTF8))
        Assert.AreEqual(2, Directory.GetFiles(_folder).Length)
    End Sub

End Class
