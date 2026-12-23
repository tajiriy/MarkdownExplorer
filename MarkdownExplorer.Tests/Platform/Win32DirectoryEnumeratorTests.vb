Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>FindFirstFileExW による列挙（本体の Platform）を、一時フォルダの中で確かめる。</summary>
<TestClass>
Public Class Win32DirectoryEnumeratorTests

    Private _root As String

    <TestInitialize>
    Public Sub CreateTree()
        _root = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(Path.Combine(_root, "docs"))
        File.WriteAllText(Path.Combine(_root, "README.md"), "# 見出し")
        File.WriteAllBytes(Path.Combine(_root, "data.bin"), New Byte(1233) {})
    End Sub

    <TestCleanup>
    Public Sub DeleteTree()
        If Directory.Exists(LongPath.ToExtended(_root)) Then Directory.Delete(LongPath.ToExtended(_root), True)
    End Sub

    Private Shared Function List(path As String) As List(Of FileEntry)
        Return New Win32DirectoryEnumerator().Enumerate(path, CancellationToken.None).OrderBy(Function(entry) entry.Name, StringComparer.Ordinal).ToList()
    End Function

    <TestMethod>
    Public Sub ListsFilesAndFolders()
        Dim entries As List(Of FileEntry) = List(_root)
        CollectionAssert.AreEqual({"README.md", "data.bin", "docs"}, entries.Select(Function(entry) entry.Name).ToArray())
        Dim data As FileEntry = entries(1)
        Assert.AreEqual(1234L, data.Size)
        Assert.IsFalse(data.IsDirectory)
        Assert.IsTrue(entries(2).IsDirectory)
        Assert.AreEqual(0L, entries(2).Size)
        Assert.IsTrue(Math.Abs((data.LastWriteTimeUtc - File.GetLastWriteTimeUtc(Path.Combine(_root, "data.bin"))).TotalSeconds) < 1)
    End Sub

    <TestMethod>
    Public Sub EmptyFolderHasNoEntries()
        Assert.AreEqual(0, List(Path.Combine(_root, "docs")).Count)
    End Sub

    ''' <summary>260 文字を超えるパスも列挙できる（\\?\ を付けて呼ぶ。04 §4.3）。</summary>
    <TestMethod>
    Public Sub ListsLongPath()
        Dim deep As String = _root
        While deep.Length < 300
            deep = Path.Combine(deep, "長いフォルダの名前_0123456789")
        End While
        Directory.CreateDirectory(LongPath.ToExtended(deep))
        File.WriteAllText(LongPath.ToExtended(Path.Combine(deep, "a.md")), "x")
        Dim entries As List(Of FileEntry) = List(deep)
        Assert.AreEqual(1, entries.Count)
        Assert.AreEqual("a.md", entries(0).Name)
    End Sub

    <TestMethod>
    Public Sub MissingFolderThrowsDirectoryNotFound()
        Assert.ThrowsExactly(Of DirectoryNotFoundException)(
            Sub()
                List(Path.Combine(_root, "ない", "さらにない"))
            End Sub)
    End Sub

    ''' <summary>途中で列挙をやめても（破棄すれば）ハンドルを閉じる。閉じていないと、フォルダを消すときに共有違反になる。</summary>
    <TestMethod>
    Public Sub AbandonedEnumerationClosesHandle()
        Dim first As FileEntry = New Win32DirectoryEnumerator().Enumerate(_root, CancellationToken.None).First()
        Assert.IsNotNull(first)
        Directory.Delete(_root, True)
        Assert.IsFalse(Directory.Exists(_root))
    End Sub

    <TestMethod>
    Public Sub CancellationStopsEnumeration()
        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(
                Sub()
                    Dim unused As List(Of FileEntry) = New Win32DirectoryEnumerator().Enumerate(_root, source.Token).ToList()
                End Sub)
        End Using
    End Sub
    ''' <summary>属性（隠し・システム・読み取り専用）を返す。ジャンクションにはリパースポイントの印が付く（T-10）。</summary>
    <TestMethod>
    Public Sub ReportsAttributes()
        Dim hidden As String = Path.Combine(_root, "h.txt")
        File.WriteAllText(hidden, "x")
        File.SetAttributes(hidden, FileAttributes.Hidden Or FileAttributes.System Or FileAttributes.ReadOnly)
        Dim entry As FileEntry = List(_root).Single(Function(e) e.Name = "h.txt")
        Assert.IsTrue(entry.IsHidden)
        Assert.IsTrue(entry.IsSystem)
        Assert.IsTrue((entry.Attributes And FileAttributes.ReadOnly) <> 0)
        Assert.IsFalse(entry.IsReparsePoint)
        Dim link As String = Path.Combine(_root, "link")
        Using mklink As Diagnostics.Process = Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J """ & link & """ """ & Path.Combine(_root, "docs") & """") With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True})
            mklink.StandardOutput.ReadToEnd()
            mklink.WaitForExit()
        End Using
        Assert.IsTrue(Directory.Exists(link), "ジャンクションを作れなかった")
        Dim junction As FileEntry = List(_root).Single(Function(e) e.Name = "link")
        Assert.IsTrue(junction.IsDirectory)
        Assert.IsTrue(junction.IsReparsePoint)
        ' 後始末: リンクだけを消し、読み取り専用を外す
        Directory.Delete(link, False)
        File.SetAttributes(hidden, FileAttributes.Normal)
    End Sub

    ''' <summary>末尾にピリオドや空白がある名前（\\?\ でだけ作れる）を、削らずにそのまま返す（T-10）。</summary>
    <TestMethod>
    Public Sub KeepsTrailingPeriodAndSpaceInNames()
        File.WriteAllText(LongPath.ToExtended(Path.Combine(_root, "dot.")), "x")
        File.WriteAllText(LongPath.ToExtended(Path.Combine(_root, "space ")), "x")
        Dim names As List(Of String) = List(_root).Select(Function(e) e.Name).ToList()
        CollectionAssert.Contains(names, "dot.")
        CollectionAssert.Contains(names, "space ")
    End Sub

End Class
