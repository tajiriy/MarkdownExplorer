Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>標準エクスプローラで開くときの段取り（M3-20）。</summary>
<TestClass>
Public Class ExplorerRevealTests

    Private Shared Function Item(path As String, isFolder As Boolean) As Tuple(Of String, Boolean)
        Return Tuple.Create(path, isFolder)
    End Function

    Private Shared Function Describe(targets As List(Of RevealTarget)) As String()
        Return targets.Select(Function(target) target.Folder & " [" & String.Join(", ", target.Items) & "]").ToArray()
    End Function

    ''' <summary>フォルダを 1 つだけ選んでいれば、そのフォルダを開く。ファイルは、親を開いて選ぶ。</summary>
    <TestMethod>
    Public Sub OpensSingleFolderAndSelectsFiles()
        CollectionAssert.AreEqual({"C:\docs\sub []"}, Describe(ExplorerReveal.Plan({Item("C:\docs\sub\", True)})))
        CollectionAssert.AreEqual({"C:\docs [C:\docs\a.md]"}, Describe(ExplorerReveal.Plan({Item("\\?\C:\docs\a.md", False)})))
    End Sub

    ''' <summary>複数なら、親ごとに 1 つの窓で選ぶ（フォルダも選ぶ。最初に出てきた順。同じ項目は 1 回）。ドライブの直下・共有はそれ自体を開く。</summary>
    <TestMethod>
    Public Sub GroupsByParent()
        Dim targets As List(Of RevealTarget) = ExplorerReveal.Plan({
            Item("C:\docs\a.md", False), Item("D:\work\b.txt", False), Item("C:\docs\sub", True), Item("c:\DOCS\A.md", False),
            Item("\\server\share", True), Item("D:\", True), Item("rel\x.md", False)})
        CollectionAssert.AreEqual({"\\server\share []", "D:\ []", "C:\docs [C:\docs\a.md, C:\docs\sub]", "D:\work [D:\work\b.txt]"}, Describe(targets))
        Assert.AreEqual(0, ExplorerReveal.Plan(New Tuple(Of String, Boolean)() {}).Count)
    End Sub

End Class
