Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ピンの別名を検索の対象にする（02 §4.2「別名も検索の対象になる」、M1-80）。</summary>
<TestClass>
Public Class PinAliasSearchTests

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

    ''' <summary>path（D:\ からの表示用のパス）のフォルダかファイルを、親をたどって足す。足した項目の番号を返す。</summary>
    Private Function Add(path As String, Optional isFolder As Boolean = False) As Integer
        If Not path.StartsWith("D:\", StringComparison.Ordinal) Then Throw New ArgumentException("D:\ からのパスにします: " & path, NameOf(path))
        Dim parent As Integer = 0
        Dim parts As String() = path.Substring(3).Split("\"c)
        For i As Integer = 0 To parts.Length - 1
            Dim last As Boolean = i = parts.Length - 1
            Dim found As Integer = _index.Find(parent, parts(i))
            If found < 0 Then found = _index.Add(parent, parts(i), If(last AndAlso Not isFolder, EntryFlags.None, EntryFlags.Directory), 0US, 0, 0)
            parent = found
        Next
        Return parent
    End Function

    Private Function PinWithAlias(path As String, isFolder As Boolean, [alias] As String) As Pin
        Dim added As Pin = _pins.AddPin(path, isFolder)
        Assert.IsTrue(_pins.SetAlias(added.Id, [alias]))
        Return added
    End Function

    Private Function Search(query As String, Optional options As SearchOptions = Nothing) As NameSearchResult
        If options Is Nothing Then options = New SearchOptions()
        options.QuickAccess = _ranking.GetSnapshot()
        Return NameSearcher.Search(_index, SearchQuery.Parse(query), options)
    End Function

    Private Function Paths(result As NameSearchResult) As String()
        Return result.Top.Select(Function(hit) _index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    Private Function Paths(query As String, Optional options As SearchOptions = Nothing) As String()
        Return Paths(Search(query, options))
    End Function

    ''' <summary>02 §4.2 の例: 「案件A docs」という別名の docs は、別名の一部でも、別名全体の語句でも見つかる。別名だけの一致は部分一致の質。</summary>
    <TestMethod>
    Public Sub MatchesAliasLikeName()
        Dim docs As Integer = Add("D:\nas\share\2026\案件A\docs", True)
        Add("D:\other\docs", True)
        Add("D:\memo\案件B.txt")
        PinWithAlias("D:\nas\share\2026\案件A\docs", True, "案件A docs")
        Dim result As NameSearchResult = Search("案件a")
        Dim hit As SearchHit = result.Hits.Single(Function(h) h.EntryIndex = docs)
        Assert.AreEqual(MatchQuality.Substring, hit.Quality, "別名だけの一致は部分一致の質（02 §3.7）")
        CollectionAssert.AreEquivalent({"D:\nas\share\2026\案件A", "D:\nas\share\2026\案件A\docs"}, Paths(result))
        CollectionAssert.AreEqual({"D:\nas\share\2026\案件A\docs"}, Paths("""案件a docs"""), "空白を含む語句も、別名全体に当てる")
        Dim both As NameSearchResult = Search("案件a docs")
        CollectionAssert.AreEqual({"D:\nas\share\2026\案件A\docs"}, Paths(both), "AND の語は、名前と別名のどちらで満たしてもよい")
        Assert.AreEqual(MatchQuality.Exact, both.Hits.Single().Quality, "質は満たした語のうち最も良いもの（docs は名前に完全一致）")
    End Sub

    ''' <summary>名前にも別名にも一致するときは、名前の一致の質のまま（別名で質を下げない）。</summary>
    <TestMethod>
    Public Sub KeepsNameQualityWhenAliasAlsoMatches()
        Dim docs As Integer = Add("D:\work\docs", True)
        Dim spec As Integer = Add("D:\work\spec-old.md")
        PinWithAlias("D:\work\docs", True, "my docs")
        PinWithAlias("D:\work\spec-old.md", False, "old spec")
        Assert.AreEqual(MatchQuality.Exact, Search("docs").Hits.Single(Function(h) h.EntryIndex = docs).Quality)
        Assert.AreEqual(MatchQuality.Prefix, Search("spec").Hits.Single(Function(h) h.EntryIndex = spec).Quality)
    End Sub

    ''' <summary>別名にも名前と同じ正規化をかける（全角／半角、大文字／小文字、ひらがな／カタカナ。02 §3.5）。</summary>
    <TestMethod>
    Public Sub NormalizesAlias()
        Add("D:\work\docs", True)
        Add("D:\work\weekly", True)
        PinWithAlias("D:\work\docs", True, "ドキュメント")
        PinWithAlias("D:\work\weekly", True, "Ｗｅｅｋｌｙ Ｒｅｐｏｒｔ")
        CollectionAssert.AreEqual({"D:\work\docs"}, Paths("どきゅめんと"))
        CollectionAssert.AreEqual({"D:\work\docs"}, Paths("ﾄﾞｷｭﾒﾝﾄ"))
        CollectionAssert.AreEqual({"D:\work\weekly"}, Paths("report"))
    End Sub

    ''' <summary>
    ''' 別名を見るのは、除外でない名前の語だけ（07 §1 #63）。ワイルドカード・パスを含む語は別名を見ず、除外の語はフルパスに当てる
    ''' （別名に語があっても除かない）。OR の中の名前の語は別名を見る。
    ''' </summary>
    <TestMethod>
    Public Sub OnlyNameTermsSeeAliases()
        Add("D:\work\x\docs", True)
        PinWithAlias("D:\work\x\docs", True, "週報")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("週*"), "ワイルドカード")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("x\週報"), "パスを含む語")
        CollectionAssert.AreEqual({"D:\work\x\docs"}, Paths("docs !週報"), "除外の語")
        CollectionAssert.AreEqual({"D:\work\x\docs"}, Paths("zzz|週報"), "OR の中の名前の語")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("週報 !docs"), "除外はフルパスに当てる")
    End Sub

    ''' <summary>別名で一致しても、モードと範囲（02 §3.2・§3.3）では絞る。</summary>
    <TestMethod>
    Public Sub ModeAndScopeStillApply()
        Add("D:\work\x\docs", True)
        Add("D:\other", True)
        PinWithAlias("D:\work\x\docs", True, "週報")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("週報", New SearchOptions With {.Mode = SearchMode.Files}))
        CollectionAssert.AreEqual({"D:\work\x\docs"}, Paths("週報", New SearchOptions With {.Mode = SearchMode.Folders}))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("週報", New SearchOptions With {.ScopePath = "D:\other"}))
        CollectionAssert.AreEqual({"D:\work\x\docs"}, Paths("週報", New SearchOptions With {.ScopePath = "D:\work"}))
    End Sub

    ''' <summary>別名で一致したピンは、ピンなのでグループ 1（02 §3.7）。名前に完全一致する使ったことのない項目より先。</summary>
    <TestMethod>
    Public Sub AliasHitsRankAsPins()
        Add("D:\週報.txt")
        Add("D:\work\docs", True)
        PinWithAlias("D:\work\docs", True, "週報")
        CollectionAssert.AreEqual({"D:\work\docs", "D:\週報.txt"}, Paths("週報"))
    End Sub

    ''' <summary>
    ''' 別名は検索のたびに写しから引く: 外す・ピンを外すと一致しなくなる。写しを渡さなければ見ない。索引にない・削除済みの項目のピンは飛ばす。
    ''' 別の表記のパスが同じ項目に当たれば、どちらの別名でも見つかる。
    ''' </summary>
    <TestMethod>
    Public Sub FollowsPinChangesAndSkipsMissing()
        Dim docs As Integer = Add("D:\work\docs", True)
        Add("D:\work\gone", True)
        PinWithAlias("D:\missing\y", True, "週報")
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("週報"), "索引にないピン")
        Dim docsPin As Pin = PinWithAlias("D:\work\docs", True, "週報")
        PinWithAlias("\\?\d:\WORK\DOCS", True, "月報")
        CollectionAssert.AreEqual({"D:\work\docs"}, Paths("週報"))
        CollectionAssert.AreEqual({"D:\work\docs"}, Paths("月報"), "別の表記のパスの別名")
        Dim withoutSnapshot As NameSearchResult = NameSearcher.Search(_index, SearchQuery.Parse("週報"), New SearchOptions())
        Assert.AreEqual(0, withoutSnapshot.TotalCount, "写しがなければ別名は見ない")
        Assert.IsTrue(_pins.SetAlias(docsPin.Id, " "))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("週報"), "別名を外した")
        Assert.IsTrue(_pins.SetAlias(docsPin.Id, "週報"))
        Assert.IsTrue(_pins.RemovePin(docsPin.Id))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("週報"), "ピンを外した")
        PinWithAlias("D:\work\gone", True, "旧資料")
        CollectionAssert.AreEqual({"D:\work\gone"}, Paths("旧資料"))
        _index.Delete(_index.FindPath("D:\work\gone"))
        CollectionAssert.AreEqual(Array.Empty(Of String)(), Paths("旧資料"), "削除済みの項目")
        Assert.AreEqual(docs, _index.FindPath("D:\work\docs"))
    End Sub

End Class
