Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>いちばん新しい作業だけを生かす（T-10）。</summary>
<TestClass>
Public Class LatestTaskRunnerTests

    ''' <summary>新しい作業を始めると前の作業の印が取り消され、今の作業は新しいものだけになる。</summary>
    <TestMethod>
    Public Sub NewWorkCancelsPreviousAndOnlyLatestIsCurrent()
        Using runner As New LatestTaskRunner()
            Dim started As New ManualResetEventSlim(False)
            Dim first As Task(Of Integer) = runner.Start(Function(token As CancellationToken)
                                                             started.Set()
                                                             token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10))
                                                             token.ThrowIfCancellationRequested()
                                                             Return 1
                                                         End Function)
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)))
            Assert.IsTrue(runner.IsCurrent(first))
            Dim second As Task(Of Integer) = runner.Start(Function(token As CancellationToken) 2)
            Assert.IsFalse(runner.IsCurrent(first), "前の作業は今の作業でない")
            Assert.AreEqual(2, second.Result)
            Assert.IsTrue(runner.IsCurrent(second))
            Dim ex As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() first.Wait(TimeSpan.FromSeconds(5)))
            Assert.IsTrue(first.IsCanceled, "前の作業は取り消された")
            Assert.IsNotNull(ex)
        End Using
    End Sub

    ''' <summary>取り消すと、今の作業はなくなる（結果が取り消し済みで返っても、使わせない）。</summary>
    <TestMethod>
    Public Sub CancelRemovesCurrentWork()
        Using runner As New LatestTaskRunner()
            Dim gate As New ManualResetEventSlim(False)
            Dim task As Task(Of Integer) = runner.Start(Function(token As CancellationToken)
                                                            gate.Wait(TimeSpan.FromSeconds(10))
                                                            Return 7
                                                        End Function)
            runner.Cancel()
            Assert.IsFalse(runner.IsCurrent(task))
            gate.Set()
            Try
                task.Wait(TimeSpan.FromSeconds(5))
            Catch ex As AggregateException
                ' 取り消し済みで終わった
            End Try
            Assert.IsFalse(runner.IsCurrent(task), "取り消した後で終わっても、今の作業にならない")
            Assert.IsFalse(runner.IsCurrent(Nothing))
            runner.Cancel()
        End Using
    End Sub

    ''' <summary>作業の例外は Task に入る。破棄した後は始められない。</summary>
    <TestMethod>
    Public Sub FaultsAreKeptAndDisposeStopsStarting()
        Dim runner As New LatestTaskRunner()
        Dim failing As Task(Of Integer) = runner.Start(Of Integer)(Function(token As CancellationToken)
                                                                       Throw New InvalidOperationException("失敗")
                                                                   End Function)
        Assert.ThrowsExactly(Of AggregateException)(Sub() failing.Wait(TimeSpan.FromSeconds(5)))
        Assert.IsTrue(failing.IsFaulted)
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() runner.Start(Of Integer)(Nothing))
        runner.Dispose()
        runner.Dispose()
        Assert.ThrowsExactly(Of ObjectDisposedException)(Sub() runner.Start(Function(token As CancellationToken) 1))
    End Sub

End Class
