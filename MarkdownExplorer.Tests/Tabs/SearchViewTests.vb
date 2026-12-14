Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>履歴に残す検索結果・候補の表示と、履歴の項目（02 §3.8・§5.1。M1-89・M4-21。M4-201 でエクスプローラのフォームから移した）。</summary>
<TestClass>
Public Class SearchViewTests

    Private Shared Function NewView(rows As List(Of SearchResultRow)) As SearchView
        Return New SearchView("memo", SearchMode.Body, 2, True, False, SearchSortColumn.Location, True, False, rows, 5, "12 件", 12)
    End Function

    ''' <summary>写しは条件・並べ替え・フォーカス・件数をすべて写し、行の一覧は同じものを持つ（出し直すときに写して使う）。</summary>
    <TestMethod>
    Public Sub CopyKeepsEverythingAndSharesRows()
        Dim rows As New List(Of SearchResultRow)()
        Dim view As SearchView = NewView(rows)
        Dim copy As SearchView = view.Copy()
        Assert.AreNotSame(view, copy)
        Assert.AreSame(rows, copy.Rows)
        Assert.AreEqual("memo", copy.Query)
        Assert.AreEqual(SearchMode.Body, copy.Mode)
        Assert.AreEqual(2, copy.ScopeIndex)
        Assert.IsTrue(copy.Regex)
        Assert.IsFalse(copy.FullPath)
        Assert.AreEqual(SearchSortColumn.Location, copy.SortColumn)
        Assert.IsTrue(copy.SortDescending)
        Assert.IsFalse(copy.Candidates)
        Assert.AreEqual(5, copy.FocusedIndex)
        Assert.AreEqual("12 件", copy.CountText)
        Assert.AreEqual(12, copy.TotalCount)
    End Sub

    ''' <summary>行を手放しても、写し（複製したタブの履歴）の行は残る。逆も同じ。</summary>
    <TestMethod>
    Public Sub DroppingRowsDoesNotAffectCopy()
        Dim rows As New List(Of SearchResultRow)()
        Dim view As SearchView = NewView(rows)
        Dim copy As SearchView = view.Copy()
        view.DropRows()
        Assert.IsNull(view.Rows)
        Assert.AreSame(rows, copy.Rows)

        Dim other As SearchView = copy.Copy()
        other.DropRows()
        Assert.AreSame(rows, copy.Rows)
    End Sub

    ''' <summary>フォルダの履歴の項目は、検索結果の表示を持たない。</summary>
    <TestMethod>
    Public Sub HistoryEntryOfFolderHasNoSearchView()
        Dim entry As New HistoryEntry("C:\a", "b.md")
        Assert.AreEqual("C:\a", entry.Path)
        Assert.AreEqual("b.md", entry.FocusedName)
        Assert.IsNull(entry.SearchView)

        Dim view As SearchView = NewView(New List(Of SearchResultRow)())
        Dim searchEntry As New HistoryEntry("C:\a", Nothing, view)
        Assert.AreSame(view, searchEntry.SearchView)
        Assert.IsNull(searchEntry.FocusedName)
    End Sub

    ''' <summary>後ろのタブの検索の条件は、渡したとおりに持つ。</summary>
    <TestMethod>
    Public Sub TabSearchStateKeepsConditions()
        Dim state As New TabSearchState("x", SearchMode.All, SearchScope.Subtree, False, True)
        Assert.AreEqual("x", state.Query)
        Assert.AreEqual(SearchMode.All, state.Mode)
        Assert.AreEqual(SearchScope.Subtree, state.Scope)
        Assert.IsFalse(state.Regex)
        Assert.IsTrue(state.FullPath)
    End Sub

End Class
