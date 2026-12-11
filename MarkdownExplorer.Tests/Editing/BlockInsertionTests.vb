Imports MarkdownExplorer.Core
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>段落・Markdown を足す（02 §7.7 の「段落・行・項目を足す」、04 §7.4。M4-118）。</summary>
<TestClass>
Public Class BlockInsertionTests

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

    ''' <summary>source の、kind の n 番目（0 から）のブロック。</summary>
    Private Shared Function BlockOf(map As EditMap, kind As EditBlockKind, Optional n As Integer = 0) As Integer
        Return map.Blocks.Where(Function(b) b.Kind = kind).ToList()(n).Index
    End Function

    Private Shared Function AddParagraphs(source As String, kind As EditBlockKind?, n As Integer, below As Boolean, ParamArray texts As String()) As String
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim index As Integer = If(kind.HasValue, BlockOf(map, kind.Value, n), -1)
        Return Applied(source, BlockInsertion.Paragraphs(source, map, index, below, texts))
    End Function

    ''' <summary>段落の上・下・文書の最初と最後（前後を空行にする。文書の終わりの改行は保つ）。続けて足した段落の間は空行。</summary>
    <TestMethod>
    Public Sub AddsParagraphsAroundBlocks()
        Dim source As String = Join("A", "", "B", "", "C")
        Assert.AreEqual(Join("A", "", "B", "", "新", "", "C"), AddParagraphs(source, EditBlockKind.Paragraph, 1, True, "新"))
        Assert.AreEqual(Join("A", "", "新", "", "B", "", "C"), AddParagraphs(source, EditBlockKind.Paragraph, 1, False, "新"))
        Assert.AreEqual(Join("新", "", "A", "", "B", "", "C"), AddParagraphs(source, EditBlockKind.Paragraph, 0, False, "新"))
        Assert.AreEqual(Join("A", "", "B", "", "C", "", "新"), AddParagraphs(source, EditBlockKind.Paragraph, 2, True, "新"))
        Assert.AreEqual("A" & vbLf & vbLf & "新" & vbLf, AddParagraphs("A" & vbLf, EditBlockKind.Paragraph, 0, True, "新"))
        Assert.AreEqual(Join("A", "", "1", "", "2", "", "B", "", "C"), AddParagraphs(source, EditBlockKind.Paragraph, 0, True, "1", "", "  ", "2"))
        ' CRLF の文書は CRLF で
        Assert.AreEqual("A" & vbCrLf & vbCrLf & "新" & vbCrLf & vbCrLf & "B", AddParagraphs("A" & vbCrLf & vbCrLf & "B", EditBlockKind.Paragraph, 0, True, "新"))
    End Sub

    ''' <summary>前後の行が空行でなければ、空行を足す（段落の直後のリスト・見出しなど）。</summary>
    <TestMethod>
    Public Sub SeparatesFromAdjacentLines()
        Dim source As String = Join("A", "- x", "# 見出し")
        Assert.AreEqual(Join("A", "", "新", "", "- x", "# 見出し"), AddParagraphs(source, EditBlockKind.Paragraph, 0, True, "新"))
        Assert.AreEqual(Join("A", "", "新", "", "- x", "# 見出し"), AddParagraphs(source, EditBlockKind.List, 0, False, "新"))
        Assert.AreEqual(Join("A", "- x", "", "新", "", "# 見出し"), AddParagraphs(source, EditBlockKind.Heading, 0, False, "新"))
        Assert.AreEqual(Join("# 見出し", "", "新", "", "A"), AddParagraphs(Join("# 見出し", "A"), EditBlockKind.Heading, 0, True, "新"))
    End Sub

    ''' <summary>入れ物の中を対象にしても、文書の直下のブロック（入れ物）の上・下に足す。引用の後ろの &gt; だけの行は引用のもの。</summary>
    <TestMethod>
    Public Sub AddsAroundOutermostBlock()
        Dim list As String = Join("- a", "- b", "", "C")
        Assert.AreEqual(Join("- a", "- b", "", "新", "", "C"), AddParagraphs(list, EditBlockKind.Paragraph, 0, True, "新"))
        Assert.AreEqual(Join("新", "", "- a", "- b", "", "C"), AddParagraphs(list, EditBlockKind.ListItem, 1, False, "新"))
        Dim quote As String = Join("> a", ">", "", "B")
        Assert.AreEqual(Join("> a", ">", "", "新", "", "B"), AddParagraphs(quote, EditBlockKind.Paragraph, 0, True, "新"))
        Dim nested As String = Join("- a", "  > q", "  >", "B")
        Dim map As EditMap = EditRendering.Check(nested, Token)
        Dim inner As EditBlock = map.Blocks(BlockOf(map, EditBlockKind.Paragraph, 1))
        Assert.AreEqual(BlockOf(map, EditBlockKind.List), inner.Top)
        Assert.AreEqual(2, map.Blocks(inner.Top).OuterEndLine)
        ' 表（セルの中身は番号のあるブロックにならないので、表そのもの）・アラート・引用の中のブロックからも、外側の上・下
        For Each container As String In {Join("| a | b |", "|---|---|", "| 1 | 2 |"), Join("> [!NOTE]", "> x"), Join("> a", "> b")}
            Dim source As String = Join("P", "", container, "", "Q")
            map = EditRendering.Check(source, Token)
            Dim outer As EditBlock = map.Blocks(1)
            Dim insideBlock As EditBlock = If(map.Blocks.FirstOrDefault(Function(b) b.Parent = outer.Index), outer)
            Assert.AreEqual(outer.Kind = EditBlockKind.Table, insideBlock Is outer, container)
            Assert.AreEqual(outer.Index, insideBlock.Top, container)
            Assert.AreEqual(Join("P", "", container, "", "新", "", "Q"), Applied(source, BlockInsertion.Paragraphs(source, map, insideBlock.Index, True, {"新"})), container)
            Assert.AreEqual(Join("P", "", "新", "", container, "", "Q"), Applied(source, BlockInsertion.Paragraphs(source, map, insideBlock.Index, False, {"新"})), container)
        Next
    End Sub

    ''' <summary>打った文字は、Markdown の記号として働かないように \ を付け、前後の空白を除く。変換し直すと、打った文字の段落になる。</summary>
    <TestMethod>
    Public Sub EscapesTypedText()
        Dim typed As String() = {"# 見出しではない", "- リストではない", "1. 番号ではない", "> 引用ではない", "**太字ではない**", "---", "  前後の空白  ", "a  b",
                                 "```", "~~~", "<div>", "<!-- x", "[a]: b", "[^1]: 脚注ではない", "***", "1) 番号ではない", "+ x", "$$", "| a | b |"}
        Dim result As String = AddParagraphs("A", EditBlockKind.Paragraph, 0, True, typed)
        Dim map As EditMap = EditRendering.Check(result, Token)
        Assert.AreEqual(typed.Length + 1, map.Blocks.Count, result)
        Assert.IsTrue(map.Blocks.All(Function(b) b.Kind = EditBlockKind.Paragraph), result)
        CollectionAssert.AreEqual({"A", "# 見出しではない", "- リストではない", "1. 番号ではない", "> 引用ではない", "**太字ではない**", "---", "前後の空白", "a  b",
                                   "```", "~~~", "<div>", "<!-- x", "[a]: b", "[^1]: 脚注ではない", "***", "1) 番号ではない", "+ x", "$$", "| a | b |"},
                                  map.Runs.Select(Function(r) r.Text).ToArray(), result)
        StringAssert.Contains(result, "\# 見出しではない")
        ' 改行は空白に（改行のない文書は CRLF で足す）
        Assert.AreEqual("A" & vbCrLf & vbCrLf & "x y", AddParagraphs("A", EditBlockKind.Paragraph, 0, True, "x" & vbLf & "y"))
    End Sub

    ''' <summary>文書の最後（対象なし。生の HTML・余白）: 最後の空白だけでない行の後ろ。空の文書は中身だけ。</summary>
    <TestMethod>
    Public Sub AddsAtDocumentEnd()
        Assert.AreEqual(Join("A", "", "新", "", ""), AddParagraphs(Join("A", "", ""), Nothing, 0, True, "新"))
        Assert.AreEqual(Join("<div>", "x", "</div>", "", "新"), AddParagraphs(Join("<div>", "x", "</div>"), Nothing, 0, True, "新"))
        Assert.AreEqual("新", AddParagraphs("", Nothing, 0, True, "新"))
        Assert.AreEqual("新" & vbCrLf & "  " & vbCrLf, AddParagraphs("  " & vbCrLf, Nothing, 0, True, "新"))
        Assert.AreEqual("新" & vbCrLf & "  ", AddParagraphs("  ", Nothing, 0, True, "新"))
    End Sub

    ''' <summary>フロントマターの上・閉じていないフェンスの下（文書の最後も）には足さない（わけを返す）。閉じたフェンスの下には足す。</summary>
    <TestMethod>
    Public Sub RefusesFrontMatterAndOpenFences()
        Dim front As String = Join("---", "title: x", "---", "", "A")
        Dim map As EditMap = EditRendering.Check(front, Token)
        Dim attempt As EditAttempt = BlockInsertion.Paragraphs(front, map, BlockOf(map, EditBlockKind.FrontMatter), False, {"新"})
        Assert.IsNull(attempt.Edit)
        Assert.IsNotNull(attempt.Refusal)
        Assert.AreEqual(Join("---", "title: x", "---", "", "新", "", "A"), AddParagraphs(front, EditBlockKind.Paragraph, 0, False, "新"))
        Assert.AreEqual(Join("---", "title: x", "---", "", "新", "", "A"), AddParagraphs(front, EditBlockKind.FrontMatter, 0, True, "新"))
        For Each open As String In {Join("A", "", "```js", "code"), Join("A", "", "```mermaid", "graph TD"), Join("A", "", "$$", "x")}
            map = EditRendering.Check(open, Token)
            Dim fence As EditBlock = map.Blocks.Last()
            Assert.IsTrue(fence.OpenEnded, open)
            attempt = BlockInsertion.Paragraphs(open, map, fence.Index, True, {"新"})
            Assert.IsNull(attempt.Edit, open)
            StringAssert.StartsWith(attempt.Refusal, "閉じていない")
            Assert.IsTrue(map.EndsOpen, open)
            attempt = BlockInsertion.Paragraphs(open, map, -1, True, {"新"})
            Assert.IsNull(attempt.Edit, open)
            Assert.IsNotNull(attempt.Refusal, open)
            ' 上には足せる
            Assert.IsNotNull(BlockInsertion.Paragraphs(open, map, fence.Index, False, {"新"}).Edit, open)
        Next
        Dim closed As String = Join("```js", "code", "```")
        Assert.IsFalse(EditRendering.Check(closed, Token).Blocks(0).OpenEnded)
        Assert.IsFalse(EditRendering.Check(closed, Token).EndsOpen)
        Assert.AreEqual(Join("```js", "code", "```", "", "新"), AddParagraphs(closed, EditBlockKind.CodeBlock, 0, True, "新"))
        ' リストの中の閉じていないフェンスは、リストの終わりで閉じる（リストの下に足せる）
        Dim inList As String = Join("- a", "", "  ```js", "  code")
        map = EditRendering.Check(inList, Token)
        Assert.AreEqual(Join("- a", "", "  ```js", "  code", "", "新"), Applied(inList, BlockInsertion.Paragraphs(inList, map, BlockOf(map, EditBlockKind.CodeBlock), True, {"新"})))
    End Sub

    ''' <summary>
    ''' 終わりの印まで続く生の HTML（コメント・pre・script など）が閉じずに文書が終わるときは、文書の最後に足さない。閉じていれば足す。脚注には足さない。
    ''' </summary>
    <TestMethod>
    Public Sub RefusesUnclosedHtmlAtEndAndFootnotes()
        For Each open As String In {Join("A", "", "<!-- メモ", "続き"), Join("A", "", "<pre>", "x"), Join("A", "", "<script>", "x"), Join("A", "", "<![CDATA[", "x"),
                                    Join("A", "", "<style>", "x"), Join("A", "", "<textarea>", "x"), Join("A", "", "<?php", "x"), Join("A", "", "<!DOCTYPE html", "x")}
            Dim map As EditMap = EditRendering.Check(open, Token)
            Assert.IsTrue(map.EndsOpen, open)
            Dim attempt As EditAttempt = BlockInsertion.Paragraphs(open, map, -1, True, {"新"})
            Assert.IsNull(attempt.Edit, open)
            Assert.IsNotNull(attempt.Refusal, open)
            ' 前のブロックの下（生の HTML の前）には足せる
            StringAssert.StartsWith(Applied(open, BlockInsertion.Paragraphs(open, map, 0, True, {"新"})), Join("A", "", "新", "", "<"))
        Next
        For Each closed As String In {Join("A", "", "<!-- メモ -->"), Join("A", "", "<!-->"), Join("A", "", "<pre>", "x", "</PRE>"), Join("A", "", "<div>", "x"),
                                      Join("A", "", "<?php x ?>"), Join("A", "", "<?>"), Join("A", "", "<!DOCTYPE html>"), Join("A", "", "<![CDATA[ x ]]>")}
            Dim map As EditMap = EditRendering.Check(closed, Token)
            Assert.IsFalse(map.EndsOpen, closed)
            Assert.AreEqual(Join(closed, "", "新"), Applied(closed, BlockInsertion.Paragraphs(closed, map, -1, True, {"新"})))
        Next
        Dim footnote As String = Join("本文[^1]", "", "[^1]: 脚注", "", "後")
        Dim fmap As EditMap = EditRendering.Check(footnote, Token)
        Dim footnoteIndex As Integer = BlockOf(fmap, EditBlockKind.Footnote)
        Dim inside As EditBlock = fmap.Blocks.First(Function(b) b.Parent = footnoteIndex)
        Assert.AreEqual(footnoteIndex, inside.Top)
        Dim note As EditAttempt = BlockInsertion.Paragraphs(footnote, fmap, inside.Index, True, {"新"})
        Assert.IsNull(note.Edit)
        Assert.IsNotNull(note.Refusal)
    End Sub

    ''' <summary>足すものがなければ何もしない（わけもない）。</summary>
    <TestMethod>
    Public Sub IgnoresEmptyInput()
        Dim map As EditMap = EditRendering.Check("A", Token)
        Dim attempt As EditAttempt = BlockInsertion.Paragraphs("A", map, 0, True, {"", "   ", Nothing})
        Assert.IsNull(attempt.Edit)
        Assert.IsNull(attempt.Refusal)
        attempt = BlockInsertion.Markdown("A", map, 0, True, vbLf & "  " & vbLf)
        Assert.IsNull(attempt.Edit)
        Assert.IsNull(attempt.Refusal)
    End Sub

    ''' <summary>Markdown: 書いたとおりに（\ を付けない）、改行を文書の形にし、前後の空行を除いて足す。行頭の空白は残す。</summary>
    <TestMethod>
    Public Sub AddsMarkdown()
        Dim source As String = "A" & vbCrLf & vbCrLf & "B"
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim written As String = vbLf & "  " & vbLf & "| a | b |" & vbLf & "|---|--:|" & vbLf & "| 1 | 2 |" & vbLf & vbLf
        Assert.AreEqual("A" & vbCrLf & vbCrLf & "| a | b |" & vbCrLf & "|---|--:|" & vbCrLf & "| 1 | 2 |" & vbCrLf & vbCrLf & "B",
                        Applied(source, BlockInsertion.Markdown(source, map, 0, True, written)))
        Assert.AreEqual("A" & vbCrLf & vbCrLf & "    code" & vbCrLf & vbCrLf & "B",
                        Applied(source, BlockInsertion.Markdown(source, map, 1, False, "    code")))
        Assert.AreEqual("A" & vbCrLf & vbCrLf & "B" & vbCrLf & vbCrLf & "# 見出し", Applied(source, BlockInsertion.Markdown(source, map, -1, True, "# 見出し")))
    End Sub

    ''' <summary>EditSession: 当てると未保存になり、1 回で戻る。目印が古ければ何もしない。</summary>
    <TestMethod>
    Public Sub SessionInsertsAndUndoes()
        Dim source As String = Join("A", "", "B")
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Assert.IsNull(session.InsertParagraphs("stale000", 0, True, {"新"}).Edit)
        Assert.AreEqual(source, session.Text)
        Dim attempt As EditAttempt = session.InsertParagraphs(Token, 0, True, {"新1", "新2"})
        Assert.IsNotNull(attempt.Edit)
        Assert.AreEqual(Join("A", "", "新1", "", "新2", "", "B"), session.Text)
        Assert.IsTrue(session.IsDirty)
        Assert.IsNull(session.Map)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(source, session.Text)
        Assert.IsFalse(session.IsDirty)
        session.SetMap(EditRendering.Check(session.Text, Token))
        Assert.IsNotNull(session.InsertMarkdown(Token, -1, True, "- x").Edit)
        Assert.AreEqual(Join("A", "", "B", "", "- x"), session.Text)
        ' 番号が範囲の外なら何もしない
        session.SetMap(EditRendering.Check(session.Text, Token))
        Assert.IsNull(session.InsertParagraphs(Token, 99, True, {"新"}).Edit)
        Assert.IsNull(session.InsertParagraphs(Token, -2, True, {"新"}).Edit)
    End Sub

End Class
