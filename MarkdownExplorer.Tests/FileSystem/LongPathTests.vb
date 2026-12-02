Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class LongPathTests

    <TestMethod>
    Public Sub ConvertsDriveAndUncPaths()
        Assert.AreEqual("\\?\C:\data\a.md", LongPath.ToExtended("C:\data\a.md"))
        Assert.AreEqual("\\?\C:\data", LongPath.ToExtended("C:/data/"))
        Assert.AreEqual("\\?\C:\", LongPath.ToExtended("C:\"))
        Assert.AreEqual("\\?\UNC\server\share\a", LongPath.ToExtended("\\server\share\a\"))
        Assert.AreEqual("\\?\D:\x", LongPath.ToExtended("\\?\D:\x"), "すでに付いていればそのまま")
        Assert.AreEqual("\\?\UNC\server\share", LongPath.ToExtended("\\server\share"), "共有のルート")
        Assert.AreEqual("\\?\UNC\server\share\a", LongPath.ToExtended("//server/share/a"), "スラッシュ")
    End Sub

    <TestMethod>
    Public Sub RejectsRelativePaths()
        ' 相対パス、現在のドライブ・フォルダで解釈されるもの、デバイスのパス、共有名のない UNC
        For Each path As String In {"data\a.md", "\data", "C:data", "", "\\.\C:", "\\server", "\\server\"}
            Assert.ThrowsExactly(Of ArgumentException)(
                Sub()
                    LongPath.ToExtended(path)
                End Sub, "パス: " & path)
        Next
    End Sub

    <TestMethod>
    Public Sub ConvertsBackToNormal()
        Assert.AreEqual("C:\data", LongPath.ToNormal("\\?\C:\data"))
        Assert.AreEqual("\\server\share\a", LongPath.ToNormal("\\?\UNC\server\share\a"))
        Assert.AreEqual("\\server\share\a", LongPath.ToNormal(LongPath.ToExtended("\\server\share\a")), "行って戻る")
        Assert.AreEqual("C:\data", LongPath.ToNormal("C:\data"))
    End Sub

End Class

<TestClass>
Public Class FileEntryTests

    <TestMethod>
    Public Sub DetectsCloudOnlyAndFolders()
        ' FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS（OneDrive のクラウドのみ）
        Dim cloud As New FileEntry("a.md", CType(&H400000 Or FileAttributes.Archive, FileAttributes), 10, DateTime.UtcNow)
        Assert.IsTrue(cloud.IsCloudOnly)
        Assert.IsFalse(cloud.IsDirectory)
        Dim folder As New FileEntry("docs", FileAttributes.Directory Or FileAttributes.Hidden, 0, DateTime.UtcNow)
        Assert.IsTrue(folder.IsDirectory)
        Assert.IsTrue(folder.IsHidden)
        Assert.IsFalse(folder.IsCloudOnly)
    End Sub

End Class
