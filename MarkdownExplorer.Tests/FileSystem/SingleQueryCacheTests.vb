Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SingleQueryCacheTests

    ''' <summary>問い合わせている間に同じ鍵（大文字小文字は区別しない）を頼まれたら、同じ問い合わせを返す（返らない場所で、待つスレッドを増やさない）。</summary>
    <TestMethod>
    Public Sub SharesRunningQuery()
        Using release As New ManualResetEventSlim(False)
            Dim count As Integer = 0
            Dim cache As New SingleQueryCache(Of String)(
                Function(key)
                    Interlocked.Increment(count)
                    release.Wait(TimeSpan.FromSeconds(10))
                    Return key.ToUpperInvariant()
                End Function)
            Dim first As Task(Of String) = cache.GetAsync("c:\", TimeSpan.FromMinutes(1))
            Dim second As Task(Of String) = cache.GetAsync("C:\", TimeSpan.FromMinutes(1))
            Assert.AreSame(first, second)
            ' ほかの鍵は別に問い合わせる
            Dim other As Task(Of String) = cache.GetAsync("D:\", TimeSpan.Zero)
            Assert.AreNotSame(first, other)
            release.Set()
            Assert.IsTrue(Task.WaitAll({first, other}, TimeSpan.FromSeconds(10)))
            Assert.AreEqual("C:\", first.Result)
            Assert.AreEqual("D:\", other.Result)
            Assert.AreEqual(2, count)
        End Using
    End Sub

    ''' <summary>問い合わせを始めてから頼まれた古さの間は、覚えた結果を返す。過ぎたら・古さが 0 なら、問い合わせ直す。</summary>
    <TestMethod>
    Public Sub RemembersResultForMaxAge()
        Dim now As New DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc)
        Dim count As Integer = 0
        Dim cache As New SingleQueryCache(Of Integer)(
            Function(key)
                count += 1
                Return count
            End Function,
            start:=Function(run) Task.FromResult(run.Invoke()),
            clock:=Function() now)
        Dim minute As TimeSpan = TimeSpan.FromMinutes(1)
        Assert.AreEqual(1, cache.GetAsync("C:\", minute).Result)
        now = now.AddSeconds(59)
        Assert.AreEqual(1, cache.GetAsync("c:\", minute).Result)
        now = now.AddSeconds(1)
        Assert.AreEqual(2, cache.GetAsync("C:\", minute).Result)
        ' 古さが 0 なら、覚えていても問い合わせ直す（同じスレッドで終えた問い合わせが、途中のまま残らない）
        Assert.AreEqual(3, cache.GetAsync("C:\", TimeSpan.Zero).Result)
        Assert.AreEqual(4, cache.GetAsync("C:\", TimeSpan.Zero).Result)
        ' 古さの間でも、鍵が違えば別に問い合わせる
        Assert.AreEqual(5, cache.GetAsync("D:\", minute).Result)
        Assert.AreEqual(5, count)
    End Sub

    ''' <summary>ほかのスレッドで終えた問い合わせは、途中の問い合わせから外れる（古さ 0 で頼めば、問い合わせ直す）。</summary>
    <TestMethod>
    Public Sub FinishedQueryLeavesRunning()
        Dim count As Integer = 0
        Dim cache As New SingleQueryCache(Of Integer)(Function(key) Interlocked.Increment(count), start:=Function(run) Task.Run(run))
        Assert.IsTrue(cache.GetAsync("C:\", TimeSpan.Zero).Wait(TimeSpan.FromSeconds(10)))
        Dim again As Task(Of Integer) = cache.GetAsync("C:\", TimeSpan.Zero)
        Assert.IsTrue(again.Wait(TimeSpan.FromSeconds(10)))
        Assert.AreEqual(2, again.Result)
        Assert.AreEqual(2, count)
    End Sub

    ''' <summary>
    ''' 頼んだ古さより前に始めた問い合わせの途中なら、重ねて始めず、それを終えてから問い合わせ直す（ファイル操作の後に、操作の前の値を返さない）。
    ''' 続けて頼まれても、問い合わせ直すのは 1 本だけ。古さの中の問い合わせなら、途中のものを分け合う。
    ''' </summary>
    <TestMethod>
    Public Sub FreshRequestWaitsForOlderRunningQuery()
        ' 呼ぶたびに進む時計（頼んだ時刻が重ならないように）
        Dim ticks As Long = New DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc).Ticks
        Using release As New ManualResetEventSlim(False)
            Dim count As Integer = 0
            Dim cache As New SingleQueryCache(Of Integer)(
                Function(key)
                    Dim number As Integer = Interlocked.Increment(count)
                    If number = 1 Then release.Wait(TimeSpan.FromSeconds(10))
                    Return number
                End Function,
                start:=Function(run) Task.Run(run),
                clock:=Function() New DateTime(Interlocked.Increment(ticks), DateTimeKind.Utc))
            Dim older As Task(Of Integer) = cache.GetAsync("C:\", TimeSpan.FromMinutes(1))
            Interlocked.Add(ticks, TimeSpan.TicksPerSecond)
            Assert.AreSame(older, cache.GetAsync("C:\", TimeSpan.FromMinutes(1)))
            Dim fresh As Task(Of Integer) = cache.GetAsync("C:\", TimeSpan.Zero)
            Dim freshAgain As Task(Of Integer) = cache.GetAsync("c:\", TimeSpan.Zero)
            Assert.IsFalse(fresh.IsCompleted)
            release.Set()
            Assert.IsTrue(Task.WaitAll({older, fresh, freshAgain}, TimeSpan.FromSeconds(10)))
            Assert.AreEqual(1, older.Result)
            Assert.AreEqual(2, fresh.Result)
            Assert.AreEqual(2, freshAgain.Result)
            Assert.AreEqual(2, count)
        End Using
    End Sub

    ''' <summary>例外で終えた問い合わせは覚えず、次に頼まれたら問い合わせ直す。</summary>
    <TestMethod>
    Public Sub DoesNotRememberFailures()
        Dim count As Integer = 0
        Dim cache As New SingleQueryCache(Of String)(
            Function(key)
                count += 1
                If count = 1 Then Throw New IO.IOException("切断")
                Return "ok"
            End Function,
            start:=Function(run) Task.Run(run))
        Dim failed As Task(Of String) = cache.GetAsync("\\nas\share", TimeSpan.FromMinutes(1))
        Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() failed.Wait(TimeSpan.FromSeconds(10)))
        Assert.IsInstanceOfType(thrown.InnerException, GetType(IO.IOException))
        Dim retried As Task(Of String) = cache.GetAsync("\\nas\share", TimeSpan.FromMinutes(1))
        Assert.IsTrue(retried.Wait(TimeSpan.FromSeconds(10)))
        Assert.AreEqual("ok", retried.Result)
        Assert.AreEqual(2, count)
    End Sub

    <TestMethod>
    Public Sub RejectsNullArguments()
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                Dim cache As New SingleQueryCache(Of String)(Nothing)
            End Sub)
        Dim valid As New SingleQueryCache(Of String)(Function(key) key)
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() valid.GetAsync(Nothing, TimeSpan.Zero))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() valid.GetAsync("C:\", TimeSpan.FromSeconds(-1)))
    End Sub

End Class
