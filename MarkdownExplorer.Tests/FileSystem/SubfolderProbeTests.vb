Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SubfolderProbeTests

    Private Shared Function Folder(name As String, Optional attributes As FileAttributes = FileAttributes.Directory) As FileEntry
        Return New FileEntry(name, attributes Or FileAttributes.Directory, 0, New DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc))
    End Function

    ''' <summary>サブフォルダがあるかだけを見る（ファイルだけ・空のフォルダは「ない」）。</summary>
    <TestMethod>
    Public Sub FindsSubfoldersOnly()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFolder("C:\r\withSub").AddFolder("C:\r\withSub\child").AddFolder("C:\r\filesOnly").AddFile("C:\r\filesOnly\a.md", 1).AddFolder("C:\r\empty")
        Assert.IsTrue(SubfolderProbe.HasSubfolder(enumerator, "C:\r\withSub", False, CancellationToken.None))
        Assert.IsFalse(SubfolderProbe.HasSubfolder(enumerator, "C:\r\filesOnly", False, CancellationToken.None))
        Assert.IsFalse(SubfolderProbe.HasSubfolder(enumerator, "C:\r\empty", False, CancellationToken.None))
        Dim results As Boolean?() = SubfolderProbe.Probe(enumerator, "C:\r", {Folder("withSub"), Folder("filesOnly"), Folder("empty")}, False, CancellationToken.None)
        CollectionAssert.AreEqual(New Boolean?() {True, False, False}, results)
    End Sub

    ''' <summary>隠し・システムのフォルダは、隠しファイルを出さないときは数えない（一覧・ツリーに出ないので）。</summary>
    <TestMethod>
    Public Sub HiddenFoldersCountOnlyWhenShown()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFolder("C:\r\a").AddFolder("C:\r\a\.git", FileAttributes.Directory Or FileAttributes.Hidden)
        enumerator.AddFolder("C:\r\b").AddFolder("C:\r\b\sys", FileAttributes.Directory Or FileAttributes.System)
        Assert.IsFalse(SubfolderProbe.HasSubfolder(enumerator, "C:\r\a", False, CancellationToken.None))
        Assert.IsTrue(SubfolderProbe.HasSubfolder(enumerator, "C:\r\a", True, CancellationToken.None))
        Assert.IsFalse(SubfolderProbe.HasSubfolder(enumerator, "C:\r\b", False, CancellationToken.None))
        Assert.IsTrue(SubfolderProbe.HasSubfolder(enumerator, "C:\r\b", True, CancellationToken.None))
    End Sub

    ''' <summary>最初のサブフォルダが見つかったら、列挙をやめる（後ろの項目は読まない）。</summary>
    <TestMethod>
    Public Sub StopsAtFirstSubfolder()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFolder("C:\r\a").AddFolder("C:\r\a\first").AddFile("C:\r\a\later.md", 1)
        ' 1 件目（フォルダ）を返した後に投げる。やめていれば投げない
        enumerator.FailAt("C:\r\a", 1, New IOException("読んではいけない"))
        Assert.IsTrue(SubfolderProbe.HasSubfolder(enumerator, "C:\r\a", False, CancellationToken.None))
    End Sub

    ''' <summary>読めないフォルダは「ない」（開いても中身は出ないので、印を出さない）。結果は渡した順。</summary>
    <TestMethod>
    Public Sub UnreadableFoldersHaveNoSubfolders()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFolder("C:\r\denied").AddFolder("C:\r\denied\x").AddFolder("C:\r\ok").AddFolder("C:\r\ok\y")
        enumerator.FailAt("C:\r\denied", 0, New UnauthorizedAccessException())
        Dim results As Boolean?() = SubfolderProbe.Probe(enumerator, "C:\r", {Folder("denied"), Folder("ok"), Folder("missing")}, False, CancellationToken.None)
        CollectionAssert.AreEqual(New Boolean?() {False, True, False}, results)
    End Sub

    ''' <summary>リンク（ジャンクションなど）と、クラウドのみのフォルダは調べない（Nothing。中を列挙しない）。</summary>
    <TestMethod>
    Public Sub SkipsLinksAndCloudOnlyFolders()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFolder("C:\r\link").AddFolder("C:\r\link\x").AddFolder("C:\r\cloud").AddFolder("C:\r\cloud\y").AddFolder("C:\r\plain").AddFolder("C:\r\plain\z")
        Dim enumerated As New List(Of String)()
        enumerator.OnEnumerate = Sub(path) enumerated.Add(path)
        Dim recallOnDataAccess As FileAttributes = CType(&H400000, FileAttributes)
        Dim results As Boolean?() = SubfolderProbe.Probe(enumerator, "C:\r",
            {Folder("link", FileAttributes.ReparsePoint), Folder("cloud", recallOnDataAccess), Folder("plain")}, False, CancellationToken.None)
        CollectionAssert.AreEqual(New Boolean?() {Nothing, Nothing, True}, results)
        CollectionAssert.AreEqual({"C:\r\plain"}, enumerated)
        Assert.IsFalse(SubfolderProbe.CanProbe(Folder("offline", FileAttributes.Offline)))
        Assert.IsFalse(SubfolderProbe.CanProbe(New FileEntry("file.md", FileAttributes.Archive, 1, DateTime.UtcNow)))
        Assert.IsFalse(SubfolderProbe.CanProbe(Nothing))
    End Sub

    ''' <summary>
    ''' 時間が尽きたら（止めるトークンが取り消されたら）、調べている途中のフォルダ（列挙の途中でも止める）と残りは Nothing（呼び出し側は
    ''' 「分からない」として印を出す）。取り消しは外へ出さない。
    ''' </summary>
    <TestMethod>
    Public Sub LeavesTheRestUnknownWhenTimeIsUp()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFolder("C:\r\a").AddFolder("C:\r\a\x").AddFolder("C:\r\b").AddFile("C:\r\big\1.md", 1).AddFile("C:\r\big\2.md", 1).
            AddFolder("C:\r\c").AddFolder("C:\r\c\z")
        Dim folders As FileEntry() = {Folder("a"), Folder("b"), Folder("big"), Folder("c")}
        Dim enumerated As New List(Of String)()
        Using budget As New CancellationTokenSource()
            ' ファイルの多いフォルダ（big）を列挙し始めたところで時間が尽きる
            enumerator.OnEnumerate = Sub(path)
                                         enumerated.Add(path)
                                         If path = "C:\r\big" Then budget.Cancel()
                                     End Sub
            Dim results As Boolean?() = SubfolderProbe.Probe(enumerator, "C:\r", folders, False, budget.Token)
            CollectionAssert.AreEqual(New Boolean?() {True, False, Nothing, Nothing}, results)
            CollectionAssert.AreEqual({"C:\r\a", "C:\r\b", "C:\r\big"}, enumerated, "時間が尽きた後は列挙しない")
        End Using
        enumerator.OnEnumerate = Nothing
        Using spent As New CancellationTokenSource()
            spent.Cancel()
            CollectionAssert.AreEqual(New Boolean?() {Nothing}, SubfolderProbe.Probe(enumerator, "C:\r", {Folder("a")}, False, spent.Token))
        End Using
        Assert.AreEqual(0, SubfolderProbe.Probe(enumerator, "C:\r", Array.Empty(Of FileEntry)(), False, CancellationToken.None).Length)
    End Sub

End Class
