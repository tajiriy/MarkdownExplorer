Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>エクスプローラのタブとペインの状態（02 §5.1。M4-21・M4-165・M4-174。M4-202 でエクスプローラのフォームから移した）。</summary>
<TestClass>
Public Class ExplorerTabTests

    Private Shared Function NewView() As SearchView
        Return New SearchView("q", SearchMode.All, 0, False, False, SearchSortColumn.Relevance, False, False, New List(Of SearchResultRow)(), -1, "", 0)
    End Function

    ''' <summary>ペインの状態の複製は、履歴の位置・検索の条件・最後のフォーカス・検索し直しの印を写し、出したときに数える利用は写さない。</summary>
    <TestMethod>
    Public Sub DuplicatePaneCopiesHistoryAndState()
        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", "x.md"))
        pane.History.Visit(New HistoryEntry("C:\a", Nothing, NewView()))
        pane.History.Visit(New HistoryEntry("C:\b", Nothing))
        pane.History.MoveTo(1)
        pane.SavedSearch = New TabSearchState("q", SearchMode.All, SearchScope.All, False, False)
        pane.LastFocus = TabFocus.SearchBox
        pane.SearchAgain = True
        pane.PendingUsage = NavigationSource.Pin

        Dim copy As PaneTab = pane.Duplicate()
        Assert.AreEqual(3, copy.History.Count)
        Assert.AreEqual(1, copy.History.Index)
        Assert.AreEqual("C:\a", copy.History(0).Path)
        Assert.AreEqual("x.md", copy.History(0).FocusedName)
        Assert.AreEqual("C:\b", copy.History(2).Path)
        Assert.AreSame(pane.SavedSearch, copy.SavedSearch)
        Assert.AreEqual(TabFocus.SearchBox, copy.LastFocus)
        Assert.IsTrue(copy.SearchAgain)
        Assert.AreEqual(NavigationSource.None, copy.PendingUsage)
    End Sub

    ''' <summary>複製の履歴を進めても、検索結果の行を手放しても、元のペインの状態に響かない。</summary>
    <TestMethod>
    Public Sub DuplicatePaneDoesNotAffectOriginal()
        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", Nothing, NewView()))
        pane.History.Visit(New HistoryEntry("C:\b", Nothing))

        Dim copy As PaneTab = pane.Duplicate()
        Assert.AreNotSame(pane.History(0), copy.History(0))
        Assert.AreNotSame(pane.History(0).SearchView, copy.History(0).SearchView)
        copy.History(0).SearchView.DropRows()
        Assert.IsNotNull(pane.History(0).SearchView.Rows)

        copy.History.Visit(New HistoryEntry("C:\c", Nothing))
        Assert.AreEqual(2, pane.History.Count)
        Assert.AreEqual("C:\b", pane.History.Current.Path)
    End Sub

    ''' <summary>タブの複製は、並べ方・ペインごとの状態・アクティブなペインの位置を写し、ペインの状態は別のものになる。</summary>
    <TestMethod>
    Public Sub DuplicateTabCopiesLayoutAndPanes()
        Dim tab As New ExplorerTab()
        tab.Panes(0).History.Visit(New HistoryEntry("C:\a", Nothing))
        tab.Panes.Add(New PaneTab())
        tab.Panes(1).History.Visit(New HistoryEntry("C:\b", Nothing))
        tab.Panes.Add(New PaneTab())
        tab.Layout = PaneLayout.ThreeSideBySide
        tab.ActiveIndex = 2

        Dim copy As ExplorerTab = tab.Duplicate()
        Assert.AreEqual(3, copy.Panes.Count)
        Assert.AreEqual(PaneLayout.ThreeSideBySide, copy.Layout)
        Assert.AreEqual(2, copy.ActiveIndex)
        Assert.AreSame(copy.Panes(2), copy.ActivePane)
        Assert.AreEqual("C:\b", copy.Panes(1).History.Current.Path)
        For i As Integer = 0 To 2
            Assert.AreNotSame(tab.Panes(i), copy.Panes(i))
        Next
    End Sub

    ''' <summary>新しいタブは、空のペインの状態 1 つで、1 つ並べ・アクティブは最初のペイン。</summary>
    <TestMethod>
    Public Sub NewTabHasOneEmptyPane()
        Dim tab As New ExplorerTab()
        Assert.AreEqual(1, tab.Panes.Count)
        Assert.AreEqual(PaneLayout.One, tab.Layout)
        Assert.AreSame(tab.Panes(0), tab.ActivePane)
        Assert.AreEqual(0, tab.ActivePane.History.Count)
        Assert.AreEqual(TabFocus.List, tab.ActivePane.LastFocus)

        Dim first As New PaneTab()
        Assert.AreSame(first, New ExplorerTab(first).ActivePane)
    End Sub

End Class
