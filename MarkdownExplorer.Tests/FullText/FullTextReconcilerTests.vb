Imports System.Threading
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FullTextReconcilerTests

    Private Const OnRoot As UShort = 1US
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
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Shared Function Target() As FullTextTarget
        Return New FullTextTarget({".md"}, {OnRoot, InnerRoot})
    End Function

    ''' <summary>
    ''' D:\docs（本文索引 ON）に a.md・b.md・new.md、その中の入れ子のルート D:\docs\inner（ON）に i.md、E:\off（OFF）に o.md を置いた索引。
    ''' </summary>
    Private Shared Function NewIndex() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim docs As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, OnRoot, 0, 0)
        index.Add(docs, "a.md", EntryFlags.None, OnRoot, 10, 100)
        index.Add(docs, "b.md", EntryFlags.None, OnRoot, 20, 999)
        index.Add(docs, "new.md", EntryFlags.None, OnRoot, 30, 300)
        Dim inner As Integer = index.Add(-1, "D:\docs\inner", EntryFlags.Directory, InnerRoot, 0, 0)
        index.Add(inner, "i.md", EntryFlags.None, InnerRoot, 40, 400)
        Dim off As Integer = index.Add(-1, "E:\off", EntryFlags.Directory, OffRoot, 0, 0)
        index.Add(off, "o.md", EntryFlags.None, OffRoot, 50, 500)
        Return index
    End Function

    Private Sub AddDocument(path As String, size As Long, lastWriteTime As Long)
        Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction()
            FullTextDocuments.Insert(connection, transaction, path, size, lastWriteTime, "UTF-8", 0)
            transaction.Commit()
        End Using
    End Sub

    Private Function DocumentPaths() As String()
        Using connection As SqliteConnection = _database.OpenConnection()
            Return FullTextDocuments.FindAll(connection).Select(Function(document) document.Path).ToArray()
        End Using
    End Function

    ''' <summary>
    ''' 突き合わせ（M3-03a）: 本文索引が ON のルートの Markdown を写し（入れ子のルートも）、すべての取り込み済みの文書と比べる。同じものは残し、違うもの・
    ''' ないものは取り込み、写しにない文書（消えた・OFF のルート・ルートを外した）は消す。
    ''' </summary>
    <TestMethod>
    Public Sub ReconcilesWholeIndexWithDocuments()
        AddDocument("D:\docs\a.md", 10, 100)         ' 同じ → 残す
        AddDocument("D:\docs\b.md", 20, 200)         ' 更新日時が違う → 取り込み直す
        AddDocument("D:\docs\gone.md", 1, 1)         ' 索引にない → 消す
        AddDocument("D:\docs\inner\i.md", 40, 400)   ' 入れ子のルート（ON）→ 残す
        AddDocument("E:\off\o.md", 50, 500)          ' OFF のルート → 消す
        AddDocument("F:\removed\r.md", 1, 1)         ' ルートを外した → 消す
        Dim index As NameIndex = NewIndex()
        Dim facts As List(Of FullTextChangeFacts) = FullTextReconciler.Gather(index, Target())
        Assert.AreEqual(1, facts.Count)
        Assert.IsTrue(facts(0).IsEverything)
        CollectionAssert.AreEquivalent({"D:\docs\a.md", "D:\docs\b.md", "D:\docs\new.md", "D:\docs\inner\i.md"}, facts(0).Files.Select(Function(file) file.Path).ToArray(),
                                       "OFF のルートの項目は写さない")
        Dim plan As FullTextPlan
        Using connection As SqliteConnection = _database.OpenConnection()
            plan = FullTextChangePlanner.Plan(connection, facts, Target())
            FullTextChangePlanner.Apply(connection, plan)
        End Using
        CollectionAssert.AreEquivalent({"D:\docs\b.md", "D:\docs\new.md"}, plan.Ingests.Select(Function(request) request.Path).ToArray())
        CollectionAssert.AreEquivalent({"D:\docs\gone.md", "E:\off\o.md", "F:\removed\r.md"}, plan.Deletions.Select(Function(document) document.Path).ToArray())
        CollectionAssert.AreEquivalent({"D:\docs\a.md", "D:\docs\b.md", "D:\docs\inner\i.md"}, DocumentPaths())

        Dim none As List(Of FullTextChangeFacts) = FullTextReconciler.Gather(index, New FullTextTarget({".md"}, Array.Empty(Of UShort)()))
        Assert.AreEqual(0, none(0).Files.Count, "ON のルートがなければ何も写さない（文書はすべて消える）")
    End Sub

    ''' <summary>
    ''' フォルダの知らせ（M3-02）でも、入れ子のルートの配下はフォルダの写しに入れる（名前索引では別の木なので、入れないと、その文書を「配下にもうない」として
    ''' 消してしまう）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsNestedRootDocumentsOnFolderChanges()
        AddDocument("D:\docs\inner\i.md", 40, 400)
        Dim index As NameIndex = NewIndex()
        Dim facts As List(Of FullTextChangeFacts) = FullTextChangePlanner.Gather(index, {"D:\docs"}, Target())
        Assert.IsTrue(facts(0).Files.Any(Function(file) file.Path = "D:\docs\inner\i.md"))
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim plan As FullTextPlan = FullTextChangePlanner.Plan(connection, facts, Target())
            Assert.IsFalse(plan.Deletions.Any(), "入れ子のルートの文書は消さない")
        End Using
    End Sub

    ''' <summary>
    ''' 全体の写しでも、大文字小文字だけの変更は表記を合わせ、クラウドのみになっても中身が同じ文書は残す。写しが空なら（ON のルートがない）すべて消す。
    ''' </summary>
    <TestMethod>
    Public Sub ReconcileHandlesCaseCloudAndEmpty()
        AddDocument("D:\DOCS\A.MD", 10, 100)
        AddDocument("D:\docs\c.md", 60, 600)
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim docs As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, OnRoot, 0, 0)
        index.Add(docs, "a.md", EntryFlags.None, OnRoot, 10, 100)
        index.Add(docs, "c.md", EntryFlags.CloudOnly, OnRoot, 60, 600)
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim plan As FullTextPlan = FullTextChangePlanner.Plan(connection, FullTextReconciler.Gather(index, Target()), Target())
            FullTextChangePlanner.Apply(connection, plan)
            Assert.AreEqual(0, plan.Deletions.Count)
            Assert.AreEqual(0, plan.Ingests.Count)
            Assert.AreEqual("D:\docs\a.md", plan.Renames.Single().Item2)
        End Using
        CollectionAssert.AreEquivalent({"D:\docs\a.md", "D:\docs\c.md"}, DocumentPaths())
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim off As New FullTextTarget({".md"}, Array.Empty(Of UShort)())
            Dim plan As FullTextPlan = FullTextChangePlanner.Plan(connection, FullTextReconciler.Gather(index, off), off)
            FullTextChangePlanner.Apply(connection, plan)
            Assert.AreEqual(2, plan.Deletions.Count, "ON のルートがなければ、すべて消す")
        End Using
        Assert.AreEqual(0, DocumentPaths().Length)
    End Sub

    ''' <summary>
    ''' 突き合わせで、待ち行列のうち取り込む対象でなくなったもの（本文索引を OFF にした・ルートを外した。まだ取り込んでいなくても）は外す。待ち行列は、
    ''' 外すのも、まとめて残すのもできる。
    ''' </summary>
    <TestMethod>
    Public Sub ReconcileDropsQueuedRequestsThatAreNoLongerTargets()
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, AddressOf Target, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(50))
                Dim reconciled As New ManualResetEventSlim(False)
                AddHandler service.Reconciled, Sub(sender, e) reconciled.Set()
                service.Ingests.AddRange({New FullTextIngestRequest("E:\off\o.md", 50, 500), New FullTextIngestRequest("F:\removed\r.md", 1, 1),
                                          New FullTextIngestRequest("D:\DOCS\A.MD", 10, 100)})
                service.RequestReconcile()
                Assert.IsTrue(reconciled.Wait(TimeSpan.FromSeconds(10)))
                Dim queued As String() = service.Ingests.Take(100).Select(Function(request) request.Path).ToArray()
                CollectionAssert.AreEquivalent({"D:\docs\a.md", "D:\docs\b.md", "D:\docs\new.md", "D:\docs\inner\i.md"}, queued,
                                               "OFF のルート・外したルートの要求は外し、対象は入れ直す（a.md は今の表記）")
            End Using
        End Using
        Dim queue As New FullTextIngestQueue()
        queue.AddRange({New FullTextIngestRequest("D:\a.md", 1, 1), New FullTextIngestRequest("D:\b.md", 1, 1), New FullTextIngestRequest("D:\c.md", 1, 1)})
        Assert.AreEqual(2, queue.RetainOnly(New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"d:\B.MD"}))
        Assert.AreEqual("D:\b.md", queue.Take(10).Single().Path)
    End Sub

    ''' <summary>
    ''' 未接続のルート（M4-180）: つながっているとみなして積んだ取り込みは、未接続と知らされた後の突き合わせで待ち行列から外し、取り込み済みの文書は
    ''' 変わっていても残す（つながったら、次の突き合わせで取り込む）。
    ''' </summary>
    <TestMethod>
    Public Sub ReconcileDropsQueuedRequestsOfPausedRoots()
        AddDocument("D:\docs\inner\i.md", 41, 401)   ' 変わった文書（つながっていれば取り込み直す）
        Dim paused As Boolean = False
        Dim targetOf As Func(Of FullTextTarget) = Function() If(paused, New FullTextTarget({".md"}, {OnRoot, InnerRoot}, {InnerRoot}), Target())
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, targetOf, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(50))
                Dim reconciled As New ManualResetEventSlim(False)
                AddHandler service.Reconciled, Sub(sender, e) reconciled.Set()
                service.RequestReconcile()
                Assert.IsTrue(reconciled.Wait(TimeSpan.FromSeconds(10)))
                CollectionAssert.Contains(service.Ingests.Take(100).Select(Function(request) request.Path).ToArray(), "D:\docs\inner\i.md",
                                          "つながっているとみなしている間は積む")
                service.Ingests.AddRange({New FullTextIngestRequest("D:\docs\inner\i.md", 41, 401)})
                paused = True
                reconciled.Reset()
                service.RequestReconcile()
                Assert.IsTrue(reconciled.Wait(TimeSpan.FromSeconds(10)))
                Dim queued As String() = service.Ingests.Take(100).Select(Function(request) request.Path).ToArray()
                CollectionAssert.DoesNotContain(queued, "D:\docs\inner\i.md", "未接続のルートの取り込みは外す")
                CollectionAssert.Contains(queued, "D:\docs\new.md", "つながっているルートの取り込みは残す")
            End Using
        End Using
        CollectionAssert.Contains(DocumentPaths(), "D:\docs\inner\i.md", "取り込み済みの文書は消さない")
    End Sub

    ''' <summary>サービス: 突き合わせを頼むと、少し待ってから突き合わせ、続けて頼まれても 1 回にまとめる。</summary>
    <TestMethod>
    Public Sub ServiceReconcilesOnRequest()
        AddDocument("D:\docs\gone.md", 1, 1)
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, AddressOf Target, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(100))
                Dim count As Integer = 0
                Dim reconciled As New ManualResetEventSlim(False)
                Dim last As FullTextPlan = Nothing
                AddHandler service.Reconciled, Sub(sender, e)
                                                   Interlocked.Increment(count)
                                                   last = e.Plan
                                                   reconciled.Set()
                                               End Sub
                service.RequestReconcile()
                service.RequestReconcile()
                service.RequestReconcile()
                Assert.IsTrue(reconciled.Wait(TimeSpan.FromSeconds(10)))
                Thread.Sleep(300)
                Assert.AreEqual(1, Volatile.Read(count), "続けて頼んでも 1 回")
                Assert.AreEqual(1, last.Deletions.Count)
                Assert.AreEqual(4, service.Ingests.Count, "a.md・b.md・new.md・inner\i.md を取り込む")
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' 使っている間に本文索引が壊れていると分かったら（SQLITE_CORRUPT・SQLITE_NOTADB。内側の例外でも。M3-51）、その起動で 1 回だけ作り直す。壊れていたのでない
    ''' 失敗（使用中など）では作り直さない。
    ''' </summary>
    <TestMethod>
    Public Sub RebuildsOnceWhenCorruptionIsReported()
        AddDocument("D:\docs\gone.md", 1, 1)
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, AddressOf Target, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(50))
                Dim rebuilt As New SemaphoreSlim(0)
                AddHandler service.Rebuilt, Sub(sender, e) rebuilt.Release()
                Assert.IsFalse(service.ReportFailure(New SqliteException("使用中", 5)), "壊れていたのでない")
                Assert.IsFalse(service.ReportFailure(New InvalidOperationException("ほか")))
                Assert.IsFalse(rebuilt.Wait(TimeSpan.FromMilliseconds(300)))
                Assert.IsTrue(service.ReportFailure(New InvalidOperationException("包んだ", New SqliteException("壊れている", 11))))
                Assert.IsTrue(rebuilt.Wait(TimeSpan.FromSeconds(10)), "作り直す")
                Assert.IsFalse(DocumentPaths().Contains("D:\docs\gone.md"), "作り直した（前の文書はない）")
                Assert.IsFalse(service.ReportFailure(New SqliteException("データベースでない", 26)), "この起動では 1 回だけ")
                Assert.IsFalse(rebuilt.Wait(TimeSpan.FromMilliseconds(300)))
            End Using
        End Using
        Assert.IsTrue(FullTextDatabase.IsCorruption(New SqliteException("x", 26)))
        Assert.IsFalse(FullTextDatabase.IsCorruption(Nothing))
    End Sub

    ''' <summary>
    ''' フォルダの知らせ（現れたフォルダの配下をスキャンし終えた。M3-50）: 知らせたときの配下を写して当てる。最初の知らせの後に配下へ足された文書も、
    ''' スキャンし終えたときの知らせで取り込む。
    ''' </summary>
    <TestMethod>
    Public Sub FolderNotificationPicksUpItemsAddedLater()
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, AddressOf Target, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(50))
                Dim applied As New SemaphoreSlim(0)
                AddHandler service.Applied, Sub(sender, e) applied.Release()
                ' フォルダが現れた（配下はまだ）
                store.Submit(Sub(index)
                                 Dim docs As Integer = index.FindPath("D:\docs")
                                 index.Add(docs, "fresh", EntryFlags.Directory, OnRoot, 0, 0)
                             End Sub).Wait()
                service.NotifyChanged("D:\docs\fresh")
                Assert.IsTrue(applied.Wait(TimeSpan.FromSeconds(10)))
                Assert.AreEqual(0, service.Ingests.Count, "配下がまだないので、取り込むものはない")
                ' 反映の後で、配下のスキャンが文書を足した（変更の知らせは来ない）。スキャンし終えたときのフォルダの知らせで取り込む
                store.Submit(Sub(index)
                                 Dim fresh As Integer = index.FindPath("D:\docs\fresh")
                                 index.Add(fresh, "late.md", EntryFlags.None, OnRoot, 70, 700)
                             End Sub).Wait()
                service.NotifyChanged("D:\docs\fresh")
                Assert.IsTrue(applied.Wait(TimeSpan.FromSeconds(10)))
                CollectionAssert.AreEqual({"D:\docs\fresh\late.md"}, service.Ingests.Take(10).Select(Function(request) request.Path).ToArray())
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' 本文索引が ON のルートが決まる前（起動の途中・読み込むだけの起動・索引の更新を止めた起動）は、突き合わせ・変更の当てをしない（写しが空になり、
    ''' 取り込み済みの文書をすべて消してしまうため。M3-49）。ルートが決まった後の依頼で突き合わせる。決まっていない対象は、検索ではすべての文書を対象にし、
    ''' 写し・当て方の計画には使えない。
    ''' </summary>
    <TestMethod>
    Public Sub WaitsForRootsBeforeReconciling()
        AddDocument("D:\docs\a.md", 10, 100)
        AddDocument("E:\off\o.md", 50, 500)
        Dim determined As Integer = 0
        Dim current As Func(Of FullTextTarget) = Function() If(Volatile.Read(determined) <> 0, Target(), New FullTextTarget({".md"}, Nothing))
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, current, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(50))
                Dim reconciled As New ManualResetEventSlim(False)
                Dim applied As New ManualResetEventSlim(False)
                AddHandler service.Reconciled, Sub(sender, e) reconciled.Set()
                AddHandler service.Applied, Sub(sender, e) applied.Set()
                service.RequestReconcile()
                service.NotifyChanged("E:\off")
                Assert.IsFalse(reconciled.Wait(TimeSpan.FromMilliseconds(800)), "ルートが決まる前は突き合わせない")
                Assert.IsFalse(applied.Wait(TimeSpan.FromMilliseconds(800)), "変更の知らせも当てない（捨てて、決まった後の突き合わせで拾う）")
                CollectionAssert.AreEquivalent({"D:\docs\a.md", "E:\off\o.md"}, DocumentPaths(), "取り込み済みの文書を消さない")
                Assert.AreEqual(0, service.Ingests.Count)
                Volatile.Write(determined, 1)
                service.RequestReconcile()
                Assert.IsTrue(reconciled.Wait(TimeSpan.FromSeconds(10)), "決まった後の依頼で突き合わせる")
                CollectionAssert.AreEquivalent({"D:\docs\a.md"}, DocumentPaths(), "OFF のルートの文書は、決まってから消す")
            End Using
        End Using
        Dim unknown As New FullTextTarget({".md"}, Nothing)
        Assert.IsFalse(unknown.IsDetermined)
        Assert.IsTrue(unknown.HasRoots, "検索で「ON のルートがない」と知らせない")
        Assert.IsTrue(unknown.IncludesRoot(OffRoot), "検索では、取り込み済みの文書をすべて対象にする")
        Assert.IsTrue(Target().IsDetermined)
        Assert.ThrowsExactly(Of InvalidOperationException)(Function() FullTextReconciler.Gather(NewIndex(), unknown))
        Assert.ThrowsExactly(Of InvalidOperationException)(Function() FullTextChangePlanner.Gather(NewIndex(), {"D:\docs"}, unknown))
        Using connection As SqliteConnection = _database.OpenConnection()
            Assert.ThrowsExactly(Of InvalidOperationException)(Function() FullTextChangePlanner.Plan(connection, New List(Of FullTextChangeFacts)(), unknown))
        End Using
    End Sub

    ''' <summary>
    ''' 名前索引がそろっていないルート（まだスキャンし終えていない）の配下の文書は、写しになくても消さない。ほかのルートの文書は、これまでどおり消す
    ''' （B-FT-01。M4-303）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsDocumentsOfUnsettledRoots()
        AddDocument("E:\off\o.md", 50, 500)          ' 写しにない・そろっていないルートの配下 → 残す
        AddDocument("D:\docs\gone.md", 1, 1)         ' 写しにない・そろったルート → 消す
        Dim index As NameIndex = NewIndex()
        Dim target As New FullTextTarget({".md"}, {OnRoot, InnerRoot}, Nothing, {"E:\off"}, False)
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim plan As FullTextPlan = FullTextChangePlanner.Plan(connection, FullTextReconciler.Gather(index, target), target)
            FullTextChangePlanner.Apply(connection, plan)
            CollectionAssert.AreEqual({"D:\docs\gone.md"}, plan.Deletions.Select(Function(document) document.Path).ToArray())
        End Using
        CollectionAssert.AreEquivalent({"E:\off\o.md"}, DocumentPaths())
    End Sub

    ''' <summary>ルートの状態から、そろっていないルートとスキャンが走っているかを選ぶ（M4-303）。</summary>
    <TestMethod>
    Public Sub SelectsUnsettledRoots()
        Dim summaries As New Dictionary(Of String, RootSummary) From {
            {"D:\a", New RootSummary("D:\a", RootConnectionState.Connected, 10, True, False, False)},
            {"D:\b", New RootSummary("D:\b", RootConnectionState.Connected, 0, False, False, False)},
            {"D:\c", New RootSummary("D:\c", RootConnectionState.Connected, 5, True, True, False)}}
        Dim scanning As Boolean
        CollectionAssert.AreEquivalent({"D:\b", "D:\c"}, FullTextTarget.UnsettledRoots(summaries, scanning))
        Assert.IsFalse(scanning, "スキャン済みのルートの再スキャン（D:\c）や、走っていない未スキャン（D:\b）では、突き合わせを延ばさない")
        summaries("D:\d") = New RootSummary("D:\d", RootConnectionState.Connected, 0, False, True, False)
        CollectionAssert.AreEquivalent({"D:\b", "D:\c", "D:\d"}, FullTextTarget.UnsettledRoots(summaries, scanning))
        Assert.IsTrue(scanning, "まだ 1 度もスキャンし終えていないルートをスキャンしている")
        FullTextTarget.UnsettledRoots(New Dictionary(Of String, RootSummary)(), scanning)
        Assert.IsFalse(scanning)
    End Sub

    ''' <summary>
    ''' 初回のスキャン中は突き合わせを延ばすが、延ばす時間には上限がある（上限を過ぎたら、そろっていないルートの文書を残したまま突き合わせる。M4-303）。
    ''' </summary>
    <TestMethod>
    Public Sub DefersReconcileWhileFirstScanButNotForever()
        AddDocument("D:\docs\gone.md", 1, 1)
        Dim scanning As New FullTextTarget({".md"}, {OnRoot, InnerRoot}, Nothing, {"E:\off"}, True)
        Using store As New IndexStore(NewIndex())
            ' 上限が長ければ、延ばし続ける
            Using service As New FullTextService(_database, store, Function() scanning, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(20),
                                                 reconcileDeferLimit:=TimeSpan.FromHours(1))
                Dim reconciled As New ManualResetEventSlim(False)
                AddHandler service.Reconciled, Sub(sender, e) reconciled.Set()
                service.RequestReconcile()
                Assert.IsFalse(reconciled.Wait(TimeSpan.FromMilliseconds(600)), "スキャン中は突き合わせない")
                CollectionAssert.AreEquivalent({"D:\docs\gone.md"}, DocumentPaths())
            End Using
            ' 上限が 0 なら、延ばさずに突き合わせる
            Using service As New FullTextService(_database, store, Function() scanning, Nothing, reconcileDelay:=TimeSpan.FromMilliseconds(20),
                                                 reconcileDeferLimit:=TimeSpan.Zero)
                Dim reconciled As New ManualResetEventSlim(False)
                AddHandler service.Reconciled, Sub(sender, e) reconciled.Set()
                service.RequestReconcile()
                Assert.IsTrue(reconciled.Wait(TimeSpan.FromSeconds(10)), "上限を過ぎたら突き合わせる")
                CollectionAssert.DoesNotContain(DocumentPaths(), "D:\docs\gone.md")
            End Using
        End Using
    End Sub

    ''' <summary>大文字小文字だけが違う 2 つの項目があっても、突き合わせは 1 回で収まる（同じ行を取り合わない。B-FT-12）。</summary>
    <TestMethod>
    Public Sub ReconcileSettlesWithCaseOnlyDuplicates()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim docs As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, OnRoot, 0, 0)
        index.Add(docs, "A.md", EntryFlags.None, OnRoot, 10, 100)
        index.Add(docs, "a.md", EntryFlags.None, OnRoot, 10, 100)
        AddDocument("D:\docs\A.md", 10, 100)
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim plan As FullTextPlan = FullTextChangePlanner.Plan(connection, FullTextReconciler.Gather(index, Target()), Target())
            Assert.AreEqual(0, plan.Ingests.Count, "取り込み直さない")
            Assert.AreEqual(0, plan.Deletions.Count)
        End Using
    End Sub

End Class
