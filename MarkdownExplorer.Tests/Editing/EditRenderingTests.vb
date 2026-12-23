Imports AngleSharp.Dom
Imports AngleSharp.Html.Parser
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>簡易編集の描き方（ランを包む span と目印。02 §7.7、04 §7.4。M4-49a）。</summary>
<TestClass>
Public Class EditRenderingTests

    Private Const Document As String = "C:\docs\spec.md"

    Private Shared Function Render(source As String) As EditView
        Return EditRendering.Render(source, Document, allowExternalImages:=False)
    End Function

    ''' <summary>表のセルの文字のランには edit-run-cell も付け、セルの &lt;br&gt; はランの span の中に描く（ランの始め・終わりの &lt;br&gt; も。M4-228）。</summary>
    <TestMethod>
    Public Sub MarksCellRuns()
        Dim view As EditView = Render(String.Join(vbLf, {"| a | `c` |", "|---|---|", "| x<br>y | **p**<br>q |", "", "本文"}))
        Dim token As String = view.Map.Token
        Dim cell As String = "<span class=""" & EditRendering.RunClass & " " & EditRendering.CellRunClass & """ data-run=""" & token & ":"
        StringAssert.Contains(view.Html, cell & "0"">a</span>")
        StringAssert.Contains(view.Html, cell & "2"">x<br>y</span>")
        StringAssert.Contains(view.Html, cell & "4""><br>q</span>")
        ' コードのラン・表の外のランには付けない
        StringAssert.Contains(view.Html, "<code><span class=""edit-run"" data-run=""" & token & ":1"">c</span></code>")
        StringAssert.Contains(view.Html, "<span class=""edit-run"" data-run=""" & token & ":5"">本文</span>")
    End Sub

    ''' <summary>HTML には、ブロックの目印とランを包む span が付き、生の HTML に書いた偽の目印は、目印が違う。</summary>
    <TestMethod>
    Public Sub MarksHtml()
        Dim source As String = EditMapTests.Sample & vbLf & vbLf & "<span class=""edit-run"" data-run=""00000000:0"">偽</span>"
        Dim view As EditView = Render(source)
        Dim token As String = view.Map.Token
        Assert.AreEqual(8, token.Length)
        StringAssert.Contains(view.Html, "data-block=""" & token & ":0""")
        StringAssert.Contains(view.Html, "<span class=""edit-run"" data-run=""" & token & ":2"">本文の a*b </span>")
        StringAssert.Contains(view.Html, "<code><span class=""edit-run"" data-run=""" & token & ":5"">code 1</span></code>")
        StringAssert.Contains(view.Html, "<a href=""https://file.mdexplorer.example/")
        ' 画像の alt は包まない
        StringAssert.Contains(view.Html, "alt=""代替""")
        ' 生の HTML に書いた偽の目印は、サニタイズの DOM の上で落ちる（token が違う。M4-287）
        Assert.IsFalse(view.Html.Contains("data-run=""00000000:0"""), view.Html)
        Dim parser As New HtmlParser()
        Dim body As IElement = parser.ParseDocument("<body>" & view.Html & "</body>").Body
        Assert.AreEqual(view.Map.Runs.Count, body.QuerySelectorAll("[data-run^=""" & token & ":""]").Length)
        ' 描くたびに目印が替わる
        Assert.AreNotEqual(token, Render(source).Map.Token)
        ' 目次も持つ
        Assert.AreEqual(1, view.Map.Outline.Count)
    End Sub

    ''' <summary>ランを包む span は、強調・取り消し線・リンク・表のセル・見出しの中で閉じる（外の要素をまたがない）。</summary>
    <TestMethod>
    Public Sub ClosesRunsInsideInlineElements()
        Dim view As EditView = Render("# 題 *x*" & vbLf & vbLf & "a ~~b~~ [c](x.md) `d`" & vbLf & vbLf & "| h |" & vbLf & "|---|" & vbLf & "| e |")
        Dim t As String = view.Map.Token
        Dim run As Func(Of Integer, String, String) = Function(index, text) "<span class=""edit-run"" data-run=""" & t & ":" & index & """>" & text & "</span>"
        Dim mark As Func(Of String, String) = Function(value) "<span class=""edit-break"" data-break=""" & t & ":" & value & """></span>"
        StringAssert.Contains(view.Html, ">" & run(0, "題 ") & "<em>" & run(1, "x") & "</em></h1>")
        StringAssert.Contains(view.Html, "<p data-line=""3"" data-block=""" & t & ":1"">" & mark("1:0") & run(2, "a ") & "<del>" & run(3, "b") & "</del>" & run(4, " ") &
                              "<a href=""https://file.mdexplorer.example/")
        StringAssert.Contains(view.Html, """>" & run(5, "c") & "</a>" & run(6, " ") & "<code>" & run(7, "d") & "</code>" & mark("1:1") & "</p>")
        StringAssert.Contains(view.Html, ">" & run(9, "e").Replace("""edit-run""", """edit-run edit-run-cell""") & "</td>")
    End Sub

    ''' <summary>フロントマターにもブロックの目印が付く（ふつうの変換では付かない）。</summary>
    <TestMethod>
    Public Sub MarksFrontMatter()
        Dim source As String = "---" & vbLf & "title: 見本" & vbLf & "---" & vbLf & "本文"
        Dim view As EditView = Render(source)
        StringAssert.Contains(view.Html, "<details class=""front-matter"" data-block=""" & view.Map.Token & ":0"">")
        Assert.AreEqual(EditBlockKind.FrontMatter, view.Map.Blocks(0).Kind)
        StringAssert.Contains(MarkdownConverter.ToSafeHtml(source, Document, False), "<details class=""front-matter"">")
    End Sub

    ''' <summary>ランを包む span と、行の目印と、ブロックの目印を除くと、ふつうの変換と同じ HTML になる（見た目が同じ）。</summary>
    <TestMethod>
    Public Sub LooksTheSameAsTheView()
        Dim sources As String() = {EditMapTests.Sample, MarkdownConverter.WarmUpSample,
            "- a" & vbLf & "- b" & vbLf & vbLf & "  c" & vbLf & vbLf & "[^1]: 脚注" & vbLf & vbLf & "本文[^1] *強調* ~~消し~~ https://example.com <b>生</b>",
            "![`a` と *b*](i.png) と [`c`](x.md)"}
        For Each source As String In sources
            Dim edit As String = Normalize(Render(source).Html, unwrap:=True)
            Dim view As String = Normalize(MarkdownConverter.ToSafeHtml(source, Document, allowExternalImages:=False), unwrap:=False)
            Assert.AreEqual(view, edit)
        Next
    End Sub

    ''' <summary>HTML を読み直して書き出す（unwrap なら、ランの span を外し、行の目印とブロックの目印を除く）。</summary>
    Private Shared Function Normalize(html As String, unwrap As Boolean) As String
        Dim parser As New HtmlParser()
        Dim body As IElement = parser.ParseDocument("<body>" & html & "</body>").Body
        If unwrap Then
            For Each span As IElement In body.QuerySelectorAll("span." & EditRendering.RunClass).ToList()
                While span.FirstChild IsNot Nothing
                    span.Parent.InsertBefore(span.FirstChild, span)
                End While
                span.Remove()
            Next
            For Each mark As IElement In body.QuerySelectorAll("span." & EditRendering.BreakClass).ToList()
                mark.Remove()
            Next
            For Each element As IElement In body.QuerySelectorAll("[data-block]").ToList()
                element.RemoveAttribute("data-block")
            Next
            body.Normalize()
        End If
        Return body.InnerHtml
    End Function

End Class
