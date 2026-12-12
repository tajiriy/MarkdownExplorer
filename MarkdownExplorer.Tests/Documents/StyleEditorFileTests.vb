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

End Class
