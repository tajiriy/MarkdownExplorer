Imports MarkdownExplorer.Core
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>図のソースの読み書き（02 §7.7 の「図を編集する」、04 §7.4。M4-122）。</summary>
<TestClass>
Public Class DiagramSourceTests

    Private Const Token As String = "abcd0123"

    Private Shared Function Join(ParamArray lines As String()) As String
        Return String.Join(vbLf, lines)
    End Function

    Private Shared Function DiagramOf(map As EditMap) As Integer
        Return map.Blocks.First(Function(b) b.Kind = EditBlockKind.Diagram).Index
    End Function

    Private Shared Function ReadOf(source As String) As String
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim index As Integer = map.Blocks.First(Function(b) b.Kind = EditBlockKind.Diagram OrElse b.Kind = EditBlockKind.CodeBlock).Index
        Return DiagramSource.Read(source, map, index)
    End Function

    Private Shared Function Replaced(source As String, content As String) As String
        Dim map As EditMap = EditRendering.Check(source, Token)
        Dim edit As TextEdit = DiagramSource.Replace(source, map, DiagramOf(map), content)
        Assert.IsNotNull(edit)
        Assert.AreEqual(source.Substring(edit.Start, edit.Removed.Length), edit.Removed)
        Return source.Substring(0, edit.Start) & edit.Inserted & source.Substring(edit.Start + edit.Removed.Length)
    End Function

    ''' <summary>文書の直下・引用の中・リストの中の図の中身（行頭の印を除く。空の行は空）。中身のない図は空。</summary>
    <TestMethod>
    Public Sub ReadsContent()
        Assert.AreEqual(Join("graph TD", "", "  A-->B"), ReadOf(Join("```mermaid", "graph TD", "", "  A-->B", "```")))
        Assert.AreEqual(Join("graph TD", "", "  A"), ReadOf(Join("> ```mermaid", "> graph TD", ">", ">   A", "> ```")))
        Assert.AreEqual(Join("a", "", "b"), ReadOf(Join("> ```mermaid", "> a", "> ", "> b", "> ```")))
        Assert.AreEqual(Join("a", ""), ReadOf(Join("```mermaid", "a", "", "```")))
        Assert.AreEqual(Join("graph TD", "", "A"), ReadOf(Join("- x", "", "  ```mermaid", "  graph TD", "", "  A", "  ```")))
        Assert.AreEqual("", ReadOf(Join("```mermaid", "```")))
        Assert.AreEqual("a", ReadOf("~~~~mermaid" & vbCrLf & "a" & vbCrLf & "~~~~"))
    End Sub

    ''' <summary>閉じていない図・行頭の印がそろわない図・図でないブロックは返さない。</summary>
    <TestMethod>
    Public Sub RefusesIrregularDiagrams()
        Assert.IsNull(ReadOf(Join("```mermaid", "graph TD")))
        Assert.IsNull(ReadOf(Join("  ```mermaid", "   graph", " A", "  ```")))
        Assert.IsNull(ReadOf(Join(">> ```mermaid", ">> a", "> > b", ">> ```")))
        Assert.IsNull(ReadOf(Join("```js", "x", "```")))
        Dim open As String = Join("```mermaid", "graph TD")
        Dim map As EditMap = EditRendering.Check(open, Token)
        Assert.IsNull(DiagramSource.Replace(open, map, DiagramOf(map), "graph LR"))
    End Sub

    ''' <summary>確定: 中身の行に行頭の印を付け（空の行は印の後ろの空白を除く）、改行は文書の形にする。後ろの改行は除く。</summary>
    <TestMethod>
    Public Sub ReplacesContent()
        Assert.AreEqual(Join("```mermaid", "graph LR", "A-->B", "```"), Replaced(Join("```mermaid", "graph TD", "```"), "graph LR" & vbLf & "A-->B" & vbLf))
        Assert.AreEqual(Join("> ```mermaid", "> b", ">", "> c", "> ```"), Replaced(Join("> ```mermaid", "> a", "> ```"), Join("b", "", "c")))
        Assert.AreEqual(Join("- x", "", "  ```mermaid", "  b", "", "  c", "  ```"), Replaced(Join("- x", "", "  ```mermaid", "  a", "  ```"), Join("b", "", "c")))
        Assert.AreEqual("```mermaid" & vbCrLf & "b" & vbCrLf & "c" & vbCrLf & "```",
                        Replaced("```mermaid" & vbCrLf & "a" & vbCrLf & "```", "b" & vbCrLf & "c" & vbCrLf))
        ' 中身のない図は、閉じの行の行頭の印
        Assert.AreEqual(Join("> ```mermaid", "> a", "> ```"), Replaced(Join("> ```mermaid", "> ```"), "a"))
        Assert.AreEqual(Join("A", "", "```mermaid", "a", "```", "", "B"), Replaced(Join("A", "", "```mermaid", "```", "", "B"), "a"))
        ' 閉じのフェンスの字下げは中身の印に入れない（開きのフェンスの列まで。読み直しても同じ中身）
        Dim indentedClose As String = Replaced(Join("```mermaid", "   ```"), "a")
        Assert.AreEqual(Join("```mermaid", "a", "   ```"), indentedClose)
        Assert.AreEqual("a", ReadOf(indentedClose))
        Assert.AreEqual(Join("> ```mermaid", "> a", ">   ```"), Replaced(Join("> ```mermaid", ">   ```"), "a"))
        Assert.AreEqual(Join("- ```mermaid", "  a", "  ```"), Replaced(Join("- ```mermaid", "  ```"), "a"))
        ' 開きのフェンスの字下げは中身の印に入る
        Assert.AreEqual(Join("a", "  b"), ReadOf(Join("  ```mermaid", "  a", "    b", "  ```")))
        Assert.AreEqual(Join("  ```mermaid", "  b", "  ```"), Replaced(Join("  ```mermaid", "  a", "  ```"), "b"))
        Dim indentedOpen As String = Replaced(Join("  ```mermaid", "```"), "a")
        Assert.AreEqual(Join("  ```mermaid", "  a", "```"), indentedOpen)
        Assert.AreEqual("a", ReadOf(indentedOpen))
    End Sub

    ''' <summary>中身に閉じの行になる行があれば、開きと閉じのフェンスを、その並びより 1 つ長くする（~~~ のフェンスは ~ の並びだけ）。</summary>
    <TestMethod>
    Public Sub LengthensFences()
        Assert.AreEqual(Join("````mermaid", "a", "```", "b", "````"), Replaced(Join("```mermaid", "x", "```"), Join("a", "```", "b")))
        Assert.AreEqual(Join("`````mermaid", "   ````  ", "`````"), Replaced(Join("```mermaid", "x", "```"), "   ````  "))
        Assert.AreEqual(Join("> ````mermaid", "> ```", "> ````"), Replaced(Join("> ```mermaid", "> x", "> ```"), "```"))
        Assert.AreEqual(Join("~~~~mermaid", "```", "~~~", "~~~~"), Replaced(Join("~~~mermaid", "x", "~~~"), Join("```", "~~~")))
        ' 閉じの行にならない並び（行頭の空白 4 つ・後ろに文字・短い）はそのまま
        Assert.AreEqual(Join("```mermaid", "    ```", "a ```", "``", "```"), Replaced(Join("```mermaid", "x", "```"), Join("    ```", "a ```", "``")))
        ' 変換し直すと、図は 1 つで中身はそのまま
        Dim result As String = Replaced(Join("```mermaid", "x", "```"), Join("a", "```", "b"))
        Assert.AreEqual(Join("a", "```", "b"), ReadOf(result))
        ' CRLF の文書（閉じの行が最後で改行なし）
        Assert.AreEqual("````mermaid" & vbCrLf & "a" & vbCrLf & "```" & vbCrLf & "````",
                        Replaced("```mermaid" & vbCrLf & "x" & vbCrLf & "```", Join("a", "```")))
        ' 閉じのフェンスが開きより長い図: 開きの長さ以上の並びで伸ばし、閉じは短くしない
        Assert.AreEqual(Join("`````mermaid", "````", "`````"), Replaced(Join("```mermaid", "x", "`````"), "````"))
        Assert.AreEqual(Join("``````mermaid", "`````", "``````"), Replaced(Join("```mermaid", "x", "`````"), "`````"))
        ' リストの中（開きの行の項目の印を保つ）
        Assert.AreEqual(Join("- ````mermaid", "  ```", "  ````"), Replaced(Join("- ```mermaid", "  x", "  ```"), "```"))
    End Sub

    ''' <summary>変わらなければ何もしない（改行の形の違いも同じ）。空なら図を削除する。</summary>
    <TestMethod>
    Public Sub IgnoresUnchangedAndDeletesEmpty()
        Dim source As String = Join("A", "", "```mermaid", "a", "b", "```", "", "B")
        Dim map As EditMap = EditRendering.Check(source, Token)
        Assert.IsNull(DiagramSource.Replace(source, map, DiagramOf(map), Join("a", "b")))
        Assert.IsNull(DiagramSource.Replace(source, map, DiagramOf(map), "a" & vbCrLf & "b" & vbCrLf))
        Assert.AreEqual(Join("A", "", "B"), Replaced(source, "  " & vbLf))
        ' 後ろの空の行の違いだけなら変えない
        Dim trailing As String = Join("```mermaid", "a", "", "```")
        Dim trailingMap As EditMap = EditRendering.Check(trailing, Token)
        Assert.IsNull(DiagramSource.Replace(trailing, trailingMap, DiagramOf(trailingMap), "a"))
        Assert.AreEqual(Join("```mermaid", "b", "```"), Replaced(trailing, "b"))
        ' 入れ物の中・文書の最後の図を空にすると、図だけを消す
        Assert.AreEqual(Join("> A", ""), Replaced(Join("> A", ">", "> ```mermaid", "> a", "> ```", ""), ""))
        Assert.IsFalse(Replaced(Join("- x", "", "  ```mermaid", "  a", "  ```"), "").Contains("mermaid"))
        Assert.AreEqual("A", Replaced(Join("A", "", "```mermaid", "a", "```"), ""))
    End Sub

    ''' <summary>図のフェンスの情報は図にだけ持つ（コードブロックは持たない）。</summary>
    <TestMethod>
    Public Sub KeepsFenceOnlyForDiagrams()
        Dim source As String = Join("```js", "x", "```", "", "~~~~mermaid", "a", "~~~~")
        Dim map As EditMap = EditRendering.Check(source, Token)
        Assert.IsNull(map.Blocks.First(Function(b) b.Kind = EditBlockKind.CodeBlock).Fence)
        Dim fence As EditFence = map.Blocks(DiagramOf(map)).Fence
        Assert.AreEqual("~"c, fence.FenceChar)
        Assert.AreEqual(4, fence.FenceLength)
        CollectionAssert.AreEqual({0}, fence.ContentStarts.ToArray())
    End Sub

    ''' <summary>EditSession: 中身を返し、確定すると 1 回で戻る。目印が古ければ何もしない。</summary>
    <TestMethod>
    Public Sub SessionReadsAndReplaces()
        Dim source As String = Join("```mermaid", "graph TD", "```")
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Dim diagram As Integer = DiagramOf(session.Map)
        Assert.AreEqual("graph TD", session.DiagramSource(Token, diagram))
        Assert.IsNull(session.DiagramSource("stale000", diagram))
        Assert.IsFalse(session.ReplaceDiagramSource("stale000", diagram, "graph LR"))
        Assert.IsFalse(session.ReplaceDiagramSource(Token, diagram, "graph TD"))
        Assert.IsTrue(session.ReplaceDiagramSource(Token, diagram, "graph LR"))
        Assert.AreEqual(Join("```mermaid", "graph LR", "```"), session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(source, session.Text)
    End Sub

    ''' <summary>EditSession: ランに打った後（確かめの前）でも、今のソースの図を読み書きする（行の番号と列で持つので、ずれない）。</summary>
    <TestMethod>
    Public Sub SessionUsesCurrentSource()
        Dim source As String = Join("前の段落", "", "```mermaid", "graph TD", "```", "")
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Dim run As EditRun = session.Map.Runs.First(Function(r) r.Text = "前の段落")
        Assert.AreEqual(RunEditOutcome.Applied, session.ApplyRunText(Token, run.Index, "前の段落を直した", 1).Outcome)
        Dim diagram As Integer = DiagramOf(session.Map)
        Assert.AreEqual("graph TD", session.DiagramSource(Token, diagram))
        Assert.IsTrue(session.ReplaceDiagramSource(Token, diagram, "graph LR"))
        Assert.AreEqual(Join("前の段落を直した", "", "```mermaid", "graph LR", "```", ""), session.Text)
    End Sub

End Class
