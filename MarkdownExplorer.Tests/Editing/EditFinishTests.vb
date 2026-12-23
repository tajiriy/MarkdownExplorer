Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>文字の編集を終えたとき（空のランの外側の記号を消す・変換し直して比べる。02 §7.7、04 §7.4。M4-50b）。</summary>
<TestClass>
Public Class EditFinishTests

    Private Const Token As String = "abcd0123"

    Private Shared Function Start(source As String) As EditSession
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Return session
    End Function

    ''' <summary>強調・リンク・コードの中をすべて消したら、その記号も消し、1 回の元に戻すで文字と記号が戻る。</summary>
    <TestMethod>
    Public Sub RemovesMarksOfEmptiedRuns()
        Dim cases As New List(Of Tuple(Of String, Integer, String)) From {
            Tuple.Create("a **b** c", 1, "a  c"),
            Tuple.Create("[x](y.md) z", 0, " z"),
            Tuple.Create("a `x` b", 1, "a  b"),
            Tuple.Create("**[a](x)**", 0, ""),
            Tuple.Create("~~消し~~", 0, "")}
        For Each item As Tuple(Of String, Integer, String) In cases
            Dim session As EditSession = Start(item.Item1)
            Assert.AreEqual(RunEditOutcome.Applied, session.ApplyRunText(Token, item.Item2, "", 1).Outcome, item.Item1)
            Assert.IsTrue(session.FinishRun(Token, item.Item2), item.Item1)
            Assert.AreEqual(item.Item3, session.Text, item.Item1)
            Assert.IsNull(session.Map)
            Assert.AreEqual(HistoryOutcome.Applied, session.Undo(), item.Item1)
            Assert.AreEqual(item.Item1, session.Text, item.Item1)
            Assert.IsFalse(session.IsDirty, item.Item1)
        Next
    End Sub

    ''' <summary>空でないラン・包む記号のないランは、何もしない（打った分のまとめだけを終える）。</summary>
    <TestMethod>
    Public Sub KeepsOtherRuns()
        Dim session As EditSession = Start("abc **d**")
        session.ApplyRunText(Token, 0, "", 1)
        Assert.IsFalse(session.FinishRun(Token, 0))
        Assert.AreEqual("**d**", session.Text)
        Assert.IsNotNull(session.Map)
        ' まとめを終えたので、同じ番号でも次の打鍵は別の組
        session.ApplyRunText(Token, 1, "de", 1)
        session.ApplyRunText(Token, 1, "def", 1)
        Assert.IsFalse(session.FinishRun(Token, 1))
        session.ApplyRunText(Token, 1, "defg", 1)
        session.Undo()
        Assert.AreEqual("**def**", session.Text)
        ' 目印が違う
        Assert.IsFalse(session.FinishRun("ffffffff", 0))
    End Sub

    ''' <summary>
    ''' 2 回に分けて消したときは、最後に消した分と記号が 1 組で戻る。保存した直後の記号の削除は、文字の削除とまとめない（保存した中身を崩さない）。
    ''' 番号が範囲の外なら何もしない。
    ''' </summary>
    <TestMethod>
    Public Sub MergesOnlyTheLastSession()
        Dim session As EditSession = Start("a **bc** d")
        session.ApplyRunText(Token, 1, "b", 1)
        Assert.IsFalse(session.FinishRun(Token, 1))
        session.ApplyRunText(Token, 1, "", 2)
        Assert.IsTrue(session.FinishRun(Token, 1))
        Assert.AreEqual("a  d", session.Text)
        Assert.AreEqual("**b**", session.LastChange.Removed)
        session.Undo()
        Assert.AreEqual("a **b** d", session.Text)
        session.Undo()
        Assert.AreEqual("a **bc** d", session.Text)
        ' 保存した直後
        Dim saved As EditSession = Start("a **b** d")
        saved.ApplyRunText(Token, 1, "", 1)
        Dim point As SavePoint = saved.BeginSave()
        saved.CompleteSave(point, True, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(point.Text)))
        Assert.IsTrue(saved.FinishRun(Token, 1))
        Assert.AreEqual("a  d", saved.Text)
        Assert.IsTrue(saved.IsDirty)
        saved.Undo()
        Assert.AreEqual("a **** d", saved.Text)
        Assert.IsFalse(saved.IsDirty)
        ' 範囲の外
        Dim other As EditSession = Start("abc")
        Assert.IsFalse(other.FinishRun(Token, 5))
        Assert.IsFalse(other.FinishRun(Token, -1))
    End Sub

    ''' <summary>形が違ったら対応を外す（描き直すまで書き戻しを受けない）。対応を渡さなければ違うとみなす。記号を消した後・元に戻した後の古い確かめは捨てる。</summary>
    <TestMethod>
    Public Sub ClearsMapWhenShapesDiffer()
        Dim session As EditSession = Start("abc")
        session.ApplyRunText(Token, 0, "abcd", 1)
        Dim request As CheckRequest = session.BeginCheck()
        Assert.AreEqual(CheckOutcome.Different, session.CompleteCheck(request, Nothing))
        Assert.IsNull(session.Map)
        Assert.AreEqual(RunEditOutcome.Stale, session.ApplyRunText(Token, 0, "abcde", 1).Outcome)
        ' 元に戻した後の古い確かめ
        session.SetMap(EditRendering.Check(session.Text, Token))
        session.ApplyRunText(Token, 0, "abcdx", 2)
        Dim old As CheckRequest = session.BeginCheck()
        session.Undo()
        session.SetMap(EditRendering.Check(session.Text, Token))
        Assert.AreEqual(CheckOutcome.Stale, session.CompleteCheck(old, EditRendering.Check(old.Text, old.Token)))
    End Sub

    ''' <summary>確かめ: 形が同じなら対応を替えて描き直さない（目印は同じ）。形が違えば描き直す。確かめの間にソースが替われば結果を捨てる。</summary>
    <TestMethod>
    Public Sub ChecksShapes()
        Dim session As EditSession = Start("合計は 1,280 件")
        Assert.IsFalse(session.NeedsCheck)
        session.ApplyRunText(Token, 0, "合計は 1,281 件", 1)
        Assert.IsTrue(session.NeedsCheck)
        Dim request As CheckRequest = session.BeginCheck()
        Assert.AreEqual(Token, request.Token)
        Dim map As EditMap = EditRendering.Check(request.Text, request.Token)
        Assert.AreEqual(CheckOutcome.Same, session.CompleteCheck(request, map))
        Assert.AreSame(map, session.Map)
        Assert.IsFalse(session.NeedsCheck)
        ' 自動リンクになる
        session.ApplyRunText(Token, 0, "合計は www.example.com", 2)
        Dim link As CheckRequest = session.BeginCheck()
        Assert.AreEqual(CheckOutcome.Different, session.CompleteCheck(link, EditRendering.Check(link.Text, link.Token)))
        ' 確かめの間に打った
        session.SetMap(EditRendering.Check(session.Text, Token))
        session.ApplyRunText(Token, 0, "合計は 2", 3)
        Dim stale As CheckRequest = session.BeginCheck()
        session.ApplyRunText(Token, 0, "合計は 23", 3)
        Assert.AreEqual(CheckOutcome.Stale, session.CompleteCheck(stale, EditRendering.Check(stale.Text, stale.Token)))
        Assert.IsTrue(session.NeedsCheck)
        ' 対応がない（描き直している）ときは確かめない
        session.ClearMap()
        Assert.IsNull(session.BeginCheck())
    End Sub

    ''' <summary>
    ''' 確かめで形が違ったときに、書式が変わったのか、見出しの文字だけが変わったのかを分ける（M4-54a。見出しだけなら黙って描き直す）: 見出しの文字を
    ''' 変えたときは、ランは同じで目次だけが違う。自動リンクになったときは、ランが違う。
    ''' </summary>
    <TestMethod>
    Public Sub TellsHeadingChangesFromFormatChanges()
        Dim session As EditSession = Start("# 見出し" & vbLf & vbLf & "本文")
        Dim before As EditMap = session.Map
        session.ApplyRunText(Token, 0, "見だし", 1)
        Dim heading As CheckRequest = session.BeginCheck()
        Dim headingMap As EditMap = EditRendering.Check(heading.Text, heading.Token)
        Assert.IsTrue(before.SameRuns(headingMap))
        Assert.IsFalse(before.SameShape(headingMap))
        Assert.AreEqual(CheckOutcome.Different, session.CompleteCheck(heading, headingMap))
        session.SetMap(headingMap)
        Dim linked As EditMap = session.Map
        session.ApplyRunText(Token, 1, "www.example.com", 2)
        Dim link As CheckRequest = session.BeginCheck()
        Dim linkMap As EditMap = EditRendering.Check(link.Text, link.Token)
        Assert.IsFalse(linked.SameRuns(linkMap))
        Assert.IsFalse(linked.SameRuns(Nothing))
    End Sub

    ''' <summary>消す範囲が記号だけでなければ（対応の位置が今のソースと合わない）、記号を消さない（文字を巻き込まない。B-ED-09。M4-294）。</summary>
    <TestMethod>
    Public Sub KeepsTextWhenWrapRangeIsNotOnlyMarks()
        Dim session As EditSession = Start("**a** b")
        Assert.AreEqual(RunEditOutcome.Applied, session.ApplyRunText(Token, 0, "", 1).Outcome)
        ' 対応が古い・ずれた状態を作る（記号の数を実際より多くしたランの代わりに、ソースを先に書き換える）
        GetType(EditSession).GetField("_text", Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Instance).SetValue(session, "x**** b")
        Assert.IsFalse(session.FinishRun(Token, 0))
        Assert.AreEqual("x**** b", session.Text, "記号でない文字を消さない")
        Assert.IsNotNull(session.Map)
        Assert.IsTrue(session.NeedsCheck)
    End Sub

End Class
