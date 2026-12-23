Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>場所の確かめの場所ごとの絞り・関所の取り消し・小さな修正（B-FS-01・05・06。M4-313）。</summary>
<TestClass>
Public Class PlaceGatingTests

    ''' <summary>同時に動いている読みの数と最大値を数える読み取り。止める場所は、ゲートが開くまで待たせてから、つながらない失敗にする。</summary>
    Private NotInheritable Class CountingReader
        Implements IFileEntryReader, IFileAttributesReader

        Public ReadOnly Gate As New ManualResetEventSlim(False)
        Public Blocking As Boolean
        Public DelayMilliseconds As Integer
        Private _reads As Integer
        Private _active As Integer
        Private _max As Integer

        Public ReadOnly Property Reads As Integer
            Get
                Return Volatile.Read(_reads)
            End Get
        End Property

        Public ReadOnly Property MaxActive As Integer
            Get
                Return Volatile.Read(_max)
            End Get
        End Property

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            Interlocked.Increment(_reads)
            Dim active As Integer = Interlocked.Increment(_active)
            Dim seen As Integer
            Do
                seen = Volatile.Read(_max)
            Loop While active > seen AndAlso Interlocked.CompareExchange(_max, active, seen) <> seen
            Try
                If Blocking Then
                    Gate.Wait(TimeSpan.FromSeconds(20))
                    Throw New DirectoryNotFoundException("つながらない")
                End If
                If DelayMilliseconds > 0 Then Thread.Sleep(DelayMilliseconds)
                Return New FileEntry(path, FileAttributes.Archive, 1, DateTime.MinValue)
            Finally
                Interlocked.Decrement(_active)
            End Try
        End Function

        Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
            Return GetEntry(path).Attributes
        End Function

    End Class

    ''' <summary>止まった共有に項目が何十あっても、読みに行くのは 1 本だけ。つながらないと分かったら、残りは読まずにまとめて未接続。</summary>
    <TestMethod>
    Public Sub StalledPlaceIsProbedByOneThenAllUnavailable()
        Dim reader As New CountingReader() With {.Blocking = True}
        Try
            Dim probe As New LocationProbe(reader, reader, Nothing)
            Dim checks As List(Of Task(Of LocationProbeResult)) = Enumerable.Range(0, 30).Select(Function(i) probe.Start("\\nas\share\f" & i.ToString() & ".md")).ToList()
            Assert.IsTrue(SpinWait.SpinUntil(Function() reader.Reads >= 1, TimeSpan.FromSeconds(5)))
            ' 否定の確認（まだ起きていないこと）: 止まっている間に、ほかの確かめが読みに行かない
            Thread.Sleep(200)
            Assert.AreEqual(1, reader.Reads, "止まっている間、読みに行くのは 1 本")
            Assert.AreEqual(1, reader.MaxActive)
            reader.Gate.Set()
            Task.WaitAll(checks.Cast(Of Task)().ToArray(), TimeSpan.FromSeconds(10))
            Assert.IsTrue(checks.All(Function(c) c.Result.Status = LocationStatus.Unavailable))
            Assert.IsTrue(reader.Reads <= 2, "先頭だけ（と、その共有の確認）。実際: " & reader.Reads.ToString())
        Finally
            reader.Gate.Set()
        End Try
    End Sub

    ''' <summary>届く場所は、先頭の後に残りを確かめる（同時に PlaceParallelism 本まで）。別の場所は絞りに影響されない。</summary>
    <TestMethod>
    Public Sub ReachablePlaceRunsRestWithLimitedParallelism()
        Dim reader As New CountingReader() With {.DelayMilliseconds = 40}
        Dim probe As New LocationProbe(reader, reader, Nothing)
        Dim checks As List(Of Task(Of LocationProbeResult)) = Enumerable.Range(0, 16).Select(Function(i) probe.Start("D:\work\f" & i.ToString() & ".md")).ToList()
        Task.WaitAll(checks.Cast(Of Task)().ToArray(), TimeSpan.FromSeconds(20))
        Assert.IsTrue(checks.All(Function(c) c.Result.Status = LocationStatus.Available))
        Assert.AreEqual(16, reader.Reads)
        Assert.IsTrue(reader.MaxActive <= LocationProbe.PlaceParallelism, "同時は " & LocationProbe.PlaceParallelism.ToString() & " 本まで。実際: " & reader.MaxActive.ToString())
    End Sub

    ''' <summary>取り消した読み込みは、元の期限が来るまで止まった扱いにしない（次の読み込みを Busy にしない）。</summary>
    <TestMethod>
    Public Sub CancelDoesNotMarkPlaceStalledBeforeDeadline()
        Dim gate As New ReadGate(TimeSpan.FromSeconds(3))
        Using cancel As New CancellationTokenSource(), started As New ManualResetEventSlim(False)
            Dim first As Task = Task.Run(Async Function()
                                             Try
                                                 Await gate.RunAsync("D:\a", Function()
                                                                                 started.Set()
                                                                                 Thread.Sleep(600)
                                                                                 Return 1
                                                                             End Function, cancel.Token)
                                             Catch ex As OperationCanceledException
                                             End Try
                                         End Function)
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(10)), "読み込みが始まってから取り消す（固定の待ちにしない。T-09）")
            cancel.Cancel()
            first.Wait(TimeSpan.FromSeconds(5))
            Dim second As GateResult(Of Integer) = gate.RunAsync("D:\b", Function() 2).Result
            Assert.AreEqual(GateOutcome.Completed, second.Outcome, "元の期限内に読み込みが終わるので、止まった扱いにしない")
        End Using
    End Sub

    <TestMethod>
    Public Sub ReachabilityCacheDropsOldEntries()
        Dim now As DateTime = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        Dim cache As New ReachabilityCache(Function() now)
        For i As Integer = 0 To 1100
            cache.Record("C:\f" & i.ToString())
        Next
        now = now.AddMinutes(5)
        For i As Integer = 0 To 200
            cache.Record("C:\fresh" & i.ToString())
        Next
        Assert.IsTrue(cache.Count <= 201, "上限を超えたら、古い記録を捨てる。実際: " & cache.Count.ToString())
        Assert.IsTrue(cache.IsFresh("C:\fresh200"))
    End Sub

    <TestMethod>
    Public Sub ShortForDisplayDoesNotSplitSurrogatePairs()
        Dim emoji As String = ChrW(&HD83D) & ChrW(&HDE00)
        Dim name As String = String.Concat(Enumerable.Repeat(emoji, 20))
        For maxLength As Integer = 10 To 30
            Dim text As String = FolderPath.ShortForDisplay("C:\" & name, maxLength)
            For i As Integer = 0 To text.Length - 1
                If Char.IsLowSurrogate(text(i)) Then Assert.IsTrue(i > 0 AndAlso Char.IsHighSurrogate(text(i - 1)), "長さ " & maxLength.ToString())
                If Char.IsHighSurrogate(text(i)) Then Assert.IsTrue(i < text.Length - 1 AndAlso Char.IsLowSurrogate(text(i + 1)), "長さ " & maxLength.ToString())
            Next
        Next
    End Sub

    ''' <summary>共有違反（32）など、その項目だけの失敗は、同じ場所のほかの項目をまとめて未接続にしない。切断（53）は、まとめて未接続にする。</summary>
    <TestMethod>
    Public Sub ItemOnlyFailureDoesNotMakeWholePlaceUnavailable()
        Dim sharing As New FailingReader(32)
        Dim probe As New LocationProbe(sharing, sharing, Nothing)
        Dim first As Task(Of LocationProbeResult) = probe.Start("D:\a\first.md")
        Dim others As List(Of Task(Of LocationProbeResult)) = Enumerable.Range(0, 5).Select(Function(i) probe.Start("D:\a\f" & i.ToString() & ".md")).ToList()
        Task.WaitAll(others.Cast(Of Task)().Concat({first}).ToArray(), TimeSpan.FromSeconds(10))
        Assert.IsFalse(first.Result.PlaceUnreachable)
        Assert.IsTrue(sharing.Reads >= 6, "残りも確かめに行く。実際: " & sharing.Reads.ToString())

        Dim network As New FailingReader(53)
        Dim probe2 As New LocationProbe(network, network, Nothing)
        Dim first2 As Task(Of LocationProbeResult) = probe2.Start("\\nas\share\first.md")
        Dim others2 As List(Of Task(Of LocationProbeResult)) = Enumerable.Range(0, 5).Select(Function(i) probe2.Start("\\nas\share\f" & i.ToString() & ".md")).ToList()
        Task.WaitAll(others2.Cast(Of Task)().Concat({first2}).ToArray(), TimeSpan.FromSeconds(10))
        Assert.IsTrue(first2.Result.PlaceUnreachable)
        Assert.IsTrue(others2.All(Function(t) t.Result.Status = LocationStatus.Unavailable))
        Assert.IsTrue(network.Reads <= 2, "残りは読まない。実際: " & network.Reads.ToString())
    End Sub

    ''' <summary>名前の形の誤り（123・161）を、見つからないと同じ型で投げる読み取りでは、ルートに届けばリンク切れ（未接続にしない）。</summary>
    <TestMethod>
    Public Sub InvalidNameIsMissingNotUnavailable()
        Dim reader As New InvalidNameReader()
        Assert.AreEqual(LocationStatus.Missing, LocationChecker.Check(reader, "C:\badname"))
        Assert.IsFalse(LocationChecker.IsPlaceUnreachable(New IOException("x", New System.ComponentModel.Win32Exception(32))))
        Assert.IsTrue(LocationChecker.IsPlaceUnreachable(New IOException("x", New System.ComponentModel.Win32Exception(1231))))
    End Sub

    ''' <summary>30 秒以内に上限を超えて記録しても、古い順に 1 割ずつ捨てて、上限を保つ。</summary>
    <TestMethod>
    Public Sub ReachabilityCacheKeepsLimitEvenWhenAllRecordsAreFresh()
        Dim now As DateTime = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        Dim cache As New ReachabilityCache(Function() now)
        For i As Integer = 0 To 1999
            now = now.AddMilliseconds(1)
            cache.Record("C:\g" & i.ToString())
        Next
        Assert.IsTrue(cache.Count <= 1000, "実際: " & cache.Count.ToString())
        Assert.IsTrue(cache.IsFresh("C:\g1999"))
        Assert.IsFalse(cache.IsFresh("C:\g0"))
    End Sub

    Private NotInheritable Class FailingReader
        Implements IFileEntryReader, IFileAttributesReader

        Private ReadOnly _code As Integer
        Private _reads As Integer

        Public Sub New(code As Integer)
            _code = code
        End Sub

        Public ReadOnly Property Reads As Integer
            Get
                Return Volatile.Read(_reads)
            End Get
        End Property

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            Interlocked.Increment(_reads)
            Thread.Sleep(30)
            Throw New IOException("失敗", New System.ComponentModel.Win32Exception(_code))
        End Function

        Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
            Return GetEntry(path).Attributes
        End Function

    End Class

    ''' <summary>名前の形の誤りは FileNotFoundException、ドライブの直下は読める。</summary>
    Private NotInheritable Class InvalidNameReader
        Implements IFileAttributesReader

        Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
            If path.Contains("bad") Then Throw New FileNotFoundException("名前の形が正しくない")
            Return FileAttributes.Directory
        End Function

    End Class

End Class
