Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' インクリメンタル最適化（04 §5、M1-81）。条件を満たすときは、前回のヒットだけを照合し直した結果が全件の走査と同じになることを、
''' 満たさないときは、前回のヒットだけを照合し直すと結果が変わる（条件が要る）ことを確かめる。
''' </summary>
<TestClass>
Public Class IncrementalSearchTests

    Private Shared ReadOnly Paths As String() = {
        "D:\docs\", "D:\docs\a.md", "D:\docs\a.m", "D:\docs\notes.txt", "D:\docs\readme.md",
        "D:\work\docs-old\b.md", "D:\work\mydocs.md", "D:\work\doc1.txt", "D:\work\md-tools\",
        "D:\work\ハ.txt", "D:\work\バ.txt", "D:\work\ﾊﾞｯｸｱｯﾌﾟ.txt", "D:\work\x\report.md", "D:\archive\docs\c.md"}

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
        Dim now As New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        _usage = New UsageStore(database, clock:=Function() now)
        _pins = New PinStore(database, Function() now)
        _ranking = New QuickAccessRanking(_usage, _pins, Function() now)
        _store = New IndexStore(BuildIndex())
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        _store.Dispose()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary><see cref="Paths"/>（末尾が \ ならフォルダ）と extra を、この順に足した索引。</summary>
    Private Shared Function BuildIndex(ParamArray extra As String()) As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        For Each path As String In Paths.Concat(extra)
            AddPath(index, path)
        Next
        Return index
    End Function

    ''' <summary>path（D:\ からのパス。末尾が \ ならフォルダ）を、親をたどって足す。</summary>
    Private Shared Sub AddPath(index As NameIndex, path As String)
        Dim isFolder As Boolean = path.EndsWith("\", StringComparison.Ordinal)
        Dim parts As String() = path.Substring(3).TrimEnd("\"c).Split("\"c)
        Dim parent As Integer = 0
        For i As Integer = 0 To parts.Length - 1
            Dim last As Boolean = i = parts.Length - 1
            Dim found As Integer = index.Find(parent, parts(i))
            If found < 0 Then found = index.Add(parent, parts(i), If(last AndAlso Not isFolder, EntryFlags.None, EntryFlags.Directory), 0US, 0, 0)
            parent = found
        Next
    End Sub

    Private Shared Function Plain() As Func(Of SearchOptions)
        Return Function() New SearchOptions()
    End Function

    Private Function WithQuickAccess() As Func(Of SearchOptions)
        Return Function() New SearchOptions With {.QuickAccess = _ranking.GetSnapshot()}
    End Function

    ''' <summary>結果を比べられる形にする（すべてのヒットの番号と質、並べた上位の番号）。</summary>
    Private Shared Function Describe(result As NameSearchResult) As String
        Return String.Join(",", result.Hits.Select(Function(hit) hit.ToString())) & " / " & String.Join(",", result.Top.Select(Function(hit) hit.EntryIndex.ToString(Globalization.CultureInfo.InvariantCulture)))
    End Function

    Private Sub Check(q1 As String, q2 As String, refinable As Boolean)
        Check(q1, Plain(), q2, Plain(), refinable)
    End Sub

    ''' <summary>
    ''' q1 で検索した後（between があればその後で）、target（省略すると同じ置き場所）で q2 を検索する。条件を満たすか（refinable）を確かめる。
    ''' 満たすなら、前回のヒットだけを照合し直した結果が、全件の走査と同じ。満たさないなら、前回のヒットだけを照合し直すと結果が変わる
    ''' （differs が False なら確かめない）。
    ''' </summary>
    Private Sub Check(q1 As String, o1 As Func(Of SearchOptions), q2 As String, o2 As Func(Of SearchOptions), refinable As Boolean,
                      Optional between As Action = Nothing, Optional target As IndexStore = Nothing, Optional differs As Boolean = True)
        Dim previousHits As IReadOnlyList(Of SearchHit) = Nothing
        Dim firstQuery As SearchQuery = SearchQuery.Parse(q1)
        Dim firstOptions As SearchOptions = o1()
        Dim previous As PreviousSearch = _store.Read(
            Function(index As NameIndex) As PreviousSearch
                Dim first As NameSearchResult = NameSearcher.Search(index, firstQuery, firstOptions)
                previousHits = first.Hits
                Return PreviousSearch.Create(_store, _store.Version, index, firstQuery, firstOptions, first)
            End Function)
        If between IsNot Nothing Then between()
        If target Is Nothing Then target = _store
        Dim store As IndexStore = target
        Dim query As SearchQuery = SearchQuery.Parse(q2)
        Dim options As SearchOptions = o2()
        store.Read(
            Function(index As NameIndex) As Boolean
                Dim full As NameSearchResult = NameSearcher.Search(index, query, options)
                Dim canRefine As Boolean = previous IsNot Nothing AndAlso previous.CanRefine(store, store.Version, index, query, options)
                Assert.AreEqual(refinable, canRefine, q1 & " → " & q2 & " で、前回のヒットから絞り込めるか")
                Dim naive As NameSearchResult = NameSearcher.Refine(index, query, options, previousHits, CancellationToken.None)
                If refinable Then
                    Assert.AreEqual(Describe(full), Describe(naive), q1 & " → " & q2 & " で、最適化の有無で結果が同じ")
                    Assert.IsTrue(full.TotalCount > 0, q2 & " で、空の結果どうしを比べない")
                ElseIf differs Then
                    Assert.AreNotEqual(Describe(full), Describe(naive), q1 & " → " & q2 & " は、前回のヒットだけを見ると結果が変わる（条件が要る）")
                End If
                Return True
            End Function)
    End Sub

    ''' <summary>語を後ろに延ばす・前に延ばす・AND の語を足す・語の順を変える・同じクエリ。名前の語もパスを含む語も。</summary>
    <TestMethod>
    Public Sub RefinesExtendedTerms()
        Check("d", "do", True)
        Check("do", "doc", True)
        Check("doc", "docs", True)
        Check("ocs", "docs", True)
        Check("docs", "docs md", True)
        Check("md a", "a.md d", True)
        Check("docs\", "docs\a", True)
        Check("rk\do", "ork\doc", True)
        Check("docs", "docs", True)
        Check("""a.""", """a.m""", True)
    End Sub

    Private Sub Check(q1 As String, q2 As String, refinable As Boolean, differs As Boolean)
        Check(q1, Plain(), q2, Plain(), refinable, differs:=differs)
    End Sub

    ''' <summary>
    ''' 絞り込んだ結果が、ほかの照合の規則と組み合わせても全件の走査と同じ: ピンの別名で一致する項目（M1-80）、名前をルートのパスの最後の部分とする
    ''' ルート（07 §1 #47）、範囲の中（02 §3.3）。
    ''' </summary>
    <TestMethod>
    Public Sub RefinesWithAliasesRootsAndScope()
        Dim added As Pin = _pins.AddPin("D:\work\x", True)
        _pins.SetAlias(added.Id, "週報まとめ")
        Check("週報", WithQuickAccess(), "週報ま", WithQuickAccess(), True)
        Check("週", WithQuickAccess(), "x 週報", WithQuickAccess(), True)
        _store.Submit(
            Sub(index As NameIndex)
                Dim root As Integer = index.Add(-1, "E:\proj\docs", EntryFlags.Directory, 1US, 0, 0)
                index.Add(root, "guide.md", EntryFlags.None, 1US, 0, 0)
            End Sub).Wait()
        Check("doc", "docs", True)
        Check("j\do", "oj\docs\g", True)
        Check("m", Function() New SearchOptions With {.ScopePath = "D:\docs"}, "md", Function() New SearchOptions With {.ScopePath = "D:\docs"}, True)
        Check("g", Function() New SearchOptions With {.ScopePath = "E:\proj\docs"}, "gu", Function() New SearchOptions With {.ScopePath = "E:\proj\docs"}, True)
    End Sub

    ''' <summary>文字を足すとヒットが増えることのある語（04 §5 の条件）。</summary>
    <TestMethod>
    Public Sub DoesNotRefineWhenHitsCanGrow()
        Check("*.m", "*.md", False)
        Check("ext:md", "ext:md;txt", False)
        Check("docs", "docs\", False)
        Check("ﾊ", "ﾊﾞ", False)
        Check("!doc", "!docs", False)
        Check("x|!docs", "x|!docs-old", False)
        Check("", "a", False)
        Check("docs md", "docs", False)
    End Sub

    ''' <summary>範囲・モード・Markdown の拡張子を変えたとき。</summary>
    <TestMethod>
    Public Sub DoesNotRefineWhenOptionsChange()
        Check("md", Function() New SearchOptions With {.ScopePath = "D:\docs"}, "md", Plain(), False)
        Check("md", Function() New SearchOptions With {.ScopePath = "D:\docs"}, "md", Function() New SearchOptions With {.ScopePath = "d:\DOCS"}, True)
        Check("md", Function() New SearchOptions With {.Mode = SearchMode.Files}, "md", Plain(), False)
        Check("md", Function() New SearchOptions With {.ScopePath = "D:\docs"}, "md", Function() New SearchOptions With {.ScopePath = "D:\docs", .ScopeChildrenOnly = True}, False,
              differs:=False)
        Check("m", Function() New SearchOptions With {.ScopePath = "D:\docs", .ScopeChildrenOnly = True},
              "md", Function() New SearchOptions With {.ScopePath = "D:\docs", .ScopeChildrenOnly = True}, True)
        Check("a", Function() New SearchOptions With {.Mode = SearchMode.Markdown, .MarkdownExtensions = {".md"}},
              "a", Function() New SearchOptions With {.Mode = SearchMode.Markdown, .MarkdownExtensions = {".md", ".m"}}, False)
        Check("a", Function() New SearchOptions With {.Mode = SearchMode.Files, .MarkdownExtensions = {".md"}},
              "a.", Function() New SearchOptions With {.Mode = SearchMode.Files, .MarkdownExtensions = {".m"}}, True)
    End Sub

    ''' <summary>
    ''' ピンの別名を足したら絞り込まない（別名も名前の語で探すため）。利用実績の変化では絞り込み、並びは新しい利用実績で並べ直す。
    ''' 写しの有無が変わったときも絞り込まない。
    ''' </summary>
    <TestMethod>
    Public Sub FollowsPinsButNotUsage()
        Check("週報", WithQuickAccess(), "週報", WithQuickAccess(), False,
              between:=Sub()
                           Dim added As Pin = _pins.AddPin("D:\docs", True)
                           _pins.SetAlias(added.Id, "週報")
                       End Sub)
        Check("docs", WithQuickAccess(), "docs", WithQuickAccess(), True,
              between:=Sub()
                           For i As Integer = 1 To 3
                               _usage.RecordUse("D:\archive\docs", True)
                           Next
                       End Sub)
        Dim top As String = _store.Read(Function(index As NameIndex) index.GetFullPath(NameSearcher.Search(index, SearchQuery.Parse("docs"), WithQuickAccess().Invoke()).Top(0).EntryIndex))
        Assert.AreEqual("D:\archive\docs", top, "利用実績で並べ直した")
        Check("docs", Plain(), "docs", WithQuickAccess(), False, differs:=False)
    End Sub

    ''' <summary>索引が変わった（版が上がった）ときと、索引の置き場所を取り替えた（版の値は同じ）とき。</summary>
    <TestMethod>
    Public Sub DoesNotRefineAcrossIndexChanges()
        Check("a.md", Plain(), "a.md", Plain(), False,
              between:=Sub() _store.Submit(Sub(index As NameIndex) AddPath(index, "D:\docs\data.md")).Wait())
        Using replaced As New IndexStore(BuildIndex("D:\zz\a.md"))
            Using fresh As New IndexStore(BuildIndex())
                ' 同じ版（どちらもまだ書き込んでいない）で、別の置き場所
                Assert.AreEqual(fresh.Version, replaced.Version)
                Dim previous As PreviousSearch = fresh.Read(
                    Function(index As NameIndex) PreviousSearch.Create(fresh, fresh.Version, index, SearchQuery.Parse("a.md"), Nothing,
                                                                       NameSearcher.Search(index, SearchQuery.Parse("a.md"))))
                Dim previousHits As IReadOnlyList(Of SearchHit) = previous.Hits
                replaced.Read(
                    Function(index As NameIndex) As Boolean
                        Dim query As SearchQuery = SearchQuery.Parse("a.md")
                        Assert.IsFalse(previous.CanRefine(replaced, replaced.Version, index, query, Nothing))
                        Assert.AreNotEqual(Describe(NameSearcher.Search(index, query)), Describe(NameSearcher.Refine(index, query, Nothing, previousHits, CancellationToken.None)))
                        Return True
                    End Function)
            End Using
        End Using
    End Sub

    ''' <summary>打ち進めるたびに検索する（NameSearchRunner）。結果は毎回、全件の走査と同じ。絞り込めるところでは絞り込む。</summary>
    <TestMethod>
    Public Sub RunnerRefinesWhileTyping()
        Using runner As New NameSearchRunner(_store)
            Dim refinable As Integer = 0
            Dim steps As String() = {"r", "re", "rea", "read", "readme", "readme.", "readme.m", "readme.md", "readme.md docs", "docs", "docs\", "docs\r"}
            For Each text As String In steps
                Assert.AreEqual(Expected(text), Search(runner, text), text)
            Next
            ' 絞り込めないのは、最初の r と、readme.md docs → docs（語が減った）と、docs → docs\（名前の語からパスを含む語へ）
            Assert.AreEqual(steps.Length - 3, runner.RefinedCount)
            _store.Submit(Sub(index As NameIndex) AddPath(index, "D:\docs\readme2.md")).Wait()
            Assert.AreEqual(Expected("docs\re"), Search(runner, "docs\re"), "索引が変わった後は全件を走査する")
            Assert.IsTrue(Search(runner, "docs\re").Contains("readme2.md"))
            Assert.AreEqual(steps.Length - 3 + 1, runner.RefinedCount, "同じクエリは絞り込む")
        End Using
    End Sub

    ''' <summary>
    ''' 結果を待たずに打ち進める（前の検索を取り消しながら、検索が重なる）。取り消された検索・前後して終わった検索があっても、最後の結果は全件の走査と同じ。
    ''' </summary>
    <TestMethod>
    Public Sub RunnerStaysCorrectWhenSearchesOverlap()
        For round As Integer = 1 To 20
            Using runner As New NameSearchRunner(_store)
                Dim last As Task(Of String) = Nothing
                For Each text As String In {"r", "re", "rea", "read", "readm", "readme", "readme.", "readme.m", "readme.md", "e.md", "e.m"}
                    last = runner.Start(SearchQuery.Parse(text), New SearchOptions(), Function(index As NameIndex, result As NameSearchResult) Format(index, result))
                Next
                Assert.AreEqual(Expected("e.m"), last.Result)
                ' 重なった検索のどれを覚えていても、次の検索は全件の走査と同じ
                Assert.AreEqual(Expected("e.md"), Search(runner, "e.md"))
            End Using
        Next
    End Sub

    ''' <summary>
    ''' 並べ方（列の順。M1-85a）は絞り込みに影響しない: 並べ方だけを変えても、語を足しても、前回のヒットから絞り込み、上位はすべての一致から
    ''' その列の順で選ぶ（全件の走査と同じ結果）。
    ''' </summary>
    <TestMethod>
    Public Sub RunnerRefinesWithColumnSort()
        Using runner As New NameSearchRunner(_store)
            Dim sorted As New SearchOptions With {.SortColumn = SearchSortColumn.Name, .SortDescending = True, .Limit = 2}
            Dim relevance As New SearchOptions With {.Limit = 2}
            Dim steps As Tuple(Of String, SearchOptions)() = {Tuple.Create("d", sorted), Tuple.Create("d", relevance), Tuple.Create("do", sorted), Tuple.Create("doc", relevance)}
            For Each [step] As Tuple(Of String, SearchOptions) In steps
                Dim query As String = [step].Item1
                Dim options As SearchOptions = [step].Item2
                Dim actual As String = runner.Start(SearchQuery.Parse(query), options, Function(index As NameIndex, result As NameSearchResult) Format(index, result)).Result
                Dim expected As String = _store.Read(Function(index As NameIndex) Format(index, NameSearcher.Search(index, SearchQuery.Parse(query), options)))
                Assert.AreEqual(expected, actual, query)
            Next
            Assert.AreEqual(3, runner.RefinedCount, "最初の検索のほかは、並べ方を変えても前回のヒットから絞り込む")
        End Using
    End Sub

    ''' <summary>Reset の後は、前回のヒットから絞り込まない（候補表示・フォルダ表示へ移ったとき。04 §5、M1-86）。取り消した検索の後でも同じ。</summary>
    <TestMethod>
    Public Sub RunnerResetForgetsPrevious()
        Using runner As New NameSearchRunner(_store)
            Search(runner, "r")
            runner.Reset()
            Assert.AreEqual(Expected("re"), Search(runner, "re"))
            Assert.AreEqual(0, runner.RefinedCount, "放した後は全件を走査する")
            Assert.AreEqual(Expected("rea"), Search(runner, "rea"))
            Assert.AreEqual(1, runner.RefinedCount, "次からはまた絞り込む")
            ' 表示用の形にしている間に取り消し、放す（クエリを消して候補表示に戻ったとき）
            Using projecting As New ManualResetEventSlim(False), release As New ManualResetEventSlim(False)
                Dim pending As Task(Of String) = runner.Start(SearchQuery.Parse("read"), New SearchOptions(),
                                                              Function(index As NameIndex, result As NameSearchResult)
                                                                  projecting.Set()
                                                                  release.Wait()
                                                                  Return Format(index, result)
                                                              End Function)
                Assert.IsTrue(projecting.Wait(10000))
                runner.Cancel()
                runner.Reset()
                release.Set()
                Try
                    pending.Wait(10000)
                    Assert.Fail("取り消した検索は結果を返さない")
                Catch ex As AggregateException When TypeOf ex.InnerException Is OperationCanceledException
                    ' 取り消し済み
                End Try
            End Using
            Assert.AreEqual(Expected("readm"), Search(runner, "readm"))
            Assert.AreEqual(2, runner.RefinedCount, "取り消した read は rea から絞り込んだが、取り消して放した後の readm は全件を走査する")
        End Using
    End Sub

    Private Function Search(runner As NameSearchRunner, text As String) As String
        Return runner.Start(SearchQuery.Parse(text), New SearchOptions(), Function(index As NameIndex, result As NameSearchResult) Format(index, result)).Result
    End Function

    Private Function Expected(text As String) As String
        Return _store.Read(Function(index As NameIndex) Format(index, NameSearcher.Search(index, SearchQuery.Parse(text), New SearchOptions())))
    End Function

    Private Shared Function Format(index As NameIndex, result As NameSearchResult) As String
        Return result.TotalCount.ToString(Globalization.CultureInfo.InvariantCulture) & ": " & String.Join(", ", result.Top.Select(Function(hit) index.GetFullPath(hit.EntryIndex)))
    End Function

End Class
