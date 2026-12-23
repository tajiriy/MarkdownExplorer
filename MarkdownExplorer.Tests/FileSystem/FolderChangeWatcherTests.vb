Imports System.IO
Imports System.Collections.Concurrent
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>フォルダの変更を見張る部品（RF-14。M4-359c）。一時フォルダの実際の <c>FileSystemWatcher</c> で確かめる（時間に頼らず、条件を待つ）。</summary>
<TestClass>
Public Class FolderChangeWatcherTests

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

    <TestMethod>
    Public Sub ReportsCreatedAndRenamedFiles_WithScope()
        Dim paths As New ConcurrentQueue(Of String)()
        Dim renamed As Integer = 0
        Dim sameScope As Boolean = True
        Using watcher As FileSystemWatcher = FolderChangeWatcher.Create(_folder, True, "long", "missing",
            Sub(sender, scope, e)
                ' 範囲は、整えたパスで持つ（一時フォルダのパスの書き方に左右されないように、同じ整え方で比べる）
                If Not String.Equals(scope.WatchPath, FolderPath.Normalize(_folder), StringComparison.OrdinalIgnoreCase) Then sameScope = False
                paths.Enqueue(e.FullPath)
                If TypeOf e Is RenamedEventArgs Then Threading.Interlocked.Increment(renamed)
            End Sub,
            Sub(sender, e)
            End Sub)
            Assert.IsTrue(watcher.EnableRaisingEvents)
            Assert.IsFalse(watcher.IncludeSubdirectories)
            Dim first As String = Path.Combine(_folder, "a.css")
            File.WriteAllText(first, "x")
            Assert.IsTrue(WaitFor.Until(Function() paths.Contains(first)), "作成の知らせ")
            File.Move(first, Path.Combine(_folder, "b.css"))
            Assert.IsTrue(WaitFor.Until(Function() Threading.Volatile.Read(renamed) > 0), "名前の変更の知らせ")
            Assert.IsTrue(sameScope)
        End Using
    End Sub

    <TestMethod>
    Public Sub MissingFolder_ThrowsWhenRequired()
        Dim missing As String = Path.Combine(_folder, "none")
        Dim thrown As DirectoryNotFoundException = Assert.ThrowsExactly(Of DirectoryNotFoundException)(
            Sub() FolderChangeWatcher.Create(missing, True, "long", "missing", Sub(s, c, e) Exit Sub, Sub(s, e) Exit Sub))
        Assert.AreEqual("missing", thrown.Message)
    End Sub

    <TestMethod>
    Public Sub RejectsNullCallbacks()
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub() FolderChangeWatcher.Create(_folder, True, "long", "missing", Nothing, Sub(s, e) Exit Sub))
    End Sub

End Class
