Imports System.Reflection
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>簡易編集の状態（書き戻し・元に戻す・未保存。02 §7.7、04 §7.4。M4-50a）。</summary>
<TestClass>
Public Class EditSessionTests

    Private Const Token As String = "abcd0123"

    ''' <summary>source で始め、対応を作って付けたもの。</summary>
    Private Shared Function Start(source As String) As EditSession
        Dim session As New EditSession(source, TextEncodingKind.Utf8, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(source)))
        session.SetMap(EditRendering.Check(source, Token))
        Return session
    End Function

    ''' <summary>ランの今の文字を、ページが送る文字（打った後）として送る。</summary>
    Private Shared Function Type(session As EditSession, run As Integer, text As String, Optional group As Integer = 1) As RunEditResult
        Return session.ApplyRunText(Token, run, text, group)
    End Function

    ''' <summary>今のソースを変換し直したときの、ランの見えている文字。</summary>
    Private Shared Function Reparsed(session As EditSession) As String()
        Dim texts As New List(Of String)()
        For Each run As EditRun In EditRendering.Check(session.Text, Token).Runs
            texts.Add(run.Text)
        Next
        Return texts.ToArray()
    End Function

    ''' <summary>打った所だけを置き換え、記号には \ を付け、ランの文字・対応を作り直す。変換し直すと、打った文字になる。</summary>
    <TestMethod>
    Public Sub WritesTypedTextBack()
        Dim session As EditSession = Start("合計は 1,280 件です。")
        Assert.IsFalse(session.IsDirty)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 0, "合計は 1,281 件です。").Outcome)
        Assert.AreEqual("合計は 1,281 件です。", session.Text)
        Assert.IsTrue(session.IsDirty)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 0, "合計は *1,281* 件です。").Outcome)
        Assert.AreEqual("合計は \*1,281\* 件です。", session.Text)
        Assert.AreEqual("合計は *1,281* 件です。", session.Map.Runs(0).Text)
        CollectionAssert.AreEqual({"合計は *1,281* 件です。"}, Reparsed(session))
        ' \ の後ろの文字を消す（対応が \ の分ずれていても、正しい所を消す）
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 0, "合計は *1,281 件です。").Outcome)
        Assert.AreEqual("合計は \*1,281 件です。", session.Text)
        ' 同じ文字は何もしない
        Assert.AreEqual(RunEditOutcome.NoChange, Type(session, 0, "合計は *1,281 件です。").Outcome)
    End Sub

    ''' <summary>
    ''' 表のセルの文字のランの改行は <c>&lt;br&gt;</c> に書く（消せば消える）。セルの終わりの改行は書かず（表示されない）、始めの改行は書く。表の外の改行は
    ''' 空白（M4-228）。
    ''' </summary>
    <TestMethod>
    Public Sub WritesLineBreaksInCells()
        Dim head As String = "| a | b |" & vbLf & "|---|---|" & vbLf
        Dim session As EditSession = Start(head & "| 1 | 2 |")
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 2, "1" & vbLf & "x").Outcome)
        Assert.AreEqual(head & "| 1<br>x | 2 |", session.Text)
        Assert.AreEqual("1" & vbLf & "x", session.Map.Runs(2).Text)
        CollectionAssert.AreEqual({"a", "b", "1" & vbLf & "x", "2"}, Reparsed(session))
        ' 改行の後ろに打つ（改行はソースの 4 文字）
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 2, "1" & vbLf & "xy").Outcome)
        Assert.AreEqual(head & "| 1<br>xy | 2 |", session.Text)
        ' 改行を消す
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 2, "1xy").Outcome)
        Assert.AreEqual(head & "| 1xy | 2 |", session.Text)
        ' セルの終わりの改行は書かない
        Assert.AreEqual(RunEditOutcome.NoChange, Type(session, 3, "2" & vbLf & vbLf).Outcome)
        Assert.AreEqual(head & "| 1xy | 2 |", session.Text)
        ' セルの始めの改行は書く
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 3, vbLf & "2").Outcome)
        Assert.AreEqual(head & "| 1xy | <br>2 |", session.Text)
        CollectionAssert.AreEqual({"a", "b", "1xy", vbLf & "2"}, Reparsed(session))
        ' セルの終わりで改行して打った文字を消すと（ページはカーソルを置く行の <br> も読む）、前の改行も書かない（M4-229）
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 2, "1xy" & vbLf & "z" & vbLf).Outcome)
        Assert.AreEqual(head & "| 1xy<br>z | <br>2 |", session.Text)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 2, "1xy" & vbLf & vbLf).Outcome)
        Assert.AreEqual(head & "| 1xy | <br>2 |", session.Text)
        Assert.AreEqual("1xy", session.Map.Runs(2).Text)
        ' 後ろに見えない印（列を折り返さない <!-- nowrap -->）だけがあるセルも、終わりの改行は書かない。印の前の空白はそのまま（M4-232）
        Dim marked As String = "| a <!-- nowrap --> | b |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |"
        Dim nowrap As EditSession = Start(marked)
        Assert.IsTrue(nowrap.Map.Runs(0).AtCellEnd)
        Assert.IsFalse(nowrap.Map.Runs(0).AtContentEnd)
        Assert.AreEqual(RunEditOutcome.NoChange, Type(nowrap, 0, "a " & vbLf & vbLf).Outcome)
        Assert.AreEqual(marked, nowrap.Text)
        Assert.AreEqual(RunEditOutcome.Applied, Type(nowrap, 0, "a " & vbLf & "z" & vbLf).Outcome)
        Assert.AreEqual("| a <br>z<!-- nowrap --> | b |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |", nowrap.Text)
        Assert.AreEqual(RunEditOutcome.Applied, Type(nowrap, 0, "a " & vbLf & vbLf).Outcome)
        Assert.AreEqual(marked, nowrap.Text)
        Assert.AreEqual("a ", nowrap.Map.Runs(0).Text)
        ' 印の後ろに見える文字があれば、中身の終わりではない
        Assert.IsFalse(Start("| a <!-- x --> b |" & vbLf & "|---|").Map.Runs(0).AtCellEnd)
        ' 表の外の改行は空白
        Dim paragraph As EditSession = Start("p")
        Assert.AreEqual(RunEditOutcome.Applied, Type(paragraph, 0, "p" & vbLf & "q").Outcome)
        Assert.AreEqual("p q", paragraph.Text)
    End Sub

    ''' <summary>前のランを書き戻すと、後ろのランのソースの位置がずれ、続けて後ろのランも正しく書き戻せる。</summary>
    <TestMethod>
    Public Sub ShiftsFollowingRuns()
        Dim session As EditSession = Start("a **b** c" & vbLf & vbLf & "| x | y |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |")
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 0, "ab ").Outcome)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 2, " cd").Outcome)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 6, "22").Outcome)
        Assert.AreEqual("ab **b** cd" & vbLf & vbLf & "| x | y |" & vbLf & "|---|---|" & vbLf & "| 1 | 22 |", session.Text)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 5, "1|0").Outcome)
        StringAssert.Contains(session.Text, "| 1\|0 | 22 |")
        CollectionAssert.AreEqual({"ab ", "b", " cd", "x", "y", "1|0", "22"}, Reparsed(session))
    End Sub

    ''' <summary>
    ''' 行の始め・終わりの空白はソースに書かない（ページの文字と違ってよい）。差分はホストの文字と取るので、空白の後に打った文字も正しい所に入る。
    ''' </summary>
    <TestMethod>
    Public Sub IgnoresBlanksAtLineEdges()
        Dim session As EditSession = Start("abc")
        ' 表示されない空白だけなら、ソースは変わらず、未保存にもしない
        Assert.AreEqual(RunEditOutcome.NoChange, Type(session, 0, "abc ").Outcome)
        Assert.AreEqual("abc", session.Text)
        Assert.IsFalse(session.IsDirty)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 0, "abc d").Outcome)
        Assert.AreEqual("abc d", session.Text)
        Assert.AreEqual(RunEditOutcome.NoChange, Type(session, 0, " abc d").Outcome)
        Assert.AreEqual("abc d", session.Text)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 0, " xabc d").Outcome)
        Assert.AreEqual("xabc d", session.Text)
    End Sub

    ''' <summary>打っていない所の文字が、打った文字で記号になる（行の始めの - の前を消すなど）ときは、その文字まで書き直す。</summary>
    <TestMethod>
    Public Sub EscapesExposedMarks()
        Dim session As EditSession = Start("x- 項目")
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 0, "- 項目").Outcome)
        Assert.AreEqual("\- 項目", session.Text)
        CollectionAssert.AreEqual({"- 項目"}, Reparsed(session))
        Dim entity As EditSession = Start("&am p;")
        Assert.AreEqual(RunEditOutcome.Applied, Type(entity, 0, "&amp;").Outcome)
        Assert.AreEqual("\&amp;", entity.Text)
        ' 打っていない所の * はそのまま（ファイルの書き方を変えない）
        Dim star As EditSession = Start("2 * 3 = 6")
        Assert.AreEqual(RunEditOutcome.Applied, Type(star, 0, "2 * 3 = 7").Outcome)
        Assert.AreEqual("2 * 3 = 7", star.Text)
    End Sub

    ''' <summary>コードのランには ` を入れられない（ランの今の文字を返す）。目印・番号が合わないものは捨てる。</summary>
    <TestMethod>
    Public Sub RejectsCodeAndStaleMessages()
        Dim session As EditSession = Start("a `x` b")
        Dim rejected As RunEditResult = Type(session, 1, "x`")
        Assert.AreEqual(RunEditOutcome.Rejected, rejected.Outcome)
        Assert.AreEqual("x", rejected.Text)
        Assert.IsNotNull(rejected.Refusal)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 1, "x*y").Outcome)
        Assert.AreEqual("a `x*y` b", session.Text)
        Assert.AreEqual(RunEditOutcome.Stale, session.ApplyRunText("ffffffff", 0, "z", 1).Outcome)
        Assert.AreEqual(RunEditOutcome.Stale, Type(session, 9, "z").Outcome)
        session.ClearMap()
        Assert.AreEqual(RunEditOutcome.Stale, Type(session, 0, "z").Outcome)
        Assert.AreEqual("a `x*y` b", session.Text)
    End Sub

    ''' <summary>同じランを同じ番号で続けて打った分は 1 回で戻る。番号が替わる・別のランなら別の組。元に戻す・やり直すと対応を外す。</summary>
    <TestMethod>
    Public Sub UndoesTypingInGroups()
        Dim session As EditSession = Start("abc" & vbLf & vbLf & "def")
        Type(session, 0, "abcx", group:=1)
        Type(session, 0, "abcxy", group:=1)
        Type(session, 1, "defz", group:=2)
        Type(session, 0, "abcxyw", group:=3)
        Assert.AreEqual("abcxyw" & vbLf & vbLf & "defz", session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.IsNull(session.Map)
        Assert.AreEqual("abcxy" & vbLf & vbLf & "defz", session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual("abcxy" & vbLf & vbLf & "def", session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual("abc" & vbLf & vbLf & "def", session.Text)
        Assert.IsFalse(session.IsDirty)
        Assert.AreEqual(HistoryOutcome.Empty, session.Undo())
        Assert.AreEqual(HistoryOutcome.Applied, session.Redo())
        Assert.AreEqual("abcxy" & vbLf & vbLf & "def", session.Text)
        ' 戻した置き換えは LastChange（描き直しの位置のずれに使う）
        Assert.AreEqual("abcxy", session.LastChange.Inserted)
        ' やり直した後に新しく打つと、残りのやり直しは捨てる
        session.SetMap(EditRendering.Check(session.Text, Token))
        Type(session, 1, "deff", group:=4)
        Assert.IsFalse(session.CanRedo)
    End Sub

    ''' <summary>保存した位置まで戻すと未保存でなくなり、保存した後に打った分は、保存の前の組とまとめない。保存に失敗したら未保存のまま。</summary>
    <TestMethod>
    Public Sub TracksSavedPosition()
        Dim session As EditSession = Start("abc")
        Type(session, 0, "abcd", group:=1)
        Dim point As SavePoint = session.BeginSave()
        Assert.AreEqual("abcd", point.Text)
        ' 書いている間に打った分は、未保存のまま残る
        session.SetMap(EditRendering.Check(session.Text, Token))
        Type(session, 0, "abcde", group:=1)
        session.CompleteSave(point, saved:=True, stamp:=FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(point.Text)))
        Assert.IsTrue(session.IsDirty)
        Assert.AreEqual(FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes("abcd")), session.Stamp)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual("abcd", session.Text)
        Assert.IsFalse(session.IsDirty)
        ' 保存に失敗したら、未保存のまま
        session.SetMap(EditRendering.Check(session.Text, Token))
        Type(session, 0, "abcdz", group:=2)
        session.CompleteSave(session.BeginSave(), saved:=False, stamp:=Nothing)
        Assert.IsTrue(session.IsDirty)
    End Sub

    ''' <summary>保存の間に、元に戻してから打ち直したら、保存した位置は失われる（書いた中身と今の中身が違うので、未保存のまま）。</summary>
    <TestMethod>
    Public Sub DoesNotMistakeEditsDuringSaving()
        Dim session As EditSession = Start("abc")
        Type(session, 0, "abcd", group:=1)
        Type(session, 0, "abcde", group:=2)
        Dim point As SavePoint = session.BeginSave()
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        session.SetMap(EditRendering.Check(session.Text, Token))
        Type(session, 0, "abcdX", group:=3)
        session.CompleteSave(point, True, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(point.Text)))
        ' 履歴の数と位置は保存を始めたときと同じだが、中身は違う
        Assert.AreEqual("abcdX", session.Text)
        Assert.IsTrue(session.IsDirty)
        ' 戻しても保存した中身（abcde）にはならないので、未保存のまま
        session.Undo()
        Assert.IsTrue(session.IsDirty)
    End Sub

    ''' <summary>履歴が上限のときに保存を始め、保存の間に打って古い組を捨てても、保存した位置を取り違えない。</summary>
    <TestMethod>
    Public Sub KeepsSavedPositionAtTheLimit()
        Dim session As EditSession = Start("a" & vbLf)
        For i As Integer = 1 To EditSession.MaxHistory
            session.Apply(New TextEdit(0, "", "x"))
        Next
        Dim point As SavePoint = session.BeginSave()
        session.Apply(New TextEdit(0, "", "y"))
        session.CompleteSave(point, True, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(point.Text)))
        Assert.IsTrue(session.IsDirty)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.IsFalse(session.IsDirty)
        ' 空の履歴で保存を始め、その間に上限を超えて捨てたら、保存した位置へはたどれない
        Dim empty As EditSession = Start("b")
        Dim first As SavePoint = empty.BeginSave()
        For i As Integer = 1 To EditSession.MaxHistory + 1
            empty.Apply(New TextEdit(0, "", "z"))
        Next
        empty.CompleteSave(first, True, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(first.Text)))
        While empty.Undo() = HistoryOutcome.Applied
        End While
        Assert.IsTrue(empty.IsDirty)
    End Sub

    ''' <summary>打って消して元の文字に戻ったら、組を捨てる（未保存にしない）。</summary>
    <TestMethod>
    Public Sub DropsTypingThatReturnsToTheOriginal()
        Dim session As EditSession = Start("abc")
        Type(session, 0, "abcd", group:=1)
        Assert.IsTrue(session.IsDirty)
        Type(session, 0, "abc", group:=1)
        Assert.IsFalse(session.IsDirty)
        Assert.IsFalse(session.CanUndo)
    End Sub

    ''' <summary>脚注（文書の順では最後、ソースでは途中）のランを書き戻すと、ソースで後ろにあるランだけがずれる。サロゲートペアの文字の差し替え。</summary>
    <TestMethod>
    Public Sub ShiftsRunsBySourceOrder()
        Dim source As String = String.Join(vbLf, {"本文[^1]", "", "[^1]: 脚注", "", "後の段落 😀"})
        Dim session As EditSession = Start(source)
        Dim texts As String() = session.Map.Runs.Select(Function(r) r.Text).ToArray()
        ' 脚注は文書の順では最後（ソースでは「後の段落」より前）
        CollectionAssert.AreEqual({"本文", "後の段落 😀", "脚注"}, texts)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 2, "脚注の文").Outcome)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 1, "後の段落 😁").Outcome)
        Assert.AreEqual(String.Join(vbLf, {"本文[^1]", "", "[^1]: 脚注の文", "", "後の段落 😁"}), session.Text)
        CollectionAssert.AreEqual({"本文", "後の段落 😁", "脚注の文"}, Reparsed(session))
    End Sub

    ''' <summary>CRLF の文書でも、保存した中身の行に直せる。打った文字の組は行をずらさない。</summary>
    <TestMethod>
    Public Sub MapsLinesInCrLfDocuments()
        Dim session As EditSession = Start(String.Join(vbCrLf, {"a", "b", "c", "d"}))
        Type(session, 0, "aa")
        session.Apply(New TextEdit(4, "b" & vbCrLf, ""))
        Assert.AreEqual(1, session.SavedLineOf(1))
        Assert.AreEqual(3, session.SavedLineOf(2))
        Assert.AreEqual(4, session.SavedLineOf(3))
    End Sub

    ''' <summary>戻す所の中身が履歴と合わなければ、当てずに履歴を捨てる（未保存の印は残す）。</summary>
    <TestMethod>
    Public Sub DiscardsMismatchedHistory()
        Dim session As EditSession = Start("abc")
        Type(session, 0, "abcd")
        GetType(EditSession).GetField("_text", BindingFlags.NonPublic Or BindingFlags.Instance).SetValue(session, "zzzz")
        Assert.AreEqual(HistoryOutcome.Mismatch, session.Undo())
        Assert.AreEqual("zzzz", session.Text)
        Assert.IsFalse(session.CanUndo)
        Assert.IsTrue(session.IsDirty)
    End Sub

    ''' <summary>ブロックの操作の置き換えを当てる（消す文字が合わなければ例外）。履歴の上限を超えたら古いものを捨てる。</summary>
    <TestMethod>
    Public Sub AppliesEditsWithinTheLimit()
        Dim session As EditSession = Start("a" & vbLf & "b" & vbLf)
        Assert.ThrowsExactly(Of ArgumentException)(Sub() session.Apply(New TextEdit(0, "x", "")))
        session.Apply(New TextEdit(0, "a" & vbLf, ""))
        Assert.AreEqual("b" & vbLf, session.Text)
        Assert.IsNull(session.Map)
        For i As Integer = 1 To EditSession.MaxHistory + 5
            session.Apply(New TextEdit(0, "", "x"))
        Next
        Dim undone As Integer = 0
        While session.Undo() = HistoryOutcome.Applied
            undone += 1
        End While
        Assert.AreEqual(EditSession.MaxHistory, undone)
        Assert.IsTrue(session.IsDirty)
    End Sub

    ''' <summary>今の行を、保存した中身の行に直す（ブロックを消した・行を足した分を戻す）。</summary>
    <TestMethod>
    Public Sub MapsLinesToTheSavedText()
        Dim source As String = String.Join(vbLf, {"1", "2", "3", "4", "5", "6"})
        Dim session As EditSession = Start(source)
        ' 2〜3 行目を消す（今の 2 行目は、保存した中身の 4 行目）
        session.Apply(New TextEdit(2, "2" & vbLf & "3" & vbLf, ""))
        Assert.AreEqual(1, session.SavedLineOf(1))
        Assert.AreEqual(4, session.SavedLineOf(2))
        Assert.AreEqual(6, session.SavedLineOf(4))
        ' 1 行目の前に 2 行足す（今の 1・2 行目は、足した行なので 1 行目へ）
        session.Apply(New TextEdit(0, "", "a" & vbLf & "b" & vbLf))
        Assert.AreEqual(1, session.SavedLineOf(1))
        Assert.AreEqual(4, session.SavedLineOf(4))
        ' 保存した位置なら、そのまま
        Dim point As SavePoint = session.BeginSave()
        session.CompleteSave(point, True, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(point.Text)))
        Assert.AreEqual(3, session.SavedLineOf(3))
        ' 保存した後に戻した（保存した位置が先にある）
        session.Undo()
        Assert.AreEqual(3, session.SavedLineOf(1))
    End Sub

    ''' <summary>
    ''' 段落を削除した後、打って消して打ち直しても、前の操作（削除）の組とまとめない（1 回の元に戻すで戻るのは、打った分だけ。B-ED-01。M4-290）。
    ''' </summary>
    <TestMethod>
    Public Sub TypingAfterBlockDeleteDoesNotMergeIntoDeletion()
        Dim source As String = "P1" & vbCrLf & vbCrLf & "P2"
        Dim session As EditSession = Start(source)
        Assert.IsTrue(session.DeleteBlock(Token, 0))
        session.SetMap(EditRendering.Check(session.Text, Token))
        Assert.AreEqual("P2", session.Text)
        Type(session, 0, "P2x", group:=1)
        Type(session, 0, "P2", group:=1)
        Type(session, 0, "P2y", group:=1)
        Assert.AreEqual("P2y", session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual("P2", session.Text)
        Assert.IsTrue(session.IsDirty)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(source, session.Text)
        Assert.IsFalse(session.IsDirty)
    End Sub

    ''' <summary>でたらめな操作（打つ・消す・ブロックの削除・足す・元に戻す・やり直す）の列を、すべて元に戻すと元のソースになり、未保存の印も消える。</summary>
    <TestMethod>
    Public Sub UndoingEverythingRestoresOriginal()
        Dim source As String = "P1" & vbLf & vbLf & "P2" & vbLf & vbLf & "P3" & vbLf & vbLf & "- a" & vbLf & "- b"
        Dim random As New Random(12345)
        For round As Integer = 1 To 200
            Dim session As EditSession = Start(source)
            Dim group As Integer = 1
            Dim savedText As String = source
            Dim saved As Boolean = False
            For op As Integer = 1 To 30
                If session.Map Is Nothing Then session.SetMap(EditRendering.Check(session.Text, Token))
                Dim map As EditMap = session.Map
                Select Case random.Next(8)
                    Case 0, 1, 2
                        If map.Runs.Count > 0 Then
                            Dim run As Integer = random.Next(map.Runs.Count)
                            Dim current As String = map.Runs(run).Text
                            Dim typed As String
                            If current.Length > 0 AndAlso random.Next(2) = 0 Then
                                typed = current.Substring(0, current.Length - 1)
                            Else
                                typed = current & Chr(97 + random.Next(26))
                            End If
                            Type(session, run, typed, group:=group)
                        End If
                    Case 3
                        If map.Blocks.Count > 1 Then session.DeleteBlock(Token, random.Next(map.Blocks.Count))
                    Case 4
                        group += 1
                        session.EndMerge()
                    Case 5
                        session.Undo()
                    Case 6
                        ' 保存（書き込みは省く。保存した中身を覚える）
                        Dim point As SavePoint = session.BeginSave()
                        session.CompleteSave(point, True, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(point.Text)))
                        savedText = point.Text
                        saved = True
                    Case Else
                        session.Redo()
                End Select
                ' 未保存の印がなければ、保存した（読んだ）中身と同じ
                If Not session.IsDirty Then Assert.AreEqual(savedText, session.Text, "round " & round & " op " & op)
            Next
            ' いちばん先まで進めた中身を覚える（ランダムな操作の最後は、途中まで戻した所のこともある）
            While session.CanRedo
                Assert.AreEqual(HistoryOutcome.Applied, session.Redo())
            End While
            Dim finalText As String = session.Text
            While session.CanUndo
                Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
            End While
            Assert.AreEqual(source, session.Text, "round " & round)
            If Not saved Then Assert.IsFalse(session.IsDirty, "round " & round)
            If Not session.IsDirty Then Assert.AreEqual(savedText, session.Text, "round " & round)
            ' やり直しをくり返すと、戻す前のソースになる
            While session.CanRedo
                Assert.AreEqual(HistoryOutcome.Applied, session.Redo())
            End While
            Assert.AreEqual(finalText, session.Text, "redo round " & round)
        Next
    End Sub

    ''' <summary>先頭の <c>|</c> がない表で、行の最初のセルを空にしても、2 列目が 1 列目に移らない（B-ED-04。M4-292）。</summary>
    <TestMethod>
    Public Sub EmptyingFirstCellKeepsColumnsInTableWithoutLeadingPipe()
        Dim session As EditSession = Start("a | b" & vbLf & "-|-" & vbLf & "1 | 2")
        Dim cell As Integer = Enumerable.Range(0, session.Map.Runs.Count).First(Function(i) session.Map.Runs(i).Text = "1")
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, cell, "").Outcome)
        Assert.AreEqual("a | b" & vbLf & "-|-" & vbLf & "|  | 2", session.Text)
        CollectionAssert.AreEqual({"a", "b", "2"}, Reparsed(session), "2 列目は 2 列目のまま")
        ' 元に戻すと元のソース、続けて打つとセルに入る（ランの位置がずれない）
        Type(session, cell, "x")
        CollectionAssert.AreEqual({"a", "b", "x", "2"}, Reparsed(session))
        session.Undo()
        session.Undo()
        Assert.AreEqual("a | b" & vbLf & "-|-" & vbLf & "1 | 2", session.Text)
    End Sub

    ''' <summary>表のセルの前後の全角空白は、パーサが除くので書かない（打つと「書式が変わりました」にならない）。段落・見出しの全角空白は、打ったとおり残す（B-ED-08。M4-294）。</summary>
    <TestMethod>
    Public Sub FullWidthSpaceAtCellEdgesIsNotWritten()
        Dim wide As String = ChrW(&H3000)
        Dim table As String = "| a | b |" & vbLf & "|---|---|" & vbLf & "| 1 | 2 |"
        Dim session As EditSession = Start(table)
        Type(session, 2, "1" & wide)
        Assert.AreEqual(table, session.Text)
        Type(session, 2, wide & "1")
        Assert.AreEqual(table, session.Text)
        CollectionAssert.AreEqual({"a", "b", "1", "2"}, Reparsed(session))
        ' 段落・見出しは、打った全角空白を残す
        Dim paragraph As EditSession = Start("abc")
        Type(paragraph, 0, wide & "abc" & wide)
        Assert.AreEqual(wide & "abc" & wide, paragraph.Text)
        CollectionAssert.AreEqual({wide & "abc" & wide}, Reparsed(paragraph))
    End Sub

    ''' <summary>CR だけの改行の文書で、打った文字を書き戻して元に戻せる（T-13。M4-295）。</summary>
    <TestMethod>
    Public Sub TypesInCrOnlyDocuments()
        Dim source As String = "ab" & vbCr & vbCr & "cd"
        Dim session As EditSession = Start(source)
        Assert.AreEqual(RunEditOutcome.Applied, Type(session, 1, "cdx").Outcome)
        Assert.AreEqual("ab" & vbCr & vbCr & "cdx", session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(source, session.Text)
        Assert.IsFalse(session.IsDirty)
        session.SetMap(EditRendering.Check(session.Text, Token))
        Assert.IsTrue(session.DeleteBlock(Token, 0))
        Assert.AreEqual("cd", session.Text)
    End Sub

    ''' <summary>
    ''' 外側の項目と同じ行の項目を削除した後も、元に戻すと元のソースになる（行ごとの置き換えでなく文字の範囲なので、保存した中身の行の対応も保つ。T-13。M4-295）。
    ''' </summary>
    <TestMethod>
    Public Sub UndoesDeletionOfItemSharingOuterLine()
        Dim source As String = "- - a" & vbLf & "  - b"
        Dim session As EditSession = Start(source)
        Dim index As Integer = Enumerable.Range(0, session.Map.Blocks.Count).First(Function(i) session.Map.Blocks(i).Kind = EditBlockKind.ListItem AndAlso session.Map.Blocks(i).Parent >= 0 AndAlso session.Map.Blocks(session.Map.Blocks(i).Parent).Parent >= 0)
        Assert.IsTrue(session.DeleteBlock(Token, index))
        Assert.AreEqual("- - b", session.Text)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual(source, session.Text)
        Assert.IsFalse(session.IsDirty)
    End Sub

    ''' <summary>
    ''' 先頭の <c>|</c> がない表の最初のセルを空にするとき: 空白だけにしても、リストの印・引用の中でも、行頭に <c>| </c> を足す（B-ED-04。M4-292）。
    ''' </summary>
    <TestMethod>
    Public Sub EmptyingFirstCellAddsPipeInMoreForms()
        ' 半角・全角空白だけにした
        For Each blank As String In {" ", ChrW(&H3000), ChrW(&HA0)}
            Dim session As EditSession = Start("a | b" & vbLf & "-|-" & vbLf & "1 | 2")
            Dim cell As Integer = Enumerable.Range(0, session.Map.Runs.Count).First(Function(i) session.Map.Runs(i).Text = "1")
            Type(session, cell, blank)
            CollectionAssert.AreEqual({"a", "b", "2"}, Reparsed(session), "blank " & AscW(blank))
        Next
        ' リストの印と同じ行で始まる表（見出しと本文の最初のセル）
        Dim listed As String = "- a | b" & vbLf & "  -|-" & vbLf & "  1 | 2"
        Dim listSession As EditSession = Start(listed)
        For Each text As String In {"a", "1"}
            Dim cell As Integer = Enumerable.Range(0, listSession.Map.Runs.Count).First(Function(i) listSession.Map.Runs(i).Text = text)
            Assert.AreEqual(RunEditOutcome.Applied, Type(listSession, cell, "").Outcome)
        Next
        Assert.IsTrue(listSession.Text.StartsWith("- | ", StringComparison.Ordinal), listSession.Text)
        CollectionAssert.AreEqual({"b", "2"}, Reparsed(listSession), listSession.Text)
        ' 引用の中・CRLF
        Dim quoted As String = "> a | b" & vbCrLf & "> -|-" & vbCrLf & "> 1 | 2"
        Dim quoteSession As EditSession = Start(quoted)
        Dim quoteCell As Integer = Enumerable.Range(0, quoteSession.Map.Runs.Count).First(Function(i) quoteSession.Map.Runs(i).Text = "1")
        Type(quoteSession, quoteCell, "")
        CollectionAssert.AreEqual({"a", "b", "2"}, Reparsed(quoteSession), quoteSession.Text)
        ' 末尾のセルを空にしても、行頭には足さない
        Dim tail As EditSession = Start("a | b" & vbLf & "-|-" & vbLf & "1 | 2")
        Dim tailCell As Integer = Enumerable.Range(0, tail.Map.Runs.Count).First(Function(i) tail.Map.Runs(i).Text = "2")
        Type(tail, tailCell, "")
        Assert.IsTrue(tail.Text.EndsWith("1 | ", StringComparison.Ordinal) OrElse tail.Text.EndsWith("1 |", StringComparison.Ordinal), tail.Text)
        Assert.IsFalse(tail.Text.Contains("| 1"))
    End Sub

    ''' <summary>保存した後に同じランへ続けて打っても、保存した組とはまとめず、Ctrl+Z 1 回で保存した状態に戻る（未保存の印も消える。M4-290）。</summary>
    <TestMethod>
    Public Sub TypingAfterSaveUndoesToSavedState()
        Dim session As EditSession = Start("abc")
        Type(session, 0, "abcd", group:=1)
        Dim point As SavePoint = session.BeginSave()
        session.CompleteSave(point, True, FileStamp.FromBytes(Text.Encoding.UTF8.GetBytes(point.Text)))
        Assert.IsFalse(session.IsDirty)
        Type(session, 0, "abcde", group:=1)
        Type(session, 0, "abcdef", group:=1)
        Assert.IsTrue(session.IsDirty)
        Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
        Assert.AreEqual("abcd", session.Text)
        Assert.IsFalse(session.IsDirty)
    End Sub

    ''' <summary>履歴の上限（<see cref="EditSession.MaxHistory"/>）を超えて打つ・消すをくり返しても、戻せるだけ戻して落ちず、ソースが壊れない（M4-290）。</summary>
    <TestMethod>
    Public Sub UndoesBeyondHistoryLimitWithoutCorruption()
        Dim session As EditSession = Start("a")
        Dim group As Integer = 1
        For i As Integer = 1 To EditSession.MaxHistory + 200
            session.SetMap(EditRendering.Check(session.Text, Token))
            session.EndMerge()
            group += 1
            Dim current As String = session.Map.Runs(0).Text
            Type(session, 0, If(i Mod 3 = 0, current.Substring(0, current.Length - 1), current & "x"), group:=group)
        Next
        Dim steps As Integer = 0
        While session.CanUndo
            Assert.AreEqual(HistoryOutcome.Applied, session.Undo())
            steps += 1
        End While
        Assert.AreEqual(EditSession.MaxHistory, steps)
        Assert.IsTrue(session.Text.StartsWith("a", StringComparison.Ordinal))
        Assert.IsTrue(session.IsDirty, "読んだ中身の組は捨てたので、保存した中身へはたどれない")
        While session.CanRedo
            Assert.AreEqual(HistoryOutcome.Applied, session.Redo())
        End While
        CollectionAssert.AreEqual({session.Text}, Reparsed(session))
    End Sub

End Class
