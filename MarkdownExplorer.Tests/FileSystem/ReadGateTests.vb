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

    ''' <summary>
    ''' 取り消すと OperationCanceledException。読み込みが裏で終わらない間、その場所は、元の期限を過ぎたら止まったとみなす（それまでは順番を待たせるだけ。B-FS-05）。
    ''' </summary>
    <TestMethod>
    Public Sub CancelsWaiting()
        Dim gate As New ReadGate(TimeSpan.FromSeconds(1))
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
            Assert.AreNotEqual(GateOutcome.Completed, gate.RunAsync("C:\b.png", Function() 2).GetAwaiter().GetResult().Outcome, "終わらない読み込みの間は読めない")
            ' 元の期限を過ぎた後は、止まったとみなして、順番を待たずに Busy を返す
            Assert.IsTrue(SpinWait.SpinUntil(Function() gate.RunAsync("C:\c.png", Function() 3).GetAwaiter().GetResult().Outcome = GateOutcome.Busy, TimeSpan.FromSeconds(5)))
            release.Set()
        End Using
    End Sub

    ''' <summary>
    ''' 利用者が始めた長い読み込み（M2 のレビュー）は、ふつうの読み込みとは別の順番（長く読んでいる間も、同じ場所のプレビューは読める）。時間切れでも、
    ''' ふつうの読み込みは止めない（後から失敗しても、例外は外へ出ない）。結果と例外は RunAsync と同じ。
    ''' </summary>
    <TestMethod>
    Public Sub LongReadsDoNotHoldOrStallThePlace()
        Dim gate As New ReadGate(TimeSpan.FromSeconds(5))
        Using release As New ManualResetEventSlim(False)
            ' 長い読み込みの途中でも、同じ場所のふつうの読み込みはすぐ読める
            Dim longRead As Task(Of GateResult(Of Integer)) = gate.RunLongAsync("C:\docs\big.pdf",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 1
                End Function, TimeSpan.FromSeconds(10))
            Dim quick As GateResult(Of Integer) = gate.RunAsync("C:\docs\a.png", Function() 2).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.Completed, quick.Outcome)
            Assert.AreEqual(2, quick.Value)
            release.Set()
            Dim finished As GateResult(Of Integer) = longRead.GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.Completed, finished.Outcome)
            Assert.AreEqual(1, finished.Value)
        End Using
        ' 時間切れでも、場所を止まったとみなさない
        Using release As New ManualResetEventSlim(False)
            Dim timedOut As GateResult(Of Integer) = gate.RunLongAsync(Of Integer)("\\nas\share\big.md",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Throw New IOException("後から失敗")
                End Function, ShortTimeout).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.TimedOut, timedOut.Outcome)
            Assert.AreEqual(GateOutcome.Completed, gate.RunAsync("\\nas\share\a.png", Function() 3).GetAwaiter().GetResult().Outcome)
            release.Set()
        End Using
        ' 例外は時間内ならそのまま投げる
        Assert.ThrowsExactly(Of FileNotFoundException)(
            Function() gate.RunLongAsync(Of Integer)("C:\missing.md",
                Function()
                    Throw New FileNotFoundException("ない")
                End Function, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult())
    End Sub

    ''' <summary>
    ''' 時間切れの長い読み込みが返るまでは、次の長い読み込みを読みに行かせない（Busy。止まった NAS で塞がれるスレッドを積み上げない）。返ったら、また読む。
    ''' 長い読み込み同士は 1 本ずつ（後のものは前のものを待つ）。
    ''' </summary>
    <TestMethod>
    Public Sub LongReadsDoNotPileUpOnStalledPlaces()
        Dim gate As New ReadGate(TimeSpan.FromSeconds(5))
        Using release As New ManualResetEventSlim(False)
            Dim calls As Integer = 0
            Dim timedOut As GateResult(Of Integer) = gate.RunLongAsync("\\nas\share\a.md",
                Function()
                    Interlocked.Increment(calls)
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 1
                End Function, ShortTimeout).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.TimedOut, timedOut.Outcome)
            Dim skipped As GateResult(Of Integer) = gate.RunLongAsync("\\NAS\SHARE\b.md",
                Function()
                    Interlocked.Increment(calls)
                    Return 2
                End Function, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.Busy, skipped.Outcome)
            Assert.AreEqual(1, calls, "止まった長い読み込みが返るまでは、読みに行かない")
            Assert.AreEqual(GateOutcome.Completed, gate.RunAsync("\\nas\share\c.png", Function() 3).GetAwaiter().GetResult().Outcome, "ふつうの読み込みは止めない")
            release.Set()
            Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(5)
            Dim again As GateResult(Of Integer)
            Do
                again = gate.RunLongAsync("\\nas\share\b.md", Function() 4, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult()
                If again.Outcome = GateOutcome.Completed OrElse DateTime.UtcNow > deadline Then Exit Do
                Thread.Sleep(20)
            Loop
            Assert.AreEqual(GateOutcome.Completed, again.Outcome)
        End Using
        ' 長い読み込み同士は 1 本ずつ（後のものは、前のものが返るのを待ってから読む）
        Using release As New ManualResetEventSlim(False)
            Dim running As Integer = 0
            Dim most As Integer = 0
            Dim work As Func(Of Integer) =
                Function()
                    Dim now As Integer = Interlocked.Increment(running)
                    If now > Volatile.Read(most) Then Volatile.Write(most, now)
                    release.Wait(TimeSpan.FromSeconds(10))
                    Interlocked.Decrement(running)
                    Return 5
                End Function
            Dim first As Task(Of GateResult(Of Integer)) = gate.RunLongAsync("D:\a.md", work, TimeSpan.FromSeconds(10))
            Dim second As Task(Of GateResult(Of Integer)) = gate.RunLongAsync("D:\b.md", work, TimeSpan.FromSeconds(10))
            ' 否定の確認（まだ起きていないこと）: 解放するまで、2 つ目が読み始めない（読み始めていれば most が 2 になる）
            Thread.Sleep(200)
            release.Set()
            Assert.AreEqual(GateOutcome.Completed, first.GetAwaiter().GetResult().Outcome)
            Assert.AreEqual(GateOutcome.Completed, second.GetAwaiter().GetResult().Outcome)
            Assert.AreEqual(1, Volatile.Read(most))
        End Using
    End Sub

    ''' <summary>
    ''' 長い読み込みは、順番を待つ間だけを取り消せる（turnCancellation。M4-100）: 待っているものは読まずに取り消しで終わり、読み始めたものは取り消しても
    ''' 読み終える（止まった扱いにせず、順番も返す）。
    ''' </summary>
    <TestMethod>
    Public Sub LongReadsCancelOnlyWhileWaitingForTurn()
        Dim gate As New ReadGate(ShortTimeout)
        Using release As New ManualResetEventSlim(False), started As New ManualResetEventSlim(False)
            Using firstTurn As New CancellationTokenSource(), secondTurn As New CancellationTokenSource()
                Dim first As Task(Of GateResult(Of Integer)) = gate.RunLongAsync("\\nas\share\a.md",
                    Function()
                        started.Set()
                        release.Wait(TimeSpan.FromSeconds(10))
                        Return 1
                    End Function, TimeSpan.FromSeconds(10), turnCancellation:=firstTurn.Token)
                Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)))
                Dim calls As Integer = 0
                Dim second As Task(Of GateResult(Of Integer)) = gate.RunLongAsync("\\nas\share\b.md",
                    Function()
                        Interlocked.Increment(calls)
                        Return 2
                    End Function, TimeSpan.FromSeconds(10), turnCancellation:=secondTurn.Token)
                ' 否定の確認（まだ起きていないこと）
                Thread.Sleep(100)
                Assert.IsFalse(second.IsCompleted, "前の長い読み込みの順番を待っている")
                ' 待っているものを取り消すと、読まずに取り消しで終わる
                secondTurn.Cancel()
                Assert.Throws(Of OperationCanceledException)(Function() second.GetAwaiter().GetResult())
                ' 読み始めたものは、取り消しても読み終える
                firstTurn.Cancel()
                release.Set()
                Dim done As GateResult(Of Integer) = first.GetAwaiter().GetResult()
                Assert.AreEqual(GateOutcome.Completed, done.Outcome)
                Assert.AreEqual(1, done.Value)
                Assert.AreEqual(0, Volatile.Read(calls), "取り消した読み込みは読んでいない")
                Assert.IsFalse(gate.IsStalled("\\nas\share\a.md"), "止まった扱いにしない")
                Assert.AreEqual(3, gate.RunLongAsync("\\nas\share\c.md", Function() 3, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult().Value, "順番が返っている")
            End Using
        End Using
    End Sub

    ''' <summary>止まっているか（M3-00a）: ふつう・長い読み込みのどちらかが時間切れで返っていない間だけ True。返ったら False。別の場所は False。</summary>
    <TestMethod>
    Public Sub TellsWhetherPlaceIsStalled()
        Dim gate As New ReadGate(ShortTimeout)
        Assert.IsFalse(gate.IsStalled("\\nas\share\a.md"))
        Assert.IsFalse(gate.IsStalled("a.md"))
        Using release As New ManualResetEventSlim(False)
            gate.RunAsync("\\nas\share\slow.png",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 1
                End Function).GetAwaiter().GetResult()
            Assert.IsTrue(gate.IsStalled("\\NAS\share\docs"))
            Assert.IsFalse(gate.IsStalled("\\nas\other\docs"))
            release.Set()
            Assert.IsTrue(SpinWait.SpinUntil(Function() Not gate.IsStalled("\\nas\share\docs"), TimeSpan.FromSeconds(5)))
        End Using
        Using release As New ManualResetEventSlim(False)
            gate.RunLongAsync("D:\big.md",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 1
                End Function, ShortTimeout).GetAwaiter().GetResult()
            Assert.IsTrue(gate.IsStalled("D:\docs"))
            release.Set()
            Assert.IsTrue(SpinWait.SpinUntil(Function() Not gate.IsStalled("D:\docs"), TimeSpan.FromSeconds(5)))
        End Using
    End Sub

    ''' <summary>場所が止まっている（ふつうの読み込みが返っていない）ときは、長い読み込みも読みに行かない（Busy）。</summary>
    <TestMethod>
    Public Sub LongReadsSkipStalledPlaces()
        Dim gate As New ReadGate(ShortTimeout)
        Using release As New ManualResetEventSlim(False)
            Dim stalled As GateResult(Of Integer) = gate.RunAsync("Z:\slow.png",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 1
                End Function).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.TimedOut, stalled.Outcome)
            Dim calls As Integer = 0
            Dim skipped As GateResult(Of Integer) = gate.RunLongAsync("Z:\big.md",
                Function()
                    Interlocked.Increment(calls)
                    Return 2
                End Function, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.Busy, skipped.Outcome)
            Assert.AreEqual(0, calls)
            release.Set()
        End Using
    End Sub

    ''' <summary>結果の値の型だけを替える（時間切れなどの種類は保つ。M4-108a）。</summary>
    <TestMethod>
    Public Sub WithValueKeepsOutcome()
        Dim gate As New ReadGate(ShortTimeout)
        Dim completed As GateResult(Of Integer) = gate.RunAsync("C:\a.md", Function() 1).GetAwaiter().GetResult()
        Dim converted As GateResult(Of String) = completed.WithValue("one")
        Assert.AreEqual(GateOutcome.Completed, converted.Outcome)
        Assert.AreEqual("one", converted.Value)
        Using release As New ManualResetEventSlim(False)
            Dim timedOut As GateResult(Of Integer) = gate.RunAsync("Y:\slow.md",
                Function()
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return 2
                End Function).GetAwaiter().GetResult()
            Assert.AreEqual(GateOutcome.TimedOut, timedOut.Outcome)
            Dim kept As GateResult(Of String) = timedOut.WithValue(Of String)(Nothing)
            Assert.AreEqual(GateOutcome.TimedOut, kept.Outcome)
            Assert.IsNull(kept.Value)
            release.Set()
        End Using
    End Sub

End Class
