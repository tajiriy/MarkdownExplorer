Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FullTextIngesterTests

    ''' <summary>項目の情報を実際のファイルから読む（クラウドのみの印だけ差し替えられる）。</summary>
    Private NotInheritable Class EntryReader
        Implements IFileEntryReader

        Public ReadOnly CloudOnly As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Denied As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>このパスの読み込みは、<see cref="Release"/> が True になるまで返らない（止まった場所のまね）。</summary>
        Public BlockPath As String
        Public ReadOnly Release As New ManualResetEventSlim(False)

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            If Denied.Contains(path) Then Throw New UnauthorizedAccessException("拒否: " & path)
            If BlockPath IsNot Nothing AndAlso String.Equals(path, BlockPath, StringComparison.OrdinalIgnoreCase) Then Release.Wait(TimeSpan.FromSeconds(30))
            If Directory.Exists(path) Then Return New FileEntry(IO.Path.GetFileName(path), FileAttributes.Directory, 0, DateTime.MinValue)
            Dim info As New FileInfo(path)
            If Not info.Exists Then Throw New FileNotFoundException("ない", path)
            Dim attributes As FileAttributes = info.Attributes
            If CloudOnly.Contains(path) Then attributes = attributes Or CType(&H400000, FileAttributes)
            Return New FileEntry(info.Name, attributes, info.Length, info.LastWriteTimeUtc)
        End Function

    End Class

    Private _folder As String
    Private _database As FullTextDatabase
    Private ReadOnly _entries As New EntryReader()

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(IO.Path.Combine(_folder, "docs"))
        _database = New FullTextDatabase(IO.Path.Combine(_folder, "fulltext.db"))
        _database.OpenOrRecreate()
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    Private Function DocsPath(name As String) As String
        Return IO.Path.Combine(_folder, "docs", name)
    End Function

    Private Function Write(name As String, text As String, Optional encoding As Text.Encoding = Nothing) As String
        Dim path As String = DocsPath(name)
        File.WriteAllText(path, text, If(encoding, New Text.UTF8Encoding(False)))
        Return path
    End Function

    Private Function Count(sql As String) As Long
        Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
            command.CommandText = sql
            Return CLng(command.ExecuteScalar())
        End Using
    End Function

    Private Function Matches(term As String) As Long
        Return Count("SELECT count(*) FROM md_fts WHERE md_fts MATCH '""" & term.Replace("'", "''").Replace("""", """""") & """';")
    End Function

    ''' <summary>最初の見出し（ATX）。front matter とフェンスの中は見ない。閉じの # は外す。4 つ以上の字下げは見出しでない。</summary>
    <TestMethod>
    Public Sub FindsFirstHeading()
        Assert.AreEqual("仕様書", FullTextIngester.FirstHeading("本文" & vbLf & "# 仕様書" & vbLf & "## 次"))
        Assert.AreEqual("題", FullTextIngester.FirstHeading("---" & vbLf & "# yaml の中" & vbLf & "---" & vbLf & "## 題 ##" & vbLf))
        Assert.AreEqual("後", FullTextIngester.FirstHeading("```" & vbLf & "# コードの中" & vbLf & "```" & vbLf & "   # 後"))
        Assert.AreEqual("C# 入門", FullTextIngester.FirstHeading("# C# 入門"))
        Assert.IsNull(FullTextIngester.FirstHeading("    # 字下げしたコード" & vbLf & "#ハッシュタグ" & vbLf & "####### 7 つ"))
        Assert.IsNull(FullTextIngester.FirstHeading(""))
    End Sub

    ''' <summary>
    ''' 読んで中身にする（M3-03）: 文字コードを判定し（Shift_JIS も）、本文と title（ファイルの名前と最初の見出し）に NFKC 正規化だけをかける。文字のファイルで
    ''' ない・2MB を超える・クラウドのみは対象外、ないものは Missing。
    ''' </summary>
    <TestMethod>
    Public Sub PreparesContent()
        Dim utf8 As FullTextPrepared = FullTextIngester.Prepare(Write("a.md", "# ＡＢＣ の仕様" & vbLf & "全角の１２３と ｶﾅ。"), _entries)
        Assert.AreEqual(FullTextIngestOutcome.Ingested, utf8.Outcome)
        Assert.AreEqual("a.md ABC の仕様", utf8.Content.Title)
        StringAssert.Contains(utf8.Content.Body, "全角の123と カナ。")
        Assert.AreEqual(New FileInfo(DocsPath("a.md")).Length, utf8.Content.Size)
        Assert.AreEqual(New FileInfo(DocsPath("a.md")).LastWriteTimeUtc.ToFileTimeUtc(), utf8.Content.LastWriteTime)

        Dim sjis As FullTextPrepared = FullTextIngester.Prepare(Write("s.md", "# 日本語の見出し" & vbLf & "シフトJISの本文", Text.Encoding.GetEncoding(932)), _entries)
        Assert.AreEqual(FullTextIngestOutcome.Ingested, sjis.Outcome)
        StringAssert.Contains(sjis.Content.Body, "シフトJISの本文")

        Dim binary As String = DocsPath("b.md")
        File.WriteAllBytes(binary, New Byte() {&H23, 0, 1, 2})
        Assert.AreEqual(FullTextIngestOutcome.NotTarget, FullTextIngester.Prepare(binary, _entries).Outcome, "文字のファイルでない")
        Dim big As String = DocsPath("big.md")
        File.WriteAllText(big, New String("x"c, CInt(FullTextTarget.MaxBytes) + 1))
        Assert.AreEqual(FullTextIngestOutcome.NotTarget, FullTextIngester.Prepare(big, _entries).Outcome, "2MB を超える")
        Dim cloud As String = Write("cloud.md", "# クラウド")
        _entries.CloudOnly.Add(cloud)
        Assert.AreEqual(FullTextIngestOutcome.NotTarget, FullTextIngester.Prepare(cloud, _entries).Outcome, "クラウドのみは読まない")
        Assert.AreEqual(FullTextIngestOutcome.Missing, FullTextIngester.Prepare(DocsPath("none.md"), _entries).Outcome)
        ' 親のフォルダごとない（ドライブ・共有が外れているときと同じ）ときは「ない」にせず、例外にする（全文索引の文書を消さない）
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() FullTextIngester.Prepare(DocsPath("gone\x.md"), _entries))
        Dim exact As String = DocsPath("exact.md")
        File.WriteAllText(exact, New String("y"c, CInt(FullTextTarget.MaxBytes)))
        Assert.AreEqual(FullTextIngestOutcome.Ingested, FullTextIngester.Prepare(exact, _entries).Outcome, "2MB ちょうどは取り込む")
    End Sub

    ''' <summary>書く（M3-03）: 足す・置き換える（番号はそのまま、全文索引の行は入れ直す）・消すを、1 つのトランザクションで。trigram で探せる。</summary>
    <TestMethod>
    Public Sub WritesAndReplacesDocuments()
        Dim first As FullTextContent = FullTextIngester.Prepare(Write("a.md", "# 最初" & vbLf & "古い本文の言葉"), _entries).Content
        Dim other As FullTextContent = FullTextIngester.Prepare(Write("b.md", "# 別" & vbLf & "消える本文"), _entries).Content
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {first, other}, Nothing, 1)
        End Using
        Assert.AreEqual(1L, Matches("古い本文"))
        Dim id As Long = Count("SELECT id FROM md_doc WHERE path_key = '" & FullTextDatabase.PathKey(DocsPath("a.md")).Replace("'", "''") & "';")

        Dim second As FullTextContent = FullTextIngester.Prepare(Write("a.md", "# 次" & vbLf & "新しい本文の言葉"), _entries).Content
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {second}, {DocsPath("B.MD")}, 2)
        End Using
        Assert.AreEqual(0L, Matches("古い本文"), "置き換えた")
        Assert.AreEqual(1L, Matches("新しい本文"))
        Assert.AreEqual(0L, Matches("消える本文"), "消した（大文字小文字は区別しない）")
        Assert.AreEqual(1L, Count("SELECT count(*) FROM md_doc;"))
        Assert.AreEqual(id, Count("SELECT id FROM md_doc;"), "番号はそのまま")
        Assert.AreEqual(1L, Matches("a.md 次"), "title はファイルの名前と最初の見出し")
    End Sub

    ''' <summary>
    ''' サービス（M3-02・M3-03）: 名前索引の変更の知らせ → 当て方を決めて待ち行列へ → 同じ作業のスレッドで読んで書く。読んだ後は探せ、消すと消える。
    ''' </summary>
    <TestMethod>
    Public Sub ServiceReportsIngestProgress()
        Dim requests As New List(Of FullTextIngestRequest)()
        For n As Integer = 1 To FullTextIngester.BatchSize + 10
            Dim path As String = Write("p" & n.ToString("D3", Globalization.CultureInfo.InvariantCulture) & ".md", "# 文書" & vbLf & "本文 " & n.ToString(Globalization.CultureInfo.InvariantCulture))
            requests.Add(New FullTextIngestRequest(path, 1, 1))
        Next
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Using service As New FullTextService(_database, store, Function() New FullTextTarget({".md"}, {1US}), Nothing, _entries, New ReadGate(TimeSpan.FromSeconds(5)))
                Dim atIngested As New Collections.Concurrent.ConcurrentQueue(Of FullTextProgress)()
                Dim atChanged As New Collections.Concurrent.ConcurrentQueue(Of FullTextProgress)()
                Dim finished As New ManualResetEventSlim(False)
                AddHandler service.Ingested, Sub(sender, e) atIngested.Enqueue(service.GetProgress())
                AddHandler service.ProgressChanged, Sub(sender, e)
                                                        Dim progress As FullTextProgress = service.GetProgress()
                                                        atChanged.Enqueue(progress)
                                                        If Not progress.IsBusy AndAlso atIngested.Count >= 2 Then finished.Set()
                                                    End Sub
                service.Ingests.AddRange(requests)
                Assert.IsTrue(finished.Wait(TimeSpan.FromSeconds(20)), "取り込み終える")
                Dim total As Integer = requests.Count
                CollectionAssert.AreEqual({String.Format("0/{0}", total), String.Format("{0}/{1}", FullTextIngester.BatchSize, total)},
                                          atIngested.Select(Function(p) p.Done.ToString(Globalization.CultureInfo.InvariantCulture) & "/" & p.Total.ToString(Globalization.CultureInfo.InvariantCulture)).ToArray(),
                                          "処理している最中のまとまりも残りに数える（最後のまとまりを書き終えるまで、終わったことにしない）")
                Dim afterBatches As String() = atChanged.Select(Function(p) p.Done.ToString(Globalization.CultureInfo.InvariantCulture) & "/" & p.Total.ToString(Globalization.CultureInfo.InvariantCulture)).ToArray()
                CollectionAssert.Contains(afterBatches, String.Format("{0}/{1}", FullTextIngester.BatchSize, total), "1 まとまり目の後")
                Assert.AreEqual("0/0", afterBatches.Last(), "待ち行列が空になったら (0, 0) に戻る")
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' 本文索引の作り直し（M3-11）: ファイルを消して作り直し、名前索引と突き合わせて取り込み直す。名前索引にない文書は戻らない。検索で読む接続を使っていて
    ''' 消せないときは、表を空にして同じく取り込み直す。
    ''' </summary>
    <TestMethod>
    Public Sub ServiceRebuildsDatabase()
        Dim root As String = IO.Path.Combine(_folder, "docs")
        Dim a As String = Write("a.md", "# 文書 A" & vbLf & "作り直す本文です")
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim rootEntry As Integer = index.Add(-1, root, EntryFlags.Directory, 1US, 0, 0)
        Dim info As New FileInfo(a)
        index.Add(rootEntry, info.Name, EntryFlags.None, 1US, info.Length, info.LastWriteTimeUtc.ToFileTimeUtc())
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, {New FullTextContent(IO.Path.Combine(root, "gone.md"), 1, 1, "UTF-8", "gone.md", "消えた文書の本文")}, Nothing, 0)
        End Using
        Using store As New IndexStore(index)
            Using service As New FullTextService(_database, store, Function() New FullTextTarget({".md"}, {1US}), Nothing, _entries, New ReadGate(TimeSpan.FromSeconds(5)))
                Dim rebuilt As New Collections.Concurrent.ConcurrentQueue(Of Boolean)()
                Dim done As New ManualResetEventSlim(False)
                AddHandler service.Rebuilt, Sub(sender, e) rebuilt.Enqueue(e.Recreated)
                AddHandler service.Ingested, Sub(sender, e) If e.Remaining = 0 AndAlso rebuilt.Count > 0 Then done.Set()
                service.RequestRebuild()
                Assert.IsTrue(done.Wait(TimeSpan.FromSeconds(20)), "作り直して取り込み終える")
                CollectionAssert.AreEqual({True}, rebuilt.ToArray(), "ファイルを作り直した")
                Assert.AreEqual(1L, Matches("作り直す本文"))
                Assert.AreEqual(0L, Matches("消えた文書"), "名前索引にない文書は戻らない")

                ' 検索で読む接続を使っている間は、表を空にして作り直す
                done.Reset()
                Using reader As SqliteConnection = _database.OpenReadConnection(), command As SqliteCommand = reader.CreateCommand()
                    command.CommandText = "SELECT count(*) FROM md_doc;"
                    command.ExecuteScalar()
                    service.RequestRebuild()
                    Assert.IsTrue(done.Wait(TimeSpan.FromSeconds(20)), "表を空にして取り込み終える")
                End Using
                CollectionAssert.AreEqual({True, False}, rebuilt.ToArray(), "消せないので表を空にした")
                Assert.AreEqual(1L, Matches("作り直す本文"))
            End Using
        End Using
        _database.ReleaseReadConnections()
    End Sub

    <TestMethod>
    Public Sub ServiceIngestsTouchedDocuments()
        Dim root As String = IO.Path.Combine(_folder, "docs")
        Dim a As String = Write("a.md", "# 文書 A" & vbLf & "取り込む本文です")
        Dim txt As String = Write("note.txt", "テキストは取り込まない本文")
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim rootEntry As Integer = index.Add(-1, root, EntryFlags.Directory, 1US, 0, 0)
        For Each path As String In {a, txt}
            Dim info As New FileInfo(path)
            index.Add(rootEntry, info.Name, EntryFlags.None, 1US, info.Length, info.LastWriteTimeUtc.ToFileTimeUtc())
        Next
        Using store As New IndexStore(index)
            Using service As New FullTextService(_database, store, Function() New FullTextTarget({".md"}, {1US}), Nothing, _entries, New ReadGate(TimeSpan.FromSeconds(5)),
                                                 quietPeriod:=TimeSpan.FromMilliseconds(50))
                Dim ingested As New ManualResetEventSlim(False)
                AddHandler service.Ingested, Sub(sender, e) If e.Remaining = 0 Then ingested.Set()
                store.Journal.Touch(root)
                Assert.IsTrue(ingested.Wait(TimeSpan.FromSeconds(10)), "取り込み終える")
                Assert.AreEqual(1L, Matches("取り込む本文"))
                Assert.AreEqual(0L, Matches("テキストは取り込まない"))

                ' 読めない文書（アクセス拒否）があっても、まとまりのほかの文書は取り込む
                Dim b As String = Write("b.md", "# 文書 B" & vbLf & "拒否される本文")
                Dim c As String = Write("c.md", "# 文書 C" & vbLf & "読める本文です")
                _entries.Denied.Add(b)
                Dim failedOne As New ManualResetEventSlim(False)
                Dim failedCount As Integer = 0
                AddHandler service.Ingested, Sub(sender, e)
                                                 If e.Failed > 0 Then
                                                     failedCount = e.Failed
                                                     failedOne.Set()
                                                 End If
                                             End Sub
                service.Ingests.AddRange({New FullTextIngestRequest(b, 1, 1), New FullTextIngestRequest(c, 1, 1)})
                Assert.IsTrue(failedOne.Wait(TimeSpan.FromSeconds(10)), "読めない文書を数える")
                Assert.AreEqual(1, failedCount)
                Assert.AreEqual(1L, Matches("読める本文"))
                Assert.AreEqual(0L, Matches("拒否される本文"))

                ' 消すと、全文索引からも消える
                Dim applied As New ManualResetEventSlim(False)
                AddHandler service.Applied, Sub(sender, e) If e.Plan.Deletions.Count > 0 Then applied.Set()
                store.Submit(Sub(target) target.Delete(target.FindPath(a))).Wait()
                store.Journal.Touch(a)
                Assert.IsTrue(applied.Wait(TimeSpan.FromSeconds(10)), "消す")
                Assert.AreEqual(0L, Matches("取り込む本文"))
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' 場所が応答しなくても（時間切れ・止まった）、待ち行列の文書を捨てない。その場所を少し休ませて、応答が戻ったら取り込む（B-FT-02。M4-304）。
    ''' </summary>
    <TestMethod>
    Public Sub ServiceKeepsDocumentsWhenPlaceDoesNotRespond()
        Dim a As String = Write("a.md", "# 文書 A" & vbLf & "止まった場所の本文です")
        Dim b As String = Write("b.md", "# 文書 B" & vbLf & "後ろの本文です")
        _entries.BlockPath = a
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Using service As New FullTextService(_database, store, Function() New FullTextTarget({".md"}, {1US}), Nothing, _entries, New ReadGate(TimeSpan.FromMilliseconds(150)),
                                                 placeRest:=TimeSpan.FromMilliseconds(100))
                service.Ingests.AddRange({New FullTextIngestRequest(a, 1, 1), New FullTextIngestRequest(b, 1, 1)})
                Thread.Sleep(600)
                Assert.IsTrue(service.GetProgress().IsBusy, "捨てずに待ち行列へ戻している")
                Assert.AreEqual(0L, Matches("後ろの本文"), "止まった場所の文書は、場所が戻るまで読めない")
                _entries.Release.Set()
                Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(15)
                While service.GetProgress().IsBusy AndAlso DateTime.UtcNow < deadline
                    Thread.Sleep(50)
                End While
                Assert.IsFalse(service.GetProgress().IsBusy, "応答が戻ったら取り込み終える")
                Assert.AreEqual(1L, Matches("止まった場所の本文"))
                Assert.AreEqual(1L, Matches("後ろの本文"))
            End Using
        End Using
    End Sub

    ''' <summary>NFKC で大きく膨らむ文書は、読むバイト数が 2MB 以下でも、正規化した後の文字数の上限で取り込まない（S-31）。</summary>
    <TestMethod>
    Public Sub RejectsDocumentsThatGrowTooLargeAfterNormalization()
        ' U+FDFA は NFKC で 18 文字になる（25 万文字 → 450 万文字）
        Dim bomb As String = Write("bomb.md", New String(ChrW(&HFDFA), 250000))
        Assert.AreEqual(FullTextIngestOutcome.NotTarget, FullTextIngester.Prepare(bomb, _entries).Outcome)
        Dim small As String = Write("small.md", New String(ChrW(&HFDFA), 1000))
        Assert.AreEqual(FullTextIngestOutcome.Ingested, FullTextIngester.Prepare(small, _entries).Outcome)
    End Sub

    ''' <summary>休みの期限が切れた印は、休み明けの時刻に混ぜない（過去の時刻にすると、休みを待たずに待ち行列を回し続ける。M4-304）。</summary>
    <TestMethod>
    Public Sub ResumeTimeIgnoresExpiredRestMarks()
        Dim now As New DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc)
        Dim resting As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase) From {
            {"D:\", now.AddMinutes(-5)}, {"E:\", now.AddSeconds(20)}, {"\\nas\share", now.AddSeconds(5)}, {"F:\", now}}
        Assert.AreEqual(now.AddSeconds(5), FullTextService.PruneAndNextResume(resting, now).Value)
        CollectionAssert.AreEquivalent({"E:\", "\\nas\share"}, resting.Keys.ToArray(), "切れた印は消す")
        resting.Clear()
        resting("D:\") = now.AddSeconds(-1)
        Assert.IsFalse(FullTextService.PruneAndNextResume(resting, now).HasValue, "残りがなければ休み明けの時刻はない")
        Assert.AreEqual(0, resting.Count)
    End Sub

    ''' <summary>止めた後に再開すると、書き込みの失敗の回数が戻り、表を直せば取り込める（B-FT-03。M4-304）。</summary>
    <TestMethod>
    Public Sub ServiceResetsFailureCountWhenResumed()
        Dim root As String = IO.Path.Combine(_folder, "docs")
        Dim a As String = Write("a.md", "# 文書 A" & vbLf & "再開する本文です")
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim rootEntry As Integer = index.Add(-1, root, EntryFlags.Directory, 1US, 0, 0)
        Dim info As New FileInfo(a)
        index.Add(rootEntry, info.Name, EntryFlags.None, 1US, info.Length, info.LastWriteTimeUtc.ToFileTimeUtc())
        Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "DROP TABLE md_fts;"
            command.ExecuteNonQuery()
        End Using
        Using store As New IndexStore(index)
            Using service As New FullTextService(_database, store, Function() New FullTextTarget({".md"}, {1US}), Nothing, _entries, New ReadGate(TimeSpan.FromSeconds(5)),
                                                 reconcileDelay:=TimeSpan.FromMilliseconds(20), writeBackoff:=TimeSpan.FromMilliseconds(5))
                service.Ingests.Add(New FullTextIngestRequest(a, info.Length, info.LastWriteTimeUtc.ToFileTimeUtc()))
                Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(15)
                While Not service.GetProgress().Stopped AndAlso DateTime.UtcNow < deadline
                    Thread.Sleep(20)
                End While
                Assert.IsTrue(service.GetProgress().Stopped)
                Assert.AreEqual(FullTextService.MaxWriteFailures, service.WriteFailureCount)
                ' 表を直して再開する（突き合わせの依頼が再開の合図）
                _database.ResetTables()
                service.RequestReconcile()
                deadline = DateTime.UtcNow.AddSeconds(15)
                While service.GetProgress().IsBusy AndAlso DateTime.UtcNow < deadline
                    Thread.Sleep(20)
                End While
                Assert.IsFalse(service.GetProgress().IsBusy, "再開して取り込み終える")
                Assert.IsFalse(service.GetProgress().Stopped)
                Assert.AreEqual(0, service.WriteFailureCount, "再開で失敗の回数が戻る")
                Assert.AreEqual(1L, Matches("再開する本文"))
            End Using
        End Using
    End Sub

    ''' <summary>書き込みに失敗しても、待ち行列へ戻す。続けて失敗したら止めて知らせる（B-FT-03。M4-304）。</summary>
    <TestMethod>
    Public Sub ServiceStopsAfterRepeatedWriteFailures()
        Dim path As String = Write("a.md", "# 文書 A" & vbLf & "書けない本文です")
        ' 全文索引の表を消して、書き込みを失敗させる
        Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "DROP TABLE md_fts;"
            command.ExecuteNonQuery()
        End Using
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Using service As New FullTextService(_database, store, Function() New FullTextTarget({".md"}, {1US}), Nothing, _entries, New ReadGate(TimeSpan.FromSeconds(5)),
                                                 writeBackoff:=TimeSpan.FromMilliseconds(5))
                service.Ingests.Add(New FullTextIngestRequest(path, 1, 1))
                Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(15)
                While Not service.GetProgress().Stopped AndAlso DateTime.UtcNow < deadline
                    Thread.Sleep(20)
                End While
                Dim progress As FullTextProgress = service.GetProgress()
                Assert.IsTrue(progress.Stopped, "続けて失敗したら止めて知らせる")
                Assert.IsTrue(progress.IsBusy, "文書は待ち行列に残っている")
                Assert.AreEqual(1, service.Ingests.Count)
            End Using
        End Using
    End Sub

End Class
