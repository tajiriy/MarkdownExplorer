Imports System.Threading
Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>選択してからプレビューを読み込むまでの待ち（02 §6.1、M2-29）。待ち方を差し替えて、時間に頼らずに確かめる。</summary>
<TestClass>
Public Class PreviewSchedulerTests

    ''' <summary>手で終わらせる待ち（取り消されたら、取り消しで終わる）。</summary>
    Private NotInheritable Class ManualWaits

        Public ReadOnly Delays As New List(Of TimeSpan)()
        Private ReadOnly _pending As New List(Of TaskCompletionSource(Of Boolean))()

        Public Function Wait(delay As TimeSpan, token As CancellationToken) As Task
            Delays.Add(delay)
            Dim completion As New TaskCompletionSource(Of Boolean)()
            token.Register(Sub() completion.TrySetCanceled())
            _pending.Add(completion)
            Return completion.Task
        End Function

        ''' <summary>まだ終わっていない待ちを、すべて終わらせる（時間が過ぎたことにする）。</summary>
        Public Sub Elapse()
            For Each completion As TaskCompletionSource(Of Boolean) In _pending.ToList()
                completion.TrySetResult(True)
            Next
            _pending.Clear()
        End Sub

    End Class

    ''' <summary>↑↓ で素早く移ったとき（待ちの間に次の選択が来る）、途中の項目は読み込まず、最後の項目だけを読み込む（読み込みの回数を数える）。</summary>
    <TestMethod>
    Public Sub LoadsOnlyTheLastOfQuickSelections()
        Dim waits As New ManualWaits()
        Dim scheduler As New PreviewScheduler(PreviewScheduler.DefaultDelay, AddressOf waits.Wait)
        Dim loads As Integer = 0
        Dim loaded As New List(Of String)()
        Dim select1 As Func(Of String, Task) = Async Function(name)
                                                   If Await scheduler.WaitAsync() Then
                                                       Interlocked.Increment(loads)
                                                       SyncLock loaded
                                                           loaded.Add(name)
                                                       End SyncLock
                                                   End If
                                               End Function
        Dim tasks As New List(Of Task) From {select1("a.md"), select1("b.md"), select1("c.md")}
        waits.Elapse()
        Task.WaitAll(tasks.ToArray(), TimeSpan.FromSeconds(10))
        Assert.AreEqual(1, loads)
        CollectionAssert.AreEqual({"c.md"}, loaded)
        Assert.IsTrue(waits.Delays.All(Function(d) d = TimeSpan.FromMilliseconds(150)))
        ' 待ちが終わった後の選択は、また読み込む
        Dim later As Task = select1("d.md")
        waits.Elapse()
        Assert.IsTrue(later.Wait(TimeSpan.FromSeconds(10)))
        Assert.AreEqual(2, loads)
    End Sub

    ''' <summary>取り消すと、待っているものは読み込まない。</summary>
    <TestMethod>
    Public Sub CancelStopsPendingLoad()
        Dim waits As New ManualWaits()
        Dim scheduler As New PreviewScheduler(TimeSpan.FromMilliseconds(150), AddressOf waits.Wait)
        Dim pending As Task(Of Boolean) = scheduler.WaitAsync()
        scheduler.Cancel()
        waits.Elapse()
        Assert.IsTrue(pending.Wait(TimeSpan.FromSeconds(10)))
        Assert.IsFalse(pending.Result)
    End Sub

    ''' <summary>本物の待ち（Task.Delay）でも、最後の 1 つだけが読み込みに進む。負の待ちは受け付けない。</summary>
    <TestMethod>
    Public Sub UsesRealDelayByDefault()
        Dim scheduler As New PreviewScheduler(TimeSpan.FromMilliseconds(30))
        Dim first As Task(Of Boolean) = scheduler.WaitAsync()
        Dim second As Task(Of Boolean) = scheduler.WaitAsync()
        Assert.IsTrue(Task.WaitAll({first, second}, TimeSpan.FromSeconds(10)))
        Assert.IsFalse(first.Result)
        Assert.IsTrue(second.Result)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() New PreviewScheduler(TimeSpan.FromMilliseconds(-1)))
        ' 待ち時間は設定で変えられる（M3-38）
        Dim changed As New PreviewScheduler(TimeSpan.FromMilliseconds(150))
        changed.Delay = TimeSpan.Zero
        Assert.AreEqual(TimeSpan.Zero, changed.Delay)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() changed.Delay = TimeSpan.FromMilliseconds(-1))
    End Sub

End Class
