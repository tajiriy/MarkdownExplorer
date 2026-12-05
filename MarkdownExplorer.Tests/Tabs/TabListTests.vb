Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>エクスプローラのタブの並び（02 §5.1。M4-25）。</summary>
<TestClass>
Public Class TabListTests

    Private Shared Function Names(list As TabList(Of String)) As String
        Return String.Join(",", list.Items.Select(Function(item) If(item Is list.Current, "*" & item, item)))
    End Function

    ''' <summary>新しいタブ（Ctrl+T・＋）は今のタブのすぐ右に入れる。今のタブにするのは呼ぶ側。</summary>
    <TestMethod>
    Public Sub InsertsNewTabRightOfCurrent()
        Dim list As New TabList(Of String)("a")
        Assert.AreEqual(1, list.InsertAfterCurrent("b"))
        Assert.AreEqual("*a,b", Names(list))
        list.Select("b")
        list.InsertAfterCurrent("c")
        list.Select("a")
        Assert.AreEqual(1, list.InsertAfterCurrent("d"))
        Assert.AreEqual("*a,d,b,c", Names(list))
    End Sub

    ''' <summary>後ろに開くタブは、続けて開いたら開いた順に右へ並べ、今のタブを替えたら今のタブのすぐ右からやり直す。</summary>
    <TestMethod>
    Public Sub InsertsBackgroundTabsInOpenedOrder()
        Dim list As New TabList(Of String)("a")
        list.InsertAfterCurrent("z")
        list.InsertBackground("b")
        list.InsertBackground("c")
        list.InsertBackground("d")
        Assert.AreEqual("*a,b,c,d,z", Names(list))
        Assert.AreEqual("d", list.LastBackground)
        list.Select("z")
        Assert.IsNull(list.LastBackground, "切り替えたら忘れる")
        list.InsertBackground("e")
        Assert.AreEqual("a,b,c,d,*z,e", Names(list))
        list.Select("a")
        list.InsertAfterCurrent("f")
        list.InsertBackground("g")
        Assert.AreEqual("*a,g,f,b,c,d,z,e", Names(list), "Ctrl+T のタブは続けて開いた並びに入らない")
    End Sub

    ''' <summary>続けて開いた最後のタブを閉じたら、その左のタブ（今のタブより右）の右に、次のタブを入れる。</summary>
    <TestMethod>
    Public Sub RemovingLastBackgroundKeepsOrder()
        Dim list As New TabList(Of String)("a")
        list.InsertBackground("b")
        list.InsertBackground("c")
        list.InsertBackground("d")
        Assert.AreEqual(3, list.Remove("d"))
        Assert.AreEqual("c", list.LastBackground)
        list.InsertBackground("e")
        Assert.AreEqual("*a,b,c,e", Names(list))
        list.Remove("e")
        list.Remove("c")
        list.Remove("b")
        Assert.IsNull(list.LastBackground, "今のタブより右に残っていなければ忘れる")
        Assert.AreEqual(-1, list.Remove("x"))
        Assert.ThrowsExactly(Of InvalidOperationException)(Function() list.Remove("a"))
    End Sub

    ''' <summary>閉じたときに出すタブは、今のタブなら右（なければ左）、ほかのタブなら今のタブのまま。最後の 1 つなら Nothing。</summary>
    <TestMethod>
    Public Sub ChoosesTabAfterClosing()
        Dim list As New TabList(Of String)("a")
        list.InsertAfterCurrent("b")
        list.InsertAfterCurrent("c")
        Assert.AreEqual("*a,c,b", Names(list))
        Assert.AreEqual("c", list.NextAfterClosing("a"))
        list.Select("b")
        Assert.AreEqual("c", list.NextAfterClosing("b"), "右がなければ左")
        Assert.AreEqual("b", list.NextAfterClosing("a"), "今のタブでなければ今のタブのまま")
        Assert.IsNull(New TabList(Of String)("x").NextAfterClosing("x"))
        Assert.IsNull(list.NextAfterClosing("none"))
    End Sub

    ''' <summary>ほかのタブ・右側のタブ（まとめて閉じる対象）と、複製の位置。</summary>
    <TestMethod>
    Public Sub ListsTabsToCloseAndDuplicates()
        Dim list As New TabList(Of String)("a")
        list.InsertBackground("b")
        list.InsertBackground("c")
        CollectionAssert.AreEqual({"a", "c"}, list.OthersOf("b"))
        CollectionAssert.AreEqual({"c"}, list.RightOf("b"))
        Assert.AreEqual(0, list.RightOf("c").Count)
        Assert.AreEqual(0, list.RightOf("x").Count)
        Assert.AreEqual(2, list.InsertAfter("b", "b2"))
        Assert.AreEqual("*a,b,b2,c", Names(list))
        Assert.ThrowsExactly(Of ArgumentException)(Function() list.InsertAfter("x", "y"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() list.InsertAfterCurrent("b"), "同じタブは 2 回入れない")
    End Sub

    ''' <summary>並べ替え（ドラッグ）。続けて開いた最後のタブが今のタブより左へ動いたら忘れる。同じタブの並べ替えでなければ例外。</summary>
    <TestMethod>
    Public Sub ReordersTabs()
        Dim list As New TabList(Of String)("a")
        list.InsertBackground("b")
        list.InsertBackground("c")
        list.Reorder({"a", "c", "b"})
        Assert.AreEqual("*a,c,b", Names(list))
        Assert.AreEqual("c", list.LastBackground, "今のタブより右なら覚えたまま")
        list.Reorder({"c", "a", "b"})
        Assert.IsNull(list.LastBackground)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() list.Reorder({"a", "b"}))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() list.Reorder({"a", "a", "b"}))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() list.Reorder({"a", "b", "x"}))
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() list.Reorder(Nothing))
        Assert.AreEqual("c,*a,b", Names(list), "検査で失敗したら並びは変えない")
        ' 今のタブが、続けて開いた最後のタブの右へ動いても忘れる
        list.Select("b")
        list.InsertBackground("d")
        list.Reorder({"c", "d", "a", "b"})
        Assert.AreEqual("c,d,a,*b", Names(list), "今のタブは替えない")
        Assert.IsNull(list.LastBackground)
    End Sub

    ''' <summary>並びにないタブの選択は何もしない。続けて開いた最後のタブでないタブを閉じても覚えたまま。最後のタブの左が今のタブなら忘れる。</summary>
    <TestMethod>
    Public Sub KeepsStateOnUnrelatedChanges()
        Dim list As New TabList(Of String)("a")
        list.InsertBackground("b")
        list.Select("x")
        Assert.AreEqual("a", list.Current)
        Assert.AreEqual("b", list.LastBackground, "並びにないタブを選んでも忘れない")
        list.InsertAfterCurrent("z")
        list.InsertBackground("c")
        Assert.AreEqual("*a,z,b,c", Names(list), "Ctrl+T のタブがあっても、続けて開いた並びの右へ")
        list.Remove("z")
        Assert.AreEqual("c", list.LastBackground, "ほかのタブを閉じても覚えたまま")
        list.Remove("b")
        Assert.AreEqual("c", list.LastBackground)
        list.Remove("c")
        Assert.IsNull(list.LastBackground, "左が今のタブなら忘れる")
        list.InsertBackground("d")
        Assert.AreEqual("*a,d", Names(list))
    End Sub

    ''' <summary>Nothing のタブは入れない。</summary>
    <TestMethod>
    Public Sub RejectsNothing()
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() New TabList(Of String)(Nothing))
        Dim list As New TabList(Of String)("a")
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() list.InsertAfterCurrent(Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() list.InsertBackground(Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() list.InsertAfter("a", Nothing))
        Assert.AreEqual(1, list.Count)
        Assert.IsNull(list.LastBackground, "入れられなかったタブは覚えない")
    End Sub

End Class
