Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootWatchersTests

    ''' <summary>テストの組み立て: 偽の木（接続確認にも使う）、偽の監視、ChangeBatcher、RootWatchers。</summary>
    Private NotInheritable Class Fixture
        Implements IDisposable

        Public ReadOnly Tree As FakeDirectoryEnumerator = New FakeDirectoryEnumerator().AddFile("C:\data\a.md", 1).AddFile("\\nas\share\b.md", 2)
        Public ReadOnly Queue As New FileChangeQueue()
        Public ReadOnly Factory As New FakeFileWatcherFactory()
        Public ReadOnly Data As IndexRoot = IndexRoot.Create("C:\data", RootKind.Folder)
        Public ReadOnly Nas As IndexRoot = IndexRoot.Create("\\nas\share", RootKind.Network)
        Public ReadOnly Batcher As ChangeBatcher
        Public ReadOnly Watchers As RootWatchers

        Public Sub New()
            Batcher = New ChangeBatcher(Queue, RootLayout.Create({Data, Nas}), RuleSet.Compile(New ExclusionRule() {}),
                                        Function(path) EntryFlags.Directory,
                                        Sub(batch)
                                        End Sub)
            Watchers = New RootWatchers(Factory, Queue, Batcher, New RootConnectionChecker(Tree, TimeSpan.FromSeconds(5)))
        End Sub

        ''' <summary>今の監視（破棄していないもの）。</summary>
        Public Function Current(root As IndexRoot) As FakeFileWatcher
            Return Factory.Find(root.Path)
        End Function

        ''' <summary>今の監視のエラーを、ChangeBatcher を通して取り出す。</summary>
        Public Function Errors() As List(Of PendingChange)
            Return Batcher.ProcessPending().Where(Function(change) change.Action = ChangeAction.WatchError).ToList()
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Watchers.Dispose()
            Batcher.Dispose()
        End Sub

    End Class

    ''' <summary>取りこぼしによる再スキャンは、最後の取りこぼしから静けさを置くまで取り出さない。続けて起きたら、そのたびに待ち直す（B-IX-13）。</summary>
    <TestMethod>
    Public Sub HoldsRescanUntilQuietAfterLastOverflow()
        Dim now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)
        Using fixture As New Fixture()
            Using quiet As New RootWatchers(fixture.Factory, fixture.Queue, fixture.Batcher, New RootConnectionChecker(fixture.Tree, TimeSpan.FromSeconds(5)), Nothing, TimeSpan.FromSeconds(30), Function() now)
                Assert.AreEqual(WatchStartResult.Started, quiet.Start(fixture.Data, CancellationToken.None))
                quiet.RequestRescan(fixture.Data)
                Assert.AreEqual(0, quiet.TakeRescanRequests().Count, "起きた直後は取り出さない")
                now = now.AddSeconds(20)
                quiet.RequestRescan(fixture.Data)
                now = now.AddSeconds(20)
                Assert.AreEqual(0, quiet.TakeRescanRequests().Count, "最後の取りこぼしから 20 秒なので、まだ")
                now = now.AddSeconds(11)
                Assert.AreSame(fixture.Data, quiet.TakeRescanRequests().Single())
                Assert.AreEqual(0, quiet.TakeRescanRequests().Count)
            End Using
        End Using
    End Sub

    ''' <summary>監視を始めると ChangeBatcher に登録し、変更が流れる。2 回始めても監視は 1 つ。やめると登録を外して破棄する。</summary>
    <TestMethod>
    Public Sub StartsAndStopsWatching()
        Using fixture As New Fixture()
            Assert.AreEqual(WatchStartResult.Started, fixture.Watchers.Start(fixture.Data, CancellationToken.None))
            Assert.AreEqual(WatchStartResult.Started, fixture.Watchers.Start(IndexRoot.Create("C:\DATA", RootKind.Folder), CancellationToken.None), "同じパスなら同じルート")
            Assert.AreEqual(1, fixture.Factory.Watchers.Count)
            Assert.IsTrue(fixture.Watchers.IsWatching(fixture.Data))
            fixture.Current(fixture.Data).RaiseCreated("C:\data\new.md")
            Assert.AreEqual("Refresh C:\data\new.md", fixture.Batcher.ProcessPending().Single().ToString())

            Dim watcher As FakeFileWatcher = fixture.Current(fixture.Data)
            fixture.Watchers.Stop(fixture.Data)
            Assert.IsTrue(watcher.IsDisposed)
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Data))
            fixture.Watchers.Stop(fixture.Data)
        End Using
    End Sub

    ''' <summary>つながっていない・フォルダがない・監視を作れないなら、始めずに返す。</summary>
    <TestMethod>
    Public Sub ReportsRootsThatCannotBeWatched()
        Using fixture As New Fixture()
            fixture.Tree.FailEntry("\\nas\share", New IOException("ネットワーク パスが見つかりません"))
            Assert.AreEqual(WatchStartResult.Disconnected, fixture.Watchers.Start(fixture.Nas, CancellationToken.None))
            Assert.AreEqual(WatchStartResult.Missing, fixture.Watchers.Start(IndexRoot.Create("C:\gone", RootKind.Folder), CancellationToken.None))
            ' 監視だけ作れない（つながっている）: 未接続にせず、監視なしで続ける（B-IX-04）
            fixture.Factory.FailFor("C:\data") = New FileNotFoundException("開けない")
            Assert.AreEqual(WatchStartResult.StartedWithoutWatching, fixture.Watchers.Start(fixture.Data, CancellationToken.None))
            ' 監視を作れず、確かめ直したら切れていた: 未接続
            Dim attributeReads As Integer = 0
            fixture.Tree.OnGetAttributes = Sub(path) If String.Equals(path, "C:\data", StringComparison.OrdinalIgnoreCase) AndAlso Interlocked.Increment(attributeReads) >= 2 Then Throw New IOException("切断")
            Assert.AreEqual(WatchStartResult.Disconnected, fixture.Watchers.Start(fixture.Data, CancellationToken.None))
            fixture.Tree.OnGetAttributes = Nothing
            Assert.AreEqual(0, fixture.Factory.Watchers.Count)
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Data))
        End Using
    End Sub

    ''' <summary>取りこぼしが続いても、最初の予約から 5 分たてば、静けさにかかわらず再スキャンを取り出す（B-IX-13）。</summary>
    <TestMethod>
    Public Sub TakesRescanAfterMaxDelayEvenIfOverflowsContinue()
        Dim now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)
        Using fixture As New Fixture()
            Using quiet As New RootWatchers(fixture.Factory, fixture.Queue, fixture.Batcher, New RootConnectionChecker(fixture.Tree, TimeSpan.FromSeconds(5)), Nothing, TimeSpan.FromSeconds(30), Function() now)
                quiet.Start(fixture.Data, CancellationToken.None)
                Dim first As DateTime = now
                Dim taken As Integer = 0
                While now - first < TimeSpan.FromMinutes(6) AndAlso taken = 0
                    quiet.RequestRescan(fixture.Data)
                    taken = quiet.TakeRescanRequests().Count
                    If taken = 0 Then now = now.AddSeconds(20)
                End While
                Assert.AreEqual(1, taken, "取りこぼしが続いても、最初の予約から 5 分で取り出す")
                Assert.IsTrue(now - first >= RootWatchers.MaxQuietDelay)
                Assert.IsTrue(now - first < TimeSpan.FromMinutes(6))
                ' 取り出したら、時刻は消える（次の取りこぼしは、また静けさから）
                quiet.RequestRescan(fixture.Data)
                Assert.AreEqual(0, quiet.TakeRescanRequests().Count)
            End Using
        End Using
    End Sub

    ''' <summary>監視を作れなくなったルート（つながっている）は、予約も取り出され、作り直せたら監視ありに戻る（B-IX-04）。</summary>
    <TestMethod>
    Public Sub TakesRescanOfRootThatCannotBeWatchedAnymore()
        Using fixture As New Fixture()
            fixture.Watchers.Start(fixture.Data, CancellationToken.None)
            fixture.Current(fixture.Data).RaiseFailure(New IOException("止まった"))
            fixture.Factory.FailFor("C:\data") = New IOException("作れない")
            Dim outcome As WatchErrorOutcome = fixture.Watchers.HandleErrors(fixture.Errors(), CancellationToken.None)
            Assert.AreEqual(0, outcome.Stopped.Count, "つながっているので、未接続にしない")
            Assert.IsTrue(fixture.Watchers.WatchFailed(fixture.Data))
            Assert.AreSame(fixture.Data, fixture.Watchers.TakeRescanRequests().Single(), "監視なしのルートの予約も取り出す（B-IX-04）")
            ' 作り直せたら、監視ありに戻る
            fixture.Factory.FailFor.Remove("C:\data")
            Assert.AreEqual(WatchStartResult.Started, fixture.Watchers.Start(fixture.Data, CancellationToken.None, quietRetry:=True))
            Assert.IsFalse(fixture.Watchers.WatchFailed(fixture.Data))
        End Using
    End Sub

    ''' <summary>
    ''' 監視のエラー（バッファあふれ）で、そのルートの再スキャンを予約する。続けて届いても予約は 1 つ（技術検証 T7）。監視は続いているので作り直さない。
    ''' </summary>
    <TestMethod>
    Public Sub RequestsOneRescanPerRoot()
        Using fixture As New Fixture()
            fixture.Watchers.Start(fixture.Data, CancellationToken.None)
            Dim watcher As FakeFileWatcher = fixture.Current(fixture.Data)
            watcher.RaiseOverflow()
            fixture.Watchers.HandleErrors(fixture.Errors(), CancellationToken.None)
            watcher.RaiseOverflow()
            Dim outcome As WatchErrorOutcome = fixture.Watchers.HandleErrors(fixture.Errors(), CancellationToken.None)
            Assert.AreEqual(0, outcome.Restarted.Count)
            Assert.AreSame(watcher, fixture.Current(fixture.Data))
            Assert.AreSame(fixture.Data, fixture.Watchers.TakeRescanRequests().Single())
            Assert.AreEqual(0, fixture.Watchers.TakeRescanRequests().Count, "取り出したら消える")
        End Using
    End Sub

    ''' <summary>
    ''' 監視が止まった（切断など）なら、接続を確かめて作り直す。前の監視から遅れて届いたエラーは扱わない。
    ''' 作り直せなければ未接続として返し、再スキャンの予約は、監視を始め直すまで取り出さない（02 §2.7）。
    ''' </summary>
    <TestMethod>
    Public Sub RestartsStoppedWatchers()
        Using fixture As New Fixture()
            fixture.Watchers.Start(fixture.Data, CancellationToken.None)
            fixture.Watchers.Start(fixture.Nas, CancellationToken.None)
            Dim first As FakeFileWatcher = fixture.Current(fixture.Data)
            first.RaiseFailure(New IOException("止まった"))
            Dim errors As List(Of PendingChange) = fixture.Errors()
            Dim outcome As WatchErrorOutcome = fixture.Watchers.HandleErrors(errors, CancellationToken.None)
            Assert.AreSame(fixture.Data, outcome.Restarted.Single())
            Assert.IsTrue(first.IsDisposed)
            Dim second As FakeFileWatcher = fixture.Current(fixture.Data)
            Assert.IsNotNull(second)
            Assert.AreNotSame(first, second)
            ' 前の監視のエラーをもう一度渡しても、扱わない
            Assert.AreEqual(0, fixture.Watchers.HandleErrors(errors, CancellationToken.None).Restarted.Count)
            Assert.AreSame(second, fixture.Current(fixture.Data))
            ' 作り直した監視の変更は流れる
            second.RaiseCreated("C:\data\after.md")
            Assert.AreEqual("Refresh C:\data\after.md", fixture.Batcher.ProcessPending().Single().ToString())

            ' 切れた共有: 作り直せない。予約は残るが、監視を始め直すまで取り出さない
            fixture.Tree.FailEntry("\\nas\share", New IOException("切断"))
            fixture.Current(fixture.Nas).RaiseFailure(New IOException("切断"))
            Dim lost As WatchErrorOutcome = fixture.Watchers.HandleErrors(fixture.Errors(), CancellationToken.None)
            Assert.AreSame(fixture.Nas, lost.Stopped.Single())
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Nas))
            CollectionAssert.AreEqual(New IndexRoot() {fixture.Data}, fixture.Watchers.TakeRescanRequests())
            ' つながったら監視を始め直す（M1-56）。止まる前に予約した再スキャンが取り出せるようになる
            fixture.Tree.FailEntry("\\nas\share", Nothing)
            Assert.AreEqual(WatchStartResult.Started, fixture.Watchers.Start(fixture.Nas, CancellationToken.None))
            Assert.AreSame(fixture.Nas, fixture.Watchers.TakeRescanRequests().Single())
        End Using
    End Sub

    ''' <summary>
    ''' 作ってから登録するまでに止まった監視（そのエラーは ChangeBatcher が捨てる）は、残さずに未接続として返し、再スキャンを予約する。
    ''' </summary>
    <TestMethod>
    Public Sub HandlesWatchersThatStopBeforeRegistration()
        Using fixture As New Fixture()
            fixture.Factory.StopOnCreate = True
            Assert.AreEqual(WatchStartResult.Disconnected, fixture.Watchers.Start(fixture.Data, CancellationToken.None))
            Assert.IsFalse(fixture.Watchers.IsWatching(fixture.Data))
            Assert.IsTrue(fixture.Factory.Watchers.Single().IsDisposed)
            Assert.AreEqual(0, fixture.Errors().Count, "登録していない止まった監視のエラーは、ChangeBatcher が捨てる")
            Assert.AreEqual(0, fixture.Watchers.TakeRescanRequests().Count, "監視していない間は取り出さない")
            fixture.Factory.StopOnCreate = False
            Assert.AreEqual(WatchStartResult.Started, fixture.Watchers.Start(fixture.Data, CancellationToken.None))
            Assert.AreSame(fixture.Data, fixture.Watchers.TakeRescanRequests().Single())
        End Using
    End Sub

    ''' <summary>
    ''' 予約は新しいルート（設定を変えた後のもの）に置き換える。設定から外したルートの予約は捨てる。監視をやめても予約は残る。
    ''' エラー以外の変更や、監視していないルートのエラーは扱わない。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsRescanRequestsCurrent()
        Using fixture As New Fixture()
            fixture.Watchers.Start(fixture.Data, CancellationToken.None)
            fixture.Watchers.Start(fixture.Nas, CancellationToken.None)
            fixture.Watchers.RequestRescan(fixture.Data)
            fixture.Watchers.RequestRescan(fixture.Nas)
            Dim changed As IndexRoot = IndexRoot.Create("C:\data", RootKind.Folder)
            changed.IncludeHidden = True
            fixture.Watchers.RequestRescan(changed)
            fixture.Watchers.Stop(fixture.Data)
            Assert.AreSame(fixture.Nas, fixture.Watchers.TakeRescanRequests().Single(), "監視をやめたルートの予約は残る")
            fixture.Watchers.RequestRescan(fixture.Nas)
            fixture.Watchers.PruneRescans({IndexRoot.Create("C:\DATA", RootKind.Folder)})
            fixture.Watchers.Start(fixture.Data, CancellationToken.None)
            Dim taken As IndexRoot = fixture.Watchers.TakeRescanRequests().Single()
            Assert.AreEqual("C:\DATA", taken.Path, "今の設定のルートに置き換わる")
            Assert.AreEqual(0, fixture.Watchers.TakeRescanRequests().Count, "外したルートの予約は捨てた")

            Dim watcher As FakeFileWatcher = fixture.Current(fixture.Data)
            Dim rules As RuleSet = RuleSet.Compile(New ExclusionRule() {})
            Dim notAnError As New PendingChange(fixture.Data, watcher, ChangeAction.Refresh, "C:\data\a.md", Nothing, Nothing, Nothing, rules)
            Dim unwatched As New PendingChange(IndexRoot.Create("D:\other", RootKind.Folder), watcher, ChangeAction.WatchError, "D:\other", Nothing, Nothing, New IOException(), rules)
            fixture.Watchers.HandleErrors({notAnError, unwatched}, CancellationToken.None)
            Assert.AreEqual(0, fixture.Watchers.TakeRescanRequests().Count)
        End Using
    End Sub

    ''' <summary>まとまりの処理か反映が失敗したときのエラー（監視は続いている）でも、再スキャンを予約する。破棄すると監視をすべてやめる。</summary>
    <TestMethod>
    Public Sub HandlesLostBatchesAndDisposes()
        Using fixture As New Fixture()
            fixture.Watchers.Start(fixture.Data, CancellationToken.None)
            Dim watcher As FakeFileWatcher = fixture.Current(fixture.Data)
            Dim lost As New PendingChange(fixture.Data, watcher, ChangeAction.WatchError, "C:\data", Nothing, Nothing, New InvalidOperationException("反映の不具合"), RuleSet.Compile(New ExclusionRule() {}))
            Assert.AreEqual(0, fixture.Watchers.HandleErrors({lost}, CancellationToken.None).Restarted.Count)
            Assert.AreSame(fixture.Data, fixture.Watchers.TakeRescanRequests().Single())
            fixture.Watchers.Dispose()
            Assert.IsTrue(watcher.IsDisposed)
            Assert.ThrowsExactly(Of ObjectDisposedException)(Function() fixture.Watchers.Start(fixture.Data, CancellationToken.None))
        End Using
    End Sub

End Class
