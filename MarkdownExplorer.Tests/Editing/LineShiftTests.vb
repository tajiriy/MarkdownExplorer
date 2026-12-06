Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>置き換えで行がずれる分（04 §7.4。M4-50a）。</summary>
<TestClass>
Public Class LineShiftTests

    Private Shared ReadOnly Lines As String = String.Join(vbLf, {"1", "2", "3", "4", "5"})

    ''' <summary>行をまるごと消すと、消した行は範囲の始めの行へ、後ろの行は上へずれる。</summary>
    <TestMethod>
    Public Sub ShiftsDeletedLines()
        Dim shift As LineShift = LineShift.For(Lines, New TextEdit(2, "2" & vbLf & "3" & vbLf, ""))
        Assert.AreEqual(2, shift.First)
        Assert.AreEqual(3, shift.Last)
        Assert.AreEqual(2, shift.Target)
        Assert.AreEqual(-2, shift.Delta)
        CollectionAssert.AreEqual({1, 2, 2, 2, 3}, {1, 2, 3, 4, 5}.Select(Function(l) shift.Apply(l)).ToArray())
    End Sub

    ''' <summary>行の始めに行を足すと、その行から下へずれる（範囲の中の行はない）。</summary>
    <TestMethod>
    Public Sub ShiftsInsertedLines()
        Dim shift As LineShift = LineShift.For(Lines, New TextEdit(2, "", "a" & vbLf & "b" & vbLf))
        Assert.AreEqual(shift.First - 1, shift.Last)
        CollectionAssert.AreEqual({1, 4, 5, 6, 7}, {1, 2, 3, 4, 5}.Select(Function(l) shift.Apply(l)).ToArray())
        ' 文書の始めに足す
        CollectionAssert.AreEqual({2, 3}, {1, 2}.Select(Function(l) LineShift.Map(Lines, New TextEdit(0, "", "x" & vbLf), l)).ToArray())
    End Sub

    ''' <summary>行の途中の置き換えは、その行を残し、間の改行の分だけ後ろをずらす。CRLF は 1 つの改行。</summary>
    <TestMethod>
    Public Sub ShiftsWithinLines()
        ' 2 行目の途中から 3 行目の途中までを 1 行にする
        Dim crlf As String = String.Join(vbCrLf, {"aa", "bb", "cc", "dd"})
        Dim shift As LineShift = LineShift.For(crlf, New TextEdit(5, "b" & vbCrLf & "c", "x"))
        CollectionAssert.AreEqual({1, 2, 2, 3}, {1, 2, 3, 4}.Select(Function(l) shift.Apply(l)).ToArray())
        ' 改行を変えない置き換えは、どの行もそのまま
        Dim same As LineShift = LineShift.For(crlf, New TextEdit(1, "a", "zzz"))
        Assert.AreEqual(0, same.Delta)
        CollectionAssert.AreEqual({1, 2, 3, 4}, {1, 2, 3, 4}.Select(Function(l) same.Apply(l)).ToArray())
    End Sub

End Class
