Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>Markdown の変換（CommonMark + GFM。02 §7.5、M2-09）。</summary>
<TestClass>
Public Class MarkdownConverterTests

    ''' <summary>CommonMark の基本（見出し・強調・コード・引用・リスト・リンク）。日本語もそのまま出す。</summary>
    <TestMethod>
    Public Sub ConvertsCommonMark()
        Dim html As String = MarkdownConverter.ToHtml("# 見出し" & vbLf & vbLf & "*強調* と **太字** と `code`" & vbLf & vbLf &
                                                     "> 引用" & vbLf & vbLf & "1. 一" & vbLf & "2. 二" & vbLf & vbLf &
                                                     "```vb" & vbLf & "Dim a As Integer" & vbLf & "```" & vbLf & vbLf & "[リンク](https://example.com/)")
        StringAssert.Contains(html, "<h1 id=""user-content-見出し"">見出し</h1>")
        StringAssert.Contains(html, "<em>強調</em>")
        StringAssert.Contains(html, "<strong>太字</strong>")
        StringAssert.Contains(html, "<code>code</code>")
        StringAssert.Contains(html, "<blockquote>")
        StringAssert.Contains(html, "<ol>")
        StringAssert.Contains(html, "<pre><code class=""language-vb"">Dim a As Integer")
        StringAssert.Contains(html, "<a href=""https://example.com/"">リンク</a>")
    End Sub

    ''' <summary>GFM の表（列の寄せを含む）。</summary>
    <TestMethod>
    Public Sub ConvertsPipeTables()
        Dim html As String = MarkdownConverter.ToHtml("| 名前 | 数 |" & vbLf & "|:--|--:|" & vbLf & "| a | 1 |")
        StringAssert.Contains(html, "<table>")
        StringAssert.Contains(html, "<th style=""text-align: left;"">名前</th>")
        StringAssert.Contains(html, "<td style=""text-align: right;"">1</td>")
    End Sub

    ''' <summary>GFM のタスクリスト・取り消し線・自動リンク。</summary>
    <TestMethod>
    Public Sub ConvertsGfmExtensions()
        Dim tasks As String = MarkdownConverter.ToHtml("- [x] 済み" & vbLf & "- [ ] まだ")
        StringAssert.Contains(tasks, "type=""checkbox""")
        StringAssert.Contains(tasks, "checked=""checked""")
        StringAssert.Contains(MarkdownConverter.ToHtml("~~消す~~"), "<del>消す</del>")
        StringAssert.Contains(MarkdownConverter.ToHtml("www.example.com を見る"), "<a href=""http://www.example.com"">www.example.com</a>")
        StringAssert.Contains(MarkdownConverter.ToHtml("https://example.com/a を見る"), "<a href=""https://example.com/a"">https://example.com/a</a>")
    End Sub

    ''' <summary>脚注。</summary>
    <TestMethod>
    Public Sub ConvertsFootnotes()
        Dim html As String = MarkdownConverter.ToHtml("本文[^1]" & vbLf & vbLf & "[^1]: 注の文")
        StringAssert.Contains(html, "class=""footnote-ref""")
        StringAssert.Contains(html, "<div class=""footnotes"">")
        StringAssert.Contains(html, "注の文")
    End Sub

    ''' <summary>絵文字のショートコード（M2-10）。顔文字・知らない名前・コードの中は変換しない。</summary>
    <TestMethod>
    Public Sub ConvertsEmojiShortcodes()
        StringAssert.Contains(MarkdownConverter.ToHtml("笑顔 :smile: と :+1:"), "笑顔 " & Char.ConvertFromUtf32(&H1F604) & " と " & Char.ConvertFromUtf32(&H1F44D))
        StringAssert.Contains(MarkdownConverter.ToHtml(":tada: 完了"), Char.ConvertFromUtf32(&H1F389))
        ' 文字に置き換えるだけで、タグ・属性は足さない（サニタイズの前提を広げない）
        Assert.AreEqual("<p>" & Char.ConvertFromUtf32(&H1F604) & "</p>" & vbLf, MarkdownConverter.ToHtml(":smile:"))
        Dim smiley As String = MarkdownConverter.ToHtml("顔文字 :) と ;-) と :D")
        StringAssert.Contains(smiley, "顔文字 :) と ;-) と :D")
        StringAssert.Contains(MarkdownConverter.ToHtml("知らない :not-an-emoji-name: のまま"), ":not-an-emoji-name:")
        StringAssert.Contains(MarkdownConverter.ToHtml("`:smile:`"), "<code>:smile:</code>")
        StringAssert.Contains(MarkdownConverter.ToHtml("```" & vbLf & ":smile:" & vbLf & "```"), ":smile:")
    End Sub

    ''' <summary>GitHub 形式のアラート（M2-10a）。5 つの種類（大文字・小文字は区別しない）は、題名を文字だけで出す（SVG のアイコンを付けない）。</summary>
    <TestMethod>
    Public Sub ConvertsAlerts()
        Dim html As String = MarkdownConverter.ToHtml("> [!NOTE]" & vbLf & "> 注意すること")
        Assert.AreEqual("<div class=""markdown-alert markdown-alert-note"">" & vbLf & "<p class=""markdown-alert-title"">Note</p>" & vbLf & "<p>注意すること</p>" & vbLf & "</div>" & vbLf, html)
        Dim expected As New Dictionary(Of String, String) From {{"TIP", "Tip"}, {"IMPORTANT", "Important"}, {"warning", "Warning"}, {"Caution", "Caution"}}
        For Each pair As KeyValuePair(Of String, String) In expected
            Dim alert As String = MarkdownConverter.ToHtml("> [!" & pair.Key & "]" & vbLf & "> 本文")
            StringAssert.Contains(alert, "markdown-alert-" & pair.Key.ToLowerInvariant() & """", pair.Key)
            StringAssert.Contains(alert, "<p class=""markdown-alert-title"">" & pair.Value & "</p>", pair.Key)
            Assert.IsFalse(alert.Contains("<svg"), pair.Key)
        Next
    End Sub

    ''' <summary>知らない種類は GitHub と同じく普通の引用のまま（種類の文字も残し、class にしない）。リストの中・普通の引用はアラートにしない。</summary>
    <TestMethod>
    Public Sub KeepsUnknownAlertKindsAsQuotes()
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]" & vbLf & "知らない種類</p>" & vbLf & "</blockquote>" & vbLf,
                        MarkdownConverter.ToHtml("> [!CUSTOM]" & vbLf & "> 知らない種類"))
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!x"" onclick=""a]</p>" & vbLf & "</blockquote>" & vbLf, MarkdownConverter.ToHtml("> [!x"" onclick=""a]").Replace("&quot;", """"))
        ' 種類の行だけ・空行を挟む・リストが続く（GitHub と同じく、種類の行は別の段落）
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]</p>" & vbLf & "</blockquote>" & vbLf, MarkdownConverter.ToHtml("> [!CUSTOM]"))
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]</p>" & vbLf & "<p>本文</p>" & vbLf & "</blockquote>" & vbLf,
                        MarkdownConverter.ToHtml("> [!CUSTOM]" & vbLf & ">" & vbLf & "> 本文"))
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]</p>" & vbLf & "<ul>" & vbLf & "<li>a</li>" & vbLf & "</ul>" & vbLf & "</blockquote>" & vbLf,
                        MarkdownConverter.ToHtml("> [!CUSTOM]" & vbLf & "> - a"))
        ' 知らない種類の中の、引用の中のアラート（入れ子はアラートにしない）
        Dim inner As String = MarkdownConverter.ToHtml("> [!CUSTOM]" & vbLf & "> > [!NOTE]" & vbLf & "> > x")
        Assert.IsFalse(inner.Contains("markdown-alert"), inner)
        StringAssert.Contains(inner, "[!CUSTOM]")
        StringAssert.Contains(inner, "[!NOTE]")
        ' 戻した段落の行番号は、種類の行（行番号を付ける M2-15 のため）
        Dim document As Markdig.Syntax.MarkdownDocument = MarkdownConverter.Parse("本文" & vbLf & vbLf & "> [!CUSTOM]" & vbLf & "> - a")
        Dim quote As Markdig.Syntax.QuoteBlock = DirectCast(document(1), Markdig.Syntax.QuoteBlock)
        Assert.AreEqual(2, quote.Line)
        Assert.AreEqual(2, quote(0).Line)
        Assert.AreEqual(3, quote(1).Line)
        Dim nested As String = MarkdownConverter.ToHtml("- > [!TIP]" & vbLf & "  > 入れ子")
        Assert.IsFalse(nested.Contains("markdown-alert"))
        StringAssert.Contains(nested, "[!TIP]")
        Assert.AreEqual("<blockquote>" & vbLf & "<p>普通の引用</p>" & vbLf & "</blockquote>" & vbLf, MarkdownConverter.ToHtml("> 普通の引用"))
    End Sub

    ''' <summary>
    ''' 数式（M2-11）。<c>$...$</c> はインライン、<c>$$...$$</c> は別行の数式として、テンプレートの KaTeX が描く要素にする（中身は HTML の
    ''' エスケープだけ）。金額のような <c>$5 and $6</c>、コードの中、<c>\$</c> は数式にしない。
    ''' </summary>
    <TestMethod>
    Public Sub ConvertsMath()
        StringAssert.Contains(MarkdownConverter.ToHtml("式 $a^2 < b$ です"), "式 <span class=""math"">\(a^2 &lt; b\)</span> です")
        Dim block As String = MarkdownConverter.ToHtml("$$" & vbLf & "x = \frac{1}{2}" & vbLf & "$$")
        Assert.AreEqual("<div class=""math"">" & vbLf & "\[" & vbLf & "x = \frac{1}{2}" & vbLf & "\]</div>" & vbLf, block)
        Assert.IsFalse(MarkdownConverter.ToHtml("価格は $5 と $6 です").Contains("class=""math"""))
        Assert.IsFalse(MarkdownConverter.ToHtml("`$a$` と" & vbLf & vbLf & "```" & vbLf & "$$x$$" & vbLf & "```").Contains("class=""math"""))
        StringAssert.Contains(MarkdownConverter.ToHtml("\$a\$"), "$a$")
        Assert.IsFalse(MarkdownConverter.ToHtml("\$a\$").Contains("class=""math"""))
        ' 数式の中の HTML は、要素にならない
        StringAssert.Contains(MarkdownConverter.ToHtml("$<script>x</script>$"), "\(&lt;script&gt;x&lt;/script&gt;\)")
    End Sub

    ''' <summary>
    ''' Mermaid の図（M2-12）。<c>```mermaid</c> は、テンプレートの Mermaid が描く <c>&lt;pre class="mermaid"&gt;</c> にする（中身はエスケープする）。
    ''' nomnoml（Markdig の図の拡張のもう 1 つ）とほかの言語は、普通のコードのまま。
    ''' </summary>
    <TestMethod>
    Public Sub ConvertsMermaidDiagrams()
        Dim html As String = MarkdownConverter.ToHtml("```mermaid" & vbLf & "graph TD" & vbLf & "  A[開始]-->B<script>" & vbLf & "```")
        StringAssert.StartsWith(html, "<pre class=""mermaid"">graph TD" & vbLf & "  A[開始]--")
        StringAssert.Contains(html, "&lt;script")
        Assert.IsFalse(html.Contains("<script"))
        Assert.AreEqual("<pre><code class=""language-nomnoml"">[a]-&gt;[b]" & vbLf & "</code></pre>" & vbLf, MarkdownConverter.ToHtml("```nomnoml" & vbLf & "[a]->[b]" & vbLf & "```"))
        StringAssert.Contains(MarkdownConverter.ToHtml("```vb" & vbLf & "Dim a As Integer" & vbLf & "```"), "<pre><code class=""language-vb"">")
        ' 続けて変換しても、前の変換の設定が残らない（nomnoml → mermaid → nomnoml。同じ文書に両方があるときも）
        Dim nomnoml As String = "```nomnoml" & vbLf & "[a]" & vbLf & "```"
        Dim mermaid As String = "```mermaid" & vbLf & "graph TD" & vbLf & "```"
        For Each source As String In {nomnoml, mermaid, nomnoml, nomnoml & vbLf & vbLf & mermaid}
            Dim result As String = MarkdownConverter.ToHtml(source)
            If source.Contains("mermaid") Then StringAssert.Contains(result, "<pre class=""mermaid"">")
            If source.Contains("nomnoml") Then StringAssert.Contains(result, "<code class=""language-nomnoml"">")
            Assert.IsFalse(result.Contains("<div class=""nomnoml"">"))
        Next
    End Sub

    ''' <summary>
    ''' 先頭の YAML フロントマター（M2-13）は本文から分け、折りたためるメタ情報（閉じた details）として、YAML のコードで出す（中身はエスケープ）。
    ''' 先頭でない <c>---</c> と、閉じていないものは、フロントマターにしない。
    ''' </summary>
    <TestMethod>
    Public Sub SeparatesYamlFrontMatter()
        Dim html As String = MarkdownConverter.ToHtml("---" & vbLf & "title: 題名 <b>" & vbLf & "tags: [a, b]" & vbLf & "---" & vbLf & vbLf & "# 本文")
        Assert.AreEqual("<details class=""front-matter"">" & vbLf & "<summary>メタ情報</summary>" & vbLf &
                        "<pre><code class=""language-yaml"">title: 題名 &lt;b&gt;" & vbLf & "tags: [a, b]" & vbLf & "</code></pre>" & vbLf & "</details>" & vbLf &
                        "<h1 id=""user-content-本文"">本文</h1>" & vbLf, html)
        ' 先頭でないものは、区切り線と見出しのまま
        Dim later As String = MarkdownConverter.ToHtml("本文" & vbLf & vbLf & "---" & vbLf & "a: 1" & vbLf & "---")
        Assert.IsFalse(later.Contains("front-matter"))
        StringAssert.Contains(later, "<hr />")
        ' 閉じていないもの
        Assert.IsFalse(MarkdownConverter.ToHtml("---" & vbLf & "a: 1" & vbLf & vbLf & "本文").Contains("front-matter"))
        ' 「...」で閉じる形、CRLF（LF と同じ結果）、中身が空、続けて変換しても同じ
        StringAssert.Contains(MarkdownConverter.ToHtml("---" & vbLf & "a: 1" & vbLf & "..." & vbLf & vbLf & "本文"), "<code class=""language-yaml"">a: 1" & vbLf & "</code>")
        Dim lf As String = "---" & vbLf & "a: 1" & vbLf & "b: 2" & vbLf & "---" & vbLf & "本文"
        Assert.AreEqual(MarkdownConverter.ToHtml(lf), MarkdownConverter.ToHtml(lf.Replace(vbLf, vbCrLf)))
        ' 中身が空のもの（GitHub と同じく何も出さない）。区切り線を 2 本続けただけの「- - -」などは、区切り線のまま
        Assert.AreEqual("<p>本文</p>" & vbLf, MarkdownConverter.ToHtml("---" & vbLf & "---" & vbLf & "本文"))
        Assert.AreEqual("<p>本文</p>" & vbLf, MarkdownConverter.ToHtml("---" & vbCrLf & "---" & vbCrLf & vbCrLf & "本文"))
        StringAssert.StartsWith(MarkdownConverter.ToHtml("- - -" & vbLf & "---" & vbLf & "本文"), "<hr />")
        StringAssert.StartsWith(MarkdownConverter.ToHtml("本文" & vbLf & vbLf & "---" & vbLf & "---"), "<p>本文</p>")
        StringAssert.Contains(MarkdownConverter.ToHtml("本文" & vbLf & vbLf & "---" & vbLf & "---"), "<hr />")
        Assert.AreEqual(html, MarkdownConverter.ToHtml("---" & vbLf & "title: 題名 <b>" & vbLf & "tags: [a, b]" & vbLf & "---" & vbLf & vbLf & "# 本文"))
    End Sub

    ''' <summary>
    ''' 見出し ID（M2-14）は GitHub と同じ規則（小文字、記号を除く、空白は「-」、日本語はそのまま、重複には -1・-2）で作り、接頭辞 user-content- を付ける
    ''' （「toc」「content」などの見出しでも、テンプレートの要素の id とぶつからない）。引用・リストの中の見出しにも付ける。
    ''' </summary>
    <TestMethod>
    Public Sub CreatesGitHubCompatibleHeadingIds()
        Dim expected As New Dictionary(Of String, String) From {
            {"# 日本語の見出し！", "日本語の見出し"}, {"## Hello, World", "hello-world"}, {"## C# 入門", "c-入門"}, {"## API (v2)", "api-v2"},
            {"## 1. はじめに", "1-はじめに"}, {"## a_b-c d", "a_b-c-d"}, {"## <b>強調</b> と *斜体*", "強調-と-斜体"}, {"## [リンク](https://x)", "リンク"},
            {"## `code`", "code"}, {"## toc", "toc"}, {"## content", "content"}}
        For Each pair As KeyValuePair(Of String, String) In expected
            StringAssert.Contains(MarkdownConverter.ToHtml(pair.Key), " id=""" & MarkdownConverter.IdPrefix & pair.Value & """", pair.Key)
        Next
        Dim duplicated As String = MarkdownConverter.ToHtml("## toc" & vbLf & "## toc" & vbLf & "## toc")
        StringAssert.Contains(duplicated, "id=""user-content-toc""")
        StringAssert.Contains(duplicated, "id=""user-content-toc-1""")
        StringAssert.Contains(duplicated, "id=""user-content-toc-2""")
        StringAssert.Contains(MarkdownConverter.ToHtml("見出し" & vbLf & "===" & vbLf & vbLf & "> ## 引用の中" & vbLf & vbLf & "- ## リストの中"), "id=""user-content-リストの中""")
        StringAssert.Contains(MarkdownConverter.ToHtml("> ## 引用の中"), "id=""user-content-引用の中""")
        StringAssert.Contains(MarkdownConverter.ToHtml("見出し" & vbLf & "==="), "<h1 id=""user-content-見出し"">")
        ' github-slugger と同じ結果になる境界: 結合文字（結合文字の濁点・タイ語の母音記号）と数字（Ⅻ・①）は残す、連続する空白は「-」を重ねる、
        ' 絵文字・全角の空白は除く、数式は中身の文字を使う、記号だけの見出しは空（重複は -1）
        Dim nfd As String = "か" & ChrW(&H3099) & "ぎ"
        Dim thai As String = ChrW(&HE01) & ChrW(&HE34) & "x"
        Dim edges As New Dictionary(Of String, String) From {
            {"## " & nfd, nfd}, {"## " & thai, thai}, {"## Ⅻ ①", "ⅻ-①"}, {"## a  b", "a--b"}, {"## a -- b", "a----b"}, {"## :smile: 笑", "-笑"},
            {"## ＡＢＣ　全角", "ａｂｃ全角"}, {"## 式 $x^2$", "式-x2"}, {"## A.B/C\D", "abcd"}, {"## !!!", ""}}
        For Each pair As KeyValuePair(Of String, String) In edges
            StringAssert.Contains(MarkdownConverter.ToHtml(pair.Key), " id=""" & MarkdownConverter.IdPrefix & pair.Value & """", pair.Key)
        Next
        Dim empties As String = MarkdownConverter.ToHtml("## !!!" & vbLf & "## ???" & vbLf & "#")
        StringAssert.Contains(empties, "<h2 id=""user-content-"">!!!</h2>")
        StringAssert.Contains(empties, "<h2 id=""user-content--1"">???</h2>")
        StringAssert.Contains(empties, "<h1 id=""user-content--2""></h1>")
        ' 重複の番号は、作った結果が既にあれば進める（github-slugger と同じ）
        Dim numbered As String = MarkdownConverter.ToHtml("## a-1" & vbLf & "## a" & vbLf & "## a")
        StringAssert.Contains(numbered, "<h2 id=""user-content-a-1"">a-1</h2>")
        StringAssert.Contains(numbered, "<h2 id=""user-content-a"">a</h2>")
        StringAssert.Contains(numbered, "<h2 id=""user-content-a-2"">a</h2>")
        ' 接頭辞のない id は出さない。GitHub にない「[見出し]」の自動リンク（Markdig の見出し ID の拡張の AutoLink）は作らない
        Dim html As String = MarkdownConverter.ToHtml("## Hello" & vbLf & vbLf & "[Hello] を見る")
        Assert.IsFalse(html.Contains("id=""hello"""))
        StringAssert.Contains(html, "<p>[Hello] を見る</p>")
    End Sub

    ''' <summary>生の HTML はそのまま出す（変換では消さない。表示の前のサニタイズ〔M2-17〕で除く）。</summary>
    <TestMethod>
    Public Sub KeepsRawHtmlForTheSanitizer()
        Dim html As String = MarkdownConverter.ToHtml("<div>生の HTML</div>" & vbLf & vbLf & "<script>alert(1)</script>")
        StringAssert.Contains(html, "<div>生の HTML</div>")
        StringAssert.Contains(html, "<script>alert(1)</script>")
    End Sub

    ''' <summary>空の文書は空の本文。改行が CRLF（Windows のファイル）でも、LF と同じ結果。</summary>
    <TestMethod>
    Public Sub HandlesEmptyAndCrLfInput()
        Assert.AreEqual("", MarkdownConverter.ToHtml(""))
        Dim lf As String = "# 見出し" & vbLf & vbLf & "| a | b |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |" & vbLf & vbLf & "- [x] 済み" & vbLf & "  続き" & vbLf
        Assert.AreEqual(MarkdownConverter.ToHtml(lf), MarkdownConverter.ToHtml(lf.Replace(vbLf, vbCrLf)))
    End Sub

    ''' <summary>構文木を経ても同じ結果。並べて変換しても結果は変わらない。Nothing は使えない。</summary>
    <TestMethod>
    Public Sub ParsesRendersAndRunsInParallel()
        Dim source As String = "# a" & vbLf & vbLf & "| x | y |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |" & vbLf & vbLf & "- [x] t"
        Dim expected As String = MarkdownConverter.ToHtml(source)
        Assert.AreEqual(expected, MarkdownConverter.Render(MarkdownConverter.Parse(source)))
        Dim results As String() = Enumerable.Range(0, 32).AsParallel().Select(Function(i) MarkdownConverter.ToHtml(source)).ToArray()
        Assert.IsTrue(results.All(Function(r) r = expected))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() MarkdownConverter.ToHtml(Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() MarkdownConverter.Render(Nothing))
    End Sub

End Class
