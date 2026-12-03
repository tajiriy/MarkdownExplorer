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

End Class
