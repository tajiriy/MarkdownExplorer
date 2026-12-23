Imports System.Collections.Concurrent
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootConnectionMonitorTests

    ''' <summary>テストの組み立て: 偽の木（接続確認）、偽の監視、ChangeBatcher、RootWatchers、RescanScheduler、RootConnectionMonitor。</summary>
    Private NotInheritable Class Fixture
        Implements IDisposable

        Public ReadOnly Tree As FakeDirectoryEnumerator = New FakeDirectoryEnumerator().AddFile("\\nas\share\a.md", 1).AddFile("\\nas\docs\b.md", 2).AddFile("C:\data\c.md", 3)
        Public ReadOnly Queue As New FileChangeQueue()
        Public ReadOnly Factory As New FakeFileWatcherFactory()
        Public ReadOnly Share As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
        Public ReadOnly Docs As IndexRoot = IndexRoot.Create("\\nas\docs", RootKind.Network)
        Public ReadOnly Data As IndexRoot = IndexRoot.Create("C:\data", RootKind.Folder)
        Public ReadOnly Batcher As ChangeBatcher
        Public ReadOnly Watchers As RootWatchers
        Public ReadOnly Scheduler As RescanScheduler
        Public ReadOnly Monitor As RootConnectionMonitor
        Public ReadOnly Changes As New ConcurrentQueue(Of String)()
        Public Now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)

        Public Sub New(Optional onReconnected As Action(Of IReadOnlyList(Of ReconnectedRoot)) = Nothing, Optional interval As TimeSpan? = Nothing)
            Share.Watch = True
            Share.Rescan = RescanPolicy.Interval
            Share.RescanIntervalHours = 24
            Docs.Watch = False
            Docs.Rescan = RescanPolicy.OnStartup
            Batcher = New ChangeBatcher(Queue, RootLayout.Create({Share, Docs, Data}), RuleSet.Compile(New ExclusionRule() {}),
                                        Function(path) EntryFlags.Directory,
                                        Sub(batch)
                                        End Sub)
            Dim checker As New RootConnectionChecker(Tree, TimeSpan.FromSeconds(5))
            Watchers = New RootWatchers(Factory, Queue, Batcher, checker)
            Scheduler = New RescanScheduler(Function() Now)
            Monitor = New RootConnectionMonitor(checker, Watchers, Scheduler,
                                                If(onReconnected, Sub(roots)
                                                                  End Sub), interval)
            AddHandler Monitor.StateChanged, Sub(sender, e) Changes.Enqueue(e.Root.Path & "=" & e.State.ToString())
        End Sub

        Public Sub Disconnect(root As IndexRoot)
            Tree.FailEntry(root.Path, New IOException("ネットワーク パスが見つかりません"))
        End Sub

        Public Sub Reconnect(root As IndexRoot)
            Tree.FailEntry(root.Path, Nothing)
        End Sub

        Public Function TakeChanges() As String()
            Dim result As New List(Of String)()
            Dim item As String = Nothing
            While Changes.TryDequeue(item)
                result.Add(item)
            End While
            Return result.ToArray()
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Monitor.Dispose()
            Watchers.Dispose()
            Batcher.Dispose()
        End Sub

    End Class

    ''' <summary>
    ''' 未接続・フォルダがないと知らせたルートだけを持つ（知らせていないルートはつながっている）。変更監視はやめる。状態が変わったときだけ知らせる。
    ''' </summary>
    <TestMethod>
    Public Sub TracksUnavailableRoots()
        Using fixture As New Fixture()
            fixture.Watchers.Start(fixture.Share, CancellationToken.None)
            Assert.AreEqual(RootConnectionState.Connected, fixture.Monitor.StateOf(fixture.Share))
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected, New IOException("切断"))
            fixture.Monitor.MarkUnavailable(IndexRoot.Create("\\NAS\SHARE", RootKind.Network), RootConnectionState.Disconnected)
            Assert.AreEqual(RootConnectionState.Disconnected, fixture.Monitor.StateOf(fixture.Share))
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Share), "未接続の間は監視しない")
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Missing)
            fixture.Monitor.MarkConnected(fixture.Share)
            fixture.Monitor.MarkConnected(fixture.Share)
            CollectionAssert.AreEqual({"\\nas\share=Disconnected", "\\nas\share=Missing", "\\nas\share=Connected"}, fixture.TakeChanges())
            fixture.Monitor.MarkUnavailable(fixture.Data, RootConnectionState.Disconnected)
            fixture.Monitor.Forget(fixture.Data)
            Assert.AreEqual(0, fixture.Monitor.UnavailableRoots().Count)
        End Using
    End Sub

    ''' <summary>
    ''' 確かめるのは未接続のルートだけ。つながったら、変更監視が ON のルートは監視を再開し、再スキャンの期限を添えて返す（接続に戻っただけでは
    ''' 再スキャンしない。02 §2.7、M1-56）。変更監視が OFF のルートは、監視せずに期限だけを返す。
    ''' </summary>
    <TestMethod>
    Public Sub ResumesReconnectedRoots()
        Using fixture As New Fixture()
            fixture.Scheduler.Restore(fixture.Share, fixture.Now.AddHours(-1))
            fixture.Scheduler.Restore(fixture.Docs, fixture.Now.AddHours(-1))
            fixture.Scheduler.MarkScanned(fixture.Docs)
            fixture.Disconnect(fixture.Share)
            fixture.Disconnect(fixture.Docs)
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            fixture.Monitor.MarkUnavailable(fixture.Docs, RootConnectionState.Disconnected)
            fixture.TakeChanges()

            Assert.AreEqual(0, fixture.Monitor.CheckNow(CancellationToken.None).Count, "まだつながらない")
            Assert.AreEqual(0, fixture.TakeChanges().Length, "状態が変わらなければ知らせない")

            fixture.Reconnect(fixture.Share)
            fixture.Reconnect(fixture.Docs)
            Dim reconnected As List(Of ReconnectedRoot) = fixture.Monitor.CheckNow(CancellationToken.None)
            Dim share As ReconnectedRoot = reconnected.Single(Function(item) item.Root Is fixture.Share)
            Assert.IsTrue(share.Watching)
            Assert.IsFalse(share.RescanDue, "N 時間ごと: 1 時間前にスキャンしたので、まだ")
            Assert.IsTrue(fixture.Watchers.IsWatching(fixture.Share))
            Dim docs As ReconnectedRoot = reconnected.Single(Function(item) item.Root Is fixture.Docs)
            Assert.IsFalse(docs.Watching, "変更監視が OFF")
            Assert.IsFalse(docs.RescanDue, "起動時: この起動でもうスキャンした")
            Assert.AreEqual(RootConnectionState.Connected, fixture.Monitor.StateOf(fixture.Share))
            CollectionAssert.AreEquivalent({"\\nas\share=Connected", "\\nas\docs=Connected"}, fixture.TakeChanges())
            Assert.AreEqual(0, fixture.Monitor.CheckNow(CancellationToken.None).Count, "つながったルートは確かめない")

            ' 期限が来ていれば、それを添える
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            fixture.Now = fixture.Now.AddDays(2)
            Assert.IsTrue(fixture.Monitor.CheckNow(CancellationToken.None).Single().RescanDue)
        End Using
    End Sub

    ''' <summary>
    ''' 確かめている間に、設定の差し替えでルートが外されたら、確かめた後に何もしない（監視を始めない、未接続と記録し直さない）。覚え直されたら、
    ''' 今のルートの設定で続ける（M2-00c）。
    ''' </summary>
    <TestMethod>
    Public Sub IgnoresRootsForgottenOrReboundDuringCheck()
        Using fixture As New Fixture()
            ' つながった: 確かめている間に外された
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            fixture.Tree.OnGetAttributes = Sub(path) If path.StartsWith("\\nas\share", StringComparison.OrdinalIgnoreCase) Then fixture.Monitor.Forget(fixture.Share)
            Assert.AreEqual(0, fixture.Monitor.CheckNow(CancellationToken.None).Count)
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Share), "外されたルートの監視を始めない")
            Assert.AreEqual(0, fixture.Monitor.UnavailableRoots().Count)

            ' つながらない: 確かめている間に外された
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            fixture.Disconnect(fixture.Share)
            Assert.AreEqual(0, fixture.Monitor.CheckNow(CancellationToken.None).Count)
            Assert.AreEqual(0, fixture.Monitor.UnavailableRoots().Count, "外されたルートを、未接続と記録し直さない")

            ' つながった: 確かめている間に、変更監視を OFF にした設定で覚え直された
            fixture.Reconnect(fixture.Share)
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            Dim rebound As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
            rebound.Watch = False
            fixture.Tree.OnGetAttributes = Sub(path) If path.StartsWith("\\nas\share", StringComparison.OrdinalIgnoreCase) Then fixture.Monitor.Rebind(rebound)
            Dim reconnected As ReconnectedRoot = fixture.Monitor.CheckNow(CancellationToken.None).Single()
            Assert.AreSame(rebound, reconnected.Root)
            Assert.IsFalse(reconnected.Watching)
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Share), "今の設定は変更監視が OFF")
            fixture.Tree.OnGetAttributes = Nothing
        End Using
    End Sub

    ''' <summary>監視を始めている間に、外された・覚え直されたら、始めた監視を止めて、つながったとしない（次の確認で今のルートで確かめ直す。M2-00c）。</summary>
    <TestMethod>
    Public Sub StopsWatchStartedWhileRootChanged()
        Using fixture As New Fixture()
            ' 外された（差し替えは、記録を外してから監視をやめる。ここでは記録を外すところまでを起こす）
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            fixture.Factory.OnWatch = Sub(path) fixture.Monitor.Forget(fixture.Share)
            Assert.AreEqual(0, fixture.Monitor.CheckNow(CancellationToken.None).Count)
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Share), "始めた監視を止める")
            Assert.AreEqual(0, fixture.Monitor.UnavailableRoots().Count)
            fixture.TakeChanges()

            ' 変更監視 ON のまま覚え直された: 始めた監視を止め、次の確認で今のルートで始める
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            Dim rebound As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
            rebound.Watch = True
            fixture.Factory.OnWatch = Sub(path) fixture.Monitor.Rebind(rebound)
            Assert.AreEqual(0, fixture.Monitor.CheckNow(CancellationToken.None).Count)
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Share))
            Assert.AreEqual(RootConnectionState.Disconnected, fixture.Monitor.StateOf(rebound), "つながったとしない")
            fixture.Factory.OnWatch = Nothing
            Dim reconnected As ReconnectedRoot = fixture.Monitor.CheckNow(CancellationToken.None).Single()
            Assert.AreSame(rebound, reconnected.Root)
            Assert.IsTrue(fixture.Watchers.IsWatching(rebound))
        End Using
    End Sub

    ''' <summary>フォルダがないと分かったら状態を変える。確かめた直後に監視だけ始められなければ、監視なしで接続に戻す。</summary>
    <TestMethod>
    Public Sub KeepsRootsThatCannotResume()
        Using fixture As New Fixture()
            Dim gone As IndexRoot = IndexRoot.Create("C:\gone", RootKind.Folder)
            fixture.Monitor.MarkUnavailable(gone, RootConnectionState.Disconnected)
            fixture.TakeChanges()
            Assert.AreEqual(0, fixture.Monitor.CheckNow(CancellationToken.None).Count)
            Assert.AreEqual(RootConnectionState.Missing, fixture.Monitor.StateOf(gone))
            CollectionAssert.AreEqual({"C:\gone=Missing"}, fixture.TakeChanges())

            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            fixture.Factory.FailFor("\\nas\share") = New FileNotFoundException("開けない")
            ' つながっていて、監視だけ作れない: 監視なしで接続に戻す（B-IX-04）
            Dim resumed As ReconnectedRoot = fixture.Monitor.CheckNow(CancellationToken.None).Single()
            Assert.IsFalse(resumed.Watching)
            Assert.AreEqual(RootConnectionState.Connected, fixture.Monitor.StateOf(fixture.Share))
        End Using
    End Sub

    ''' <summary>定期の確認は専用のスレッドで行い、接続に戻ったルートを知らせる。破棄したら止まる。</summary>
    <TestMethod>
    Public Sub ChecksPeriodically()
        Dim received As New BlockingCollection(Of IReadOnlyList(Of ReconnectedRoot))()
        Using fixture As New Fixture(Sub(roots) received.Add(roots), TimeSpan.FromMilliseconds(30))
            fixture.Disconnect(fixture.Share)
            fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
            fixture.Monitor.Start()
            ' 否定の確認（まだ起きていないこと）: つながっていない間は、定期の確認（30 ms ごと）が何回回っても知らせない
            Thread.Sleep(100)
            Assert.AreEqual(0, received.Count)
            fixture.Reconnect(fixture.Share)
            Dim roots As IReadOnlyList(Of ReconnectedRoot) = Nothing
            Assert.IsTrue(received.TryTake(roots, TimeSpan.FromSeconds(10)))
            Assert.AreSame(fixture.Share, roots.Single().Root)
            Assert.IsTrue(roots.Single().RescanDue, "一度もスキャンしていない")
            Assert.ThrowsExactly(Of InvalidOperationException)(Sub() fixture.Monitor.Start())
        End Using
    End Sub

    ''' <summary>
    ''' 確認の最中に破棄したら、確認を取り消して待たずに終わる。受け取った側の失敗や、状態の知らせを受けた側の失敗では止まらない。
    ''' 1 つのルートの確認の失敗は、ほかのルートに広げない。
    ''' </summary>
    <TestMethod>
    Public Sub SurvivesFailuresAndStopsPromptly()
        Dim calls As Integer = 0
        Using entered As New ManualResetEventSlim(False), release As New ManualResetEventSlim(False)
            Try
                Using fixture As New Fixture(
                    Sub(roots)
                        Interlocked.Increment(calls)
                        Throw New InvalidOperationException("再スキャンの手配の不具合")
                    End Sub, TimeSpan.FromMilliseconds(20))
                    AddHandler fixture.Monitor.StateChanged, Sub(sender, e) Throw New InvalidOperationException("画面の不具合")
                    ' Data は確かめる途中で失敗する（想定外の例外）。Share は戻る
                    fixture.Tree.FailEntry("C:\data", New InvalidOperationException("想定外"))
                    fixture.Monitor.MarkUnavailable(fixture.Data, RootConnectionState.Disconnected)
                    fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
                    Dim reconnected As List(Of ReconnectedRoot) = fixture.Monitor.CheckNow(CancellationToken.None)
                    Assert.AreSame(fixture.Share, reconnected.Single().Root)
                    Assert.AreEqual(RootConnectionState.Disconnected, fixture.Monitor.StateOf(fixture.Data), "失敗したルートは、次の確認で確かめ直す")

                    ' 定期の確認: 受け取った側が失敗しても続く
                    fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
                    fixture.Monitor.Start()
                    Assert.IsTrue(SpinWait.SpinUntil(Function() Volatile.Read(calls) >= 1, TimeSpan.FromSeconds(10)))
                    fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
                    Assert.IsTrue(SpinWait.SpinUntil(Function() Volatile.Read(calls) >= 2, TimeSpan.FromSeconds(10)))

                    ' 確認が止まっている最中に破棄しても、待たずに終わる
                    fixture.Tree.OnGetAttributes =
                        Sub(path)
                            entered.Set()
                            release.Wait(TimeSpan.FromSeconds(30))
                        End Sub
                    fixture.Monitor.MarkUnavailable(fixture.Share, RootConnectionState.Disconnected)
                    Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(10)))
                    ' 止まりは 30 秒続く。時間を測らず、15 秒以内に破棄が返ること（止まりや時間切れを待てば返らない）で確かめる（T-09）
                    Dim disposing As Task = Task.Run(Sub() fixture.Monitor.Dispose())
                    Assert.IsTrue(disposing.Wait(TimeSpan.FromSeconds(15)), "確認の時間切れ（5 秒）を待たない")
                    Assert.ThrowsExactly(Of ObjectDisposedException)(Sub() fixture.Monitor.Start())
                End Using
            Finally
                release.Set()
            End Try
        End Using
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Function() New RootConnectionMonitor(New RootConnectionChecker(New FakeDirectoryEnumerator()), New RootWatchers(New FakeFileWatcherFactory(), New FileChangeQueue(),
                New ChangeBatcher(New FileChangeQueue(), RootLayout.Create(New IndexRoot() {}), RuleSet.Compile(New ExclusionRule() {}), Function(path) Nothing, Sub(batch)
                                                                                                                                                                  End Sub),
                New RootConnectionChecker(New FakeDirectoryEnumerator())), New RescanScheduler(), Sub(roots)
                                                                                                  End Sub, TimeSpan.Zero))
    End Sub

End Class
