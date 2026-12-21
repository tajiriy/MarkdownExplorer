Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ドライブ／ネットワークの一覧の場所の印と、そこへの移り方（02 §5.1・§5.7。M4-266）。</summary>
<TestClass>
Public Class DriveListLocationTests

    ''' <summary>印は大文字小文字を区別せずに見分け、似た文字列・空・Nothing は印ではない。</summary>
    <TestMethod>
    Public Sub RecognizesMarker()
        Assert.IsTrue(DriveListLocation.IsPath(DriveListLocation.Path))
        Assert.IsTrue(DriveListLocation.IsPath(DriveListLocation.Path.ToLowerInvariant()))
        Assert.IsFalse(DriveListLocation.IsPath(Nothing))
        Assert.IsFalse(DriveListLocation.IsPath(""))
        Assert.IsFalse(DriveListLocation.IsPath("C:\"))
        Assert.IsFalse(DriveListLocation.IsPath(DriveListLocation.Path & "\"))
        Assert.IsFalse(DriveListLocation.IsPath(DriveListLocation.DisplayName))
    End Sub

    ''' <summary>印はパスとして扱われない（FolderPath の関数は Nothing・False を返す）。</summary>
    <TestMethod>
    Public Sub MarkerIsNotAPath()
        Assert.IsNull(FolderPath.Normalize(DriveListLocation.Path))
        Assert.IsNull(FolderPath.GetParent(DriveListLocation.Path))
        Assert.IsNull(FolderPath.GetName(DriveListLocation.Path))
        Assert.IsFalse(FolderPath.IsSameOrUnder(DriveListLocation.Path, "C:\"))
        Assert.IsFalse(FolderPath.IsSameOrUnder("C:\a", DriveListLocation.Path))
    End Sub

    ''' <summary>上へ: 親があれば親、ドライブ・共有の直下ならドライブの一覧、ドライブの一覧・絶対パスでないなら押せない。</summary>
    <TestMethod>
    Public Sub FindsUpTarget()
        Assert.AreEqual("C:\", DriveListLocation.UpTarget("C:\a"))
        Assert.AreEqual("C:\a", DriveListLocation.UpTarget("C:\a\b\"))
        Assert.AreEqual(DriveListLocation.Path, DriveListLocation.UpTarget("C:\"))
        Assert.AreEqual(DriveListLocation.Path, DriveListLocation.UpTarget("c:\"))
        Assert.AreEqual(DriveListLocation.Path, DriveListLocation.UpTarget("C:"))
        Assert.AreEqual("\\nas\share", DriveListLocation.UpTarget("\\nas\share\x"))
        Assert.AreEqual(DriveListLocation.Path, DriveListLocation.UpTarget("\\nas\share"))
        Assert.AreEqual(DriveListLocation.Path, DriveListLocation.UpTarget("\\nas\share\"))
        Assert.IsNull(DriveListLocation.UpTarget(DriveListLocation.Path))
        Assert.IsNull(DriveListLocation.UpTarget("relative\folder"))
        Assert.IsNull(DriveListLocation.UpTarget(""))
        Assert.IsNull(DriveListLocation.UpTarget(Nothing))
    End Sub

    ''' <summary>来た道の行: 前の場所のある根のうち一番長いもの。当たらない・前がドライブの一覧なら Nothing。</summary>
    <TestMethod>
    Public Sub FindsRowToward()
        Dim roots As String() = {"C:\", "D:\", "\\nas\share", "\\nas\share\deep"}
        Assert.AreEqual("C:\", DriveListLocation.RowToward("C:\Users\a", roots))
        Assert.AreEqual("C:\", DriveListLocation.RowToward("c:\", roots))
        Assert.AreEqual("D:\", DriveListLocation.RowToward("D:\x", roots))
        Assert.AreEqual("\\nas\share", DriveListLocation.RowToward("\\NAS\Share\a", roots))
        Assert.AreEqual("\\nas\share\deep", DriveListLocation.RowToward("\\nas\share\deep\b", roots), "入れ子なら深いほう")
        Assert.IsNull(DriveListLocation.RowToward("E:\a", roots))
        Assert.IsNull(DriveListLocation.RowToward("\\nas\other", roots))
        Assert.IsNull(DriveListLocation.RowToward(DriveListLocation.Path, roots))
        Assert.IsNull(DriveListLocation.RowToward(Nothing, roots))
        Assert.IsNull(DriveListLocation.RowToward("C:\a", Nothing))
    End Sub

End Class
