Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>サイドバーの項目の種類と操作から何をするか（02 §4.1。07 §1 #265。M4-30）。</summary>
<TestClass>
Public Class SidebarActionsTests

    ''' <summary>クリック・Enter: フォルダは移り、ファイルは Markdown もほかのファイルも開かずに場所を出す。</summary>
    <TestMethod>
    Public Sub ClickRevealsFilesWithoutOpening()
        Assert.AreEqual(SidebarAction.Navigate, SidebarActions.ActionFor(True, False, SidebarGesture.Click))
        Assert.AreEqual(SidebarAction.Reveal, SidebarActions.ActionFor(False, True, SidebarGesture.Click))
        Assert.AreEqual(SidebarAction.Reveal, SidebarActions.ActionFor(False, False, SidebarGesture.Click), "Markdown 以外もクリックでは開かない")
    End Sub

    ''' <summary>ダブルクリック: ファイルは開き、フォルダは（1 回目で移っているので）何もしない。</summary>
    <TestMethod>
    Public Sub DoubleClickOpensFilesOnly()
        Assert.AreEqual(SidebarAction.Open, SidebarActions.ActionFor(False, True, SidebarGesture.DoubleClick))
        Assert.AreEqual(SidebarAction.Open, SidebarActions.ActionFor(False, False, SidebarGesture.DoubleClick))
        Assert.AreEqual(SidebarAction.None, SidebarActions.ActionFor(True, False, SidebarGesture.DoubleClick))
    End Sub

    ''' <summary>中クリック・Ctrl+Enter: フォルダは新しいタブ、Markdown は新しいビューワ、ほかのファイルは何もしない（今までどおり）。</summary>
    <TestMethod>
    Public Sub NewTabKeepsPreviousBehavior()
        Assert.AreEqual(SidebarAction.OpenInNewTab, SidebarActions.ActionFor(True, False, SidebarGesture.NewTab))
        Assert.AreEqual(SidebarAction.OpenInNewViewer, SidebarActions.ActionFor(False, True, SidebarGesture.NewTab))
        Assert.AreEqual(SidebarAction.None, SidebarActions.ActionFor(False, False, SidebarGesture.NewTab))
    End Sub

End Class
