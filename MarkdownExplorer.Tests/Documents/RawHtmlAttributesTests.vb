Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>生の HTML から、アプリが意味を持たせている class と data-line を落とす（M4-287。S-14）。</summary>
<TestClass>
Public Class RawHtmlAttributesTests

    <TestMethod>
    Public Sub RemovesReservedClassesAndSourceLine()
        Assert.AreEqual("<div>x</div>", RawHtmlAttributes.Clean("<div class=""warmup"">x</div>"))
        Assert.AreEqual("<div class=""note"">x</div>", RawHtmlAttributes.Clean("<div class=""note warmup math-pending"">x</div>"))
        Assert.AreEqual("<span>x</span>", RawHtmlAttributes.Clean("<span class='edit-source-hidden'>x</span>"))
        Assert.AreEqual("<span>x</span>", RawHtmlAttributes.Clean("<span class=find-hit>x</span>"))
        Assert.AreEqual("<p>x</p>", RawHtmlAttributes.Clean("<p data-line=""3"">x</p>"))
        Assert.AreEqual("<p id=a>x</p>", RawHtmlAttributes.Clean("<p id=a DATA-LINE = '3'>x</p>"))
        ' 大文字・小文字、空白、改行をはさんだ書き方
        Assert.AreEqual("<div>x</div>", RawHtmlAttributes.Clean("<div CLASS = ""print-split"">x</div>"))
        Assert.AreEqual("<div id=""a"" >x</div>", RawHtmlAttributes.Clean("<div id=""a"" class=""code-block""" & vbLf & " >x</div>").Replace(vbLf, ""))
        Assert.AreEqual("<div>", RawHtmlAttributes.Clean("<div class=""edit-run edit-run-cell"">"))
        Assert.AreEqual("<pre>", RawHtmlAttributes.Clean("<pre class=""mermaid-diagram"">"))
        ' 属性の値の中の ">" や "<" は、タグの終わりではない
        Assert.AreEqual("<a title=""a>b"" href=""x"">", RawHtmlAttributes.Clean("<a title=""a>b"" data-line=1 href=""x"">"))
    End Sub

    ''' <summary>
    ''' 実体参照で書いた予約名・引用符を含む値からの差し込みは、サニタイズの後の HTML にも残らない（M4-287 のレビュー）。
    ''' </summary>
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
            Dim cleaned As String = RawHtmlAttributes.Clean(input)
            Dim html As String = MarkdownConverter.ToSafeHtml(input, "C:\docs\a.md", False)
            ' 引用符なしの値の後ろの warmup は、class の値ではなく、値のない属性名（サニタイズで落ちる）なので、整えた直後の文字では見ない
            For Each text As String In If(input.StartsWith("<div class=x"""), {html}, {cleaned, html})
                Assert.IsFalse(text.Contains("warmup"), input & " → " & text)
                Assert.IsFalse(text.Contains("math-pending"), input & " → " & text)
                Assert.IsFalse(text.Contains("edit-source-hidden"), input & " → " & text)
                Assert.IsFalse(text.Contains("""data-line=5") OrElse text.Contains(" data-line=5"), input & " → " & text)
                Assert.IsFalse(text.Contains("data-line=""7"""), input & " → " & text)
            Next
        Next
        ' 残すトークンは符号化されたまま残り、値は必ず二重引用符で包まれる
        Assert.AreEqual("<div class=""a&amp;b"">t</div>", RawHtmlAttributes.Clean("<div class=""a&amp;b warmup"">t</div>"))
        Assert.AreEqual("<div class=""x&quot;data-line=5"">t</div>", RawHtmlAttributes.Clean("<div class='x""data-line=5 warmup'>t</div>"))
        Assert.AreEqual("<div>t</div>", RawHtmlAttributes.Clean("<div class=warmup>t</div>"))
        Assert.AreEqual("<div class=""x y"">t</div>", RawHtmlAttributes.Clean("<div class=""x" & vbTab & "warmup" & vbLf & "y"">t</div>"))
        Assert.AreEqual("<div class=""x"">t</div>", RawHtmlAttributes.Clean("<div CLASS='warmup x'>t</div>"))
    End Sub

    <TestMethod>
    Public Sub KeepsEverythingElse()
        For Each html As String In {"", "text", "a < b <3 <", "<div class=""note"" id=x>t</div>", "<!-- <p class=""warmup""> -->", "<br/>", "<img src=""a.png"" alt=""x"">",
                                    "</div class=""warmup"">", "<p class=""mermaid"">", "<p class=""edit"">", "<p class=""my-edit-x"">"}
            Assert.AreEqual(html, RawHtmlAttributes.Clean(html), html)
        Next
        ' 閉じない・壊れたタグでも落ちない
        For Each html As String In {"<div class=""warmup", "<div class=", "<div ""x", "<", "<div data-line=", "<!--<div class=""warmup"">"}
            Assert.IsNotNull(RawHtmlAttributes.Clean(html))
        Next
    End Sub

    ''' <summary>変換の全体: 生の HTML のブロック・行の中のタグでは落とし、Markdig が作った要素の data-line・class は残す。</summary>
    <TestMethod>
    Public Sub ConverterDropsOnlyRawAttributes()
        Dim html As String = MarkdownConverter.ToSafeHtml("# 見出し" & vbLf & vbLf & "<div class=""warmup note"" data-line=""99"">raw</div>" & vbLf & vbLf &
                                                          "段落 <span class=""math-pending"">inline</span>" & vbLf, "C:\docs\a.md", False)
        Assert.IsFalse(html.Contains("warmup"), html)
        Assert.IsFalse(html.Contains("math-pending"), html)
        Assert.IsFalse(html.Contains("data-line=""99"""), html)
        StringAssert.Contains(html, "class=""note""")
        StringAssert.Contains(html, "raw</div>")
        StringAssert.Contains(html, "inline</span>")
        ' 作った要素の行番号は残る
        StringAssert.Contains(html, "data-line=""1""")
        ' 簡易編集の変換でも、生の HTML の class は落ちる
        Dim edit As Core.Editing.EditView = Core.Editing.EditRendering.Render("<div class=""edit-run"">x</div>" & vbLf & vbLf & "本文 <b class=""warmup"">b</b>", "C:\docs\a.md", False)
        Assert.IsFalse(edit.Html.Contains("warmup"), edit.Html)
    End Sub

End Class
