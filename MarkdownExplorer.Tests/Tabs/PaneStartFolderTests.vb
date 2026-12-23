Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>最初のフォルダを読み終える前に離れたタブの、出し直す項目（B-EX-02。M4-325）。</summary>
<TestClass>
Public Class PaneStartFolderTests

    <TestMethod>
    Public Sub EmptyHistoryUsesStartFolder()
        Dim pane As New PaneTab() With {.StartFolder = "C:\first"}
        Dim entry As HistoryEntry = pane.CurrentEntry()
        Assert.AreEqual("C:\first", entry.Path)
        Assert.IsNull(entry.FocusedName)
        Assert.IsNull(entry.SearchView)
        Assert.AreEqual(-1, pane.History.Index, "履歴は足さない（新しい移動として読む）")
    End Sub

    <TestMethod>
    Public Sub EmptyHistoryWithoutStartFolderHasNoEntry()
        Assert.IsNull(New PaneTab().CurrentEntry())
    End Sub

    <TestMethod>
    Public Sub HistoryWinsOverStartFolder()
        Dim pane As New PaneTab() With {.StartFolder = "C:\first"}
        pane.History.Visit(New HistoryEntry("C:\other", "x"))
        Assert.AreEqual("C:\other", pane.CurrentEntry().Path)
        Assert.AreEqual("x", pane.CurrentEntry().FocusedName)
    End Sub

    <TestMethod>
    Public Sub EmptyHistoryNeedsSearchAgainOnlyWithQuery()
        Dim pane As New PaneTab()
        Assert.IsFalse(pane.NeedsSearchAgain(New TabSearchState("", SearchMode.All, SearchScope.All, False, False)))
        Assert.IsTrue(pane.NeedsSearchAgain(New TabSearchState("abc", SearchMode.All, SearchScope.All, False, False)), "入力はあるが表示を残していない")
    End Sub

    <TestMethod>
    Public Sub StartSpecificationIsKeptForFirstLoad()
        Dim pane As New PaneTab() With {.StartFolder = "C:\first", .StartSelectName = "a.md", .StartUsage = MarkdownExplorer.Core.QuickAccess.NavigationSource.AddressBar, .StartAllowArchive = False}
        Assert.AreEqual("a.md", pane.CurrentEntry().FocusedName, "起動の引数の「選ぶ項目」を出し直しに渡す")
        Assert.AreEqual(MarkdownExplorer.Core.QuickAccess.NavigationSource.AddressBar, pane.StartUsage)
        Assert.IsFalse(pane.StartAllowArchive)
        Assert.IsTrue(New PaneTab().StartAllowArchive, "既定は zip の中へ入れる")
    End Sub

End Class
