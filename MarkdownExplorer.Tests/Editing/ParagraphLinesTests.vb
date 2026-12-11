Imports MarkdownExplorer.Core
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>段落の中の行を消す・足す（02 §7.7 の「行を削除する（段落の中）」「段落・行・項目を足す」、04 §7.4。M4-121）。</summary>
<TestClass>
Public Class ParagraphLinesTests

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

    Private Shared Function FirstParagraph(map As EditMap) As Integer
        Return map.Blocks.First(Function(b) b.Kind = EditBlockKind.Paragraph).Index
    End Function

    Private Shared Function DeleteAttempt(source As String, line As Integer) As EditAttempt
        Dim map As EditMap = EditRendering.Check(source, Token)
        Return ParagraphLines.Delete(source, map, FirstParagraph(map), line)
    End Function

    Private Shared Function DeleteLine(source As String, line As Integer) As String
        Return Applied(source, DeleteAttempt(source, line))
    End Function

    Private Shared Function InsertAttempt(source As String, line As Integer, below As Boolean, ParamArray texts As String()) As EditAttempt
        Dim map As EditMap = EditRendering.Check(source, Token)
        Return ParagraphLines.Insert(source, map, FirstParagraph(map), line, below, texts)
    End Function

    Private Shared Function InsertLines(source As String, line As Integer, below As Boolean, ParamArray texts As String()) As String
        Return Applied(source, InsertAttempt(source, line, below, texts))
    End Function

    ''' <summary>1 行目（2 行目が上がる）・中・最後（前の行の終わりの改行の印も消す）を消す。</summary>
    <TestMethod>
    Public Sub DeletesLines()
        Dim source As String = Join("a", "b", "c")
        Assert.AreEqual(Join("b", "c"), DeleteLine(source, 0))
        Assert.AreEqual(Join("a", "c"), DeleteLine(source, 1))
        Assert.AreEqual(Join("a", "b"), DeleteLine(source, 2))
        Assert.AreEqual(Join("a  ", "b"), DeleteLine(Join("a  ", "b  ", "c"), 2))
        Assert.AreEqual("a", DeleteLine(Join("a\", "b"), 1))
        Assert.AreEqual(Join("a  ", "c"), DeleteLine(Join("a  ", "b  ", "c"), 1))
        Assert.AreEqual(Join("a\", "c"), DeleteLine(Join("a\", "b\", "c"), 1))
        ' 引用・リストの項目・チェックボックスの項目（行頭の印は 1 行目に残る）
        Assert.AreEqual(Join("> a", "> c"), DeleteLine(Join("> a", "> b", "> c"), 1))
        Assert.AreEqual(Join("> b", "> c"), DeleteLine(Join("> a", "> b", "> c"), 0))
        Assert.AreEqual("- b", DeleteLine(Join("- a", "  b"), 0))
        Assert.AreEqual(Join("- [ ] b", "  c"), DeleteLine(Join("- [ ] a", "  b", "  c"), 0))
        ' CRLF
        Assert.AreEqual("a" & vbCrLf & "c", DeleteLine("a" & vbCrLf & "b" & vbCrLf & "c", 1))
    End Sub

    ''' <summary>1 行の段落・つながった境目に接する行は消さない。範囲の外の行・段落でないブロックは見つからない。</summary>
    <TestMethod>
    Public Sub RefusesDeletingJoinedLines()
        Assert.IsNotNull(DeleteAttempt("a", 0).Refusal)
        Dim joined As String = Join("*a", "b*", "c")
        Assert.IsNotNull(DeleteAttempt(joined, 0).Refusal)
        Assert.IsNotNull(DeleteAttempt(joined, 1).Refusal)
        Assert.AreEqual(Join("*a", "b*"), DeleteLine(joined, 2))
        Assert.IsNotNull(DeleteAttempt(Join("a `x", "y` b", "c"), 1).Refusal)
        Assert.IsNotNull(DeleteAttempt(joined, 3).Refusal)
        Dim heading As String = Join("# 見出し", "", "a", "b")
        Dim map As EditMap = EditRendering.Check(heading, Token)
        Assert.IsNotNull(ParagraphLines.Delete(heading, map, 0, 0).Refusal)
    End Sub

    ''' <summary>上・下・1 行目の上（元の 1 行目は 2 行目へ）・最後の行の下。続けて足した行。続きの行の印は 2 行目に合わせる。</summary>
    <TestMethod>
    Public Sub InsertsLines()
        Dim source As String = Join("a", "b")
        Assert.AreEqual(Join("a", "新", "b"), InsertLines(source, 0, True, "新"))
        Assert.AreEqual(Join("a", "新", "b"), InsertLines(source, 1, False, "新"))
        Assert.AreEqual(Join("新", "a", "b"), InsertLines(source, 0, False, "新"))
        Assert.AreEqual(Join("a", "b", "新"), InsertLines(source, 1, True, "新"))
        Assert.AreEqual(Join("a", "新1", "新2", "b"), InsertLines(source, 0, True, "新1", "", "新2"))
        Assert.AreEqual(Join("新1", "新2", "a", "b"), InsertLines(source, 0, False, "新1", "新2"))
        Assert.AreEqual(Join("> a", ">   新", ">   b"), InsertLines(Join("> a", ">   b"), 0, True, "新"))
        Assert.AreEqual("a" & vbCrLf & "新" & vbCrLf & "b", InsertLines("a" & vbCrLf & "b", 0, True, "新"))
        ' 打った文字の行の始めの記号に \
        Assert.AreEqual(Join("a", "\# 新", "b"), InsertLines(source, 0, True, "# 新"))
        ' 足すものがなければ何もしない
        Dim none As EditAttempt = InsertAttempt(source, 0, True, "", "  ")
        Assert.IsNull(none.Edit)
        Assert.IsNull(none.Refusal)
    End Sub

    ''' <summary>1 行の段落: 続きの行の印は、1 行目の行頭の印のリストの印・チェックボックス・脚注の名札を空白にしたもの。チェックボックスは 1 行目に残る。</summary>
    <TestMethod>
    Public Sub InsertsIntoOneLineParagraphs()
        Assert.AreEqual(Join("a", "新", ""), InsertLines(Join("a", ""), 0, True, "新"))
        Assert.AreEqual(Join("> a", "> 新", ""), InsertLines(Join("> a", ""), 0, True, "新"))
        Assert.AreEqual(Join("- a", "  新", ""), InsertLines(Join("- a", ""), 0, True, "新"))
        Assert.AreEqual(Join("- [ ] a", "      新", ""), InsertLines(Join("- [ ] a", ""), 0, True, "新"))
        Assert.AreEqual(Join("- [ ] 新", "      a", ""), InsertLines(Join("- [ ] a", ""), 0, False, "新"))
        Assert.AreEqual(Join("- [ ] 新", "  a", "  b"), InsertLines(Join("- [ ] a", "  b"), 0, False, "新"))
        Assert.AreEqual(Join("> - a", ">   新", ""), InsertLines(Join("> - a", ""), 0, True, "新"))
    End Sub

    ''' <summary>足した行と隣の行の間の改行の印を、隣の改行の印にそろえる（2 つの空白・\・なし・そろわない）。</summary>
    <TestMethod>
    Public Sub MatchesBreakMarks()
        Dim spaces As String = Join("a  ", "b  ", "c")
        Assert.AreEqual(Join("a  ", "新  ", "b  ", "c"), InsertLines(spaces, 0, True, "新"))
        Assert.AreEqual(Join("a  ", "新  ", "b  ", "c"), InsertLines(spaces, 1, False, "新"))
        Assert.AreEqual(Join("新  ", "a  ", "b  ", "c"), InsertLines(spaces, 0, False, "新"))
        Assert.AreEqual(Join("新\", "a\", "b"), InsertLines(Join("a\", "b"), 0, False, "新"))
        Assert.AreEqual(Join("a  ", "b  ", "c  ", "新"), InsertLines(spaces, 2, True, "新"))
        Dim backslash As String = Join("a\", "b")
        Assert.AreEqual(Join("a\", "新\", "b"), InsertLines(backslash, 0, True, "新"))
        Assert.AreEqual(Join("a\", "b\", "新"), InsertLines(backslash, 1, True, "新"))
        ' そろわない・印なし
        Assert.AreEqual(Join("a  ", "b", "c", "新"), InsertLines(Join("a  ", "b", "c"), 2, True, "新"))
        Assert.AreEqual(Join("a", "b", "新"), InsertLines(Join("a", "b"), 1, True, "新"))
        ' 最後の行の終わりの \（段落の終わりで文字）は、\ を付けて文字のまま残す。終わりの空白は除く
        Assert.AreEqual(Join("a", "b\\", "新"), InsertLines(Join("a", "b\"), 1, True, "新"))
        Assert.AreEqual(Join("a", "b", "新"), InsertLines(Join("a", "b "), 1, True, "新"))
    End Sub

    ''' <summary>つながった境目には足さない（段落の最初・最後には足せる）。</summary>
    <TestMethod>
    Public Sub RefusesInsertingIntoJoinedLines()
        Dim joined As String = Join("*a", "b*")
        Assert.IsNotNull(InsertAttempt(joined, 0, True, "新").Refusal)
        Assert.IsNotNull(InsertAttempt(joined, 1, False, "新").Refusal)
        Assert.AreEqual(Join("*a", "b*", "新"), InsertLines(joined, 1, True, "新"))
        Assert.AreEqual(Join("新", "*a", "b*"), InsertLines(joined, 0, False, "新"))
        ' 範囲の外の行・段落でないブロック
        Assert.IsNotNull(InsertAttempt(joined, 2, True, "新").Refusal)
        Dim heading As String = Join("# 見出し", "", "a")
        Dim map As EditMap = EditRendering.Check(heading, Token)
        Assert.IsNotNull(ParagraphLines.Insert(heading, map, 0, 0, True, {"新"}).Refusal)
    End Sub

    ''' <summary>
    ''' 上げた・送った行の始めの文字で形が変わるなら \ を付ける（2. が 1 行目に上がる・=== が 2 行目に送られる）。それでも 1 つの段落にならなければ断る。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsParagraphShape()
        Assert.AreEqual("2\. b", DeleteLine(Join("a", "2. b"), 0))
        Assert.AreEqual(Join("新", "\===", "b"), InsertLines(Join("===", "b"), 0, False, "新"))
        Assert.AreEqual(Join("新", "\--", ""), InsertLines(Join("--", ""), 0, False, "新"))
        ' 2 行目が 1 行目に上がるとチェックボックスになる [ ] に \
        Assert.AreEqual("- \[ ] b", DeleteLine(Join("- a", "  [ ] b"), 0))
        ' 消すとリンクの参照の定義になる（[x] はチェックボックスの印として \ が付くので、別の名前で）
        Assert.AreEqual("\[x]: /u", DeleteLine(Join("a", "[x]: /u"), 0))
        Dim definition As EditAttempt = DeleteAttempt(Join("a", "[y]: /u"), 0)
        Assert.IsNull(definition.Edit)
        Assert.IsNotNull(definition.Refusal)
        ' 足すと表になる
        Dim table As EditAttempt = InsertAttempt("a | b", 0, True, "--|--")
        Assert.IsNull(table.Edit)
        Assert.IsNotNull(table.Refusal)
        ' 変換し直すと、1 つの段落のまま
        For Each result As String In {DeleteLine(Join("a", "2. b"), 0), InsertLines(Join("===", "b"), 0, False, "新")}
            Dim map As EditMap = EditRendering.Check(result, Token)
            Assert.AreEqual(1, map.Blocks.Count, result)
            Assert.AreEqual(EditBlockKind.Paragraph, map.Blocks(0).Kind, result)
        Next
    End Sub

    ''' <summary>EditSession: ランに打った直後（確かめの前）でも、今のソースの位置で消す・足す。元に戻す 1 回で戻る。</summary>
    <TestMethod>
    Public Sub SessionUsesCurrentSource()
        Dim source As String = Join("a", "b", "c")
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Dim paragraph As Integer = FirstParagraph(session.Map)
        Dim run As Integer = session.Map.Runs.First(Function(r) r.Text.StartsWith("a", StringComparison.Ordinal)).Index
        Assert.AreEqual(RunEditOutcome.Applied, session.ApplyRunText(Token, run, "aaaa", 1).Outcome)
        Assert.AreEqual(Join("aaaa", "b", "c"), session.Text)
        Assert.IsNotNull(session.DeleteParagraphLine(Token, paragraph, 1).Edit)
        Assert.AreEqual(Join("aaaa", "c"), session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(Join("aaaa", "b", "c"), session.Text)

        Dim second As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        second.SetMap(EditRendering.Check(source, Token))
        Assert.AreEqual(RunEditOutcome.Applied, second.ApplyRunText(Token, run, "aaaa", 1).Outcome)
        Assert.IsNotNull(second.InsertParagraphLines(Token, paragraph, 0, True, {"新"}).Edit)
        Assert.AreEqual(Join("aaaa", "新", "b", "c"), second.Text)
        ' 目印が古ければ何もしない
        second.SetMap(EditRendering.Check(second.Text, Token))
        Assert.IsNull(second.DeleteParagraphLine("stale000", paragraph, 0).Edit)
        Assert.IsNull(second.InsertParagraphLines(Token, paragraph, 0, True, Nothing).Edit)
        Assert.IsNull(second.InsertParagraphLines(Token, paragraph, 0, True, {""}).Edit)
    End Sub

End Class
