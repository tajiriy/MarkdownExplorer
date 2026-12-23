Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>編集モードの右クリックメニューの、項目の出し分け（02 §7.7 の表、03 §2.3。M4-363a）。</summary>
<TestClass>
Public Class EditMenuPlanTests

    Private Const Token As String = "abcd0123"

    Private Shared Function Join(ParamArray lines As String()) As String
        Return String.Join(vbLf, lines)
    End Function

    Private Shared Function BlockOf(map As EditMap, kind As EditBlockKind, Optional n As Integer = 0) As Integer
        Return map.Blocks.Where(Function(b) b.Kind = kind).ToList()(n).Index
    End Function

    ''' <summary>ページが送る右クリックの JSON から、右クリックした所を作る（-1 は「ない」。数値の項目は省く）。</summary>
    Private Shared Function MenuAt(Optional block As Integer = -1, Optional table As Integer = -1, Optional row As Integer = -1, Optional column As Integer = -1,
                                   Optional paragraph As Integer = -1, Optional line As Integer = -1, Optional run As Integer = -1) As PageEditMenu
        Dim fields As String = ""
        If block >= 0 Then fields &= ",""block"":" & block
        If table >= 0 Then fields &= ",""table"":" & table & ",""row"":" & row & ",""column"":" & column
        If paragraph >= 0 Then fields &= ",""paragraph"":" & paragraph & ",""line"":" & line
        If run >= 0 Then fields &= ",""run"":" & run & ",""start"":0,""end"":0"
        Return PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""" & Token & """,""id"":1" & fields & ",""keyboard"":false,""x"":1,""y"":2}")
    End Function

    ''' <summary>対象がなければ、項目を出さず、最後に足す項目だけを出す。元に戻す・やり直す・保存は、渡した状態のとおり。</summary>
    <TestMethod>
    Public Sub NothingUnderTheCursorOffersOnlyAddAtEnd()
        Dim map As EditMap = EditRendering.Check(Join("A", "", "B"), Token)
        Dim plan As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(), True, False, True)
        Assert.IsTrue(plan.UndoEnabled)
        Assert.IsFalse(plan.RedoEnabled)
        Assert.IsTrue(plan.SaveEnabled)
        Assert.IsFalse(plan.SourceVisible OrElse plan.DeleteVisible OrElse plan.DiagramVisible)
        Assert.IsNull(plan.DeleteText)
        Assert.IsFalse(plan.AddParagraphVisible OrElse plan.AddMarkdownVisible)
        Assert.IsTrue(plan.AddParagraphEndVisible AndAlso plan.AddMarkdownEndVisible)
        Assert.IsFalse(plan.AddItemVisible OrElse plan.AddLineVisible OrElse plan.AddRowVisible OrElse plan.AlignVisible OrElse plan.NumericVisible)
        Assert.IsFalse(plan.LinkVisible OrElse plan.UnlinkVisible)
    End Sub

    ''' <summary>対応がなければ（Nothing）、足す項目の名前は変えない。</summary>
    <TestMethod>
    Public Sub WithoutMapThereIsNothingToOffer()
        Dim plan As EditMenuPlan = EditMenuPlan.Build(Nothing, MenuAt(3), False, False, False)
        Assert.IsFalse(plan.HasInsert)
        Assert.IsFalse(plan.SourceVisible OrElse plan.DeleteVisible OrElse plan.AddParagraphVisible OrElse plan.AddParagraphEndVisible)
        Assert.IsFalse(plan.UndoEnabled OrElse plan.RedoEnabled OrElse plan.SaveEnabled)
    End Sub

    ''' <summary>段落: ソース・削除・上下に足す。削除の名前はブロックの種類。図の項目と行の項目は出さない。</summary>
    <TestMethod>
    Public Sub ParagraphOffersSourceDeleteAndAddAround()
        Dim map As EditMap = EditRendering.Check(Join("前", "", "後"), Token)
        Dim second As Integer = BlockOf(map, EditBlockKind.Paragraph, 1)
        Dim plan As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(second), False, False, False)
        Assert.IsTrue(plan.SourceVisible AndAlso plan.DeleteVisible)
        Assert.AreEqual("段落を削除(&D)", plan.DeleteText)
        Assert.IsFalse(plan.DiagramVisible)
        Assert.IsTrue(plan.AddParagraphVisible AndAlso plan.AddMarkdownVisible)
        Assert.IsFalse(plan.AddParagraphEndVisible OrElse plan.AddMarkdownEndVisible)
        Assert.IsTrue(plan.HasInsert)
        Assert.IsTrue(plan.InsertAboveVisible AndAlso plan.InsertBelowVisible)
        Assert.AreEqual("上に(&A)", plan.InsertAboveText)
        Assert.AreEqual("下に(&B)", plan.InsertBelowText)
        Assert.IsFalse(plan.AddItemVisible OrElse plan.AddRowVisible OrElse plan.AlignVisible OrElse plan.NoWrapVisible OrElse plan.NumericVisible)
    End Sub

    ''' <summary>図: 「図を編集」を出し、閉じていない図には「下に」を出さない。</summary>
    <TestMethod>
    Public Sub DiagramOffersEditDiagram()
        Dim map As EditMap = EditRendering.Check(Join("前", "", "```mermaid", "graph TD", "A-->B", "```", "", "後"), Token)
        Dim diagram As Integer = BlockOf(map, EditBlockKind.Diagram)
        Dim plan As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(diagram), False, False, False)
        Assert.IsTrue(plan.DiagramVisible AndAlso plan.SourceVisible AndAlso plan.DeleteVisible)
    End Sub

    ''' <summary>リストの項目の上: 項目を追加を出し、足す名前にリストの種類が付く。</summary>
    <TestMethod>
    Public Sub ListItemOffersAddItemAndNamesContainer()
        Dim map As EditMap = EditRendering.Check(Join("- a", "- b"), Token)
        Dim item As Integer = BlockOf(map, EditBlockKind.ListItem, 0)
        Dim plan As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(item), False, False, False)
        Assert.IsTrue(plan.AddItemVisible)
        Assert.AreEqual("リストの上に(&A)", plan.InsertAboveText)
        Assert.AreEqual("リストの下に(&B)", plan.InsertBelowText)
    End Sub

    ''' <summary>表のセル: 行の削除は本文の行だけ、行を追加の「上に」も本文の行だけ、列の項目は列があるとき。見出しの行では下に足すだけ。</summary>
    <TestMethod>
    Public Sub TableCellOffersRowAndColumnItems()
        Dim map As EditMap = EditRendering.Check(Join("| a | b |", "|---|---|", "| 1 | 2 |"), Token)
        Dim table As Integer = BlockOf(map, EditBlockKind.Table)
        Dim head As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(table, table, 0, 1), False, False, False)
        Assert.IsFalse(head.DeleteRowVisible)
        Assert.IsTrue(head.AddRowVisible)
        Assert.IsFalse(head.AddRowAboveVisible)
        Assert.IsTrue(head.AlignVisible AndAlso head.NoWrapVisible AndAlso head.NumericVisible)
        Assert.IsFalse(head.AddLineVisible OrElse head.DeleteLineVisible)
        Dim body As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(table, table, 1, 0), False, False, False)
        Assert.IsTrue(body.DeleteRowVisible AndAlso body.AddRowVisible AndAlso body.AddRowAboveVisible)
        Assert.AreEqual("表を削除(&D)", body.DeleteText)
    End Sub

    ''' <summary>列を折り返さない印の付いた列だけ、印を付ける。</summary>
    <TestMethod>
    Public Sub NoWrapColumnIsChecked()
        Dim map As EditMap = EditRendering.Check(Join("| a <!-- nowrap --> | b |", "|---|---|", "| 1 | 2 |"), Token)
        Dim table As Integer = BlockOf(map, EditBlockKind.Table)
        Assert.IsTrue(EditMenuPlan.Build(map, MenuAt(table, table, 1, 0), False, False, False).NoWrapChecked)
        Assert.IsFalse(EditMenuPlan.Build(map, MenuAt(table, table, 1, 1), False, False, False).NoWrapChecked)
    End Sub

    ''' <summary>段落の中の行: 2 行以上の段落だけ行の削除を出し、行を追加は段落の中で出す（範囲外の行は段落なしとして扱う）。</summary>
    <TestMethod>
    Public Sub ParagraphLineItems()
        Dim map As EditMap = EditRendering.Check(Join("一行目", "二行目", "", "単独"), Token)
        Dim multi As Integer = BlockOf(map, EditBlockKind.Paragraph, 0)
        Dim lone As Integer = BlockOf(map, EditBlockKind.Paragraph, 1)
        Dim two As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(multi, paragraph:=multi, line:=1), False, False, False)
        Assert.IsTrue(two.DeleteLineVisible AndAlso two.AddLineVisible)
        Dim one As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(lone, paragraph:=lone, line:=0), False, False, False)
        Assert.IsFalse(one.DeleteLineVisible)
        Assert.IsTrue(one.AddLineVisible)
        Dim outside As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(multi, paragraph:=multi, line:=5), False, False, False)
        Assert.IsFalse(outside.DeleteLineVisible OrElse outside.AddLineVisible)
    End Sub

    ''' <summary>リンク: ふつうの文字の上では「リンクを設定」、リンクの文字の上では「リンクを編集」と「リンクを外す」、ランの外では出さない。</summary>
    <TestMethod>
    Public Sub LinkItemsFollowTheRun()
        Dim map As EditMap = EditRendering.Check("文 [リンク](https://example.com/) と `コード`", Token)
        Dim plain As Integer = map.Runs.First(Function(r) r.Link Is Nothing AndAlso r.Kind <> EditRunKind.Code).Index
        Dim linked As Integer = map.Runs.First(Function(r) r.Link IsNot Nothing).Index
        Dim code As Integer = map.Runs.First(Function(r) r.Link Is Nothing AndAlso r.Kind = EditRunKind.Code).Index
        Dim paragraph As Integer = BlockOf(map, EditBlockKind.Paragraph)
        Dim onPlain As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(paragraph, run:=plain), False, False, False)
        Assert.IsTrue(onPlain.LinkVisible)
        Assert.AreEqual(EditMenuPlan.SetLinkText, onPlain.LinkText)
        Assert.IsFalse(onPlain.UnlinkVisible)
        Dim onLink As EditMenuPlan = EditMenuPlan.Build(map, MenuAt(paragraph, run:=linked), False, False, False)
        Assert.IsTrue(onLink.LinkVisible AndAlso onLink.UnlinkVisible)
        Assert.AreEqual(EditMenuPlan.EditLinkText, onLink.LinkText)
        Assert.IsFalse(EditMenuPlan.Build(map, MenuAt(paragraph, run:=code), False, False, False).LinkVisible)
        Assert.IsFalse(EditMenuPlan.Build(map, MenuAt(paragraph), False, False, False).LinkVisible)
    End Sub

    ''' <summary>区切り線は、前にも後ろにも出す項目があるときだけ出す。続く区切り線は後ろの 1 本だけ。</summary>
    <TestMethod>
    Public Sub SeparatorsAppearOnlyBetweenShownItems()
        ' 項目 A | 区切り | 区切り | 項目 B（A・B を出す）→ 後ろの区切りだけ
        Dim twice As Boolean() = EditMenuPlan.SeparatorsAvailable({False, True, True, False}, {True, False, False, True})
        CollectionAssert.AreEqual(New Boolean() {True, False, True, True}, twice)
        ' 先頭の区切り・後ろに項目のない区切りは出さない
        Dim edges As Boolean() = EditMenuPlan.SeparatorsAvailable({True, False, True, False}, {False, True, False, False})
        CollectionAssert.AreEqual(New Boolean() {False, True, False, False}, edges)
        ' 間の群が空なら、区切りは 1 本
        Dim emptyGroup As Boolean() = EditMenuPlan.SeparatorsAvailable({False, True, False, True, False}, {True, False, False, False, True})
        CollectionAssert.AreEqual(New Boolean() {True, False, False, True, True}, emptyGroup)
    End Sub

End Class
