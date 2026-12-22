Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>表示する HTML のサニタイズ（04 §7.1 の「埋め込み HTML」、M2-17）。</summary>
<TestClass>
Public Class ContentSanitizerTests

    Private Const Document As String = "C:\docs\readme.md"
    Private Const ShareDocument As String = "\\nas\share\docs\readme.md"

    Private Shared Function Clean(html As String, Optional allowExternalImages As Boolean = False, Optional documentPath As String = Document) As String
        Return ContentSanitizer.Sanitize(html, documentPath, allowExternalImages)
    End Function

    ''' <summary>Markdown の変換の出力（表・タスクリスト・アラート・数式・図・フロントマター・脚注・見出し ID・行番号）は、そのまま残る。</summary>
    <TestMethod>
    Public Sub KeepsConverterOutput()
        Dim source As String = String.Join(vbLf, {
            "---", "a: 1", "---", "# 見出し", "", "| a | b |", "|:--|--:|", "| 1 | 2 |", "", "- [x] 済み", "", "> [!NOTE]", "> 注意", "",
            "数式 $x^2$ と脚注[^1]", "", "$$", "y", "$$", "", "```mermaid", "graph TD", "```", "", "```vb", "Dim a", "```", "", "~~消す~~ :smile:", "",
            "[^1]: 注"})
        Dim html As String = MarkdownConverter.ToSafeHtml(source, Document, False)
        For Each expected As String In {
            "<details class=""front-matter"">", "<summary>メタ情報</summary>", "<code class=""language-yaml"">a: 1",
            "<h1 id=""user-content-見出し"" data-line=""4"">", "<th style=""text-align: left"" data-line=""6"">a</th>",
            "<td style=""text-align: right"" data-line=""8"">2</td>", "<input disabled=""disabled"" type=""checkbox"" checked=""checked"">",
            "<div class=""markdown-alert markdown-alert-note"" data-line=""12"">", "<p class=""markdown-alert-title"">Note</p>",
            "<span class=""math"">\(x^2\)</span>", "<div class=""math"" data-line=""17"">", "<pre class=""mermaid"" data-line=""21"">graph TD",
            "<code class=""language-vb"" data-line=""25"">Dim a", "<del>消す</del>", Char.ConvertFromUtf32(&H1F604),
            "<a id=""user-content-fnref:1"" href=""#fn:1"" class=""footnote-ref""><sup>1</sup></a>", "<div class=""footnotes"">",
            "<li id=""user-content-fn:1"">", "href=""#fnref:1"""}
            StringAssert.Contains(html, expected)
        Next
    End Sub

    ''' <summary>許可リストにないタグは除き、中の文字は残す。スクリプト・スタイル・埋め込みなどは中身ごと除く。コメントも除く。</summary>
    <TestMethod>
    Public Sub RemovesDisallowedTags()
        Dim html As String = Clean("<p>前<script>alert(1)</script><style>p{color:red}</style><iframe src=""https://e.com"">枠</iframe>" &
                                   "<object data=""x"">物</object><embed src=""x""><svg><script>s</script><text>図</text></svg><textarea>入力</textarea>" &
                                   "<noscript>ns</noscript><template>tp</template><!-- コメント -->後</p>")
        Assert.AreEqual("<p>前後</p>", html)
        Assert.AreEqual("<p>赤 下線 小さい</p>", Clean("<p><font color=""red"">赤</font> <u>下線</u> <small>小さい</small></p>"))
        Assert.AreEqual("中央", Clean("<center>中央</center>"))
        Assert.AreEqual("<div>b</div>", Clean("<div><form action=""https://e.com""><button>b</button></form></div>"))
        Assert.AreEqual("<p>x</p>", Clean("<p>x<meta http-equiv=""refresh"" content=""0;url=https://e.com""><link rel=""stylesheet"" href=""https://e.com/a.css""><base href=""https://e.com/""></p>"))
    End Sub

    ''' <summary>
    ''' 属性: イベント属性・name・target・許可リストにない属性は除き、style は text-align だけを残す。タグごとの属性（href は a、src は img など）は、
    ''' ほかのタグでは除く。
    ''' </summary>
    <TestMethod>
    Public Sub FiltersAttributes()
        Assert.AreEqual("<div id=""user-content-a"" class=""c"" title=""t"" style=""text-align: center"">x</div>",
                        Clean("<div id=""a"" class=""c"" title=""t"" name=""n"" onclick=""alert(1)"" onmouseover=""x"" style=""color: red; text-align: center; background: url(javascript:alert(1))"" lang=""ja"">x</div>"))
        Assert.AreEqual("<div>x</div>", Clean("<div href=""https://e.com/"" src=""https://e.com/a.png"" open=""open"" start=""3"" colspan=""2"">x</div>"))
        Assert.AreEqual("<a>x</a>", Clean("<a src=""https://e.com/a.png"" target=""_blank"" rel=""opener"" name=""top"">x</a>"))
        StringAssert.Contains(Clean("<table><tr><td colspan=""2"" rowspan=""3"" width=""9"">x</td></tr></table>"), "<td colspan=""2"" rowspan=""3"">x</td>")
        Assert.AreEqual("<ol start=""3""><li>x</li></ol>", Clean("<ol start=""3"" type=""a""><li>x</li></ol>"))
        Assert.AreEqual("<details open=""""><summary>s</summary>d</details>", Clean("<details open><summary>s</summary>d</details>"))
        Assert.AreEqual("<img src=""data:image/png;base64,AA=="" alt=""a"" width=""10"" height=""20"">",
                        Clean("<img src=""data:image/png;base64,AA=="" alt=""a"" width=""10"" height=""20"" onerror=""x"" srcset=""https://e.com/b.png 2x"" loading=""lazy"">"))
    End Sub

    ''' <summary>
    ''' URL: 生の HTML の img・a のローカルのパスも仮想 URL に書き換え、許可規則（04 §7.1）に合わないものは属性ごと除く（画像は読み込まず、リンクは何もしない）。
    ''' </summary>
    <TestMethod>
    Public Sub FiltersUrls()
        Dim local As String = LocalFileUrl.FromPath("C:\docs\img\a.png")
        Assert.AreEqual("<img src=""" & local & """>", Clean("<img src=""img/a.png"">"))
        Assert.AreEqual("<a href=""" & LocalFileUrl.FromPath("C:\docs\other.md", "sec") & """>x</a>", Clean("<a href=""other.md#sec"">x</a>"))
        Assert.AreEqual("<img>", Clean("<img src=""https://e.com/a.png"">"))
        Assert.AreEqual("<img src=""" & LocalFileUrl.FromPath("C:\docs\a.png") & """>", Clean("<img src=""file:///C:/docs/a.png"">"))
        Assert.AreEqual("<img src=""https://e.com/a.png"">", Clean("<img src=""https://e.com/a.png"">", allowExternalImages:=True))
        For Each source As String In {"http://e.com/a.png", "file://nas/share/a.png", "data:text/html,<script>x</script>",
                                      "javascript:alert(1)", "//e.com/a.png", "https://view.mdexplorer.example/t", "a.md", "\\evil\share\a.png", "a<b.png"}
            Assert.AreEqual("<img>", Clean("<img src=""" & source.Replace("""", "&quot;") & """>", allowExternalImages:=True), source)
        Next
        For Each href As String In {"javascript:alert(1)", "JaVaScRiPt:alert(1)", "java&#x09;script:alert(1)", "vbscript:x", "data:text/html,x", "file://nas/share/a.md",
                                    "ms-settings:", "https://app.mdexplorer.example/template.html", "//e.com/"}
            ' 開かないリンクは about:invalid にする（押したら、開かなかったことを知らせるため。M2-26）
            Assert.AreEqual("<a href=""about:invalid"">x</a>", Clean("<a href=""" & href & """>x</a>"), href)
        Next
        For Each href As String In {"https://e.com/", "http://e.com/", "mailto:a@e.com", "#見出し"}
            Assert.AreEqual("<a href=""" & href & """>x</a>", Clean("<a href=""" & href & """>x</a>"), href)
        Next
        ' 別の共有の UNC: 画像は読み込まない。リンクは残し、開く前に確かめる（04 §7.1）
        Assert.AreEqual("<img>", Clean("<img src=""\\other\share\a.png"">", documentPath:=ShareDocument))
        StringAssert.Contains(Clean("<a href=""\\other\share\a.md"">x</a>", documentPath:=ShareDocument), "href=""" & LocalFileUrl.FromPath("\\other\share\a.md") & """")
        Assert.AreEqual("<img src=""" & LocalFileUrl.FromPath("\\nas\share\docs\a.png") & """>", Clean("<img src=""a.png"">", documentPath:=ShareDocument))
    End Sub

    ''' <summary>id: 接頭辞のないもの（生の HTML・脚注）に付け、付いているもの（見出し）はそのまま。input はチェックボックスだけを、押せない状態で残す。</summary>
    <TestMethod>
    Public Sub PrefixesIdsAndRestrictsInputs()
        Assert.AreEqual("<h2 id=""user-content-toc"">x</h2>", Clean("<h2 id=""user-content-toc"">x</h2>"))
        Assert.AreEqual("<div id=""user-content-toc"">x</div>", Clean("<div id=""toc"">x</div>"))
        Assert.AreEqual("<div id=""user-content-content"">x</div>", Clean("<div id=""content"">x</div>"))
        Assert.AreEqual("<p>a  b  c</p>", Clean("<p>a <input type=""text"" value=""v""> b <input type=""password""><input type=""submit""><input> c</p>"))
        Assert.AreEqual("<p><input type=""checkbox"" checked="""" disabled=""disabled""></p>", Clean("<p><input type=""checkbox"" checked onclick=""x""></p>"))
    End Sub

    ''' <summary>
    ''' かいくぐりの書き方: Markdown の記法の javascript: のリンク・画像・自動リンク、先頭の空白・改行、mXSS の形（svg・math・noscript の中）、style の混ぜ物、
    ''' name 属性（DOM clobbering）は、どれも除かれる。Markdown が作った仮想 URL は、サニタイズで書き換え直しても変わらない。
    ''' </summary>
    <TestMethod>
    Public Sub RejectsBypasses()
        Dim markdown As String = MarkdownConverter.ToSafeHtml("[x](javascript:alert(1)) ![y](javascript:alert(2)) <javascript:alert(3)> [z](JAVASCRIPT:alert(4))", Document, True)
        ' 属性（href・src）には残らない（自動リンクの表示の文字としては残る）。リンクは about:invalid になる（押したら、開かなかったことを知らせる。M2-26）
        Assert.IsFalse(markdown.IndexOf("=""javascript", StringComparison.OrdinalIgnoreCase) >= 0, markdown)
        Assert.IsFalse(markdown.Replace("href=""about:invalid""", "").Contains("href=") OrElse markdown.Contains("src="), markdown)
        StringAssert.Contains(markdown, "href=""about:invalid""")
        Dim local As String = MarkdownConverter.ToSafeHtml("![図](img/a.png) [他](b.md#s)", Document, False)
        StringAssert.Contains(local, "src=""" & LocalFileUrl.FromPath("C:\docs\img\a.png") & """")
        StringAssert.Contains(local, "href=""" & LocalFileUrl.FromPath("C:\docs\b.md", "s") & """")
        For Each html As String In {
            "<a href="" javascript:alert(1)"">x</a>", "<a href=""&#10;javascript:alert(1)"">x</a>", "<a href=""javascript&colon;alert(1)"">x</a>",
            "<svg><style><img src=x onerror=alert(1)></style></svg>", "<math><mtext><table><mglyph><style><img src=x onerror=alert(1)>",
            "<noscript><p title=""</noscript><img src=x onerror=alert(1)>""></noscript>", "<img src=x onerror=alert(1)>",
            "<iframe srcdoc=""<script>alert(1)</script>""></iframe>", "<a href=""#"" onclick=""alert(1)"">x</a>", "<div style=""background:url(javascript:alert(1))"">x</div>"}
            Dim cleaned As String = Clean(html)
            Assert.IsFalse(cleaned.IndexOf("onerror", StringComparison.OrdinalIgnoreCase) >= 0, html & " → " & cleaned)
            Assert.IsFalse(cleaned.IndexOf("javascript", StringComparison.OrdinalIgnoreCase) >= 0, html & " → " & cleaned)
            Assert.IsFalse(cleaned.IndexOf("<script", StringComparison.OrdinalIgnoreCase) >= 0, html & " → " & cleaned)
            Assert.IsFalse(cleaned.IndexOf("onclick", StringComparison.OrdinalIgnoreCase) >= 0, html & " → " & cleaned)
        Next
        Assert.AreEqual("<p style=""text-align: left"">x</p>", Clean("<p style=""text-align: left; position: fixed; top: 0; z-index: 9"">x</p>"))
        ' 外部の画像を許しても、インラインの CSS の url() は外への経路にならない（style は text-align だけ。M2-28）
        For Each html As String In {"<div style=""background:url(https://e.com/a.png)"">x</div>", "<p style=""background-image: url('https://e.com/a.png'); text-align: center"">x</p>",
                                    "<span style=""list-style: url(https://e.com/a.png)"">x</span>", "<div style=""border-image: url(https://e.com/a.png) 30"">x</div>"}
            Dim cleaned As String = Clean(html, allowExternalImages:=True)
            Assert.IsFalse(cleaned.Contains("url("), html & " → " & cleaned)
            Assert.IsFalse(cleaned.Contains("e.com"), html & " → " & cleaned)
        Next
        StringAssert.Contains(Clean("<p style=""background-image: url('https://e.com/a.png'); text-align: center"">x</p>", allowExternalImages:=True), "text-align: center")
        For Each html As String In {"<img name=""x"" src=""data:image/png;base64,AA=="">", "<form name=""x""><p>f</p></form>", "<a id=""x"" name=""y"">x</a>"}
            Assert.IsFalse(Clean(html).Contains("name="), html)
        Next
    End Sub

    ''' <summary>
    ''' 深い入れ子: 生の HTML を 1,000 段重ねても落ちない。Markdown の入れ子が Markdig の上限（128 段）を超えたら、DocumentTooComplexException で知らせる
    ''' （他人の文書でアプリを止めない）。
    ''' </summary>
    <TestMethod>
    Public Sub HandlesDeepNesting()
        Dim deep As String = String.Concat(Enumerable.Repeat("<div>", 500)) & "x" & String.Concat(Enumerable.Repeat("</div>", 500))
        StringAssert.Contains(MarkdownConverter.ToSafeHtml(deep, Document, False), "x</div>")
        ' 開いたタグが MaxHtmlDepth（512 段）を超えるものは、サニタイズに渡さず知らせる（M4-286）
        Dim tooDeep As String = String.Concat(Enumerable.Repeat("<div>", 1000)) & "x" & String.Concat(Enumerable.Repeat("</div>", 1000))
        Assert.ThrowsExactly(Of DocumentTooComplexException)(Function() MarkdownConverter.ToSafeHtml(tooDeep, Document, False))
        Dim quotes As String = String.Concat(Enumerable.Repeat("> ", 200)) & "x"
        Assert.ThrowsExactly(Of DocumentTooComplexException)(Function() MarkdownConverter.ToSafeHtml(quotes, Document, False))
        Assert.ThrowsExactly(Of DocumentTooComplexException)(Function() MarkdownConverter.Parse(quotes))
        StringAssert.Contains(MarkdownConverter.ToSafeHtml(String.Concat(Enumerable.Repeat("> ", 100)) & "x", Document, False), "x")
    End Sub

    ''' <summary>並べてサニタイズしても結果は同じ。Nothing は使えない。</summary>
    <TestMethod>
    Public Sub RunsInParallel()
        Dim html As String = "<div id=""a"" onclick=""x""><img src=""img/a.png""><a href=""b.md"">b</a><script>x</script></div>"
        Dim expected As String = Clean(html)
        Dim results As String() = Enumerable.Range(0, 32).AsParallel().Select(Function(i) Clean(html)).ToArray()
        Assert.IsTrue(results.All(Function(r) r = expected))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() ContentSanitizer.Sanitize(Nothing, Document, False))
    End Sub

End Class
