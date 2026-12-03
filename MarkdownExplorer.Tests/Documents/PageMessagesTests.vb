Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Newtonsoft.Json.Linq

''' <summary>ページとホストの間のメッセージ（M2-19）。</summary>
<TestClass>
Public Class PageMessagesTests

    ''' <summary>ホストから送るメッセージは JSON のオブジェクト（本文・知らせの文字は、そのまま文字列として入る）。</summary>
    <TestMethod>
    Public Sub BuildsHostMessages()
        Dim render As JObject = JObject.Parse(PageMessages.Render("<p>本文 ""引用"" </script></p>"))
        Assert.AreEqual("render", CStr(render("type")))
        Assert.AreEqual("<p>本文 ""引用"" </script></p>", CStr(render("html")))
        Dim notice As JObject = JObject.Parse(PageMessages.Notice("読めませんでした" & vbLf & "<b>x</b>"))
        Assert.AreEqual("notice", CStr(notice("type")))
        Assert.AreEqual("読めませんでした" & vbLf & "<b>x</b>", CStr(notice("text")))
        Assert.AreEqual("clear", CStr(JObject.Parse(PageMessages.Clear())("type")))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PageMessages.Render(Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PageMessages.Notice(Nothing))
    End Sub

    ''' <summary>ページからのメッセージの種類を読む。形の崩れたもの・種類が文字列でないものは Nothing（ページは信頼しない）。</summary>
    <TestMethod>
    Public Sub ReadsPageMessageKinds()
        Assert.AreEqual("ready", PageMessages.KindOf("{""type"":""ready""}"))
        Assert.AreEqual("link", PageMessages.KindOf("{""type"":""link"",""href"":""x""}"))
        For Each json As String In {Nothing, "", "  ", "null", """ready""", "[""ready""]", "{}", "{""type"":1}", "{""type"":{""a"":1}}", "{""type"":null}", "{type:", "not json"}
            Assert.IsNull(PageMessages.KindOf(json), If(json, "(Nothing)"))
        Next
    End Sub

    ''' <summary>CSP の違反の報告を、記録の 1 行にする（M2-21）。ページは信頼しないので、長さを区切り、制御文字を除き、型の違う項目は使わない。</summary>
    <TestMethod>
    Public Sub DescribesCspViolations()
        Assert.AreEqual("指令 img-src、止めたもの https://csp-test.invalid/x.png、場所 https://app.mdexplorer.example/app.css:3",
                        PageMessages.DescribeCspViolation("{""type"":""csp"",""directive"":""img-src"",""blocked"":""https://csp-test.invalid/x.png"",""source"":""https://app.mdexplorer.example/app.css"",""line"":3}"))
        Assert.AreEqual("指令 style-src-attr、止めたもの inline", PageMessages.DescribeCspViolation("{""type"":""csp"",""directive"":""style-src-attr"",""blocked"":""inline"",""source"":"""",""line"":0}"))
        ' 項目がない・型が違う
        Assert.AreEqual("指令 (不明)、止めたもの (不明)", PageMessages.DescribeCspViolation("{""type"":""csp""}"))
        Assert.AreEqual("指令 (不明)、止めたもの (不明)、場所 s", PageMessages.DescribeCspViolation("{""type"":""csp"",""directive"":1,""blocked"":{""a"":1},""source"":""s"",""line"":""9""}"))
        Assert.AreEqual("指令 (不明)、止めたもの (不明)、場所 s", PageMessages.DescribeCspViolation("{""type"":""csp"",""source"":""s"",""line"":99999999999999999999999}"))
        Assert.AreEqual("指令 (不明)、止めたもの (不明)、場所 s", PageMessages.DescribeCspViolation("{""type"":""csp"",""source"":""s"",""line"":1.5}"))
        ' 改行などの制御文字は空白にし、長い項目は区切る
        Assert.AreEqual("指令 a b、止めたもの " & New String("x"c, 200) & "…", PageMessages.DescribeCspViolation("{""type"":""csp"",""directive"":""a\nb"",""blocked"":""" & New String("x"c, 500) & """}"))
        ' 種類が違う・形が崩れている
        Assert.IsNull(PageMessages.DescribeCspViolation("{""type"":""ready""}"))
        Assert.IsNull(PageMessages.DescribeCspViolation("{type:"))
        Assert.IsNull(PageMessages.DescribeCspViolation(Nothing))
    End Sub

End Class
