Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class NavigationHistoryTests

    <TestMethod>
    Public Sub BackAndForward()
        Dim history As New NavigationHistory(Of String)()
        Assert.AreEqual(-1, history.Index)
        Assert.IsFalse(history.CanGoBack)
        Assert.IsFalse(history.CanGoForward)
        history.Visit("a")
        history.Visit("b")
        history.Visit("c")
        Assert.AreEqual("c", history.Current)
        Assert.IsTrue(history.CanGoBack)
        Assert.IsFalse(history.CanGoForward)
        history.MoveTo(history.Index - 1)
        Assert.AreEqual("b", history.Current)
        Assert.IsTrue(history.CanGoForward)
        history.MoveTo(history.Index + 1)
        Assert.AreEqual("c", history.Current)
    End Sub

    ''' <summary>戻った後で別の場所へ移ると、進む側の項目は捨てる。</summary>
    <TestMethod>
    Public Sub VisitAfterBackDropsForward()
        Dim history As New NavigationHistory(Of String)()
        history.Visit("a")
        history.Visit("b")
        history.Visit("c")
        history.MoveTo(0)
        history.Visit("d")
        Assert.AreEqual(2, history.Count)
        Assert.AreEqual("a", history(0))
        Assert.AreEqual("d", history.Current)
        Assert.IsFalse(history.CanGoForward)
    End Sub

    <TestMethod>
    Public Sub DropsOldestBeyondMaxCount()
        Dim history As New NavigationHistory(Of Integer)(3)
        For value As Integer = 1 To 5
            history.Visit(value)
        Next
        Assert.AreEqual(3, history.Count)
        Assert.AreEqual(3, history(0))
        Assert.AreEqual(5, history.Current)
        Assert.AreEqual(2, history.Index)
    End Sub

    <TestMethod>
    Public Sub ReplaceCurrentAndGuards()
        Dim history As New NavigationHistory(Of String)()
        Assert.ThrowsExactly(Of InvalidOperationException)(
            Sub()
                history.ReplaceCurrent("x")
            End Sub)
        history.Visit("a")
        history.ReplaceCurrent("a2")
        Assert.AreEqual("a2", history.Current)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Sub()
                history.MoveTo(1)
            End Sub)
    End Sub

End Class

<TestClass>
Public Class FolderPathTests

    <TestMethod>
    Public Sub ParentOfDrivePaths()
        Assert.AreEqual("C:\a", FolderPath.GetParent("C:\a\b"))
        Assert.AreEqual("C:\a", FolderPath.GetParent("C:\a\b\"))
        Assert.AreEqual("C:\", FolderPath.GetParent("C:\a"))
        Assert.AreEqual("C:\", FolderPath.GetParent("C:/a"))
        Assert.IsNull(FolderPath.GetParent("C:\"))
        Assert.IsNull(FolderPath.GetParent("C:"))
        Assert.AreEqual("C:\a", FolderPath.GetParent("\\?\C:\a\b"))
    End Sub

    ''' <summary>UNC は共有（\\server\share）より上には上がらない。</summary>
    <TestMethod>
    Public Sub ParentOfUncPaths()
        Assert.AreEqual("\\server\share\a", FolderPath.GetParent("\\server\share\a\b"))
        Assert.AreEqual("\\server\share", FolderPath.GetParent("\\server\share\a"))
        Assert.AreEqual("\\server\share", FolderPath.GetParent("\\server\share\a\"))
        Assert.IsNull(FolderPath.GetParent("\\server\share"))
        Assert.IsNull(FolderPath.GetParent("\\server\share\"))
        Assert.IsNull(FolderPath.GetParent("\\server"))
        Assert.AreEqual("\\server\share", FolderPath.GetParent("\\?\UNC\server\share\a"))
    End Sub

    <TestMethod>
    Public Sub NotAbsoluteHasNoParent()
        Assert.IsNull(FolderPath.GetParent(Nothing))
        Assert.IsNull(FolderPath.GetParent(""))
        Assert.IsNull(FolderPath.GetParent("a\b"))
        Assert.IsNull(FolderPath.GetParent("C:a"))
        Assert.IsNull(FolderPath.GetParent("\\.\pipe\x"))
    End Sub

    <TestMethod>
    Public Sub NameIsLastSegment()
        Assert.AreEqual("b", FolderPath.GetName("C:\a\b"))
        Assert.AreEqual("b", FolderPath.GetName("C:\a\b\"))
        Assert.AreEqual("a", FolderPath.GetName("\\server\share\a"))
        Assert.IsNull(FolderPath.GetName("C:\"))
        Assert.IsNull(FolderPath.GetName("\\server\share"))
    End Sub

    ''' <summary>上のフォルダ（祖先）へ移ったときに選ぶ、来た道の祖先の直下の名前（02 §5.1。M4-59）。名前の形は来たフォルダのもの。</summary>
    <TestMethod>
    Public Sub ChildTowardIsNextSegmentOnTheWay()
        Assert.AreEqual("b", FolderPath.GetChildToward("C:\a", "C:\a\b"))
        Assert.AreEqual("b", FolderPath.GetChildToward("C:\a", "C:\a\b\c\d"))
        Assert.AreEqual("a", FolderPath.GetChildToward("C:\", "C:\a\b"))
        Assert.AreEqual("a", FolderPath.GetChildToward("C:", "C:\a"))
        Assert.AreEqual("B", FolderPath.GetChildToward("c:\A\", "C:\a\B\c"), "大文字小文字は区別せず、来たフォルダの形で返す")
        Assert.AreEqual("b", FolderPath.GetChildToward("C:/a", "\\?\C:\a\b\c"))
        Assert.AreEqual("a", FolderPath.GetChildToward("\\server\share", "\\server\share\a\b"))
        Assert.AreEqual("b", FolderPath.GetChildToward("\\server\share\a", "\\?\UNC\server\share\a\b"))
    End Sub

    ''' <summary>配下でなければ Nothing（同じパス、子孫が祖先より上、別の場所、名前が前方一致するだけ、絶対パスでない）。</summary>
    <TestMethod>
    Public Sub ChildTowardIsNothingWhenNotBelow()
        Assert.IsNull(FolderPath.GetChildToward("C:\a", "C:\a"))
        Assert.IsNull(FolderPath.GetChildToward("C:\a", "C:\A\"))
        Assert.IsNull(FolderPath.GetChildToward("C:\a\b", "C:\a"))
        Assert.IsNull(FolderPath.GetChildToward("C:\a", "D:\a\b"))
        Assert.IsNull(FolderPath.GetChildToward("C:\a", "C:\ab\c"))
        Assert.IsNull(FolderPath.GetChildToward("\\server\share", "\\server\share2\a"))
        Assert.IsNull(FolderPath.GetChildToward("\\server\share", "\\other\share\a"))
        Assert.IsNull(FolderPath.GetChildToward(Nothing, "C:\a"))
        Assert.IsNull(FolderPath.GetChildToward("C:\a", Nothing))
        Assert.IsNull(FolderPath.GetChildToward("a", "a\b"))
    End Sub

    ''' <summary>そのものか配下か（区切りの位置まで見る。大文字小文字・\\?\・末尾の区切りの違いは同じに扱う。M4-159）。</summary>
    <TestMethod>
    Public Sub SameOrUnderComparesWholeSegments()
        Assert.IsTrue(FolderPath.IsSameOrUnder("C:\a", "C:\a"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("c:\A\b\", "C:\a"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("\\?\C:\a\b\c", "C:\a\b"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("C:\a", "C:\"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("\\server\share\a", "\\server\share"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\ab", "C:\a"), "名前が前方一致するだけ")
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\a", "C:\a\b"), "祖先は配下でない")
        Assert.IsFalse(FolderPath.IsSameOrUnder("D:\a", "C:\a"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("\\server\share2\a", "\\server\share"))
        Assert.IsFalse(FolderPath.IsSameOrUnder(Nothing, "C:\a"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("a\b", "a"))
        Assert.IsTrue(FolderPath.IsSameOrUnder("C:\", "c:"), "ドライブの直下どうし")
        Assert.IsTrue(FolderPath.IsSameOrUnder("\\?\UNC\server\share\a", "\\server\share\"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("", "C:\"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\a", ""))
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\a", Nothing))
    End Sub

    ''' <summary>名前を変えた・移したフォルダの中のパスを、新しい場所へ付け替える（表示を移す先。02 §4.1。M4-159）。</summary>
    <TestMethod>
    Public Sub RelocateReplacesLeadingFolder()
        Assert.AreEqual("C:\x\y\c", FolderPath.Relocate("C:\a\b\c", "C:\a\b", "C:\x\y"))
        Assert.AreEqual("C:\a\z", FolderPath.Relocate("C:\a\b", "C:\a\b", "C:\a\z"), "そのもの")
        Assert.AreEqual("D:\n\c\d", FolderPath.Relocate("c:\A\B\c\d\", "C:\a\b", "D:\n"), "大文字小文字と末尾の区切り")
        Assert.AreEqual("C:\q\b\c", FolderPath.Relocate("\\?\C:\a\b\c", "C:\a", "C:\q\"))
        Assert.AreEqual("D:\a\b", FolderPath.Relocate("C:\a\b", "C:\", "D:\"), "ドライブの直下")
        Assert.AreEqual("\\server\share\z\b", FolderPath.Relocate("\\server\share\a\b", "\\server\share\a", "\\server\share\z"))
        Assert.AreEqual("C:\n\x.zip\inner", FolderPath.Relocate("C:\a\x.zip\inner", "C:\a", "C:\n"), "zip の中の場所も文字のまま付け替える")
        Assert.AreEqual("D:\c", FolderPath.Relocate("C:\a\b\c", "C:\a\b", "D:"), "移す先がドライブの直下")
        Assert.AreEqual("\\server\share\c", FolderPath.Relocate("\\?\UNC\server\share\x\c", "\\server\share\x", "\\server\share\"), "移す先が共有")
    End Sub

    ''' <summary>配下でない・絶対パスでないときは Nothing。</summary>
    <TestMethod>
    Public Sub RelocateIsNothingWhenNotUnder()
        Assert.IsNull(FolderPath.Relocate("C:\ab\c", "C:\a", "C:\z"))
        Assert.IsNull(FolderPath.Relocate("C:\a", "C:\a\b", "C:\z"))
        Assert.IsNull(FolderPath.Relocate("D:\a\b", "C:\a", "C:\z"))
        Assert.IsNull(FolderPath.Relocate(Nothing, "C:\a", "C:\z"))
        Assert.IsNull(FolderPath.Relocate("C:\a\b", "C:\a", Nothing))
        Assert.IsNull(FolderPath.Relocate("a\b", "a", "C:\z"))
        Assert.IsNull(FolderPath.Relocate("C:\a\b", Nothing, "C:\z"))
        Assert.IsNull(FolderPath.Relocate("", "C:\a", "C:\z"))
        Assert.IsNull(FolderPath.Relocate("\\server\share2\a", "\\server\share", "\\server\x"))
    End Sub

    ''' <summary>選んだフォルダの配下と、重なったパスを除く（元の順と形を保つ。区切りの位置まで見るので、名前が前方一致するだけのものは残す）。</summary>
    <TestMethod>
    Public Sub RemoveNestedKeepsOnlyOutermost()
        Dim result As List(Of String) = FolderPath.RemoveNested({"C:\a\b\x.md", "C:\a", "C:\ab\y.md", "c:\A\", "\\server\share\d", "\\server\share\d\e", "rel\x"})
        CollectionAssert.AreEqual({"C:\a", "C:\ab\y.md", "\\server\share\d", "rel\x"}, result)
        CollectionAssert.AreEqual({"C:\a\b", "C:\a\c"}, FolderPath.RemoveNested({"C:\a\b", "C:\a\c"}), "兄弟はそのまま")
        CollectionAssert.AreEqual({"C:\"}, FolderPath.RemoveNested({"C:\", "C:\a"}), "ドライブの直下の配下")
    End Sub

    ''' <summary>
    ''' 表示用に縮めたパス: 上限以下はそのまま（区切りはそろえる）。長ければ、上がれない部分と、末尾から入るだけの名前を残して間を「…」にする。最後の名前だけでも
    ''' 入らなければ名前の頭を「…」にし、絶対パスでなければ末尾を残す。
    ''' </summary>
    <TestMethod>
    Public Sub ShortForDisplayKeepsRootAndTail()
        Assert.AreEqual("C:\data\docs", FolderPath.ShortForDisplay("C:/data/docs/", 40))
        Assert.AreEqual("C:\…\scratchpad\uitree\docs", FolderPath.ShortForDisplay("C:\Users\someone\AppData\Local\Temp\scratchpad\uitree\docs", 30))
        Assert.AreEqual("\\server\share\…\notes", FolderPath.ShortForDisplay("\\server\share\projects\2026\notes", 25))
        Assert.AreEqual("C:\…" & New String("z"c, 16), FolderPath.ShortForDisplay("C:\data\" & New String("z"c, 40), 20), "最後の名前だけでも入らない")
        Assert.AreEqual("…" & New String("r"c, 9), FolderPath.ShortForDisplay(New String("r"c, 30), 10), "絶対パスでない")
        Dim text As String = FolderPath.ShortForDisplay("\\?\C:\" & String.Join("\", Enumerable.Repeat(New String("d"c, 60), 5)), 40)
        Assert.IsTrue(text.Length <= 40, text)
        StringAssert.StartsWith(text, "C:\…")
        ' 境界: ちょうど上限ならそのまま、1 文字超えたら縮める。ルート（UNC）だけで入らなければ末尾を残す。区切りが重なっても上限を超えない
        Dim exact As String = "C:\" & New String("a"c, 17)
        Assert.AreEqual(exact, FolderPath.ShortForDisplay(exact, 20))
        Assert.AreEqual("C:\…\" & New String("c"c, 15), FolderPath.ShortForDisplay("C:\ab\" & New String("c"c, 15), 20))
        Dim unc As String = FolderPath.ShortForDisplay("\\verylongserver\verylongshare\a\b", 20)
        Assert.AreEqual(20, unc.Length, unc)
        StringAssert.StartsWith(unc, "…")
        Dim doubled As String = FolderPath.ShortForDisplay("C:\a\\" & New String("b"c, 10) & "\\" & New String("c"c, 10), 20)
        Assert.IsTrue(doubled.Length <= 20, doubled)
        Try
            FolderPath.ShortForDisplay("C:\a", 7)
            Assert.Fail("8 文字より短い上限は受け付けない")
        Catch ex As ArgumentOutOfRangeException
        End Try
        Assert.IsNull(FolderPath.ShortForDisplay(Nothing, 40))
    End Sub

    ''' <summary>
    ''' 幅に入るように縮めたパス（ペインの見出し。M4-235）: 入ればそのまま（区切りはそろえる）。入らなければ、入る最も長い <see cref="FolderPath.ShortForDisplay"/>
    ''' の形（頭と末尾のフォルダ名を残す）。最も短い形でも入らなければそれ。幅を測るのは長さの対数の回数。
    ''' </summary>
    <TestMethod>
    Public Sub FitForDisplayChoosesLongestThatFits()
        Dim path As String = "C:\Users\someone\AppData\Local\Temp\scratchpad\uitree\docs"
        Assert.AreEqual("C:\data\docs", FolderPath.FitForDisplay("C:/data/docs/", Function(text) True))
        Assert.AreEqual(path, FolderPath.FitForDisplay(path, Function(text) text.Length <= path.Length), "ちょうど入る")
        ' 文字数を幅とみなすと、ShortForDisplay にその文字数を渡したものと同じ
        For Each width As Integer In {8, 12, 20, 27, 30, 45, path.Length - 1}
            Dim limit As Integer = width
            Assert.AreEqual(FolderPath.ShortForDisplay(path, limit), FolderPath.FitForDisplay(path, Function(text) text.Length <= limit), "幅 " & limit.ToString())
        Next
        Assert.AreEqual("C:\…\scratchpad\uitree\docs", FolderPath.FitForDisplay(path, Function(text) text.Length <= 30))
        ' 幅の違う文字（全角は 2 つ分）でも、入る最も長い形
        Dim japanese As String = "D:\仕事\資料\二〇二六年\証明書"
        Dim measure As Func(Of String, Integer) = Function(text) text.Sum(Function(c) If(AscW(c) > &HFF, 2, 1))
        Assert.AreEqual("D:\…\二〇二六年\証明書", FolderPath.FitForDisplay(japanese, Function(text) measure(text) <= 24))
        Assert.AreEqual("D:\…\証明書", FolderPath.FitForDisplay(japanese, Function(text) measure(text) <= 15))
        ' UNC は共有までを残す。絶対パスでなければ末尾を残す
        Assert.AreEqual("\\server\share\…\notes", FolderPath.FitForDisplay("\\server\share\projects\2026\notes", Function(text) text.Length <= 25))
        Assert.AreEqual("…" & New String("r"c, 9), FolderPath.FitForDisplay(New String("r"c, 30), Function(text) text.Length <= 10), "絶対パスでない")
        ' 最も短い形でも入らない
        Assert.AreEqual(FolderPath.ShortForDisplay(path, 8), FolderPath.FitForDisplay(path, Function(text) False))
        ' 長いパスでも、測るのは数回
        Dim deep As String = "\\?\C:\" & String.Join("\", Enumerable.Repeat("folder", 60))
        Dim calls As Integer = 0
        Dim fitted As String = FolderPath.FitForDisplay(deep, Function(text)
                                                                   calls += 1
                                                                   Return text.Length <= 50
                                                               End Function)
        Assert.IsTrue(fitted.Length <= 50 AndAlso fitted.StartsWith("C:\…\", StringComparison.Ordinal) AndAlso fitted.EndsWith("\folder", StringComparison.Ordinal), fitted)
        Assert.IsTrue(calls <= 12, calls.ToString())
        Assert.AreEqual("C:\", FolderPath.FitForDisplay("C:", Function(text) False), "縮められない短いパス")
        Assert.IsNull(FolderPath.FitForDisplay(Nothing, Function(text) True))
        Try
            FolderPath.FitForDisplay(path, Nothing)
            Assert.Fail("幅の測り方がない")
        Catch ex As ArgumentNullException
        End Try
    End Sub

    ''' <summary>今の項目の後ろに入れても、進む履歴は残る（M4-19）。上限を超えたら古いものから捨てる。</summary>
    <TestMethod>
    Public Sub InsertAfterCurrentKeepsForward()
        Dim history As New NavigationHistory(Of String)()
        history.Visit("A")
        history.Visit("B")
        history.Visit("C")
        history.MoveTo(1)
        history.InsertAfterCurrent("B+")
        Assert.AreEqual(4, history.Count)
        Assert.AreEqual(2, history.Index)
        Assert.AreEqual("B+", history.Current)
        Assert.AreEqual("C", history(3))
        Assert.IsTrue(history.CanGoForward)
        Dim small As New NavigationHistory(Of Integer)(3)
        small.Visit(1)
        small.Visit(2)
        small.Visit(3)
        small.MoveTo(1)
        small.InsertAfterCurrent(9)
        Assert.AreEqual(3, small.Count)
        Assert.AreEqual(9, small.Current)
        Assert.AreEqual(2, small(0))
        Assert.AreEqual(3, small(2))
        Dim empty As New NavigationHistory(Of String)()
        empty.InsertAfterCurrent("X")
        Assert.AreEqual("X", empty.Current)
    End Sub

End Class
