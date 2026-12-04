Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>貼り付けの段取り（M3-15）。標準エクスプローラに合わせた、同じフォルダ・自分の中への貼り付けの扱い。</summary>
<TestClass>
Public Class PastePlanTests

    ''' <summary>ほかのフォルダからは、そのままコピー・移動する（パスはふだんの形にそろえる）。</summary>
    <TestMethod>
    Public Sub PastesFromOtherFolders()
        Dim plan As PastePlan = PastePlan.Create({"C:\src\a.md", "\\?\C:\src\sub\"}, "C:\dest", move:=False)
        Assert.AreEqual(PasteProblem.None, plan.Problem)
        CollectionAssert.AreEqual({"C:\src\a.md", "C:\src\sub"}, plan.Sources.ToList())
        Assert.IsFalse(plan.Move)
        Assert.IsFalse(plan.RenameOnCollision, "ほかのフォルダからなら、同じ名前は OS が尋ねる")
        Dim moving As PastePlan = PastePlan.Create({"\\server\share\x.txt"}, "\\?\UNC\server\share\dest", move:=True)
        Assert.AreEqual(PasteProblem.None, moving.Problem)
        Assert.IsTrue(moving.Move)
    End Sub

    ''' <summary>同じフォルダへのコピーは、名前を変えて作る。同じフォルダへの移動は何もしない（ほかのフォルダの項目だけを移す）。</summary>
    <TestMethod>
    Public Sub SameFolderCopiesWithNewNameAndSkipsMove()
        Dim copy As PastePlan = PastePlan.Create({"c:\dest\a.md", "C:\src\b.md"}, "C:\Dest\", move:=False)
        Assert.AreEqual(PasteProblem.None, copy.Problem)
        Assert.AreEqual(2, copy.Sources.Count)
        Assert.IsTrue(copy.RenameOnCollision)
        Dim move As PastePlan = PastePlan.Create({"C:\dest\a.md", "C:\src\b.md"}, "C:\dest", move:=True)
        Assert.AreEqual(PasteProblem.None, move.Problem)
        CollectionAssert.AreEqual({"C:\src\b.md"}, move.Sources.ToList())
        Assert.IsFalse(move.RenameOnCollision)
        Assert.AreEqual(PasteProblem.AlreadyThere, PastePlan.Create({"C:\dest\a.md"}, "C:\dest", move:=True).Problem)
        Assert.IsTrue(PastePlan.Create({"C:\a.md"}, "C:\", move:=False).RenameOnCollision, "ドライブの直下")
    End Sub

    ''' <summary>貼り付け先が、貼り付けるフォルダそのものか、その中なら行わない（名前が前方一致するだけのフォルダは別）。</summary>
    <TestMethod>
    Public Sub RejectsPastingIntoItself()
        Assert.AreEqual(PasteProblem.IntoItself, PastePlan.Create({"C:\src\sub"}, "C:\src\sub", move:=False).Problem)
        Assert.AreEqual(PasteProblem.IntoItself, PastePlan.Create({"C:\src"}, "C:\src\sub\deep", move:=True).Problem)
        Assert.AreEqual(PasteProblem.None, PastePlan.Create({"C:\src"}, "C:\src2", move:=False).Problem)
    End Sub

    ''' <summary>配下と重なりは除く。絶対パスでないものは捨て、何も残らなければ貼り付けない。貼り付け先が絶対パスでなければ例外。</summary>
    <TestMethod>
    Public Sub CleansSources()
        CollectionAssert.AreEqual({"C:\src"}, PastePlan.Create({"C:\src", "C:\src\a.md", "c:\SRC"}, "C:\dest", move:=False).Sources.ToList())
        Assert.AreEqual(PasteProblem.NoItems, PastePlan.Create({"rel\a.md", ""}, "C:\dest", move:=False).Problem)
        Assert.AreEqual(PasteProblem.NoItems, PastePlan.Create(New String() {}, "C:\dest", move:=False).Problem)
        Assert.ThrowsExactly(Of ArgumentException)(Function() PastePlan.Create({"C:\a.md"}, "dest", move:=False))
    End Sub

End Class
