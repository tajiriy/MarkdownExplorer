Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Storage
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>起動ごとの一時フォルダの片付け（04 §11・§15。M4-107）。一時フォルダの中だけで確かめる。</summary>
<TestClass>
Public Class TempFolderCleanerTests

    Private _temp As String

    <TestInitialize>
    Public Sub CreateFolder()
        _temp = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"), "temp")
        Directory.CreateDirectory(_temp)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        Dim root As String = Path.GetDirectoryName(_temp)
        If Not Directory.Exists(root) Then Return
        For Each file As String In Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            IO.File.SetAttributes(file, FileAttributes.Normal)
        Next
        Directory.Delete(root, True)
    End Sub

    Private Function WriteFile(relativePath As String) As String
        Dim path As String = IO.Path.Combine(_temp, relativePath)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
        IO.File.WriteAllText(path, "x")
        Return path
    End Function

    ''' <summary>前の起動の run-* を中身ごと消し、今の起動のもの・run- で始まらないものは残す。読み取り専用のファイルも消す。</summary>
    <TestMethod>
    Public Sub DeletesPreviousRunsButKeepsCurrent()
        WriteFile("run-old1\zip\0123456789abcdef\docs\a.md")
        Dim readOnlyFile As String = WriteFile("run-old2\copy\x\b.txt")
        IO.File.SetAttributes(readOnlyFile, FileAttributes.ReadOnly)
        Dim currentFile As String = WriteFile("run-now\zip\c.md")
        Dim other As String = WriteFile("other\d.txt")
        Dim result As TempCleanupResult = TempFolderCleaner.CleanUp(_temp, Path.Combine(_temp, "RUN-NOW\"), NullLog.Instance, CancellationToken.None)
        Assert.AreEqual(2, result.DeletedFolders)
        Assert.AreEqual(0, result.KeptFolders)
        Assert.IsFalse(Directory.Exists(Path.Combine(_temp, "run-old1")))
        Assert.IsFalse(Directory.Exists(Path.Combine(_temp, "run-old2")))
        Assert.IsTrue(IO.File.Exists(currentFile), "今の起動のものは消さない（大文字小文字・末尾の区切りの違いは同じとみなす）")
        Assert.IsTrue(IO.File.Exists(other), "run- で始まらないものは消さない")
    End Sub

    ''' <summary>使われているファイルは残して進み（ほかのフォルダは消す）、残した数を返す。ないフォルダでは何もしない。</summary>
    <TestMethod>
    Public Sub KeepsFilesInUseAndContinues()
        Dim busy As String = WriteFile("run-a\zip\busy.md")
        Dim free As String = WriteFile("run-a\zip\free.md")
        WriteFile("run-b\copy\c.txt")
        Using IO.File.Open(busy, FileMode.Open, FileAccess.Read, FileShare.None)
            Dim result As TempCleanupResult = TempFolderCleaner.CleanUp(_temp, Path.Combine(_temp, "run-now"), NullLog.Instance, CancellationToken.None)
            Assert.AreEqual(1, result.DeletedFolders)
            Assert.AreEqual(1, result.KeptFolders)
            Assert.AreEqual(1, result.KeptFiles)
        End Using
        Assert.IsTrue(IO.File.Exists(busy))
        Assert.IsFalse(IO.File.Exists(free), "使われていないファイルは消す")
        Assert.IsFalse(Directory.Exists(Path.Combine(_temp, "run-b")))
        ' 次の起動で消える
        Assert.AreEqual(1, TempFolderCleaner.CleanUp(_temp, Path.Combine(_temp, "run-now"), NullLog.Instance, CancellationToken.None).DeletedFolders)
        Assert.IsFalse(Directory.Exists(Path.Combine(_temp, "run-a")))
        Dim missing As TempCleanupResult = TempFolderCleaner.CleanUp(Path.Combine(_temp, "none"), Nothing, NullLog.Instance, CancellationToken.None)
        Assert.AreEqual(0, missing.DeletedFolders)
    End Sub

    ''' <summary>ジャンクションの中には降りない（リンクだけを消し、リンク先の中身は残す）。</summary>
    <TestMethod>
    Public Sub DoesNotFollowJunctions()
        Dim target As String = Path.Combine(Path.GetDirectoryName(_temp), "outside")
        Directory.CreateDirectory(target)
        Dim kept As String = Path.Combine(target, "keep.txt")
        IO.File.WriteAllText(kept, "x")
        Directory.CreateDirectory(Path.Combine(_temp, "run-old"))
        Dim link As String = Path.Combine(_temp, "run-old", "link")
        ' ジャンクションは管理者でなくても作れる
        Using mklink As Diagnostics.Process = Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J """ & link & """ """ & target & """") With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True})
            mklink.StandardOutput.ReadToEnd()
            mklink.WaitForExit()
        End Using
        Assert.IsTrue(Directory.Exists(link), "ジャンクションを作れなかった")
        TempFolderCleaner.CleanUp(_temp, Nothing, NullLog.Instance, CancellationToken.None)
        Assert.IsFalse(Directory.Exists(Path.Combine(_temp, "run-old")))
        Assert.IsTrue(IO.File.Exists(kept), "リンク先の中身を消さない")
    End Sub
    ''' <summary>
    ''' run-* そのものがジャンクションのとき、リンクだけを消し、リンク先の中身には降りない（T-10）。
    ''' </summary>
    <TestMethod>
    Public Sub RunFolderThatIsItselfAJunctionIsRemovedWithoutFollowing()
        Dim target As String = Path.Combine(Path.GetDirectoryName(_temp), "outside2")
        Directory.CreateDirectory(target)
        Dim kept As String = Path.Combine(target, "keep.txt")
        IO.File.WriteAllText(kept, "x")
        Dim link As String = Path.Combine(_temp, "run-link")
        Using mklink As Diagnostics.Process = Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J """ & link & """ """ & target & """") With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True})
            mklink.StandardOutput.ReadToEnd()
            mklink.WaitForExit()
        End Using
        Assert.IsTrue(Directory.Exists(link), "ジャンクションを作れなかった")
        Dim result As TempCleanupResult = TempFolderCleaner.CleanUp(_temp, Nothing, NullLog.Instance, CancellationToken.None)
        Assert.AreEqual(1, result.DeletedFolders)
        Assert.IsFalse(Directory.Exists(link), "リンクを消した")
        Assert.IsTrue(IO.File.Exists(kept), "リンク先の中身を消さない")
    End Sub

    ''' <summary>run- で始まるファイル（フォルダでないもの）は、フォルダとして扱わず、そのまま残す（T-10）。</summary>
    <TestMethod>
    Public Sub RunPrefixedFileIsLeftAlone()
        Dim file As String = WriteFile("run-file")
        Dim result As TempCleanupResult = TempFolderCleaner.CleanUp(_temp, Nothing, NullLog.Instance, CancellationToken.None)
        Assert.AreEqual(0, result.DeletedFolders)
        Assert.IsTrue(IO.File.Exists(file))
    End Sub

End Class
