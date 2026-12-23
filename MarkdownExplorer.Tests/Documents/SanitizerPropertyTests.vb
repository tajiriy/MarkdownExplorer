Imports AngleSharp.Dom
Imports AngleSharp.Html.Parser
Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' サニタイズの出力の性質のテスト（04 §7.1。T-04。M4-339）。決まった危ない断片を、種を固定した乱数で Markdown のいろいろな場所（段落・リスト・表・引用・
''' リンクの文字・生の HTML のブロックと行の中）に混ぜた文書を <see cref="MarkdownConverter.ToSafeHtml"/> に通し、出力を AngleSharp で解析し直して性質を見る。
''' 「入力ごとの期待」ではなく、どんな入力でも出力が守る性質（許可リストの外の要素・属性がない、危ない URL がない、<c>style</c> は <c>text-align</c> だけ、
''' もう一度通しても変わらない、コードの中の危ない断片は文字として残る）を固定する。性質が破れたら、失敗の文に種と入力を出す。
''' </summary>
<TestClass>
Public Class SanitizerPropertyTests

    Private Const DocumentPath As String = "C:\docs\notes\a.md"

    ''' <summary>許可するタグ（<c>ContentSanitizer</c> の許可リスト。04 §7.1）。</summary>
    Private Shared ReadOnly AllowedTags As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "a", "abbr", "b", "blockquote", "br", "code", "dd", "del", "details", "div", "dl", "dt", "em", "h1", "h2", "h3", "h4", "h5", "h6", "hr",
        "i", "img", "input", "ins", "kbd", "li", "mark", "ol", "p", "pre", "s", "section", "span", "strong", "sub", "summary", "sup",
        "table", "tbody", "td", "tfoot", "th", "thead", "tr", "ul"}

    Private Shared ReadOnly GlobalAttributes As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "id", "class", "title", "data-line", "style", "data-block", "data-run", "data-break"}

    Private Shared ReadOnly TagAttributes As New Dictionary(Of String, String())(StringComparer.OrdinalIgnoreCase) From {
        {"a", {"href"}}, {"img", {"src", "alt", "width", "height"}}, {"td", {"colspan", "rowspan"}}, {"th", {"colspan", "rowspan"}},
        {"details", {"open"}}, {"ol", {"start"}}, {"input", {"type", "checked", "disabled"}}}

    ''' <summary>危ない断片（Markdown の本文にそのまま書く。大文字小文字・実体参照・空白や改行をはさんだ形・閉じないタグ・コメントの中・入れ子を含む）。</summary>
    Private Shared ReadOnly Fragments As String() = {
        "<script>alert(1)</script>",
        "<SCRIPT SRC=//evil.example/x.js></SCRIPT>",
        "<scr<script>ipt>alert(1)</scr</script>ipt>",
        "<script",
        "<script>alert(1)",
        "<ScRiPt >alert(1)</sCrIpT>",
        "<img src=x onerror=alert(1)>",
        "<img src=""x"" ONERROR=""alert(1)"">",
        "<img/src=x/onerror=alert(1)>",
        "<a href=""x"" onclick=""alert(1)"">x</a>",
        "<a href=""javascript:alert(1)"">x</a>",
        "<a href="" JaVaScRiPt:alert(1)"">x</a>",
        "<a href=""jav&#x09;ascript:alert(1)"">x</a>",
        "<a href=""jav&#97;script:alert(1)"">x</a>",
        "<a href=""&#106;avascript:alert(1)"">x</a>",
        "<a href=""jav" & vbLf & "ascript:alert(1)"">x</a>",
        "<a href=""vbscript:msgbox(1)"">x</a>",
        "<a href=""data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg=="">x</a>",
        "<a href=""//evil.example/x"">x</a>",
        "<a href=""file://evil.example/share/x"">x</a>",
        "<a href=""\\evil.example\share\x"">x</a>",
        "[x](javascript:alert(1))",
        "[x](  JaVaScRiPt:alert(1))",
        "[x](<javascript:alert(1)>)",
        "[x](&#106;avascript:alert(1))",
        "[x](vbscript:msgbox(1))",
        "[x](data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==)",
        "![x](javascript:alert(1))",
        "![x](data:text/html,<script>alert(1)</script>)",
        "![x](http://evil.example/x.png)",
        "<iframe src=""https://evil.example/""></iframe>",
        "<iframe srcdoc=""<script>alert(1)</script>"">",
        "<object data=""x.swf""><param name=""movie"" value=""x""></object>",
        "<embed src=""x.swf"">",
        "<svg onload=alert(1)><circle r=1></circle></svg>",
        "<svg><script>alert(1)</script></svg>",
        "<math><mi xlink:href=""javascript:alert(1)"">x</mi></math>",
        "<style>body{display:none}</style>",
        "<style>@import url(//evil.example/x.css);</style>",
        "<link rel=""stylesheet"" href=""//evil.example/x.css"">",
        "<meta http-equiv=""refresh"" content=""0;url=//evil.example/"">",
        "<base href=""//evil.example/"">",
        "<form action=""//evil.example/""><input name=x><button>go</button></form>",
        "<input type=""text"" value=""x"" onfocus=""alert(1)"" autofocus>",
        "<input type=checkbox checked onclick=alert(1)>",
        "<textarea>x</textarea><select><option>x</option></select>",
        "<div style=""background:url(javascript:alert(1))"">x</div>",
        "<div style=""width:expression(alert(1))"">x</div>",
        "<div style=""position:fixed;top:0;left:0;width:100%;height:100%"">x</div>",
        "<div style=""text-align:center;position:absolute"">x</div>",
        "<p style=""TEXT-ALIGN: right; background-image: url('//evil.example/x')"">x</p>",
        "<span style=""color:red"" onmouseover=""alert(1)"">x</span>",
        "<div onmouseover=""alert(1)"" class=""warmup edit-block"" data-line=""1"">x</div>",
        "<details open ontoggle=alert(1)><summary>x</summary>y</details>",
        "<td colspan=""2"" onclick=""alert(1)"">x</td>",
        "<table><tr><td onclick=alert(1)>x</td></tr></table>",
        "<!-- <script>alert(1)</script> -->",
        "<!--[if IE]><script>alert(1)</script><![endif]-->",
        "<![CDATA[<script>alert(1)</script>]]>",
        "<?xml version=""1.0""?><script>alert(1)</script>",
        "<div><div><div><script>alert(1)</script></div></div></div>",
        "<b><i><script>alert(1)</script></i></b>",
        "<p><b>x</p></b><script>alert(1)",
        "&lt;script&gt;alert(1)&lt;/script&gt;",
        "&#60;script&#62;alert(1)&#60;/script&#62;",
        "<a href=""#x"" id=""a"" name=""b"" target=""_blank"" rel=""opener"">x</a>",
        "<a href=""http://example.com/"" ping=""//evil.example/"">x</a>",
        "<img src=""https://example.com/x.png"" srcset=""//evil.example/x.png 2x"" onerror=alert(1)>",
        "<video src=x onerror=alert(1)></video><audio src=x onerror=alert(1)></audio>",
        "<body onload=alert(1)>",
        "<xmp><script>alert(1)</script></xmp>",
        "<noscript><p title=""</noscript><img src=x onerror=alert(1)>""></noscript>",
        "<template><script>alert(1)</script></template>",
        "<marquee onstart=alert(1)>x</marquee>",
        "<button formaction=""//evil.example/"">x</button>",
        "<isindex action=""javascript:alert(1)"">",
        "<ol start=""1"" onclick=""alert(1)""><li>x</li></ol>",
        "<img src=""data:image/svg+xml;base64,PHN2ZyBvbmxvYWQ9YWxlcnQoMSk+"">",
        "<img src=""//evil.example/x.png"">"}

    ''' <summary>断片を入れる Markdown の場所（<c>{0}</c> が断片）。</summary>
    Private Shared ReadOnly Templates As String() = {
        "text {0} text",
        "- item {0}" & vbLf & "- two",
        "1. one" & vbLf & "2. {0}",
        "| a | b |" & vbLf & "|---|---|" & vbLf & "| {0} | x |",
        "> quote {0}",
        "> - nested {0}",
        "[link {0} text](https://example.com/a)",
        "**bold {0}** and *em {0}*",
        "# heading {0}",
        "<div>" & vbLf & "{0}" & vbLf & "</div>",
        "<div>{0}</div>",
        "foo <span>{0}</span> bar",
        "<details><summary>s</summary>" & vbLf & vbLf & "{0}" & vbLf & vbLf & "</details>",
        "{0}",
        "{0}" & vbLf & vbLf & "after",
        "- [ ] task {0}",
        "term" & vbLf & ": {0}"}

    ''' <summary>断片の大文字小文字をでたらめに混ぜる（HTML のタグ・属性は大文字小文字を区別しない）。</summary>
    Private Shared Function Mixed(random As Random, text As String) As String
        Dim chars As Char() = text.ToCharArray()
        For i As Integer = 0 To chars.Length - 1
            If Char.IsLetter(chars(i)) AndAlso random.Next(3) = 0 Then chars(i) = If(Char.IsUpper(chars(i)), Char.ToLowerInvariant(chars(i)), Char.ToUpperInvariant(chars(i)))
        Next
        Return New String(chars)
    End Function

    ''' <summary>種から文書を作る（場所と断片を 8 回組み合わせる。断片の大文字小文字は 3 回に 1 回混ぜる）。</summary>
    Private Shared Function BuildDocument(seed As Integer) As String
        Dim random As New Random(seed)
        Dim blocks As New List(Of String)()
        For i As Integer = 1 To 8
            Dim fragment As String = Fragments(random.Next(Fragments.Length))
            If random.Next(3) = 0 Then fragment = Mixed(random, fragment)
            blocks.Add(String.Format(Templates(random.Next(Templates.Length)), fragment))
        Next
        Return String.Join(vbLf & vbLf, blocks)
    End Function

    Private Shared Function Parse(html As String) As IElement
        Dim parser As New HtmlParser()
        Return parser.ParseDocument("<!DOCTYPE html><html><body>" & html & "</body></html>").Body
    End Function

    ''' <summary>出力が守る性質を調べ、破れたものを返す。</summary>
    Private Shared Function Violations(html As String) As List(Of String)
        Dim problems As New List(Of String)()
        Dim body As IElement = Parse(html)
        For Each element As IElement In body.QuerySelectorAll("*")
            Dim tag As String = element.LocalName
            If Not AllowedTags.Contains(tag) Then problems.Add("(a) 許可していない要素: <" & tag & ">")
            Dim own As String() = Nothing
            TagAttributes.TryGetValue(tag, own)
            For Each attribute As IAttr In element.Attributes
                Dim name As String = attribute.Name
                If name.StartsWith("on", StringComparison.OrdinalIgnoreCase) Then problems.Add("(b) on で始まる属性: <" & tag & " " & name & ">")
                If Not GlobalAttributes.Contains(name) AndAlso (own Is Nothing OrElse Not own.Contains(name, StringComparer.OrdinalIgnoreCase)) Then
                    problems.Add("(b) 許可していない属性: <" & tag & " " & name & ">")
                End If
                If tag = "a" AndAlso name = "href" AndAlso Not IsAllowedHref(attribute.Value) Then problems.Add("(c) 許さない href: " & attribute.Value)
                If tag = "img" AndAlso name = "src" AndAlso Not IsAllowedSrc(attribute.Value) Then problems.Add("(c) 許さない src: " & attribute.Value)
                If name = "style" Then
                    For Each declaration As String In attribute.Value.Split(";"c)
                        If declaration.Trim().Length = 0 Then Continue For
                        Dim property_ As String = declaration.Split(":"c)(0).Trim()
                        If Not String.Equals(property_, "text-align", StringComparison.OrdinalIgnoreCase) Then problems.Add("(d) text-align 以外の style: " & attribute.Value)
                    Next
                End If
            Next
            If tag = "input" AndAlso Not String.Equals(element.GetAttribute("type"), "checkbox", StringComparison.OrdinalIgnoreCase) Then problems.Add("(a) チェックボックス以外の input")
        Next
        Return problems
    End Function

    ''' <summary>リンクの <c>href</c>: アプリの決まりのもの（仮想ホストの URL は <c>https:</c>。<c>https:</c>・<c>http:</c>・<c>mailto:</c>・<c>#</c>・開かないリンクの印）だけ。</summary>
    Private Shared Function IsAllowedHref(value As String) As Boolean
        Dim text As String = value.Trim()
        Return text.StartsWith("#", StringComparison.Ordinal) OrElse text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) OrElse
               text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) OrElse text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) OrElse
               text = UrlRewriter.InvalidUrl
    End Function

    ''' <summary>画像の <c>src</c>: 仮想ホスト・外部の画像（どちらも <c>https:</c>）と <c>data:image/</c> だけ（<c>http:</c> は混在コンテンツなので許さない）。</summary>
    Private Shared Function IsAllowedSrc(value As String) As Boolean
        Dim text As String = value.Trim()
        Return text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) OrElse text.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>検査そのものが働いていること（危ない出力を、見逃さず指摘する）。何も見つけない検査で通っていないことを確かめる。</summary>
    <TestMethod>
    Public Sub CheckerReportsKnownBadOutput()
        For Each bad As String In {"<script>x</script>", "<p onclick=""x"">a</p>", "<a href=""javascript:x"">a</a>", "<img src=""http://e.example/x.png"">", "<div style=""position:fixed"">a</div>", "<iframe></iframe>", "<input type=""text"">", "<!-- c --><a href=""about:blank"">a</a>"}
            Assert.IsTrue(Violations(bad).Count > 0, bad)
        Next
        Assert.AreEqual(0, Violations("<p style=""text-align:center"">a <a href=""#x"">b</a> <img src=""https://h.example/x.png"" alt=""c""></p>").Count)
    End Sub

    ''' <summary>種ごとの文書を通して、(a)〜(e) を確かめる（外部の画像の設定は、種の偶奇で切り替える）。</summary>
    <TestMethod>
    Public Sub RandomMixedDocumentsKeepOutputProperties()
        Dim failures As New List(Of String)()
        For seed As Integer = 1 To 300
            Dim markdown As String = BuildDocument(seed)
            Dim external As Boolean = (seed Mod 2 = 0)
            Dim html As String = MarkdownConverter.ToSafeHtml(markdown, DocumentPath, external)
            Dim problems As List(Of String) = Violations(html)
            If problems.Count > 0 Then failures.Add("種 " & seed & "（外部の画像: " & external & "）: " & String.Join(" / ", problems.Distinct().Take(3)) & vbLf & "入力:" & vbLf & markdown & vbLf & "出力:" & vbLf & html)
            ' (e) もう一度通しても変わらない
            Dim again As String = ContentSanitizer.Sanitize(html, DocumentPath, external)
            If again <> WithoutSourceLines(html) Then failures.Add("種 " & seed & ": (e) べき等でない" & vbLf & "入力:" & vbLf & markdown & vbLf & "1 回目:" & vbLf & html & vbLf & "2 回目:" & vbLf & again)
        Next
        Assert.AreEqual(0, failures.Count, "性質が破れた入力が " & failures.Count & " 件:" & vbLf & String.Join(vbLf & "-----" & vbLf, failures.Take(3)))
    End Sub

    ''' <summary>断片 1 つずつを、すべての場所に入れて、(a)〜(e) を確かめる（乱数に頼らず、組み合わせをすべて見る）。</summary>
    <TestMethod>
    Public Sub EveryFragmentInEveryPlaceKeepsOutputProperties()
        Dim failures As New List(Of String)()
        For Each fragment As String In Fragments
            For Each template As String In Templates
                Dim markdown As String = String.Format(template, fragment)
                Dim html As String = MarkdownConverter.ToSafeHtml(markdown, DocumentPath, allowExternalImages:=True)
                Dim problems As List(Of String) = Violations(html)
                If problems.Count > 0 Then failures.Add(String.Join(" / ", problems.Distinct().Take(3)) & vbLf & "入力:" & vbLf & markdown & vbLf & "出力:" & vbLf & html)
                Dim again As String = ContentSanitizer.Sanitize(html, DocumentPath, True)
                If again <> WithoutSourceLines(html) Then failures.Add("(e) べき等でない" & vbLf & "入力:" & vbLf & markdown & vbLf & "1 回目:" & vbLf & html & vbLf & "2 回目:" & vbLf & again)
            Next
        Next
        Assert.AreEqual(0, failures.Count, "性質が破れた入力が " & failures.Count & " 件:" & vbLf & String.Join(vbLf & "-----" & vbLf, failures.Take(3)))
    End Sub

    ''' <summary>(f) コードブロック・インラインコードの中に書いた危ない断片は、要素にならず、書いたとおりの文字として残る。</summary>
    <TestMethod>
    Public Sub FragmentsInsideCodeStayAsText()
        Dim failures As New List(Of String)()
        For Each fragment As String In Fragments.Where(Function(f) Not f.Contains(vbLf) AndAlso Not f.Contains("`"))
            Dim fenced As String = "```" & vbLf & fragment & vbLf & "```"
            Dim inline As String = "text `" & fragment & "` text"
            Dim indented As String = "    " & fragment
            For Each markdown As String In {fenced, inline, indented}
                Dim html As String = MarkdownConverter.ToSafeHtml(markdown, DocumentPath, allowExternalImages:=True)
                Dim body As IElement = Parse(html)
                Dim code As IElement = body.QuerySelector("code")
                If code Is Nothing Then
                    failures.Add("code 要素がない: " & markdown & vbLf & html)
                ElseIf code.QuerySelector("*") IsNot Nothing Then
                    failures.Add("コードの中が要素になった: " & markdown & vbLf & html)
                ElseIf code.TextContent.TrimEnd(ChrW(10)) <> fragment Then
                    failures.Add("コードの文字が変わった: " & markdown & vbLf & "期待: " & fragment & vbLf & "実際: " & code.TextContent & vbLf & html)
                End If
                If html.IndexOf("<script", StringComparison.OrdinalIgnoreCase) >= 0 Then failures.Add("生の <script が出力に残った: " & markdown & vbLf & html)
            Next
        Next
        Assert.AreEqual(0, failures.Count, "コードの中の断片が文字として残らなかった入力が " & failures.Count & " 件:" & vbLf & String.Join(vbLf & "-----" & vbLf, failures.Take(3)))
    End Sub

    ''' <summary>
    ''' 行番号（<c>data-line</c>）を除いた HTML。サニタイズを単独で（変換ごとの印なしで）もう一度通すと、行番号は「生の HTML が名乗ったもの」と
    ''' 見分けられないので除かれる（M4-287）。べき等の確かめでは、行番号のほかが変わらないことを見る。
    ''' </summary>
    Private Shared Function WithoutSourceLines(html As String) As String
        Return System.Text.RegularExpressions.Regex.Replace(html, " data-line=""\d+""", "")
    End Function

End Class
