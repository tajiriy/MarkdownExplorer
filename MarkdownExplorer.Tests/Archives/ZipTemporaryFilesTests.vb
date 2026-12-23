Imports System.IO
Imports MarkdownExplorer.Core.Archives
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の一時ファイルの片付け（RF-14。M4-359）。</summary>
<TestClass>
Public Class ZipTemporaryFilesTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Not Directory.Exists(_folder) Then Return
        For Each file As String In Directory.GetFiles(_folder, "*", SearchOption.AllDirectories)
            IO.File.SetAttributes(file, FileAttributes.Normal)
        Next
        Directory.Delete(_folder, True)
    End Sub

    Private Function Make(name As String, attributes As FileAttributes) As String
        Dim path As String = IO.Path.Combine(_folder, name)
        IO.File.WriteAllText(path, "x")
        IO.File.SetAttributes(path, attributes)
        Return path
    End Function

    <TestMethod>
    Public Sub DeleteQuietly_RemovesReadOnlyFile_AndIgnoresMissing()
        Dim log As New MemoryLog()
        Dim path As String = Make("a.txt", FileAttributes.ReadOnly)
        ZipTemporaryFiles.DeleteQuietly(log, path, "確かめ用")
        ZipTemporaryFiles.DeleteQuietly(log, path, "確かめ用")
        Assert.IsFalse(IO.File.Exists(path))
        Assert.AreEqual(0, log.Entries.Count)
    End Sub

    <TestMethod>
    Public Sub DeleteStale_RemovesHiddenTemporaries_OnlyForTheSameName()
        Dim log As New MemoryLog()
        Dim mine As String = Make(".a.zip.0123abcd.tmp", FileAttributes.Hidden)
        Dim visible As String = Make(".a.zip.0123abce.tmp", FileAttributes.Normal)
        Dim other As String = Make(".b.zip.0123abcd.tmp", FileAttributes.Hidden)
        Dim backup As String = Make(".a.zip.0123abcd.bak", FileAttributes.Hidden)
        ZipTemporaryFiles.DeleteStale(log, _folder, "a.zip", False, Nothing, "zip の一時ファイル")
        Assert.IsFalse(IO.File.Exists(mine))
        Assert.IsTrue(IO.File.Exists(visible), "隠しでないものは消さない")
        Assert.IsTrue(IO.File.Exists(other), "ほかの zip の名前のものは消さない")
        Assert.IsTrue(IO.File.Exists(backup), "退避先は includeBackups のときだけ消す")
        ZipTemporaryFiles.DeleteStale(log, _folder, "a.zip", True, ".bak", "zip の一時ファイル・退避先")
        Assert.IsFalse(IO.File.Exists(backup))
        Assert.IsTrue(IO.File.Exists(other))
    End Sub

End Class
