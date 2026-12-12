Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>スタイルエディタのファイルの読み書き（02 §7.8.1・04 §7.5。M4-140・M4-141）。一時フォルダの中のファイルだけを使う。</summary>
<TestClass>
Public Class StyleEditorFileTests

    ''' <summary>項目の情報は実際のファイルから読む。</summary>
    Private NotInheritable Class EntryReader
        Implements IFileEntryReader

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            If Directory.Exists(path) Then Return New FileEntry(IO.Path.GetFileName(path), FileAttributes.Directory, 0, DateTime.MinValue)
            Dim info As New FileInfo(path)
            If Not info.Exists Then Throw New FileNotFoundException("ない", path)
            Return New FileEntry(info.Name, info.Attributes, info.Length, info.LastWriteTimeUtc)
        End Function

    End Class

    Private Const BeginMark As String = "/* " & StyleEditorSheet.BeginToken & " */"
    Private Const EndMark As String = "/* " & StyleEditorSheet.EndToken & " */"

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

    Private Shared Function Utf8Bom(text As String) As Byte()
        Return New UTF8Encoding(True).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray()
    End Function

    Private Shared Function Item(id As String) As StyleEditorItem
        Dim found As StyleEditorItem = StyleEditorCatalog.FindItem(id)
        Assert.IsNotNull(found, id)
        Return found
    End Function

    ' ---- 読む ----

    ''' <summary>読めたら、文字コード・BOM・中身の印と、範囲から読んだ値を返す。</summary>
    <TestMethod>
    Public Sub ReadsTextAndRange()
        Dim css As String = "/* 説明 */" & vbCrLf & BeginMark & vbCrLf & ".markdown-body { line-height: 2; }" & vbCrLf & EndMark & vbCrLf
        Dim path As String = WriteFile("a.css", Utf8Bom(css))
        Dim read As StyleEditorFileRead = StyleEditorFile.Read(path, _entries)
        Assert.AreEqual(EditableReadKind.Read, read.Kind)
        Assert.AreEqual(css, read.Text)
        Assert.AreEqual(TextEncodingKind.Utf8Bom, read.Encoding)
        Assert.AreEqual(FileStamp.FromBytes(File.ReadAllBytes(path)), read.Stamp)
        Assert.AreEqual(StyleEditorRangeState.Found, read.Sheet.Range.State)
        Assert.AreEqual(2D, read.Sheet.Values.GetNumber(Item("body.lineHeight")).Value)
    End Sub

    ''' <summary>1MB を超える・読み取り専用・文字でない・フォルダは、種類だけを返す。ないファイルは例外。</summary>
    <TestMethod>
    Public Sub RefusesFilesItCannotKeep()
        Dim large As String = WriteFile("large.css", Encoding.ASCII.GetBytes(New String("a"c, CInt(UserStyleSheet.MaxBytes) + 1)))
        Assert.AreEqual(EditableReadKind.TooLarge, StyleEditorFile.Read(large, _entries).Kind)
        Dim limit As String = WriteFile("limit.css", Encoding.ASCII.GetBytes(New String("a"c, CInt(UserStyleSheet.MaxBytes))))
        Assert.AreEqual(EditableReadKind.Read, StyleEditorFile.Read(limit, _entries).Kind)
        Dim locked As String = WriteFile("locked.css", Encoding.ASCII.GetBytes("a {}"))
        File.SetAttributes(locked, FileAttributes.ReadOnly)
        Assert.AreEqual(EditableReadKind.ReadOnly, StyleEditorFile.Read(locked, _entries).Kind)
        Dim binary As String = WriteFile("binary.css", New Byte() {&H41, &H0, &H42, &H0})
        Assert.AreEqual(EditableReadKind.NotText, StyleEditorFile.Read(binary, _entries).Kind)
        Assert.AreEqual(EditableReadKind.NotFile, StyleEditorFile.Read(_folder, _entries).Kind)
        Assert.ThrowsExactly(Of FileNotFoundException)(Sub() StyleEditorFile.Read(Path.Combine(_folder, "none.css"), _entries))
        For Each kind As EditableReadKind In {EditableReadKind.TooLarge, EditableReadKind.ReadOnly, EditableReadKind.NotText, EditableReadKind.NotFile, EditableReadKind.Unsupported}
            Assert.IsFalse(String.IsNullOrEmpty(StyleEditorFile.RefusalText(kind, 2000000)), kind.ToString())
        Next
        Assert.IsNull(StyleEditorFile.RefusalText(EditableReadKind.Read, 10))
    End Sub

    ''' <summary>印が壊れている・閉じていないものも読める（保存できないわけを出す）。</summary>
    <TestMethod>
    Public Sub ReadsUnsavableRanges()
        Dim broken As String = WriteFile("broken.css", Encoding.UTF8.GetBytes(BeginMark))
        Assert.AreEqual(StyleEditorRangeState.Broken, StyleEditorFile.Read(broken, _entries).Sheet.Range.State)
        Dim unclosed As String = WriteFile("unclosed.css", Encoding.UTF8.GetBytes(".a {"))
        Assert.AreEqual(StyleEditorRangeState.Unclosed, StyleEditorFile.Read(unclosed, _entries).Sheet.Range.State)
        Assert.IsNotNull(StyleEditorFile.RangeProblemText(StyleEditorRangeState.Broken))
        Assert.IsNotNull(StyleEditorFile.RangeProblemText(StyleEditorRangeState.Unclosed))
        Assert.IsNull(StyleEditorFile.RangeProblemText(StyleEditorRangeState.Found))
        Assert.IsNull(StyleEditorFile.RangeProblemText(StyleEditorRangeState.None))
    End Sub

    ' ---- 保存する ----

    Private Function Save(path As String, values As StyleEditorValues, expectedRange As String, Optional overwrite As Boolean = False) As StyleEditorSave
        Return StyleEditorFile.Save(path, values, expectedRange, overwrite, _entries, Nothing)
    End Function

    Private Shared Function LineHeight(value As Decimal) As StyleEditorValues
        Dim values As New StyleEditorValues()
        values.SetNumber(Item("body.lineHeight"), value)
        Return values
    End Function

    ''' <summary>範囲がなければ終わりに足し、範囲の外・文字コード・BOM・改行の形を保つ。書き直すものがなければ書かない。</summary>
    <TestMethod>
    Public Sub SavesRangeAndKeepsOutside()
        Dim outside As String = "/* 説明 */" & vbLf & ".a { color: red; }" & vbLf
        Dim path As String = WriteFile("a.css", Utf8Bom(outside))
        Dim saved As StyleEditorSave = Save(path, LineHeight(2D), Nothing)
        Assert.AreEqual(StyleEditorSaveOutcome.Saved, saved.Outcome)
        Assert.IsTrue(saved.Written)
        Dim bytes As Byte() = File.ReadAllBytes(path)
        CollectionAssert.AreEqual(New Byte() {&HEF, &HBB, &HBF}, bytes.Take(3).ToArray())
        Dim text As String = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
        Assert.AreEqual(saved.Text, text)
        Assert.AreEqual(TextEncodingKind.Utf8Bom, saved.Encoding)
        Assert.IsTrue(text.StartsWith(outside & vbLf & "/*", StringComparison.Ordinal))
        Assert.IsFalse(text.Contains(vbCr))
        Assert.AreEqual(StyleEditorSheet.FindRange(text).Text, saved.RangeText)
        Dim reread As StyleEditorFileRead = StyleEditorFile.Read(path, _entries)
        Assert.AreEqual(2D, reread.Sheet.Values.GetNumber(Item("body.lineHeight")).Value)
        ' 同じ値でもう一度保存しても、書かない
        Dim before As DateTime = File.GetLastWriteTimeUtc(path)
        File.SetLastWriteTimeUtc(path, before.AddMinutes(-5))
        Dim again As StyleEditorSave = Save(path, LineHeight(2D), saved.RangeText)
        Assert.AreEqual(StyleEditorSaveOutcome.Saved, again.Outcome)
        Assert.IsFalse(again.Written)
        Assert.AreEqual(before.AddMinutes(-5), File.GetLastWriteTimeUtc(path))
        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path))
    End Sub

    ''' <summary>すべて既定で範囲がなければファイルを変えない。範囲があれば印だけを残す。CRLF のファイルは CRLF で書く。</summary>
    <TestMethod>
    Public Sub SavesDefaultsWithoutAddingRange()
        Dim path As String = WriteFile("plain.css", Encoding.UTF8.GetBytes(".a { color: red; }" & vbCrLf))
        Dim untouched As StyleEditorSave = Save(path, New StyleEditorValues(), Nothing)
        Assert.AreEqual(StyleEditorSaveOutcome.Saved, untouched.Outcome)
        Assert.IsFalse(untouched.Written)
        Assert.IsNull(untouched.RangeText)
        Assert.AreEqual(".a { color: red; }" & vbCrLf, File.ReadAllText(path))
        Dim ranged As String = ".a { color: red; }" & vbCrLf & BeginMark & vbCrLf & ".markdown-body { line-height: 2; }" & vbCrLf & EndMark & vbCrLf & ".b { color: blue; }" & vbCrLf
        Dim rangedPath As String = WriteFile("ranged.css", Encoding.UTF8.GetBytes(ranged))
        Dim cleared As StyleEditorSave = Save(rangedPath, New StyleEditorValues(), StyleEditorSheet.FindRange(ranged).Text)
        Assert.AreEqual(StyleEditorSaveOutcome.Saved, cleared.Outcome)
        Assert.IsTrue(cleared.Written)
        Dim text As String = File.ReadAllText(rangedPath)
        Assert.IsTrue(text.StartsWith(".a { color: red; }" & vbCrLf & "/* ====", StringComparison.Ordinal))
        Assert.IsTrue(text.EndsWith("==== */" & vbCrLf & ".b { color: blue; }" & vbCrLf, StringComparison.Ordinal))
        Assert.IsFalse(text.Contains("line-height"))
        Assert.AreEqual(0, text.Replace(vbCrLf, "").Count(Function(c) c = ChrW(10) OrElse c = ChrW(13)))
        Assert.AreEqual(0, StyleEditorFile.Read(rangedPath, _entries).Sheet.Values.Count)
    End Sub

    ''' <summary>範囲がほかのアプリで書き換えられていたら書かない（上書きを選べば書く）。範囲の外だけの変更は聞かずに保つ。</summary>
    <TestMethod>
    Public Sub NoticesRangeChangedElsewhere()
        Dim path As String = WriteFile("a.css", Encoding.UTF8.GetBytes(".a { color: red; }" & vbLf))
        Dim first As StyleEditorSave = Save(path, LineHeight(2D), Nothing)
        ' 範囲の外だけを書き足した
        File.AppendAllText(path, ".after { color: blue; }" & vbLf)
        Dim outsideOnly As StyleEditorSave = Save(path, LineHeight(2.5D), first.RangeText)
        Assert.AreEqual(StyleEditorSaveOutcome.Saved, outsideOnly.Outcome)
        Assert.IsTrue(File.ReadAllText(path).EndsWith(".after { color: blue; }" & vbLf, StringComparison.Ordinal))
        ' 範囲の中を書き換えた
        File.WriteAllText(path, File.ReadAllText(path).Replace("line-height: 2.5", "line-height: 3"))
        Dim changedBytes As Byte() = File.ReadAllBytes(path)
        Dim refused As StyleEditorSave = Save(path, LineHeight(1.5D), outsideOnly.RangeText)
        Assert.AreEqual(StyleEditorSaveOutcome.RangeChanged, refused.Outcome)
        StringAssert.Contains(refused.RangeText, "line-height: 3")
        CollectionAssert.AreEqual(changedBytes, File.ReadAllBytes(path))
        Dim overwritten As StyleEditorSave = Save(path, LineHeight(1.5D), outsideOnly.RangeText, overwrite:=True)
        Assert.AreEqual(StyleEditorSaveOutcome.Saved, overwritten.Outcome)
        Dim reread As StyleEditorFileRead = StyleEditorFile.Read(path, _entries)
        Assert.AreEqual(1.5D, reread.Sheet.Values.GetNumber(Item("body.lineHeight")).Value)
        Assert.IsTrue(reread.Text.StartsWith(".a { color: red; }" & vbLf, StringComparison.Ordinal))
        ' 範囲がなかった（Nothing と覚えている）のに、ほかのアプリが範囲を足した
        Dim added As String = WriteFile("added.css", Encoding.UTF8.GetBytes(BeginMark & vbLf & EndMark & vbLf))
        Assert.AreEqual(StyleEditorSaveOutcome.RangeChanged, Save(added, LineHeight(2D), Nothing).Outcome)
    End Sub

    ''' <summary>ファイルがなくなっていたら書かず、保存し直すなら最後に読んだ中身をもとに作る。</summary>
    <TestMethod>
    Public Sub RecreatesMissingFile()
        Dim path As String = IO.Path.Combine(_folder, "gone.css")
        Assert.AreEqual(StyleEditorSaveOutcome.Missing, Save(path, LineHeight(2D), Nothing).Outcome)
        Assert.IsFalse(File.Exists(path))
        Dim recreated As StyleEditorSave = StyleEditorFile.Recreate(path, "/* 説明 */" & vbCrLf, TextEncodingKind.Utf8Bom, LineHeight(2D), _entries, Nothing)
        Assert.AreEqual(StyleEditorSaveOutcome.Saved, recreated.Outcome)
        Assert.IsTrue(recreated.Written)
        Dim reread As StyleEditorFileRead = StyleEditorFile.Read(path, _entries)
        Assert.AreEqual(TextEncodingKind.Utf8Bom, reread.Encoding)
        Assert.IsTrue(reread.Text.StartsWith("/* 説明 */" & vbCrLf & vbCrLf & "/*", StringComparison.Ordinal))
        Assert.AreEqual(2D, reread.Sheet.Values.GetNumber(Item("body.lineHeight")).Value)
        ' 値がなくても作る（なくなったファイルを戻す）
        Dim empty As String = IO.Path.Combine(_folder, "empty.css")
        Assert.IsTrue(StyleEditorFile.Recreate(empty, ".a {}" & vbCrLf, TextEncodingKind.Utf8, New StyleEditorValues(), _entries, Nothing).Written)
        Assert.AreEqual(".a {}" & vbCrLf, File.ReadAllText(empty))
        Assert.AreEqual(StyleEditorSaveOutcome.Refused, StyleEditorFile.Recreate(empty, BeginMark, TextEncodingKind.Utf8, New StyleEditorValues(), _entries, Nothing).Outcome)
    End Sub

    ''' <summary>読み直したファイルが開けない条件に当たる・印が壊れた・閉じていない・1MB を超える・表せない文字があれば、書かずにわけを返す。</summary>
    <TestMethod>
    Public Sub RefusesUnsavableFiles()
        Dim locked As String = WriteFile("locked.css", Encoding.UTF8.GetBytes(".a {}"))
        File.SetAttributes(locked, FileAttributes.ReadOnly)
        Dim refused As StyleEditorSave = Save(locked, LineHeight(2D), Nothing)
        Assert.AreEqual(StyleEditorSaveOutcome.Refused, refused.Outcome)
        Assert.AreEqual(StyleEditorFile.RefusalText(EditableReadKind.ReadOnly, 5), refused.Problem)
        For Each css As String In {BeginMark, ".a {" & vbLf & BeginMark & vbLf & EndMark}
            Dim path As String = WriteFile("bad.css", Encoding.UTF8.GetBytes(css))
            Dim result As StyleEditorSave = Save(path, LineHeight(2D), StyleEditorSheet.FindRange(css).Text, overwrite:=True)
            Assert.AreEqual(StyleEditorSaveOutcome.Refused, result.Outcome, css)
            Assert.AreEqual(StyleEditorFile.RangeProblemText(StyleEditorSheet.FindRange(css).State), result.Problem)
            Assert.AreEqual(css, File.ReadAllText(path))
        Next
        ' 書くと 1MB を超える
        Dim nearLimit As String = WriteFile("near.css", Encoding.ASCII.GetBytes(New String("a"c, CInt(UserStyleSheet.MaxBytes) - 10)))
        Dim large As StyleEditorSave = Save(nearLimit, LineHeight(2D), Nothing)
        Assert.AreEqual(StyleEditorSaveOutcome.Refused, large.Outcome)
        StringAssert.Contains(large.Problem, "1 MB")
        Assert.AreEqual(UserStyleSheet.MaxBytes - 10, New FileInfo(nearLimit).Length)
        ' Shift_JIS のファイルに、Shift_JIS にない文字のフォントの名前
        Dim sjis As String = WriteFile("sjis.css", Encoding.GetEncoding(932).GetBytes("/* 日本語の説明 */" & vbCrLf & "/* ２行目 */" & vbCrLf))
        Assert.AreEqual(TextEncodingKind.ShiftJis, StyleEditorFile.Read(sjis, _entries).Encoding)
        Dim font As New StyleEditorValues()
        font.SetText(Item("body.font"), "한국어")
        Dim unrepresentable As StyleEditorSave = Save(sjis, font, Nothing)
        Assert.AreEqual(StyleEditorSaveOutcome.Refused, unrepresentable.Outcome)
        StringAssert.Contains(unrepresentable.Problem, "한")
    End Sub

End Class
