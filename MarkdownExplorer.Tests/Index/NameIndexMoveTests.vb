Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class NameIndexMoveTests

    Private Shared Function Folder(index As NameIndex, parent As Integer, name As String) As Integer
        Return index.Add(parent, name, EntryFlags.Directory, 1US, 0, 0)
    End Function

    Private Shared Function File(index As NameIndex, parent As Integer, name As String) As Integer
        Return index.Add(parent, name, EntryFlags.None, 1US, 10, 0)
    End Function

    ''' <summary>
    ''' 名前を変える・別のフォルダへ移す（04 §4.4、M1-52）。フォルダの配下はそのまま付いていき、パスで引け、フォルダのパスのキャッシュも新しくなる。
    ''' 前のパスでは引けない。番号は変わらない。
    ''' </summary>
    <TestMethod>
    Public Sub MovesItemsAndSubtrees()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\data", EntryFlags.Directory, 1US, 0, 0)
        Dim docs As Integer = Folder(index, root, "docs")
        Dim sub1 As Integer = Folder(index, docs, "sub")
        Dim a As Integer = File(index, sub1, "a.md")
        Dim other As Integer = Folder(index, root, "other")
        Dim b As Integer = File(index, other, "b.md")

        ' ファイルを別のフォルダへ（新しい親が前の番号）
        Assert.IsTrue(index.Move(b, docs, "b2.md"))
        Assert.AreEqual(b, index.FindPath("C:\data\docs\b2.md"))
        Assert.AreEqual(-1, index.FindPath("C:\data\other\b.md"))
        Assert.AreEqual("C:\data\docs\b2.md", index.GetFullPath(b))

        ' フォルダの名前を変える。配下も新しいパスで引ける
        Assert.IsTrue(index.Move(docs, root, "papers"))
        Assert.AreEqual(a, index.FindPath("C:\data\papers\sub\a.md"))
        Assert.AreEqual(-1, index.FindPath("C:\data\docs\sub\a.md"))
        Assert.AreEqual("c:\data\papers\sub", index.GetFolderNormalizedPath(sub1).ToLowerInvariant())
        CollectionAssert.AreEqual({sub1, a, b}, index.GetDescendants(docs).ToArray())
        Assert.AreEqual(0, index.GetDescendants(a).Count, "ファイルには配下がない")
        CollectionAssert.AreEqual({sub1, b}, index.GetChildren(docs).ToArray(), "直下だけ")
        CollectionAssert.AreEqual({docs, other}, index.GetChildren(root).ToArray())

        ' 大文字小文字だけ
        Assert.IsTrue(index.Move(a, sub1, "A.md"))
        Assert.AreEqual("A.md", index.GetName(a))

        ' 新しい親が後の番号なら、何もしない（消して足し直すのは呼び出し側）
        Assert.IsFalse(index.Move(sub1, other, "sub"))
        Assert.AreEqual(sub1, index.FindPath("C:\data\papers\sub"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Move(root, root, "x"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Move(b, a, "x"))
    End Sub

    ''' <summary>何度も名前を変えても、引き当てのハッシュは正しいまま（古い枠は数えて、あふれる前に作り直す）。詰め直した後も引ける。</summary>
    <TestMethod>
    Public Sub KeepsLookupConsistentAcrossManyMoves()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\data", EntryFlags.Directory, 1US, 0, 0)
        Dim left As Integer = Folder(index, root, "left")
        Dim right As Integer = Folder(index, root, "right")
        Dim files As New List(Of Integer)()
        For i As Integer = 0 To 99
            files.Add(File(index, left, "f" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md"))
        Next
        For round As Integer = 1 To 50
            Dim target As Integer = If(round Mod 2 = 1, right, left)
            For i As Integer = 0 To files.Count - 1
                Assert.IsTrue(index.Move(files(i), target, "r" & round.ToString(Globalization.CultureInfo.InvariantCulture) & "-" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md"))
            Next
        Next
        For i As Integer = 0 To files.Count - 1
            Assert.AreEqual(files(i), index.FindPath("C:\data\left\r50-" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md"))
            Assert.AreEqual(-1, index.FindPath("C:\data\right\r49-" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md"))
        Next
        ' 前の名前が名前プールにたまったので、詰め直しを勧める（削除済みがなくても）
        Assert.IsTrue(index.ShouldCompact)
        index.Delete(files(0))
        Dim map As Integer() = index.Compact()
        Assert.IsFalse(index.ShouldCompact)
        Assert.AreEqual(map(files(1)), index.FindPath("C:\data\left\r50-1.md"))
        Assert.AreEqual("r50-1.md", index.GetName(map(files(1))))
    End Sub

    ''' <summary>
    ''' 名前を変えた項目（新しい名前は名前プールの後ろ）があっても、詰め直しで名前が壊れない（名前は位置の順に寄せる。番号の順に寄せると、
    ''' まだ寄せていない名前を上書きする）。
    ''' </summary>
    <TestMethod>
    Public Sub CompactsAfterMovesOutOfOrder()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\data", EntryFlags.Directory, 1US, 0, 0)
        Dim names As New List(Of String)()
        Dim items As New List(Of Integer)()
        For i As Integer = 0 To 199
            Dim name As String = "file-" & i.ToString("D3", Globalization.CultureInfo.InvariantCulture) & ".md"
            items.Add(File(index, root, name))
            names.Add(name)
        Next
        ' 前のほうの項目の名前を、長い名前に変える（新しい名前は後ろに入る）
        For i As Integer = 0 To 199 Step 7
            names(i) = "renamed-" & New String("x"c, 40) & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md"
            Assert.IsTrue(index.Move(items(i), root, names(i)))
        Next
        index.Delete(items(3))
        Dim map As Integer() = index.Compact()
        For i As Integer = 0 To 199
            If i = 3 Then Continue For
            Dim current As Integer = map(items(i))
            Assert.AreEqual(names(i), index.GetName(current))
            Assert.AreEqual(names(i).ToLowerInvariant(), index.GetNormalizedName(current).ToLowerInvariant())
            Assert.AreEqual(current, index.FindPath("C:\data\" & names(i)))
        Next
    End Sub

    ''' <summary>
    ''' フォルダのパスのキャッシュの作り直しを、書き込みのまとまりの終わりに回せる（IndexStore が済ませるので、読み取りの側には古いキャッシュが見えない）。
    ''' 後に回している間に足したフォルダも、正しいパスになる。
    ''' </summary>
    <TestMethod>
    Public Sub DefersFolderPathRebuilds()
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim ids As Integer() = Nothing
            store.Submit(
                Sub(index)
                    Dim root As Integer = index.Add(-1, "C:\data", EntryFlags.Directory, 1US, 0, 0)
                    Dim a As Integer = Folder(index, root, "a")
                    Dim b As Integer = Folder(index, a, "b")
                    Dim c As Integer = Folder(index, root, "c")
                    ids = {root, a, b, c}
                End Sub).Wait()
            store.Submit(
                Sub(index)
                    Assert.IsTrue(index.Move(ids(1), ids(0), "x", deferFolderPaths:=True))
                    Assert.IsTrue(index.Move(ids(2), ids(0), "y", deferFolderPaths:=True))
                    ' 後に回している間に足したフォルダ（親のパスはキャッシュから組み立てる）
                    Folder(index, ids(1), "z")
                End Sub).Wait()
            Assert.AreEqual("c:\data\x", store.Read(Function(index) index.GetFolderNormalizedPath(ids(1))))
            Assert.AreEqual("c:\data\y", store.Read(Function(index) index.GetFolderNormalizedPath(ids(2))))
            Assert.AreEqual("c:\data\x\z", store.Read(Function(index) index.GetFolderNormalizedPath(index.FindPath("C:\data\x\z"))))

            ' IndexStore を通さずに使うときは、作り直しを済ませるまでキャッシュを読めない（読み手が作り直すと、ほかの読み手と取り合うため）
            Dim plain As New NameIndex(New TextNormalizer(True))
            Dim r As Integer = plain.Add(-1, "C:\data", EntryFlags.Directory, 1US, 0, 0)
            Dim f As Integer = Folder(plain, r, "f")
            Folder(plain, r, "g")
            plain.Move(f, r, "moved", deferFolderPaths:=True)
            Assert.ThrowsExactly(Of InvalidOperationException)(Function() plain.GetFolderNormalizedPath(f))
            plain.FlushFolderPaths()
            Assert.AreEqual("c:\data\moved", plain.GetFolderNormalizedPath(f))
        End Using
    End Sub

    ''' <summary>移した後のフォルダのパスが長すぎるなら、例外にして元のまま（作り直しを後に回すように頼んでも、長すぎうるならその場で確かめる）。</summary>
    <TestMethod>
    Public Sub RejectsTooLongFolderPaths()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\data", EntryFlags.Directory, 1US, 0, 0)
        Dim deep As Integer = Folder(index, root, New String("a"c, 20000))
        Dim wide As Integer = Folder(index, root, New String("b"c, 20000))
        Dim inner As Integer = File(index, wide, "x.md")
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Move(wide, deep, New String("b"c, 20000)))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() index.Move(wide, deep, New String("b"c, 20000), deferFolderPaths:=True))
        Assert.AreEqual(wide, index.FindPath("C:\data\" & New String("b"c, 20000)))
        Assert.AreEqual(root, index.GetParent(wide))
        Assert.AreEqual(inner, index.FindPath("C:\data\" & New String("b"c, 20000) & "\x.md"))
        Assert.AreEqual(deep, index.GetParent(index.Add(deep, "ok", EntryFlags.None, 1US, 0, 0)))
    End Sub

    ''' <summary>
    ''' 名前を変えた項目が残ったまま詰め直しを 2 回しても、索引は使える（B-IX-01）。
    ''' 1 回目の後は、番号の順と名前の位置の順が食い違ったまま残る。
    ''' </summary>
    <TestMethod>
    Public Sub CompactsTwiceAfterMoveAndDelete()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\data", EntryFlags.Directory, 1US, 0, 0)
        Dim a As Integer = File(index, root, "a.md")
        Dim b As Integer = File(index, root, "b.md")
        Dim c As Integer = File(index, root, "c.md")
        Assert.IsTrue(index.Move(a, root, "renamed-long-name.md"))
        index.Delete(c)
        index.Compact()
        Assert.IsFalse(index.IsCorrupted)
        index.Compact()
        Assert.IsFalse(index.IsCorrupted)
        Assert.AreEqual(a, index.FindPath("C:\data\renamed-long-name.md"))
        Assert.AreEqual(b, index.FindPath("C:\data\b.md"))
        Assert.AreEqual("renamed-long-name.md", index.GetName(a))
        Assert.AreEqual("b.md", index.GetName(b))

        ' 削除と名前の変更をさらに重ねても、何度でも詰め直せる
        Dim d As Integer = File(index, root, "d.md")
        index.Delete(b)
        Assert.IsTrue(index.Move(d, root, "d-renamed-longer-than-before.md"))
        Dim map As Integer() = index.Compact()
        index.Compact()
        Assert.IsFalse(index.IsCorrupted)
        Assert.AreEqual(map(a), index.FindPath("C:\data\renamed-long-name.md"))
        Assert.AreEqual(map(d), index.FindPath("C:\data\d-renamed-longer-than-before.md"))
    End Sub

End Class
