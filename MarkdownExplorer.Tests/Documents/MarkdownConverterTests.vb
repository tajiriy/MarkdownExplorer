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
        StringAssert.Contains(html, "<h1>見出し</h1>")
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
