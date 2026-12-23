Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Newtonsoft.Json.Linq

''' <summary>簡易編集のページとホストの間のメッセージ（02 §7.7、04 §7.4。M4-52）。</summary>
<TestClass>
Public Class PageEditMessagesTests

    ''' <summary>本文のメッセージに、目印と行のずれ（位置を保つときだけ）を足す。目印がなければ足さない。</summary>
    <TestMethod>
    Public Sub AddsEditFieldsToRenderMessages()
        Dim shift As LineShift = LineShift.For("a" & vbLf & "b" & vbLf & "c", New TextEdit(2, "b" & vbLf, ""))
        Dim message As JObject = JObject.Parse(PageMessages.Render("<p>x</p>", 3, keepScroll:=True, edit:="abcd0123", shift:=shift))
        Assert.AreEqual("abcd0123", CStr(message("edit")))
        Assert.AreEqual(2, CInt(message("lineShift")("first")))
        Assert.AreEqual(2, CInt(message("lineShift")("last")))
        Assert.AreEqual(2, CInt(message("lineShift")("target")))
        Assert.AreEqual(-1, CInt(message("lineShift")("delta")))
        ' 位置を保たない描き直しには、行のずれを付けない
        Assert.IsNull(JObject.Parse(PageMessages.Render("<p>x</p>", 3, keepScroll:=False, edit:="abcd0123", shift:=shift))("lineShift"))
        ' 閲覧モード
        Dim view As JObject = JObject.Parse(PageMessages.Render("<p>x</p>", 3))
        Assert.IsNull(view("edit"))
        Assert.IsNull(view("lineShift"))
    End Sub

    ''' <summary>ホストからの編集のメッセージ。</summary>
    <TestMethod>
    Public Sub BuildsHostMessages()
        Dim source As JObject = JObject.Parse(PageEditMessages.EditSource("abcd0123", 4, "> 引用" & vbCrLf & "> 2 行目"))
        Assert.AreEqual("editsource", CStr(source("type")))
        Assert.AreEqual(4, CInt(source("block")))
        Assert.AreEqual("> 引用" & vbCrLf & "> 2 行目", CStr(source("text")))
        Dim revert As JObject = JObject.Parse(PageEditMessages.EditRevert("abcd0123", 2, "x"))
        Assert.AreEqual("editrevert", CStr(revert("type")))
        Assert.AreEqual(2, CInt(revert("run")))
        Assert.AreEqual(7, CInt(JObject.Parse(PageEditMessages.EditSync(7))("id")))
        Assert.AreEqual("editcaret", CStr(JObject.Parse(PageEditMessages.EditCaret())("type")))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditMessages.EditSync(0))
        Assert.ThrowsExactly(Of ArgumentException)(Function() PageEditMessages.EditSource("", 0, "x"))
    End Sub

    ''' <summary>日時の形だけの文字（<c>2026-12-23T10:00:05</c>・末尾が Z・<c>/Date(…)/</c>）も、日付にならず文字として読める（M4-285。B-ED-02）。</summary>
    <TestMethod>
    Public Sub ReadsDateLikeTextAsText()
        For Each text As String In {"2026-12-23T10:00:05", "2026-12-23T10:00:05Z", "2026-12-23T10:00:05+09:00", "/Date(1766455205000)/", "2026-12-23 10:00:05", "2026-12-23"}
            Dim quoted As String = """" & text.Replace("/", "\/") & """"
            Dim run As PageEditRun = PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":3,""text"":" & quoted & ",""group"":5}")
            Assert.IsNotNull(run, text)
            Assert.AreEqual(text, run.Text)
            Dim insert As PageEditInsertCommit = PageEditMessages.ReadInsertCommit("{""type"":""editinsertcommit"",""token"":""abcd0123"",""id"":1,""kind"":""paragraph"",""block"":-1,""texts"":[" & quoted & "]}")
            Assert.IsNotNull(insert, text)
            Assert.AreEqual(text, insert.Texts(0))
            Dim row As PageEditInsertCommit = PageEditMessages.ReadInsertCommit("{""type"":""editinsertcommit"",""token"":""abcd0123"",""id"":1,""kind"":""row"",""block"":2,""rows"":[[" & quoted & "]]}")
            Assert.IsNotNull(row, text)
            Assert.AreEqual(text, row.Rows(0)(0))
            Dim link As PageLink = PageMessages.ReadLink("{""type"":""link"",""href"":" & quoted & "}")
            Assert.IsNotNull(link, text)
            Assert.AreEqual(text, link.Href)
        Next
    End Sub

    ''' <summary>読めなかった理由: 上限を超えた文字と、形の崩れと、種類違いを分ける（M4-285 のレビュー）。</summary>
    <TestMethod>
    Public Sub ClassifiesUnreadableRuns()
        Dim run As PageEditRun = Nothing
        Assert.AreEqual(RunReadResult.Read, PageEditMessages.TryReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":1,""text"":""x"",""group"":1}", run))
        Assert.AreEqual("x", run.Text)
        Assert.AreEqual(RunReadResult.TooLong, PageEditMessages.TryReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":1,""text"":""" & New String("a"c, EditSession.MaxRunText + 1) & """,""group"":1}", run))
        Assert.IsNull(run)
        Assert.AreEqual(RunReadResult.Malformed, PageEditMessages.TryReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":-1,""text"":""x"",""group"":1}", run))
        Assert.AreEqual(RunReadResult.Malformed, PageEditMessages.TryReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":1,""text"":5,""group"":1}", run))
        Assert.AreEqual(RunReadResult.NotRun, PageEditMessages.TryReadRun("{""type"":""editstate""}", run))
        Assert.AreEqual(RunReadResult.NotRun, PageEditMessages.TryReadRun("{", run))
    End Sub

    ''' <summary>同じ文字列を続けて読んでも結果は同じ（解析は使い回す）。違う文字列に替われば読み直す。形の崩れたものは Nothing。</summary>
    <TestMethod>
    Public Sub ReusesParseOnlyForTheSameString()
        Dim json As String = "{""type"":""zoom"",""direction"":""in""}"
        Assert.AreEqual("zoom", PageMessages.KindOf(json))
        Assert.IsTrue(PageMessages.ReadZoom(json).Value)
        Dim other As String = "{""type"":""zoom"",""direction"":""out""}"
        Assert.IsFalse(PageMessages.ReadZoom(other).Value)
        Assert.IsTrue(PageMessages.ReadZoom(json).Value)
        Assert.IsNull(PageMessages.KindOf("{"))
        Assert.IsNull(PageMessages.KindOf("[1]"))
        Assert.IsNull(PageMessages.KindOf("null"))
    End Sub

    ''' <summary>ランの文字・直しているもの: 形の崩れたもの・長すぎるもの・負の番号は受けない。</summary>
    <TestMethod>
    Public Sub ReadsRunsAndStates()
        Dim run As PageEditRun = PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":3,""text"":""合計 *1*"",""group"":5}")
        Assert.AreEqual("abcd0123", run.Token)
        Assert.AreEqual(3, run.Run)
        Assert.AreEqual("合計 *1*", run.Text)
        Assert.AreEqual(5, run.Group)
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":-1,""text"":""x"",""group"":1}"))
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":""1"",""text"":""x"",""group"":1}"))
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":1,""text"":5,""group"":1}"))
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":1,""text"":""" & New String("a"c, EditSession.MaxRunText + 1) & """,""group"":1}"))
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editstate""}"))
        ' 小数・大きすぎる番号・長すぎる目印
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":3.0,""text"":""x"",""group"":1}"))
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""abcd0123"",""run"":4294967296,""text"":""x"",""group"":1}"))
        Assert.IsNull(PageEditMessages.ReadRun("{""type"":""editrun"",""token"":""" & New String("a"c, 65) & """,""run"":1,""text"":""x"",""group"":1}"))
        Assert.IsNull(PageEditMessages.ReadRun("not json"))
        Dim editing As PageEditState = PageEditMessages.ReadState("{""type"":""editstate"",""kind"":""run"",""token"":""abcd0123"",""run"":2,""group"":9}")
        Assert.AreEqual(PageEditStateKind.Run, editing.Kind)
        Assert.AreEqual(2, editing.Run)
        Assert.AreEqual(9, editing.Group)
        Dim ended As PageEditState = PageEditMessages.ReadState("{""type"":""editstate"",""kind"":""none"",""token"":""abcd0123"",""run"":2,""group"":9}")
        Assert.AreEqual(PageEditStateKind.None, ended.Kind)
        Assert.AreEqual(2, ended.Run)
        Assert.AreEqual(PageEditStateKind.Source, PageEditMessages.ReadState("{""type"":""editstate"",""kind"":""source"",""token"":""abcd0123""}").Kind)
        Assert.AreEqual(-1, PageEditMessages.ReadState("{""type"":""editstate"",""kind"":""none"",""token"":""abcd0123""}").Run)
        ' ランを直しているのに番号がない・知らない種類
        Assert.IsNull(PageEditMessages.ReadState("{""type"":""editstate"",""kind"":""run"",""token"":""abcd0123""}"))
        Assert.IsNull(PageEditMessages.ReadState("{""type"":""editstate"",""kind"":""other"",""token"":""abcd0123""}"))
    End Sub

    ''' <summary>右クリック・ソースの編集の確定・同期の返事。</summary>
    <TestMethod>
    Public Sub ReadsMenusSourcesAndSyncs()
        Dim menu As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""block"":3,""table"":3,""row"":2,""column"":1,""keyboard"":true,""x"":10.5,""y"":20}")
        Assert.AreEqual(3, menu.Block)
        Assert.AreEqual(3, menu.Table)
        Assert.AreEqual(2, menu.Row)
        Assert.AreEqual(1, menu.Column)
        Assert.IsTrue(menu.Keyboard)
        Assert.AreEqual(10.5, menu.X)
        Assert.AreEqual(20.0, menu.Y)
        Dim plain As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""keyboard"":false,""x"":1,""y"":2}")
        Assert.AreEqual(-1, plain.Block)
        Assert.AreEqual(-1, plain.Table)
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""keyboard"":""yes"",""x"":1,""y"":2}"))
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""keyboard"":true,""x"":""1"",""y"":2}"))
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""x"":1,""y"":2}"))
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""keyboard"":true,""x"":NaN,""y"":2}"))
        Dim source As PageEditSource = PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":4,""text"":""> a\n> b""}")
        Assert.AreEqual(4, source.Block)
        Assert.AreEqual("> a" & vbLf & "> b", source.Text)
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""text"":""x""}"))
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":1,""text"":""" &
                                                        New String("a"c, PageEditMessages.MaxSourceText + 1) & """}"))
        Assert.AreEqual(7, PageEditMessages.ReadSynced("{""type"":""editsynced"",""id"":7}").Value)
        Assert.IsFalse(PageEditMessages.ReadSynced("{""type"":""editsynced"",""id"":0}").HasValue)
        Assert.IsFalse(PageEditMessages.ReadSynced("{""type"":""editsynced""}").HasValue)
        ' 段落の中の右クリック（段落と行の両方があるときだけ。M4-123）
        Dim line As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""block"":5,""paragraph"":5,""line"":1,""keyboard"":false,""x"":1,""y"":2}")
        Assert.AreEqual(5, line.Paragraph)
        Assert.AreEqual(1, line.Line)
        Assert.AreEqual(-1, plain.Paragraph)
        Assert.AreEqual(-1, plain.Line)
        For Each fields As String In {"""paragraph"":5,""line"":-1", """paragraph"":5", """line"":1", """paragraph"":""a"",""line"":1", """paragraph"":5,""line"":1.5"}
            Dim half As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1," & fields & ",""keyboard"":false,""x"":1,""y"":2}")
            Assert.AreEqual(-1, half.Paragraph, fields)
            Assert.AreEqual(-1, half.Line, fields)
        Next
        Assert.IsFalse(source.Insert)
    End Sub

    ''' <summary>
    ''' 右クリックメニューの番号・閉じたこと・閉じる頼み・メニューへ回すキー（M4-239）: 番号は 1 以上の整数だけ。キーは ↑↓←→・Home・End・Enter・Esc・A〜Z だけ。
    ''' </summary>
    <TestMethod>
    Public Sub ReadsMenuIdsDismissesAndKeys()
        Assert.AreEqual(7, PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":7,""keyboard"":false,""x"":1,""y"":2}").Id)
        ' 番号がない・0・負・小数・文字列のメニューは受けない（どのメニューのものか合わせられない）
        For Each id As String In {"", ",""id"":0", ",""id"":-1", ",""id"":1.5", ",""id"":""1"""}
            Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123""" & id & ",""keyboard"":false,""x"":1,""y"":2}"), id)
        Next
        Dim close As JObject = JObject.Parse(PageEditMessages.EditMenuClose(7))
        Assert.AreEqual("editmenuclose", CStr(close("type")))
        Assert.AreEqual(7, CInt(close("id")))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditMessages.EditMenuClose(0))
        ' 閉じる頼み
        Assert.AreEqual(7, PageEditMessages.ReadMenuDismiss("{""type"":""editmenudismiss"",""id"":7}").Value)
        Assert.IsFalse(PageEditMessages.ReadMenuDismiss("{""type"":""editmenudismiss"",""id"":0}").HasValue)
        Assert.IsFalse(PageEditMessages.ReadMenuDismiss("{""type"":""editmenudismiss""}").HasValue)
        Assert.IsFalse(PageEditMessages.ReadMenuDismiss("{""type"":""editmenukey"",""id"":7,""key"":40}").HasValue)
        ' メニューへ回すキー
        Dim down As PageEditMenuKey = PageEditMessages.ReadMenuKey("{""type"":""editmenukey"",""id"":7,""key"":40}")
        Assert.AreEqual(7, down.Id)
        Assert.AreEqual(&H28, down.Key)
        Assert.AreEqual(Asc("E"c), PageEditMessages.ReadMenuKey("{""type"":""editmenukey"",""id"":1,""key"":69}").Key)
        ' メニューのキーでない（Tab・F1・テンキーの 1〔小文字の a と同じ番号〕・Backspace）・番号がない・形が崩れている
        For Each fields As String In {"""id"":1,""key"":9", """id"":1,""key"":112", """id"":1,""key"":97", """id"":1,""key"":8", """key"":40",
                                      """id"":0,""key"":40", """id"":1", """id"":1,""key"":""40""", """id"":1,""key"":-40"}
            Assert.IsNull(PageEditMessages.ReadMenuKey("{""type"":""editmenukey""," & fields & "}"), fields)
        Next
        Assert.IsNull(PageEditMessages.ReadMenuKey("{""type"":""editmenudismiss"",""id"":1,""key"":40}"))
        ' メニューへ回すキーの一覧
        For Each key As Integer In {&HD, &H1B, &H23, &H24, &H25, &H26, &H27, &H28, &H41, &H5A}
            Assert.IsTrue(PageEditMessages.IsMenuKey(key), key.ToString())
        Next
        For Each key As Integer In {0, 8, 9, &H20, &H21, &H22, &H2E, &H30, &H39, &H40, &H5B, &H5D, &H61, &H70, &H79}
            Assert.IsFalse(PageEditMessages.IsMenuKey(key), key.ToString())
        Next
    End Sub

    ''' <summary>右クリック・Ctrl+K のランと選んだ範囲（ランと位置がそろわなければランの外）、ランの外で選んでいるか（M4-231）。</summary>
    <TestMethod>
    Public Sub ReadsSelections()
        Dim menu As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""run"":4,""start"":1,""end"":3,""keyboard"":false,""x"":1,""y"":2}")
        Assert.AreEqual(4, menu.Selection.Run)
        Assert.AreEqual(1, menu.Selection.Start)
        Assert.AreEqual(3, menu.Selection.End)
        Assert.IsFalse(menu.Selection.Selecting)
        Dim outside As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1,""selecting"":true,""keyboard"":false,""x"":1,""y"":2}")
        Assert.AreEqual(-1, outside.Selection.Run)
        Assert.IsTrue(outside.Selection.Selecting)
        Dim link As PageEditLink = PageEditMessages.ReadLink("{""type"":""editlink"",""token"":""abcd0123"",""run"":2,""start"":5,""end"":5}")
        Assert.AreEqual("abcd0123", link.Token)
        Assert.AreEqual(2, link.Selection.Run)
        Assert.AreEqual(5, link.Selection.End)
        For Each fields As String In {"""run"":2,""start"":1", """run"":2,""start"":1,""end"":-1", """run"":""2"",""start"":1,""end"":2", """start"":1,""end"":2"}
            Dim half As PageEditLink = PageEditMessages.ReadLink("{""type"":""editlink"",""token"":""abcd0123""," & fields & "}")
            Assert.AreEqual(-1, half.Selection.Run, fields)
            Assert.IsFalse(half.Selection.Selecting, fields)
        Next
        Assert.IsNull(PageEditMessages.ReadLink("{""type"":""editlink"",""run"":2,""start"":1,""end"":2}"))
        Assert.IsNull(PageEditMessages.ReadLink("{""type"":""editmenu"",""token"":""abcd0123"",""id"":1}"))
    End Sub

    ''' <summary>足す入力欄・図の編集・メニューを閉じた・Markdown を追加のホストからのメッセージ（M4-123）。</summary>
    <TestMethod>
    Public Sub BuildsInsertAndDiagramMessages()
        Dim paragraph As JObject = JObject.Parse(PageEditMessages.EditInsert(PageEditInsert.ForParagraph("abcd0123", 1, -1, True)))
        Assert.AreEqual("editinsert", CStr(paragraph("type")))
        Assert.AreEqual("abcd0123", CStr(paragraph("token")))
        Assert.AreEqual(1, CInt(paragraph("id")))
        Assert.AreEqual("paragraph", CStr(paragraph("kind")))
        Assert.AreEqual(-1, CInt(paragraph("block")))
        Assert.IsTrue(CBool(paragraph("below")))
        Assert.IsNull(paragraph("line"))
        Assert.IsNull(paragraph("aligns"))
        Dim item As JObject = JObject.Parse(PageEditMessages.EditInsert(PageEditInsert.ForItem("abcd0123", 2, 4, False, True)))
        Assert.AreEqual("item", CStr(item("kind")))
        Assert.IsFalse(CBool(item("below")))
        Assert.IsTrue(CBool(item("task")))
        Dim line As JObject = JObject.Parse(PageEditMessages.EditInsert(PageEditInsert.ForLine("abcd0123", 3, 5, 2, False)))
        Assert.AreEqual("line", CStr(line("kind")))
        Assert.AreEqual(5, CInt(line("block")))
        Assert.AreEqual(2, CInt(line("line")))
        Dim row As JObject = JObject.Parse(PageEditMessages.EditInsert(
            PageEditInsert.ForRow("abcd0123", 4, 7, 0, True, {ColumnAlignment.Left, ColumnAlignment.None, ColumnAlignment.Right, ColumnAlignment.Center})))
        Assert.AreEqual("row", CStr(row("kind")))
        Assert.AreEqual(7, CInt(row("block")))
        Assert.AreEqual(0, CInt(row("row")))
        Assert.AreEqual(4, CInt(row("columns")))
        CollectionAssert.AreEqual({"left", "", "right", "center"}, row("aligns").Select(Function(a) CStr(a)).ToArray())
        ' 番号・ブロック・行・列の確かめ
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditInsert.ForParagraph("abcd0123", 0, 0, True))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditInsert.ForParagraph("abcd0123", 1, -2, True))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditInsert.ForItem("abcd0123", 1, -1, True, False))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditInsert.ForLine("abcd0123", 1, 0, -1, True))
        Assert.ThrowsExactly(Of ArgumentException)(Function() PageEditInsert.ForRow("abcd0123", 1, 0, 0, True, Array.Empty(Of ColumnAlignment)()))
        Assert.ThrowsExactly(Of ArgumentException)(Function() PageEditInsert.ForParagraph("", 1, 0, True))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PageEditMessages.EditInsert(Nothing))
        ' 図の編集・メニューを閉じた・Markdown を追加
        Dim diagram As JObject = JObject.Parse(PageEditMessages.EditDiagram("abcd0123", 3, "graph TD" & vbLf & "A-->B"))
        Assert.AreEqual("editdiagram", CStr(diagram("type")))
        Assert.AreEqual(3, CInt(diagram("block")))
        Assert.AreEqual("graph TD" & vbLf & "A-->B", CStr(diagram("text")))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditMessages.EditDiagram("abcd0123", -1, "x"))
        Assert.AreEqual("editmenuclose", CStr(JObject.Parse(PageEditMessages.EditMenuClose(1))("type")))
        Dim insert As JObject = JObject.Parse(PageEditMessages.EditInsertSource("abcd0123", -1, True))
        Assert.AreEqual("editsource", CStr(insert("type")))
        Assert.AreEqual(-1, CInt(insert("block")))
        Assert.AreEqual("", CStr(insert("text")))
        Assert.IsTrue(CBool(insert("insert")("below")))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() PageEditMessages.EditInsertSource("abcd0123", -2, True))
    End Sub

    ''' <summary>足す入力欄の確定: 形・型・上限（1 つの文字・合計・入力欄の数）を確かめ、出した入力欄と合うものだけを受ける（M4-123）。</summary>
    <TestMethod>
    Public Sub ReadsInsertCommits()
        Dim texts As PageEditInsertCommit = PageEditMessages.ReadInsertCommit("{""type"":""editinsertcommit"",""token"":""abcd0123"",""id"":2,""kind"":""paragraph"",""block"":-1,""texts"":[""a"",""b *c*""]}")
        Assert.AreEqual("abcd0123", texts.Token)
        Assert.AreEqual(2, texts.Id)
        Assert.AreEqual(PageInsertKind.Paragraph, texts.Kind)
        Assert.AreEqual(-1, texts.Block)
        CollectionAssert.AreEqual({"a", "b *c*"}, texts.Texts.ToArray())
        Assert.AreEqual(0, texts.Rows.Count)
        Assert.IsTrue(PageEditInsert.ForParagraph("abcd0123", 2, -1, False).Matches(texts))
        Assert.IsFalse(PageEditInsert.ForParagraph("abcd0123", 3, -1, False).Matches(texts))
        Assert.IsFalse(PageEditInsert.ForParagraph("abcd0123", 2, 0, False).Matches(texts))
        Assert.IsFalse(PageEditInsert.ForParagraph("other000", 2, -1, False).Matches(texts))
        Assert.IsFalse(PageEditInsert.ForParagraph("abcd0123", 2, -1, False).Matches(Nothing))
        Dim rows As PageEditInsertCommit = PageEditMessages.ReadInsertCommit("{""type"":""editinsertcommit"",""token"":""abcd0123"",""id"":3,""kind"":""row"",""block"":4,""rows"":[[""1"",""a|b""],[""""]]}")
        Assert.AreEqual(PageInsertKind.Row, rows.Kind)
        Assert.AreEqual(2, rows.Rows.Count)
        CollectionAssert.AreEqual({"1", "a|b"}, rows.Rows(0))
        CollectionAssert.AreEqual({""}, rows.Rows(1))
        Assert.AreEqual(0, rows.Texts.Count)
        Assert.IsTrue(PageEditInsert.ForRow("abcd0123", 3, 4, 1, True, {ColumnAlignment.None, ColumnAlignment.Right}).Matches(rows))
        Assert.IsFalse(PageEditInsert.ForItem("abcd0123", 3, 4, True, False).Matches(rows))
        Assert.AreEqual(0, PageEditMessages.ReadInsertCommit("{""type"":""editinsertcommit"",""token"":""abcd0123"",""id"":1,""kind"":""line"",""block"":0,""texts"":[]}").Texts.Count)
        ' 崩れた形・型の違い
        Dim head As String = "{""type"":""editinsertcommit"",""token"":""abcd0123"",""id"":1,"
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""other"",""block"":0,""texts"":[]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit("{""type"":""editinsertcommit"",""token"":""abcd0123"",""id"":0,""kind"":""line"",""block"":0,""texts"":[]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""item"",""block"":-1,""texts"":[]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":-1,""rows"":[]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""paragraph"",""block"":-2,""texts"":[]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""paragraph"",""block"":2147483648,""texts"":[]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""line"",""block"":0,""rows"":[[""a""]]}"))
        ' 種類に合わない側の並びは使わない
        Dim both As PageEditInsertCommit = PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":0,""texts"":[""x""],""rows"":[[""a""]]}")
        Assert.AreEqual(0, both.Texts.Count)
        Assert.AreEqual(1, both.Rows.Count)
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""paragraph"",""block"":0}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""paragraph"",""block"":0,""texts"":""a""}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""paragraph"",""block"":0,""texts"":[""a"",1]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":0,""texts"":[""a""]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":0,""rows"":[""a""]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":0,""rows"":[[null]]}"))
        ' 上限: 入力欄（行・セル）の数
        Dim many As String = String.Join(",", Enumerable.Repeat("""a""", PageEditMessages.MaxInsertInputs))
        Assert.AreEqual(PageEditMessages.MaxInsertInputs, PageEditMessages.ReadInsertCommit(head & """kind"":""item"",""block"":0,""texts"":[" & many & "]}").Texts.Count)
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""item"",""block"":0,""texts"":[" & many & ",""a""]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":0,""rows"":[[" & many & ",""a""]]}"))
        Dim manyRows As String = String.Join(",", Enumerable.Repeat("[""a""]", PageEditMessages.MaxInsertInputs + 1))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":0,""rows"":[" & manyRows & "]}"))
        ' 上限: 1 つの文字・合計（表は行をまたいで数える）
        Dim full As String = """" & New String("a"c, PageEditMessages.MaxInsertText) & """"
        Assert.IsNotNull(PageEditMessages.ReadInsertCommit(head & """kind"":""line"",""block"":0,""texts"":[" & full & "]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""line"",""block"":0,""texts"":[""" & New String("a"c, PageEditMessages.MaxInsertText + 1) & """]}"))
        Dim count As Integer = PageEditMessages.MaxInsertTotal \ PageEditMessages.MaxInsertText
        Assert.IsNotNull(PageEditMessages.ReadInsertCommit(head & """kind"":""line"",""block"":0,""texts"":[" & String.Join(",", Enumerable.Repeat(full, count)) & "]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""line"",""block"":0,""texts"":[" & String.Join(",", Enumerable.Repeat(full, count)) & ",""a""]}"))
        Assert.IsNull(PageEditMessages.ReadInsertCommit(head & """kind"":""row"",""block"":0,""rows"":[" & String.Join(",", Enumerable.Repeat("[" & full & "]", count)) & ",[""a""]]}"))
    End Sub

    ''' <summary>図の編集の確定・頼みと、Markdown を追加の確定（M4-123）。</summary>
    <TestMethod>
    Public Sub ReadsDiagramAndInsertSourceMessages()
        Dim commit As PageEditDiagram = PageEditMessages.ReadDiagramCommit("{""type"":""editdiagramcommit"",""token"":""abcd0123"",""block"":3,""text"":""graph LR\nA""}")
        Assert.AreEqual("abcd0123", commit.Token)
        Assert.AreEqual(3, commit.Block)
        Assert.AreEqual("graph LR" & vbLf & "A", commit.Text)
        Assert.IsNull(PageEditMessages.ReadDiagramCommit("{""type"":""editdiagramcommit"",""token"":""abcd0123"",""block"":3}"))
        Assert.IsNull(PageEditMessages.ReadDiagramCommit("{""type"":""editdiagramcommit"",""token"":""abcd0123"",""block"":-1,""text"":""x""}"))
        Assert.IsNull(PageEditMessages.ReadDiagramCommit("{""type"":""editdiagramcommit"",""token"":""abcd0123"",""block"":1,""text"":""" &
                                                         New String("a"c, PageEditMessages.MaxSourceText + 1) & """}"))
        Dim open As PageEditDiagram = PageEditMessages.ReadDiagramOpen("{""type"":""editdiagramopen"",""token"":""abcd0123"",""block"":3}")
        Assert.AreEqual(3, open.Block)
        Assert.IsNull(open.Text)
        Assert.IsNull(PageEditMessages.ReadDiagramOpen("{""type"":""editdiagramopen"",""token"":""abcd0123""}"))
        Assert.IsNull(PageEditMessages.ReadDiagramOpen("{""type"":""editdiagramcommit"",""token"":""abcd0123"",""block"":3}"))
        ' Markdown を追加の確定（文書の最後は -1）
        Dim insert As PageEditSource = PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":-1,""text"":""# 見出し"",""insert"":{""below"":true}}")
        Assert.IsTrue(insert.Insert)
        Assert.IsTrue(insert.Below)
        Assert.AreEqual(-1, insert.Block)
        Assert.AreEqual("# 見出し", insert.Text)
        Assert.IsFalse(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":2,""text"":""a"",""insert"":{""below"":false}}").Below)
        ' ソースの編集は -1 を受けない。insert の形が崩れているものも受けない
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":-1,""text"":""a""}"))
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":-1,""text"":""a"",""insert"":true}"))
        ' insert が null のものは、insert のない確定とみなさない（どちらか分からないので受けない）
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":2,""text"":""a"",""insert"":null}"))
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":-1,""text"":""a"",""insert"":{}}"))
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":-2,""text"":""a"",""insert"":{""below"":true}}"))
    End Sub

End Class
