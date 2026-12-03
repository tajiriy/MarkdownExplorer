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
        ' 更新日時は、読む前に読んだ属性の値（M2-39a）
        Dim stamped As String = WriteFile("d.md", Encoding.UTF8.GetBytes("x"))
        Dim time As New DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)
        _entries.Replaced(stamped) = New FileEntry("d.md", FileAttributes.Archive, 1, time)
        Assert.AreEqual(time, DocumentReader.Read(stamped, _entries, 1024, False).LastWriteTimeUtc)
        Assert.AreEqual(time, DocumentReader.ReadHead(stamped, _entries, 1024, False).LastWriteTimeUtc)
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

    ''' <summary>
    ''' 先頭だけを読む（M2-32）。上限より大きいファイルは先頭まで読んで印を付け、途中で切れた多バイト文字は捨てる。上限以下は全体を読む。
    ''' </summary>
    <TestMethod>
    Public Sub ReadsHeadOfLargeFiles()
        ' 「あ」は UTF-8 で 3 バイト。上限 1000 なら 333 文字（999 バイト）と、334 文字目の先頭の 1 バイト（捨てる）
        Dim path As String = WriteFile("large.log", Encoding.UTF8.GetBytes(New String("あ"c, 1000)))
        Dim head As DocumentRead = DocumentReader.ReadHead(path, _entries, 1000, False)
        Assert.AreEqual(DocumentReadKind.Read, head.Kind)
        Assert.IsTrue(head.Truncated)
        Assert.AreEqual(3000L, head.Size)
        Assert.AreEqual(New String("あ"c, 333), head.Text)
        Assert.AreEqual("UTF-8", head.EncodingName)
        Dim whole As DocumentRead = DocumentReader.ReadHead(path, _entries, 3000, False)
        Assert.IsFalse(whole.Truncated, "上限ちょうどは全体")
        Assert.AreEqual(New String("あ"c, 1000), whole.Text)
        Dim exact As DocumentRead = DocumentReader.ReadHead(WriteFile("exact.txt", Encoding.ASCII.GetBytes(New String("a"c, 1000))), _entries, 1000, False)
        Assert.IsFalse(exact.Truncated, "1 バイト文字で上限ちょうど")
        Assert.AreEqual(1000, exact.Text.Length)
        Assert.IsTrue(DocumentReader.ReadHead(WriteFile("over.txt", Encoding.ASCII.GetBytes(New String("a"c, 1001))), _entries, 1000, False).Truncated, "1 バイト超え")
        Assert.IsTrue(DocumentReader.ReadHead(path, _entries, 0, False).Truncated, "上限 0 でも続きがあれば先頭だけ")
        Dim empty As DocumentRead = DocumentReader.ReadHead(WriteFile("empty.txt", New Byte() {}), _entries, 1000, False)
        Assert.AreEqual(DocumentReadKind.Read, empty.Kind)
        Assert.AreEqual("", empty.Text)
        Assert.IsFalse(empty.Truncated)
        ' 属性では小さかった（読む間に書き足された）ものも、上限までしか読まない
        _entries.Replaced(path) = New FileEntry("large.log", FileAttributes.Archive, 10, DateTime.MinValue)
        Assert.AreEqual(333, DocumentReader.ReadHead(path, _entries, 1000, False).Text.Length)
        Assert.IsFalse(DocumentReader.Read(WriteFile("small.md", Encoding.UTF8.GetBytes("a")), _entries, 10, False).Truncated, "全体を読む Read では立てない")
    End Sub

    ''' <summary>先頭だけの読み込みでも、クラウドのみのファイル・文字でないもの・フォルダは読まない（M2-32）。</summary>
    <TestMethod>
    Public Sub ReadHeadSkipsCloudOnlyBinaryAndFolders()
        Dim path As String = WriteFile("cloud.txt", Encoding.UTF8.GetBytes("本文"))
        Dim recallOnDataAccess As FileAttributes = CType(&H400000, FileAttributes)
        _entries.Replaced(path) = New FileEntry("cloud.txt", FileAttributes.Archive Or recallOnDataAccess, 6, DateTime.MinValue)
        Assert.AreEqual(DocumentReadKind.CloudOnly, DocumentReader.ReadHead(path, _entries, 1000, False).Kind)
        Assert.AreEqual(DocumentReadKind.Read, DocumentReader.ReadHead(path, _entries, 1000, True).Kind)
        Dim binary(4999) As Byte
        For i As Integer = 0 To binary.Length - 1
            binary(i) = CByte(&H41 + i Mod 26)
        Next
        binary(100) = 0
        Assert.AreEqual(DocumentReadKind.NotText, DocumentReader.ReadHead(WriteFile("data.log", binary), _entries, 1000, False).Kind)
        Dim folder As String = IO.Path.Combine(_folder, "folder.txt")
        Directory.CreateDirectory(folder)
        Assert.AreEqual(DocumentReadKind.NotFile, DocumentReader.ReadHead(folder, _entries, 1000, False).Kind)
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() DocumentReader.ReadHead(IO.Path.Combine(_folder, "missing.txt"), _entries, 1000, False))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() DocumentReader.ReadHead(path, _entries, -1, False))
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
