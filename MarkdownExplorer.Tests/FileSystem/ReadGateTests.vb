Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>場所ごとの読み込みの関所（04 §14、M2-07）。</summary>
<TestClass>
Public Class ReadGateTests

    Private Shared ReadOnly ShortTimeout As TimeSpan = TimeSpan.FromMilliseconds(300)

    ''' <summary>場所のキー: UNC は共有、ドライブはドライブの直下（大文字）。どちらでもなければ Nothing。</summary>
    <TestMethod>
    Public Sub FindsPlaces()
        Assert.AreEqual("\\nas\share", ReadGate.PlaceOf("\\nas\share\docs\a.png"))
        Assert.AreEqual("\\nas\share", ReadGate.PlaceOf("\\nas\share"))
        Assert.AreEqual("C:\", ReadGate.PlaceOf("c:\docs\a.png"))
        Assert.AreEqual("Z:\", ReadGate.PlaceOf("Z:\"))
        Assert.IsNull(ReadGate.PlaceOf("\\nas"))
        Assert.IsNull(ReadGate.PlaceOf("a.png"))
        Assert.IsNull(ReadGate.PlaceOf(Nothing))
    End Sub

    ''' <summary>読み込みは呼んだスレッドの外で動き、時間内に終われば結果を返す。例外はそのまま投げ、順番は返す。</summary>
    <TestMethod>
    Public Sub RunsWorkOffTheCallerAndReturnsResults()
        Dim gate As New ReadGate(TimeSpan.FromSeconds(5))
        Dim caller As Integer = Thread.CurrentThread.ManagedThreadId
        Dim result As GateResult(Of Integer) = gate.RunAsync("C:\a.png", Function() Thread.CurrentThread.ManagedThreadId).GetAwaiter().GetResult()
        Assert.AreEqual(GateOutcome.Completed, result.Outcome)
        Assert.AreNotEqual(caller, result.Value)
        Dim failing As Func(Of Integer) =
            Function()
                Throw New FileNotFoundException()
            End Function
        Assert.ThrowsExactly(Of FileNotFoundException)(Sub() gate.RunAsync("C:\a.png", failing).GetAwaiter().GetResult())
        Assert.AreEqual("ok", gate.RunAsync("C:\b.png", Function() "ok").GetAwaiter().GetResult().Value, "例外の後も順番が返っている")
    End Sub

    ''' <summary>同じ場所への読み込みは 1 本ずつ。別の場所は並べて読む。</summary>
    <TestMethod>
    Public Sub SerializesReadsPerPlace()
        Dim gate As New ReadGate(TimeSpan.FromSeconds(5))
        Dim running As Integer = 0
        Dim maximum As Integer = 0
        Dim work As Func(Of Integer) =
            Function()
                Dim now As Integer = Interlocked.Increment(running)
                SyncLock gate
                    maximum = Math.Max(maximum, now)
                End SyncLock
                Thread.Sleep(50)
                Interlocked.Decrement(running)
                Return now
            End Function
        Dim sameShare As Task(Of GateResult(Of Integer))() = Enumerable.Range(0, 4).Select(Function(i) gate.RunAsync("\\nas\share\" & i.ToString() & ".png", work)).ToArray()
        Task.WaitAll(sameShare)
        Assert.IsTrue(sameShare.All(Function(r) r.Result.Outcome = GateOutcome.Completed))
        Assert.AreEqual(1, maximum)
        ' 別の場所は並べて読む（2 つの場所が同時に読んでいる時間がある）
        Using bothStarted As New CountdownEvent(2)
            Dim waitForOther As Func(Of Boolean) =
                Function()
                    bothStarted.Signal()
                    Return bothStarted.Wait(TimeSpan.FromSeconds(3))
                End Function
            Dim first As Task(Of GateResult(Of Boolean)) = gate.RunAsync("\\nas\share\a.png", waitForOther)
            Dim second As Task(Of GateResult(Of Boolean)) = gate.RunAsync("\\nas\other\a.png", waitForOther)
            Task.WaitAll(first, second)
            Assert.IsTrue(first.Result.Value AndAlso second.Result.Value)
        End Using
    End Sub

    ''' <summary>
    ''' 時間内に返らない読み込みは時間切れにし、返るまでは同じ場所へ読みに行かない（Busy）。別の場所は読む。止まった読み込みが返ったら、また読む。
    ''' </summary>
    <TestMethod>
    Public Sub SkipsPlacesWithStalledReads()
        Dim gate As New ReadGate(ShortTimeout)
        Using release As New ManualResetEventSlim(False)
            Dim calls As Integer = 0
            Dim stalled As GateResult(Of Integer) = gate.RunAsync("\\nas\share\slow.png",
                Function()
                    Interlocked.Increment(calls)
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 1
                End Function).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.TimedOut, stalled.Outcome)
            Dim busy As GateResult(Of Integer) = gate.RunAsync("\\NAS\SHARE\other.png",
                Function()
                    Interlocked.Increment(calls)
                    Return 2
                End Function).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.Busy, busy.Outcome)
            Assert.AreEqual(1, calls, "止まった場所へは読みに行かない")
            Assert.AreEqual(GateOutcome.Completed, gate.RunAsync("\\nas\other\a.png", Function() 3).GetAwaiter().GetResult().Outcome)
            release.Set()
            Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(5)
            Dim again As GateResult(Of Integer)
            Do
                again = gate.RunAsync("\\nas\share\a.png", Function() 4).GetAwaiter().GetResult()
                If again.Outcome = GateOutcome.Completed OrElse DateTime.UtcNow > deadline Then Exit Do
                Thread.Sleep(20)
            Loop
            Assert.AreEqual(GateOutcome.Completed, again.Outcome)
            Assert.AreEqual(4, again.Value)
        End Using
    End Sub

    ''' <summary>時間切れの後に読み込みが失敗しても、例外は外へ出ない（関所は開く）。</summary>
    <TestMethod>
    Public Sub IgnoresFailuresAfterTimeout()
        Dim gate As New ReadGate(ShortTimeout)
        Using release As New ManualResetEventSlim(False)
            Dim result As GateResult(Of Integer) = gate.RunAsync(Of Integer)("C:\a.png",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Throw New IOException("後から失敗")
                End Function).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.TimedOut, result.Outcome)
            release.Set()
        End Using
        Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(5)
        Dim again As GateResult(Of Integer)
        Do
            again = gate.RunAsync("C:\b.png", Function() 1).GetAwaiter().GetResult()
            If again.Outcome = GateOutcome.Completed OrElse DateTime.UtcNow > deadline Then Exit Do
            Thread.Sleep(20)
        Loop
        Assert.AreEqual(GateOutcome.Completed, again.Outcome)
    End Sub

    ''' <summary>取り消すと OperationCanceledException（読み込みは裏で終わるまで、その場所を止まったとみなす）。</summary>
    <TestMethod>
    Public Sub CancelsWaiting()
        Dim gate As New ReadGate(TimeSpan.FromSeconds(10))
        Using release As New ManualResetEventSlim(False), cancel As New CancellationTokenSource()
            Dim waiting As Task(Of GateResult(Of Integer)) = gate.RunAsync("C:\a.png",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 1
                End Function, cancel.Token)
            cancel.CancelAfter(100)
            Dim thrown As Exception = Nothing
            Try
                waiting.GetAwaiter().GetResult()
            Catch ex As OperationCanceledException
                thrown = ex
            End Try
            Assert.IsNotNull(thrown)
            Assert.AreEqual(GateOutcome.Busy, gate.RunAsync("C:\b.png", Function() 2).GetAwaiter().GetResult().Outcome)
            release.Set()
        End Using
    End Sub

End Class
