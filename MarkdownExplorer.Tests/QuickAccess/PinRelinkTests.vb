Imports System.Diagnostics
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>リンク切れのピンの付け替え先の候補（02 §4.2、M1-95）。</summary>
<TestClass>
Public Class PinRelinkTests

    Private Shared Function Add(index As NameIndex, parent As Integer, name As String, isFolder As Boolean) As Integer
        Return index.Add(parent, name, If(isFolder, EntryFlags.Directory, EntryFlags.None), 0US, 0, 0)
    End Function

    ''' <summary>同じ名前・同じ種類の項目を、親のフォルダの名前が後ろから多く一致する順、次にパスの短い順に返す。元の場所・削除済みは除く。</summary>
    <TestMethod>
    Public Sub RanksSameNamedItemsByCloseness()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = Add(index, -1, "D:\work", True)
        Dim projectA As Integer = Add(index, root, "ProjectA", True)
        Dim archive As Integer = Add(index, root, "archive", True)
        Dim movedA As Integer = Add(index, archive, "ProjectA", True)
        Add(index, Add(index, movedA, "docs", True), "spec.md", False)
        Add(index, Add(index, projectA, "Docs", True), "SPEC.md", False)
        Dim other As Integer = Add(index, root, "other", True)
        Add(index, other, "spec.md", False)
        Add(index, root, "spec.md", True)
        Dim deleted As Integer = Add(index, root, "trash", True)
        Add(index, deleted, "spec.md", False)
        index.Delete(deleted)

        ' 元は D:\work\old\ProjectA\docs\spec.md（old が消えた）
        Dim candidates As List(Of String) = PinRelink.FindCandidates(index, "D:\work\old\ProjectA\docs\spec.md", False)
        CollectionAssert.AreEqual({"D:\work\ProjectA\Docs\SPEC.md", "D:\work\archive\ProjectA\docs\spec.md", "D:\work\other\spec.md"}, candidates.ToArray(),
                                  "ProjectA\docs が一致するものが先（大文字小文字は問わない）。同じ数なら短い順。フォルダの spec.md と削除済みは除く")
        Assert.AreEqual(1, PinRelink.FindCandidates(index, "D:\work\old\ProjectA\docs\spec.md", False, limit:=1).Count)
        CollectionAssert.AreEqual({"D:\work\other\spec.md", "D:\work\ProjectA\Docs\SPEC.md", "D:\work\archive\ProjectA\docs\spec.md"},
                                  PinRelink.FindCandidates(index, "E:\elsewhere\spec.md", False).ToArray(), "親が一致しなければ、パスの短い順")
    End Sub

    ''' <summary>ルートのフォルダも、最後の部分の名前で候補になる。元の場所そのものは除く。名前がなければ空。</summary>
    <TestMethod>
    Public Sub IncludesRootsAndExcludesOriginal()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim projectRoot As Integer = Add(index, -1, "E:\ProjectA", True)
        Add(index, projectRoot, "readme.md", False)
        Dim work As Integer = Add(index, -1, "D:\work", True)
        Add(index, work, "ProjectA", True)
        CollectionAssert.AreEqual({"E:\ProjectA", "D:\work\ProjectA"}, PinRelink.FindCandidates(index, "F:\ProjectA", True).ToArray())
        CollectionAssert.AreEqual({"D:\work\ProjectA"}, PinRelink.FindCandidates(index, "e:\projecta\", True).ToArray(), "元の場所そのものは除く（末尾の区切りは問わない）")
        Assert.AreEqual(0, PinRelink.FindCandidates(index, "D:\", True).Count, "名前のない場所")
        Assert.AreEqual(0, PinRelink.FindCandidates(index, "D:\work\nothing.md", False).Count)
        Assert.AreEqual(0, PinRelink.FindCandidates(index, "F:\ProjectA", True, limit:=0).Count)
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PinRelink.FindCandidates(Nothing, "F:\ProjectA", True))
        Assert.ThrowsExactly(Of ArgumentException)(Function() PinRelink.FindCandidates(index, "", True))
    End Sub

    ''' <summary>共有（UNC）のルートは、共有の名前で比べる。元が共有のときも、その名前で探す。</summary>
    <TestMethod>
    Public Sub MatchesUncShareNames()
        Dim index As New NameIndex(New TextNormalizer(True))
        Add(index, -1, "\\nas2\share", True)
        Dim work As Integer = Add(index, -1, "D:\work", True)
        Add(index, work, "share", True)
        CollectionAssert.AreEqual({"\\nas2\share", "D:\work\share"}, PinRelink.FindCandidates(index, "\\nas\share", True).ToArray(), "親が一致しないので、短い順")
        Assert.AreEqual(0, PinRelink.FindCandidates(index, "\\nas", True).Count, "共有のない形は名前にしない")
    End Sub

    ''' <summary>
    ''' 表示用の表記のあるピン（07 §1 #315、M4-69）: 付け替えの候補はピンの照合用の表記（索引の表記）で探し、元の場所そのものを除く。付け替えると表示用の
    ''' 表記を消し、付け替え先で出す。
    ''' </summary>
    <TestMethod>
    Public Sub FindsCandidatesByMatchingPathOfPinWithDisplayPath()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim database As New AppDatabase(IO.Path.Combine(folder, "app.db"))
            database.Initialize()
            Dim pins As New PinStore(database)
            Dim pin As Pin = pins.AddPin("\\nas\share\docs", True, Nothing, "J:\docs")
            Dim index As New NameIndex(New TextNormalizer(True))
            Dim root As Integer = Add(index, -1, "\\nas\share", True)
            Add(index, root, "docs", True)
            Add(index, Add(index, root, "archive", True), "docs", True)
            CollectionAssert.AreEqual({"\\nas\share\archive\docs"}, PinRelink.FindCandidates(index, pin.Path, True).ToArray(), "照合用の表記で、元の場所を除く")
            Assert.IsTrue(pins.ChangePinPath(pin.Id, "\\nas\share\archive\docs", True))
            Dim relinked As Pin = pins.FindPin("\\nas\share\archive\docs")
            Assert.AreEqual("\\nas\share\archive\docs", relinked.DisplayPath)
            Assert.IsFalse(relinked.HasDisplayPath)
        Finally
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>100 万件の索引で、同じ名前が 5,000 件あっても、候補を探すのは目標（Release で 300 ms）以内（Debug は 5 倍まで）。</summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub FindsCandidatesQuicklyInLargeIndex()
        Dim synthetic As SyntheticIndex = SyntheticIndex.Build(1000000)
        Dim index As NameIndex = synthetic.Index
        Dim random As New Random(7)
        For i As Integer = 1 To 5000
            Add(index, synthetic.Folders(random.Next(synthetic.Folders.Count)), "README.md", False)
        Next
        PinRelink.FindCandidates(index, "E:\gone\README.md", False)
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim candidates As List(Of String) = PinRelink.FindCandidates(index, "E:\gone\README.md", False)
        watch.Stop()
        Assert.AreEqual(PinRelink.DefaultLimit, candidates.Count)
        Dim optimized As Boolean = Not GetType(NameIndex).Assembly.GetCustomAttributes(GetType(DebuggableAttribute), False).
            OfType(Of DebuggableAttribute)().Any(Function(attribute) attribute.IsJITOptimizerDisabled)
        Dim limit As Double = If(optimized, 300, 1500)
        Console.WriteLine("付け替え先の候補（100 万件、同じ名前 5,000 件）: {0:F0} ms（目標 {1:F0} ms）", watch.Elapsed.TotalMilliseconds, limit)
        Assert.IsTrue(watch.Elapsed.TotalMilliseconds <= limit, String.Format("{0:F0} ms", watch.Elapsed.TotalMilliseconds))
    End Sub

End Class
