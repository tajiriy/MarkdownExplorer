Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>文字だけでパスを解く <see cref="FolderPath.Canonicalize(String)"/>（M4-283。S-01）。</summary>
<TestClass>
Public Class FolderPathCanonicalizeTests

    ''' <summary>~ を含む短い名前・$ を含む名前は、展開も問い合わせもせず、そのまま返る（Path.GetFullPath は GetLongPathName で相手に問い合わせる）。</summary>
    <TestMethod>
    Public Sub KeepsShortNameLookingSegments()
        Assert.AreEqual("\\server\share\a~1.png", FolderPath.Canonicalize("\\server\share\a~1.png"))
        Assert.AreEqual("C:\dir\~$x.md", FolderPath.Canonicalize("C:\dir\~$x.md"))
        Assert.AreEqual("C:\PROGRA~1\x.txt", FolderPath.Canonicalize("C:\PROGRA~1\x.txt"))
    End Sub

    <TestMethod>
    Public Sub ResolvesDotsAndSeparators()
        Assert.AreEqual("C:\b", FolderPath.Canonicalize("C:\a\..\b"))
        Assert.AreEqual("C:\a\b", FolderPath.Canonicalize("C:\a\.\b"))
        Assert.AreEqual("C:\a\b", FolderPath.Canonicalize("C:/a//b"))
        Assert.AreEqual("C:\", FolderPath.Canonicalize("C:\a\.."))
        Assert.AreEqual("C:\", FolderPath.Canonicalize("C:\"))
        Assert.AreEqual("\\s\sh\x", FolderPath.Canonicalize("\\s\sh\a\..\x"))
        Assert.AreEqual("\\s\sh", FolderPath.Canonicalize("\\s\sh"))
        Assert.AreEqual("\\s\sh\a", FolderPath.Canonicalize("\\s\sh\\\a"))
        ' 名前の末尾の「.」と空白は落ちる
        Assert.AreEqual("C:\a", FolderPath.Canonicalize("C:\a. "))
    End Sub

    ''' <summary>入力が区切りで終わるときは、結果も区切りで終わる（根のドライブは C:\ のまま）。</summary>
    <TestMethod>
    Public Sub KeepsTrailingSeparator()
        Assert.AreEqual("C:\a\b\", FolderPath.Canonicalize("C:\a\b\"))
        Assert.AreEqual("C:\a\", FolderPath.Canonicalize("C:\a\b\..\"))
        Assert.AreEqual("\\s\sh\a\", FolderPath.Canonicalize("\\s\sh\a/"))
        Assert.AreEqual("C:\a\b", FolderPath.Canonicalize("C:\a\b"))
    End Sub

    ''' <summary>根より上へ出るものは Nothing（clampAtRoot なら根で止める）。</summary>
    <TestMethod>
    Public Sub DoesNotGoAboveRoot()
        Assert.IsNull(FolderPath.Canonicalize("C:\a\..\..\b"))
        Assert.IsNull(FolderPath.Canonicalize("C:\.."))
        Assert.IsNull(FolderPath.Canonicalize("\\s\sh\..\x"))
        Assert.AreEqual("C:\b", FolderPath.Canonicalize("C:\a\..\..\b", clampAtRoot:=True))
        Assert.AreEqual("\\s\sh\x", FolderPath.Canonicalize("\\s\sh\..\x", clampAtRoot:=True))
    End Sub

    <TestMethod>
    Public Sub RejectsNonAbsoluteAndDeviceForms()
        For Each path As String In {Nothing, "", "a\b", "\a", "C:a", "C:", "\\?\C:\a", "\\.\C:\a", "\\?\UNC\s\sh\a", "\\", "\\server", "\\server\", "\\\s\sh",
                                    "C:\a:stream", "C:\a" & vbLf & "b", "C:\a|b", "//?/C:/a", "https://x/y"}
            Assert.IsNull(FolderPath.Canonicalize(path), If(path, "(Nothing)"))
        Next
    End Sub

    ''' <summary>文書に書かれた ~ を含む UNC は、解く段階で何も問い合わせない（時間が掛からず、そのまま仮想 URL になる）。</summary>
    <TestMethod>
    Public Sub UrlRewriterDoesNotLookUpShortNames()
        Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
        Dim result As String = UrlRewriter.RewriteUrl("\\localhost\mdx-nosuch-share\x\a~1.png", "C:\docs\a.md", isImage:=True)
        watch.Stop()
        Dim path As String = Nothing
        Dim fragment As String = Nothing
        Assert.IsTrue(LocalFileUrl.TryGetPath(result, path, fragment), result)
        Assert.AreEqual("\\localhost\mdx-nosuch-share\x\a~1.png", path)
        Assert.IsTrue(watch.ElapsedMilliseconds < 2000, watch.ElapsedMilliseconds & " ms")
    End Sub

End Class
