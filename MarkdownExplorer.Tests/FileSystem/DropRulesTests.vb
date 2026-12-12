Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>アプリへのドロップの動きの決まり（02 §5.4。M4-154）。標準エクスプローラに合わせた、既定の動きとキーで選ぶ動き。</summary>
<TestClass>
Public Class DropRulesTests

    Private Const All As DropEffects = DropEffects.Copy Or DropEffects.Move Or DropEffects.Link

    ''' <summary>キーを押していなければ、同じドライブ（共有は \\server\share まで）は移動、違えばコピー。</summary>
    <TestMethod>
    Public Sub DefaultsToMoveOnSameVolumeAndCopyOtherwise()
        Assert.AreEqual(DropEffects.Move, DropRules.Choose({"C:\src\a.md", "c:\b"}, "C:\dest", DropKeys.LeftButton, All))
        Assert.AreEqual(DropEffects.Copy, DropRules.Choose({"D:\src\a.md"}, "C:\dest", DropKeys.LeftButton, All))
        Assert.AreEqual(DropEffects.Copy, DropRules.Choose({"C:\src\a.md", "D:\b.md"}, "C:\dest", DropKeys.LeftButton, All), "1 つでも違えばコピー")
        Assert.AreEqual(DropEffects.Move, DropRules.Choose({"\\server\share\a.md"}, "\\?\UNC\SERVER\share\dest", DropKeys.LeftButton, All))
        Assert.AreEqual(DropEffects.Copy, DropRules.Choose({"\\server\other\a.md"}, "\\server\share\dest", DropKeys.LeftButton, All), "同じサーバーの別の共有")
        Assert.AreEqual(DropEffects.Copy, DropRules.Choose(New String() {}, "C:\dest", DropKeys.LeftButton, All), "実体のないもの・画像")
    End Sub

    ''' <summary>元のアプリが許さない動きは、既定なら次の動きにする。</summary>
    <TestMethod>
    Public Sub DefaultFallsBackToAllowedEffect()
        Assert.AreEqual(DropEffects.Copy, DropRules.Choose({"C:\src\a.md"}, "C:\dest", DropKeys.None, DropEffects.Copy Or DropEffects.Link))
        Assert.AreEqual(DropEffects.Move, DropRules.Choose({"D:\src\a.md"}, "C:\dest", DropKeys.None, DropEffects.Move))
        Assert.AreEqual(DropEffects.Link, DropRules.Choose({"D:\src\a.md"}, "C:\dest", DropKeys.None, DropEffects.Link))
        Assert.AreEqual(DropEffects.None, DropRules.Choose({"D:\src\a.md"}, "C:\dest", DropKeys.None, DropEffects.None))
    End Sub

    ''' <summary>Ctrl はコピー、Shift は移動、Alt か Ctrl+Shift はショートカット。許されなければ落とせない。</summary>
    <TestMethod>
    Public Sub KeysChooseEffect()
        Assert.AreEqual(DropEffects.Copy, DropRules.Choose({"C:\src\a.md"}, "C:\dest", DropKeys.LeftButton Or DropKeys.Control, All))
        Assert.AreEqual(DropEffects.Move, DropRules.Choose({"D:\src\a.md"}, "C:\dest", DropKeys.LeftButton Or DropKeys.Shift, All))
        Assert.AreEqual(DropEffects.Link, DropRules.Choose({"C:\src\a.md"}, "C:\dest", DropKeys.LeftButton Or DropKeys.Alt, All))
        Assert.AreEqual(DropEffects.Link, DropRules.Choose({"C:\src\a.md"}, "C:\dest", DropKeys.Control Or DropKeys.Shift, All))
        Assert.AreEqual(DropEffects.None, DropRules.Choose({"C:\src\a.md"}, "C:\dest", DropKeys.Shift, DropEffects.Copy), "許されない移動")
        Assert.AreEqual(DropEffects.None, DropRules.ByKeys(DropKeys.LeftButton Or DropKeys.RightButton))
    End Sub

    ''' <summary>ドライブ・共有の取り出し。</summary>
    <TestMethod>
    Public Sub FindsVolume()
        Assert.AreEqual("C:", DropRules.VolumeOf("C:\a\b"))
        Assert.AreEqual("C:", DropRules.VolumeOf("\\?\C:\a"))
        Assert.AreEqual("\\server\share", DropRules.VolumeOf("\\server\share\a\b"))
        Assert.AreEqual("\\server\share", DropRules.VolumeOf("\\?\UNC\server\share"))
        Assert.IsNull(DropRules.VolumeOf("relative\path"))
        Assert.IsNull(DropRules.VolumeOf(Nothing))
        Assert.IsFalse(DropRules.SameVolume(New String() {}, "C:\dest"))
    End Sub

    ''' <summary>自分の中・同じフォルダへの移動は落とせない（貼り付けと同じ）。ショートカットは自分自身の上にだけ作らない。</summary>
    <TestMethod>
    Public Sub FindsProblems()
        Assert.AreEqual(PasteProblem.None, DropRules.Problem({"C:\src\a.md"}, "C:\dest", DropEffects.Copy))
        Assert.AreEqual(PasteProblem.IntoItself, DropRules.Problem({"C:\src"}, "C:\src\sub", DropEffects.Move))
        Assert.AreEqual(PasteProblem.AlreadyThere, DropRules.Problem({"C:\dest\a.md"}, "C:\dest", DropEffects.Move))
        Assert.AreEqual(PasteProblem.None, DropRules.Problem({"C:\dest\a.md"}, "C:\dest", DropEffects.Copy), "同じフォルダへのコピーは名前を変えて作る")
        Assert.AreEqual(PasteProblem.None, DropRules.Problem({"C:\dest\a.md"}, "C:\dest", DropEffects.Link))
        Assert.AreEqual(PasteProblem.IntoItself, DropRules.Problem({"C:\dest\"}, "c:\Dest", DropEffects.Link), "自分自身の上にショートカットは作らない")
        Assert.AreEqual(PasteProblem.None, DropRules.Problem({"C:\a"}, "C:\a\b", DropEffects.Link), "祖先へのショートカットは中に作れる")
        Assert.AreEqual(PasteProblem.NoItems, DropRules.Problem({"relative"}, "C:\dest", DropEffects.Link))
        Assert.AreEqual(PasteProblem.NoItems, DropRules.Problem({"C:\a.md"}, "relative", DropEffects.Copy))
    End Sub

End Class
