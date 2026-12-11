Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>右クリックメニューの、足す項目の出し方（02 §7.7 の表、03 §2.3。M4-125）。</summary>
<TestClass>
Public Class InsertMenuTests

    Private Const Token As String = "abcd0123"

    Private Shared Function Join(ParamArray lines As String()) As String
        Return String.Join(vbLf, lines)
    End Function

    ''' <summary>map の、kind の n 番目（0 から）のブロック。</summary>
    Private Shared Function BlockOf(map As EditMap, kind As EditBlockKind, Optional n As Integer = 0) As Integer
        Return map.Blocks.Where(Function(b) b.Kind = kind).ToList()(n).Index
    End Function

    ''' <summary>文書の直下の段落: 上・下に足し、名前は「上に」「下に」。項目はない。</summary>
    <TestMethod>
    Public Sub OffersAboveAndBelowParagraphs()
        Dim map As EditMap = EditRendering.Check(Join("A", "", "B"), Token)
        Dim second As Integer = BlockOf(map, EditBlockKind.Paragraph, 1)
        Dim menu As InsertMenu = InsertMenu.For(map, second)
        Assert.AreEqual(second, menu.Place)
        Assert.IsTrue(menu.Above)
        Assert.IsTrue(menu.Below)
        Assert.IsFalse(menu.AtEnd)
        Assert.AreEqual("上に", menu.AboveText)
        Assert.AreEqual("下に", menu.BelowText)
        Assert.AreEqual(-1, menu.Item)
    End Sub

    ''' <summary>入れ物（リスト・引用・アラート・表）の中でもそのものでも、入れ物の上・下に足し、名前に種類を付ける。</summary>
    <TestMethod>
    Public Sub NamesContainers()
        Dim cases As New Dictionary(Of String, String) From {
            {Join("- a", "- b"), "リスト"},
            {Join("> 引用", "> 2 行目"), "引用"},
            {Join("> [!NOTE]", "> 知らせ"), "アラート"},
            {Join("| a | b |", "|---|---|", "| 1 | 2 |"), "表"}
        }
        For Each pair As KeyValuePair(Of String, String) In cases
            Dim map As EditMap = EditRendering.Check(Join("前", "", pair.Key, "", "後"), Token)
            Dim top As Integer = map.Blocks.First(Function(b) b.Name = pair.Value).Index
            For Each block As EditBlock In map.Blocks.Where(Function(b) b.Top = top)
                Dim menu As InsertMenu = InsertMenu.For(map, block.Index)
                Assert.AreEqual(top, menu.Place, pair.Key)
                Assert.AreEqual(pair.Value & "の上に", menu.AboveText, pair.Key)
                Assert.AreEqual(pair.Value & "の下に", menu.BelowText, pair.Key)
                Assert.IsTrue(menu.Above AndAlso menu.Below, pair.Key)
            Next
        Next
    End Sub

    ''' <summary>項目を足すのは、対象を含むいちばん内側のリストの項目。リストの外とリストそのものでは出さない。</summary>
    <TestMethod>
    Public Sub FindsInnermostListItem()
        Dim map As EditMap = EditRendering.Check(Join("- 外", "  - 内", "", "段落"), Token)
        Dim outer As Integer = BlockOf(map, EditBlockKind.ListItem, 0)
        Dim inner As Integer = BlockOf(map, EditBlockKind.ListItem, 1)
        Dim innerText As Integer = map.Blocks.First(Function(b) b.Parent = inner).Index
        Assert.AreEqual(inner, InsertMenu.For(map, innerText).Item)
        Assert.AreEqual(inner, InsertMenu.For(map, inner).Item)
        Assert.AreEqual(outer, InsertMenu.For(map, outer).Item)
        Assert.AreEqual(-1, InsertMenu.For(map, BlockOf(map, EditBlockKind.List, 0)).Item)
        Dim paragraph As Integer = map.Blocks.Last(Function(b) b.Kind = EditBlockKind.Paragraph).Index
        Assert.AreEqual(-1, InsertMenu.For(map, paragraph).Item)
        ' 入れ子のリストの中でも、段落は文書の直下のリストの上・下に足す
        Assert.AreEqual(BlockOf(map, EditBlockKind.List, 0), InsertMenu.For(map, innerText).Place)
    End Sub

    ''' <summary>フロントマターの上と、閉じていないフェンスの下には足さない。脚注の中では段落を足さない（項目は足せる）。</summary>
    <TestMethod>
    Public Sub LeavesOutFrontMatterOpenFencesAndFootnotes()
        Dim front As EditMap = EditRendering.Check(Join("---", "title: x", "---", "", "A"), Token)
        Dim frontMenu As InsertMenu = InsertMenu.For(front, BlockOf(front, EditBlockKind.FrontMatter))
        Assert.IsFalse(frontMenu.Above)
        Assert.IsTrue(frontMenu.Below)
        Dim open As EditMap = EditRendering.Check(Join("A", "", "```", "code"), Token)
        Dim openMenu As InsertMenu = InsertMenu.For(open, BlockOf(open, EditBlockKind.CodeBlock))
        Assert.IsTrue(openMenu.Above)
        Assert.IsFalse(openMenu.Below)
        Dim notes As EditMap = EditRendering.Check(Join("本文[^1]", "", "[^1]: 脚注", "", "    - 項目"), Token)
        For Each block As EditBlock In notes.Blocks.Where(Function(b) notes.Blocks(b.Top).Kind = EditBlockKind.Footnote)
            Dim menu As InsertMenu = InsertMenu.For(notes, block.Index)
            Assert.IsFalse(menu.Above OrElse menu.Below OrElse menu.AtEnd, block.Name)
        Next
        Assert.AreEqual(BlockOf(notes, EditBlockKind.ListItem), InsertMenu.For(notes, BlockOf(notes, EditBlockKind.ListItem)).Item)
    End Sub

    ''' <summary>対象がない所では「最後に」だけ（文書の最後が閉じていなければ出さない）。空の文書でも出す。</summary>
    <TestMethod>
    Public Sub OffersEndWithoutTarget()
        For Each source As String In {Join("A", "", "B"), "", Join("A", "", "<div>", "x", "</div>")}
            Dim menu As InsertMenu = InsertMenu.For(EditRendering.Check(source, Token), -1)
            Assert.AreEqual(-1, menu.Place, source)
            Assert.IsTrue(menu.AtEnd, source)
            Assert.IsFalse(menu.Above OrElse menu.Below, source)
            Assert.AreEqual(-1, menu.Item, source)
        Next
        For Each source As String In {Join("A", "", "```", "code"), Join("A", "", "<!-- 閉じない")}
            Assert.IsFalse(InsertMenu.For(EditRendering.Check(source, Token), -1).AtEnd, source)
        Next
    End Sub

End Class
