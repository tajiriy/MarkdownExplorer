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

End Class
