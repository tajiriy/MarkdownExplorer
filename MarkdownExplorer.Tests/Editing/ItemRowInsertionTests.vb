Imports MarkdownExplorer.Core
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>リストの項目・表の行を足す（02 §7.7 の「段落・行・項目を足す」、04 §7.4。M4-119）。</summary>
<TestClass>
Public Class ItemRowInsertionTests

    Private Const Token As String = "abcd0123"

    Private Shared Function Join(ParamArray lines As String()) As String
        Return String.Join(vbLf, lines)
    End Function

    Private Shared Function Applied(source As String, attempt As EditAttempt) As String
        Assert.IsNull(attempt.Refusal, attempt.Refusal)
        Assert.IsNotNull(attempt.Edit)
        Dim edit As TextEdit = attempt.Edit
        Assert.AreEqual(source.Substring(edit.Start, edit.Removed.Length), edit.Removed)
        Return source.Substring(0, edit.Start) & edit.Inserted & source.Substring(edit.Start + edit.Removed.Length)
    End Function

    ''' <summary>source の n 番目（0 から）のリストの項目に、項目を足した結果。</summary>
    Private Shared Function AddItems(source As String, n As Integer, below As Boolean, ParamArray texts As String()) As String
        Return Applied(source, ItemAttempt(source, n, below, texts))
    End Function

    Private Shared Function ItemAttempt(source As String, n As Integer, below As Boolean, ParamArray texts As String()) As EditAttempt
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim item As EditBlock = map.Blocks.Where(Function(b) b.Kind = EditBlockKind.ListItem).ToList()(n)
        Return BlockInsertion.ListItems(source, map, item.Index, below, texts)
    End Function

    ''' <summary>source の n 番目の表の、行 row（見出しが 0）に、行を足した結果。</summary>
    Private Shared Function AddRows(source As String, row As Integer, below As Boolean, ParamArray rows As String()()) As String
        Return Applied(source, RowAttempt(source, row, below, rows))
    End Function

    Private Shared Function RowAttempt(source As String, row As Integer, below As Boolean, ParamArray rows As String()()) As EditAttempt
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim table As EditBlock = map.Blocks.First(Function(b) b.Kind = EditBlockKind.Table)
        Return BlockInsertion.TableRows(source, map, table.Index, row, below, rows)
    End Function

    ''' <summary>箇条書きの印（- * +）と印の後の空白をそのまま使い、上・下に足す。段落の中から対象にしても、いちばん内側の項目に足す。</summary>
    <TestMethod>
    Public Sub AddsBulletItems()
        Assert.AreEqual(Join("- a", "- 新", "- b"), AddItems(Join("- a", "- b"), 0, True, "新"))
        Assert.AreEqual(Join("- a", "- 新", "- b"), AddItems(Join("- a", "- b"), 1, False, "新"))
        Assert.AreEqual(Join("* a", "* 新1", "* 新2", ""), AddItems(Join("* a", ""), 0, True, "新1", "", "新2"))
        Assert.AreEqual(Join("+   a", "+   新", ""), AddItems(Join("+   a", ""), 0, True, "新"))
        Assert.AreEqual(Join("-  a", "-  新", ""), AddItems(Join("-  a", ""), 0, True, "新"))
        ' 字下げしたリスト
        Assert.AreEqual(Join("  - a", "  - 新", ""), AddItems(Join("  - a", ""), 0, True, "新"))
        Assert.AreEqual(Join("  - 新", "  - a", ""), AddItems(Join("  - a", ""), 0, False, "新"))
        ' 印の後の空白が 5 つ以上（字下げのコードで始まる項目）・ない（空の項目）は 1 つ
        Assert.AreEqual(Join("-     code", "- 新", ""), AddItems(Join("-     code", ""), 0, True, "新"))
        Assert.AreEqual(Join("-", "- 新", "- b"), AddItems(Join("-", "- b"), 0, True, "新"))
        ' 段落の中から
        Dim source As String = Join("- a", "- b")
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim paragraph As EditBlock = map.Blocks.Where(Function(b) b.Kind = EditBlockKind.Paragraph).ToList()(1)
        Assert.AreEqual(Join("- a", "- b", "- 新"), Applied(source, BlockInsertion.ListItems(source, map, paragraph.Index, True, {"新"})))
        ' 打った文字の行の始めの記号に \
        Assert.AreEqual(Join("- a", "- \- 新", ""), AddItems(Join("- a", ""), 0, True, "- 新"))
    End Sub

    ''' <summary>入れ子・引用の中・外側の項目と同じ行の項目（外側の印を空白に）。入れ子の中身のある項目の下は、中身の後ろ。</summary>
    <TestMethod>
    Public Sub AddsNestedAndQuotedItems()
        Assert.AreEqual(Join("- a", "  - x", "  - 新", "- b"), AddItems(Join("- a", "  - x", "- b"), 1, True, "新"))
        Assert.AreEqual(Join("- a", "  - x", "- 新", "- b"), AddItems(Join("- a", "  - x", "- b"), 0, True, "新"))
        Assert.AreEqual(Join("> - a", "> - 新", "> - b"), AddItems(Join("> - a", "> - b"), 0, True, "新"))
        ' 外側の項目と同じ行で始まる項目: 上に足すと外側の印の後ろに入り、元の項目は字下げされる
        Assert.AreEqual(Join("- 1. 新", "  2. a", "  3. b"), AddItems(Join("- 1. a", "  2. b"), 1, False, "新"))
        Assert.AreEqual(Join("- - a", "  - 新", "  - b"), AddItems(Join("- - a", "  - b"), 1, True, "新"))
        ' 脚注の名札と同じ行で始まるリストは断る
        Dim attempt As EditAttempt = ItemAttempt(Join("本文[^1]", "", "[^1]: - a", "    - b"), 0, True, "新")
        Assert.IsNull(attempt.Edit)
        Assert.IsNotNull(attempt.Refusal)
    End Sub

    ''' <summary>チェックボックスの項目は [ ] を付ける。空けたリストは項目の間に空行（引用の中は &gt;）を置く。</summary>
    <TestMethod>
    Public Sub AddsTaskItemsAndLooseItems()
        Assert.AreEqual(Join("- [x] a", "- [ ] 新", ""), AddItems(Join("- [x] a", ""), 0, True, "新"))
        Assert.AreEqual(Join("- [ ] 新", "- [ ] a", ""), AddItems(Join("- [ ] a", ""), 0, False, "新"))
        Assert.AreEqual(Join("- a", "", "- 新", "", "- b"), AddItems(Join("- a", "", "- b"), 0, True, "新"))
        Assert.AreEqual(Join("- a", "", "- b", "", "- 新"), AddItems(Join("- a", "", "- b"), 1, True, "新"))
        Assert.AreEqual(Join("- 新", "", "- a", "", "- b"), AddItems(Join("- a", "", "- b"), 0, False, "新"))
        Assert.AreEqual(Join("> - a", ">", "> - 新", ">", "> - b"), AddItems(Join("> - a", ">", "> - b"), 0, True, "新"))
    End Sub

    ''' <summary>
    ''' 番号: 1 ずつ増えていれば続きの番号を付けて後ろを振り直す。すべて同じ番号なら同じ番号。桁が変わる項目があれば後ろは振り直さない。
    ''' </summary>
    <TestMethod>
    Public Sub NumbersOrderedItems()
        Assert.AreEqual(Join("1. a", "2. 新", "3. b", "4. c"), AddItems(Join("1. a", "2. b", "3. c"), 0, True, "新"))
        Assert.AreEqual(Join("1. 新1", "2. 新2", "3. a", "4. b"), AddItems(Join("1. a", "2. b"), 0, False, "新1", "新2"))
        Assert.AreEqual(Join("1) a", "2) b", "3) 新"), AddItems(Join("1) a", "2) b"), 1, True, "新"))
        Assert.AreEqual(Join("3. a", "4. 新", "5. b"), AddItems(Join("3. a", "4. b"), 0, True, "新"))
        Assert.AreEqual(Join("1. a", "1. 新", "1. b"), AddItems(Join("1. a", "1. b"), 0, True, "新"))
        ' 9. → 10. になる項目があれば、後ろは振り直さない（足した項目は続きの番号）
        Dim nine As String = Join("8. a", "9. b", "   続き")
        Assert.AreEqual(Join("8. a", "9. 新", "9. b", "   続き"), AddItems(nine, 0, True, "新"))
        ' 3 つ以上の後ろ・) の区切り・引用の中の空けたリスト
        Assert.AreEqual(Join("1) a", "2) 新", "3) b", "4) c", "5) d"), AddItems(Join("1) a", "2) b", "3) c", "4) d"), 0, True, "新"))
        Assert.AreEqual(Join("> 1. a", ">", "> 2. 新", ">", "> 3. b"), AddItems(Join("> 1. a", ">", "> 2. b"), 0, True, "新"))
        ' 0 で始まる番号は桁をそろえる
        Assert.AreEqual(Join("01. a", "02. 新", "03. b"), AddItems(Join("01. a", "02. b"), 0, True, "新"))
        ' 振り直しても表示（変換し直した番号）は 1 から続く
        Dim result As String = AddItems(Join("1. a", "2. b", "3. c"), 1, False, "新")
        Dim map As EditMap = EditRendering.Check(result, Token)
        Assert.AreEqual(4, map.Blocks.Where(Function(b) b.Kind = EditBlockKind.ListItem).Count())
    End Sub

    ''' <summary>表の行: 上・下・見出しの下、区切りの行の形（先頭と末尾の |・引用の中）、セルの記号に \、すべて空の行は足さない。</summary>
    <TestMethod>
    Public Sub AddsTableRows()
        Dim table As String = Join("| a | b |", "|---|--:|", "| 1 | 2 |")
        Assert.AreEqual(Join("| a | b |", "|---|--:|", "| 1 | 2 |", "| x | y |"), AddRows(table, 1, True, {"x", "y"}))
        Assert.AreEqual(Join("| a | b |", "|---|--:|", "| x | y |", "| 1 | 2 |"), AddRows(table, 1, False, {"x", "y"}))
        Assert.AreEqual(Join("| a | b |", "|---|--:|", "| x | y |", "| 1 | 2 |"), AddRows(table, 0, True, {"x", "y"}))
        Assert.AreEqual(Join("| a | b |", "|---|--:|", "| 1 | 2 |", "| x |  |", "| z | w |"), AddRows(table, 1, True, {"x", ""}, {"", ""}, {"z", "w"}))
        Assert.AreEqual(Join("| a | b |", "|---|--:|", "| 1 | 2 |", "| x\|y | \*z\* |"), AddRows(table, 1, True, {"x|y", "*z*"}))
        Assert.AreEqual(Join("> | a | b |", "> |---|---|", "> | x | y |"), AddRows(Join("> | a | b |", "> |---|---|"), 0, True, {"x", "y"}))
        Assert.AreEqual(Join("a | b", "--|--", "1 | 2", "x | y"), AddRows(Join("a | b", "--|--", "1 | 2"), 1, True, {"x", "y"}))
        Assert.AreEqual(Join("| a | b", "|---|---", "| x | y"), AddRows(Join("| a | b", "|---|---"), 0, True, {"x", "y"}))
        Assert.AreEqual(Join("a | b |", "---|---|", "x | y |"), AddRows(Join("a | b |", "---|---|"), 0, True, {"x", "y"}))
        ' 末尾の | がない表で、最後のセルが空なら、行の終わりの空白は書かない
        Assert.AreEqual(Join("a | b", "--|--", "x |"), AddRows(Join("a | b", "--|--"), 0, True, {"x", ""}))
        ' 先頭の | がない表で、最初のセルが空・行の始めの記号で始まるときは | を付ける
        Assert.AreEqual(Join("a | b", "--|--", "|  | y"), AddRows(Join("a | b", "--|--"), 0, True, {"", "y"}))
        Assert.AreEqual(Join("a | b", "--|--", "| # x | y"), AddRows(Join("a | b", "--|--"), 0, True, {"# x", "y"}))
        ' セルの改行は <br>（終わりの改行は書かない。改行で始まるときは、先頭の | がない表でも | を付ける。M4-228）
        Assert.AreEqual(Join("| a | b |", "|---|--:|", "| 1 | 2 |", "| x<br>y | z |"), AddRows(table, 1, True, {"x" & vbLf & "y" & vbLf, "z"}))
        Assert.AreEqual(Join("a | b", "--|--", "| <br>x | y"), AddRows(Join("a | b", "--|--"), 0, True, {vbLf & "x", "y"}))
        Assert.IsNull(RowAttempt(table, 1, True, {vbLf, ""}).Edit)
        ' 見出しの行の上には足さない・すべて空・セルの数の食い違い
        Assert.IsNotNull(RowAttempt(table, 0, False, {"x", "y"}).Refusal)
        Dim empty As EditAttempt = RowAttempt(table, 1, True, {"", " "})
        Assert.IsNull(empty.Edit)
        Assert.IsNull(empty.Refusal)
        Assert.IsNotNull(RowAttempt(table, 1, True, {"x"}).Refusal)
        ' 変換し直すと、足した行のセルが打った文字になる
        Dim map As EditMap = EditRendering.Check(AddRows(table, 1, True, {"x|y", "*z*"}), Token)
        CollectionAssert.AreEqual({"a", "b", "1", "2", "x|y", "*z*"}, map.Runs.Select(Function(r) r.Text).ToArray())
    End Sub

    ''' <summary>リストの中の表は、区切りの行の字下げで足す。</summary>
    <TestMethod>
    Public Sub AddsRowsToTableInList()
        Assert.AreEqual(Join("- | a | b |", "  |---|---|", "  | x | y |"), AddRows(Join("- | a | b |", "  |---|---|"), 0, True, {"x", "y"}))
    End Sub

    ''' <summary>CRLF の文書は CRLF で（空けたリストの間の行・番号の振り直し・表の行の上と下）。</summary>
    <TestMethod>
    Public Sub KeepsCrLf()
        Dim crlf As Func(Of String(), String) = Function(lines) String.Join(vbCrLf, lines)
        Assert.AreEqual(crlf({"1. a", "", "2. 新", "", "3. b", ""}), AddItems(crlf({"1. a", "", "2. b", ""}), 0, True, "新"))
        Assert.AreEqual(crlf({"1. 新", "2. a", "3. b"}), AddItems(crlf({"1. a", "2. b"}), 0, False, "新"))
        Dim table As String = crlf({"| a |", "|---|", "| 1 |"})
        Assert.AreEqual(crlf({"| a |", "|---|", "| 1 |", "| x |"}), AddRows(table, 1, True, {"x"}))
        Assert.AreEqual(crlf({"| a |", "|---|", "| x |", "| 1 |"}), AddRows(table, 1, False, {"x"}))
    End Sub

    ''' <summary>リストの項目の中でない対象・表でない対象・範囲の外の行は断る。</summary>
    <TestMethod>
    Public Sub RefusesWrongTargets()
        Dim source As String = Join("段落", "", "- a", "", "| h |", "|---|")
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim paragraph As Integer = map.Blocks.First(Function(b) b.Kind = EditBlockKind.Paragraph).Index
        Dim attempt As EditAttempt = BlockInsertion.ListItems(source, map, paragraph, True, {"新"})
        Assert.IsNull(attempt.Edit)
        Assert.IsNotNull(attempt.Refusal)
        Assert.IsNotNull(BlockInsertion.TableRows(source, map, paragraph, 0, True, {New String() {"x"}}).Refusal)
        Dim table As Integer = map.Blocks.First(Function(b) b.Kind = EditBlockKind.Table).Index
        Assert.IsNotNull(BlockInsertion.TableRows(source, map, table, 1, True, {New String() {"x"}}).Refusal)
        Assert.IsNotNull(BlockInsertion.TableRows(source, map, table, -1, True, {New String() {"x"}}).Refusal)
    End Sub

    ''' <summary>EditSession: 当てると 1 回で戻る。</summary>
    <TestMethod>
    Public Sub SessionInsertsItemsAndRows()
        Dim source As String = Join("1. a", "2. b", "", "| a |", "|---|")
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Dim item As Integer = session.Map.Blocks.First(Function(b) b.Kind = EditBlockKind.ListItem).Index
        Assert.IsNotNull(session.InsertListItems(Token, item, True, {"新"}).Edit)
        Assert.AreEqual(Join("1. a", "2. 新", "3. b", "", "| a |", "|---|"), session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(source, session.Text)
        session.SetMap(EditRendering.Check(source, Token))
        Dim table As Integer = session.Map.Blocks.First(Function(b) b.Kind = EditBlockKind.Table).Index
        Assert.IsNotNull(session.InsertTableRows(Token, table, 0, True, {New String() {"x"}}).Edit)
        Assert.AreEqual(Join("1. a", "2. b", "", "| a |", "|---|", "| x |"), session.Text)
        Assert.IsNull(session.InsertTableRows("stale000", table, 0, True, {New String() {"x"}}).Edit)
    End Sub

End Class
