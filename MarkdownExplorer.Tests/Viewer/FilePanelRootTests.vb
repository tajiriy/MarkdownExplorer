Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ビューワのファイルパネルの根を替えるかの判定（02 §7.2、M4-10）。</summary>
<TestClass>
Public Class FilePanelRootTests

    ''' <summary>根と同じか配下なら True（大文字小文字・末尾の区切りは問わない。名前の前方一致は配下ではない）。</summary>
    <TestMethod>
    Public Sub DecidesWhetherFolderIsUnderRoot()
        Assert.IsTrue(FilePanelRoot.Contains("D:\docs", "D:\docs"))
        Assert.IsTrue(FilePanelRoot.Contains("D:\docs", "d:\DOCS\guide\deep\"))
        Assert.IsFalse(FilePanelRoot.Contains("D:\docs", "D:\docs2"), "名前の前方一致は配下ではない")
        Assert.IsFalse(FilePanelRoot.Contains("D:\docs\guide", "D:\docs"), "根より上")
        Assert.IsTrue(FilePanelRoot.Contains("D:\", "D:\a\b"), "ドライブの直下")
        Assert.IsTrue(FilePanelRoot.Contains("\\nas\share", "\\NAS\share\x"), "共有")
        Assert.IsFalse(FilePanelRoot.Contains(Nothing, "D:\docs"))
        Assert.IsFalse(FilePanelRoot.Contains("D:\docs", Nothing))
    End Sub

    ''' <summary>根から開くフォルダの並び（根の直下から文書のフォルダまで）。根と同じなら空、配下でなければ Nothing。</summary>
    <TestMethod>
    Public Sub ListsFoldersToOpen()
        CollectionAssert.AreEqual({"D:\docs\guide", "D:\docs\guide\deep"}, FilePanelRoot.FoldersBetween("D:\docs", "D:\docs\guide\deep"))
        CollectionAssert.AreEqual({"D:\docs\guide"}, FilePanelRoot.FoldersBetween("d:\DOCS\", "D:\docs\guide"))
        Assert.AreEqual(0, FilePanelRoot.FoldersBetween("D:\docs", "D:\docs").Count)
        CollectionAssert.AreEqual({"D:\a"}, FilePanelRoot.FoldersBetween("D:\", "D:\a"))
        Assert.IsNull(FilePanelRoot.FoldersBetween("D:\docs", "D:\other"))
        Assert.IsNull(FilePanelRoot.FoldersBetween("D:\docs\guide", "D:\docs"), "根の親")
        CollectionAssert.AreEqual({"D:\a", "D:\a\b", "D:\a\b\c"}, FilePanelRoot.FoldersBetween("D:\", "D:\a\b\c"), "ドライブの直下から何階層も")
        CollectionAssert.AreEqual({"D:\docs\guide"}, FilePanelRoot.FoldersBetween("D:/docs", "D:/docs/guide"), "/ の区切り")
        CollectionAssert.AreEqual({"D:\docs\guide"}, FilePanelRoot.FoldersBetween("\\?\D:\docs", "D:\docs\guide"), "長いパスの形")
        CollectionAssert.AreEqual({"\\nas\share\a", "\\nas\share\a\b"}, FilePanelRoot.FoldersBetween("\\NAS\share", "\\nas\share\a\b"), "共有")
    End Sub

End Class
