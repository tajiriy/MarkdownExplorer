Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>02 §3.7 の並び順のグループ（M1-79）。02 §3.7 の例をそのままテストにする。</summary>
<TestClass>
Public Class RankingGroupsTests

    Private _folder As String
    Private _now As DateTime
    Private _usage As UsageStore
    Private _pins As PinStore
    Private _ranking As QuickAccessRanking
    Private _index As NameIndex

    <TestInitialize>
    Public Sub CreateStores()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        _now = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        _usage = New UsageStore(database, clock:=Function() _now)
        _pins = New PinStore(database, Function() _now)
        _ranking = New QuickAccessRanking(_usage, _pins, Function() _now)
        _index = New NameIndex(New TextNormalizer(True))
        _index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary>path（D:\ からの表示用のパス）のフォルダかファイルを、親をたどって足す。</summary>
    Private Sub Add(path As String, Optional isFolder As Boolean = False)
        If Not path.StartsWith("D:\", StringComparison.Ordinal) Then Throw New ArgumentException("D:\ からのパスにします: " & path, NameOf(path))
        Dim parent As Integer = 0
        Dim parts As String() = path.Substring(3).Split("\"c)
        For i As Integer = 0 To parts.Length - 1
            Dim last As Boolean = i = parts.Length - 1
            Dim found As Integer = _index.Find(parent, parts(i))
            If found < 0 Then found = _index.Add(parent, parts(i), If(last AndAlso Not isFolder, EntryFlags.None, EntryFlags.Directory), 0US, 0, 0)
            parent = found
        Next
    End Sub

    Private Function Top(query As String) As String()
        Dim options As New SearchOptions With {.QuickAccess = _ranking.GetSnapshot()}
        Return NameSearcher.Search(_index, SearchQuery.Parse(query), options).Top.Select(Function(hit) _index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>例 1: docs。D:\Dev\ProjectA\docs をよく使う。ほかに使ったことのない docs が多数ある → よく使う docs が先頭。</summary>
    <TestMethod>
    Public Sub UsedDocsComesFirst()
        Add("D:\Dev\ProjectA\docs", True)
        For Each name As String In {"A", "B", "C", "D"}
            Add("D:\Other\" & name & "\docs", True)
        Next
        Add("D:\docs", True)
        For i As Integer = 1 To 5
            _usage.RecordUse("D:\Dev\ProjectA\docs", True)
        Next
        Dim results As String() = Top("docs")
        Assert.AreEqual("D:\Dev\ProjectA\docs", results(0))
        Assert.AreEqual("D:\docs", results(1), "そのほかは一致の質・浅い順")
    End Sub

    ''' <summary>例 2: proj。ProjectA をよく使う。使ったことのない proj という名前のフォルダもある → ProjectA（利用実績を一致の質より優先）。</summary>
    <TestMethod>
    Public Sub UsageBeatsQuality()
        Add("D:\Dev\ProjectA", True)
        Add("D:\proj", True)
        _usage.RecordUse("D:\Dev\ProjectA", True)
        CollectionAssert.AreEqual({"D:\Dev\ProjectA", "D:\proj"}, Top("proj"))
    End Sub

    ''' <summary>例 3: spec。どれも使ったことがない。spec（完全一致）と spec-old.md（前方一致）→ spec（一致の質の順）。</summary>
    <TestMethod>
    Public Sub QualityOrdersUnusedItems()
        Add("D:\work\spec-old.md")
        Add("D:\work\spec", True)
        CollectionAssert.AreEqual({"D:\work\spec", "D:\work\spec-old.md"}, Top("spec"))
    End Sub

    ''' <summary>
    ''' 例 4: mdexp。MarkdownExplorer をよく使うが、mdexp を部分一致で含む名前ではない → 部分一致の項目があればそれが先。MarkdownExplorer は
    ''' あいまい一致（区切り線の下。M3）なので、名前の一致には入らない。
    ''' </summary>
    <TestMethod>
    Public Sub UsageDoesNotAddNonMatches()
        Add("D:\Dev\MarkdownExplorer", True)
        Add("D:\notes\mdexp-memo.txt")
        _usage.RecordUse("D:\Dev\MarkdownExplorer", True)
        CollectionAssert.AreEqual({"D:\notes\mdexp-memo.txt"}, Top("mdexp"))
    End Sub

    ''' <summary>
    ''' 利用実績の下限 0.5: 2 か月近く前に 1 回開いただけ（約 0.06）の項目は、使ったことのない完全一致より先に来ない。ピン留めしたものはグループ 1
    ''' （スコア 0 でも）。グループ 1 の中はスコアの高い順、同点は一致の質の順。
    ''' </summary>
    <TestMethod>
    Public Sub AppliesThresholdAndPins()
        Add("D:\a\report-old.md")
        Add("D:\b\report", True)
        Add("D:\c\monthly-report.xlsx")
        Add("D:\d\report.txt")
        _usage.RecordUse("D:\a\report-old.md", False)
        _now = _now.AddDays(56)
        CollectionAssert.AreEqual({"D:\b\report", "D:\d\report.txt", "D:\a\report-old.md", "D:\c\monthly-report.xlsx"}, Top("report"),
                                  "下限より下の利用実績は数えない（完全一致 → 前方一致 → 単語の先頭）")
        _pins.AddPin("D:\c\monthly-report.xlsx", False)
        CollectionAssert.AreEqual({"D:\c\monthly-report.xlsx", "D:\b\report", "D:\d\report.txt", "D:\a\report-old.md"}, Top("report"), "ピン留めしたものが先")
        _usage.RecordUse("D:\d\report.txt", False)
        _usage.RecordUse("D:\b\report", True)
        CollectionAssert.AreEqual({"D:\b\report", "D:\d\report.txt", "D:\c\monthly-report.xlsx", "D:\a\report-old.md"}, Top("report"),
                                  "グループ 1 はスコアの順（同点は一致の質の順。ピンだけのものはスコア 0）")
    End Sub

    ''' <summary>グループ 1 で同じスコアなら、一致の質、次に浅い順・名前順（グループ 2 と同じ）。</summary>
    <TestMethod>
    Public Sub BreaksTiesInGroupOneLikeGroupTwo()
        Add("D:\x\notes-plan.md")
        Add("D:\y\deep\plan.md")
        Add("D:\plan.txt")
        Add("D:\z\plan.md")
        For Each path As String In {"D:\x\notes-plan.md", "D:\y\deep\plan.md", "D:\plan.txt", "D:\z\plan.md"}
            _usage.RecordUse(path, False)
        Next
        CollectionAssert.AreEqual({"D:\plan.txt", "D:\z\plan.md", "D:\y\deep\plan.md", "D:\x\notes-plan.md"}, Top("plan"),
                                  "同点: 完全一致（浅い順）→ 単語の先頭")
    End Sub

    ''' <summary>
    ''' 利用実績・ピンのパスは、形が違っても（大文字小文字、末尾の区切り、\\?\）同じ項目に当たる。2 つの写しが同じ項目に当たれば、スコアの高いほうを
    ''' 取り、どちらかがピンならピン。索引にないパスは入らない。グループ 1 が表示の上限を超えても、並びの先頭から上限まで。
    ''' </summary>
    <TestMethod>
    Public Sub ResolvesPathsAndLimits()
        Add("D:\Docs\Guide", True)
        Add("D:\other\guide.md")
        Add("D:\more\guide.txt")
        _usage.RecordUse("D:\docs\guide\", True)
        _usage.RecordUse("\\?\d:\DOCS\GUIDE", True)
        _usage.RecordUse("\\?\d:\DOCS\GUIDE", True)
        _pins.AddPin("D:\Docs\Guide", True)
        _pins.AddPin("D:\missing\guide", True)
        Dim index As NameIndex = _index
        Dim ranker As New HitRanker(index, Threading.CancellationToken.None, _ranking.GetSnapshot())
        Dim boost As QuickAccessEntry = ranker.BoostOf(index.FindPath("D:\Docs\Guide"))
        Assert.IsNotNull(boost)
        Assert.IsTrue(boost.IsPinned)
        Assert.AreEqual(2.0, boost.Score, 0.000001, "同じ項目に当たる写しのうち、スコアの高いほう")
        Assert.IsNull(ranker.BoostOf(index.FindPath("D:\other\guide.md")))
        Assert.AreEqual("D:\Docs\Guide", Top("guide")(0))
        _usage.RecordUse("D:\more\guide.txt", False)
        Dim limited As NameSearchResult = NameSearcher.Search(_index, SearchQuery.Parse("guide"), New SearchOptions With {.QuickAccess = _ranking.GetSnapshot(), .Limit = 1})
        CollectionAssert.AreEqual({"D:\Docs\Guide"}, limited.Top.Select(Function(hit) _index.GetFullPath(hit.EntryIndex)).ToArray(), "上限まで（グループ 1 の先頭）")
        Assert.AreEqual(3, limited.TotalCount)
    End Sub

End Class
