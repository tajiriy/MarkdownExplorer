Imports AngleSharp.Dom
Imports AngleSharp.Html.Parser
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>段落の中の行の情報と目印（02 §7.7 の「段落の中の行」、04 §7.4。M4-120）。</summary>
<TestClass>
Public Class EditParagraphTests

    Private Const Token As String = "abcd0123"
    Private Const DocumentPath As String = "C:\docs\spec.md"

    Private Shared Function Join(ParamArray lines As String()) As String
        Return String.Join(vbLf, lines)
    End Function

    ''' <summary>source の n 番目（0 から）の段落。</summary>
    Private Shared Function ParagraphOf(source As String, Optional n As Integer = 0) As EditBlock
        Dim map As EditMap = EditRendering.Check(source, Token)
        Return map.Blocks.Where(Function(b) b.Kind = EditBlockKind.Paragraph).ToList()(n)
    End Function

    Private Shared Sub AssertLines(block As EditBlock, firstLine As Integer, starts As Integer(), joints As LineJoint())
        Assert.IsNotNull(block.Paragraph)
        Assert.AreEqual(firstLine, block.Paragraph.FirstLine)
        CollectionAssert.AreEqual(starts, block.Paragraph.ContentStarts.ToArray())
        CollectionAssert.AreEqual(joints, block.Paragraph.Joints.ToArray())
        Assert.AreEqual(starts.Length, block.Paragraph.LineCount)
        Assert.AreEqual(block.EndLine, firstLine + starts.Length - 1)
    End Sub

    ''' <summary>文書の直下: 行の番号、中身の始めの列（行頭の空白の後ろ）、行末の 2 つの空白と \ の改行も段落の直下の改行。</summary>
    <TestMethod>
    Public Sub ReadsTopLevelLines()
        AssertLines(ParagraphOf(Join("前", "", "a", "   b  ", "c\", "d"), 1), 2, {0, 3, 0, 0}, {LineJoint.Break, LineJoint.Break, LineJoint.Break})
        AssertLines(ParagraphOf("1 行"), 0, {0}, {})
        ' 段落の始めのリンクの参照の定義は、段落の行に入れない
        AssertLines(ParagraphOf(Join("[a]: /u", "text", "more")), 1, {0, 0}, {LineJoint.Break})
    End Sub

    ''' <summary>引用（後ろの行の &gt; と、&gt; のない続きの行）・リストの項目（1 行目は印の後ろ）・チェックボックス（その後ろの空白の後ろ）。</summary>
    <TestMethod>
    Public Sub ReadsLinesInContainers()
        AssertLines(ParagraphOf(Join("> x", ">   y", "lazy")), 0, {2, 4, 0}, {LineJoint.Break, LineJoint.Break})
        AssertLines(ParagraphOf(Join("- a", "  b")), 0, {2, 2}, {LineJoint.Break})
        AssertLines(ParagraphOf(Join("10. a", "    b")), 0, {4, 4}, {LineJoint.Break})
        AssertLines(ParagraphOf(Join("- [ ] t1", "  t2")), 0, {6, 2}, {LineJoint.Break})
        AssertLines(ParagraphOf(Join("> - [x]   t1", ">   t2")), 0, {10, 4}, {LineJoint.Break})
        AssertLines(ParagraphOf(Join("> [!NOTE]", "> x", "> y")), 1, {2, 2}, {LineJoint.Break})
        ' 脚注（名札の後ろ）
        AssertLines(ParagraphOf(Join("本文[^1]", "", "[^1]: f1", "    f2"), 1), 2, {6, 4}, {LineJoint.Break})
        ' 行頭のタブも空白として読み飛ばす
        AssertLines(ParagraphOf("a" & vbLf & vbTab & "b"), 0, {0, 1}, {LineJoint.Break})
        AssertLines(ParagraphOf("- a" & vbLf & vbTab & "b"), 0, {2, 1}, {LineJoint.Break})
        AssertLines(ParagraphOf("- [ ]" & vbTab & "t" & vbLf & "  u"), 0, {6, 2}, {LineJoint.Break})
    End Sub

    ''' <summary>強調・リンクの中の改行は入れ子の境目、行をまたぐコード・生の HTML・リンクの書き方は改行の要素がない境目。</summary>
    <TestMethod>
    Public Sub ReadsJoinedLines()
        AssertLines(ParagraphOf(Join("*em", "cont* z")), 0, {0, 0}, {LineJoint.Nested})
        AssertLines(ParagraphOf(Join("[a", "b](x.md) c")), 0, {0, 0}, {LineJoint.Nested})
        AssertLines(ParagraphOf(Join("a `code", "more` b", "c")), 0, {0, 0, 0}, {LineJoint.Joined, LineJoint.Break})
        AssertLines(ParagraphOf(Join("a <span", "class=""x"">b</span>", "c")), 0, {0, 0, 0}, {LineJoint.Joined, LineJoint.Break})
        AssertLines(ParagraphOf(Join("[a](", "x.md) b")), 0, {0, 0}, {LineJoint.Joined})
    End Sub

    ''' <summary>段落でないブロック・表のセルの中は、行の情報を持たない。</summary>
    <TestMethod>
    Public Sub OnlyParagraphsHaveLines()
        Dim map As EditMap = EditRendering.Check(Join("# 見出し", "", "| a |", "|---|", "| b |", "", "- x"), Token)
        For Each block As EditBlock In map.Blocks
            Assert.AreEqual(block.Kind = EditBlockKind.Paragraph, block.Paragraph IsNot Nothing, block.Kind.ToString())
        Next
    End Sub

    ''' <summary>
    ''' 描くときは、各行の中身の始めと段落の中身の終わりに目印を書く（入れ子の中の改行の後ろでは入れ子の中。改行の要素のない行には書かない。
    ''' チェックボックスの後ろ）。
    ''' </summary>
    <TestMethod>
    Public Sub MarksLineStarts()
        Dim view As EditView = EditRendering.Render(Join("a  ", "*b", "c* `d", "e`", "", "- [ ] t", "  u"), DocumentPath, allowExternalImages:=False)
        Dim t As String = view.Map.Token
        Dim paragraphs As List(Of EditBlock) = view.Map.Blocks.Where(Function(b) b.Kind = EditBlockKind.Paragraph).ToList()
        Dim p As String = t & ":" & paragraphs(0).Index & ":"
        Dim q As String = t & ":" & paragraphs(1).Index & ":"
        Dim body As IElement = New HtmlParser().ParseDocument("<body>" & view.Html & "</body>").Body
        Dim marks As List(Of IElement) = body.QuerySelectorAll("span." & EditRendering.BreakClass).ToList()
        CollectionAssert.AreEqual({p & "0", p & "1", p & "2", p & "4", q & "0", q & "1", q & "2"},
                                  marks.Select(Function(m) m.GetAttribute(MarkdownConverter.BreakAttribute)).ToArray())
        For Each mark As IElement In marks
            Assert.AreEqual("", mark.InnerHtml)
        Next
        Assert.AreEqual("P", marks(0).ParentElement.TagName)
        Assert.IsNull(marks(0).PreviousSibling)
        Assert.AreEqual("BR", marks(1).PreviousElementSibling.TagName)
        Assert.AreEqual("EM", marks(2).ParentElement.TagName)
        Assert.AreEqual("P", marks(3).ParentElement.TagName)
        Assert.IsNull(marks(3).NextSibling)
        Assert.AreEqual("INPUT", marks(4).PreviousElementSibling.TagName)
        Assert.AreEqual("LI", marks(6).ParentElement.TagName)
    End Sub

    ''' <summary>画像の alt の中の改行の後ろには目印を置かない（入れ子の境目）。</summary>
    <TestMethod>
    Public Sub SkipsMarksInImageAlt()
        Dim view As EditView = EditRendering.Render(Join("x ![a", "b](i.png) c", "d"), DocumentPath, allowExternalImages:=False)
        Dim paragraph As EditBlock = view.Map.Blocks.First(Function(b) b.Kind = EditBlockKind.Paragraph)
        CollectionAssert.AreEqual({LineJoint.Nested, LineJoint.Break}, paragraph.Paragraph.Joints.ToArray())
        Dim body As IElement = New HtmlParser().ParseDocument("<body>" & view.Html & "</body>").Body
        Dim p As String = view.Map.Token & ":" & paragraph.Index & ":"
        CollectionAssert.AreEqual({p & "0", p & "2", p & "3"}, body.QuerySelectorAll("span." & EditRendering.BreakClass).Select(Function(m) m.GetAttribute(MarkdownConverter.BreakAttribute)).ToArray())
        StringAssert.Contains(view.Html, "alt=""a" & vbLf & "b""")
    End Sub

    ''' <summary>脚注の最後の段落の終わりの目印は、戻るリンクの前。</summary>
    <TestMethod>
    Public Sub MarksEndBeforeFootnoteBackLink()
        Dim view As EditView = EditRendering.Render(Join("本文[^1]", "", "[^1]: f1"), DocumentPath, allowExternalImages:=False)
        Dim body As IElement = New HtmlParser().ParseDocument("<body>" & view.Html & "</body>").Body
        Dim marks As List(Of IElement) = body.QuerySelectorAll("span." & EditRendering.BreakClass).ToList()
        Dim last As IElement = marks.Last()
        StringAssert.EndsWith(last.GetAttribute(MarkdownConverter.BreakAttribute), ":1")
        Assert.AreEqual("A", last.NextElementSibling.TagName)
    End Sub

    ''' <summary>生の HTML に書いた偽の目印は、目印が違う（サニタイズは目印の属性を残す）。</summary>
    <TestMethod>
    Public Sub KeepsBreakAttributeThroughSanitizer()
        Dim view As EditView = EditRendering.Render("a <span class=""edit-break"" data-break=""00000000:0:0""></span>", DocumentPath, allowExternalImages:=False)
        ' 生の HTML に書いた偽の目印は、この変換の token と違うので、サニタイズの DOM の上で落ちる（M4-287）
        Assert.IsFalse(view.Html.Contains("00000000"), view.Html)
        StringAssert.Contains(view.Html, "data-break=""" & view.Map.Token & ":0:0""")
    End Sub

    ''' <summary>目印を入れても、ランの文字・行の始めと終わり・表と見出しの扱いは、描かない確かめと同じ。</summary>
    <TestMethod>
    Public Sub MarksDoNotChangeRuns()
        Dim source As String = Join("a  ", "*b", "c* `d", "e`", "", "- [ ] t", "  u", "", "> x\", "> # y", "", "| h |", "|---|", "| z |")
        Dim view As EditView = EditRendering.Render(source, DocumentPath, allowExternalImages:=False)
        Dim check As EditMap = EditRendering.Check(source, view.Map.Token)
        Assert.AreEqual(check.Runs.Count, view.Map.Runs.Count)
        For i As Integer = 0 To check.Runs.Count - 1
            Dim a As EditRun = check.Runs(i)
            Dim b As EditRun = view.Map.Runs(i)
            Assert.AreEqual(a.Text, b.Text)
            Assert.AreEqual(a.Start, b.Start)
            Assert.AreEqual(a.AtLineStart, b.AtLineStart)
            Assert.AreEqual(a.AtLineEnd, b.AtLineEnd)
            Assert.AreEqual(a.InTable, b.InTable)
            Assert.AreEqual(a.InHeading, b.InHeading)
        Next
        ' HTML でも、ランの span は目印を包まず、目印は空
        Dim body As IElement = New HtmlParser().ParseDocument("<body>" & view.Html & "</body>").Body
        Assert.AreEqual(view.Map.Runs.Count, body.QuerySelectorAll("[" & MarkdownConverter.RunAttribute & "^=""" & view.Map.Token & ":""]").Length)
        Assert.AreEqual(0, body.QuerySelectorAll("span." & EditRendering.RunClass & " span." & EditRendering.BreakClass).Length)
        Assert.AreEqual(0, body.QuerySelectorAll("span." & EditRendering.BreakClass & " *").Length)
        Assert.IsTrue(body.QuerySelectorAll("span." & EditRendering.BreakClass).Length > 0)
    End Sub

End Class
