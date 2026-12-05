Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>フォントの欄に並べる名前（02 §10。07 §1 #259。M4-13）。</summary>
<TestClass>
Public Class FontNamesTests

    ''' <summary>前後の空白を除き、空・Nothing・縦書き用（@ で始まる）を除き、大文字小文字だけ違う重なりは最初のものを残して、大文字小文字を区別せずに並べる。</summary>
    <TestMethod>
    Public Sub ArrangesInstalledNames()
        Dim names As String() = {"Yu Gothic UI", " Meiryo UI ", "", Nothing, "@Meiryo UI", "meiryo ui", "BIZ UDPゴシック", "Arial", "arial black", "  "}
        CollectionAssert.AreEqual(New String() {"Arial", "arial black", "BIZ UDPゴシック", "Meiryo UI", "Yu Gothic UI"}, FontNames.Arrange(names).ToArray())
    End Sub

    ''' <summary>何もなければ空の一覧。</summary>
    <TestMethod>
    Public Sub EmptyWhenNothing()
        Assert.AreEqual(0, FontNames.Arrange(Nothing).Count)
        Assert.AreEqual(0, FontNames.Arrange(New String() {}).Count)
    End Sub

End Class
