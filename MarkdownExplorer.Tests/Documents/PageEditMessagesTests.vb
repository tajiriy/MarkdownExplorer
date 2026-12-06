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
        Dim menu As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""block"":3,""table"":3,""row"":2,""column"":1,""keyboard"":true,""x"":10.5,""y"":20}")
        Assert.AreEqual(3, menu.Block)
        Assert.AreEqual(3, menu.Table)
        Assert.AreEqual(2, menu.Row)
        Assert.AreEqual(1, menu.Column)
        Assert.IsTrue(menu.Keyboard)
        Assert.AreEqual(10.5, menu.X)
        Assert.AreEqual(20.0, menu.Y)
        Dim plain As PageEditMenu = PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""keyboard"":false,""x"":1,""y"":2}")
        Assert.AreEqual(-1, plain.Block)
        Assert.AreEqual(-1, plain.Table)
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""keyboard"":""yes"",""x"":1,""y"":2}"))
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""keyboard"":true,""x"":""1"",""y"":2}"))
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""x"":1,""y"":2}"))
        Assert.IsNull(PageEditMessages.ReadMenu("{""type"":""editmenu"",""token"":""abcd0123"",""keyboard"":true,""x"":NaN,""y"":2}"))
        Dim source As PageEditSource = PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":4,""text"":""> a\n> b""}")
        Assert.AreEqual(4, source.Block)
        Assert.AreEqual("> a" & vbLf & "> b", source.Text)
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""text"":""x""}"))
        Assert.IsNull(PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""abcd0123"",""block"":1,""text"":""" &
                                                        New String("a"c, PageEditMessages.MaxSourceText + 1) & """}"))
        Assert.AreEqual(7, PageEditMessages.ReadSynced("{""type"":""editsynced"",""id"":7}").Value)
        Assert.IsFalse(PageEditMessages.ReadSynced("{""type"":""editsynced"",""id"":0}").HasValue)
        Assert.IsFalse(PageEditMessages.ReadSynced("{""type"":""editsynced""}").HasValue)
    End Sub

End Class
