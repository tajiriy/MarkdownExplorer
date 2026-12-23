Imports System.IO
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ページへ配信するファイルの読み込み（04 §7・§9。M2-37a）。一時フォルダの中のファイルだけを使う。</summary>
<TestClass>
Public Class ServedFileReaderTests

    ''' <summary>クラウドのみの印（FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS）。</summary>
    Private Shared ReadOnly RecallOnDataAccess As FileAttributes = CType(&H400000, FileAttributes)

    Private _folder As String
    Private _testFolder As TestFolder
    Private _entries As DiskEntryReader

    <TestInitialize>
    Public Sub Initialize()
        _testFolder = New TestFolder()
        _folder = _testFolder.Path
        _entries = New DiskEntryReader()
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        If _testFolder IsNot Nothing Then _testFolder.Dispose()
    End Sub

    Private Function WriteFile(name As String, bytes As Byte()) As String
        Dim path As String = IO.Path.Combine(_folder, name)
        File.WriteAllBytes(path, bytes)
        Return path
    End Function

    ''' <summary>読む（中身をそのまま返す）。</summary>
    <TestMethod>
    Public Sub ReadsFiles()
        Dim served As ServedFile = ServedFileReader.Read(WriteFile("a.png", New Byte() {1, 2, 3}), _entries, 1024, False)
        Assert.AreEqual(ServedFileKind.Read, served.Kind)
        CollectionAssert.AreEqual(New Byte() {1, 2, 3}, served.Bytes)
        Assert.AreEqual(0, ServedFileReader.Read(WriteFile("empty.png", New Byte() {}), _entries, 1024, False).Bytes.Length)
    End Sub

    ''' <summary>
    ''' プレビューでは、クラウドのみの画像を開かない（ダウンロードさせない。04 §9。M2-37a）。ファイルのないパスでも、属性がクラウドのみなら開こうとしない
    ''' （開けば見つからない例外になる）。ダウンロードしてよいとき（ビューワ・利用者が押した表示対象）は読む。
    ''' </summary>
    <TestMethod>
    Public Sub DoesNotOpenCloudOnlyFiles()
        Dim missing As String = Path.Combine(_folder, "cloud.png")
        _entries.Replaced(missing) = New FileEntry("cloud.png", FileAttributes.Archive Or RecallOnDataAccess, 100, DateTime.MinValue)
        Dim served As ServedFile = ServedFileReader.Read(missing, _entries, 1024, allowCloudDownload:=False)
        Assert.AreEqual(ServedFileKind.CloudOnly, served.Kind)
        Assert.IsNull(served.Bytes)
        Dim local As String = WriteFile("downloaded.png", New Byte() {9, 9})
        _entries.Replaced(local) = New FileEntry("downloaded.png", FileAttributes.Archive Or RecallOnDataAccess, 2, DateTime.MinValue)
        Assert.AreEqual(ServedFileKind.CloudOnly, ServedFileReader.Read(local, _entries, 1024, allowCloudDownload:=False).Kind)
        Assert.AreEqual(ServedFileKind.Read, ServedFileReader.Read(local, _entries, 1024, allowCloudDownload:=True).Kind)
        ' 判定の順序: クラウドのみで上限より大きいものはクラウドのみ。属性で上限より大きいものは、開かずに断る（どちらも、ないパスで開いていないことを見る）
        Dim huge As String = Path.Combine(_folder, "huge.png")
        _entries.Replaced(huge) = New FileEntry("huge.png", FileAttributes.Archive Or RecallOnDataAccess, 1L << 40, DateTime.MinValue)
        Assert.AreEqual(ServedFileKind.CloudOnly, ServedFileReader.Read(huge, _entries, 1024, allowCloudDownload:=False).Kind)
        Assert.AreEqual(ServedFileKind.TooLarge, ServedFileReader.Read(huge, _entries, 1024, allowCloudDownload:=True).Kind)
    End Sub

    ''' <summary>上限より大きいもの（属性で・開いた後の大きさで）・フォルダは読まない。ないファイルは例外。</summary>
    <TestMethod>
    Public Sub RejectsLargeFilesAndFolders()
        Dim large As String = WriteFile("large.png", New Byte(99) {})
        Assert.AreEqual(ServedFileKind.TooLarge, ServedFileReader.Read(large, _entries, 50, False).Kind)
        _entries.Replaced(large) = New FileEntry("large.png", FileAttributes.Archive, 10, DateTime.MinValue)
        Assert.AreEqual(ServedFileKind.TooLarge, ServedFileReader.Read(large, _entries, 50, False).Kind, "属性では小さくても、開いた後の大きさで断る")
        Assert.AreEqual(ServedFileKind.Read, ServedFileReader.Read(large, _entries, 100, False).Kind, "上限ちょうどは読む")
        Dim folder As String = Path.Combine(_folder, "folder.png")
        Directory.CreateDirectory(folder)
        Assert.AreEqual(ServedFileKind.NotFile, ServedFileReader.Read(folder, _entries, 1024, False).Kind)
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() ServedFileReader.Read(Path.Combine(_folder, "missing.png"), _entries, 1024, False))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ServedFileReader.Read("", _entries, 1024, False))
    End Sub

    ''' <summary>クラウドのみの画像の代わりの画像は、文字だけの SVG（スクリプト・外への参照がない）。</summary>
    <TestMethod>
    Public Sub PlaceholderIsInertSvg()
        StringAssert.StartsWith(ServedFileReader.CloudOnlyPlaceholder, "<svg ")
        For Each forbidden As String In {"<script", "href", "url(", "<image", "<foreignObject"}
            Assert.IsFalse(ServedFileReader.CloudOnlyPlaceholder.Contains(forbidden), forbidden)
        Next
        Assert.IsFalse(Text.RegularExpressions.Regex.IsMatch(ServedFileReader.CloudOnlyPlaceholder, "\son[a-z]+\s*="), "イベントの属性")
    End Sub

End Class
