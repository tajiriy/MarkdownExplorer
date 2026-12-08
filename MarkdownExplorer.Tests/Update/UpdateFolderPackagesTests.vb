Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>配布フォルダの決まり（02 §11.5。04 §10.1。M4-90）: zip の名前と版、いちばん新しい版、<c>.sha256</c> とリリースノートの名前と形。</summary>
<TestClass>
Public Class UpdateFolderPackagesTests

    Private Shared ReadOnly Sha As String = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"

    Private Shared Function FileOf(name As String, Optional size As Long = 1000) As FileEntry
        Return New FileEntry(name, FileAttributes.Normal, size, New DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc))
    End Function

    Private Shared Function FolderOf(name As String) As FileEntry
        Return New FileEntry(name, FileAttributes.Directory, 0, New DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc))
    End Function

    ''' <summary>名前は release.ps1 の zip の形だけ（大文字小文字は区別しない）。版は数 3 つ。</summary>
    <TestMethod>
    Public Sub ParsesPackageNames()
        Assert.AreEqual(New Version(0, 9, 6), UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.6-win-x64.zip"))
        Assert.AreEqual(New Version(1, 10, 0), UpdateFolderPackages.ParsePackageName("markdownexplorer-V1.10.0-WIN-X64.ZIP"), "大文字小文字は区別しない")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9-win-x64.zip"), "数 2 つ")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.6.1-win-x64.zip"), "数 4 つ")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.06-win-x64.zip"), "先頭の 0（展開の根のフォルダの名前と合わない）")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v00.9.6-win-x64.zip"), "先頭の 0")
        Assert.AreEqual(New Version(0, 0, 10), UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.0.10-win-x64.zip"), "0 だけと、0 で終わる数はよい")
        Assert.AreEqual(New Version(123456789, 0, 1), UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v123456789.0.1-win-x64.zip"), "9 桁まで")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v1234567890.0.1-win-x64.zip"), "10 桁")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.6-win-x64.zip.partial"), "書きかけ")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.6-win-x64.zip.sha256"))
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.6-win-x64.md"))
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.6-win-x86.zip"), "ほかの名前")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("Sprig-v0.9.6-win-x64.zip"))
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v０.9.6-win-x64.zip"), "全角の数字")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName("MarkdownExplorer-v0.9.6-win-x64.zip" & vbLf), "末尾の改行")
        Assert.IsNull(UpdateFolderPackages.ParsePackageName(Nothing))
    End Sub

    ''' <summary>いちばん新しい版を選ぶ（数として比べる）。フォルダ・ほかのファイルは除く。なければ Nothing。</summary>
    <TestMethod>
    Public Sub SelectsLatestPackage()
        Dim entries As FileEntry() = {
            FileOf("MarkdownExplorer-v0.9.5-win-x64.zip", 100),
            FileOf("MarkdownExplorer-v0.10.0-win-x64.zip", 300),
            FileOf("MarkdownExplorer-v0.9.9-win-x64.zip", 200),
            FolderOf("MarkdownExplorer-v9.9.9-win-x64.zip"),
            FileOf("MarkdownExplorer-v9.9.9-win-x64.zip.partial"),
            FileOf("readme.txt")}
        Dim latest As FolderPackage = UpdateFolderPackages.SelectLatest(entries)
        Assert.IsNotNull(latest)
        Assert.AreEqual(New Version(0, 10, 0), latest.Version, "0.10 は 0.9 より新しい")
        Assert.AreEqual("MarkdownExplorer-v0.10.0-win-x64.zip", latest.Entry.Name)
        Assert.AreEqual(300L, latest.Entry.Size)
        Assert.IsNull(UpdateFolderPackages.SelectLatest({FileOf("other.zip"), FolderOf("MarkdownExplorer-v1.0.0-win-x64.zip")}))
        Assert.IsNull(UpdateFolderPackages.SelectLatest(New FileEntry() {}))
    End Sub

    ''' <summary>隣に置くファイルの名前。</summary>
    <TestMethod>
    Public Sub NamesSideFiles()
        Assert.AreEqual("MarkdownExplorer-v0.9.6-win-x64.zip.sha256", UpdateFolderPackages.Sha256FileName("MarkdownExplorer-v0.9.6-win-x64.zip"))
        Assert.AreEqual("MarkdownExplorer-v0.9.6-win-x64.md", UpdateFolderPackages.NotesFileName(New Version(0, 9, 6, 0)))
    End Sub

    ''' <summary>
    ''' <c>.sha256</c>: 1 行目が 16 進 64 文字だけか、空白とファイルの名前が続く形（sha256sum。* の付く形も）。大文字は小文字にする。BOM・前後の空白は除く。
    ''' 短い・長い・16 進でない・空は形が違う（Nothing）。
    ''' </summary>
    <TestMethod>
    Public Sub ParsesSha256Files()
        Assert.AreEqual(Sha, UpdateFolderPackages.ParseSha256File(Sha))
        Assert.AreEqual(Sha, UpdateFolderPackages.ParseSha256File(Sha.ToUpperInvariant() & vbCrLf))
        Assert.AreEqual(Sha, UpdateFolderPackages.ParseSha256File(ChrW(&HFEFF) & "  " & Sha & "  MarkdownExplorer-v0.9.6-win-x64.zip" & vbLf & "second line"))
        Assert.AreEqual(Sha, UpdateFolderPackages.ParseSha256File(Sha & " *MarkdownExplorer-v0.9.6-win-x64.zip"))
        Assert.AreEqual(Sha, UpdateFolderPackages.ParseSha256File(Sha & vbTab & "name"))
        Assert.IsNull(UpdateFolderPackages.ParseSha256File(Sha.Substring(1)), "短い")
        Assert.IsNull(UpdateFolderPackages.ParseSha256File(Sha & "0"), "長い")
        Assert.IsNull(UpdateFolderPackages.ParseSha256File("g" & Sha.Substring(1)), "16 進でない")
        Assert.IsNull(UpdateFolderPackages.ParseSha256File("sha256:" & Sha), "API の digest の形ではない")
        Assert.IsNull(UpdateFolderPackages.ParseSha256File(vbCrLf & Sha), "1 行目が空")
        Assert.IsNull(UpdateFolderPackages.ParseSha256File(""))
        Assert.IsNull(UpdateFolderPackages.ParseSha256File(Nothing))
    End Sub

    ''' <summary>書く形は sha256sum の形の 1 行で、読み直すと同じ値になる。</summary>
    <TestMethod>
    Public Sub FormatsSha256Files()
        Dim text As String = UpdateFolderPackages.FormatSha256File(Sha.ToUpperInvariant(), "MarkdownExplorer-v0.9.6-win-x64.zip")
        Assert.AreEqual(Sha & "  MarkdownExplorer-v0.9.6-win-x64.zip" & vbCrLf, text)
        Assert.AreEqual(Sha, UpdateFolderPackages.ParseSha256File(text))
        Assert.ThrowsExactly(Of ArgumentException)(Function() UpdateFolderPackages.FormatSha256File(Sha.Substring(1), "a.zip"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() UpdateFolderPackages.FormatSha256File(Sha, ""))
    End Sub

    ''' <summary>配布フォルダのリリース: タグは vX.Y.Z、本文はリリースノート、ページの URL は空、zip のパスと大きさを持つ。GitHub のリリースは配布フォルダのものではない。</summary>
    <TestMethod>
    Public Sub CreatesFolderRelease()
        Dim package As FolderPackage = UpdateFolderPackages.SelectLatest({FileOf("MarkdownExplorer-v0.9.6-win-x64.zip", 4321)})
        Dim release As ReleaseInfo = ReleaseInfo.FromFolder("\\server\share\dist", package, "## 0.9.6" & vbLf & "- 変更")
        Assert.IsTrue(release.IsFromFolder)
        Assert.AreEqual("v0.9.6", release.TagName)
        Assert.AreEqual(New Version(0, 9, 6), release.Version)
        Assert.AreEqual("## 0.9.6" & vbLf & "- 変更", release.Notes)
        Assert.AreEqual("", release.PageUrl)
        Assert.IsFalse(UpdateCheck.IsAllowedPageUrl(release.PageUrl), "ページを開くボタンは出さない")
        Assert.AreEqual(0, release.Assets.Count)
        Assert.AreEqual("\\server\share\dist", release.PackageFolder)
        Assert.AreEqual("MarkdownExplorer-v0.9.6-win-x64.zip", release.PackageName)
        Assert.AreEqual("\\server\share\dist\MarkdownExplorer-v0.9.6-win-x64.zip", release.PackagePath)
        Assert.AreEqual(4321L, release.PackageSize)
        Assert.AreEqual("D:\MarkdownExplorer-v0.9.6-win-x64.zip", ReleaseInfo.FromFolder("D:\", package, Nothing).PackagePath, "ドライブの直下")
        Assert.AreEqual("", ReleaseInfo.FromFolder("D:\", package, Nothing).Notes)
        Assert.AreEqual("\\server\share\MarkdownExplorer-v0.9.6-win-x64.zip", ReleaseInfo.FromFolder("\\server\share\", package, Nothing).PackagePath, "区切りを二重にしない")
        Assert.ThrowsExactly(Of ArgumentException)(Function() ReleaseInfo.FromFolder("", package, Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() ReleaseInfo.FromFolder("D:\", Nothing, Nothing))
        Dim github As ReleaseInfo = ReleaseInfo.Parse("{ ""tag_name"": ""v0.9.6"" }")
        Assert.IsFalse(github.IsFromFolder)
        Assert.IsNull(github.PackagePath)
    End Sub

End Class
