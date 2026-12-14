Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' エクスプローラのペインの戻る／進むの履歴の規則（02 §3.8・§5.1。M1-16・M1-89・07 §1 #78・#83・M4-172・M4-179。M4-203 でエクスプローラのフォームから
''' Core へ移した）。
''' </summary>
<TestClass>
Public Class PaneHistoryTests

    Private Shared Function View(Optional query As String = "q", Optional candidates As Boolean = False, Optional scopeIndex As Integer = 0,
                                 Optional mode As SearchMode = SearchMode.All, Optional regex As Boolean = False, Optional fullPath As Boolean = False) As SearchView
        Return New SearchView(query, mode, scopeIndex, regex, fullPath, SearchSortColumn.Relevance, False, candidates, New List(Of SearchResultRow)(), -1, "", 0)
    End Function

    Private Shared Function Paths(pane As PaneTab) As String
        Dim items As New List(Of String)()
        For i As Integer = 0 To pane.History.Count - 1
            Dim entry As HistoryEntry = pane.History(i)
            Dim text As String = entry.Path & If(entry.SearchView Is Nothing, "", "[" & entry.SearchView.Query & "]") &
                                 If(entry.FocusedName Is Nothing, "", "(" & entry.FocusedName & ")")
            items.Add(If(i = pane.History.Index, "*" & text, text))
        Next
        Return String.Join(",", items)
    End Function

    ''' <summary>フォルダからフォルダへ: 離れる項目にフォーカスのあった名前を覚え、新しいフォルダを足す。同じフォルダを開き直したら足さない（大文字小文字を区別しない）。</summary>
    <TestMethod>
    Public Sub RecordsFolderToFolder()
        Dim pane As New PaneTab()
        Assert.IsFalse(pane.RecordNavigation("C:\a", -1, Nothing, Nothing, False))
        Assert.AreEqual("*C:\a", Paths(pane))
        Assert.IsFalse(pane.RecordNavigation("C:\b", -1, "x.md", Nothing, False))
        Assert.AreEqual("C:\a(x.md),*C:\b", Paths(pane))
        Assert.IsFalse(pane.RecordNavigation("c:\B", -1, "y.md", Nothing, False))
        Assert.AreEqual("C:\a(x.md),*C:\b(y.md)", Paths(pane))
    End Sub

    ''' <summary>フォルダの上に出していた検索結果から移ると、表示の項目を挟み（True を返す）、同じフォルダへ移っても足す。</summary>
    <TestMethod>
    Public Sub InsertsSearchViewWhenLeavingResults()
        Dim pane As New PaneTab()
        pane.RecordNavigation("C:\a", -1, Nothing, Nothing, False)
        Assert.IsTrue(pane.RecordNavigation("C:\a", -1, Nothing, View("memo"), False))
        Assert.AreEqual("C:\a,C:\a[memo],*C:\a", Paths(pane))
    End Sub

    ''' <summary>履歴から出し直した表示から移ると、その項目を離れるときの表示に置き換える（挟まない）。</summary>
    <TestMethod>
    Public Sub ReplacesShownViewWhenLeavingIt()
        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", Nothing))
        pane.History.Visit(New HistoryEntry("C:\a", "f.md", View("old")))
        Assert.IsFalse(pane.RecordNavigation("C:\b", -1, Nothing, View("new"), False))
        Assert.AreEqual("C:\a,C:\a[new](f.md),*C:\b", Paths(pane))
    End Sub

    ''' <summary>出し直した表示を閉じてフォルダ表示から移ると、その項目はフォルダの項目になる。keepResults なら表示を残す。</summary>
    <TestMethod>
    Public Sub ClosedViewBecomesFolderUnlessKeepingResults()
        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", Nothing, View("memo")))
        pane.RecordNavigation("C:\b", -1, "x.md", Nothing, False)
        Assert.AreEqual("C:\a(x.md),*C:\b", Paths(pane))

        Dim kept As New PaneTab()
        kept.History.Visit(New HistoryEntry("C:\a", Nothing, View("memo")))
        kept.RecordNavigation("C:\b", -1, "x.md", Nothing, True)
        Assert.AreEqual("C:\a[memo](x.md),*C:\b", Paths(kept))
    End Sub

    ''' <summary>戻る・進む（historyIndex が 0 以上）は位置を移すだけで、足さず、表示も挟まない。離れる項目の名前は覚える。</summary>
    <TestMethod>
    Public Sub MovesWithinHistory()
        Dim pane As New PaneTab()
        pane.RecordNavigation("C:\a", -1, Nothing, Nothing, False)
        pane.RecordNavigation("C:\b", -1, Nothing, Nothing, False)
        Assert.IsFalse(pane.RecordNavigation("C:\a", 0, "y.md", Nothing, False))
        Assert.AreEqual("*C:\a,C:\b(y.md)", Paths(pane))
        Assert.IsFalse(pane.RecordNavigation("C:\b", 1, Nothing, View("memo"), False))
        Assert.AreEqual("C:\a,*C:\b(y.md)", Paths(pane))
    End Sub

    ''' <summary>戻る・進むで、出し直した検索結果の表示から離れると、その項目を離れるときの表示に置き換えてから位置を移す（挟まない）。</summary>
    <TestMethod>
    Public Sub ReplacesShownViewWhenMovingWithinHistory()
        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", Nothing))
        pane.History.Visit(New HistoryEntry("C:\a", "f.md", View("old")))
        Assert.IsFalse(pane.RecordNavigation("C:\a", 0, Nothing, View("new"), False))
        Assert.AreEqual("*C:\a,C:\a[new](f.md)", Paths(pane))
    End Sub

    ''' <summary>
    ''' タブを替える前に今の表示を残す: フォルダ表示ならフォーカスの名前、検索結果の中で表示がなければ名前はそのまま、出し直した表示は置き換え、
    ''' フォルダの上の検索結果はすぐ後ろに入れる（進む履歴を残す）。履歴が空なら何もしない。
    ''' </summary>
    <TestMethod>
    Public Sub SavesViewBeforeSwitchingTabs()
        Dim empty As New PaneTab()
        empty.SaveView(View(), True, Nothing)
        Assert.AreEqual(0, empty.History.Count)

        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", "old.md"))
        pane.History.Visit(New HistoryEntry("C:\b", Nothing))
        pane.History.MoveTo(0)
        pane.SaveView(Nothing, False, "new.md")
        Assert.AreEqual("*C:\a(new.md),C:\b", Paths(pane))
        pane.SaveView(Nothing, True, Nothing)
        Assert.AreEqual("*C:\a(new.md),C:\b", Paths(pane))
        pane.SaveView(View("memo"), True, Nothing)
        Assert.AreEqual("C:\a(new.md),*C:\a[memo],C:\b", Paths(pane))
        pane.SaveView(View("memo2"), True, Nothing)
        Assert.AreEqual("C:\a(new.md),*C:\a[memo2],C:\b", Paths(pane))
    End Sub

    ''' <summary>検索結果を閉じて下のフォルダへ戻ると、表示はすぐ後ろの履歴になり（それより先は捨てる）、今の項目はフォルダのまま。</summary>
    <TestMethod>
    Public Sub KeepsClosedViewForForward()
        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", Nothing))
        pane.History.Visit(New HistoryEntry("C:\b", Nothing))
        pane.History.MoveTo(0)
        pane.KeepViewForForward(View("memo"))
        Assert.AreEqual("*C:\a,C:\a[memo]", Paths(pane))
    End Sub

    ''' <summary>残した条件と表示を作ったときの条件の比べ（M4-179）。</summary>
    <TestMethod>
    Public Sub ComparesSavedConditionsWithView()
        Dim saved As New TabSearchState("q", SearchMode.All, SearchScope.All, False, False)
        Assert.IsFalse(saved.DiffersFrom(View("q")))
        Assert.IsTrue(saved.DiffersFrom(View("Q")))
        Assert.IsTrue(saved.DiffersFrom(View("q", mode:=SearchMode.Files)))
        Assert.IsTrue(saved.DiffersFrom(View("q", scopeIndex:=1)))
        Assert.IsFalse(saved.DiffersFrom(View("q", scopeIndex:=-1)))
        Assert.IsTrue(saved.DiffersFrom(View("q", regex:=True)))
        Assert.IsTrue(saved.DiffersFrom(View("q", fullPath:=True)))
        ' 候補表示は、入力があれば違う
        Assert.IsTrue(saved.DiffersFrom(View("", candidates:=True)))
        Assert.IsFalse(New TabSearchState(" ", SearchMode.All, SearchScope.All, False, False).DiffersFrom(View("", candidates:=True)))
    End Sub

    ''' <summary>出し直すときに検索し直すのは、入力があり、印がある・表示を残していない・条件が違うとき。</summary>
    <TestMethod>
    Public Sub DecidesSearchAgain()
        Dim pane As New PaneTab()
        pane.History.Visit(New HistoryEntry("C:\a", Nothing, View("q")))
        Dim same As New TabSearchState("q", SearchMode.All, SearchScope.All, False, False)
        Assert.IsFalse(pane.NeedsSearchAgain(same))
        Assert.IsTrue(pane.NeedsSearchAgain(New TabSearchState("r", SearchMode.All, SearchScope.All, False, False)))
        Assert.IsFalse(pane.NeedsSearchAgain(New TabSearchState("", SearchMode.All, SearchScope.All, False, False)))
        pane.SearchAgain = True
        Assert.IsTrue(pane.NeedsSearchAgain(same))

        Dim folder As New PaneTab()
        folder.History.Visit(New HistoryEntry("C:\a", Nothing))
        Assert.IsTrue(folder.NeedsSearchAgain(same))
    End Sub

    ''' <summary>行を持っておく表示は、今のタブから順に、新しいものから数え、各ペインの今の表示は数えず手放さない。</summary>
    <TestMethod>
    Public Sub TrimsOldSearchViewsAcrossTabs()
        Dim current As New ExplorerTab()
        Dim v1 As SearchView = View("1")
        Dim v2 As SearchView = View("2")
        Dim shown As SearchView = View("shown")
        current.Panes(0).History.Visit(New HistoryEntry("C:\a", Nothing, v1))
        current.Panes(0).History.Visit(New HistoryEntry("C:\a", Nothing, v2))
        current.Panes(0).History.Visit(New HistoryEntry("C:\a", Nothing, shown))
        Dim other As New ExplorerTab()
        Dim v3 As SearchView = View("3")
        other.Panes(0).History.Visit(New HistoryEntry("C:\b", Nothing, v3))
        other.Panes(0).History.Visit(New HistoryEntry("C:\b", Nothing))

        ExplorerTab.TrimSearchViews({current, other}, 1)
        Assert.IsNotNull(shown.Rows)
        Assert.IsNotNull(v2.Rows)
        Assert.IsNull(v1.Rows)
        Assert.IsNull(v3.Rows)

        Dim w As SearchView = View("w")
        Dim tab As New ExplorerTab()
        tab.Panes(0).History.Visit(New HistoryEntry("C:\c", Nothing, w))
        tab.Panes(0).History.Visit(New HistoryEntry("C:\c", Nothing))
        ExplorerTab.TrimSearchViews({tab}, ExplorerTab.MaxSearchViewsWithRows)
        Assert.IsNotNull(w.Rows)
    End Sub

End Class
