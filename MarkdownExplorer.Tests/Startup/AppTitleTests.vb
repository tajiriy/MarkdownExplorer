Imports MarkdownExplorer.Core.Startup
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ウィンドウの題（03 §4。07 §1 #264。M4-29）。</summary>
<TestClass>
Public Class AppTitleTests

    ''' <summary>版は先頭 3 つ。2 つだけの版は 3 つ目を 0 にする。Nothing なら空。</summary>
    <TestMethod>
    Public Sub FormatsVersion()
        Assert.AreEqual("0.9.0", AppTitle.VersionText(New Version(0, 9, 0, 0)))
        Assert.AreEqual("1.2.3", AppTitle.VersionText(New Version(1, 2, 3, 4)))
        Assert.AreEqual("1.2.0", AppTitle.VersionText(New Version(1, 2)))
        Assert.AreEqual("", AppTitle.VersionText(Nothing))
    End Sub

    ''' <summary>「名前 - MarkdownExplorer 版」。名前が空ならアプリの名前と版だけ。版がなければ添えない。</summary>
    <TestMethod>
    Public Sub FormatsTitle()
        Dim version As New Version(0, 9, 0, 0)
        Assert.AreEqual("docs - MarkdownExplorer 0.9.0", AppTitle.Format("docs", version))
        Assert.AreEqual("readme.md - MarkdownExplorer 0.9.0", AppTitle.Format("readme.md", version))
        Assert.AreEqual("MarkdownExplorer 0.9.0", AppTitle.Format("", version))
        Assert.AreEqual("MarkdownExplorer 0.9.0", AppTitle.Format(Nothing, version))
        Assert.AreEqual("docs - MarkdownExplorer", AppTitle.Format("docs", Nothing))
    End Sub

End Class
