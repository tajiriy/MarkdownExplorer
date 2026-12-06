Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Settings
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

    ''' <summary>テキスト・コード（M2-32）。本文・見出し・添える文は文字列のまま入り、ないもの（Nothing）は空の文字列。番号と位置の保持は本文と同じ。</summary>
    <TestMethod>
    Public Sub BuildsTextMessages()
        Dim text As JObject = JObject.Parse(PageMessages.Text("<script>alert(1)</script>" & vbLf & "2 行目", "javascript", "UTF-8・2 行", "先頭だけ", 5, keepScroll:=True))
        Assert.AreEqual("text", CStr(text("type")))
        Assert.AreEqual("<script>alert(1)</script>" & vbLf & "2 行目", CStr(text("text")))
        Assert.AreEqual("javascript", CStr(text("language")))
        Assert.AreEqual("UTF-8・2 行", CStr(text("info")))
        Assert.AreEqual("先頭だけ", CStr(text("note")))
        Assert.AreEqual(5, CInt(text("sequence")))
        Assert.IsTrue(CBool(text("keepScroll")))
        Dim plain As JObject = JObject.Parse(PageMessages.Text("", Nothing, Nothing, Nothing))
        Assert.AreEqual("", CStr(plain("language")))
        Assert.AreEqual("", CStr(plain("info")))
        Assert.AreEqual("", CStr(plain("note")))
        Assert.IsNull(plain("sequence"))
        Assert.IsNull(plain("keepScroll"))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PageMessages.Text(Nothing, Nothing, Nothing, Nothing))
    End Sub

    ''' <summary>
    ''' 画像（M2-33）。URL は表示中のファイル自体の URL だけを受ける。ページの「読み込めなかった」の知らせは、番号付きの報告として読む。
    ''' </summary>
    <TestMethod>
    Public Sub BuildsImageMessages()
        Dim image As JObject = JObject.Parse(PageMessages.Image("https://view.mdexplorer.example/abc/a.png", "PNG・1 KB", True, 4))
        Assert.AreEqual("image", CStr(image("type")))
        Assert.AreEqual("https://view.mdexplorer.example/abc/a.png", CStr(image("url")))
        Assert.AreEqual("PNG・1 KB", CStr(image("info")))
        Assert.AreEqual(4, CInt(image("sequence")))
        Assert.IsTrue(CBool(image("pixelSize")))
        Dim svg As JObject = JObject.Parse(PageMessages.Image("https://view.mdexplorer.example/abc/a.svg", Nothing, False))
        Assert.AreEqual("", CStr(svg("info")))
        Assert.IsFalse(CBool(svg("pixelSize")))
        Assert.IsNull(svg("sequence"))
        For Each url As String In {Nothing, "", "https://file.mdexplorer.example/C:/a.png", "https://example.com/a.png", "javascript:alert(1)"}
            Assert.ThrowsExactly(Of ArgumentException)(Function() PageMessages.Image(url, "x", True), If(url, "(Nothing)"))
        Next
        Dim failed As PageReport = PageMessages.ReadReport("{""type"":""imagefailed"",""sequence"":4}")
        Assert.AreEqual("imagefailed", failed.Kind)
        Assert.AreEqual(4, failed.Sequence)
        Assert.IsNull(PageMessages.ReadReport("{""type"":""imagefailed""}"), "番号がなければ読まない")
    End Sub

    ''' <summary>フォルダの中身の一覧（M2-36）。項目は文字列のまま入る。</summary>
    <TestMethod>
    Public Sub BuildsFolderMessages()
        Dim entries As New List(Of Core.FileSystem.FileEntry) From {
            New Core.FileSystem.FileEntry("<sub>", IO.FileAttributes.Directory, 0, DateTime.MinValue),
            New Core.FileSystem.FileEntry("a.md", IO.FileAttributes.Archive, 2048, DateTime.MinValue)}
        Dim folder As JObject = JObject.Parse(PageMessages.Folder(Core.Preview.FolderPreview.ListFor("C:\docs", entries), 6))
        Assert.AreEqual("folder", CStr(folder("type")))
        Assert.AreEqual("docs", CStr(folder("name")))
        Assert.AreEqual("2 個の項目（フォルダ 1、ファイル 1）", CStr(folder("info")))
        Assert.AreEqual(6, CInt(folder("sequence")))
        Assert.AreEqual("", CStr(folder("more")))
        Dim items As JArray = DirectCast(folder("items"), JArray)
        Assert.AreEqual(2, items.Count)
        Assert.AreEqual("<sub>", CStr(items(0)("name")))
        Assert.IsTrue(CBool(items(0)("folder")))
        Assert.AreEqual("a.md", CStr(items(1)("name")))
        Assert.IsFalse(CBool(items(1)("folder")))
        Assert.AreEqual("2 KB", CStr(items(1)("size")))
        Assert.IsNull(folder("keepScroll"))
        Assert.IsTrue(CBool(JObject.Parse(PageMessages.Folder(Core.Preview.FolderPreview.ListFor("C:\docs", entries), 7, keepScroll:=True))("keepScroll")))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PageMessages.Folder(Nothing))
    End Sub

    ''' <summary>
    ''' ページの今の見出し（M2-42）。番号は 1 以上の整数、id は空か接頭辞の付いたものだけを受ける（ページは信頼しない）。
    ''' </summary>
    <TestMethod>
    Public Sub ReadsCurrentHeading()
        Dim heading As PageHeading = PageMessages.ReadHeading("{""type"":""heading"",""sequence"":5,""id"":""user-content-節-1""}")
        Assert.AreEqual(5, heading.Sequence)
        Assert.AreEqual("user-content-節-1", heading.Id)
        Assert.AreEqual("", PageMessages.ReadHeading("{""type"":""heading"",""sequence"":5,""id"":""""}").Id, "最初の見出しより上")
        For Each json As String In {"{""type"":""heading"",""sequence"":5,""id"":""toc""}", "{""type"":""heading"",""id"":""user-content-a""}",
                                    "{""type"":""heading"",""sequence"":0,""id"":""user-content-a""}", "{""type"":""heading"",""sequence"":""5"",""id"":""user-content-a""}",
                                    "{""type"":""heading"",""sequence"":5,""id"":1}", "{""type"":""heading"",""sequence"":5}", "{""type"":""painted"",""sequence"":5}",
                                    "{""type"":""heading"",""sequence"":5,""id"":""user-content-" & New String("a"c, 3000) & """}"}
            Assert.IsNull(PageMessages.ReadHeading(json), json.Substring(0, Math.Min(80, json.Length)))
        Next
    End Sub

    ''' <summary>目次のクリックで、見出しへスクロールする（M2-41）。id が空なら作らない。</summary>
    <TestMethod>
    Public Sub BuildsScrollToMessages()
        Dim message As JObject = JObject.Parse(PageMessages.ScrollTo("user-content-節-1"))
        Assert.AreEqual("scrollto", CStr(message("type")))
        Assert.AreEqual("user-content-節-1", CStr(message("id")))
        Assert.ThrowsExactly(Of ArgumentException)(Function() PageMessages.ScrollTo(""))
        Assert.ThrowsExactly(Of ArgumentException)(Function() PageMessages.ScrollTo(Nothing))
    End Sub

    ''' <summary>他の文書の見出しへのリンクで開いたときは、描いた後にスクロールする見出しを送る（M2-40）。位置を保つ描き直しでは送らない。</summary>
    <TestMethod>
    Public Sub CarriesFragmentForLinkedDocuments()
        Assert.AreEqual("見出し-1", CStr(JObject.Parse(PageMessages.Render("<p>a</p>", 3, fragment:="見出し-1"))("fragment")))
        Assert.IsNull(JObject.Parse(PageMessages.Render("<p>a</p>", 3))("fragment"))
        Assert.IsNull(JObject.Parse(PageMessages.Render("<p>a</p>", 3, fragment:=""))("fragment"))
        Assert.IsNull(JObject.Parse(PageMessages.Render("<p>a</p>", 3, keepScroll:=True, fragment:="x"))("fragment"), "位置を保つときは送らない")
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

    ''' <summary>本文に番号を付けられる（M2-19a）。付けないとき（0 以下）は番号の項目を書かない。</summary>
    <TestMethod>
    Public Sub NumbersRenderMessages()
        Dim numbered As JObject = JObject.Parse(PageMessages.Render("<p>a</p>", 7))
        Assert.AreEqual(7, CInt(numbered("sequence")))
        Assert.AreEqual("<p>a</p>", CStr(numbered("html")))
        Assert.IsNull(JObject.Parse(PageMessages.Render("<p>a</p>"))("sequence"))
        Assert.IsNull(JObject.Parse(PageMessages.Render("<p>a</p>", 0))("sequence"))
    End Sub

    ''' <summary>同じ文書の描き直しでは、見えている位置を保つ印を付ける（M2-25）。付けないときは項目を書かない（先頭から出す）。</summary>
    <TestMethod>
    Public Sub MarksScrollKeepingRenders()
        Dim kept As JObject = JObject.Parse(PageMessages.Render("<p>a</p>", 2, keepScroll:=True))
        Assert.IsTrue(CBool(kept("keepScroll")))
        Assert.AreEqual(2, CInt(kept("sequence")))
        Assert.IsNull(JObject.Parse(PageMessages.Render("<p>a</p>", 2))("keepScroll"))
    End Sub

    ''' <summary>ページからの表示の時間の報告を読む（M2-19a）。番号のないもの・種類の違うものは Nothing。時間・数の型の違い・負の値は 0。</summary>
    <TestMethod>
    Public Sub ReadsPageReports()
        Dim painted As PageReport = PageMessages.ReadReport("{""type"":""painted"",""sequence"":3,""pageMs"":12.5,""bodyMs"":4,""mathMs"":1.25}")
        Assert.AreEqual("painted", painted.Kind)
        Assert.AreEqual(3, painted.Sequence)
        Assert.AreEqual(12.5, painted.PageMilliseconds)
        Assert.AreEqual(4.0, painted.BodyMilliseconds)
        Assert.AreEqual(1.25, painted.MathMilliseconds)
        Assert.AreEqual(0, painted.Count)
        Dim diagrams As PageReport = PageMessages.ReadReport("{""type"":""diagrams"",""sequence"":3,""pageMs"":300,""count"":2}")
        Assert.AreEqual("diagrams", diagrams.Kind)
        Assert.AreEqual(2, diagrams.Count)
        ' 型の違い・負の値・大きすぎる数は 0
        Dim odd As PageReport = PageMessages.ReadReport("{""type"":""painted"",""sequence"":1,""pageMs"":""9"",""bodyMs"":-1,""mathMs"":null,""count"":99999999999}")
        Assert.AreEqual(0.0, odd.PageMilliseconds)
        Assert.AreEqual(0.0, odd.BodyMilliseconds)
        Assert.AreEqual(0.0, odd.MathMilliseconds)
        Assert.AreEqual(0, odd.Count)
        ' 有限でない数（JSON の読み取りが受けるなら 0、受けないなら報告ごと捨てる。どちらでも例外にしない）
        Dim huge As PageReport = PageMessages.ReadReport("{""type"":""painted"",""sequence"":1,""pageMs"":1e400}")
        If huge IsNot Nothing Then Assert.AreEqual(0.0, huge.PageMilliseconds)
        ' 番号がない・正でない・整数でない・大きすぎる、種類が違う、形が崩れている
        For Each json As String In {"{""type"":""painted""}", "{""type"":""painted"",""sequence"":0}", "{""type"":""painted"",""sequence"":1.5}",
                                    "{""type"":""painted"",""sequence"":""1""}", "{""type"":""painted"",""sequence"":4294967296}",
                                    "{""type"":""ready"",""sequence"":1}", "{type:", Nothing}
            Assert.IsNull(PageMessages.ReadReport(json), If(json, "(Nothing)"))
        Next
    End Sub

    ''' <summary>リンクのクリックを読む（M2-26）。URL は文字列のときだけ受け、長すぎるものは捨てる。新しいウィンドウの印は真偽値のときだけ受ける。</summary>
    <TestMethod>
    Public Sub ReadsLinks()
        Dim link As PageLink = PageMessages.ReadLink("{""type"":""link"",""href"":""https://e.com/a?b=1#c"",""newWindow"":true}")
        Assert.AreEqual("https://e.com/a?b=1#c", link.Href)
        Assert.IsTrue(link.NewWindow)
        Assert.IsFalse(PageMessages.ReadLink("{""type"":""link"",""href"":""about:invalid""}").NewWindow)
        Assert.IsFalse(PageMessages.ReadLink("{""type"":""link"",""href"":"""",""newWindow"":""true""}").NewWindow, "真偽値でない印は使わない")
        Assert.AreEqual("", PageMessages.ReadLink("{""type"":""link"",""href"":""""}").Href)
        For Each json As String In {"{""type"":""link""}", "{""type"":""link"",""href"":1}", "{""type"":""link"",""href"":{""a"":1}}",
                                    "{""type"":""link"",""href"":""" & New String("a"c, 32769) & """}", "{""type"":""ready"",""href"":""x""}", "{type:", Nothing}
            Assert.IsNull(PageMessages.ReadLink(json), If(json, "(Nothing)").Substring(0, Math.Min(40, If(json, "(Nothing)").Length)))
        Next
    End Sub

    ''' <summary>マウスのサイドボタンを読む（M2-26）。戻るは True、進むは False、それ以外は Nothing。</summary>
    <TestMethod>
    Public Sub ReadsNavigateRequests()
        Assert.AreEqual(True, PageMessages.ReadNavigate("{""type"":""navigate"",""direction"":""back""}"))
        Assert.AreEqual(False, PageMessages.ReadNavigate("{""type"":""navigate"",""direction"":""forward""}"))
        For Each json As String In {"{""type"":""navigate""}", "{""type"":""navigate"",""direction"":""up""}", "{""type"":""navigate"",""direction"":1}",
                                    "{""type"":""link"",""direction"":""back""}", "{type:", Nothing}
            Assert.IsFalse(PageMessages.ReadNavigate(json).HasValue, If(json, "(Nothing)"))
        Next
    End Sub

    ''' <summary>Ctrl + ホイールを読む（M2-45）。拡大は True、縮小は False、それ以外は Nothing。</summary>
    <TestMethod>
    Public Sub ReadsZoomRequests()
        Assert.AreEqual(True, PageMessages.ReadZoom("{""type"":""zoom"",""direction"":""in""}"))
        Assert.AreEqual(False, PageMessages.ReadZoom("{""type"":""zoom"",""direction"":""out""}"))
        For Each json As String In {"{""type"":""zoom""}", "{""type"":""zoom"",""direction"":""up""}", "{""type"":""zoom"",""direction"":-1}",
                                    "{""type"":""navigate"",""direction"":""in""}", "{type:", Nothing}
            Assert.IsFalse(PageMessages.ReadZoom(json).HasValue, If(json, "(Nothing)"))
        Next
    End Sub

    ''' <summary>ページ内検索（M2-47）。本文の文字の要求・一致の強調・移動・消去を送り、返った本文の文字を読む（番号のないもの・型の違うものは受けない）。</summary>
    <TestMethod>
    Public Sub BuildsAndReadsFindMessages()
        Assert.AreEqual("findtext", CStr(JObject.Parse(PageMessages.FindTextRequest())("type")))
        Dim hits As JObject = JObject.Parse(PageMessages.FindHits(4, 120, {New MarkdownExplorer.Core.Search.TextRange(3, 2), New MarkdownExplorer.Core.Search.TextRange(10, 5)}, 1, True))
        Assert.AreEqual("find", CStr(hits("type")))
        Assert.AreEqual(4, CInt(hits("sequence")))
        Assert.AreEqual(120, CInt(hits("length")))
        Assert.AreEqual("[[3,2],[10,5]]", hits("ranges").ToString(Newtonsoft.Json.Formatting.None))
        Assert.AreEqual(1, CInt(hits("index")))
        Assert.IsTrue(CBool(hits("scroll")))
        Dim move As JObject = JObject.Parse(PageMessages.FindMove(4, 2))
        Assert.AreEqual("findmove", CStr(move("type")))
        Assert.AreEqual(2, CInt(move("index")))
        Assert.AreEqual("findclear", CStr(JObject.Parse(PageMessages.FindClear())("type")))
        Dim text As PageFindText = PageMessages.ReadFindText("{""type"":""findtext"",""sequence"":7,""text"":""本文\n二行目""}")
        Assert.AreEqual(7, text.Sequence)
        Assert.AreEqual("本文" & vbLf & "二行目", text.Text)
        For Each json As String In {"{""type"":""findtext"",""sequence"":null,""text"":""a""}", "{""type"":""findtext"",""sequence"":0,""text"":""a""}",
                                    "{""type"":""findtext"",""sequence"":1,""text"":5}", "{""type"":""findtext"",""sequence"":1.5,""text"":""a""}",
                                    "{""type"":""heading"",""sequence"":1,""text"":""a""}", "{type:", Nothing}
            Assert.IsNull(PageMessages.ReadFindText(json), If(json, "(Nothing)"))
        Next
    End Sub

    ''' <summary>今見えている先頭の行を頼み、返った行を読む（M2-54）。番号のないもの・負の行・型の違うものは受けない。</summary>
    <TestMethod>
    Public Sub BuildsAndReadsTopLineMessages()
        Assert.AreEqual("topline", CStr(JObject.Parse(PageMessages.TopLineRequest())("type")))
        Dim top As PageTopLine = PageMessages.ReadTopLine("{""type"":""topline"",""sequence"":3,""line"":42}")
        Assert.AreEqual(3, top.Sequence)
        Assert.AreEqual(42, top.Line)
        Assert.AreEqual(0, PageMessages.ReadTopLine("{""type"":""topline"",""sequence"":3,""line"":0}").Line)
        For Each json As String In {"{""type"":""topline"",""sequence"":null,""line"":1}", "{""type"":""topline"",""sequence"":1,""line"":-1}",
                                    "{""type"":""topline"",""sequence"":1,""line"":""1""}", "{""type"":""topline"",""sequence"":1,""line"":1.5}",
                                    "{""type"":""findtext"",""sequence"":1,""line"":1}", "{type:", Nothing}
            Assert.IsNull(PageMessages.ReadTopLine(json), If(json, "(Nothing)"))
        Next
    End Sub

    ''' <summary>本文のスタイルを送る（M4-14）。読みやすさ重視は readable、GitHub は github。</summary>
    <TestMethod>
    Public Sub BuildsLookMessages()
        Dim message As JObject = JObject.Parse(PageMessages.Look(MarkdownStyle.Readable))
        Assert.AreEqual("look", CStr(message("type")))
        Assert.AreEqual("readable", CStr(message("look")))
        Assert.AreEqual("github", CStr(JObject.Parse(PageMessages.Look(MarkdownStyle.GitHub))("look")))
    End Sub

    ''' <summary>独自 CSS を送る（M2-46）。文字のまま JSON に入れる（Nothing は空にして外す）。</summary>
    <TestMethod>
    Public Sub BuildsStyleMessages()
        Dim message As JObject = JObject.Parse(PageMessages.Style("h1 { content: ""</style>""; }"))
        Assert.AreEqual("style", CStr(message("type")))
        Assert.AreEqual("h1 { content: ""</style>""; }", CStr(message("css")))
        Assert.AreEqual("", CStr(JObject.Parse(PageMessages.Style(Nothing))("css")))
    End Sub

    ''' <summary>PDF 用の CSS と、PDF を作る前の準備を送り、準備の終わりの番号を読む（M4-42）。</summary>
    <TestMethod>
    Public Sub BuildsAndReadsPrintMessages()
        Dim style As JObject = JObject.Parse(PageMessages.PrintStyle("@page { size: 210mm 297mm; }"))
        Assert.AreEqual("printstyle", CStr(style("type")))
        Assert.AreEqual("@page { size: 210mm 297mm; }", CStr(style("css")))
        Assert.AreEqual("", CStr(JObject.Parse(PageMessages.PrintStyle(Nothing))("css")))
        Dim prep As JObject = JObject.Parse(PageMessages.PrintPrep(3, True, False, "仕様 ""v2"""))
        Assert.AreEqual("printprep", CStr(prep("type")))
        Assert.AreEqual(3, CInt(prep("id")))
        Assert.IsTrue(CBool(prep("expandDetails")))
        Assert.IsFalse(CBool(prep("splitImages")))
        Assert.AreEqual("仕様 ""v2""", CStr(prep("title")))
        Assert.AreEqual("", CStr(JObject.Parse(PageMessages.PrintPrep(1, False, True, Nothing))("title")))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageMessages.PrintPrep(0, False, False, ""))
        Assert.AreEqual(7, PageMessages.ReadPrintReady("{""type"":""printready"",""id"":7}").Value)
        Assert.IsFalse(PageMessages.ReadPrintReady("{""type"":""printready"",""id"":0}").HasValue, "0 は受けない")
        Assert.IsFalse(PageMessages.ReadPrintReady("{""type"":""printready"",""id"":2.5}").HasValue, "整数でない")
        Assert.IsFalse(PageMessages.ReadPrintReady("{""type"":""printready"",""id"":""7""}").HasValue, "文字列")
        Assert.IsFalse(PageMessages.ReadPrintReady("{""type"":""printready"",""id"":3000000000}").HasValue, "大きすぎる")
        Assert.IsFalse(PageMessages.ReadPrintReady("{""type"":""printready""}").HasValue, "番号がない")
        Assert.IsFalse(PageMessages.ReadPrintReady("{""type"":""painted"",""id"":7}").HasValue, "種類が違う")
        Assert.IsFalse(PageMessages.ReadPrintReady("not json").HasValue)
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
