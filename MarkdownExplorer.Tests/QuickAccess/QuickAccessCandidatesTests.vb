Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>候補表示の「よく使う」「最近使った」（02 §3.1・§4.3・§4.4、M1-86）。</summary>
<TestClass>
Public Class QuickAccessCandidatesTests

    Private _folder As String
    Private _now As DateTime
    Private _usage As UsageStore
    Private _recent As RecentStore
    Private _pins As PinStore

    <TestInitialize>
    Public Sub CreateStores()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        _now = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        _usage = New UsageStore(database, clock:=Function() _now)
        _recent = New RecentStore(database, Function() _now)
        _pins = New PinStore(database, Function() _now)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Sub Use(path As String, times As Integer, Optional isFolder As Boolean = True)
        For i As Integer = 1 To times
            _now = _now.AddMinutes(1)
            _usage.RecordUse(path, isFolder)
            _recent.RecordUse(path, isFolder)
        Next
    End Sub

    Private Function Describe() As String()
        Return QuickAccessCandidates.Select(_usage, _recent, _pins).Select(Function(candidate) candidate.Section.ToString() & ":" & candidate.Path).ToArray()
    End Function

    ''' <summary>よく使うは、ピン留め済みと「よく使うから外す」を除く。最近使ったは新しい順で、よく使うに出した場所は除く。</summary>
    <TestMethod>
    Public Sub SelectsFrequentAndRecentWithoutDuplicates()
        Use("D:\a", 3)
        Use("D:\pinned", 2)
        Use("D:\hidden", 2)
        Use("D:\b", 1)
        _pins.AddPin("d:\PINNED", True)
        Assert.IsTrue(_usage.SetHidden("D:\hidden", True))
        CollectionAssert.AreEqual({"Frequent:D:\a", "Frequent:D:\b", "Recent:D:\hidden", "Recent:D:\pinned"}, Describe())
        Assert.IsTrue(QuickAccessCandidates.Select(_usage, _recent).Any(Function(candidate) candidate.Section = CandidateSection.Frequent AndAlso candidate.Path = "D:\pinned"),
                      "ピンを渡さなければ除かない")
    End Sub

    ''' <summary>サイドバーの「よく使う」（M1-96）: 種類で絞り、ピン留め済みと「よく使うから外す」を除いて上位から。</summary>
    <TestMethod>
    Public Sub SelectsFrequentForSidebar()
        Use("D:\folder", 3)
        Use("D:\file.md", 2, isFolder:=False)
        Use("D:\pinned", 2)
        Use("D:\hidden", 4)
        _pins.AddPin("D:\pinned", True)
        Assert.IsTrue(_usage.SetHidden("D:\hidden", True))
        CollectionAssert.AreEqual({"D:\folder", "D:\file.md"}, QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\folder"}, QuickAccessCandidates.SelectFrequent(_usage, UsageKind.Folders, _pins).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\file.md"}, QuickAccessCandidates.SelectFrequent(_usage, UsageKind.Files, _pins).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\folder", "D:\pinned"}, QuickAccessCandidates.SelectFrequent(_usage, UsageKind.Folders).Select(Function(entry) entry.Path).ToArray(), "ピンを渡さなければ除かない")
        Assert.AreEqual(1, QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, count:=1).Count)
    End Sub

    ''' <summary>よく使うは 15 件、最近使ったは 20 件まで（既定）。件数は設定の値を渡せる（02 §10、07 §1 #184。M3-36）。</summary>
    <TestMethod>
    Public Sub LimitsCounts()
        For i As Integer = 1 To 40
            Use("D:\f" & i.ToString("D2", Globalization.CultureInfo.InvariantCulture), If(i <= 20, 3, 1), isFolder:=False)
        Next
        Dim candidates As List(Of CandidatePath) = QuickAccessCandidates.Select(_usage, _recent, _pins)
        Assert.AreEqual(15, candidates.Where(Function(candidate) candidate.Section = CandidateSection.Frequent).Count())
        Assert.AreEqual(20, candidates.Where(Function(candidate) candidate.Section = CandidateSection.Recent).Count())
        Assert.IsFalse(candidates(0).IsFolder)
        candidates = QuickAccessCandidates.Select(_usage, _recent, _pins, frequentCount:=5, recentCount:=7)
        Assert.AreEqual(5, candidates.Where(Function(candidate) candidate.Section = CandidateSection.Frequent).Count())
        Assert.AreEqual(7, candidates.Where(Function(candidate) candidate.Section = CandidateSection.Recent).Count())
        Assert.AreEqual(0, QuickAccessCandidates.Select(_usage, _recent, _pins, frequentCount:=0, recentCount:=0).Count)
        Assert.AreEqual(0, QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, count:=0).Count)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() QuickAccessCandidates.Select(_usage, _recent, _pins, frequentCount:=-1))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, count:=-1))
    End Sub

    ''' <summary>
    ''' 候補を表示用の行にする: 索引にある場所は索引の大きさ・更新日時で、ない場所は「まだ確かめていない」行にする（名前と場所はパスから）。
    ''' ドライブの直下・共有はパス全体が名前。欄の見出しの行は開けない。
    ''' </summary>
    <TestMethod>
    Public Sub CreatesRowsFromCandidates()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        index.Add(docs, "spec.md", EntryFlags.None, 0US, 2048, New DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc())
        Dim candidates As CandidatePath() = {
            New CandidatePath("d:\DOCS\spec.md", False, CandidateSection.Frequent),
            New CandidatePath("E:\work\plan.txt", False, CandidateSection.Recent),
            New CandidatePath("E:\", True, CandidateSection.Recent),
            New CandidatePath("\\server\share", True, CandidateSection.Recent),
            New CandidatePath("\\server\share\sub\", True, CandidateSection.Recent)}
        Dim rows As List(Of SearchResultRow) = SearchResultRows.FromCandidates(index, candidates)
        Assert.AreEqual("D:\docs\spec.md", rows(0).FullPath, "索引の表記")
        Assert.AreEqual("spec.md", rows(0).Name)
        Assert.AreEqual("D:\docs", rows(0).Location)
        Assert.AreEqual(2048L, rows(0).Size)
        Assert.AreEqual(SearchRowStatus.Normal, rows(0).Status)
        Assert.AreEqual(SearchRowStatus.NotIndexed, rows(1).Status)
        Assert.AreEqual("plan.txt", rows(1).Name)
        Assert.AreEqual("E:\work", rows(1).Location)
        Assert.AreEqual("E:\", rows(2).Name)
        Assert.AreEqual("", rows(2).Location)
        Assert.AreEqual("\\server\share", rows(3).Name)
        Assert.AreEqual("sub", rows(4).Name)
        Assert.AreEqual("\\server\share", rows(4).Location)
        Assert.IsTrue(rows(4).IsFolder)
        Dim header As SearchResultRow = SearchResultRow.Header("よく使う")
        Assert.AreEqual(SearchRowKind.Header, header.Kind)
        Assert.AreEqual("よく使う", header.Name)
        Assert.AreEqual(SearchRowKind.Item, rows(0).Kind)
        Assert.AreEqual(SearchRowStatus.Missing, SearchResultRow.ForPath("D:\x", False, SearchRowStatus.Missing).Status)
        Assert.AreEqual(1, SearchResultRows.FromCandidates(Nothing, {candidates(0)}).Count, "索引がまだなければ、すべて確かめていない行")
    End Sub

End Class
