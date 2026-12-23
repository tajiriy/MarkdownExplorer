Imports AngleSharp.Dom
Imports AngleSharp.Html.Parser
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 文書の生の HTML から、アプリが意味を持たせている class と、アプリが付ける data-line・簡易編集の目印を、サニタイズが解析した DOM の上で除く
''' （M4-287。S-14）。
''' </summary>
<TestClass>
Public Class ReservedClassesTests

    Private Const Document As String = "C:\docs\a.md"

    Private Shared Function Safe(source As String) As String
        Return MarkdownConverter.ToSafeHtml(source, Document, False)
    End Function

    ''' <summary>
    ''' HTML の解析（コメント・中身を文字として読む要素・まとまりをまたぐ引用符）を使った抜け道。どれも、class の warmup と、差し込んだ data-line="5" が残らない。
    ''' </summary>
    <TestMethod>
    Public Sub ParserTricksCannotSmuggleReservedClassesOrLines()
        Dim inputs As String() = {
            "<!--><div class=""warmup"" data-line=""5"">x</div> -->",
            "<!-- <a title="" --><div class=""warmup"" data-line=""5"">x</div><!-- ""> -->",
            "<div title=""" & vbLf & vbLf & "<div x="" class=""warmup"" data-line=""5"" y="""">x</div>",
            "<textarea><a title=""</textarea><div class=""warmup"" data-line=""5"">x</div>"}
        Dim failures As New List(Of String)()
        For Each input As String In inputs
            Dim html As String = Safe(input)
            If html.Contains("warmup") OrElse html.Contains("data-line=""5""") Then failures.Add(input & " → " & html)
        Next
        Assert.AreEqual(0, failures.Count, String.Join(vbLf, failures))
    End Sub

    ''' <summary>引用符・実体参照・大文字・空白の区切りを使った書き方も、サニタイズの後の HTML に予約の class と差し込んだ data-line が残らない。</summary>
    <TestMethod>
    Public Sub CannotSmuggleReservedClassesOrAttributes()
        Dim inputs As String() = {
            "<div class='x""data-line=5 warmup'>t</div>",
            "<div class=x""data-line=5 warmup>t</div>",
            "<div class=""&#119;armup"">t</div>",
            "<div class=""&#x77;armup"">t</div>",
            "<div class=""edit-&#115;ource-hidden"">t</div>",
            "<div class=""a&amp;b warmup"">t</div>",
            "<div class=warmup>t</div>",
            "<div CLASS='warmup x'>t</div>",
            "<div class=""x" & vbTab & "warmup" & vbLf & "y"">t</div>",
            "<div class=""x" & vbCr & "math-pending" & ChrW(12) & "y"">t</div>",
            "<div DATA-LINE=""7"">t</div>"}
        For Each input As String In inputs
            Dim html As String = Safe(input)
            Assert.IsFalse(html.Contains("warmup"), input & " → " & html)
            Assert.IsFalse(html.Contains("math-pending"), input & " → " & html)
            Assert.IsFalse(html.Contains("edit-source-hidden"), input & " → " & html)
            Assert.IsFalse(html.Contains("""data-line=5") OrElse html.Contains(" data-line=5"), input & " → " & html)
            Assert.IsFalse(html.Contains("data-line=""7"""), input & " → " & html)
        Next
        ' 残すトークンは、ほかの class の値としてそのまま残る
        StringAssert.Contains(Safe("<div class=""a&amp;b warmup"">t</div>"), "class=""a&amp;b""")
        StringAssert.Contains(Safe("<div CLASS='warmup x'>t</div>"), "class=""x""")
        StringAssert.Contains(Safe("<div class=""note warmup"">t</div>"), "class=""note""")
    End Sub

    ''' <summary>生の HTML のブロック・行の中のタグでは落とし、Markdig が付けた data-line は数字のまま残る。</summary>
    <TestMethod>
    Public Sub KeepsLinesTheConverterAdded()
        Dim html As String = Safe("# 見出し" & vbLf & vbLf & "<div class=""warmup note"" data-line=""99"">raw</div>" & vbLf & vbLf &
                                  "段落 <span class=""math-pending"">inline</span>" & vbLf & vbLf & "- 項目" & vbLf & vbLf & "| a | b |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |" & vbLf &
                                  vbLf & "```vb" & vbLf & "Dim a" & vbLf & "```" & vbLf & vbLf & "> 引用" & vbLf)
        Assert.IsFalse(html.Contains("warmup"), html)
        Assert.IsFalse(html.Contains("math-pending"), html)
        Assert.IsFalse(html.Contains("data-line=""99"""), html)
        StringAssert.Contains(html, "class=""note""")
        StringAssert.Contains(html, "<h1 id=""user-content-見出し"" data-line=""1"">")
        StringAssert.Contains(html, "<ul data-line=""7"">")
        StringAssert.Contains(html, "<table data-line=""9"">")
        StringAssert.Contains(html, "<blockquote data-line=")
        StringAssert.Contains(html, "<code class=""language-vb"" data-line=")
        ' 印は出力に残らない（数字だけ）
        Dim parser As New HtmlParser()
        Dim body As IElement = parser.ParseDocument("<body>" & html & "</body>").Body
        For Each element As IElement In body.QuerySelectorAll("[data-line]")
            Assert.IsTrue(Integer.TryParse(element.GetAttribute("data-line"), Nothing), element.OuterHtml)
        Next
    End Sub

    ''' <summary>
    ''' 簡易編集の変換: アプリが付けた edit-run・edit-break・data-block・data-run・data-break は残り、生の HTML に書いた同じ名前（別の token・token なし）は
    ''' 目印も class も落ちる。
    ''' </summary>
    <TestMethod>
    Public Sub EditMarksSurviveOnlyWithTheConversionToken()
        Dim source As String = "段落 a" & vbLf & "段落 b" & vbLf & vbLf & "<span class=""edit-run"" data-run=""x:1"">生</span>" & vbLf & vbLf & "<p data-block=""x:1"" class=""edit-break"">ブロック</p>" & vbLf & vbLf &
                               "<span class=""edit-run edit-run-cell"" data-run=""00000000:0"">偽</span>"
        Dim view As EditView = EditRendering.Render(source, Document, allowExternalImages:=False)
        Dim token As String = view.Map.Token
        Dim parser As New HtmlParser()
        Dim body As IElement = parser.ParseDocument("<body>" & view.Html & "</body>").Body
        Assert.AreEqual(view.Map.Runs.Count, body.QuerySelectorAll("[data-run]").Length)
        For Each element As IElement In body.QuerySelectorAll("[data-run],[data-block],[data-break]")
            For Each name As String In {"data-run", "data-block", "data-break"}
                Dim value As String = element.GetAttribute(name)
                If value IsNot Nothing Then Assert.IsTrue(value.StartsWith(token & ":", StringComparison.Ordinal), element.OuterHtml)
            Next
        Next
        StringAssert.Contains(view.Html, "<span class=""edit-run"" data-run=""" & token & ":")
        Assert.IsFalse(view.Html.Contains("data-run=""x:1"""), view.Html)
        Assert.IsFalse(view.Html.Contains("data-block=""x:1"""), view.Html)
        Assert.IsFalse(view.Html.Contains("00000000"), view.Html)
        ' 目印のない生の要素に、edit-* の class は残らない（アプリが付けた span の class だけ）
        For Each element As IElement In body.QuerySelectorAll(".edit-run,.edit-run-cell,.edit-break")
            Assert.IsTrue(element.HasAttribute("data-run") OrElse element.HasAttribute("data-break"), element.OuterHtml)
        Next
        Assert.IsTrue(body.QuerySelectorAll(".edit-break").Length >= 1, view.Html)
    End Sub

    ''' <summary>印を渡さない Sanitize の直接の呼び出しでは、data-line と目印の属性はすべて除く。</summary>
    <TestMethod>
    Public Sub SanitizeWithoutMarksDropsAppAttributes()
        Dim html As String = ContentSanitizer.Sanitize("<p data-line=""3"" data-run=""a:1"" data-block=""a:1"" data-break=""a:1:0"" class=""edit-run warmup x"">t</p>", Document, False)
        Assert.AreEqual("<p class=""x"">t</p>", html)
    End Sub

End Class
