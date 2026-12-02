Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ScanCoordinatorTests

    Private Shared ReadOnly Timeout As TimeSpan = TimeSpan.FromSeconds(20)

    Private Shared Function CreateTree() As FakeDirectoryEnumerator
        Dim tree As New FakeDirectoryEnumerator()
        For Each root As String In {"C:\a", "C:\b", "C:\c", "D:\d", "\\nas\share"}
            tree.AddFile(root & "\x\y.md", 1).AddFile(root & "\z.md", 2)
        Next
        Return tree
    End Function

    Private Shared Function Job(path As String, rootId As UShort, Optional kind As RootKind = RootKind.Folder) As ScanJob
        Return New ScanJob(IndexRoot.Create(path, kind), path, rootId, rescan:=False)
    End Function

    ''' <summary>すべてのルートをスキャンし、結果は仕事と同じ順。スキャンは優先度を下げたスレッドで行う（04 §4.3、M1-47）。</summary>
    <TestMethod>
    Public Sub ScansAllRootsInOrderAtLowPriority()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim priorities As New Concurrent.ConcurrentBag(Of ThreadPriority)()
        tree.OnEnumerate = Sub(path) priorities.Add(Thread.CurrentThread.Priority)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store)
            Dim jobs As ScanJob() = {Job("C:\a", 0US), Job("D:\d", 1US), Job("\\nas\share", 2US, RootKind.Network), Job("C:\b", 3US)}
            Dim results As IReadOnlyList(Of ScanJobResult) = coordinator.Run(jobs, CancellationToken.None)
            CollectionAssert.AreEqual(jobs, results.Select(Function(result) result.Job).ToArray())
            Assert.IsTrue(results.All(Function(result) result.Failure Is Nothing AndAlso Not result.Cancelled AndAlso result.Result.EntryCount = 4))
            Assert.AreEqual(16, store.Read(Function(index) index.Count))
            Assert.IsTrue(priorities.All(Function(priority) priority = ThreadPriority.BelowNormal))
        End Using
    End Sub

    ''' <summary>同じボリュームのルートは並列度の上限を守り、別のボリュームのルートは同時に進む。</summary>
    <TestMethod>
    Public Sub LimitsParallelismPerVolume()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim active As New Dictionary(Of String, Integer)()
        Dim peak As New Dictionary(Of String, Integer)()
        Dim gate As New Object()
        ' C: の 3 つと D: が同時に走れるか。D: と C: のどれかが、互いを待つ（同時に進まなければ時間切れになる）
        Using bothVolumes As New Barrier(2)
            Dim met As Boolean = False
            tree.OnEnumerate =
                Sub(path)
                    Dim volume As String = ScanCoordinator.DefaultVolumeOf(path)
                    SyncLock gate
                        active(volume) = If(active.ContainsKey(volume), active(volume), 0) + 1
                        peak(volume) = Math.Max(If(peak.ContainsKey(volume), peak(volume), 0), active(volume))
                    End SyncLock
                    If path = "D:\d" OrElse path = "C:\a" Then
                        If bothVolumes.SignalAndWait(Timeout) Then met = True
                    Else
                        Thread.Sleep(20)
                    End If
                    SyncLock gate
                        active(volume) -= 1
                    End SyncLock
                End Sub
            Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
                Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store, parallelismOf:=Function(volume) 1)
                coordinator.Run({Job("C:\a", 0US), Job("C:\b", 1US), Job("C:\c", 2US), Job("D:\d", 3US)}, CancellationToken.None)
            End Using
            Assert.IsTrue(met, "別のボリュームは同時に進む")
        End Using
        Assert.AreEqual(1, peak("C:"), "同じボリュームは並列度 1 を守る")
    End Sub

    ''' <summary>
    ''' 並列度を渡さなければ、ローカルのボリュームは 2 まで同時に進み（C:\a と C:\b が互いを待てる）、ネットワークのルートを含むボリュームは 1。
    ''' </summary>
    <TestMethod>
    Public Sub DefaultParallelismDependsOnKind()
        Dim tree As FakeDirectoryEnumerator = CreateTree().AddFile("\\nas\other\w.md", 1)
        Dim active As New Dictionary(Of String, Integer)()
        Dim peak As New Dictionary(Of String, Integer)()
        Dim gate As New Object()
        Using localPair As New Barrier(2)
            Dim met As Boolean = False
            tree.OnEnumerate =
                Sub(path)
                    Dim volume As String = ScanCoordinator.DefaultVolumeOf(path)
                    SyncLock gate
                        active(volume) = If(active.ContainsKey(volume), active(volume), 0) + 1
                        peak(volume) = Math.Max(If(peak.ContainsKey(volume), peak(volume), 0), active(volume))
                    End SyncLock
                    If path = "C:\a" OrElse path = "C:\b" Then
                        If localPair.SignalAndWait(Timeout) Then met = True
                    Else
                        Thread.Sleep(20)
                    End If
                    SyncLock gate
                        active(volume) -= 1
                    End SyncLock
                End Sub
            Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
                Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store)
                Dim results As IReadOnlyList(Of ScanJobResult) = coordinator.Run(
                    {Job("C:\a", 0US), Job("C:\b", 1US), Job("C:\c", 2US), Job("\\nas\share", 3US, RootKind.Network), Job("\\nas\other", 4US, RootKind.Network)}, CancellationToken.None)
                Assert.IsTrue(results.All(Function(result) result.Result IsNot Nothing))
            End Using
            Assert.IsTrue(met, "ローカルは 2 つまで同時に進む")
        End Using
        Assert.IsTrue(peak("C:") <= ScanCoordinator.DefaultLocalParallelism)
        Assert.AreEqual(1, peak("\\NAS"), "ネットワークは 1 つずつ")
    End Sub

    ''' <summary>D: の並列度を調べられない（2 つ目のボリュームで失敗する）。</summary>
    Private Shared Function FailOnSecondVolume(volume As String) As Integer
        If volume = "D:" Then Throw New InvalidOperationException("調べられない")
        Return 1
    End Function

    ''' <summary>並列度を決める関数が失敗したら、スレッドを 1 つも始めずに例外を投げる。</summary>
    <TestMethod>
    Public Sub FailingParallelismStartsNothing()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim enumerated As Integer = 0
        tree.OnEnumerate = Sub(path) Interlocked.Increment(enumerated)
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store, parallelismOf:=AddressOf FailOnSecondVolume)
            Assert.ThrowsExactly(Of InvalidOperationException)(Sub() coordinator.Run({Job("C:\a", 0US), Job("D:\d", 1US)}, CancellationToken.None))
            Assert.AreEqual(0, enumerated)
            Assert.AreEqual(0, store.Read(Function(index) index.Count))
        End Using
    End Sub

    ''' <summary>1 つのルートの失敗はほかに広げない。取り消したら、始めていない仕事は取り消し扱い。</summary>
    <TestMethod>
    Public Sub IsolatesFailuresAndHonorsCancellation()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store)
            Dim bad As New ScanJob(IndexRoot.Create("C:\b", RootKind.Folder), "c:\b\", 1US, rescan:=False)
            Dim results As IReadOnlyList(Of ScanJobResult) = coordinator.Run({Job("C:\a", 0US), bad, Job("D:\d", 2US)}, CancellationToken.None)
            Assert.IsNotNull(results(0).Result)
            Assert.IsInstanceOfType(Of ArgumentException)(results(1).Failure)
            Assert.IsNotNull(results(2).Result)

            Using cancel As New CancellationTokenSource()
                cancel.Cancel()
                Dim cancelled As IReadOnlyList(Of ScanJobResult) = coordinator.Run({Job("C:\c", 5US), Job("\\nas\share", 6US, RootKind.Network)}, cancel.Token)
                Assert.IsTrue(cancelled.All(Function(result) result.Cancelled AndAlso result.Result Is Nothing))
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' 進捗はルートごとに、列挙が進むたびに（間隔 0 なら毎回）知らせ、数は増える一方で、最後に「終わった」を 1 回知らせる。見込みの件数があれば割合を出し、
    ''' 終わるまでは 99 で止め、成功して終わったら 100（M1-48）。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsProgressPerRoot()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim events As New Concurrent.ConcurrentQueue(Of ScanProgressEventArgs)()
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store) With {.ProgressInterval = TimeSpan.Zero}
            AddHandler coordinator.Progress, Sub(sender, e) events.Enqueue(e)
            AddHandler coordinator.Progress, Sub(sender, e) Throw New InvalidOperationException("受け手の失敗はスキャンを止めない")
            Dim withExpectation As New ScanJob(IndexRoot.Create("C:\a", RootKind.Folder), "C:\a", 0US, rescan:=False, expectedEntries:=2)
            Dim results As IReadOnlyList(Of ScanJobResult) = coordinator.Run({withExpectation, Job("D:\d", 1US)}, CancellationToken.None)
            Assert.IsTrue(results.All(Function(result) result.Result IsNot Nothing))

            For Each rootEvents As IGrouping(Of ScanJob, ScanProgressEventArgs) In events.GroupBy(Function(e) e.Job)
                Dim list As List(Of ScanProgressEventArgs) = rootEvents.ToList()
                Assert.AreEqual(1, list.Where(Function(e) e.IsCompleted).Count(), "終わったことは 1 回")
                Assert.IsTrue(list.Last().IsCompleted)
                Assert.IsTrue(list.Last().Succeeded)
                Assert.AreEqual(100.0, list.Last().Percent)
                Assert.AreEqual(2, list.Last().FoldersListed, "ルートと x")
                Assert.AreEqual(3, list.Last().EntriesListed, "x・y.md・z.md")
                For i As Integer = 1 To list.Count - 1
                    Assert.IsTrue(list(i).EntriesListed >= list(i - 1).EntriesListed)
                Next
                Dim running As List(Of ScanProgressEventArgs) = list.Where(Function(e) Not e.IsCompleted).ToList()
                Assert.AreEqual(2, running.Count, "フォルダを列挙するたびに知らせる")
                If rootEvents.Key Is withExpectation Then
                    Assert.IsTrue(running.All(Function(e) e.Percent.HasValue AndAlso e.Percent.Value <= 99.0), "見込みより多くても、終わるまでは 99 まで")
                    Assert.AreEqual(99.0, running.Last().Percent, "見込み 2 に対して 3 件で、99 に止まる")
                Else
                    Assert.IsTrue(running.All(Function(e) Not e.Percent.HasValue), "見込みがなければ割合は出さない")
                End If
            Next
        End Using
    End Sub

    ''' <summary>
    ''' 再スキャンでも進捗を知らせる。取り消しで終わったら、失敗とは分けて知らせる（始める前の取り消しも、途中の取り消しも）。見込みの件数が負なら 0。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsRescanProgressAndCancellation()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim events As New Concurrent.ConcurrentQueue(Of ScanProgressEventArgs)()
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim scanner As New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {}))
            Dim coordinator As New ScanCoordinator(scanner, store) With {.ProgressInterval = TimeSpan.Zero}
            AddHandler coordinator.Progress, Sub(sender, e) events.Enqueue(e)
            coordinator.Run({Job("C:\a", 0US)}, CancellationToken.None)
            Dim rescan As New ScanJob(IndexRoot.Create("C:\a", RootKind.Folder), "C:\a", 0US, rescan:=True, expectedEntries:=-5)
            Assert.AreEqual(0, rescan.ExpectedEntries)
            Dim drained As ScanProgressEventArgs = Nothing
            While events.TryDequeue(drained)
            End While
            coordinator.Run({rescan}, CancellationToken.None)
            Assert.AreEqual(3, events.Where(Function(e) Not e.IsCompleted).Count() + 1, "再スキャンでもフォルダごとに知らせる（ルートと x の 2 回と、終わり）")
            Assert.IsTrue(events.Last().Succeeded)
            Assert.AreEqual(3, events.Last().EntriesListed)

            ' 途中の取り消し
            While events.TryDequeue(drained)
            End While
            Using cancel As New CancellationTokenSource()
                tree.OnEnumerate =
                    Sub(path)
                        If path = "D:\d\x" Then cancel.Cancel()
                    End Sub
                Dim results As IReadOnlyList(Of ScanJobResult) = coordinator.Run({Job("D:\d", 1US)}, cancel.Token)
                Assert.IsTrue(results(0).Cancelled)
                Assert.IsTrue(events.Last().IsCompleted)
                Assert.IsTrue(events.Last().Cancelled)
                Assert.IsFalse(events.Last().Succeeded)
                ' 始める前の取り消し
                While events.TryDequeue(drained)
                End While
                coordinator.Run({Job("\\nas\share", 2US, RootKind.Network)}, cancel.Token)
                Assert.AreEqual(1, events.Count)
                Assert.IsTrue(events.Single().Cancelled)
            End Using
        End Using
    End Sub

    ''' <summary>間隔の間は間引く（最初の 1 回と、終わったときだけになる）。失敗・取り消しで終わっても「終わった」を知らせ、成功ではない。</summary>
    <TestMethod>
    Public Sub ThrottlesAndReportsFailures()
        Dim tree As FakeDirectoryEnumerator = CreateTree()
        Dim events As New Concurrent.ConcurrentQueue(Of ScanProgressEventArgs)()
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store) With {.ProgressInterval = TimeSpan.FromHours(1)}
            AddHandler coordinator.Progress, Sub(sender, e) events.Enqueue(e)
            Dim bad As New ScanJob(IndexRoot.Create("D:\d", RootKind.Folder), "d:\d\", 1US, rescan:=False)
            coordinator.Run({Job("C:\a", 0US), bad}, CancellationToken.None)
            Dim good As List(Of ScanProgressEventArgs) = events.Where(Function(e) e.Job.RootFolder = "C:\a").ToList()
            Assert.AreEqual(2, good.Count, "最初の 1 回と、終わったとき")
            Dim failed As List(Of ScanProgressEventArgs) = events.Where(Function(e) e.Job Is bad).ToList()
            Assert.AreEqual(1, failed.Count)
            Assert.IsTrue(failed(0).IsCompleted)
            Assert.IsFalse(failed(0).Succeeded)
            Assert.IsFalse(failed(0).Cancelled, "失敗は取り消しと分ける")
            Assert.IsFalse(failed(0).Percent.HasValue)
        End Using
    End Sub

    <TestMethod>
    Public Sub DefaultVolumeIsDriveOrServer()
        Assert.AreEqual("C:", ScanCoordinator.DefaultVolumeOf("c:\Users\me"))
        Assert.AreEqual("C:", ScanCoordinator.DefaultVolumeOf("C:\"))
        Assert.AreEqual("\\NAS", ScanCoordinator.DefaultVolumeOf("\\nas\share\x"))
        Assert.AreEqual("\\NAS", ScanCoordinator.DefaultVolumeOf("\\Nas\other"))
        Assert.AreEqual(String.Empty, ScanCoordinator.DefaultVolumeOf(Nothing))
    End Sub

End Class
