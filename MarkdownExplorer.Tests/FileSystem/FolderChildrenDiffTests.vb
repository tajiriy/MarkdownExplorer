Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ツリーのフォルダの項目の下を、読み直した名前に合わせる差分の計算（M4-353d）。</summary>
<TestClass>
Public Class FolderChildrenDiffTests

    Private Shared Function Child(text As String, Optional isFolder As Boolean = True) As FolderChild
        Return New FolderChild(text, isFolder)
    End Function

    ''' <summary>手順を、文字の並び（子の名前）に当てて、画面の側と同じ結果になるかを見る。新しい子は "+名前"。</summary>
    Private Shared Function Apply(children As List(Of FolderChild), names As List(Of String), ByRef moves As Integer) As List(Of String)
        Dim diff As FolderChildrenDiff = FolderChildrenDiff.Compute(children, names)
        Dim list As New List(Of String)(children.Select(Function(c) c.Text))
        For Each i As Integer In diff.RemoveIndices
            list.RemoveAt(i)
        Next
        Assert.AreEqual(diff.RemainingCount, list.Count)
        If diff.RemainingCount = 0 Then Return names.Select(Function(n) "+" & n).ToList()
        Dim remaining As New List(Of String)(list)
        moves = 0
        For k As Integer = 0 To names.Count - 1
            Dim stepAt As FolderChildStep = diff.Steps(k)
            If stepAt.ExistingIndex >= 0 Then
                Dim existing As String = remaining(stepAt.ExistingIndex)
                Dim shown As String = If(stepAt.Rename, names(k), existing)
                If stepAt.Move Then
                    moves += 1
                    list.Remove(existing)
                    list.Insert(k, shown)
                Else
                    Assert.AreEqual(existing, list(k), "動かさない子は、もうその位置にいる")
                    list(k) = shown
                End If
            Else
                list.Insert(k, "+" & names(k))
            End If
        Next
        ' 読んだフォルダより後ろに残ったもの（使われなかった子）を除く
        While list.Count > names.Count
            list.RemoveAt(list.Count - 1)
        End While
        Return list
    End Function

    <TestMethod>
    Public Sub SameOrderMovesNothing()
        Dim moves As Integer
        Dim result As List(Of String) = Apply(New List(Of FolderChild) From {Child("a"), Child("b"), Child("c")}, New List(Of String) From {"a", "b", "c"}, moves)
        CollectionAssert.AreEqual({"a", "b", "c"}, result)
        Assert.AreEqual(0, moves)
    End Sub

    <TestMethod>
    Public Sub RemovesGoneFoldersAndPlaceholdersInDescendingOrder()
        Dim children As New List(Of FolderChild) From {Child("読み込み中", isFolder:=False), Child("a"), Child("gone"), Child("b")}
        Dim diff As FolderChildrenDiff = FolderChildrenDiff.Compute(children, New List(Of String) From {"a", "b"})
        CollectionAssert.AreEqual({2, 0}, diff.RemoveIndices.ToArray())
        Assert.AreEqual(2, diff.RemainingCount)
    End Sub

    <TestMethod>
    Public Sub AddsNewFoldersAndKeepsOrderOfRead()
        Dim moves As Integer
        Dim result As List(Of String) = Apply(New List(Of FolderChild) From {Child("b"), Child("d")}, New List(Of String) From {"a", "b", "c", "d"}, moves)
        CollectionAssert.AreEqual({"+a", "b", "+c", "d"}, result)
        Assert.AreEqual(0, moves, "新しい子を差し込んでも、残った子は動かさない")
    End Sub

    <TestMethod>
    Public Sub ReordersExistingChildren()
        Dim moves As Integer
        Dim result As List(Of String) = Apply(New List(Of FolderChild) From {Child("c"), Child("a"), Child("b")}, New List(Of String) From {"a", "b", "c"}, moves)
        CollectionAssert.AreEqual({"a", "b", "c"}, result)
        Assert.IsTrue(moves > 0)
    End Sub

    ''' <summary>大文字小文字だけ変わった名前は、同じ子を使って付け直す（動かさない）。大文字小文字だけ違う 2 つ目の古い子は、後ろへ残って除かれる。</summary>
    <TestMethod>
    Public Sub RenamesCaseOnlyChangeAndDropsDuplicate()
        Dim diff As FolderChildrenDiff = FolderChildrenDiff.Compute(New List(Of FolderChild) From {Child("readme"), Child("README")}, New List(Of String) From {"Readme"})
        Assert.AreEqual(0, diff.RemoveIndices.Count)
        Assert.AreEqual(1, diff.Steps.Count)
        Assert.AreEqual(0, diff.Steps(0).ExistingIndex, "最初のものを使う")
        Assert.IsTrue(diff.Steps(0).Rename)
        Assert.IsFalse(diff.Steps(0).Move)
        Dim moves As Integer
        CollectionAssert.AreEqual({"Readme"}, Apply(New List(Of FolderChild) From {Child("readme"), Child("README")}, New List(Of String) From {"Readme"}, moves))
    End Sub

    ''' <summary>残る子がなければ、まとめて足す（手順は空）。</summary>
    <TestMethod>
    Public Sub NothingRemainingMeansAddAll()
        Dim diff As FolderChildrenDiff = FolderChildrenDiff.Compute(New List(Of FolderChild) From {Child("x", isFolder:=False)}, New List(Of String) From {"a", "b"})
        Assert.AreEqual(0, diff.RemainingCount)
        Assert.AreEqual(0, diff.Steps.Count)
        Assert.AreEqual(0, FolderChildrenDiff.Compute(New List(Of FolderChild)(), New List(Of String)()).RemainingCount)
    End Sub

End Class
