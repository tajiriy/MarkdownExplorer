Imports MarkdownExplorer.Core
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ブロックの削除・ソースの編集・表の操作（02 §7.7、04 §7.4。M4-51）。</summary>
<TestClass>
Public Class BlockRemovalTests

    Private Const Token As String = "abcd0123"

    ''' <summary>source の、kind の n 番目（0 から）のブロックを削除した結果。</summary>
    Private Shared Function DeleteBlock(source As String, kind As EditBlockKind, Optional n As Integer = 0, Optional parentKind As EditBlockKind? = Nothing) As String
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim candidates As List(Of EditBlock) = map.Blocks.Where(Function(b) b.Kind = kind AndAlso
                                                                    (Not parentKind.HasValue OrElse (b.Parent >= 0 AndAlso map.Blocks(b.Parent).Kind = parentKind.Value))).ToList()
        Dim edit As TextEdit = BlockRemoval.Delete(source, map, candidates(n).Index)
        Return source.Substring(0, edit.Start) & edit.Inserted & source.Substring(edit.Start + edit.Removed.Length)
    End Function

    Private Shared Function Join(ParamArray lines As String()) As String
        Return String.Join(vbLf, lines)
    End Function

    ''' <summary>段落・見出しの削除と、前後の空行（間なら 1 つに、最初なら後ろを、最後なら前を消す）。</summary>
    <TestMethod>
    Public Sub DeletesParagraphsAndBlankLines()
        Dim source As String = Join("# 見出し", "", "段落 1", "", "段落 2", "", "段落 3")
        Assert.AreEqual(Join("# 見出し", "", "段落 1", "", "段落 3"), DeleteBlock(source, EditBlockKind.Paragraph, 1))
        Assert.AreEqual(Join("段落 1", "", "段落 2", "", "段落 3"), DeleteBlock(source, EditBlockKind.Heading))
        Assert.AreEqual(Join("# 見出し", "", "段落 1", "", "段落 2"), DeleteBlock(source, EditBlockKind.Paragraph, 2))
        ' 改行で終わる文書の最後のブロック（終わりの改行は残す。改行で終わらない文書は、改行で終わらないまま）
        Assert.AreEqual("a" & vbLf, DeleteBlock("a" & vbLf & vbLf & "b" & vbLf, EditBlockKind.Paragraph, 1))
        ' ただ 1 つのブロック
        Assert.AreEqual("", DeleteBlock("a" & vbCrLf, EditBlockKind.Paragraph))
        ' CRLF
        Assert.AreEqual("a" & vbCrLf & vbCrLf & "c", DeleteBlock("a" & vbCrLf & vbCrLf & "b" & vbCrLf & vbCrLf & "c", EditBlockKind.Paragraph, 1))
    End Sub

    ''' <summary>リストの項目（最初の段落は項目ごと・ただ 1 つの項目はリストごと）、詰めたリスト・空行のあるリスト。</summary>
    <TestMethod>
    Public Sub DeletesListItems()
        Assert.AreEqual(Join("- a", "- c"), DeleteBlock(Join("- a", "- b", "- c"), EditBlockKind.ListItem, 1))
        Assert.AreEqual(Join("- a", "", "- c"), DeleteBlock(Join("- a", "", "- b", "", "- c"), EditBlockKind.ListItem, 1))
        ' 項目の最初の段落を消すと、項目ごと消える（続きの段落を項目の外に出さない）
        Assert.AreEqual(Join("- a", "", "- c"), DeleteBlock(Join("- a", "", "- b", "", "  b の続き", "", "- c"), EditBlockKind.Paragraph, 1))
        ' 項目の 2 つ目の段落だけを消す
        Assert.AreEqual(Join("- a", "", "- b", "", "- c"), DeleteBlock(Join("- a", "", "- b", "", "  b の続き", "", "- c"), EditBlockKind.Paragraph, 2))
        ' ただ 1 つの項目はリストごと
        Assert.AreEqual(Join("前", "", "後"), DeleteBlock(Join("前", "", "- a", "", "後"), EditBlockKind.ListItem))
    End Sub

    ''' <summary>引用の中の段落（前後の &gt; だけの行をそろえる）、アラート・脚注（印の行を共有する最初の段落は外側ごと）、表・コード・図・数式・区切り線。</summary>
    <TestMethod>
    Public Sub DeletesOtherBlocks()
        Assert.AreEqual(Join("> a", ">", "> c"), DeleteBlock(Join("> a", ">", "> b", ">", "> c"), EditBlockKind.Paragraph, 1))
        Assert.AreEqual(Join("> a", "", "次"), DeleteBlock(Join("> a", ">", "> b", "", "次"), EditBlockKind.Paragraph, 1))
        ' アラートの最初の段落を消すと、アラートごと消える（ふつうの引用にしない）
        Assert.AreEqual("後", DeleteBlock(Join("> [!NOTE]", "> 1", ">", "> 2", "", "後"), EditBlockKind.Paragraph, 0, EditBlockKind.Alert))
        Assert.AreEqual(Join("> [!NOTE]", "> 1", "", "後"), DeleteBlock(Join("> [!NOTE]", "> 1", ">", "> 2", "", "後"), EditBlockKind.Paragraph, 1, EditBlockKind.Alert))
        ' 脚注の最初の段落は脚注ごと
        Assert.AreEqual("本文[^1]", DeleteBlock(Join("本文[^1]", "", "[^1]: 脚注", "", "    続き"), EditBlockKind.Paragraph, 0, EditBlockKind.Footnote))
        Dim others As String = Join("前", "", "| a |", "|---|", "| 1 |", "", "```", "code", "```", "", "$$", "x", "$$", "", "---", "", "後")
        Assert.AreEqual(Join("前", "", "```", "code", "```", "", "$$", "x", "$$", "", "---", "", "後"), DeleteBlock(others, EditBlockKind.Table))
        Assert.AreEqual(Join("前", "", "| a |", "|---|", "| 1 |", "", "$$", "x", "$$", "", "---", "", "後"), DeleteBlock(others, EditBlockKind.CodeBlock))
        Assert.AreEqual(Join("前", "", "| a |", "|---|", "| 1 |", "", "```", "code", "```", "", "---", "", "後"), DeleteBlock(others, EditBlockKind.Math))
        Assert.AreEqual(Join("前", "", "| a |", "|---|", "| 1 |", "", "```", "code", "```", "", "$$", "x", "$$", "", "後"), DeleteBlock(others, EditBlockKind.ThematicBreak))
    End Sub

    ''' <summary>ソースの編集: ブロックの行を出し、確定した文字（改行は文書の形にする）で置き換える。空なら削除。変わらなければ Nothing。</summary>
    <TestMethod>
    Public Sub ReplacesBlockSource()
        Dim source As String = "前" & vbCrLf & vbCrLf & "> 引用 1" & vbCrLf & "> 引用 2" & vbCrLf & vbCrLf & "後"
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim quote As EditBlock = map.Blocks.First(Function(b) b.Kind = EditBlockKind.Quote)
        Assert.AreEqual("> 引用 1" & vbCrLf & "> 引用 2", BlockRemoval.SourceOf(source, quote))
        Dim edit As TextEdit = BlockRemoval.ReplaceSource(source, map, quote.Index, "> 引用 1" & vbLf & "> 足した行" & vbLf & "> 引用 2")
        Assert.AreEqual("> 引用 1" & vbCrLf & "> 足した行" & vbCrLf & "> 引用 2", edit.Inserted)
        Assert.IsNull(BlockRemoval.ReplaceSource(source, map, quote.Index, "> 引用 1" & vbLf & "> 引用 2"))
        Dim emptied As TextEdit = BlockRemoval.ReplaceSource(source, map, quote.Index, "  ")
        Assert.AreEqual("前" & vbCrLf & vbCrLf & "後", source.Substring(0, emptied.Start) & source.Substring(emptied.Start + emptied.Removed.Length))
        Assert.AreEqual(vbLf, BlockRemoval.NewlineOf("a" & vbLf & "b" & vbCrLf))
        Assert.AreEqual(vbCrLf, BlockRemoval.NewlineOf("a"))
    End Sub

    ''' <summary>列の寄せ（- の長さを保つ・先頭と末尾の | のない表・引用の中の表）と、表の行の削除。</summary>
    <TestMethod>
    Public Sub AlignsColumnsAndDeletesRows()
        Dim source As String = Join("| 名前 | 数 |", "|------|----|", "| a | 1 |", "| b | 2 |")
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim table As EditBlock = map.Blocks(0)
        Assert.AreEqual("|------|---:|", TableAlignment.SetAlignment(source, table, 1, ColumnAlignment.Right).Inserted)
        Assert.AreEqual("|:-----|----|", TableAlignment.SetAlignment(source, table, 0, ColumnAlignment.Left).Inserted)
        Assert.AreEqual("|:----:|----|", TableAlignment.SetAlignment(source, table, 0, ColumnAlignment.Center).Inserted)
        Assert.IsNull(TableAlignment.SetAlignment(source, table, 0, ColumnAlignment.None))
        Assert.IsNull(TableAlignment.SetAlignment(source, table, 5, ColumnAlignment.Right))
        ' 短い - と、前後の | のない表
        Dim bare As String = Join("a | b", "-|-", "1 | 2")
        Assert.AreEqual("-|-:", TableAlignment.SetAlignment(bare, EditRendering.Check(bare, Token).Blocks(0), 1, ColumnAlignment.Right).Inserted)
        Assert.AreEqual(":-:|-", TableAlignment.SetAlignment(bare, EditRendering.Check(bare, Token).Blocks(0), 0, ColumnAlignment.Center).Inserted)
        ' 引用の中の表
        Dim quoted As String = Join("> | a |", "> |---|", "> | 1 |")
        Dim quotedTable As EditBlock = EditRendering.Check(quoted, Token).Blocks.First(Function(b) b.Kind = EditBlockKind.Table)
        Assert.AreEqual("> |--:|", TableAlignment.SetAlignment(quoted, quotedTable, 0, ColumnAlignment.Right).Inserted)
        ' 行の削除（最後の行は前の改行ごと）
        Dim row As TextEdit = TableAlignment.DeleteRow(source, table, 0)
        Assert.AreEqual("| a | 1 |" & vbLf, row.Removed)
        Dim lastRow As TextEdit = TableAlignment.DeleteRow(source, table, 1)
        Assert.AreEqual(vbLf & "| b | 2 |", lastRow.Removed)
        Assert.IsNull(TableAlignment.DeleteRow(source, table, 2))
    End Sub

    ''' <summary>置き換え（Nothing は置き換えなし）を当てた文字。</summary>
    Private Shared Function Applied(source As String, edit As TextEdit) As String
        Assert.IsNotNull(edit)
        Return source.Substring(0, edit.Start) & edit.Inserted & source.Substring(edit.Start + edit.Removed.Length)
    End Function

    ''' <summary>
    ''' 列を折り返さない印の付け外し（02 §7.7。04 §7.4。M4-227）。見出しのセルの中身の後ろに空白なしで足し、外すときは前の空白ごと、同じセルの印を
    ''' すべて消す。\ で終わるセルには空白を挟む（\&lt; にしない）。印は構文木で決める（コードの中は印でない）。見出しの行のセルが足りなければ断る。
    ''' </summary>
    <TestMethod>
    Public Sub TogglesNoWrapColumns()
        Dim source As String = Join("| 名前 | サーバ |", "|---|---|", "| a | srv-01 |")
        Dim table As EditBlock = EditRendering.Check(source, Token).Blocks(0)
        Assert.AreEqual(0, TableAlignment.NoWrapColumns(table).Count)
        Dim added As String = Applied(source, TableAlignment.SetNoWrap(source, table, 1, True).Edit)
        Assert.AreEqual(Join("| 名前 | サーバ<!-- nowrap --> |", "|---|---|", "| a | srv-01 |"), added)
        Dim addedTable As EditBlock = EditRendering.Check(added, Token).Blocks(0)
        CollectionAssert.AreEqual(New Integer() {1}, TableAlignment.NoWrapColumns(addedTable))
        StringAssert.Contains(MarkdownExplorer.Core.Documents.MarkdownConverter.ToHtml(added), "cell-nowrap")
        ' すでにその状態なら何もしない
        Assert.IsNull(TableAlignment.SetNoWrap(added, addedTable, 1, True).Edit)
        Assert.IsNull(TableAlignment.SetNoWrap(added, addedTable, 0, False).Edit)
        ' 外す（前の空白ごと）
        Assert.AreEqual(source, Applied(added, TableAlignment.SetNoWrap(added, addedTable, 1, False).Edit))
        ' 同じセルの印はすべて消す（大文字・空白の違う形も）
        Dim twice As String = Join("| 名前 | サーバ <!--NOWRAP--> x <!-- nowrap --> |", "|---|---|", "| a | srv-01 |")
        Dim twiceTable As EditBlock = EditRendering.Check(twice, Token).Blocks(0)
        CollectionAssert.AreEqual(New Integer() {1}, TableAlignment.NoWrapColumns(twiceTable))
        Assert.AreEqual(Join("| 名前 | サーバ x |", "|---|---|", "| a | srv-01 |"), Applied(twice, TableAlignment.SetNoWrap(twice, twiceTable, 1, False).Edit))
        ' \ で終わるセル（空白を挟んで足し、外すと元に戻る）
        Dim escaped As String = Join("| C:\ | b |", "|---|---|", "| 1 | 2 |")
        Dim escapedAdded As String = Applied(escaped, TableAlignment.SetNoWrap(escaped, EditRendering.Check(escaped, Token).Blocks(0), 0, True).Edit)
        Assert.AreEqual(Join("| C:\ <!-- nowrap --> | b |", "|---|---|", "| 1 | 2 |"), escapedAdded)
        Dim escapedTable As EditBlock = EditRendering.Check(escapedAdded, Token).Blocks(0)
        CollectionAssert.AreEqual(New Integer() {0}, TableAlignment.NoWrapColumns(escapedTable))
        Assert.AreEqual(escaped, Applied(escapedAdded, TableAlignment.SetNoWrap(escapedAdded, escapedTable, 0, False).Edit))
        ' コードの中・\< の形は印でない（付けると印が足される）
        Dim code As String = Join("| a `<!-- nowrap -->` | b \<!-- nowrap --> |", "|---|---|")
        Assert.AreEqual(0, TableAlignment.NoWrapColumns(EditRendering.Check(code, Token).Blocks(0)).Count)
        ' 引用の中の表・前後の | のない表・空の見出しのセル
        Dim quoted As String = Join("> | a |", "> |---|", "> | 1 |")
        Dim quotedTable As EditBlock = EditRendering.Check(quoted, Token).Blocks.First(Function(b) b.Kind = EditBlockKind.Table)
        Assert.AreEqual(Join("> | a<!-- nowrap --> |", "> |---|", "> | 1 |"), Applied(quoted, TableAlignment.SetNoWrap(quoted, quotedTable, 0, True).Edit))
        Dim bare As String = Join("a | b", "-|-", "1 | 2")
        Assert.AreEqual(Join("a | b<!-- nowrap -->", "-|-", "1 | 2"), Applied(bare, TableAlignment.SetNoWrap(bare, EditRendering.Check(bare, Token).Blocks(0), 1, True).Edit))
        Dim empty As String = Join("| a |  |", "|---|---|", "| 1 | 2 |")
        Dim emptyAdded As String = Applied(empty, TableAlignment.SetNoWrap(empty, EditRendering.Check(empty, Token).Blocks(0), 1, True).Edit)
        CollectionAssert.AreEqual(New Integer() {1}, TableAlignment.NoWrapColumns(EditRendering.Check(emptyAdded, Token).Blocks(0)), emptyAdded)
        ' 見出しの行のセルが足りない列は断る
        Dim refused As EditAttempt = TableAlignment.SetNoWrap(source, table, 5, True)
        Assert.IsNull(refused.Edit)
        Assert.IsNotNull(refused.Refusal)
        ' 編集の状態から（1 回の変更。元に戻せる）
        Dim session As New EditSession(source, MarkdownExplorer.Core.Documents.TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Assert.IsNotNull(session.SetColumnNoWrap(Token, 0, 1, True).Edit)
        Assert.AreEqual(added, session.Text)
        Assert.IsTrue(session.IsDirty)
        Assert.IsNull(session.SetColumnNoWrap("other000", 0, 1, False).Edit, "目印が違えば何もしない")
    End Sub

    ''' <summary>列ごとの寄せ（表の行を足す入力欄の列。区切りの行のセルの数で、セルの多い行があっても増やさない。M4-126）。</summary>
    <TestMethod>
    Public Sub ReadsColumnAlignments()
        Dim source As String = Join("| A | B | C | D |", "|:--|:-:|--:| --- |", "| 1 | 2 | 3 | 4 | 5 |")
        CollectionAssert.AreEqual({ColumnAlignment.Left, ColumnAlignment.Center, ColumnAlignment.Right, ColumnAlignment.None},
                                  TableAlignment.Alignments(source, EditRendering.Check(source, Token).Blocks(0)))
        ' 前後の | のない表・引用の中の表
        Dim bare As String = Join("a | b", "-|-:", "1 | 2")
        CollectionAssert.AreEqual({ColumnAlignment.None, ColumnAlignment.Right}, TableAlignment.Alignments(bare, EditRendering.Check(bare, Token).Blocks(0)))
        Dim quoted As String = Join("> | a |", "> |:-:|", "> | 1 |")
        Dim quotedTable As EditBlock = EditRendering.Check(quoted, Token).Blocks.First(Function(b) b.Kind = EditBlockKind.Table)
        CollectionAssert.AreEqual({ColumnAlignment.Center}, TableAlignment.Alignments(quoted, quotedTable))
        ' 表でないブロックは空
        Dim paragraph As String = Join("段落")
        Assert.AreEqual(0, TableAlignment.Alignments(paragraph, EditRendering.Check(paragraph, Token).Blocks(0)).Count)
    End Sub

    ''' <summary>改行で終わらない文書・空白だけの行が続く文書・引用の中の最後のブロック（文書の終わり方を変えない）。</summary>
    <TestMethod>
    Public Sub DeletesLastBlocksKeepingTheEnding()
        Assert.AreEqual("a", DeleteBlock(Join("a", "", "b"), EditBlockKind.Paragraph, 1))
        Assert.AreEqual("a", DeleteBlock("a" & vbCrLf & vbCrLf & "b", EditBlockKind.Paragraph, 1))
        Assert.AreEqual("a" & vbLf, DeleteBlock(Join("a", "", "b", "  ", ""), EditBlockKind.Paragraph, 1))
        Assert.AreEqual(Join("> a"), DeleteBlock(Join("> a", ">", "> b"), EditBlockKind.Paragraph, 1))
    End Sub

    ''' <summary>ソースの編集の前後の改行は除き（字下げは残す）、改行の形だけの違いは変わらないとみなす。</summary>
    <TestMethod>
    Public Sub TrimsNewlinesOfEditedSource()
        Dim source As String = Join("前", "", "段落", "", "後")
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim paragraph As Integer = map.Blocks(1).Index
        Dim edit As TextEdit = BlockRemoval.ReplaceSource(source, map, paragraph, vbLf & "  直した段落" & vbCrLf & vbCrLf)
        Assert.AreEqual("  直した段落", edit.Inserted)
        Assert.IsNull(BlockRemoval.ReplaceSource(source, map, paragraph, "段落" & vbCrLf))
        Dim mixed As String = "a" & vbCrLf & "b" & vbLf & vbLf & "c"
        Dim mixedMap As EditMap = EditRendering.Check(mixed, Token)
        Assert.IsNull(BlockRemoval.ReplaceSource(mixed, mixedMap, 0, "a" & vbLf & "b"))
    End Sub

    ''' <summary>表のセルの分け方: \| は 1 つのセルの中、前後の | のない表と引用の中の表の数値の列、引用の中の表の行の削除。</summary>
    <TestMethod>
    Public Sub SplitsTableCells()
        Dim escaped As String = Join("| 名前 | 数 |", "|---|---|", "| a\|b | 1 |", "| c | 2 |")
        CollectionAssert.AreEqual({1}, TableAlignment.NumericColumns(escaped, EditRendering.Check(escaped, Token).Blocks(0)).ToArray())
        Dim bare As String = Join("名前 | 数", "---|---", "a | 1,000", "b | 2")
        Assert.AreEqual("---|--:", TableAlignment.RightAlignNumericColumns(bare, EditRendering.Check(bare, Token).Blocks(0)).Inserted)
        Dim quoted As String = Join("> | 名前 | 数 |", "> |---|---|", "> | a | 1 |", "> | b | 2 |")
        Dim table As EditBlock = EditRendering.Check(quoted, Token).Blocks.First(Function(b) b.Kind = EditBlockKind.Table)
        Assert.AreEqual("> |---|--:|", TableAlignment.RightAlignNumericColumns(quoted, table).Inserted)
        Assert.AreEqual("> | a | 1 |" & vbLf, TableAlignment.DeleteRow(quoted, table, 0).Removed)
    End Sub

    ''' <summary>EditSession からのブロックの操作（当てたら対応を外し、元に戻せる。目印・番号が合わなければ何もしない）。</summary>
    <TestMethod>
    Public Sub AppliesBlockOperationsThroughTheSession()
        Dim source As String = Join("前", "", "| 名前 | 数 |", "|---|---|", "| a | 1 |", "| b | 2 |")
        Dim session As New EditSession(source, Core.Documents.TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        Dim attach As Action = Sub() session.SetMap(EditRendering.Check(session.Text, Token))
        attach()
        Dim table As Integer = session.Map.Blocks.First(Function(b) b.Kind = EditBlockKind.Table).Index
        Assert.AreEqual(Join("| 名前 | 数 |", "|---|---|", "| a | 1 |", "| b | 2 |"), session.BlockSource(Token, table))
        Assert.IsNull(session.BlockSource("ffffffff", table))
        Assert.IsFalse(session.DeleteBlock(Token, 99))
        Assert.IsTrue(session.RightAlignNumericColumns(Token, table))
        Assert.IsNull(session.Map)
        StringAssert.Contains(session.Text, "|---|--:|")
        attach()
        Assert.IsTrue(session.SetColumnAlignment(Token, table, 0, ColumnAlignment.Center))
        StringAssert.Contains(session.Text, "|:-:|--:|")
        attach()
        Assert.IsTrue(session.DeleteTableRow(Token, table, 0))
        Assert.IsFalse(session.Text.Contains("| a | 1 |"))
        attach()
        Assert.IsTrue(session.ReplaceBlockSource(Token, 0, "前の段落"))
        StringAssert.StartsWith(session.Text, "前の段落" & vbLf)
        attach()
        Assert.IsTrue(session.DeleteBlock(Token, 0))
        StringAssert.StartsWith(session.Text, "| 名前 | 数 |")
        ' 5 つの操作を戻すと元に戻る
        For i As Integer = 1 To 5
            Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Next
        Assert.AreEqual(source, session.Text)
        Assert.IsFalse(session.IsDirty)
    End Sub

    ''' <summary>数値の列: 全角・− ・桁区切り・小数・%・通貨の記号を許し、空のセルは除く。すべて空の列・文字のある列は数値の列ではない。</summary>
    <TestMethod>
    Public Sub FindsNumericColumns()
        Dim source As String = Join("| 名前 | 数 | 率 | 金額 | 空 | 混 |",
                                    "|---|---|---|---|---|---|",
                                    "| a | １２ | 3.5% | ¥1,280 |  | 1 |",
                                    "| b | −3 |  | $12 |  | x |")
        Dim map As EditMap = EditRendering.Check(source, Token)
        CollectionAssert.AreEqual({1, 2, 3}, TableAlignment.NumericColumns(source, map.Blocks(0)).ToArray())
        Assert.AreEqual("|---|--:|--:|--:|---|---|", TableAlignment.RightAlignNumericColumns(source, map.Blocks(0)).Inserted)
        Dim words As String = Join("| a |", "|---|", "| x |")
        Assert.IsNull(TableAlignment.RightAlignNumericColumns(words, EditRendering.Check(words, Token).Blocks(0)))
    End Sub

    ''' <summary>外側の項目と同じ行で始まる項目の削除は、外側の印を残す（B-ED-05。M4-292）。</summary>
    <TestMethod>
    Public Sub DeletesItemStartingOnOuterItemLine()
        Assert.AreEqual("- - b", DeleteBlock(Join("- - a", "  - b"), EditBlockKind.ListItem, 1))
        Assert.AreEqual("- 2. b", DeleteBlock(Join("- 1. a", "  2. b"), EditBlockKind.ListItem, 1))
        ' 2 つ目の項目は、行ごと消す（外側の印の行ではない）
        Assert.AreEqual("- - a", DeleteBlock(Join("- - a", "  - b"), EditBlockKind.ListItem, 2))
    End Sub

    ''' <summary>段落の直前のリンクの参照の定義は、段落を削除しても残す（B-ED-06。M4-292）。</summary>
    <TestMethod>
    Public Sub KeepsLinkReferenceDefinitionBeforeParagraph()
        Dim result As String = DeleteBlock(Join("[a]: /u", "本文", "", "次"), EditBlockKind.Paragraph, 0)
        Assert.AreEqual(Join("[a]: /u", "", "次"), result)
    End Sub

    ''' <summary>列を折り返さない印の位置は構文木の見出しのセルから取る: リストの印と同じ行で始まる表・見出しのコードの中の <c>|</c> でもずれない（B-ED-07。M4-293）。</summary>
    <TestMethod>
    Public Sub NoWrapUsesParsedHeaderCells()
        Dim listed As String = Join("- | a | b |", "  |---|---|", "  | 1 | 2 |")
        Dim listedTable As EditBlock = EditRendering.Check(listed, Token).Blocks.First(Function(b) b.Kind = EditBlockKind.Table)
        Dim listedAdded As String = Applied(listed, TableAlignment.SetNoWrap(listed, listedTable, 0, True).Edit)
        Assert.AreEqual(Join("- | a<!-- nowrap --> | b |", "  |---|---|", "  | 1 | 2 |"), listedAdded)
        CollectionAssert.AreEqual(New Integer() {0}, TableAlignment.NoWrapColumns(EditRendering.Check(listedAdded, Token).Blocks.First(Function(b) b.Kind = EditBlockKind.Table)))

        Dim code As String = Join("| `x|y` | b |", "|---|---|", "| 1 | 2 |")
        Dim codeTable As EditBlock = EditRendering.Check(code, Token).Blocks(0)
        Dim codeAdded As String = Applied(code, TableAlignment.SetNoWrap(code, codeTable, 1, True).Edit)
        Assert.AreEqual(Join("| `x|y` | b<!-- nowrap --> |", "|---|---|", "| 1 | 2 |"), codeAdded)
        CollectionAssert.AreEqual(New Integer() {1}, TableAlignment.NoWrapColumns(EditRendering.Check(codeAdded, Token).Blocks(0)))
    End Sub

    ''' <summary>見出し・区切り線を空行なしで挟んだ段落の削除は、前後の見出し・区切り線を巻き込まない（T-13。M4-295）。</summary>
    <TestMethod>
    Public Sub DeletesParagraphBetweenHeadingAndRuleWithoutBlankLines()
        Assert.AreEqual(Join("# H", "***", "x"), DeleteBlock(Join("# H", "para", "***", "x"), EditBlockKind.Paragraph, 0))
        Assert.AreEqual(Join("# H", "# I"), DeleteBlock(Join("# H", "para", "# I"), EditBlockKind.Paragraph, 0))
        Assert.AreEqual(Join("# H", "", "x"), DeleteBlock(Join("# H", "para", "", "x"), EditBlockKind.Paragraph, 0))
    End Sub

    ''' <summary>CR だけの改行の文書でも、ブロックの削除は行を取り違えない（T-13。M4-295）。</summary>
    <TestMethod>
    Public Sub DeletesBlocksInCrOnlyDocuments()
        Dim cr As String = vbCr
        Assert.AreEqual("a" & cr & cr & "c", DeleteBlock("a" & cr & cr & "b" & cr & cr & "c", EditBlockKind.Paragraph, 1))
        Assert.AreEqual("- a" & cr & "- c", DeleteBlock("- a" & cr & "- b" & cr & "- c", EditBlockKind.ListItem, 1))
    End Sub

    ''' <summary>同じ行の項目の削除を、CRLF の文書と引用の中でも（外側の印・引用の印を残す。B-ED-05。M4-292）。</summary>
    <TestMethod>
    Public Sub DeletesItemStartingOnOuterItemLineInCrLfAndQuote()
        Assert.AreEqual("- - b", DeleteBlock("- - a" & vbCrLf & "  - b", EditBlockKind.ListItem, 1))
        Assert.AreEqual("> - - b", DeleteBlock("> - - a" & vbLf & ">   - b", EditBlockKind.ListItem, 1))
    End Sub

End Class
