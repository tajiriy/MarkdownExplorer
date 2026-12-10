Imports MarkdownExplorer.Core.Archives
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の中のパスの形（02 §5.6。04 §15。M4-104）。</summary>
<TestClass>
Public Class ArchivePathTests

    ''' <summary>zip のパスがファイルなら、zip のパスと中のパスに分ける。根は中のパスが空。</summary>
    <TestMethod>
    Public Sub SplitsPathInsideZip()
        Dim files As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"C:\work\a.zip"}
        Dim isFile As Func(Of String, Boolean) = Function(path) files.Contains(path)

        Dim inner As ArchivePath = ArchivePath.TrySplit("C:\work\a.zip\docs\README.md", isFile)
        Assert.AreEqual("C:\work\a.zip", inner.ZipPath)
        Assert.AreEqual("docs/README.md", inner.InnerPath)
        Assert.AreEqual("C:\work\a.zip\docs\README.md", inner.FullPath)
        Assert.AreEqual("README.md", inner.Name)
        Assert.AreEqual("C:\work\a.zip\docs", inner.Parent.FullPath)
        Assert.IsTrue(inner.Parent.Parent.IsRoot)
        Assert.IsNull(inner.Parent.Parent.Parent)

        Dim root As ArchivePath = ArchivePath.TrySplit("C:\work\A.ZIP", isFile)
        Assert.IsTrue(root.IsRoot)
        Assert.AreEqual("C:\work\A.ZIP", root.FullPath)
        Assert.AreEqual("A.ZIP", root.Name)
        Assert.AreEqual("C:\work\A.ZIP\x\y.txt", root.Child("x").Child("y.txt").FullPath)

        Assert.AreEqual("C:\work\a.zip\docs", ArchivePath.TrySplit("C:\work\a.zip\docs\", isFile).FullPath)
    End Sub

    ''' <summary>x.zip という名前のフォルダは zip とみなさず、その奥の zip ファイルで分ける。</summary>
    <TestMethod>
    Public Sub SkipsFoldersNamedLikeZip()
        Dim asked As New List(Of String)()
        Dim isFile As Func(Of String, Boolean) = Function(path)
                                                    asked.Add(path)
                                                    Return path = "D:\b.zip\a.zip"
                                                End Function
        Dim split As ArchivePath = ArchivePath.TrySplit("D:\b.zip\a.zip\y", isFile)
        Assert.AreEqual("D:\b.zip\a.zip", split.ZipPath)
        Assert.AreEqual("y", split.InnerPath)
        CollectionAssert.AreEqual({"D:\b.zip", "D:\b.zip\a.zip"}, asked)

        Assert.IsNull(ArchivePath.TrySplit("D:\b.zip\c", isFile))
    End Sub

    ''' <summary>.zip で終わる要素がなければ、ファイルに触れない。共有の名前（根）は zip とみなさない。</summary>
    <TestMethod>
    Public Sub DoesNotTouchFilesWithoutZipSegment()
        Dim isFile As Func(Of String, Boolean) = Function(path)
                                                    Throw New AssertFailedException("呼ばない: " & path)
                                                End Function
        Assert.IsNull(ArchivePath.TrySplit("C:\work\docs\a.md", isFile))
        Assert.IsNull(ArchivePath.TrySplit("C:\work\azip", isFile))
        Assert.IsNull(ArchivePath.TrySplit("\\server\share.zip\a", isFile))
        Assert.IsNull(ArchivePath.TrySplit("", isFile))
        Assert.IsNull(ArchivePath.TrySplit("\\?\C:\a.zip\b", isFile))
    End Sub

    ''' <summary>共有の中の zip と、長いパスの zip。</summary>
    <TestMethod>
    Public Sub SplitsUncAndLongPaths()
        Dim unc As ArchivePath = ArchivePath.TrySplit("\\server\share\a.zip\d", Function(path) path = "\\server\share\a.zip")
        Assert.AreEqual("\\server\share\a.zip", unc.ZipPath)
        Assert.AreEqual("d", unc.InnerPath)

        Dim longFolder As String = "C:\" & String.Join("\", Enumerable.Repeat(New String("x"c, 50), 6))
        Dim longZip As String = longFolder & "\long.zip"
        Dim split As ArchivePath = ArchivePath.TrySplit(longZip & "\inner\" & New String("y"c, 100) & ".md", Function(path) path = longZip)
        Assert.AreEqual(longZip, split.ZipPath)
        Assert.AreEqual("inner/" & New String("y"c, 100) & ".md", split.InnerPath)
    End Sub

    ''' <summary>中のパスは区切りを / にそろえ、空の要素と . を除く。</summary>
    <TestMethod>
    Public Sub NormalizesInnerPath()
        Assert.AreEqual("a/b/c", ArchivePath.Create("C:\a.zip", "\a\\b/./c/").InnerPath)
        Assert.AreEqual("C:\a.zip\a\b", ArchivePath.Combine("C:\a.zip", "a/b/"))
        Assert.AreEqual("C:\a.zip", ArchivePath.Combine("C:\a.zip", "/"))
        Assert.IsTrue(ArchivePath.IsZipName("Data.Zip"))
        Assert.IsFalse(ArchivePath.IsZipName("zip"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ArchivePath.Create("C:\a.zip", "").Child("a/b"))
    End Sub

    ''' <summary>取り出せる名前の確かめ（Zip Slip・Windows で使えない名前）。</summary>
    <TestMethod>
    Public Sub ChecksExtractableNames()
        Assert.AreEqual(ArchiveNameProblem.None, ArchivePath.CheckExtractable("docs/a.md"))
        Assert.AreEqual(ArchiveNameProblem.None, ArchivePath.CheckExtractable("./docs/a.md"))
        Assert.AreEqual(ArchiveNameProblem.None, ArchivePath.CheckExtractable("docs/"))
        Assert.AreEqual(ArchiveNameProblem.None, ArchivePath.CheckExtractable(" leading.txt"))
        For Each outside As String In {"../a.txt", "a/../../b.txt", "a/..", "/etc/passwd", "\abs.txt", "C:/x.txt", "c:x.txt"}
            Assert.AreEqual(ArchiveNameProblem.OutsidePath, ArchivePath.CheckExtractable(outside), outside)
        Next
        For Each invalid As String In {"", "/", "a:b.txt", "a/b?.txt", "CON", "con.txt", "dir/NUL.md", "trail.", "space /x.txt", "tab" & vbTab & ".txt"}
            Dim problem As ArchiveNameProblem = ArchivePath.CheckExtractable(invalid)
            Assert.AreNotEqual(ArchiveNameProblem.None, problem, invalid)
        Next
        Assert.AreEqual(ArchiveNameProblem.InvalidName, ArchivePath.CheckExtractable("ab:stream.txt"))
    End Sub

End Class
