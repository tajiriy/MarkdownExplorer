Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' パスの正規化・根・配下かの約束（04 §3。M4-348。RF-01・B-FS-07）。<see cref="FolderPath.Normalize(String)"/> は文字の上で、区切りの「/」→「\」・<c>\\?\</c> の除去・
''' 末尾の区切りの除去だけをする（<c>..</c>・重なった区切りは解かない）。解くのは <see cref="FolderPath.Canonicalize(String)"/>。
''' </summary>
<TestClass>
Public Class FolderPathContractTests

    <TestMethod>
    Public Sub NormalizeOnlyUnifiesSeparatorsPrefixAndTrailingSeparator()
        Assert.AreEqual("C:\a\b", FolderPath.Normalize("C:/a/b/"))
        Assert.AreEqual("C:\a\b", FolderPath.Normalize("\\?\C:\a\b\"))
        Assert.AreEqual("C:\", FolderPath.Normalize("C:"))
        Assert.AreEqual("C:\", FolderPath.Normalize("C:\\"))
        Assert.AreEqual("\\server\share\a", FolderPath.Normalize("\\?\UNC\server\share\a\"))
        Assert.AreEqual("\\server\share", FolderPath.Normalize("//server/share/"))
        Assert.IsNull(FolderPath.Normalize("a\b"))
        Assert.IsNull(FolderPath.Normalize("\\server"))
        Assert.IsNull(FolderPath.Normalize("\\.\C:\a"))
        Assert.IsNull(FolderPath.Normalize("C:a"))
    End Sub

    ''' <summary>Normalize は「..」・重なった区切りを解かない（B-FS-07 の約束）。解いた形が要るなら Canonicalize を先に通す。</summary>
    <TestMethod>
    Public Sub NormalizeKeepsDotDotAndDoubledSeparators()
        Assert.AreEqual("C:\a\..\b", FolderPath.Normalize("C:\a\..\b"))
        Assert.AreEqual("C:\a\\b", FolderPath.Normalize("C:\a\\b"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("C:\a\..\b", "C:\a"), "文字の上の前方一致（解かない）")
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\a\\b", "C:\a"), "重なった区切りは配下と見ない")
        Assert.IsTrue(FolderPath.IsSameOrUnder(FolderPath.Canonicalize("C:\a\..\b"), "C:\b"))
        Assert.IsFalse(FolderPath.IsSameOrUnder(FolderPath.Canonicalize("C:\a\..\b"), "C:\a"))
        Assert.IsTrue(FolderPath.IsSameOrUnder(FolderPath.Canonicalize("C:\a\\b"), "C:\a"))
    End Sub

    <TestMethod>
    Public Sub IsSameOrUnderIgnoresCaseAndTrailingSeparatorButNotNamePrefix()
        Assert.IsTrue(FolderPath.IsSameOrUnder("c:\DATA\x\", "C:\data"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("C:\data", "C:\data\"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\data2", "C:\data"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\data2\x", "C:\data"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("\\Server\Share\x", "\\server\share"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("\\server\share2", "\\server\share"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("\\server2\share\x", "\\server\share"))
    End Sub

    <TestMethod>
    Public Sub VolumeOfReturnsDriveOrShare()
        Assert.AreEqual("c:", FolderPath.VolumeOf("c:\a\b"))
        Assert.AreEqual("C:", FolderPath.VolumeOf("C:"))
        Assert.AreEqual("C:", FolderPath.VolumeOf("\\?\C:\a"))
        Assert.AreEqual("\\server\share", FolderPath.VolumeOf("\\server\share\a\b"))
        Assert.AreEqual("\\server\share", FolderPath.VolumeOf("\\?\UNC\server\share\"))
        Assert.AreEqual("\\server\share", FolderPath.VolumeOf("\\server\share"))
        Assert.IsNull(FolderPath.VolumeOf("\\server"))
        Assert.IsNull(FolderPath.VolumeOf("a\b"))
        Assert.IsNull(FolderPath.VolumeOf(""))
        Assert.IsNull(FolderPath.VolumeOf(Nothing))
    End Sub

    <TestMethod>
    Public Sub RootOfAndIsRootOnlyAcceptTheRootItself()
        Assert.AreEqual("C:\", FolderPath.RootOf("c:\"))
        Assert.AreEqual("C:\", FolderPath.RootOf("c:"))
        Assert.AreEqual("C:\", FolderPath.RootOf("\\?\c:\"))
        Assert.AreEqual("\\server\share", FolderPath.RootOf("\\server\share\"))
        Assert.AreEqual("\\Server\Share", FolderPath.RootOf("\\?\UNC\Server\Share"))
        Assert.IsNull(FolderPath.RootOf("C:\a"))
        Assert.IsNull(FolderPath.RootOf("\\server\share\a"))
        Assert.IsNull(FolderPath.RootOf("\\server"))
        Assert.IsNull(FolderPath.RootOf("\\.\C:\"))
        Assert.IsNull(FolderPath.RootOf("rel"))
        Assert.IsNull(FolderPath.RootOf(Nothing))
        Assert.IsTrue(FolderPath.IsRoot("D:\"))
        Assert.IsTrue(FolderPath.IsRoot("\\nas\share"))
        Assert.IsFalse(FolderPath.IsRoot("D:\x"))
        Assert.IsFalse(FolderPath.IsRoot(Nothing))
    End Sub

    <TestMethod>
    Public Sub CanonicalizeResolvesDotsAndStopsAtUncRoot()
        Assert.AreEqual("C:\b", FolderPath.Canonicalize("C:\a\..\b"))
        Assert.AreEqual("C:\a\b", FolderPath.Canonicalize("C:\a\\.\b"))
        Assert.AreEqual("\\server\share\b", FolderPath.Canonicalize("\\server\share\a\..\b"))
        Assert.IsNull(FolderPath.Canonicalize("\\server\share\.."))
        Assert.IsNull(FolderPath.Canonicalize("C:\.."))
        Assert.IsNull(FolderPath.Canonicalize("\\?\C:\a"))
    End Sub

End Class
