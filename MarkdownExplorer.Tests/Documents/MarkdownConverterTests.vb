Imports System.Text.RegularExpressions
Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>Markdown の変換（CommonMark + GFM。02 §7.5、M2-09）。</summary>
<TestClass>
Public Class MarkdownConverterTests

    ''' <summary>行番号（data-line。M2-15）を除いた HTML（行番号を見ないテストで、出力の形を比べるため）。</summary>
    Private Shared Function WithoutLines(html As String) As String
        Return Regex.Replace(html, " data-line=""\d+""", "")
    End Function

    ''' <summary>Markdown を HTML にし、行番号を除く。</summary>
    Private Shared Function Converted(source As String) As String
        Return WithoutLines(MarkdownConverter.ToHtml(source))
    End Function

    ''' <summary>CommonMark の基本（見出し・強調・コード・引用・リスト・リンク）。日本語もそのまま出す。</summary>
    <TestMethod>
    Public Sub ConvertsCommonMark()
        Dim html As String = Converted("# 見出し" & vbLf & vbLf & "*強調* と **太字** と `code`" & vbLf & vbLf &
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
        Dim html As String = Converted("| 名前 | 数 |" & vbLf & "|:--|--:|" & vbLf & "| a | 1 |")
        StringAssert.Contains(html, "<table>")
        StringAssert.Contains(html, "<th style=""text-align: left;"">名前</th>")
        StringAssert.Contains(html, "<td style=""text-align: right;"">1</td>")
    End Sub

    ''' <summary>
    ''' 見出しのセルに <c>&lt;!-- nowrap --&gt;</c> を書いた列は、すべての行のセルに cell-nowrap の class を付ける（02 §7.5。07 §1 の 439。M4-226）。
    ''' 空白と大文字・小文字は問わない。コードの中・<c>\&lt;</c>・見出しでない行のコメント・ほかの言葉の入ったコメントは印にしない。
    ''' </summary>
    <TestMethod>
    Public Sub MarksNoWrapColumns()
        Dim source As String = "| 名前 | サーバ<!-- nowrap --> | 備考 |" & vbLf & "|---|:--|---|" & vbLf & "| a | srv-01.example.com | x |" & vbLf &
            "| b | srv-02 |" & vbLf & "| c |"
        Dim html As String = Converted(source)
        StringAssert.Matches(html, New Regex("<th[^>]* class=""cell-nowrap""[^>]*>サーバ<!-- nowrap --></th>"))
        StringAssert.Matches(html, New Regex("<td[^>]* class=""cell-nowrap""[^>]*>srv-01\.example\.com</td>"))
        StringAssert.Matches(html, New Regex("<td[^>]* class=""cell-nowrap""[^>]*>srv-02</td>"))
        ' 見出し・本文の 2 行と、セルが足りない行（Markdig が空のセルを足す）の 4 つ。ほかの列には付けない
        Assert.AreEqual(4, Regex.Matches(html, "cell-nowrap").Count, html)
        StringAssert.Contains(html, "<th>名前</th>")
        StringAssert.Contains(html, "<td>x</td>")
        ' 空白・大文字・小文字・ほかの書式の中
        StringAssert.Contains(Converted("| a<!--NoWrap--> | **b**<!--   nowrap   --> |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |"), "<td class=""cell-nowrap"">2</td>")
        Assert.AreEqual(4, Regex.Matches(Converted("| a<!--NoWrap--> | **b<!-- nowrap -->** |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |"), "cell-nowrap").Count)
        ' 印にならないもの
        For Each header As String In {"| a `<!-- nowrap -->` |", "| a \<!-- nowrap --> |", "| a <!-- nowrap x --> |", "| a <!-- no wrap --> |"}
            Dim other As String = Converted(header & vbLf & "|---|" & vbLf & "| 1 |")
            Assert.IsFalse(other.Contains("cell-nowrap"), header & " → " & other)
        Next
        Assert.IsFalse(Converted("| a |" & vbLf & "|---|" & vbLf & "| 1<!-- nowrap --> |").Contains("cell-nowrap"), "本文の行のコメントは印にしない")
        ' 編集用の変換でも付け、サニタイズの後も class は残る（コメントは消える）
        StringAssert.Contains(MarkdownConverter.Render(MarkdownConverter.Parse(source, forEditing:=True)), "class=""cell-nowrap""")
        Dim safe As String = MarkdownConverter.ToSafeHtml(source, "C:\docs\a.md", allowExternalImages:=False)
        StringAssert.Contains(safe, "cell-nowrap")
        Assert.IsFalse(safe.Contains("<!--"), safe)
    End Sub

    ''' <summary>GFM のタスクリスト・取り消し線・自動リンク。</summary>
    <TestMethod>
    Public Sub ConvertsGfmExtensions()
        Dim tasks As String = Converted("- [x] 済み" & vbLf & "- [ ] まだ")
        StringAssert.Contains(tasks, "type=""checkbox""")
        StringAssert.Contains(tasks, "checked=""checked""")
        StringAssert.Contains(Converted("~~消す~~"), "<del>消す</del>")
        StringAssert.Contains(Converted("www.example.com を見る"), "<a href=""http://www.example.com"">www.example.com</a>")
        StringAssert.Contains(Converted("https://example.com/a を見る"), "<a href=""https://example.com/a"">https://example.com/a</a>")
    End Sub

    ''' <summary>脚注。</summary>
    <TestMethod>
    Public Sub ConvertsFootnotes()
        Dim html As String = Converted("本文[^1]" & vbLf & vbLf & "[^1]: 注の文")
        StringAssert.Contains(html, "class=""footnote-ref""")
        StringAssert.Contains(html, "<div class=""footnotes"">")
        StringAssert.Contains(html, "注の文")
    End Sub

    ''' <summary>絵文字のショートコード（M2-10）。顔文字・知らない名前・コードの中は変換しない。</summary>
    <TestMethod>
    Public Sub ConvertsEmojiShortcodes()
        StringAssert.Contains(Converted("笑顔 :smile: と :+1:"), "笑顔 " & Char.ConvertFromUtf32(&H1F604) & " と " & Char.ConvertFromUtf32(&H1F44D))
        StringAssert.Contains(Converted(":tada: 完了"), Char.ConvertFromUtf32(&H1F389))
        ' 文字に置き換えるだけで、タグ・属性は足さない（サニタイズの前提を広げない）
        Assert.AreEqual("<p>" & Char.ConvertFromUtf32(&H1F604) & "</p>" & vbLf, Converted(":smile:"))
        Dim smiley As String = Converted("顔文字 :) と ;-) と :D")
        StringAssert.Contains(smiley, "顔文字 :) と ;-) と :D")
        StringAssert.Contains(Converted("知らない :not-an-emoji-name: のまま"), ":not-an-emoji-name:")
        StringAssert.Contains(Converted("`:smile:`"), "<code>:smile:</code>")
        StringAssert.Contains(Converted("```" & vbLf & ":smile:" & vbLf & "```"), ":smile:")
    End Sub

    ''' <summary>GitHub 形式のアラート（M2-10a）。5 つの種類（大文字・小文字は区別しない）は、題名を文字だけで出す（SVG のアイコンを付けない）。</summary>
    <TestMethod>
    Public Sub ConvertsAlerts()
        Dim html As String = Converted("> [!NOTE]" & vbLf & "> 注意すること")
        Assert.AreEqual("<div class=""markdown-alert markdown-alert-note"">" & vbLf & "<p class=""markdown-alert-title"">Note</p>" & vbLf & "<p>注意すること</p>" & vbLf & "</div>" & vbLf, html)
        Dim expected As New Dictionary(Of String, String) From {{"TIP", "Tip"}, {"IMPORTANT", "Important"}, {"warning", "Warning"}, {"Caution", "Caution"}}
        For Each pair As KeyValuePair(Of String, String) In expected
            Dim alert As String = Converted("> [!" & pair.Key & "]" & vbLf & "> 本文")
            StringAssert.Contains(alert, "markdown-alert-" & pair.Key.ToLowerInvariant() & """", pair.Key)
            StringAssert.Contains(alert, "<p class=""markdown-alert-title"">" & pair.Value & "</p>", pair.Key)
            Assert.IsFalse(alert.Contains("<svg"), pair.Key)
        Next
    End Sub

    ''' <summary>知らない種類は GitHub と同じく普通の引用のまま（種類の文字も残し、class にしない）。リストの中・普通の引用はアラートにしない。</summary>
    <TestMethod>
    Public Sub KeepsUnknownAlertKindsAsQuotes()
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]" & vbLf & "知らない種類</p>" & vbLf & "</blockquote>" & vbLf,
                        Converted("> [!CUSTOM]" & vbLf & "> 知らない種類"))
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!x"" onclick=""a]</p>" & vbLf & "</blockquote>" & vbLf, Converted("> [!x"" onclick=""a]").Replace("&quot;", """"))
        ' 種類の行だけ・空行を挟む・リストが続く（GitHub と同じく、種類の行は別の段落）
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]</p>" & vbLf & "</blockquote>" & vbLf, Converted("> [!CUSTOM]"))
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]</p>" & vbLf & "<p>本文</p>" & vbLf & "</blockquote>" & vbLf,
                        Converted("> [!CUSTOM]" & vbLf & ">" & vbLf & "> 本文"))
        Assert.AreEqual("<blockquote>" & vbLf & "<p>[!CUSTOM]</p>" & vbLf & "<ul>" & vbLf & "<li>a</li>" & vbLf & "</ul>" & vbLf & "</blockquote>" & vbLf,
                        Converted("> [!CUSTOM]" & vbLf & "> - a"))
        ' 知らない種類の中の、引用の中のアラート（入れ子はアラートにしない）
        Dim inner As String = Converted("> [!CUSTOM]" & vbLf & "> > [!NOTE]" & vbLf & "> > x")
        Assert.IsFalse(inner.Contains("markdown-alert"), inner)
        StringAssert.Contains(inner, "[!CUSTOM]")
        StringAssert.Contains(inner, "[!NOTE]")
        ' 戻した段落の行番号は、種類の行（行番号を付ける M2-15 のため）
        Dim document As Markdig.Syntax.MarkdownDocument = MarkdownConverter.Parse("本文" & vbLf & vbLf & "> [!CUSTOM]" & vbLf & "> - a")
        Dim quote As Markdig.Syntax.QuoteBlock = DirectCast(document(1), Markdig.Syntax.QuoteBlock)
        Assert.AreEqual(2, quote.Line)
        Assert.AreEqual(2, quote(0).Line)
        Assert.AreEqual(3, quote(1).Line)
        Dim nested As String = Converted("- > [!TIP]" & vbLf & "  > 入れ子")
        Assert.IsFalse(nested.Contains("markdown-alert"))
        StringAssert.Contains(nested, "[!TIP]")
        Assert.AreEqual("<blockquote>" & vbLf & "<p>普通の引用</p>" & vbLf & "</blockquote>" & vbLf, Converted("> 普通の引用"))
    End Sub

    ''' <summary>
    ''' 数式（M2-11）。<c>$...$</c> はインライン、<c>$$...$$</c> は別行の数式として、テンプレートの KaTeX が描く要素にする（中身は HTML の
    ''' エスケープだけ）。金額のような <c>$5 and $6</c>、コードの中、<c>\$</c> は数式にしない。
    ''' </summary>
    <TestMethod>
    Public Sub ConvertsMath()
        StringAssert.Contains(Converted("式 $a^2 < b$ です"), "式 <span class=""math"">\(a^2 &lt; b\)</span> です")
        Dim block As String = Converted("$$" & vbLf & "x = \frac{1}{2}" & vbLf & "$$")
        Assert.AreEqual("<div class=""math"">" & vbLf & "\[" & vbLf & "x = \frac{1}{2}" & vbLf & "\]</div>" & vbLf, block)
        Assert.IsFalse(Converted("価格は $5 と $6 です").Contains("class=""math"""))
        Assert.IsFalse(Converted("`$a$` と" & vbLf & vbLf & "```" & vbLf & "$$x$$" & vbLf & "```").Contains("class=""math"""))
        StringAssert.Contains(Converted("\$a\$"), "$a$")
        Assert.IsFalse(Converted("\$a\$").Contains("class=""math"""))
        ' 数式の中の HTML は、要素にならない
        StringAssert.Contains(Converted("$<script>x</script>$"), "\(&lt;script&gt;x&lt;/script&gt;\)")
    End Sub

    ''' <summary>
    ''' Mermaid の図（M2-12）。<c>```mermaid</c> は、テンプレートの Mermaid が描く <c>&lt;pre class="mermaid"&gt;</c> にする（中身はエスケープする）。
    ''' nomnoml（Markdig の図の拡張のもう 1 つ）とほかの言語は、普通のコードのまま。
    ''' </summary>
    <TestMethod>
    Public Sub ConvertsMermaidDiagrams()
        Dim html As String = Converted("```mermaid" & vbLf & "graph TD" & vbLf & "  A[開始]-->B<script>" & vbLf & "```")
        StringAssert.StartsWith(html, "<pre class=""mermaid"">graph TD" & vbLf & "  A[開始]--")
        StringAssert.Contains(html, "&lt;script")
        Assert.IsFalse(html.Contains("<script"))
        Assert.AreEqual("<pre><code class=""language-nomnoml"">[a]-&gt;[b]" & vbLf & "</code></pre>" & vbLf, Converted("```nomnoml" & vbLf & "[a]->[b]" & vbLf & "```"))
        StringAssert.Contains(Converted("```vb" & vbLf & "Dim a As Integer" & vbLf & "```"), "<pre><code class=""language-vb"">")
        ' 続けて変換しても、前の変換の設定が残らない（nomnoml → mermaid → nomnoml。同じ文書に両方があるときも）
        Dim nomnoml As String = "```nomnoml" & vbLf & "[a]" & vbLf & "```"
        Dim mermaid As String = "```mermaid" & vbLf & "graph TD" & vbLf & "```"
        For Each source As String In {nomnoml, mermaid, nomnoml, nomnoml & vbLf & vbLf & mermaid}
            Dim result As String = Converted(source)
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
        Dim html As String = Converted("---" & vbLf & "title: 題名 <b>" & vbLf & "tags: [a, b]" & vbLf & "---" & vbLf & vbLf & "# 本文")
        Assert.AreEqual("<details class=""front-matter"">" & vbLf & "<summary>メタ情報</summary>" & vbLf &
                        "<pre><code class=""language-yaml"">title: 題名 &lt;b&gt;" & vbLf & "tags: [a, b]" & vbLf & "</code></pre>" & vbLf & "</details>" & vbLf &
                        "<h1 id=""user-content-本文"">本文</h1>" & vbLf, html)
        ' 先頭でないものは、区切り線と見出しのまま
        Dim later As String = Converted("本文" & vbLf & vbLf & "---" & vbLf & "a: 1" & vbLf & "---")
        Assert.IsFalse(later.Contains("front-matter"))
        StringAssert.Contains(later, "<hr />")
        ' 閉じていないもの
        Assert.IsFalse(Converted("---" & vbLf & "a: 1" & vbLf & vbLf & "本文").Contains("front-matter"))
        ' 「...」で閉じる形、CRLF（LF と同じ結果）、中身が空、続けて変換しても同じ
        StringAssert.Contains(Converted("---" & vbLf & "a: 1" & vbLf & "..." & vbLf & vbLf & "本文"), "<code class=""language-yaml"">a: 1" & vbLf & "</code>")
        Dim lf As String = "---" & vbLf & "a: 1" & vbLf & "b: 2" & vbLf & "---" & vbLf & "本文"
        Assert.AreEqual(MarkdownConverter.ToHtml(lf), MarkdownConverter.ToHtml(lf.Replace(vbLf, vbCrLf)), "行番号を含めて同じ")
        ' 中身が空のもの（GitHub と同じく何も出さない）。区切り線を 2 本続けただけの「- - -」などは、区切り線のまま
        Assert.AreEqual("<p>本文</p>" & vbLf, Converted("---" & vbLf & "---" & vbLf & "本文"))
        Assert.AreEqual("<p>本文</p>" & vbLf, Converted("---" & vbCrLf & "---" & vbCrLf & vbCrLf & "本文"))
        StringAssert.StartsWith(Converted("- - -" & vbLf & "---" & vbLf & "本文"), "<hr />")
        StringAssert.StartsWith(Converted("本文" & vbLf & vbLf & "---" & vbLf & "---"), "<p>本文</p>")
        StringAssert.Contains(Converted("本文" & vbLf & vbLf & "---" & vbLf & "---"), "<hr />")
        Assert.AreEqual(html, Converted("---" & vbLf & "title: 題名 <b>" & vbLf & "tags: [a, b]" & vbLf & "---" & vbLf & vbLf & "# 本文"))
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
            StringAssert.Contains(Converted(pair.Key), " id=""" & MarkdownConverter.IdPrefix & pair.Value & """", pair.Key)
        Next
        Dim duplicated As String = Converted("## toc" & vbLf & "## toc" & vbLf & "## toc")
        StringAssert.Contains(duplicated, "id=""user-content-toc""")
        StringAssert.Contains(duplicated, "id=""user-content-toc-1""")
        StringAssert.Contains(duplicated, "id=""user-content-toc-2""")
        StringAssert.Contains(Converted("見出し" & vbLf & "===" & vbLf & vbLf & "> ## 引用の中" & vbLf & vbLf & "- ## リストの中"), "id=""user-content-リストの中""")
        StringAssert.Contains(Converted("> ## 引用の中"), "id=""user-content-引用の中""")
        StringAssert.Contains(Converted("見出し" & vbLf & "==="), "<h1 id=""user-content-見出し"">")
        ' github-slugger と同じ結果になる境界: 結合文字（結合文字の濁点・タイ語の母音記号）と数字（Ⅻ・①）は残す、連続する空白は「-」を重ねる、
        ' 絵文字・全角の空白は除く、数式は中身の文字を使う、記号だけの見出しは空（重複は -1）
        Dim nfd As String = "か" & ChrW(&H3099) & "ぎ"
        Dim thai As String = ChrW(&HE01) & ChrW(&HE34) & "x"
        Dim edges As New Dictionary(Of String, String) From {
            {"## " & nfd, nfd}, {"## " & thai, thai}, {"## Ⅻ ①", "ⅻ-①"}, {"## a  b", "a--b"}, {"## a -- b", "a----b"}, {"## :smile: 笑", "-笑"},
            {"## ＡＢＣ　全角", "ａｂｃ全角"}, {"## 式 $x^2$", "式-x2"}, {"## A.B/C\D", "abcd"}, {"## !!!", ""}}
        For Each pair As KeyValuePair(Of String, String) In edges
            StringAssert.Contains(Converted(pair.Key), " id=""" & MarkdownConverter.IdPrefix & pair.Value & """", pair.Key)
        Next
        Dim empties As String = Converted("## !!!" & vbLf & "## ???" & vbLf & "#")
        StringAssert.Contains(empties, "<h2 id=""user-content-"">!!!</h2>")
        StringAssert.Contains(empties, "<h2 id=""user-content--1"">???</h2>")
        StringAssert.Contains(empties, "<h1 id=""user-content--2""></h1>")
        ' 重複の番号は、作った結果が既にあれば進める（github-slugger と同じ）
        Dim numbered As String = Converted("## a-1" & vbLf & "## a" & vbLf & "## a")
        StringAssert.Contains(numbered, "<h2 id=""user-content-a-1"">a-1</h2>")
        StringAssert.Contains(numbered, "<h2 id=""user-content-a"">a</h2>")
        StringAssert.Contains(numbered, "<h2 id=""user-content-a-2"">a</h2>")
        ' 接頭辞のない id は出さない。GitHub にない「[見出し]」の自動リンク（Markdig の見出し ID の拡張の AutoLink）は作らない
        Dim html As String = Converted("## Hello" & vbLf & vbLf & "[Hello] を見る")
        Assert.IsFalse(html.Contains("id=""hello"""))
        StringAssert.Contains(html, "<p>[Hello] を見る</p>")
    End Sub

    ''' <summary>
    ''' ブロック要素にソースの行番号（data-line。1 から数える）を付ける（M2-15）。フロントマターの後も、ソースの行で数える。改行が CRLF でも同じ。
    ''' 詰めたリストの中の段落・生の HTML には付かない（外側の要素の行番号を使う）。
    ''' </summary>
    <TestMethod>
    Public Sub AddsSourceLines()
        Dim source As String = String.Join(vbLf, {
            "---", "a: 1", "---", "# 見出し", "", "段落", "二行目", "", "- a", "- b", "", "> 引用", "", "```vb", "Dim a", "```", "",
            "| a |", "|---|", "| 1 |", "", "---", "", "$$", "x", "$$", "", "> [!NOTE]", "> 注意", "", "<div>生</div>", "", "末尾"})
        Dim html As String = MarkdownConverter.ToHtml(source)
        For Each expected As String In {
            "<h1 id=""user-content-見出し"" data-line=""4"">", "<p data-line=""6"">段落", "<ul data-line=""9"">", "<li data-line=""9"">a</li>",
            "<li data-line=""10"">b</li>", "<blockquote data-line=""12"">", "<code class=""language-vb"" data-line=""14"">", "<table data-line=""18"">",
            "<hr data-line=""22"" />", "<div class=""math"" data-line=""24"">", "<div class=""markdown-alert markdown-alert-note"" data-line=""28"">",
            "<p data-line=""28"">注意</p>", "<div>生</div>", "<p data-line=""33"">末尾</p>"}
            StringAssert.Contains(html, expected)
        Next
        Assert.AreEqual(html, MarkdownConverter.ToHtml(source.Replace(vbLf, vbCrLf)))
        ' 脚注: 本文の段落・脚注の中の段落は、その行。後から足される脚注のまとまり（div.footnotes）には付けない（ソースの行がない）
        Dim footnotes As String = MarkdownConverter.ToHtml("本文[^1]" & vbLf & vbLf & "[^1]: 注")
        StringAssert.Contains(footnotes, "<p data-line=""1"">本文")
        StringAssert.Contains(footnotes, "<p data-line=""3"">注")
        StringAssert.Contains(footnotes, "<div class=""footnotes"">")
        ' 知らない種類のアラートを戻した引用（M2-10a）にも、種類の行の行番号
        StringAssert.Contains(MarkdownConverter.ToHtml("本文" & vbLf & vbLf & "> [!CUSTOM]" & vbLf & "> - a"), "<blockquote data-line=""3"">" & vbLf & "<p data-line=""3"">[!CUSTOM]</p>")
    End Sub

    ''' <summary>
    ''' 改行の扱い（M2-18。05 §3 の Q9）: 既定は CommonMark 準拠（ただの改行は空白として続け、行末の半角スペース 2 つ・バックスラッシュで改行）。
    ''' 設定で「改行をそのまま改行」にすると、ただの改行も改行にする。コードの中の改行は、どちらでも変わらない。
    ''' </summary>
    <TestMethod>
    Public Sub FollowsTheLineBreakSetting()
        Dim source As String = "一行目" & vbLf & "二行目  " & vbLf & "三行目\" & vbLf & "四行目" & vbLf & vbLf & "```" & vbLf & "a" & vbLf & "b" & vbLf & "```"
        Dim commonMark As String = WithoutLines(MarkdownConverter.Render(MarkdownConverter.Parse(source)))
        StringAssert.Contains(commonMark, "<p>一行目" & vbLf & "二行目<br />" & vbLf & "三行目<br />" & vbLf & "四行目</p>")
        Dim hard As String = WithoutLines(MarkdownConverter.Render(MarkdownConverter.Parse(source), hardLineBreaks:=True))
        StringAssert.Contains(hard, "<p>一行目<br />" & vbLf & "二行目<br />" & vbLf & "三行目<br />" & vbLf & "四行目</p>")
        StringAssert.Contains(hard, "<code>a" & vbLf & "b" & vbLf & "</code>")
        Assert.AreEqual(commonMark, WithoutLines(MarkdownConverter.ToHtml(source, "C:\docs\a.md")))
        StringAssert.Contains(MarkdownConverter.ToSafeHtml("a" & vbLf & "b", "C:\docs\a.md", False, hardLineBreaks:=True), "a<br>" & vbLf & "b")
        StringAssert.Contains(MarkdownConverter.ToSafeHtml("a" & vbLf & "b", "C:\docs\a.md", False), "a" & vbLf & "b")
        ' 見出しの ID は、改行の設定で変わらない（2 行の Setext 見出しでも。#見出し のリンクが設定で切れない）。改行は空白ではないので除く
        ' （github-slugger も半角の空白だけを「-」にする）
        Dim setext As Markdig.Syntax.MarkdownDocument = MarkdownConverter.Parse("Foo" & vbLf & "bar" & vbLf & "===")
        Dim soft As String = MarkdownConverter.Render(setext)
        Dim hardHeading As String = MarkdownConverter.Render(setext, hardLineBreaks:=True)
        StringAssert.Contains(soft, "<h1 id=""user-content-foobar""")
        StringAssert.Contains(hardHeading, "<h1 id=""user-content-foobar""")
        StringAssert.Contains(hardHeading, "Foo<br />")
    End Sub

    ''' <summary>生の HTML はそのまま出す（変換では消さない。表示の前のサニタイズ〔M2-17〕で除く）。</summary>
    <TestMethod>
    Public Sub KeepsRawHtmlForTheSanitizer()
        Dim html As String = Converted("<div>生の HTML</div>" & vbLf & vbLf & "<script>alert(1)</script>")
        StringAssert.Contains(html, "<div>生の HTML</div>")
        StringAssert.Contains(html, "<script>alert(1)</script>")
    End Sub

    ''' <summary>空の文書は空の本文。改行が CRLF（Windows のファイル）でも、LF と同じ結果。</summary>
    <TestMethod>
    Public Sub HandlesEmptyAndCrLfInput()
        Assert.AreEqual("", Converted(""))
        Dim lf As String = "# 見出し" & vbLf & vbLf & "| a | b |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |" & vbLf & vbLf & "- [x] 済み" & vbLf & "  続き" & vbLf
        Assert.AreEqual(MarkdownConverter.ToHtml(lf), MarkdownConverter.ToHtml(lf.Replace(vbLf, vbCrLf)), "行番号を含めて同じ")
    End Sub

    ''' <summary>構文木を経ても同じ結果。並べて変換しても結果は変わらない。Nothing は使えない。</summary>
    <TestMethod>
    Public Sub ParsesRendersAndRunsInParallel()
        Dim source As String = "# a" & vbLf & vbLf & "| x | y |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |" & vbLf & vbLf & "- [x] t"
        Dim expected As String = Converted(source)
        Assert.AreEqual(expected, WithoutLines(MarkdownConverter.Render(MarkdownConverter.Parse(source))))
        Dim results As String() = Enumerable.Range(0, 32).AsParallel().Select(Function(i) Converted(source)).ToArray()
        Assert.IsTrue(results.All(Function(r) r = expected))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() MarkdownConverter.ToHtml(Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() MarkdownConverter.Render(Nothing))
    End Sub

    ''' <summary>空打ち（M2-19a）。見本は変換・書き換え・サニタイズの主な経路を通り、例外にならない。</summary>
    <TestMethod>
    Public Sub WarmUpSampleCoversMainPaths()
        MarkdownConverter.WarmUp()
        Dim html As String = MarkdownConverter.ToSafeHtml(MarkdownConverter.WarmUpSample, Nothing, allowExternalImages:=False)
        For Each expected As String In {"front-matter", "<h1", "<strong>", "<del>", "<code>", "https://example.com/", Char.ConvertFromUtf32(&H1F604), "footnote-ref",
                                        "<table", "type=""checkbox""", "markdown-alert-note", "<span class=""math""", "<div class=""math""", "<pre class=""mermaid""",
                                        "language-vb", "<details>", "text-align: center"}
            StringAssert.Contains(html, expected)
        Next
    End Sub

    ''' <summary>
    ''' 目次（M2-41）。H1〜H4 を文書の順に、見出しの文字（書式を除いたもの）・本文の id・行で返す。引用の中の見出しも含む。H5 以下は含めない。
    ''' </summary>
    <TestMethod>
    Public Sub ExtractsOutline()
        Dim source As String = String.Join(vbLf, {"# 文書", "", "## **太字** と `code`", "", "#### 深い", "", "##### 外す", "", "> ## 引用の中", "", "## 文書"})
        Dim outline As List(Of OutlineItem) = MarkdownConverter.Outline(MarkdownConverter.Parse(source))
        Assert.AreEqual(5, outline.Count)
        Assert.AreEqual(1, outline(0).Level)
        Assert.AreEqual("文書", outline(0).Text)
        Assert.AreEqual(MarkdownConverter.IdPrefix & "文書", outline(0).Id)
        Assert.AreEqual(1, outline(0).Line)
        Assert.AreEqual("太字 と code", outline(1).Text)
        Assert.AreEqual(3, outline(1).Line)
        Assert.AreEqual(4, outline(2).Level)
        Assert.AreEqual("引用の中", outline(3).Text)
        Assert.AreEqual(MarkdownConverter.IdPrefix & "文書-1", outline(4).Id, "同じ見出しは本文と同じく -1 を付ける")
        Assert.AreEqual(4, MarkdownConverter.Outline(MarkdownConverter.Parse(source), maxLevel:=2).Count, "段の上限（H3 以下を外す）")
        ' ToSafeDocument は、ToSafeHtml と同じ本文と、目次を返す
        Dim safe As SafeDocument = MarkdownConverter.ToSafeDocument(source, "C:\docs\a.md", allowExternalImages:=False)
        Assert.AreEqual(MarkdownConverter.ToSafeHtml(source, "C:\docs\a.md", allowExternalImages:=False), safe.Html)
        Assert.AreEqual(5, safe.Outline.Count)
        StringAssert.Contains(safe.Html, "id=""" & outline(1).Id & """")
        ' 見出しのない文書は空。Setext 形式の見出しも含む。文字のない見出しは空の文字
        Assert.AreEqual(0, MarkdownConverter.Outline(MarkdownConverter.Parse("本文だけ")).Count)
        Dim setext As List(Of OutlineItem) = MarkdownConverter.Outline(MarkdownConverter.Parse("題名" & vbLf & "===" & vbLf & vbLf & "副題" & vbLf & "---" & vbLf & vbLf & "#"))
        Assert.AreEqual(3, setext.Count)
        Assert.AreEqual(1, setext(0).Level)
        Assert.AreEqual("題名", setext(0).Text)
        Assert.AreEqual(2, setext(1).Level)
        Assert.AreEqual("", setext(2).Text)
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() MarkdownConverter.Outline(Nothing))
    End Sub

    ''' <summary>
    ''' トップレベルのブロックのまとまりごとの HTML（M2-39）。決めた数を超えたところで区切り、つなぐと全体を一度に描いたものと同じになる。
    ''' </summary>
    <TestMethod>
    Public Sub RendersChunksThatJoinToTheWholeDocument()
        Dim source As String = String.Join(vbLf & vbLf, Enumerable.Range(1, 12).Select(Function(n) "段落 " & n.ToString()))
        Dim chunks As List(Of String) = MarkdownConverter.RenderChunks(MarkdownConverter.Parse(source), blocksPerChunk:=5)
        Assert.AreEqual(3, chunks.Count, "5・5・2 個")
        Assert.AreEqual(MarkdownConverter.Render(MarkdownConverter.Parse(source)), String.Concat(chunks))
        Assert.AreEqual(1, MarkdownConverter.RenderChunks(MarkdownConverter.Parse("")).Count, "空でも 1 つ")
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() MarkdownConverter.RenderChunks(MarkdownConverter.Parse("a"), blocksPerChunk:=0))
    End Sub

    ''' <summary>生の HTML で開いたタグが後のブロックで閉じるまでは、区切らない（<c>&lt;details&gt;</c> の中の Markdown など）。</summary>
    <TestMethod>
    Public Sub DoesNotSplitInsideOpenRawHtml()
        Dim inside As String = String.Join(vbLf & vbLf, Enumerable.Range(1, 6).Select(Function(n) "中の段落 " & n.ToString()))
        Dim after As String = String.Join(vbLf & vbLf, Enumerable.Range(1, 3).Select(Function(n) "後の段落 " & n.ToString()))
        Dim source As String = "<details>" & vbLf & "<summary>見出し</summary>" & vbLf & vbLf & inside & vbLf & vbLf & "</details>" & vbLf & vbLf & after
        Dim chunks As List(Of String) = MarkdownConverter.RenderChunks(MarkdownConverter.Parse(source), blocksPerChunk:=2)
        Dim opening As String = chunks.First(Function(chunk) chunk.Contains("<details>"))
        StringAssert.Contains(opening, "</details>", "開いた details と同じまとまりで閉じる")
        Assert.IsTrue(chunks.Count >= 2, "閉じた後は区切る")
        ' 中身のない要素・自分で閉じたタグ・コメントは、開いたままとみなさない
        Dim voids As String = "<div><img src=""a.png""><br><hr/><!-- <div> --></div>" & vbLf & vbLf & String.Join(vbLf & vbLf, Enumerable.Range(1, 4).Select(Function(n) "段落 " & n.ToString()))
        Assert.IsTrue(MarkdownConverter.RenderChunks(MarkdownConverter.Parse(voids), blocksPerChunk:=2).Count >= 2)
        ' 閉じタグを省ける要素（p・li など）を閉じずに書いても、以降を区切れる
        Dim unclosed As String = "<p>閉じない段落" & vbLf & vbLf & String.Join(vbLf & vbLf, Enumerable.Range(1, 6).Select(Function(n) "段落 " & n.ToString()))
        Assert.IsTrue(MarkdownConverter.RenderChunks(MarkdownConverter.Parse(unclosed), blocksPerChunk:=2).Count >= 3)
    End Sub

    ''' <summary>大きい文書（ブロックがまとまりの数を超える）を、まとまりごとにサニタイズしても、全体を一度にサニタイズしたものと同じになる（M2-39）。</summary>
    <TestMethod>
    Public Sub SanitizesLargeDocumentsInChunks()
        Dim path As String = "C:\docs\big.md"
        Dim source As String = "<details>" & vbLf & vbLf & "折りたたみ" & vbLf & vbLf & "</details>" & vbLf & vbLf &
            String.Join(vbLf & vbLf, Enumerable.Range(1, MarkdownConverter.BlocksPerChunk * 2 + 100).Select(Function(n) "## 節 " & n.ToString() & vbLf & vbLf & "本文 [リンク](a.md) <script>alert(1)</script>"))
        Dim expected As String = ContentSanitizer.Sanitize(MarkdownConverter.ToHtml(source, path), path, False)
        ' 印を渡さない Sanitize は data-line を除くので、行番号を除いて比べる（行番号の出方は ReservedClassesTests が見る）
        Dim actual As String = WithoutLines(MarkdownConverter.ToSafeHtml(source, path, allowExternalImages:=False))
        Assert.AreEqual(expected, actual)
        Assert.IsFalse(actual.Contains("<script"), "スクリプトは除く")
    End Sub

End Class
