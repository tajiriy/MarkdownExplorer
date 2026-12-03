Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>表示する文書の読み込み（02 §6.1、04 §7.2・§9、M2-19）。一時フォルダの中のファイルだけを使う。</summary>
<TestClass>
Public Class DocumentReaderTests

    ''' <summary>項目の情報は実際のファイルから読み、指定したパスだけ差し替える（クラウドのみ・大きさの食い違いの再現）。</summary>
    Private NotInheritable Class EntryReader
        Implements IFileEntryReader

        Public ReadOnly Replaced As New Dictionary(Of String, FileEntry)(StringComparer.OrdinalIgnoreCase)

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            Dim entry As FileEntry = Nothing
            If Replaced.TryGetValue(path, entry) Then Return entry
            If Directory.Exists(path) Then Return New FileEntry(IO.Path.GetFileName(path), FileAttributes.Directory, 0, DateTime.MinValue)
            Dim info As New FileInfo(path)
            If Not info.Exists Then Throw New FileNotFoundException("ない", path)
            Return New FileEntry(info.Name, info.Attributes, info.Length, info.LastWriteTimeUtc)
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
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    Private Function WriteFile(name As String, bytes As Byte()) As String
        Dim path As String = IO.Path.Combine(_folder, name)
        File.WriteAllBytes(path, bytes)
        Return path
    End Function

    ''' <summary>文字コードを判定して読む（UTF-8・Shift_JIS・空のファイル）。</summary>
    <TestMethod>
    Public Sub ReadsTextWithDetectedEncoding()
        Dim utf8 As DocumentRead = DocumentReader.Read(WriteFile("a.md", Encoding.UTF8.GetBytes("# 見出し" & vbLf & "本文")), _entries, 1024, False)
        Assert.AreEqual(DocumentReadKind.Read, utf8.Kind)
        Assert.AreEqual("# 見出し" & vbLf & "本文", utf8.Text)
        Assert.AreEqual("UTF-8", utf8.EncodingName)
        Dim shiftJis As DocumentRead = DocumentReader.Read(WriteFile("b.md", Encoding.GetEncoding(932).GetBytes("日本語の文書")), _entries, 1024, False)
        Assert.AreEqual(DocumentReadKind.Read, shiftJis.Kind)
        Assert.AreEqual("日本語の文書", shiftJis.Text)
        Dim empty As DocumentRead = DocumentReader.Read(WriteFile("c.md", New Byte() {}), _entries, 1024, False)
        Assert.AreEqual(DocumentReadKind.Read, empty.Kind)
        Assert.AreEqual("", empty.Text)
    End Sub

    ''' <summary>上限より大きいファイルは読まない（属性を読んだ後に大きくなったものも）。</summary>
    <TestMethod>
    Public Sub DoesNotReadLargeFiles()
        Dim path As String = WriteFile("large.md", Encoding.UTF8.GetBytes(New String("a"c, 2000)))
        Dim large As DocumentRead = DocumentReader.Read(path, _entries, 1000, False)
        Assert.AreEqual(DocumentReadKind.TooLarge, large.Kind)
        Assert.AreEqual(2000L, large.Size)
        Assert.IsNull(large.Text)
        ' 属性では小さかった（読む間に書き足された）
        _entries.Replaced(path) = New FileEntry("large.md", FileAttributes.Archive, 10, DateTime.MinValue)
        Assert.AreEqual(DocumentReadKind.TooLarge, DocumentReader.Read(path, _entries, 1000, False).Kind)
        Assert.AreEqual(DocumentReadKind.Read, DocumentReader.Read(path, _entries, 2000, False).Kind, "上限ちょうどは読む")
    End Sub

    ''' <summary>クラウドのみのファイルは読まない（ダウンロードさせない）。ダウンロードしてよいときは読む。</summary>
    <TestMethod>
    Public Sub DoesNotReadCloudOnlyFiles()
        Dim path As String = WriteFile("cloud.md", Encoding.UTF8.GetBytes("本文"))
        Dim recallOnDataAccess As FileAttributes = CType(&H400000, FileAttributes)
        _entries.Replaced(path) = New FileEntry("cloud.md", FileAttributes.Archive Or recallOnDataAccess, 6, DateTime.MinValue)
        Assert.AreEqual(DocumentReadKind.CloudOnly, DocumentReader.Read(path, _entries, 1024, False).Kind)
        Assert.AreEqual(DocumentReadKind.Read, DocumentReader.Read(path, _entries, 1024, True).Kind)
    End Sub

    ''' <summary>文字でないもの（NUL を含む）・フォルダは読まない。ないファイルは例外。</summary>
    <TestMethod>
    Public Sub RejectsNonTextAndFolders()
        Assert.AreEqual(DocumentReadKind.NotText, DocumentReader.Read(WriteFile("binary.md", New Byte() {&H50, &H4B, 3, 4, 0, 0}), _entries, 1024, False).Kind)
        Dim folder As String = Path.Combine(_folder, "folder.md")
        Directory.CreateDirectory(folder)
        Assert.AreEqual(DocumentReadKind.NotFile, DocumentReader.Read(folder, _entries, 1024, False).Kind)
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() DocumentReader.Read(Path.Combine(_folder, "missing.md"), _entries, 1024, False))
        Assert.ThrowsExactly(Of ArgumentException)(Function() DocumentReader.Read("", _entries, 1024, False))
    End Sub

    ''' <summary>ほかのアプリが書き込み用に開いているファイルも読む（共有の許可）。</summary>
    <TestMethod>
    Public Sub ReadsFilesOpenForWriting()
        Dim path As String = WriteFile("open.md", Encoding.UTF8.GetBytes("書いている途中"))
        Using writer As New FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)
            Assert.AreEqual("書いている途中", DocumentReader.Read(path, _entries, 1024, False).Text)
        End Using
    End Sub

    ''' <summary>読めなかった理由の文。よくある理由は決まった文、それ以外は例外の文（長いパスの形は元のパスに戻す）。</summary>
    <TestMethod>
    Public Sub DescribesReadFailures()
        Dim path As String = WriteFile("locked.md", Encoding.UTF8.GetBytes("本文"))
        ' ほかのアプリが共有を許さずに開いている（実際の例外）
        Dim locked As Exception = Nothing
        Using writer As New FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
            Try
                DocumentReader.Read(path, _entries, 1024, False)
            Catch ex As IOException
                locked = ex
            End Try
        End Using
        Assert.IsNotNull(locked)
        Assert.AreEqual("ほかのアプリが使用中です。", DocumentReader.FailureText(locked, path))
        ' 見つからない（実際の例外）
        Dim missing As String = IO.Path.Combine(_folder, "missing.md")
        Dim notFound As Exception = Nothing
        Try
            DocumentReader.Read(missing, _entries, 1024, False)
        Catch ex As FileNotFoundException
            notFound = ex
        End Try
        Assert.AreEqual("見つかりません（移動・削除されたか、名前が変わりました）。", DocumentReader.FailureText(notFound, missing))
        Assert.AreEqual("見つかりません（移動・削除されたか、名前が変わりました）。", DocumentReader.FailureText(New DirectoryNotFoundException("x"), missing))
        Assert.AreEqual("アクセスが拒否されました。", DocumentReader.FailureText(New UnauthorizedAccessException("x"), path))
        ' それ以外は例外の文（\\?\ 付きのパスは元に戻す）
        Assert.AreEqual("ファイル 'C:\docs\a.md' を読めません。", DocumentReader.FailureText(New IOException("ファイル '\\?\C:\docs\a.md' を読めません。"), "C:\docs\a.md"))
        Assert.AreEqual("ネットワーク名が見つかりません: \\server\share\a.md", DocumentReader.FailureText(New IOException("ネットワーク名が見つかりません: \\?\UNC\server\share\a.md"), "\\server\share\a.md"))
        Assert.AreEqual("切断", DocumentReader.FailureText(New IOException("切断"), Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() DocumentReader.FailureText(Nothing, path))
    End Sub

End Class
