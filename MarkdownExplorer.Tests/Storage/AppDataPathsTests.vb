Imports System.IO
Imports MarkdownExplorer.Core.Storage
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class AppDataPathsTests

    ''' <summary>テストでは一時フォルダを根にして、すべてのパスがその下に来る（実際の保存先に触れない）。</summary>
    <TestMethod>
    Public Sub AllPathsAreUnderGivenRoot()
        Dim root As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Dim paths As New AppDataPaths(root)

        Assert.AreEqual(Path.GetFullPath(root), paths.Root)
        For Each target As String In {paths.SettingsFile, paths.IndexFolder, paths.IndexSnapshotFile, paths.AppDatabaseFile,
                                      paths.FullTextDatabaseFile, paths.WebView2Folder, paths.LogsFolder, paths.BackupsFolder, paths.JitProfileFolder}
            StringAssert.StartsWith(target, root & Path.DirectorySeparatorChar)
        Next
        ' パスを組み立てるだけで、フォルダは作らない
        Assert.IsFalse(Directory.Exists(root))
    End Sub

    ''' <summary>04 §11 の名前と並び。</summary>
    <TestMethod>
    Public Sub FileNamesFollowSpec()
        Dim paths As New AppDataPaths("C:\data")
        Assert.AreEqual("C:\data\settings.json", paths.SettingsFile)
        Assert.AreEqual("C:\data\index\index.bin", paths.IndexSnapshotFile)
        Assert.AreEqual("C:\data\app.db", paths.AppDatabaseFile)
        Assert.AreEqual("C:\data\fulltext.db", paths.FullTextDatabaseFile)
        Assert.AreEqual("C:\data\WebView2", paths.WebView2Folder)
        Assert.AreEqual("C:\data\logs", paths.LogsFolder)
        Assert.AreEqual("C:\data\backups", paths.BackupsFolder)
        Assert.AreEqual("C:\data\jit", paths.JitProfileFolder)
        Assert.AreEqual("C:\data\temp", paths.TempFolder)
        Assert.AreEqual("C:\data\temp\run-0a1b2c", paths.RunTempFolder("0a1b2c"))
    End Sub

    ''' <summary>起動ごとの一時フォルダの名前は英数字だけ（区切り・.. などで temp の外を指せない）。乱数は英数字の 12 文字で、毎回違う。</summary>
    <TestMethod>
    Public Sub RunTempFolderAcceptsOnlyAlphanumericIds()
        Dim paths As New AppDataPaths("C:\data")
        For Each bad As String In {Nothing, "", "..", "a\b", "a/b", "a.b", "a b", "ａ"}
            Dim id As String = bad
            Assert.ThrowsExactly(Of ArgumentException)(Function() paths.RunTempFolder(id), "受け付けない: " & If(bad, "Nothing"))
        Next
        Dim first As String = TempFolderCleaner.NewRunId()
        Assert.AreEqual(12, first.Length)
        StringAssert.Matches(first, New Text.RegularExpressions.Regex("^[0-9a-f]{12}$"))
        Assert.AreNotEqual(first, TempFolderCleaner.NewRunId())
        Assert.AreEqual("C:\data\temp\run-" & first, paths.RunTempFolder(first))
    End Sub

    ''' <summary>既定は %LOCALAPPDATA%\MarkdownExplorer（パスを組み立てるだけで、読み書きはしない）。</summary>
    <TestMethod>
    Public Sub DefaultRootIsUnderLocalAppData()
        Dim expected As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownExplorer")
        Assert.AreEqual(expected, AppDataPaths.CreateDefault().Root)
    End Sub

    ''' <summary>UNC の根と、末尾に区切りのある根も受け付ける。</summary>
    <TestMethod>
    Public Sub AcceptsUncAndTrailingSeparator()
        Assert.AreEqual("\\server\share\data\settings.json", New AppDataPaths("\\server\share\data").SettingsFile)
        Assert.AreEqual("C:\data\settings.json", New AppDataPaths("C:\data\").SettingsFile)
    End Sub

    <TestMethod>
    Public Sub RejectsRelativeOrEmptyRoot()
        ' \foo・C:foo は Path.IsPathRooted では真になるが、現在のドライブ・フォルダで解釈されるので受け付けない
        For Each root As String In {"relative\folder", "", Nothing, "\data", "C:data"}
            Assert.ThrowsExactly(Of ArgumentException)(
                Sub()
                    Dim unused As New AppDataPaths(root)
                End Sub, "根: " & If(root, "Nothing"))
        Next
    End Sub

    ''' <summary>保存データの印の名前（M2-00f）: 同じ根なら同じ（大文字小文字・末尾の区切りの違いを含む）、違う根なら違う。セッションの中だけで効く。</summary>
    <TestMethod>
    Public Sub DataLockNameDependsOnRoot()
        Dim a As String = New AppDataPaths("C:\Users\me\AppData\Local\MarkdownExplorer").DataLockName
        Assert.AreEqual(a, New AppDataPaths("c:\users\ME\appdata\local\markdownexplorer\").DataLockName)
        Assert.AreNotEqual(a, New AppDataPaths("C:\temp\MarkdownExplorer").DataLockName)
        StringAssert.StartsWith(a, "Local\MarkdownExplorer.Data.")
        Assert.AreEqual("Local\MarkdownExplorer.Data.".Length + 16, a.Length)
    End Sub

End Class
