Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>本文検索の一連の流れ・範囲の判定・取り込みの進み具合・走らせ方（02 §3.9、04 §6。M3-08）。</summary>
<TestClass>
Public Class FullTextSearchTests

    Private Const DocsRoot As UShort = 1US
    Private Const OffRoot As UShort = 2US
    Private Const InnerRoot As UShort = 3US

    Private _folder As String
    Private _database As FullTextDatabase

    <TestInitialize>
    Public Sub CreateDatabase()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        _database = New FullTextDatabase(IO.Path.Combine(_folder, "fulltext.db"))
        _database.OpenOrRecreate()
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        ' 検索で使い回した読む接続を閉じてから消す（開いたままだと消せない）
        _database.ReleaseReadConnections()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Shared Function Content(path As String, body As String) As FullTextContent
        Return New FullTextContent(path, body.Length, 0, "UTF-8", IO.Path.GetFileName(path), body)
    End Function

    ''' <summary>
    ''' D:\docs（本文索引 ON）、D:\off（OFF）とその中の入れ子のルート D:\off\inner（ON）。D:\docs に a.md・sub\b.md、D:\off\inner に i.md。
    ''' </summary>
    Private Shared Function NewIndex() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim docs As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, DocsRoot, 0, 0)
        index.Add(docs, "a.md", EntryFlags.None, DocsRoot, 10, 100)
        Dim [sub] As Integer = index.Add(docs, "sub", EntryFlags.Directory, DocsRoot, 0, 0)
        index.Add([sub], "b.md", EntryFlags.None, DocsRoot, 20, 200)
        index.Add(-1, "D:\off", EntryFlags.Directory, OffRoot, 0, 0)
        Dim inner As Integer = index.Add(-1, "D:\off\inner", EntryFlags.Directory, InnerRoot, 0, 0)
        index.Add(inner, "i.md", EntryFlags.None, InnerRoot, 30, 300)
        Return index
    End Function

    Private Shared Function Target() As FullTextTarget
        Return New FullTextTarget({".md"}, {DocsRoot, InnerRoot})
    End Function

    ''' <summary>
    ''' 本文索引を読み、名前索引のロックの中で並べて行にする。行の名前・場所・大きさ・更新日時は名前索引のもので、文書の番号を持つ。名前索引にない文書
    ''' （消えた直後）は行に出さないが、総数には入る。未接続のルートの文書は RootUnavailable。
    ''' </summary>
    <TestMethod>
    Public Sub RunsSearchAndBuildsRows()
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {Content("D:\docs\a.md", "仕様書の本文"), Content("D:\docs\sub\b.md", "仕様書"),
                                                Content("D:\docs\gone.md", "仕様書"), Content("D:\off\inner\i.md", "仕様書と仕様書")}, Nothing, 0)
        End Using
        Using store As New IndexStore(NewIndex())
            Dim request As New FullTextSearchRequest(FullTextQuery.Parse("仕様書", True)) With {.UnavailableRoots = New HashSet(Of UShort) From {InnerRoot}}
            Dim result As FullTextSearchResult = FullTextSearch.Run(_database, store, request, CancellationToken.None)
            Assert.AreEqual(4, result.TotalCount, "総数は一致したすべての文書")
            CollectionAssert.AreEquivalent({"D:\docs\a.md", "D:\docs\sub\b.md", "D:\off\inner\i.md"}, result.Rows.Select(Function(row) row.FullPath).ToArray(),
                                           "名前索引にない gone.md は出さない")
            Dim a As SearchResultRow = result.Rows.Single(Function(row) row.Name = "a.md")
            Assert.AreEqual("D:\docs", a.Location)
            Assert.AreEqual(10L, a.Size)
            Assert.IsTrue(a.DocumentId > 0)
            Assert.IsNull(a.SnippetText, "抜粋は後から作る")
            Assert.AreEqual(SearchRowStatus.RootUnavailable, result.Rows.Single(Function(row) row.Name = "i.md").Status)
            Assert.AreEqual(ScopeCoverage.Indexed, result.Coverage)
            Dim byName As New FullTextSearchRequest(FullTextQuery.Parse("仕様書", True)) With {.SortColumn = SearchSortColumn.Name, .Limit = 2}
            CollectionAssert.AreEqual({"a.md", "b.md"}, FullTextSearch.Run(_database, store, byName, CancellationToken.None).Rows.Select(Function(row) row.Name).ToArray())
            Dim scoped As New FullTextSearchRequest(FullTextQuery.Parse("仕様書", True)) With {.Scope = "D:\docs\sub", .Target = Target(),
                                                                                                  .NameCoverage = Function(index) ScopeCoverage.Indexed}
            Dim scopedResult As FullTextSearchResult = FullTextSearch.Run(_database, store, scoped, CancellationToken.None)
            CollectionAssert.AreEqual({"b.md"}, scopedResult.Rows.Select(Function(row) row.Name).ToArray())
            Assert.AreEqual(ScopeCoverage.Indexed, scopedResult.Coverage)
            ' 範囲「このフォルダ直下」（M4-02）: 要求の印が検索まで届く
            Dim children As New FullTextSearchRequest(FullTextQuery.Parse("仕様書", True)) With {.Scope = "D:\docs", .ScopeChildrenOnly = True, .Target = Target(),
                                                                                                   .NameCoverage = Function(index) ScopeCoverage.Indexed}
            CollectionAssert.AreEqual({"a.md"}, FullTextSearch.Run(_database, store, children, CancellationToken.None).Rows.Select(Function(row) row.Name).ToArray())
        End Using
    End Sub

    ''' <summary>
    ''' 範囲の判定: 範囲を含むいちばん内側のルートの本文索引が ON なら対象。OFF のルートの中（名前索引の対象外も）は、中に ON のルートがあれば一部だけ、なければ対象外。
    ''' </summary>
    <TestMethod>
    Public Sub DecidesScopeCoverage()
        Dim index As NameIndex = NewIndex()
        Dim rule As FullTextTarget = Target()
        Assert.AreEqual(ScopeCoverage.Indexed, FullTextCoverage.Compute(index, "D:\docs\sub", ScopeCoverage.Indexed, rule))
        Assert.AreEqual(ScopeCoverage.Indexed, FullTextCoverage.Compute(index, "D:\off\inner", ScopeCoverage.Indexed, rule), "入れ子の ON のルート")
        Assert.AreEqual(ScopeCoverage.Partial, FullTextCoverage.Compute(index, "D:\off", ScopeCoverage.Indexed, rule), "OFF のルートの中に ON のルート")
        Assert.AreEqual(ScopeCoverage.NotIndexed, FullTextCoverage.Compute(index, "D:\off\other", ScopeCoverage.Indexed, rule))
        Assert.AreEqual(ScopeCoverage.Partial, FullTextCoverage.Compute(index, "D:\", ScopeCoverage.Partial, rule), "ルートの外で、中に ON のルート")
        Assert.AreEqual(ScopeCoverage.NotIndexed, FullTextCoverage.Compute(index, "D:\docs\excluded", ScopeCoverage.NotIndexed, rule), "名前索引の対象外")
        Assert.AreEqual(ScopeCoverage.NotIndexed, FullTextCoverage.Compute(index, "E:\x", ScopeCoverage.NotIndexed, rule))
        Assert.AreEqual(ScopeCoverage.NotIndexed, FullTextCoverage.Compute(index, "D:\docs", ScopeCoverage.Indexed, New FullTextTarget({".md"}, Array.Empty(Of UShort)())))
    End Sub

    ''' <summary>取り込みの進み具合: 待ち行列が空なら (0, 0)。積んだ件数は、処理した件数と残りの和。</summary>
    <TestMethod>
    Public Sub ReportsIngestProgress()
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, AddressOf Target, Nothing)
                Assert.IsFalse(service.GetProgress().IsBusy)
                service.Ingests.AddRange({New FullTextIngestRequest("D:\docs\a.md", 10, 100), New FullTextIngestRequest("D:\docs\sub\b.md", 20, 200)})
                Dim progress As FullTextProgress = service.GetProgress()
                Assert.IsTrue(progress.IsBusy)
                Assert.AreEqual(0, progress.Done)
                Assert.AreEqual(2, progress.Total)
                Assert.AreSame(_database, service.Database)
            End Using
        End Using
    End Sub

    ''' <summary>新しい作業を始めると前の作業を取り消す。今の作業かは IsCurrent で確かめる。</summary>
    <TestMethod>
    Public Sub RunsOnlyLatestTask()
        Using runner As New LatestTaskRunner()
            Dim started As New ManualResetEventSlim(False)
            Dim first As Task(Of Integer) = runner.Start(Function(token)
                                                             started.Set()
                                                             token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10))
                                                             token.ThrowIfCancellationRequested()
                                                             Return 1
                                                         End Function)
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(10)))
            Dim second As Task(Of Integer) = runner.Start(Function(token) 2)
            Assert.AreEqual(2, second.Result)
            Assert.IsTrue(runner.IsCurrent(second))
            Assert.IsFalse(runner.IsCurrent(first))
            Dim canceled As Boolean = False
            Try
                first.Wait(TimeSpan.FromSeconds(10))
            Catch ex As AggregateException When TypeOf ex.InnerException Is OperationCanceledException
                canceled = True
            End Try
            Assert.IsTrue(canceled, "前の作業は取り消される")
            runner.Cancel()
            Assert.IsFalse(runner.IsCurrent(second), "取り消した後は今の作業ではない")
        End Using
    End Sub

End Class
