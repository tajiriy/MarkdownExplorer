Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Archives
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip ごとの読み書きの待ち合わせ（<see cref="ZipLocks"/>。04 §15。M4-107）。</summary>
<TestClass>
Public Class ZipLocksTests

    Private Shared ReadOnly Timeout As TimeSpan = TimeSpan.FromSeconds(10)

    Private Shared Function WaitFor(Of T)(task As Task(Of T)) As T
        Assert.IsTrue(task.Wait(Timeout), "待ちが終わらない")
        Return task.Result
    End Function

    ''' <summary>取り出し同士（共有）は並んで動く。書き直し（排他）は、共有をすべて放すまで待つ。パスの大文字小文字は同じとみなす。</summary>
    <TestMethod>
    Public Sub ReadersShareAndWriterWaitsForThem()
        Dim locks As New ZipLocks()
        Dim first As Task(Of IDisposable) = locks.EnterReadAsync("C:\w\a.zip", CancellationToken.None)
        Dim second As Task(Of IDisposable) = locks.EnterReadAsync("c:\W\A.ZIP", CancellationToken.None)
        Assert.IsTrue(first.IsCompleted AndAlso second.IsCompleted, "共有は待たない")
        Dim writer As Task(Of IDisposable) = locks.EnterWriteAsync("C:\w\a.zip", CancellationToken.None)
        Assert.IsFalse(writer.IsCompleted, "共有がある間、書き直しは待つ")
        Assert.IsTrue(locks.IsWriting("C:\w\a.zip"), "書き直しを待っている")
        first.Result.Dispose()
        first.Result.Dispose()
        ' 否定の確認（まだ起きていないこと）
        Thread.Sleep(50)
        Assert.IsFalse(writer.IsCompleted, "2 回放しても 1 回分")
        second.Result.Dispose()
        Dim held As IDisposable = WaitFor(writer)
        Assert.IsTrue(locks.IsWriting("C:\w\a.zip"))
        held.Dispose()
        Assert.IsFalse(locks.IsWriting("C:\w\a.zip"))
        Assert.AreEqual(0, locks.Count, "使い終えたら忘れる")
    End Sub

    ''' <summary>使われているか（IsBusy。読んでいる・書き直している・書き直しを待っている）。書き直しを始める前に、待たされるかを知らせるのに使う（B-ZP-12）。</summary>
    <TestMethod>
    Public Sub TellsWhetherZipIsBusy()
        Dim locks As New ZipLocks()
        Assert.IsFalse(locks.IsBusy("C:\w\a.zip"))
        Dim reader As IDisposable = WaitFor(locks.EnterReadAsync("C:\w\a.zip", CancellationToken.None))
        Assert.IsTrue(locks.IsBusy("c:\W\A.ZIP"))
        Assert.IsFalse(locks.IsWriting("C:\w\a.zip"), "読んでいるだけなら、書き直しではない")
        Assert.IsFalse(locks.IsBusy("C:\w\b.zip"))
        reader.Dispose()
        Assert.IsFalse(locks.IsBusy("C:\w\a.zip"))
        Dim writer As IDisposable = WaitFor(locks.EnterWriteAsync("C:\w\a.zip", CancellationToken.None))
        Assert.IsTrue(locks.IsBusy("C:\w\a.zip"))
        writer.Dispose()
        Assert.IsFalse(locks.IsBusy("C:\w\a.zip"))
    End Sub

    ''' <summary>書き直しの間・書き直しを待っている間に来た共有は待ち、書き直しの後に、次の書き直しより先に通る。別の zip は待たない。</summary>
    <TestMethod>
    Public Sub ReadersWaitForWriterAndGoBeforeNextWriter()
        Dim locks As New ZipLocks()
        Dim reader As IDisposable = WaitFor(locks.EnterReadAsync("C:\a.zip", CancellationToken.None))
        Dim writer1 As Task(Of IDisposable) = locks.EnterWriteAsync("C:\a.zip", CancellationToken.None)
        Dim lateReader As Task(Of IDisposable) = locks.EnterReadAsync("C:\a.zip", CancellationToken.None)
        Assert.IsFalse(lateReader.IsCompleted, "書き直しを待っている間に来た共有は待つ（書き直しを待たせ続けない）")
        Assert.IsNull(locks.TryEnterRead("C:\a.zip"), "待たずに取るものは、書き直しを待っている間は取れない")
        Dim other As IDisposable = locks.TryEnterRead("C:\b.zip")
        Assert.IsNotNull(other, "別の zip は待たない")
        other.Dispose()
        reader.Dispose()
        Dim held1 As IDisposable = WaitFor(writer1)
        Dim writer2 As Task(Of IDisposable) = locks.EnterWriteAsync("C:\a.zip", CancellationToken.None)
        held1.Dispose()
        Dim lateHeld As IDisposable = WaitFor(lateReader)
        Assert.IsFalse(writer2.IsCompleted, "書き直しの後は、待っていた共有を先に通す")
        lateHeld.Dispose()
        WaitFor(writer2).Dispose()
        Assert.AreEqual(0, locks.Count)
    End Sub

    ''' <summary>待っているのは取り消せる。書き直しの待ちを取り消すと、その後ろで待っていた共有が通る。取り消し済みなら、すぐ取り消す。</summary>
    <TestMethod>
    Public Sub WaitingCanBeCanceled()
        Dim locks As New ZipLocks()
        Dim reader As IDisposable = WaitFor(locks.EnterReadAsync("C:\a.zip", CancellationToken.None))
        Using source As New CancellationTokenSource()
            Dim writer As Task(Of IDisposable) = locks.EnterWriteAsync("C:\a.zip", source.Token)
            Dim lateReader As Task(Of IDisposable) = locks.EnterReadAsync("C:\a.zip", CancellationToken.None)
            Assert.IsFalse(lateReader.IsCompleted)
            source.Cancel()
            Dim canceled As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() writer.Wait(Timeout))
            Assert.IsInstanceOfType(canceled.InnerException, GetType(OperationCanceledException))
            WaitFor(lateReader).Dispose()
            Assert.ThrowsExactly(Of OperationCanceledException)(Function() locks.EnterReadAsync("C:\a.zip", source.Token))
        End Using
        reader.Dispose()
        Assert.AreEqual(0, locks.Count)
    End Sub

    ''' <summary>取れた後の取り消しは何もしない（取れた側が放す）。たくさんの共有と書き直しが入り混じっても、書き直しは独りで動く。</summary>
    <TestMethod>
    Public Sub WriterRunsAloneUnderContention()
        Dim locks As New ZipLocks()
        Dim readers As Integer = 0
        Dim writers As Integer = 0
        Dim violations As Integer = 0
        Dim work As New List(Of Task)()
        For index As Integer = 0 To 199
            Dim isWriter As Boolean = index Mod 10 = 0
            work.Add(Task.Run(
                Async Function()
                    Using source As New CancellationTokenSource()
                        Dim held As IDisposable = Await If(isWriter, locks.EnterWriteAsync("C:\a.zip", source.Token), locks.EnterReadAsync("C:\a.zip", source.Token))
                        source.Cancel()
                        Try
                            If isWriter Then
                                If Interlocked.Increment(writers) <> 1 OrElse Volatile.Read(readers) <> 0 Then Interlocked.Increment(violations)
                                Await Task.Delay(1)
                                Interlocked.Decrement(writers)
                            Else
                                Interlocked.Increment(readers)
                                If Volatile.Read(writers) <> 0 Then Interlocked.Increment(violations)
                                Await Task.Delay(1)
                                Interlocked.Decrement(readers)
                            End If
                        Finally
                            held.Dispose()
                        End Try
                    End Using
                End Function))
        Next
        Assert.IsTrue(Task.WaitAll(work.ToArray(), TimeSpan.FromSeconds(30)), "待ちが終わらない")
        Assert.AreEqual(0, violations)
        Assert.AreEqual(0, locks.Count)
    End Sub

End Class
