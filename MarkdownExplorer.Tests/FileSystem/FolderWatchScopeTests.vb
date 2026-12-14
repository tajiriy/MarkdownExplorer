Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>フォルダの変更の監視を張る範囲（長いパスのフォルダは、短い祖先に配下ごと張って絞る。04 §4.4）。</summary>
<TestClass>
Public Class FolderWatchScopeTests

    Private Shared ReadOnly Base As String = "C:\work\" & New String("d"c, 60) & "1\" & New String("e"c, 60) & "2"

    Private Shared ReadOnly Middle As String = Base & "\" & New String("f"c, 60) & "3"

    Private Shared ReadOnly Deep As String = Middle & "\" & New String("g"c, 60) & "4"

    ''' <summary>短いフォルダは、そのフォルダの直下だけに張り、すべての知らせが関わる。</summary>
    <TestMethod>
    Public Sub ShortFolderWatchesItself()
        Dim scope As FolderWatchScope = FolderWatchScope.Create("C:\data\docs\")
        Assert.AreEqual("C:\data\docs", scope.WatchPath)
        Assert.AreEqual("C:\data\docs", scope.Folder)
        Assert.IsFalse(scope.IncludeSubdirectories)
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Created, "C:\data\docs\a.md", Nothing))
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Changed, Nothing, Nothing), "直下だけなら絞らない")
        Assert.IsNull(FolderWatchScope.Create("relative\docs"))
    End Sub

    ''' <summary>境界: 247 文字までは直下に張り、248 文字から祖先に張る。</summary>
    <TestMethod>
    Public Sub WatchesAncestorFrom248()
        Dim folder247 As String = Base & "\" & New String("h"c, 247 - Base.Length - 1)
        Assert.AreEqual(247, folder247.Length)
        Assert.IsFalse(FolderWatchScope.Create(folder247).IncludeSubdirectories)
        Dim folder248 As String = folder247 & "h"
        Dim scope As FolderWatchScope = FolderWatchScope.Create(folder248 & "\")
        Assert.IsTrue(scope.IncludeSubdirectories, "末尾の区切りは除いて数える")
        Assert.AreEqual(Base, scope.WatchPath)
        Assert.AreEqual(folder248, scope.Folder)
    End Sub

    ''' <summary>
    ''' 248 文字以上のフォルダは、いちばん近い 248 文字未満の祖先に配下ごと張る（親も長ければ、さらに上へ）。知らせは、直下の項目の変更と、フォルダ自身・その上の
    ''' フォルダの削除・名前の変更だけに絞る（孫・隣のフォルダの中・上のフォルダの更新日時は関わらない）。<c>\\?\</c> 付きでもふだんの形にする。
    ''' </summary>
    <TestMethod>
    Public Sub LongFolderWatchesShortAncestor()
        Assert.IsTrue(Deep.Length >= FolderWatchScope.MaxWatchPath)
        Dim scope As FolderWatchScope = FolderWatchScope.Create("\\?\" & Deep)
        Assert.AreEqual(Deep, scope.Folder)
        Assert.IsTrue(scope.IncludeSubdirectories)
        Assert.AreEqual(Middle, scope.WatchPath, "いちばん近い短い祖先")
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Created, Deep & "\a.md", Nothing), "直下の項目")
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Renamed, Deep & "\B.md", Deep & "\a.md"), "直下の名前の変更")
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Renamed, Middle & "\moved.md", Deep & "\a.md"), "直下から出た（前のパスだけが直下）")
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Changed, Deep & "\sub", Nothing), "直下のフォルダ（中が変わると更新日時が変わる）")
        Assert.IsFalse(scope.Touches(WatcherChangeTypes.Created, Deep & "\sub\x.md", Nothing), "孫")
        Assert.IsFalse(scope.Touches(WatcherChangeTypes.Created, Middle & "\other\x.md", Nothing), "隣のフォルダの中")
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Deleted, Deep.ToUpperInvariant(), Nothing), "フォルダ自身の削除（大文字小文字は区別しない）")
        Assert.IsFalse(scope.Touches(WatcherChangeTypes.Changed, Deep, Nothing), "フォルダ自身の更新日時（直下の項目の知らせで読み直す）")
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Renamed, Base & "\renamed", Middle), "上のフォルダの名前の変更")
        Assert.IsTrue(scope.Touches(WatcherChangeTypes.Deleted, Middle, Nothing), "上のフォルダの削除")
        Assert.IsFalse(scope.Touches(WatcherChangeTypes.Changed, Middle, Nothing), "上のフォルダの更新日時（隣に項目ができた）")
        Assert.IsFalse(scope.Touches(WatcherChangeTypes.Created, Middle & "\sibling", Nothing), "隣のフォルダができた")
        Assert.IsFalse(scope.Touches(WatcherChangeTypes.Deleted, Deep & "x", Nothing), "名前が前方一致するだけの隣")

        ' 親もまだ長ければ、さらに上へたどる
        Dim deeper As String = Deep & "\" & New String("i"c, 60) & "5"
        Assert.AreEqual(Middle, FolderWatchScope.Create(deeper).WatchPath, "親（Deep）も長いので、その上の短い祖先")
    End Sub

    ''' <summary>張れる祖先がドライブの直下・共有しかないなら、張らない（全体を配下ごと監視しない）。UNC は <c>\\?\UNC\</c> 付きでも同じ。</summary>
    <TestMethod>
    Public Sub DoesNotWatchWholeDriveOrShare()
        Assert.IsNull(FolderWatchScope.Create("C:\" & New String("x"c, 250) & "\y"))
        Assert.IsNotNull(FolderWatchScope.Create("C:\"), "ドライブの直下そのものは短いので、直下だけに張る")
        Assert.IsNull(FolderWatchScope.Create("\\server\share\" & New String("x"c, 240) & "\y"))
        Assert.IsNull(FolderWatchScope.Create("\\?\UNC\server\share\" & New String("x"c, 240) & "\y"))
        Dim unc As FolderWatchScope = FolderWatchScope.Create("\\?\UNC\server\share\a\" & New String("x"c, 240))
        Assert.AreEqual("\\server\share\a", unc.WatchPath, "共有の下のフォルダには張る")
    End Sub

    ''' <summary>zip を表示しているときは、その zip の作成・変更・削除・名前の変更（前か後）だけを通す。大文字と小文字は区別しない（M4-106。M4-208）。</summary>
    <TestMethod>
    Public Sub TouchesOnlyTheWatchedFile()
        Const Zip As String = "C:\a\b.zip"
        Assert.IsTrue(FolderWatchScope.TouchesFile(Zip, "C:\a\B.ZIP", Nothing))
        Assert.IsTrue(FolderWatchScope.TouchesFile(Zip, "C:\a\c.zip", "C:\a\b.zip"))
        Assert.IsFalse(FolderWatchScope.TouchesFile(Zip, "C:\a\c.txt", Nothing))
        Assert.IsFalse(FolderWatchScope.TouchesFile(Zip, "C:\a\d.zip", "C:\a\c.zip"))
    End Sub

End Class
