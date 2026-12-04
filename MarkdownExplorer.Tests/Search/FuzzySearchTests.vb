Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' あいまい検索（02 §3.6・§3.7、04 §5。M3-30）: 名前の語が 3 文字以上のとき、部分一致しない項目にもあいまい一致を試し、並びのグループ 3（利用実績・ピンが
''' あっても最後）に、スコアの順で入れる。別名・パスを含む語・除外の語には試さない。
''' </summary>
<TestClass>
Public Class FuzzySearchTests

    Private _folder As String
    Private _usage As UsageStore
    Private _pins As PinStore
    Private _ranking As QuickAccessRanking
    Private _store As IndexStore

    <TestInitialize>
    Public Sub CreateStores()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        Dim now As New DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc)
        _usage = New UsageStore(database, clock:=Function() now)
        _pins = New PinStore(database, Function() now)
        _ranking = New QuickAccessRanking(_usage, _pins, Function() now)
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        For Each name As String In {"spec.md", "specs_command.txt", "sample_piece.txt", "MarkdownExplorer.exe", "readme.md", "memo.txt"}
            index.Add(docs, name, EntryFlags.None, 0US, 1, 1)
        Next
        _store = New IndexStore(index)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        _store.Dispose()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Function Options(Optional fuzzy As Boolean = True, Optional quickAccess As Boolean = False) As SearchOptions
        Return New SearchOptions With {.Fuzzy = fuzzy, .QuickAccess = If(quickAccess, _ranking.GetSnapshot(), Nothing)}
    End Function

    ''' <summary>並べた上位の「名前:質」。</summary>
    Private Function Top(query As String, Optional options As SearchOptions = Nothing) As String()
        Dim used As SearchOptions = If(options, Me.Options())
        Return _store.Read(
            Function(index As NameIndex) NameSearcher.Search(index, SearchQuery.Parse(query), used).Top.
                Select(Function(hit) index.GetName(hit.EntryIndex) & ":" & hit.Quality.ToString()).ToArray())
    End Function

    ''' <summary>02 §3.6 の例。あいまい一致はスコアの高い順（連続して、間の短い spec.md が先）。あいまい検索を使わなければ一致しない。</summary>
    <TestMethod>
    Public Sub FindsFuzzyMatchesByScore()
        CollectionAssert.AreEqual({"spec.md:Fuzzy", "specs_command.txt:Fuzzy"}, Top("spcmd"))
        CollectionAssert.AreEqual({"MarkdownExplorer.exe:Fuzzy"}, Top("mdexp"))
        Assert.AreEqual(0, Top("spcmd", Options(fuzzy:=False)).Length, "あいまい検索を使わない")
        Assert.AreEqual(0, Top("xyz").Length)
    End Sub

    ''' <summary>部分一致以上の項目が先で、あいまい一致はその後ろ。語が 3 文字未満なら、あいまい一致は試さない。</summary>
    <TestMethod>
    Public Sub PutsFuzzyMatchesAfterOthers()
        CollectionAssert.AreEqual({"spec.md:Exact", "specs_command.txt:Prefix", "sample_piece.txt:Fuzzy"}, Top("spec"))
        CollectionAssert.AreEqual({"spec.md:Prefix", "specs_command.txt:Prefix"}, Top("sp"), "2 文字の語は、あいまい一致を試さない")
        Assert.AreEqual(0, Top("sm").Length)
    End Sub

    ''' <summary>ワイルドカード・<c>ext:</c> は、あいまい一致を試さない。OR のまとまりは、一致しない語があっても、どれかがあいまい一致すればよい。</summary>
    <TestMethod>
    Public Sub TriesFuzzyOnlyForNameTerms()
        Assert.AreEqual(0, Top("spcm*").Length, "ワイルドカード")
        Assert.AreEqual(0, Top("ext:mdx").Length, "ext:")
        CollectionAssert.AreEqual({"spec.md:Fuzzy"}, Top("spcmd ext:md"), "ext: はふつうに満たし、名前の語はあいまい一致")
        CollectionAssert.AreEqual({"spec.md:Fuzzy", "specs_command.txt:Fuzzy"}, Top("spcmd|zzzz"))
    End Sub

    ''' <summary>
    ''' AND は、まとまりごとに、ふつうの照合で満たさなければあいまい一致を試す（どれかをあいまい一致で満たせば、項目はあいまい一致）。OR は、どれかが
    ''' あいまい一致すればよい。パスを含む語・除外の語は、あいまい一致を試さない。
    ''' </summary>
    <TestMethod>
    Public Sub CombinesFuzzyTermsByGroup()
        CollectionAssert.AreEqual({"spec.md:Fuzzy", "specs_command.txt:Fuzzy"}, Top("spec cmd"), "spec はふつうの一致、cmd はあいまい一致")
        CollectionAssert.AreEqual({"memo.txt:Exact", "spec.md:Fuzzy", "specs_command.txt:Fuzzy"}, Top("memo|spcmd"))
        Assert.AreEqual(0, Top("docs\spcmd").Length, "パスを含む語")
        CollectionAssert.DoesNotContain(Top("!spcmd"), "spec.md:Fuzzy", "除外の語は、あいまい一致を否定しない（パスに spcmd を含まない項目は残る）")
        CollectionAssert.Contains(Top("!spcmd"), "spec.md:Substring")
    End Sub

    ''' <summary>利用実績・ピンのある項目も、あいまい一致ならグループ 3（最後）。ピンの別名には、あいまい一致を試さない。</summary>
    <TestMethod>
    Public Sub KeepsFuzzyMatchesLastEvenWithUsage()
        _usage.RecordUse("D:\docs\sample_piece.txt", False)
        _usage.RecordUse("D:\docs\sample_piece.txt", False)
        Dim pin As Pin = _pins.AddPin("D:\docs\readme.md", False)
        Assert.IsTrue(_pins.SetAlias(pin.Id, "xyzproject"))
        CollectionAssert.AreEqual({"spec.md:Exact", "specs_command.txt:Prefix", "sample_piece.txt:Fuzzy"}, Top("spec", Options(quickAccess:=True)))
        CollectionAssert.AreEqual({"readme.md:Substring"}, Top("zpro", Options(quickAccess:=True)), "別名には部分一致で当てる")
        Assert.AreEqual(0, Top("xzpj", Options(quickAccess:=True)).Length, "別名にはあいまい一致を試さない")
    End Sub

    ''' <summary>列の順で並べても、あいまい一致は（逆順でも）ほかの一致の後ろ（区切り線の下に出すため）。</summary>
    <TestMethod>
    Public Sub KeepsFuzzyMatchesLastInColumnOrder()
        Dim byName As SearchOptions = Options()
        byName.SortColumn = SearchSortColumn.Name
        byName.SortDescending = True
        CollectionAssert.AreEqual({"specs_command.txt:Prefix", "spec.md:Exact", "sample_piece.txt:Fuzzy"}, Top("spec", byName))
    End Sub

    ''' <summary>
    ''' インクリメンタル最適化（04 §5）: あいまい検索を使うかが同じで、前回の名前の語が短く（あいまい一致が働かない）今回の語では働く、ということがなければ、
    ''' 前回のヒットだけを照合し直してよい（結果は全件の走査と同じ）。
    ''' </summary>
    <TestMethod>
    Public Sub RefinesOnlyWhenFuzzyStaysTheSame()
        Check("spe", Options(), "spec", Options(), True)
        Check("spc", Options(), "spcm", Options(), True)
        Check("sp", Options(), "spe", Options(), False)
        Check("spe", Options(fuzzy:=False), "spec", Options(), False)
        Check("spe", Options(), "spec", Options(fuzzy:=False), False, differs:=False)
        Check("sp", Options(fuzzy:=False), "spe", Options(fuzzy:=False), True)
    End Sub

    Private Sub Check(q1 As String, o1 As SearchOptions, q2 As String, o2 As SearchOptions, refinable As Boolean, Optional differs As Boolean = True)
        Dim firstQuery As SearchQuery = SearchQuery.Parse(q1)
        Dim previousHits As IReadOnlyList(Of SearchHit) = Nothing
        Dim previous As PreviousSearch = _store.Read(
            Function(index As NameIndex) As PreviousSearch
                Dim first As NameSearchResult = NameSearcher.Search(index, firstQuery, o1)
                previousHits = first.Hits
                Return PreviousSearch.Create(_store, _store.Version, index, firstQuery, o1, first)
            End Function)
        Dim query As SearchQuery = SearchQuery.Parse(q2)
        _store.Read(
            Function(index As NameIndex) As Boolean
                Dim full As NameSearchResult = NameSearcher.Search(index, query, o2)
                Assert.AreEqual(refinable, previous IsNot Nothing AndAlso previous.CanRefine(_store, _store.Version, index, query, o2), q1 & " → " & q2)
                Dim naive As NameSearchResult = NameSearcher.Refine(index, query, o2, previousHits, CancellationToken.None)
                If refinable Then
                    Assert.AreEqual(Describe(full), Describe(naive), q1 & " → " & q2 & " で、最適化の有無で結果が同じ")
                ElseIf differs Then
                    Assert.AreNotEqual(Describe(full), Describe(naive), q1 & " → " & q2 & " は、前回のヒットだけを見ると結果が変わる")
                End If
                Return True
            End Function)
    End Sub

    Private Shared Function Describe(result As NameSearchResult) As String
        Return String.Join(",", result.Hits.Select(Function(hit) hit.ToString() & "/" & hit.FuzzyScore.ToString(Globalization.CultureInfo.InvariantCulture))) &
            " | " & String.Join(",", result.Top.Select(Function(hit) hit.EntryIndex.ToString(Globalization.CultureInfo.InvariantCulture)))
    End Function

End Class
