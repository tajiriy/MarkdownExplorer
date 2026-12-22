Imports System.Text
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>エクスポート／インポートのファイルの読み書き（02 §4.2・§10。M3-45・M3-46）。</summary>
<TestClass>
Public Class TransferFileTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        Dim extended As String = LongPath.ToExtended(_folder)
        If IO.Directory.Exists(extended) Then IO.Directory.Delete(extended, True)
    End Sub

    ''' <summary>
    ''' UTF-8（BOM なし）で書き、読み戻せる。上書きは一時ファイルを経て置き換え、一時ファイルを残さない。上限を超えるものは読まない。BOM 付きも読める。
    ''' 長いパス（260 文字を超える）でも読み書きできる。ないファイルは例外。
    ''' </summary>
    <TestMethod>
    Public Sub WritesAndReadsText()
        Dim path As String = IO.Path.Combine(_folder, "pins.json")
        TransferFile.WriteText(path, "{""名前"": 1}")
        Assert.AreEqual("{""名前"": 1}", TransferFile.ReadText(path, TransferFile.DefaultMaxBytes))
        Assert.AreEqual(AscW("{"c), CInt(IO.File.ReadAllBytes(path)(0)), "BOM なし")
        TransferFile.WriteText(path, "2")
        Assert.AreEqual("2", TransferFile.ReadText(path, TransferFile.DefaultMaxBytes), "上書き")
        CollectionAssert.AreEqual({"pins.json"}, IO.Directory.GetFiles(_folder).Select(Function(file) IO.Path.GetFileName(file)).ToArray(), "一時ファイルを残さない")
        Assert.IsNull(TransferFile.ReadText(path, 0), "上限を超えるものは読まない")
        Assert.AreEqual("2", TransferFile.ReadText(path, 1), "上限ちょうどは読む")
        IO.File.WriteAllText(path, "ピン", New UTF8Encoding(True))
        Assert.AreEqual("ピン", TransferFile.ReadText(path, 100), "BOM 付き")

        Dim deep As String = IO.Path.Combine(_folder, New String("a"c, 120), New String("b"c, 120), "settings.json")
        Assert.IsTrue(deep.Length > 260)
        IO.Directory.CreateDirectory(LongPath.ToExtended(IO.Path.GetDirectoryName(deep)))
        TransferFile.WriteText(deep, "長い")
        TransferFile.WriteText(deep, "長いパス")
        Assert.AreEqual("長いパス", TransferFile.ReadText(deep, 100))

        Assert.ThrowsExactly(Of IO.FileNotFoundException)(Function() TransferFile.ReadText(IO.Path.Combine(_folder, "none.json"), 100))
    End Sub

    ''' <summary>
    ''' 一時ファイルの名前は、利用者のファイルと重ならない（M3-55）: 書き出し先と同じフォルダに「名前.tmp」があっても、上書きも削除もしない。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsUserFileNamedLikeTemporary()
        Dim path As String = IO.Path.Combine(_folder, "pins.json")
        Dim userFile As String = path & ".tmp"
        IO.File.WriteAllText(userFile, "利用者のファイル")
        TransferFile.WriteText(path, "1")
        TransferFile.WriteText(path, "2")
        Assert.AreEqual("2", TransferFile.ReadText(path, 100))
        Assert.AreEqual("利用者のファイル", IO.File.ReadAllText(userFile), "同じ名前の .tmp は、そのまま")
        CollectionAssert.AreEquivalent({"pins.json", "pins.json.tmp"}, IO.Directory.GetFiles(_folder).Select(Function(file) IO.Path.GetFileName(file)).ToArray(), "一時ファイルを残さない")
    End Sub

    ''' <summary>書けなかったら（同じ名前のフォルダがあるなど）例外を投げ、一時ファイルを残さない（利用者の選んだフォルダにごみを残さない）。</summary>
    <TestMethod>
    Public Sub RemovesTemporaryFileOnFailure()
        Dim path As String = IO.Path.Combine(_folder, "taken.json")
        IO.Directory.CreateDirectory(path)
        Assert.ThrowsExactly(Of IO.IOException)(Sub() TransferFile.WriteText(path, "x"))
        Assert.AreEqual(0, IO.Directory.GetFiles(_folder, "taken.json.*").Length, "一時ファイルを残さない")
        Assert.IsTrue(IO.Directory.Exists(path), "同じ名前のフォルダは、そのまま")
    End Sub

    ''' <summary>バイト列（PDF 出力。M4-46）も、一時ファイルを経て書き・置き換え、失敗したら一時ファイルを残さない。長いパスでも書ける。</summary>
    <TestMethod>
    Public Sub WritesBytes()
        Dim path As String = IO.Path.Combine(_folder, "spec.pdf")
        TransferFile.WriteBytes(path, New Byte() {&H25, &H50, &H44, &H46})
        CollectionAssert.AreEqual(New Byte() {&H25, &H50, &H44, &H46}, IO.File.ReadAllBytes(path))
        TransferFile.WriteBytes(path, New Byte() {1, 2})
        CollectionAssert.AreEqual(New Byte() {1, 2}, IO.File.ReadAllBytes(path), "上書き")
        CollectionAssert.AreEqual({"spec.pdf"}, IO.Directory.GetFiles(_folder).Select(Function(file) IO.Path.GetFileName(file)).ToArray(), "一時ファイルを残さない")
        Dim deep As String = IO.Path.Combine(_folder, New String("a"c, 120), New String("b"c, 120), "spec.pdf")
        IO.Directory.CreateDirectory(LongPath.ToExtended(IO.Path.GetDirectoryName(deep)))
        TransferFile.WriteBytes(deep, New Byte() {7})
        CollectionAssert.AreEqual(New Byte() {7}, IO.File.ReadAllBytes(LongPath.ToExtended(deep)))
        Dim taken As String = IO.Path.Combine(_folder, "taken.pdf")
        IO.Directory.CreateDirectory(taken)
        Assert.ThrowsExactly(Of IO.IOException)(Sub() TransferFile.WriteBytes(taken, New Byte() {1}))
        Assert.AreEqual(0, IO.Directory.GetFiles(_folder, "taken.pdf.*").Length, "一時ファイルを残さない")
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() TransferFile.WriteBytes(path, Nothing))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() TransferFile.WriteBytes("", New Byte() {1}))
    End Sub

    ''' <summary>
    ''' 置き換えが失敗して置き換える先がなくなったとき（1177 の形: 元は退避先へ動いた）は、書き出した新しい中身を元の名前へ移す。書き込みは成り立っているので
    ''' 失敗として伝えず、一時ファイル・退避先は残さない。B-ED-03。M4-291。
    ''' </summary>
    <TestMethod>
    Public Sub MovesTemporaryToNameWhenReplaceLeavesNoTarget()
        Dim path As String = IO.Path.Combine(_folder, "doc.md")
        IO.File.WriteAllText(path, "古い")
        Dim bytes As Byte() = New UTF8Encoding(False).GetBytes("新しい")
        TransferFile.WriteBytes(path, bytes, Nothing,
            Sub(temporary As String, target As String, backup As String)
                ' File.Replace が、元を退避先へ動かした後、一時ファイルを動かせずに失敗した形
                IO.File.Move(target, backup)
                Throw New IO.IOException("1177", &H80070499)
            End Sub)
        Assert.AreEqual("新しい", IO.File.ReadAllText(path))
        CollectionAssert.AreEqual({"doc.md"}, IO.Directory.GetFiles(_folder).Select(Function(file) IO.Path.GetFileName(file)).ToArray())
    End Sub

    ''' <summary>1176 の形（元の名前に元のファイルが残り、退避先はない）: 元のまま、一時ファイルを残さず、失敗を伝える。</summary>
    <TestMethod>
    Public Sub KeepsOriginalWhenReplaceFails1176()
        Dim path As String = IO.Path.Combine(_folder, "doc.md")
        IO.File.WriteAllText(path, "古い")
        Dim failure As IO.IOException = Assert.ThrowsExactly(Of IO.IOException)(Sub() TransferFile.WriteBytes(path, New Byte() {65}, Nothing,
            Sub(temporary As String, target As String, backup As String)
                Throw New IO.IOException("1176", &H80070498)
            End Sub))
        Assert.AreEqual("1176", failure.Message)
        Assert.AreEqual("古い", IO.File.ReadAllText(path))
        Assert.AreEqual(1, IO.Directory.GetFiles(_folder).Length)
    End Sub

    ''' <summary>戻す操作そのものが失敗したら、残っている新しい中身と元の中身の場所を文に入れ、元の例外を内側に持たせる（一時ファイル・退避先は残す）。</summary>
    <TestMethod>
    Public Sub ReportsWhereFilesRemainWhenRecoveryFails()
        Dim path As String = IO.Path.Combine(_folder, "doc.md")
        IO.File.WriteAllText(path, "古い")
        Dim original As New IO.IOException("1177", &H80070499)
        Dim failure As IO.IOException = Assert.ThrowsExactly(Of IO.IOException)(Sub() TransferFile.WriteBytes(path, New Byte() {65}, Nothing,
            Sub(temporary As String, target As String, backup As String)
                IO.File.Move(target, backup)
                ' 元の名前に同名のフォルダがあって、一時ファイルを移せない
                IO.Directory.CreateDirectory(target)
                Throw original
            End Sub))
        Assert.AreSame(original, failure.InnerException)
        StringAssert.Contains(failure.Message, "新しい中身は")
        StringAssert.Contains(failure.Message, ".tmp")
        StringAssert.Contains(failure.Message, ".bak")
        Assert.AreEqual(1, IO.Directory.GetFiles(_folder, "*.tmp").Length, "新しい中身を残す")
        Assert.AreEqual(1, IO.Directory.GetFiles(_folder, "*.bak").Length, "元の中身を残す")
    End Sub

    ''' <summary>書けなかったとき（フォルダがない）は、例外を伝え、一時ファイルを残さない。</summary>
    <TestMethod>
    Public Sub LeavesNothingWhenWriteFails()
        Dim path As String = IO.Path.Combine(_folder, "none", "doc.md")
        Assert.ThrowsExactly(Of IO.DirectoryNotFoundException)(Sub() TransferFile.WriteBytes(path, New Byte() {65}))
        Assert.AreEqual(0, IO.Directory.GetFileSystemEntries(_folder).Length)
    End Sub

    ''' <summary>置き換えが失敗して置き換える先がなく、一時ファイルもないときは、退避先の元のファイルを戻す。</summary>
    <TestMethod>
    Public Sub RestoresBackupWhenNothingElseLeft()
        Dim path As String = IO.Path.Combine(_folder, "doc.md")
        IO.File.WriteAllText(path, "古い")
        Assert.ThrowsExactly(Of IO.IOException)(Sub() TransferFile.WriteBytes(path, New Byte() {65}, Nothing,
            Sub(temporary As String, target As String, backup As String)
                IO.File.Move(target, backup)
                IO.File.Delete(temporary)
                Throw New IO.IOException("1177", &H80070499)
            End Sub))
        Assert.AreEqual("古い", IO.File.ReadAllText(path))
        Assert.AreEqual(1, IO.Directory.GetFiles(_folder).Length)
    End Sub

    ''' <summary>置き換えが、置き換える先を残したまま失敗したら（拒否など）、元は変えず、一時ファイルを残さない。</summary>
    <TestMethod>
    Public Sub KeepsOriginalWhenReplaceFailsWithTargetIntact()
        Dim path As String = IO.Path.Combine(_folder, "doc.md")
        IO.File.WriteAllText(path, "古い")
        Assert.ThrowsExactly(Of UnauthorizedAccessException)(Sub() TransferFile.WriteBytes(path, New Byte() {65}, Nothing,
            Sub(temporary As String, target As String, backup As String)
                Throw New UnauthorizedAccessException("拒否")
            End Sub))
        Assert.AreEqual("古い", IO.File.ReadAllText(path))
        Assert.AreEqual(1, IO.Directory.GetFiles(_folder).Length)
    End Sub

    ''' <summary>ほかのアプリが開いているとき（共有違反）は、例外を投げ、元の中身も変えず、一時ファイルも退避先も残さない。</summary>
    <TestMethod>
    Public Sub SharingViolationKeepsOriginal()
        Dim path As String = IO.Path.Combine(_folder, "doc.md")
        IO.File.WriteAllText(path, "古い")
        Using holder As New IO.FileStream(path, IO.FileMode.Open, IO.FileAccess.Read, IO.FileShare.Read)
            Assert.ThrowsExactly(Of IO.IOException)(Sub() TransferFile.WriteBytes(path, New Byte() {65}))
        End Using
        Assert.AreEqual("古い", IO.File.ReadAllText(path))
        CollectionAssert.AreEqual({"doc.md"}, IO.Directory.GetFiles(_folder).Select(Function(file) IO.Path.GetFileName(file)).ToArray())
    End Sub

End Class
