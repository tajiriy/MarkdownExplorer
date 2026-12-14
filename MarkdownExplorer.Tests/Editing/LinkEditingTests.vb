Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>リンクを付ける・リンク先を替える・外す（02 §7.7 の「リンクを設定する」、04 §7.4。07 §1 の 441。M4-230）。</summary>
<TestClass>
Public Class LinkEditingTests

    Private Const Token As String = "abcd0123"

    Private Shared Function MapOf(source As String) As EditMap
        Return EditRendering.Check(source, Token)
    End Function

    Private Shared Function Applied(source As String, attempt As EditAttempt) As String
        Assert.IsNull(attempt.Refusal, attempt.Refusal)
        Assert.IsNotNull(attempt.Edit)
        Dim edit As TextEdit = attempt.Edit
        Assert.AreEqual(source.Substring(edit.Start, edit.Removed.Length), edit.Removed)
        Return source.Substring(0, edit.Start) & edit.Inserted & source.Substring(edit.Start + edit.Removed.Length)
    End Function

    ''' <summary>source の run 番目のランの start〜end をリンクにした結果。</summary>
    Private Shared Function Wrapped(source As String, run As Integer, start As Integer, [end] As Integer, url As String) As String
        Return Applied(source, LinkEditing.Wrap(source, MapOf(source).Runs(run), start, [end], url))
    End Function

    ''' <summary>読み戻したとき、リンクの中のランの文字とリンク先。</summary>
    Private Shared Function Links(source As String) As String()
        Return MapOf(source).Runs.Where(Function(r) r.Link IsNot Nothing).Select(Function(r) r.Text & " → " & r.Link.Url).ToArray()
    End Function

    ''' <summary>ランを含むリンクの範囲・文字の範囲・リンク先・題・参照か。画像・自動リンクの中のランはない。</summary>
    <TestMethod>
    Public Sub MapsLinks()
        Dim source As String = "a [b *c*](http://x.com/a ""t i"") d [e][r] `f` [`g`](h)" & vbLf & vbLf & "[r]: /u"
        Dim map As EditMap = MapOf(source)
        Dim b As EditRun = map.Runs.First(Function(r) r.Text = "b ")
        Dim c As EditRun = map.Runs.First(Function(r) r.Text = "c")
        Assert.IsNotNull(b.Link)
        Assert.AreEqual(b.Link.Start, c.Link.Start)
        Assert.AreEqual("[b *c*](http://x.com/a ""t i"")", source.Substring(b.Link.Start, b.Link.End - b.Link.Start))
        Assert.AreEqual("b *c*", source.Substring(b.Link.LabelStart, b.Link.LabelEnd - b.Link.LabelStart))
        Assert.AreEqual("""t i""", source.Substring(b.Link.TitleStart, b.Link.TitleEnd - b.Link.TitleStart))
        Assert.AreEqual("http://x.com/a", b.Link.Url)
        Assert.IsFalse(b.Link.IsReference)
        Assert.IsTrue(map.Runs.First(Function(r) r.Text = "e").Link.IsReference)
        Assert.IsNull(map.Runs.First(Function(r) r.Text = "f").Link)
        Assert.AreEqual("h", map.Runs.First(Function(r) r.Text = "g").Link.Url)
        Assert.AreEqual(-1, MapOf("[a](u)").Runs(0).Link.TitleStart)
        Assert.IsNull(MapOf("a b").Runs(0).Link)
    End Sub

    ''' <summary>ダイアログを出すか: ランの外・選んでいない・行の中のコード・参照のリンクは出さない。リンクの中なら今のリンク先とリンクの文字。</summary>
    <TestMethod>
    Public Sub DecidesTargets()
        Dim source As String = "x **y** z [b *c*](u) `k` [`g`](h) [e][r]" & vbLf & vbLf & "[r]: /v" & vbLf & vbLf & "| p |" & vbLf & "|---|" & vbLf & "| q<br>s |"
        Dim map As EditMap = MapOf(source)
        Dim index As Func(Of String, Integer) = Function(text) map.Runs.First(Function(r) r.Text = text).Index
        Assert.AreEqual(LinkEditing.OutsideRun, LinkEditing.Target(map, -1, 0, 0, True).Refusal)
        Assert.AreEqual(LinkEditing.NoSelection, LinkEditing.Target(map, -1, 0, 0, False).Refusal)
        Assert.AreEqual(LinkEditing.NoSelection, LinkEditing.Target(map, 0, 1, 1, False).Refusal)
        Dim wrap As EditLinkTarget = LinkEditing.Target(map, 0, 2, 0, False)
        Assert.IsNull(wrap.Refusal)
        Assert.IsFalse(wrap.Editing)
        Assert.AreEqual("x ", wrap.Text)
        ' 範囲はランの文字に収める
        Assert.AreEqual("x ", LinkEditing.Target(map, 0, 0, 99, False).Text)
        Assert.AreEqual(LinkEditing.CodeRefusal, LinkEditing.Target(map, index("k"), 0, 1, False).Refusal)
        Dim edit As EditLinkTarget = LinkEditing.Target(map, index("c"), 0, 0, False)
        Assert.IsNull(edit.Refusal)
        Assert.IsTrue(edit.Editing)
        Assert.AreEqual("u", edit.Url)
        Assert.AreEqual("b c", edit.Text)
        ' リンクの中のコードでは、リンクを編集できる
        Assert.IsTrue(LinkEditing.Target(map, index("g"), 0, 0, False).Editing)
        Assert.AreEqual(LinkEditing.ReferenceRefusal, LinkEditing.Target(map, index("e"), 0, 1, False).Refusal)
        ' 表のセルの改行は、ダイアログでは空白
        Assert.AreEqual("q s", LinkEditing.Target(map, index("q" & vbLf & "s"), 0, 3, False).Text)
    End Sub

    ''' <summary>選んだ文字をリンクにする（記号の \ はそのまま、[ ] に \、直前の ! は \!、最後のエスケープでない \ は \\）。読み戻すと、選んだ文字のリンクになる。</summary>
    <TestMethod>
    Public Sub WrapsSelection()
        Assert.AreEqual("abc [def](http://x.com/)", Wrapped("abc def", 0, 4, 7, "http://x.com/"))
        Assert.AreEqual("[a\*b](u) c", Wrapped("a\*b c", 0, 0, 3, "u"))
        Assert.AreEqual("\![abc](u)", Wrapped("!abc", 0, 1, 4, "u"))
        Assert.AreEqual("\![abc](u)", Wrapped("\!abc", 0, 1, 4, "u"))
        Assert.AreEqual("a [\[b\]](u) c", Wrapped("a [b] c", 0, 2, 5, "u"))
        Assert.AreEqual("[a\\](u) b", Wrapped("a\ b", 0, 0, 2, "u"))
        Assert.AreEqual("*[a](u)b*", Wrapped("*ab*", 0, 0, 1, "u"))
        Assert.AreEqual("# 見出し [x](u)", Wrapped("# 見出し x", 0, 4, 5, "u"))
        ' 表のセル（リンク先の | に \、セルの改行を含めてよい）
        Dim table As String = "| h |" & vbLf & "|---|" & vbLf
        Assert.AreEqual(table & "| a [b](x\|y) |", Wrapped(table & "| a b |", 1, 2, 3, "x|y"))
        Assert.AreEqual(table & "| [a<br>b](u) |", Wrapped(table & "| a<br>b |", 1, 0, 3, "u"))
        ' 読み戻す
        CollectionAssert.AreEqual({"def → http://x.com/"}, Links("abc [def](http://x.com/)"))
        CollectionAssert.AreEqual({"abc → u"}, Links("\![abc](u)"))
        CollectionAssert.AreEqual({"[b] → u"}, Links("a [\[b\]](u) c"))
        CollectionAssert.AreEqual({"a\ → u"}, Links("[a\\](u) b"))
        CollectionAssert.AreEqual({"b → x|y"}, Links(table & "| a [b](x\|y) |"))
        CollectionAssert.AreEqual({"a" & vbLf & "b → u"}, Links(table & "| [a<br>b](u) |"))
        ' 空のリンク先は何もしない。選んでいない・コード・リンクの中は断る
        Dim plain As String = "abc"
        Assert.IsNull(LinkEditing.Wrap(plain, MapOf(plain).Runs(0), 0, 2, "  ").Edit)
        Assert.IsNull(LinkEditing.Wrap(plain, MapOf(plain).Runs(0), 0, 2, "  ").Refusal)
        Assert.AreEqual(LinkEditing.NoSelection, LinkEditing.Wrap(plain, MapOf(plain).Runs(0), 1, 1, "u").Refusal)
        Assert.AreEqual(LinkEditing.CodeRefusal, LinkEditing.Wrap("`c`", MapOf("`c`").Runs(0), 0, 1, "u").Refusal)
        Assert.IsNotNull(LinkEditing.Wrap("[a](u)", MapOf("[a](u)").Runs(0), 0, 1, "v").Refusal)
    End Sub

    ''' <summary>リンク先を替える（題は残す・同じなら何もしない・空なら外す）、外す、参照のリンクは断る。</summary>
    <TestMethod>
    Public Sub ChangesAndRemovesLinks()
        Dim source As String = "x [a **b**](http://old ""t"") y"
        Dim map As EditMap = MapOf(source)
        Dim b As EditRun = map.Runs.First(Function(r) r.Text = "b")
        Assert.AreEqual("x [a **b**](http://new ""t"") y", Applied(source, LinkEditing.Change(source, b, " http://new" & vbCrLf)))
        Assert.IsNull(LinkEditing.Change(source, b, "http://old").Edit)
        Assert.IsNull(LinkEditing.Change(source, b, "http://old").Refusal)
        Assert.AreEqual("x a **b** y", Applied(source, LinkEditing.Change(source, b, "")))
        Assert.AreEqual("x a **b** y", Applied(source, LinkEditing.Unwrap(source, b)))
        ' <…> のリンク先は、エスケープを解いたもので比べる
        Dim angle As String = "[a](<x y>)"
        Assert.IsNull(LinkEditing.Change(angle, MapOf(angle).Runs(0), "x y").Edit)
        Assert.AreEqual("[a](<x z>)", Applied(angle, LinkEditing.Change(angle, MapOf(angle).Runs(0), "x z")))
        ' 参照のリンク
        Dim reference As String = "[a][r]" & vbLf & vbLf & "[r]: /u"
        Assert.AreEqual(LinkEditing.ReferenceRefusal, LinkEditing.Change(reference, MapOf(reference).Runs(0), "v").Refusal)
        Assert.AreEqual(LinkEditing.ReferenceRefusal, LinkEditing.Unwrap(reference, MapOf(reference).Runs(0)).Refusal)
        ' 対応がソースと合わなければ断る
        Assert.IsNotNull(LinkEditing.Unwrap("y" & source, b).Refusal)
    End Sub

    ''' <summary>リンク先の書き方。段落と表のセルの中で読み戻すと、入れたリンク先（前後の空白と改行を除いたもの）になる。</summary>
    <TestMethod>
    Public Sub WritesDestinations()
        Assert.AreEqual("http://x.com/a_\(b\)", LinkEditing.WriteDestination("http://x.com/a_(b)"))
        Assert.AreEqual("<C:\docs\a b.md>", LinkEditing.WriteDestination("C:\docs\a b.md"))
        Assert.AreEqual("..\a\b.md", LinkEditing.WriteDestination("..\a\b.md"))
        Assert.AreEqual("<a\<b\>c>", LinkEditing.WriteDestination("a<b>c"))
        Assert.AreEqual("x\|y", LinkEditing.WriteDestination("x|y"))
        Assert.AreEqual("a\\\(b", LinkEditing.WriteDestination("a\(b"))
        Assert.AreEqual("end\\", LinkEditing.WriteDestination("end\"))
        Assert.AreEqual("&amp;amp;?a=1&b=2", LinkEditing.WriteDestination("&amp;?a=1&b=2"))
        Assert.AreEqual("http://ab", LinkEditing.WriteDestination("  http://a" & vbCrLf & "b " & vbLf))
        Assert.AreEqual("", LinkEditing.WriteDestination(" " & vbCrLf))
        Assert.AreEqual("", LinkEditing.WriteDestination(Nothing))
        Dim urls As String() = {"https://example.com/a_(b)?q=1&r=2#x", "C:\docs\仕様 書.md", "..\a\b.md", "\\server\share\a.md", "\\server\share\b c.md",
                                "a<b>c", "x|y", "a b|c", "a\(b", "a b\(", "end\", "&amp;", "&#123;", "mailto:a@b.c", "file name (1).md", "a\\b", "<x>",
                                ")(", "a`b*c_d[e]", "tab" & vbTab & "x", "日本語のファイル.md"}
        Dim table As String = "| h |" & vbLf & "|---|" & vbLf
        For Each url As String In urls
            Dim destination As String = LinkEditing.WriteDestination(url)
            Dim paragraph As EditMap = MapOf("[t](" & destination & ")")
            Assert.AreEqual(url, paragraph.Runs(0).Link?.Url, "段落: " & destination)
            Dim cell As EditMap = MapOf(table & "| [t](" & destination & ") |")
            Assert.AreEqual(2, cell.Runs.Count, "表: " & destination)
            Assert.AreEqual(url, cell.Runs(1).Link?.Url, "表: " & destination)
        Next
    End Sub

    ''' <summary>EditSession: リンクを付けて元に戻す・替える・外す。目印が合わなければ何もしない。</summary>
    <TestMethod>
    Public Sub AppliesThroughSession()
        Dim source As String = "abc def"
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(MapOf(source))
        Assert.IsNull(session.LinkTargetOf("stale000", 0, 0, 3, False))
        Assert.IsFalse(session.LinkTargetOf(Token, 0, 4, 7, False).Editing)
        Assert.IsNull(session.SetLink("stale000", 0, 4, 7, "u").Edit)
        Assert.IsNotNull(session.SetLink(Token, 0, 4, 7, "http://x").Edit)
        Assert.AreEqual("abc [def](http://x)", session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(source, session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Redo())
        session.SetMap(MapOf(session.Text))
        Dim link As Integer = session.Map.Runs.First(Function(r) r.Link IsNot Nothing).Index
        Assert.IsTrue(session.LinkTargetOf(Token, link, 0, 0, False).Editing)
        Assert.IsNotNull(session.SetLink(Token, link, 0, 0, "http://y").Edit)
        Assert.AreEqual("abc [def](http://y)", session.Text)
        session.SetMap(MapOf(session.Text))
        Assert.IsNotNull(session.RemoveLink(Token, link).Edit)
        Assert.AreEqual("abc def", session.Text)
    End Sub

    ''' <summary>クリップボードの文字は、1 行の http・https・mailto の URL のときだけ初めの値にする。</summary>
    <TestMethod>
    Public Sub TakesUrlsFromClipboard()
        Assert.AreEqual("https://example.com/a?b=1", LinkEditing.UrlFromClipboard("  https://example.com/a?b=1" & vbCrLf))
        Assert.AreEqual("HTTP://X.COM", LinkEditing.UrlFromClipboard("HTTP://X.COM"))
        Assert.AreEqual("mailto:a@b.c", LinkEditing.UrlFromClipboard("mailto:a@b.c"))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard("https://a.com" & vbCrLf & "https://b.com"))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard("https://a.com で"))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard("C:\docs\a.md"))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard("ftp://a.com"))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard("https:"))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard("https://" & New String("a"c, 5000)))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard(" "))
        Assert.AreEqual("", LinkEditing.UrlFromClipboard(Nothing))
    End Sub

End Class
