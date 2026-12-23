Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>場所の状態の確かめ（02 §2.7、M2-00a）。</summary>
<TestClass>
Public Class LocationProbeTests

    ''' <summary>パスごとに、項目か例外を返す読み取り。止める場所は、ゲートが開くまで待たせる。</summary>
    Private NotInheritable Class ScriptedReader
        Implements IFileEntryReader, IFileAttributesReader

        Public ReadOnly Entries As New Dictionary(Of String, FileEntry)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Failures As New Dictionary(Of String, Exception)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Blocked As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Gate As New ManualResetEventSlim(False)
        Private _reads As Integer

        Public ReadOnly Property Reads As Integer
            Get
                Return Volatile.Read(_reads)
            End Get
        End Property

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            Interlocked.Increment(_reads)
            If Blocked.Contains(path) Then Gate.Wait(TimeSpan.FromSeconds(20))
            Dim failure As Exception = Nothing
            If Failures.TryGetValue(path, failure) Then Throw failure
            Dim entry As FileEntry = Nothing
            If Entries.TryGetValue(path, entry) Then Return entry
            Throw New FileNotFoundException("ない", path)
        End Function

        Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
            Return GetEntry(path).Attributes
        End Function

    End Class

    Private Shared Function NewReader() As ScriptedReader
        Dim reader As New ScriptedReader()
        reader.Entries("C:\") = New FileEntry("C:\", FileAttributes.Directory, 0, DateTime.MinValue)
        reader.Entries("C:\work\a.md") = New FileEntry("a.md", FileAttributes.Archive, 12, New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc))
        Return reader
    End Function

    ''' <summary>ある（読めた項目を返す）・見つからない（ドライブはある）・つながらない（ドライブがない）・アクセス拒否（ある。項目はなし）。</summary>
    <TestMethod>
    Public Sub ClassifiesLocations()
        Dim reader As ScriptedReader = NewReader()
        reader.Failures("C:\secret") = New UnauthorizedAccessException()
        Dim probe As New LocationProbe(reader, reader, Nothing)
        Dim results As Dictionary(Of String, LocationProbeResult) = probe.Check({"C:\work\a.md", "C:\gone.md", "Z:\x.md", "C:\secret"}, TimeSpan.FromSeconds(10))
        Assert.AreEqual(LocationStatus.Available, results("c:\WORK\a.md").Status)
        Assert.AreEqual(12L, results("C:\work\a.md").Entry.Size)
        Assert.AreEqual(LocationStatus.Missing, results("C:\gone.md").Status)
        Assert.IsNull(results("C:\gone.md").Entry)
        Assert.AreEqual(LocationStatus.Unavailable, results("Z:\x.md").Status)
        Assert.IsFalse(results("Z:\x.md").TimedOut)
        Assert.AreEqual(LocationStatus.Available, results("C:\secret").Status)
        Assert.IsNull(results("C:\secret").Entry)
    End Sub

    ''' <summary>未接続のルートの中は、読まずに「未接続」にする。</summary>
    <TestMethod>
    Public Sub DoesNotReadInsideUnavailableRoots()
        Dim reader As ScriptedReader = NewReader()
        Dim probe As New LocationProbe(reader, reader, Function(path) path.StartsWith("\\nas\", StringComparison.OrdinalIgnoreCase))
        Dim result As LocationProbeResult = probe.CheckAsync("\\nas\share\a.md", TimeSpan.FromSeconds(10)).Result
        Assert.AreEqual(LocationStatus.Unavailable, result.Status)
        Assert.AreEqual(0, reader.Reads)
        ' 開く前に、つながったかを確かめるときは読みに行く
        reader.Entries("\\nas\share\a.md") = New FileEntry("a.md", FileAttributes.Archive, 1, DateTime.MinValue)
        Assert.AreEqual(LocationStatus.Available, probe.CheckAsync("\\nas\share\a.md", TimeSpan.FromSeconds(10), readInsideUnavailableRoot:=True).Result.Status)
        Assert.AreEqual(1, reader.Reads)
    End Sub

    ''' <summary>
    ''' 止まった場所: 時間切れは「未接続」（時間切れの印）。確かめている途中に同じパスを確かめると、同じ確かめを待つ（読みに行くのは 1 回）。
    ''' 確かめが終わったら、次はまた確かめる。
    ''' </summary>
    <TestMethod>
    Public Sub SharesPendingChecksAndTimesOut()
        Dim reader As ScriptedReader = NewReader()
        reader.Blocked.Add("C:\work\a.md")
        Try
            Dim probe As New LocationProbe(reader, reader, Nothing)
            Dim first As Task(Of LocationProbeResult) = probe.Start("C:\work\a.md")
            Dim second As Task(Of LocationProbeResult) = probe.Start("c:\work\A.md")
            Assert.AreSame(first, second, "同じパスの確かめは 1 つを共有する")
            Dim timedOut As LocationProbeResult = probe.Check({"C:\work\a.md"}, TimeSpan.FromMilliseconds(100))("C:\work\a.md")
            Assert.AreEqual(LocationStatus.Unavailable, timedOut.Status)
            Assert.IsTrue(timedOut.TimedOut)
            Assert.AreEqual(LocationStatus.Unavailable, probe.CheckAsync("C:\work\a.md", TimeSpan.FromMilliseconds(100)).Result.Status)
            Assert.IsTrue(SpinWait.SpinUntil(Function() reader.Reads = 1, TimeSpan.FromSeconds(5)))
            ' 否定の確認（まだ起きていないこと）
            Thread.Sleep(100)
            Assert.AreEqual(1, reader.Reads, "止まっている間は、重ねて読みに行かない")
            reader.Gate.Set()
            Assert.AreEqual(LocationStatus.Available, first.Result.Status)
            Assert.IsTrue(SpinWait.SpinUntil(Function() Not ReferenceEquals(probe.Start("C:\work\a.md"), first), TimeSpan.FromSeconds(5)), "終わった確かめは、次に使わない")
        Finally
            ' 失敗しても、止めたスレッドを残さない
            reader.Gate.Set()
        End Try
    End Sub

    ''' <summary>
    ''' 終わった確かめが一覧に残っていても（取り除く処理がまだ動いていない）、その古い結果を返さずに確かめ直す（M2-00a の不具合の修正。決定的に
    ''' 再現する）。
    ''' </summary>
    <TestMethod>
    Public Sub IgnoresCompletedChecksLeftPending()
        Dim reader As ScriptedReader = NewReader()
        reader.Entries("C:\new.md") = New FileEntry("new.md", FileAttributes.Archive, 1, DateTime.MinValue)
        Dim probe As New LocationProbe(reader, reader, Nothing)
        probe.LeaveCompletedForTest("C:\new.md", New LocationProbeResult(LocationStatus.Missing, Nothing))
        Assert.AreEqual(LocationStatus.Available, probe.CheckAsync("C:\new.md", TimeSpan.FromSeconds(10)).Result.Status)
        Assert.AreEqual(1, reader.Reads)
    End Sub

    ''' <summary>確かめている途中のパスを、多くのスレッドから同時に確かめても、読みに行くのは 1 回（重ねて確かめない）。</summary>
    <TestMethod>
    Public Sub StartsOneCheckForConcurrentCallers()
        Dim reader As ScriptedReader = NewReader()
        reader.Blocked.Add("C:\work\a.md")
        Try
            Dim probe As New LocationProbe(reader, reader, Nothing)
            Using ready As New CountdownEvent(16), go As New ManualResetEventSlim(False)
                ' Task.Run は中の Task をほどくので、ほどかない StartNew で、それぞれ専用のスレッドから同時に呼ぶ
                Dim callers As Task(Of Task(Of LocationProbeResult))() = Enumerable.Range(0, 16).Select(
                    Function(i) Task.Factory.StartNew(Function()
                                                          ready.Signal()
                                                          go.Wait()
                                                          Return probe.Start("C:\work\a.md")
                                                      End Function, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray()
                ready.Wait(TimeSpan.FromSeconds(10))
                go.Set()
                Task.WaitAll(callers)
                Assert.AreEqual(1, callers.Select(Function(c) c.Result).Distinct().Count(), "同じ確かめを共有する")
            End Using
            Assert.IsTrue(SpinWait.SpinUntil(Function() reader.Reads = 1, TimeSpan.FromSeconds(5)))
            ' 否定の確認（まだ起きていないこと）
            Thread.Sleep(100)
            Assert.AreEqual(1, reader.Reads, "読みに行くのは 1 回")
        Finally
            reader.Gate.Set()
        End Try
    End Sub

    ''' <summary>すぐに終わる確かめも、終わった後は使い回さない（次の確かめで読み直す。ファイルを作った・つながり直した後に、古い結果を返さない）。</summary>
    <TestMethod>
    Public Sub RereadsAfterFastChecks()
        Dim reader As ScriptedReader = NewReader()
        Dim probe As New LocationProbe(reader, reader, Nothing)
        For i As Integer = 1 To 50
            Assert.AreEqual(LocationStatus.Missing, probe.Start("C:\new.md").Result.Status)
        Next
        reader.Entries("C:\new.md") = New FileEntry("new.md", FileAttributes.Archive, 1, DateTime.MinValue)
        Assert.AreEqual(LocationStatus.Available, probe.CheckAsync("C:\new.md", TimeSpan.FromSeconds(10)).Result.Status, "作った後は、あると分かる")
    End Sub

End Class
