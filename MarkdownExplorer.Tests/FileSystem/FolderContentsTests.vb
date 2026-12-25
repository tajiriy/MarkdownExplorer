Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FolderContentsTests

    ''' <summary>右クリックメニューの空打ちの対象（M3-54）: 最初の、クラウドのみでないファイル。フォルダとクラウドのみのファイルは飛ばし、なければ Nothing。</summary>
    <TestMethod>
    Public Sub FindsFirstLocalFile()
        Dim cloud As FileAttributes = FileAttributes.Archive Or CType(&H400000, FileAttributes)
        Dim contents As New FolderContents("D:\docs", {
            New FileEntry("sub", FileAttributes.Directory, 0, DateTime.UtcNow),
            New FileEntry("cloud.md", cloud, 10, DateTime.UtcNow),
            New FileEntry("local.md", FileAttributes.Archive, 10, DateTime.UtcNow)})
        Assert.AreEqual("local.md", contents.FirstLocalFile().Name)
        Assert.IsNull(New FolderContents("D:\docs", {New FileEntry("cloud.md", cloud, 10, DateTime.UtcNow)}).FirstLocalFile())
        Assert.IsNull(New FolderContents("D:\docs", Array.Empty(Of FileEntry)()).FirstLocalFile())
    End Sub

    <TestMethod>
    Public Sub FoldersFirstThenNameIgnoringCase()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFile("C:\r\b.md", 1).AddFile("C:\r\A.txt", 1).AddFolder("C:\r\zeta").AddFolder("C:\r\Alpha")
        Dim contents As FolderContents = FolderContents.Load(enumerator, "C:\r", False, CancellationToken.None)
        CollectionAssert.AreEqual({"Alpha", "zeta", "A.txt", "b.md"}, contents.Entries.Select(Function(entry) entry.Name).ToArray())
        Assert.AreEqual("C:\r", contents.Path)
    End Sub

    ''' <summary>名前の数字は数として比べる（M1-13）。並べ替えた中身も同じフォルダを指す。</summary>
    <TestMethod>
    Public Sub NaturalOrderAndSorted()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFile("C:\r\file10.md", 1).AddFile("C:\r\file2.md", 3).AddFolder("C:\r\folder_10").AddFolder("C:\r\folder_2")
        Dim contents As FolderContents = FolderContents.Load(enumerator, "C:\r", False, CancellationToken.None)
        CollectionAssert.AreEqual({"folder_2", "folder_10", "file2.md", "file10.md"}, contents.Entries.Select(Function(entry) entry.Name).ToArray())
        Dim bySize As FolderContents = contents.Sorted(SortColumn.Size, True)
        Assert.AreEqual("C:\r", bySize.Path)
        CollectionAssert.AreEqual({"folder_10", "folder_2", "file2.md", "file10.md"}, bySize.Entries.Select(Function(entry) entry.Name).ToArray())
        Assert.AreEqual("file10.md", contents.Entries(3).Name, "元の中身は変えない")
    End Sub

    ''' <summary>既定では隠し・システムの項目を除く（M1-21 で切り替える）。</summary>
    <TestMethod>
    Public Sub HidesHiddenAndSystemUnlessRequested()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFile("C:\r\visible.md", 1).AddFile("C:\r\hidden.md", 1, FileAttributes.Hidden).AddFile("C:\r\desktop.ini", 1, FileAttributes.Hidden Or FileAttributes.System)
        CollectionAssert.AreEqual({"visible.md"}, FolderContents.Load(enumerator, "C:\r", False, CancellationToken.None).Entries.Select(Function(entry) entry.Name).ToArray())
        Assert.AreEqual(3, FolderContents.Load(enumerator, "C:\r", True, CancellationToken.None).Entries.Count)
    End Sub

    <TestMethod>
    Public Sub PropagatesEnumerationErrors()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFile("C:\r\a.md", 1).FailAt("C:\r", 0, New UnauthorizedAccessException("拒否"))
        Assert.ThrowsExactly(Of UnauthorizedAccessException)(
            Sub()
                FolderContents.Load(enumerator, "C:\r", False, CancellationToken.None)
            End Sub)
    End Sub

    <TestMethod>
    Public Sub EmptyFolderAndCancellation()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFolder("C:\r\empty").AddFile("C:\r\a.md", 1)
        Assert.AreEqual(0, FolderContents.Load(enumerator, "C:\r\empty", False, CancellationToken.None).Entries.Count)
        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(
                Sub()
                    FolderContents.Load(enumerator, "C:\r", False, source.Token)
                End Sub)
        End Using
    End Sub

    ''' <summary>
    ''' 時間のかかる読み込みは、途中の中身を知らせる（M4-384）。最初は <see cref="ListingProgress.FirstDelay"/> の後、次は <see cref="ListingProgress.Interval"/> の後。
    ''' 知らせる中身は、そこまでに読んだ項目を名前の順に並べたもので、後の項目の読み込みで変わらない。隠しの項目は数えない。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsPartialContentsWhileSlow()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFile("C:\r\e.md", 1).AddFile("C:\r\hidden.md", 1, FileAttributes.Hidden).AddFolder("C:\r\z").AddFile("C:\r\b.md", 1).
            AddFile("C:\r\a.md", 1).AddFile("C:\r\c.md", 1)
        ' 項目を読むたび（隠しを除く 5 回）の時刻（ミリ秒）。知らせた回は、並べ終えた時刻をもう 1 回読む
        Dim times As New Queue(Of Integer)({100, 300, 300, 800, 1299, 1300, 1300})
        Dim reports As New List(Of FolderContents)()
        Dim progress As New ListingProgress(Sub(partialContents) reports.Add(partialContents), Function() TimeSpan.FromMilliseconds(times.Dequeue()))
        Dim contents As FolderContents = FolderContents.Load(enumerator, "C:\r", False, CancellationToken.None, progress)
        Assert.AreEqual(2, reports.Count)
        CollectionAssert.AreEqual({"z", "e.md"}, reports(0).Entries.Select(Function(entry) entry.Name).ToArray())
        CollectionAssert.AreEqual({"z", "a.md", "b.md", "c.md", "e.md"}, reports(1).Entries.Select(Function(entry) entry.Name).ToArray())
        Assert.AreEqual("C:\r", reports(0).Path)
        CollectionAssert.AreEqual({"z", "a.md", "b.md", "c.md", "e.md"}, contents.Entries.Select(Function(entry) entry.Name).ToArray())
        Assert.AreEqual(0, times.Count)
    End Sub

    ''' <summary>並べ直すのに時間がかかるときは、次に知らせるまでの間を、かかった時間の 10 倍にする（M4-384）。</summary>
    <TestMethod>
    Public Sub WidensReportIntervalWhenReportingIsCostly()
        Dim enumerator As New FakeDirectoryEnumerator()
        enumerator.AddFile("C:\r\a.md", 1).AddFile("C:\r\b.md", 1).AddFile("C:\r\c.md", 1)
        ' 1 件目で知らせる（300 → 800。かかった 500 ms の 10 倍の 5 秒を空けて、次は 5800）
        Dim times As New Queue(Of Integer)({300, 800, 5799, 5800, 5800})
        Dim counts As New List(Of Integer)()
        Dim progress As New ListingProgress(Sub(partialContents) counts.Add(partialContents.Entries.Count), Function() TimeSpan.FromMilliseconds(times.Dequeue()))
        FolderContents.Load(enumerator, "C:\r", False, CancellationToken.None, progress)
        CollectionAssert.AreEqual({1, 3}, counts)
        Assert.AreEqual(0, times.Count)
    End Sub

    ''' <summary>名前を変え終えた後の差し替え（M4-102）: 位置・属性・大きさ・更新日時はそのまま。大文字小文字を区別せずに探し、なければ Nothing。元は変えない。</summary>
    <TestMethod>
    Public Sub WithRenamedKeepsPositionAndAttributes()
        Dim time As New DateTime(2026, 12, 10, 1, 2, 3, DateTimeKind.Utc)
        Dim contents As New FolderContents("D:\docs", {
            New FileEntry("sub", FileAttributes.Directory, 0, time),
            New FileEntry("b.md", FileAttributes.Archive Or FileAttributes.Hidden, 42, time),
            New FileEntry("c.md", FileAttributes.Archive, 7, time)})
        Dim renamed As FolderContents = contents.WithRenamed("B.MD", "zz.md")
        Assert.AreEqual("D:\docs", renamed.Path)
        CollectionAssert.AreEqual({"sub", "zz.md", "c.md"}, renamed.Entries.Select(Function(entry) entry.Name).ToArray())
        Assert.AreEqual(FileAttributes.Archive Or FileAttributes.Hidden, renamed.Entries(1).Attributes)
        Assert.AreEqual(42L, renamed.Entries(1).Size)
        Assert.AreEqual(time, renamed.Entries(1).LastWriteTimeUtc)
        Assert.AreSame(contents.Entries(0), renamed.Entries(0))
        Assert.AreEqual("b.md", contents.Entries(1).Name, "元の中身は変えない")
        Assert.IsNull(contents.WithRenamed("none.md", "x.md"))
        Assert.AreEqual("新しい名前", contents.WithRenamed("sub", "新しい名前").Entries(0).Name)
    End Sub

    ''' <summary>大きさは KB 単位で切り上げ、桁区切りを付ける（標準エクスプローラと同じ）。フォルダは空。</summary>
    <TestMethod>
    Public Sub FormatsSizeInKilobytes()
        Assert.AreEqual("0 KB", FolderContents.FormatSize(New FileEntry("a", FileAttributes.Archive, 0, DateTime.UtcNow)))
        Assert.AreEqual("1 KB", FolderContents.FormatSize(New FileEntry("a", FileAttributes.Archive, 1, DateTime.UtcNow)))
        Assert.AreEqual("1 KB", FolderContents.FormatSize(New FileEntry("a", FileAttributes.Archive, 1024, DateTime.UtcNow)))
        Assert.AreEqual("1,206 KB", FolderContents.FormatSize(New FileEntry("a", FileAttributes.Archive, 1234567, DateTime.UtcNow)))
        Assert.AreEqual("", FolderContents.FormatSize(New FileEntry("d", FileAttributes.Directory, 0, DateTime.UtcNow)))
    End Sub

    ''' <summary>名前の項目の位置は、大文字と小文字を区別せず、前のものを返す。なければ -1（一覧で項目を選ぶ。M4-204）。</summary>
    <TestMethod>
    Public Sub FindsIndexOfNameIgnoringCase()
        Dim contents As New FolderContents("C:\a", {
            New FileEntry("Docs", FileAttributes.Directory, 0, DateTime.UtcNow),
            New FileEntry("readme.md", FileAttributes.Archive, 1, DateTime.UtcNow),
            New FileEntry("README.md", FileAttributes.Archive, 2, DateTime.UtcNow)})
        Assert.AreEqual(0, contents.IndexOf("docs"))
        Assert.AreEqual(1, contents.IndexOf("ReadMe.MD"))
        Assert.AreEqual(-1, contents.IndexOf("none.md"))
        Assert.AreEqual(-1, contents.IndexOf(Nothing))
        Assert.AreEqual(-1, New FolderContents("C:\b", New List(Of FileEntry)()).IndexOf("x"))
    End Sub

End Class
