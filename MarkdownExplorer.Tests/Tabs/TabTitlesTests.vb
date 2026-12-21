Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>タブの見出し（02 §5.1。M4-19）。</summary>
<TestClass>
Public Class TabTitlesTests

    ''' <summary>フォルダは名前、ドライブの直下は「C:」、共有の直下は共有の名前。</summary>
    <TestMethod>
    Public Sub NamesFolders()
        Assert.AreEqual("docs", TabTitles.ForFolder("C:\Users\me\docs"))
        Assert.AreEqual("docs", TabTitles.ForFolder("C:\Users\me\docs\"))
        Assert.AreEqual("C:", TabTitles.ForFolder("C:\"))
        Assert.AreEqual("share", TabTitles.ForFolder("\\server\share"))
        Assert.AreEqual("share", TabTitles.ForFolder("\\server\share\"))
        Assert.AreEqual("sub", TabTitles.ForFolder("\\server\share\sub"))
        Assert.AreEqual("C:", TabTitles.ForFolder("C:"))
        Assert.AreEqual("C:", TabTitles.ForFolder("C:\\\\"))
        Assert.AreEqual("\\server", TabTitles.ForFolder("\\server"), "共有の名前がない")
        Assert.AreEqual("", TabTitles.ForFolder(""))
        Assert.AreEqual("", TabTitles.ForFolder(Nothing))
        Assert.AreEqual("ドライブ／ネットワーク", TabTitles.ForFolder(DriveListLocation.Path), "ドライブの一覧（M4-266）")
    End Sub

    ''' <summary>検索結果は「検索: クエリ」。</summary>
    <TestMethod>
    Public Sub NamesSearches()
        Assert.AreEqual("検索: readme", TabTitles.ForSearch("  readme "))
        Assert.AreEqual("検索: ", TabTitles.ForSearch(Nothing))
        Assert.AreEqual("よく使う・最近使った", TabTitles.Candidates)
    End Sub

End Class
