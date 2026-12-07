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

    ''' <summary>
    ''' サイドバーの「最近使った」（M4-60）: 種類で絞ってから新しい順に数える（フォルダだけでも、件数の分のフォルダを出す）。並びを保つ写しは種類ごとに別。
    ''' </summary>
    <TestMethod>
    Public Sub SelectsRecentByKind()
        Use("D:\f1", 1)
        Use("D:\a.md", 1, isFolder:=False)
        Use("D:\f2", 1)
        Use("D:\b.md", 1, isFolder:=False)
        Use("D:\c.md", 1, isFolder:=False)
        CollectionAssert.AreEqual({"D:\c.md", "D:\b.md"}, QuickAccessCandidates.SelectRecent(_recent, UsageKind.All, 2).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\f2", "D:\f1"}, QuickAccessCandidates.SelectRecent(_recent, UsageKind.Folders, 2).Select(Function(entry) entry.Path).ToArray(),
                                  "ファイルを除いてから 2 件")
        CollectionAssert.AreEqual({"D:\c.md", "D:\b.md", "D:\a.md"}, QuickAccessCandidates.SelectRecent(_recent, UsageKind.Files, 5).Select(Function(entry) entry.Path).ToArray())
        Dim orders As New QuickAccessOrders()
        CollectionAssert.AreEqual({"D:\f2", "D:\f1"}, QuickAccessCandidates.SelectRecent(_recent, UsageKind.Folders, 2, orders).Select(Function(entry) entry.Path).ToArray())
        CollectionAssert.AreEqual({"D:\c.md", "D:\b.md"}, QuickAccessCandidates.SelectRecent(_recent, UsageKind.All, 2, orders).Select(Function(entry) entry.Path).ToArray(),
                                  "すべての並びは、フォルダだけの並びとは別")
        Use("D:\f1", 1)
        CollectionAssert.AreEqual({"D:\f2", "D:\f1"}, QuickAccessCandidates.SelectRecent(_recent, UsageKind.Folders, 2, orders).Select(Function(entry) entry.Path).ToArray(),
                                  "起動している間は並びを保つ")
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
        Assert.IsTrue(rows.All(Function(row) row.DisplayPath Is Nothing AndAlso row.DisplayLocation = row.Location), "表示用の表記がなければ添えない")
    End Sub

    ''' <summary>
    ''' 候補の行の表示用の表記（07 §1 #315）: 照合用の表記で索引を引き、表示用の表記が違えば行に添え、場所の列はその親にする（パス・名前・場所は照合用のまま）。
    ''' 同じなら添えない。場所を確かめた行に替えるときは引き継ぐ。
    ''' </summary>
    <TestMethod>
    Public Sub AddsDisplayPathToCandidateRows()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "\\server\share", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        index.Add(docs, "spec.md", EntryFlags.None, 0US, 2048, 0)
        Dim candidates As CandidatePath() = {
            New CandidatePath("\\server\share\docs\spec.md", False, CandidateSection.Frequent, "J:\docs\spec.md"),
            New CandidatePath("\\server\share\other", True, CandidateSection.Recent, "J:\other"),
            New CandidatePath("\\server\share", True, CandidateSection.Recent, "J:\"),
            New CandidatePath("D:\work", True, CandidateSection.Recent, "D:\work")}
        Dim rows As List(Of SearchResultRow) = SearchResultRows.FromCandidates(index, candidates)
        Assert.AreEqual("\\server\share\docs\spec.md", rows(0).FullPath, "索引の表記のまま")
        Assert.AreEqual(2048L, rows(0).Size, "索引は照合用の表記で引く")
        Assert.AreEqual("\\server\share\docs", rows(0).Location)
        Assert.AreEqual("J:\docs\spec.md", rows(0).DisplayPath)
        Assert.AreEqual("J:\docs", rows(0).DisplayLocation)
        Assert.AreEqual(SearchRowStatus.NotIndexed, rows(1).Status)
        Assert.AreEqual("J:\other", rows(1).DisplayPath, "索引にない場所にも添える")
        Assert.AreEqual("J:\", rows(1).DisplayLocation)
        Assert.AreEqual("J:\", rows(2).DisplayPath)
        Assert.AreEqual("", rows(2).DisplayLocation, "ドライブの直下は、それ自体が名前")
        Assert.IsNull(rows(3).DisplayPath, "照合用と同じ表記なら添えない")
        Assert.AreEqual("D:\", rows(3).DisplayLocation)

        Dim checkedRow As SearchResultRow = SearchResultRow.ForPath(rows(1).FullPath, True, SearchRowStatus.Missing).WithDisplayPath(rows(1).DisplayPath)
        Assert.AreEqual(SearchRowStatus.Missing, checkedRow.Status)
        Assert.AreEqual("J:\other", checkedRow.DisplayPath, "確かめた行に替えても引き継ぐ")
        Assert.AreEqual("\\server\share\other", checkedRow.FullPath)
        Assert.IsNull(checkedRow.WithDisplayPath(checkedRow.FullPath).DisplayPath, "照合用と同じ表記を渡せば外す")
        Assert.IsNull(rows(0).WithPath("\\server\share\docs\renamed.md").DisplayPath, "名前を変えた行は、表示用の表記を外す")
        Assert.ThrowsExactly(Of InvalidOperationException)(Function() SearchResultRow.Header("よく使う").WithDisplayPath("J:\x"))
    End Sub

    Private Shared Function Paths(Of T)(items As IEnumerable(Of T), pathOf As Func(Of T, String)) As String
        Return String.Join(",", items.Select(Function(item) IO.Path.GetFileName(pathOf(item))))
    End Function

    ''' <summary>
    ''' 起動している間の並び（M4-07）: 並びを保つ写しを渡すと、使って順位が入れ替わってもサイドバーのよく使う・最近使ったの並びを保ち、
    ''' 新しく上位に入った場所は末尾に足す。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsSidebarOrderWithOrders()
        Dim orders As New QuickAccessOrders()
        Use("D:\a", 3)
        Use("D:\b", 2)
        Use("D:\c", 1)
        Assert.AreEqual("a,b,c", Paths(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 3, orders), Function(entry) entry.Path))
        Assert.AreEqual("c,b,a", Paths(QuickAccessCandidates.SelectRecent(_recent, UsageKind.All, 3, orders), Function(entry) entry.Path))
        Use("D:\c", 5)
        Use("D:\d", 10)
        Assert.AreEqual("a,b,c,d", Paths(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 3, orders), Function(entry) entry.Path),
                        "c が 1 位になっても動かさず、上位に入った d は末尾")
        Assert.AreEqual("c,b,a,d", Paths(QuickAccessCandidates.SelectRecent(_recent, UsageKind.All, 3, orders), Function(entry) entry.Path), "最近使ったも、新しく使った d は末尾")
        Assert.AreEqual("d,c,b", Paths(QuickAccessCandidates.SelectRecent(_recent, UsageKind.All, 3), Function(entry) entry.Path), "写しを渡さなければ今の順")
        orders.Reset()
        Assert.AreEqual("d,c,a", Paths(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 3, orders), Function(entry) entry.Path), "捨てたら今の順で並べ直す")
    End Sub

    ''' <summary>候補表示（M4-07）: よく使うの欄の並びを保ち、最近使ったの欄は、よく使うの欄に出した場所を除いてから並べる。サイドバーと同じ前後。</summary>
    <TestMethod>
    Public Sub KeepsCandidateOrderWithOrders()
        Dim orders As New QuickAccessOrders()
        Use("D:\a", 3)
        Use("D:\b", 2)
        Use("D:\r", 1)
        Assert.AreEqual("a,b", Paths(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 2, orders), Function(entry) entry.Path))
        Use("D:\b", 5)
        Dim candidates As List(Of CandidatePath) = QuickAccessCandidates.Select(_usage, _recent, _pins, 2, 5, orders)
        Assert.AreEqual("a,b", Paths(candidates.Where(Function(candidate) candidate.Section = CandidateSection.Frequent), Function(candidate) candidate.Path),
                        "サイドバーで出した並びのまま")
        Assert.AreEqual("r", Paths(candidates.Where(Function(candidate) candidate.Section = CandidateSection.Recent), Function(candidate) candidate.Path))
    End Sub

    ''' <summary>クイックオープンの候補（M4-07）: Markdown に絞ってから並べ、並びを保つ。</summary>
    <TestMethod>
    Public Sub KeepsQuickOpenOrderWithOrders()
        Dim orders As New QuickAccessOrders()
        Use("D:\a.md", 3, isFolder:=False)
        Use("D:\b.md", 2, isFolder:=False)
        Use("D:\x.txt", 9, isFolder:=False)
        Dim extensions As String() = {".md"}
        Assert.AreEqual("a.md,b.md", Paths(Core.Viewer.QuickOpenCandidates.SelectFrom(_usage, _recent, extensions, 10, orders).
                                           Where(Function(candidate) candidate.Section = CandidateSection.Frequent), Function(candidate) candidate.Path))
        Use("D:\b.md", 5, isFolder:=False)
        Assert.AreEqual("a.md,b.md", Paths(Core.Viewer.QuickOpenCandidates.SelectFrom(_usage, _recent, extensions, 10, orders).
                                           Where(Function(candidate) candidate.Section = CandidateSection.Frequent), Function(candidate) candidate.Path))
        Assert.AreEqual("b.md,a.md", Paths(Core.Viewer.QuickOpenCandidates.SelectFrom(_usage, _recent, extensions, 10).
                                           Where(Function(candidate) candidate.Section = CandidateSection.Frequent), Function(candidate) candidate.Path), "写しを渡さなければ今の順")
    End Sub

    ''' <summary>並びを保つときも、ピン留め・よく使うから外した場所は除き、ピンを外したら末尾に足す（M4-07）。最近使ったの件数の境界。</summary>
    <TestMethod>
    Public Sub OrdersExcludePinnedAndHidden()
        Dim orders As New QuickAccessOrders()
        Use("D:\a", 4)
        Use("D:\b", 3)
        Use("D:\c", 2)
        Assert.AreEqual("a,b,c", Paths(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 5, orders), Function(entry) entry.Path))
        Dim pinned As Pin = _pins.AddPin("D:\a", True)
        Assert.IsTrue(_usage.SetHidden("D:\b", True))
        Assert.AreEqual("c", Paths(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 5, orders), Function(entry) entry.Path), "ピン留め・外した場所は除く")
        Assert.IsTrue(_pins.RemovePin(pinned.Id))
        Assert.AreEqual("c,a", Paths(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 5, orders), Function(entry) entry.Path), "ピンを外したら末尾")
        Assert.AreEqual(0, QuickAccessCandidates.SelectRecent(_recent, UsageKind.All, 0, orders).Count)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() QuickAccessCandidates.SelectRecent(_recent, UsageKind.All, -1, orders))
    End Sub

    ''' <summary>
    ''' 表示用の表記（02 §4.2、07 §1 #315、M4-69）: 候補表示・サイドバー・クイックオープンの項目に表示用の表記を添える。ピン留め済みの除外・並びのキーは
    ''' 照合用の表記で効く（表示用の表記で使っても照合用の表記で使っても、同じ項目のまま並びを保つ）。
    ''' </summary>
    <TestMethod>
    Public Sub CarriesDisplayPaths()
        _now = _now.AddMinutes(1)
        _usage.RecordUse("\\nas\share\docs", True, "J:\docs")
        _recent.RecordUse("\\nas\share\docs", True, "J:\docs")
        Use("\\nas\share\a.md", 2, isFolder:=False)
        _now = _now.AddMinutes(1)
        _usage.RecordUse("\\nas\share\a.md", False, "J:\a.md")
        _recent.RecordUse("\\nas\share\a.md", False, "J:\a.md")
        Use("D:\plain", 1)
        Dim candidates As List(Of CandidatePath) = QuickAccessCandidates.Select(_usage, _recent, _pins)
        Dim docs As CandidatePath = candidates.Single(Function(candidate) candidate.Path = "\\nas\share\docs")
        Assert.AreEqual("J:\docs", docs.DisplayPath)
        Assert.AreEqual("J:\a.md", candidates.Single(Function(candidate) candidate.Path = "\\nas\share\a.md").DisplayPath)
        Assert.AreEqual("D:\plain", candidates.Single(Function(candidate) candidate.Path = "D:\plain").DisplayPath, "表示用の表記がなければ照合用の表記")
        Assert.AreEqual("\\nas\share\x", New CandidatePath("\\nas\share\x", True, CandidateSection.Recent).DisplayPath)
        Assert.AreEqual("J:\docs", QuickAccessCandidates.SelectFrequent(_usage, UsageKind.Folders, _pins).
            Single(Function(entry) entry.Path = "\\nas\share\docs").DisplayPath)
        Assert.AreEqual("J:\a.md", QuickAccessCandidates.SelectRecent(_recent, UsageKind.Files).Single().DisplayPath)
        Dim quickOpen As List(Of CandidatePath) = Core.Viewer.QuickOpenCandidates.SelectFrom(_usage, _recent, {".md"}, 10)
        Assert.AreEqual("J:\a.md", quickOpen.Single(Function(candidate) candidate.Section = CandidateSection.Frequent).DisplayPath, "クイックオープンにも添える")
        Assert.AreEqual("\\nas\share\a.md", quickOpen.Single(Function(candidate) candidate.Section = CandidateSection.Frequent).Path)

        ' 並びのキーは照合用の表記: 照合用の表記で使っても同じ項目
        Dim orders As New QuickAccessOrders()
        Dim before As String() = QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 5, orders).Select(Function(entry) entry.DisplayPath).ToArray()
        Use("\\nas\share\docs", 3)
        Dim after As String() = QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins, 5, orders).Select(Function(entry) entry.DisplayPath).ToArray()
        CollectionAssert.AreEqual(before, after, "並びを保ち、表示用の表記も消えない")
        CollectionAssert.Contains(after, "J:\docs")

        ' ピン留め済みの除外は照合用の表記で（ピンの表示用の表記が違っても）
        _pins.AddPin("\\nas\share\docs", True, Nothing, "K:\docs")
        Assert.IsFalse(QuickAccessCandidates.Select(_usage, _recent, _pins).Any(Function(candidate) candidate.Section = CandidateSection.Frequent AndAlso
                                                                                     candidate.Path = "\\nas\share\docs"))
        Assert.IsFalse(QuickAccessCandidates.SelectFrequent(_usage, UsageKind.All, _pins).Any(Function(entry) entry.Path = "\\nas\share\docs"))
    End Sub

    ''' <summary>クイックオープンは件数で切るので、起動中に新しく上位に入った Markdown も、件数の中に出る（今の上位にない古いものから外す。M4-24）。</summary>
    <TestMethod>
    Public Sub QuickOpenShowsNewTopItemsBeyondLimit()
        Dim orders As New QuickAccessOrders()
        For i As Integer = 1 To 6
            Use("D:\m" & i & ".md", 10 + i, isFolder:=False)
        Next
        Dim extensions As String() = {".md"}
        Dim first As List(Of CandidatePath) = Core.Viewer.QuickOpenCandidates.SelectFrom(_usage, _recent, extensions, 4, orders)
        Assert.AreEqual("m6.md,m5.md,m4.md,m3.md", Paths(first, Function(candidate) candidate.Path))
        ' 新しい文書が、いちばん多く使われた
        Use("D:\new.md", 50, isFolder:=False)
        Dim second As List(Of CandidatePath) = Core.Viewer.QuickOpenCandidates.SelectFrom(_usage, _recent, extensions, 4, orders)
        Assert.AreEqual(4, second.Count)
        Assert.IsTrue(second.Any(Function(candidate) candidate.Path.EndsWith("new.md", StringComparison.Ordinal)), "新しく上位に入った文書が出る")
        Assert.AreEqual("new.md", IO.Path.GetFileName(second.Last().Path), "末尾に足す")
    End Sub

End Class
