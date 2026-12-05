Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>起動している間、よく使う・最近使ったの並びを保つ（02 §4.3・§4.4、04 §11、M4-06）。</summary>
<TestClass>
Public Class StableOrderTests

    Private Shared Function Arrange(order As StableOrder, list As String, top As String, Optional eligible As String = Nothing, Optional count As Integer = 10) As String
        Dim topItems As String() = If(top.Length = 0, Array.Empty(Of String)(), top.Split(","c))
        Dim eligibleItems As String() = If(eligible Is Nothing, Nothing, If(eligible.Length = 0, Array.Empty(Of String)(), eligible.Split(","c)))
        Return String.Join(",", order.Arrange(list, topItems, eligibleItems, Function(item) item.ToUpperInvariant(), count))
    End Function

    ''' <summary>使って今の順位が入れ替わっても、出している並びは変えない。最初に出した順が、そのまま並び。</summary>
    <TestMethod>
    Public Sub KeepsOrderWhileRunning()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "A,B,C", "A,B,C,D"))
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "C,A,B", "A,B,C,D"))
        Assert.AreEqual("a,b,c", Arrange(order, "sidebar", "c,a,b", "A,B,C,D"), "キーで同じ場所とみなす（項目は今の上位のもの）")
    End Sub

    ''' <summary>新しく上位に入った項目は末尾に足す。上位から外れた項目も、出せる間は残す。</summary>
    <TestMethod>
    Public Sub AppendsNewTopItemsAndKeepsDroppedOnes()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "A,B,C", "A,B,C,D", 3))
        Assert.AreEqual("A,B,C,D", Arrange(order, "sidebar", "D,A,B", "A,B,C,D", 3))
    End Sub

    ''' <summary>
    ''' 起動時からある記録が後から上位に入っても、途中に割り込まずに末尾に足す。2 つの項目が、起動時の順位と逆の順で入っても、入った順に並ぶ。
    ''' </summary>
    <TestMethod>
    Public Sub NumbersItemsWhenFirstShown()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B", Arrange(order, "sidebar", "A,B", "A,B,C,D", 2))
        Assert.AreEqual("A,B,D", Arrange(order, "sidebar", "A,D", "A,B,C,D", 2))
        Assert.AreEqual("A,B,D,C", Arrange(order, "sidebar", "C,A", "A,B,C,D", 2))
    End Sub

    ''' <summary>出せなくなった項目（ピン留めした・外した・消えた）はすぐ除く。どの一覧にも出ていない項目がまた上位に入ったら、末尾に足す。</summary>
    <TestMethod>
    Public Sub DropsIneligibleAndAppendsWhenItReturns()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "A,B,C"))
        Assert.AreEqual("A,C", Arrange(order, "sidebar", "A,C", "A,C"), "B をピン留めした")
        Assert.AreEqual("A,C,B", Arrange(order, "sidebar", "B,A,C", "A,B,C"), "B のピンを外した")
    End Sub

    ''' <summary>番号は一覧の間で共有するので、同じ場所はどの一覧でも同じ前後。ほかの一覧に出ている項目は、番号を振り直さない。</summary>
    <TestMethod>
    Public Sub SharesNumbersAcrossLists()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "A,B,C"))
        Assert.AreEqual("A,B,C", Arrange(order, "candidates", "C,B,A"))
        Assert.AreEqual("B,C", Arrange(order, "quickopen", "C,B"))
    End Sub

    ''' <summary>件数は設定の 2 倍まで。超えたら、今の上位に入っていない項目を番号の小さい順に外す（残りの前後は変わらない）。</summary>
    <TestMethod>
    Public Sub LimitsToTwiceTheCount()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B", Arrange(order, "recent", "A,B", "A,B,C,D,E,F", 2))
        Assert.AreEqual("A,B,C,D", Arrange(order, "recent", "C,D", "A,B,C,D,E,F", 2))
        Assert.AreEqual("C,D,E,F", Arrange(order, "recent", "E,F", "A,B,C,D,E,F", 2))
        Assert.AreEqual("D,E,F,A", Arrange(order, "recent", "A", "A,B,C,D,E,F", 2), "外れた A がまた上位に入ると末尾に足し、上位でない C を外す")
    End Sub

    ''' <summary>ある一覧で出せなくなっても、ほかの一覧に出している間は番号を保つ（戻ったら元の位置）。</summary>
    <TestMethod>
    Public Sub KeepsNumberWhileShownElsewhere()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "A,B,C"))
        Assert.AreEqual("A,B,C", Arrange(order, "candidates", "A,B,C"))
        Assert.AreEqual("A,C", Arrange(order, "sidebar", "A,C", "A,C"))
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "B,A,C", "A,B,C"), "候補表示に出ているので、B は元の位置")
    End Sub

    ''' <summary>境界: eligible が Nothing、キーが Nothing・重複、上位が上限を超える（上位は外さない）、件数が 0。</summary>
    <TestMethod>
    Public Sub HandlesEdgeCases()
        Dim order As New StableOrder()
        Dim keyOf As Func(Of String, String) = Function(item) If(item = "-", Nothing, item.ToUpperInvariant())
        CollectionAssert.AreEqual({"A", "B"}, order.Arrange("x", {"A", "-", "a", "B"}, Nothing, keyOf, 10), "キーが Nothing の項目は飛ばし、重複は最初のもの")
        CollectionAssert.AreEqual({"A", "B", "C"}, order.Arrange("y", {"A", "B", "C"}, Nothing, keyOf, 1), "上位は上限（2 倍）を超えても外さない")
        Assert.AreEqual(0, order.Arrange("z", Array.Empty(Of String)(), {"A"}, keyOf, 0).Count)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() order.Arrange("z", {"A"}, Nothing, keyOf, -1))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() order.Arrange(Of String)(Nothing, {"A"}, Nothing, keyOf, 1))
    End Sub

    ''' <summary>捨てたら（履歴の消去・設定の適用）、今の順で振り直す。</summary>
    <TestMethod>
    Public Sub ResetRenumbers()
        Dim order As New StableOrder()
        Assert.AreEqual("A,B,C", Arrange(order, "sidebar", "A,B,C"))
        order.Reset()
        Assert.AreEqual("C,A,B", Arrange(order, "sidebar", "C,A,B"))
    End Sub

    ''' <summary>残す件数の上限を渡すと、その件数で切る（今の上位は残す。M4-24）。</summary>
    <TestMethod>
    Public Sub LimitsToGivenCount()
        Dim order As New StableOrder()
        Assert.AreEqual("a,b,c", String.Join(",", order.Arrange("list", {"a", "b", "c"}, Nothing, Function(item) item, 3, limit:=3)))
        Assert.AreEqual("b,c,d", String.Join(",", order.Arrange("list", {"d", "b", "c"}, {"a", "b", "c", "d"}, Function(item) item, 3, limit:=3)), "今の上位にない a から外す")
        Assert.AreEqual("a,b,c,d", String.Join(",", New StableOrder().Arrange("list", {"a", "b", "c", "d"}, Nothing, Function(item) item, 3, limit:=3)), "今の上位は外さない")
        Assert.AreEqual("a,b", String.Join(",", New StableOrder().Arrange("list", {"a", "b"}, Nothing, Function(item) item, 2, limit:=0)), "0 でも今の上位は外さない")
        ' 2 つ溢れたら、今の上位にない項目を番号の小さい順に外す
        Dim several As New StableOrder()
        several.Arrange("list", {"a", "b", "c", "d"}, Nothing, Function(item) item, 4)
        Assert.AreEqual("c,d,e,f", String.Join(",", several.Arrange("list", {"e", "f"}, {"a", "b", "c", "d", "e", "f"}, Function(item) item, 4, limit:=4)))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() New StableOrder().Arrange("list", {"a"}, Nothing, Function(item) item, 1, limit:=-1))
    End Sub

End Class
