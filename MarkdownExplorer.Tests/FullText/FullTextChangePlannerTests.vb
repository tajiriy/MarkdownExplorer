Imports System.Threading
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FullTextChangePlannerTests

    Private Const RootPath As String = "D:\docs"
    Private Const RootId As UShort = 1US
    Private Const OtherRootId As UShort = 2US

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
        Return New FullTextTarget({".md", ".markdown"}, {RootId})
    End Function

    ''' <summary>D:\docs（ルート 1）に、a.md・sub\b.md・sub\c.txt・big.md（3MB）・cloud.md（クラウドのみ）を置いた索引。</summary>
    Private Shared Function NewIndex() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, RootPath, EntryFlags.Directory, RootId, 0, 0)
        index.Add(root, "a.md", EntryFlags.None, RootId, 10, 100)
        Dim [sub] As Integer = index.Add(root, "sub", EntryFlags.Directory, RootId, 0, 0)
        index.Add([sub], "b.md", EntryFlags.None, RootId, 20, 200)
        index.Add([sub], "c.txt", EntryFlags.None, RootId, 30, 300)
        index.Add(root, "big.md", EntryFlags.None, RootId, 3L * 1024 * 1024, 400)
        index.Add(root, "cloud.md", EntryFlags.CloudOnly, RootId, 50, 500)
        Return index
    End Function

    Private Sub AddDocument(path As String, size As Long, lastWriteTime As Long)
        Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction()
            Dim id As Long = FullTextDocuments.Insert(connection, transaction, path, size, lastWriteTime, "UTF-8", 0)
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "INSERT INTO md_fts (rowid, title, body) VALUES ($id, $title, '本文');"
                command.Parameters.AddWithValue("$id", id)
                command.Parameters.AddWithValue("$title", IO.Path.GetFileName(path))
                command.ExecuteNonQuery()
            End Using
            transaction.Commit()
        End Using
    End Sub

    Private Function PlanFor(index As NameIndex, ParamArray paths As String()) As FullTextPlan
        Return PlanFor(index, Target(), paths)
    End Function

    Private Function PlanFor(index As NameIndex, rule As FullTextTarget, ParamArray paths As String()) As FullTextPlan
        Dim facts As List(Of FullTextChangeFacts) = FullTextChangePlanner.Gather(index, paths, rule)
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim plan As FullTextPlan = FullTextChangePlanner.Plan(connection, facts, rule)
            FullTextChangePlanner.Apply(connection, plan)
            Return plan
        End Using
    End Function

    Private Function DocumentPaths() As String()
        Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT path FROM md_doc ORDER BY path_key;"
            Dim result As New List(Of String)()
            Using reader As SqliteDataReader = command.ExecuteReader()
                While reader.Read()
                    result.Add(reader.GetString(0))
                End While
            End Using
            Return result.ToArray()
        End Using
    End Function

    Private Function FtsCount() As Long
        Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT count(*) FROM md_fts;"
            Return CLng(command.ExecuteScalar())
        End Using
    End Function

    Private Shared Function IngestPaths(plan As FullTextPlan) As String()
        Return plan.Ingests.Select(Function(request) request.Path).OrderBy(Function(path) path, StringComparer.OrdinalIgnoreCase).ToArray()
    End Function

    ''' <summary>
    ''' 取り込む対象（02 §3.9）: Markdown の拡張子のファイルで、2MB 以下、本文索引が ON のルートの中、クラウドのみでない。フォルダの知らせでは、配下の対象を
    ''' すべて取り込む。
    ''' </summary>
    <TestMethod>
    Public Sub IngestsMarkdownTargetsOnly()
        Dim index As NameIndex = NewIndex()
        Dim plan As FullTextPlan = PlanFor(index, RootPath)
        CollectionAssert.AreEqual({"D:\docs\a.md", "D:\docs\sub\b.md"}, IngestPaths(plan), "大きすぎる・クラウドのみ・Markdown でないものは取り込まない")
        Assert.AreEqual(10L, plan.Ingests.Single(Function(request) request.Path = "D:\docs\a.md").Size)
        Assert.AreEqual(0, plan.Deletions.Count)

        Dim rule As FullTextTarget = Target()
        Assert.IsTrue(rule.IsMarkdownName("README.MD"), "拡張子の大文字小文字は区別しない")
        Assert.IsFalse(rule.Includes("a.md", EntryFlags.None, 10, OtherRootId), "本文索引が OFF のルートの中")
        Assert.IsTrue(rule.Includes("a.md", EntryFlags.None, FullTextTarget.MaxBytes, RootId), "2MB ちょうどは取り込む")
        Assert.IsFalse(rule.Includes("a.md", EntryFlags.Directory, 0, RootId), "フォルダ")
        Assert.IsFalse(New FullTextTarget({".md"}, Array.Empty(Of UShort)()).HasRoots)
    End Sub

    ''' <summary>
    ''' 未接続のルート（取り込みを止めたルート）の文書は、取り込みに積まず（待ち行列からも外す）、取り込み済みの文書は変わっていても残す。つながったら
    ''' 取り込む（02 §3.9。07 §1 の 433。M4-180）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsButDoesNotIngestDocumentsOfPausedRoots()
        AddDocument("D:\docs\sub\b.md", 20, 999)
        Dim paused As New FullTextTarget({".md", ".markdown"}, {RootId}, {RootId})
        Dim plan As FullTextPlan = PlanFor(NewIndex(), paused, RootPath)
        Assert.AreEqual(0, plan.Ingests.Count, "読めないので取り込まない")
        Assert.AreEqual(0, plan.Deletions.Count, "取り込み済みの文書は、変わっていても消さない")
        CollectionAssert.IsSubsetOf({"D:\docs\a.md", "D:\docs\sub\b.md"}, plan.Excluded.ToArray(), "積んであれば外す")
        CollectionAssert.AreEqual({"D:\docs\sub\b.md"}, DocumentPaths())
        Assert.IsTrue(paused.IsPaused(RootId))
        Assert.IsFalse(paused.IsPaused(OtherRootId))
        Assert.IsTrue(paused.Includes("a.md", EntryFlags.None, 10, RootId), "対象ではある（検索の範囲は変えない）")
        Assert.IsFalse(paused.ShouldIngest("a.md", EntryFlags.None, 10, RootId))
        Assert.IsTrue(Target().ShouldIngest("a.md", EntryFlags.None, 10, RootId))

        Dim reconnected As FullTextPlan = PlanFor(NewIndex(), RootPath)
        CollectionAssert.AreEqual({"D:\docs\a.md", "D:\docs\sub\b.md"}, IngestPaths(reconnected), "つながったら取り込む")
    End Sub

    ''' <summary>
    ''' 未接続のルートでも、大文字小文字だけが変わった文書は表記を合わせ、取り込む対象でない文書（2MB を超えた）は、つながっているときと同じく消す
    ''' （止めるのは取り込みだけ。M4-180 のタスクのレビュー）。
    ''' </summary>
    <TestMethod>
    Public Sub PausedRootsStillFollowCaseAndDropNonTargets()
        AddDocument("D:\DOCS\A.MD", 10, 100)
        AddDocument("D:\docs\big.md", 3L * 1024 * 1024, 400)
        Dim paused As New FullTextTarget({".md", ".markdown"}, {RootId}, {RootId})
        Dim plan As FullTextPlan = PlanFor(NewIndex(), paused, RootPath)
        Assert.AreEqual(0, plan.Ingests.Count)
        Assert.AreEqual("D:\docs\a.md", plan.Renames.Single().Item2)
        Assert.AreEqual("D:\docs\big.md", plan.Deletions.Single().Path)
        CollectionAssert.AreEqual({"D:\docs\a.md"}, DocumentPaths())
    End Sub

    ''' <summary>取り込み済みで大きさと更新日時が同じなら、何もしない。違えば取り込み直す（文書は消さずに、取り込むときに置き換える）。</summary>
    <TestMethod>
    Public Sub ReingestsOnlyChangedDocuments()
        AddDocument("D:\docs\a.md", 10, 100)
        AddDocument("D:\docs\sub\b.md", 20, 999)
        Dim index As NameIndex = NewIndex()
        Dim plan As FullTextPlan = PlanFor(index, "D:\docs\a.md", "D:\docs\sub\b.md")
        CollectionAssert.AreEqual({"D:\docs\sub\b.md"}, IngestPaths(plan))
        Assert.AreEqual(0, plan.Deletions.Count)
        CollectionAssert.AreEqual({"D:\docs\a.md", "D:\docs\sub\b.md"}, DocumentPaths())
    End Sub

    ''' <summary>索引から消えた文書・フォルダの配下の文書は、全文索引の行ごと消す（D:\docs\sub を消しても、D:\docs\sub2 の文書は消さない）。</summary>
    <TestMethod>
    Public Sub DeletesMissingDocumentsAndFolders()
        AddDocument("D:\docs\a.md", 10, 100)
        AddDocument("D:\docs\sub\b.md", 20, 200)
        AddDocument("D:\docs\sub\deep\d.md", 1, 1)
        AddDocument("D:\docs\sub2\e.md", 1, 1)
        Dim index As New NameIndex(New TextNormalizer(True))
        index.Add(-1, RootPath, EntryFlags.Directory, RootId, 0, 0)
        Dim plan As FullTextPlan = PlanFor(index, "D:\docs\a.md", "D:\docs\sub")
        Assert.AreEqual(3, plan.Deletions.Count)
        CollectionAssert.AreEqual({"D:\docs\sub2\e.md"}, DocumentPaths())
        Assert.AreEqual(1L, FtsCount(), "全文索引の行も消す")
    End Sub

    ''' <summary>
    ''' 対象でなくなった文書は消す（拡張子が変わった・本文索引が OFF のルートになった・2MB を超えた）。クラウドのみになったが大きさと更新日時が同じ文書は残す。
    ''' </summary>
    <TestMethod>
    Public Sub DeletesDocumentsThatAreNoLongerTargets()
        AddDocument("D:\docs\big.md", 100, 400)
        AddDocument("D:\docs\cloud.md", 50, 500)
        AddDocument("D:\docs\sub\c.txt", 30, 300)
        Dim index As NameIndex = NewIndex()
        Dim plan As FullTextPlan = PlanFor(index, "D:\docs\big.md", "D:\docs\cloud.md", "D:\docs\sub\c.txt")
        CollectionAssert.AreEquivalent({"D:\docs\big.md", "D:\docs\sub\c.txt"}, plan.Deletions.Select(Function(document) document.Path).ToArray())
        CollectionAssert.AreEqual({"D:\docs\cloud.md"}, DocumentPaths(), "クラウドのみでも、中身が同じなら残す")
        Assert.AreEqual(0, plan.Ingests.Count, "クラウドのみは取り込まない")

        Dim other As FullTextPlan = PlanFor(index, "D:\docs\cloud.md")
        Assert.IsTrue(other.IsEmpty)
        AddDocument("D:\docs\a.md", 10, 100)
        Dim offIndex As New NameIndex(New TextNormalizer(True))
        Dim offRoot As Integer = offIndex.Add(-1, RootPath, EntryFlags.Directory, OtherRootId, 0, 0)
        offIndex.Add(offRoot, "a.md", EntryFlags.None, OtherRootId, 10, 100)
        Dim off As FullTextPlan = PlanFor(offIndex, RootPath)
        Assert.IsTrue(off.Deletions.Any(Function(document) document.Path = "D:\docs\a.md"), "本文索引が OFF のルートの文書は消す")
    End Sub

    ''' <summary>
    ''' フォルダの名前の変更・移動: 消える文書と、取り込む文書のファイルの名前・大きさ・更新日時が同じなら、取り込み直さずにパスを書き換える（全文索引の行は
    ''' そのまま）。ファイルの名前が変わったときは取り込み直す。
    ''' </summary>
    <TestMethod>
    Public Sub RenamesMovedDocumentsWithoutReingesting()
        AddDocument("D:\docs\old\b.md", 20, 200)
        AddDocument("D:\docs\old\x.md", 5, 50)
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, RootPath, EntryFlags.Directory, RootId, 0, 0)
        Dim moved As Integer = index.Add(root, "new", EntryFlags.Directory, RootId, 0, 0)
        index.Add(moved, "b.md", EntryFlags.None, RootId, 20, 200)
        index.Add(moved, "y.md", EntryFlags.None, RootId, 5, 50)
        Dim plan As FullTextPlan = PlanFor(index, "D:\docs\old", "D:\docs\new")
        Assert.AreEqual(1, plan.Renames.Count)
        Assert.AreEqual("D:\docs\new\b.md", plan.Renames(0).Item2)
        CollectionAssert.AreEqual({"D:\docs\new\y.md"}, IngestPaths(plan), "名前の変わったファイルは取り込み直す")
        CollectionAssert.AreEqual({"D:\docs\old\x.md"}, plan.Deletions.Select(Function(document) document.Path).ToArray())
        CollectionAssert.AreEqual({"D:\docs\new\b.md"}, DocumentPaths())
        Assert.AreEqual(1L, FtsCount(), "書き換えた文書の全文索引の行は残す")
        Using connection As SqliteConnection = _database.OpenConnection()
            Assert.IsNotNull(FullTextDocuments.Find(connection, "d:\DOCS\New\B.MD"), "照合用のキーで、大文字小文字を区別せずに引ける")
            Assert.AreEqual(0, FullTextDocuments.FindUnder(connection, "D:\docs\new\b").Count)
        End Using
    End Sub

    ''' <summary>フォルダの配下の範囲は、区切り文字まで含めて比べる（D:\a の配下に D:\ab は入らない）。ドライブの直下も引ける。</summary>
    <TestMethod>
    Public Sub FindsDocumentsUnderFolders()
        AddDocument("D:\a\1.md", 1, 1)
        AddDocument("D:\ab\2.md", 1, 1)
        AddDocument("D:\a]\3.md", 1, 1)
        Using connection As SqliteConnection = _database.OpenConnection()
            CollectionAssert.AreEqual({"D:\a\1.md"}, FullTextDocuments.FindUnder(connection, "D:\a").Select(Function(document) document.Path).ToArray())
            Assert.AreEqual(3, FullTextDocuments.FindUnder(connection, "D:\").Count)
        End Using
        Assert.AreEqual("D:\", FullTextDocuments.RangeOf("D:\").Item1)
        Assert.AreEqual("D:]", FullTextDocuments.RangeOf("D:\").Item2)
    End Sub

    ''' <summary>
    ''' 大文字小文字だけが変わった文書は、取り込み直さずに表記を名前索引に合わせる。取り込む対象から外れたパス（まだ取り込んでいないものも）と、なくなった
    ''' フォルダは、取り込みの待ち行列から外すために返す。
    ''' </summary>
    <TestMethod>
    Public Sub RenamesCaseChangesAndReportsExcludedPaths()
        AddDocument("D:\docs\A.MD", 10, 100)
        Dim index As NameIndex = NewIndex()
        Dim plan As FullTextPlan = PlanFor(index, "D:\docs\a.md", "D:\docs\big.md", "D:\docs\gone")
        Assert.AreEqual(1, plan.Renames.Count)
        Assert.AreEqual("D:\docs\a.md", plan.Renames(0).Item2)
        Assert.AreEqual(0, plan.Ingests.Count, "中身は同じなので取り込み直さない")
        CollectionAssert.AreEqual({"D:\docs\a.md"}, DocumentPaths(), "表記を名前索引に合わせた")
        CollectionAssert.AreEquivalent({"D:\docs\big.md", "D:\docs\gone"}, plan.Excluded.ToArray())
        CollectionAssert.AreEqual({"D:\docs\gone"}, plan.ExcludedFolders.ToArray())

        Dim queue As New FullTextIngestQueue()
        queue.Add(New FullTextIngestRequest("D:\docs\gone\x.md", 1, 1))
        queue.Add(New FullTextIngestRequest("D:\docs\gone2\y.md", 1, 1))
        Assert.AreEqual(1, queue.RemoveUnder("D:\DOCS\GONE"), "区切り文字まで含めて比べる（gone2 は外さない）")
        Assert.AreEqual(1, queue.Count)
    End Sub

    ''' <summary>フォルダとその配下のパスが一緒に知らされたら（スキャン中の移動）、配下はフォルダの写しに含めて、重ねて写さない。</summary>
    <TestMethod>
    Public Sub GathersFolderDescendantsOnce()
        Dim index As NameIndex = NewIndex()
        Dim facts As List(Of FullTextChangeFacts) = FullTextChangePlanner.Gather(index, {"D:\docs\sub\b.md", "D:\docs\sub", "D:\docs\SUB\b.md", "D:\docs\a.md"}, Target())
        Assert.AreEqual(2, facts.Count, "sub と a.md だけ（sub の配下の b.md は sub の写しに入る）")
        Assert.AreEqual(1, facts.Single(Function(fact) fact.Files IsNot Nothing).Files.Count)
    End Sub

    ''' <summary>名前索引の変更の記録は、変えたパスを知らせる（正規化したパス。空・Nothing は知らせない）。</summary>
    <TestMethod>
    Public Sub JournalReportsTouchedPaths()
        Dim journal As New ChangeJournal()
        Dim touched As New List(Of String)()
        AddHandler journal.Touched, Sub(path) touched.Add(path)
        journal.Touch("\\?\D:\docs\a.md")
        journal.Touch("D:\docs\sub\")
        journal.Touch("")
        journal.Touch(Nothing)
        CollectionAssert.AreEqual({"D:\docs\a.md", "D:\docs\sub"}, touched.ToArray())
    End Sub

    ''' <summary>取り込みの待ち行列: 同じパスは 1 つにまとめ（大文字小文字は区別しない）、新しい大きさにする。順番は最初に入れたとき。外せる。</summary>
    <TestMethod>
    Public Sub IngestQueueKeepsOneRequestPerPath()
        Dim queue As New FullTextIngestQueue()
        queue.Add(New FullTextIngestRequest("D:\a.md", 1, 1))
        queue.Add(New FullTextIngestRequest("D:\b.md", 2, 2))
        queue.Add(New FullTextIngestRequest("d:\A.md", 3, 3))
        Assert.AreEqual(2, queue.Count)
        Assert.IsTrue(queue.Remove("D:\B.MD"))
        Assert.IsFalse(queue.Remove("D:\b.md"))
        Dim taken As List(Of FullTextIngestRequest) = queue.Take(10)
        Assert.AreEqual(1, taken.Count)
        Assert.AreEqual(3L, taken(0).Size, "後から入れた大きさ")
        Assert.AreEqual(0, queue.Count)
    End Sub

    ''' <summary>
    ''' サービス（M3-02）: 名前索引の変更の知らせ（ChangeJournal.Touched）を集め、知らせが止んでから、消す・書き換えるを当てて、取り込む文書を待ち行列に入れる。
    ''' </summary>
    <TestMethod>
    Public Sub ServiceAppliesTouchedPaths()
        AddDocument("D:\docs\gone.md", 1, 1)
        Using store As New IndexStore(NewIndex())
            Using service As New FullTextService(_database, store, AddressOf Target, Nothing, quietPeriod:=TimeSpan.FromMilliseconds(50))
                Dim applied As New ManualResetEventSlim(False)
                Dim last As FullTextPlan = Nothing
                AddHandler service.Applied, Sub(sender, e)
                                                last = e.Plan
                                                applied.Set()
                                            End Sub
                store.Journal.Touch("D:\docs\a.md")
                store.Journal.Touch("D:\docs\gone.md")
                store.Journal.Touch("D:\docs\a.md")
                Assert.IsTrue(applied.Wait(TimeSpan.FromSeconds(10)), "当て終える")
                CollectionAssert.AreEqual({"D:\docs\a.md"}, IngestPaths(last))
                Assert.AreEqual(1, last.Deletions.Count)
                Assert.AreEqual(1, service.Ingests.Count)
                Assert.AreEqual(0, DocumentPaths().Length)
            End Using
            store.Journal.Touch("D:\docs\a.md")   ' 止めた後の知らせは受けない（例外にもしない）
        End Using
    End Sub

End Class
