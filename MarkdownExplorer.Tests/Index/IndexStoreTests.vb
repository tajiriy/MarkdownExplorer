Imports System.Collections.Concurrent
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class IndexStoreTests

    Private Shared ReadOnly Timeout As TimeSpan = TimeSpan.FromSeconds(30)

    Private Shared Function CreateStore() As IndexStore
        Dim index As New NameIndex(New TextNormalizer(True))
        index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Return New IndexStore(index)
    End Function

    ''' <summary>読み取りのロックの中では、木が常に整っている（親が子より前、フルパスが組み立てられる）ことを確かめる。</summary>
    Private Shared Function CheckConsistent(index As NameIndex) As Integer
        Dim count As Integer = index.Count
        For i As Integer = 0 To count - 1 Step Math.Max(1, count \ 500)
            If index.GetParent(i) >= i Then Throw New InvalidOperationException("親が子より後ろ: " & i.ToString(Globalization.CultureInfo.InvariantCulture))
            If Not index.GetFullPath(i).StartsWith("C:\", StringComparison.Ordinal) Then Throw New InvalidOperationException("パスが組み立てられない")
        Next
        Return count
    End Function

    ''' <summary>
    ''' 書き込みのまとまりを次々に入れながら、複数のスレッドから読んでも、読み取りの中では索引が整っている（M1-39）。
    ''' 読み手は専用のスレッドで、全員が 1 回読んでから書き始め、半分を適用した所で、どの読み手ももう 1 回以上読むのを待つ（読みと書きが必ず重なる）。
    ''' </summary>
    <TestMethod>
    Public Async Function ReadsAndWritesConcurrently() As Task
        Using store As IndexStore = CreateStore()
            Const readerCount As Integer = 4
            Dim writing As Integer = 1
            Dim started As New CountdownEvent(readerCount)
            Dim errors As New ConcurrentQueue(Of Exception)()
            Dim readCounts As Integer() = New Integer(readerCount - 1) {}
            Dim threads As New List(Of Thread)()
            For r As Integer = 0 To readerCount - 1
                Dim number As Integer = r
                Dim reader As New Thread(
                    Sub()
                        Dim signaled As Boolean = False
                        Try
                            Dim last As Integer = 0
                            Do
                                Dim count As Integer = store.Read(AddressOf CheckConsistent)
                                If count < last Then Throw New InvalidOperationException("詰め直していないのに数が減った")
                                last = count
                                Interlocked.Increment(readCounts(number))
                                If Not signaled Then
                                    signaled = True
                                    started.Signal()
                                End If
                                ' 書き込みのスレッド（優先度が低い）に順番を回す
                                Thread.Sleep(1)
                            Loop While Volatile.Read(writing) <> 0
                        Catch ex As Exception
                            errors.Enqueue(ex)
                            If Not signaled Then started.Signal()
                        End Try
                    End Sub) With {.IsBackground = True}
                threads.Add(reader)
                reader.Start()
            Next
            Dim middleReads As Boolean = False
            Try
                Assert.IsTrue(started.Wait(Timeout), "読み手がそろった")
                Dim pending As New List(Of Task)()
                For batch As Integer = 0 To 199
                    If batch = 100 Then
                        Await Task.WhenAll(pending)
                        Dim snapshot As Integer() = Enumerable.Range(0, readerCount).Select(Function(i) Volatile.Read(readCounts(i))).ToArray()
                        Dim deadline As DateTime = DateTime.UtcNow + Timeout
                        While DateTime.UtcNow < deadline AndAlso Enumerable.Range(0, readerCount).Any(Function(i) Volatile.Read(readCounts(i)) <= snapshot(i))
                            Await Task.Delay(1)
                        End While
                        middleReads = Enumerable.Range(0, readerCount).All(Function(i) Volatile.Read(readCounts(i)) > snapshot(i))
                    End If
                    Dim number As Integer = batch
                    pending.Add(store.Submit(
                        Sub(index)
                            Dim folder As Integer = index.Add(0, "folder" & number.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.Directory, 0US, 0, 0)
                            For i As Integer = 0 To 99
                                index.Add(folder, "file" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md", EntryFlags.None, 0US, i, 0)
                            Next
                        End Sub))
                Next
                Await Task.WhenAll(pending)
            Finally
                Volatile.Write(writing, 0)
                For Each reader As Thread In threads
                    reader.Join(Timeout)
                Next
                started.Dispose()
            End Try
            Dim failure As Exception = Nothing
            Assert.IsFalse(errors.TryPeek(failure), If(failure Is Nothing, "", failure.ToString()))
            Assert.IsTrue(middleReads, "どの読み手も、書き込みの途中で読めた")
            Assert.AreEqual(1 + 200 * 101, store.Read(Function(index) index.Count))
            Assert.AreEqual(200L, store.Version)
            Assert.IsTrue(store.Read(Function(index) index.FindPath("C:\folder123\file45.md")) > 0)
        End Using
    End Function

    ''' <summary>
    ''' 削除済みがたまると、まとまりの後で詰め直し、番号の対応を知らせる。知らせは書き込みのロックの中で届く（そこでは読めない）。
    ''' 知らせを受けた側の失敗は記録され、ほかの受け手には届く。
    ''' </summary>
    <TestMethod>
    Public Async Function CompactsAfterDeletesAndNotifies() As Task
        Using store As IndexStore = CreateStore()
            Dim maps As New List(Of Integer())()
            Dim readInside As Exception = Nothing
            AddHandler store.Compacted, Sub(sender, e) Throw New InvalidOperationException("受け手の失敗")
            AddHandler store.Compacted,
                Sub(sender, e)
                    maps.Add(e.Map)
                    Try
                        store.Read(Function(index) index.Count)
                    Catch ex As LockRecursionException
                        readInside = ex
                    End Try
                End Sub
            Dim files As New List(Of Integer)()
            Await store.Submit(
                Sub(index)
                    For i As Integer = 0 To 19999
                        files.Add(index.Add(0, "f" & i.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 0US, 0, 0))
                    Next
                End Sub)
            Assert.AreEqual(0, maps.Count)
            Await store.Submit(Sub(index) index.Delete(files.Take(10000)))
            Assert.AreEqual(1, maps.Count, "1/4 を超えたので詰め直した")
            Assert.IsNotNull(readInside, "知らせの中では読めない")
            Assert.AreEqual(-1, maps(0)(files(0)))
            Assert.AreEqual(10001, store.Read(Function(index) index.Count))
            Assert.AreEqual(0, store.Read(Function(index) index.DeletedCount))
            Assert.AreEqual(maps(0)(files(19999)), store.Read(Function(index) index.FindPath("C:\f19999")))
        End Using
    End Function

    ''' <summary>まとまりの例外はその Task に入り、書き込みのスレッドは続ける。列は先に入れた順に適用する。</summary>
    <TestMethod>
    Public Async Function FailedBatchFaultsOnlyItsTaskInOrder() As Task
        Using store As IndexStore = CreateStore()
            Dim order As New List(Of Integer)()
            Dim first As Task = store.Submit(Sub(index) order.Add(1))
            Dim failed As Task = store.Submit(Sub(index) Throw New InvalidOperationException("失敗"))
            Dim third As Task = store.Submit(Sub(index) order.Add(3))
            Dim ex As InvalidOperationException = Await Assert.ThrowsExactlyAsync(Of InvalidOperationException)(Function() failed)
            Assert.AreEqual("失敗", ex.Message)
            Await Task.WhenAll(first, third)
            CollectionAssert.AreEqual({1, 3}, order)
            Await store.Submit(Sub(index) index.Add(0, "after.md", EntryFlags.None, 0US, 0, 0))
            Assert.AreEqual(2, store.Read(Function(index) index.Count))
            Assert.AreEqual(4L, store.Version, "失敗したまとまりも数える")
            Assert.ThrowsExactly(Of ArgumentNullException)(Sub() store.Submit(Nothing))
        End Using
    End Function

    ''' <summary>
    ''' 長い読み取り（<see cref="IndexStore.ReadLong"/>）の間に書き込みが待っても、後から来た読み取り（検索）は待たされない。
    ''' 書き込みは、長い読み取りが終わってから進む（B-IX-11）。
    ''' </summary>
    <TestMethod>
    Public Async Function LongReadDoesNotBlockLaterReadersBehindWaitingWriter() As Task
        Using store As IndexStore = CreateStore()
            Dim inLong As New ManualResetEventSlim(False)
            Dim finishLong As New ManualResetEventSlim(False)
            Dim longRead As Task(Of Integer) = Task.Run(
                Function()
                    Return store.ReadLong(
                        Function(index)
                            inLong.Set()
                            finishLong.Wait()
                            Return index.Count
                        End Function)
                End Function)
            ' 失敗したときも、長い読み取りを終わらせる（Dispose が書き込みのスレッドを待って固まらないように）
            Try
                Assert.IsTrue(inLong.Wait(Timeout))
                Dim write As Task = store.Submit(Sub(index) index.Add(0, "late.md", EntryFlags.None, 0US, 0, 0))
                ' 否定の確認（まだ起きていないこと）
                Await Task.Delay(200)
                Assert.IsFalse(write.IsCompleted, "長い読み取りの間、書き込みは進まない")
                ' 書き込みが待っていても、ふつうの読み取りはすぐ通る
                Dim quick As Task(Of Integer) = Task.Run(Function() store.Read(Function(index) index.Count))
                Assert.IsTrue(quick.Wait(TimeSpan.FromSeconds(5)), "書き込みの後ろで待たされた")
                Assert.AreEqual(1, quick.Result)
                finishLong.Set()
                Assert.AreEqual(1, Await longRead, "長い読み取りは、書き込みの前の索引を見る")
                Await write
                Assert.AreEqual(2, store.Read(Function(index) index.Count))
                ' 失敗しても門は開く
                Dim failing As Func(Of NameIndex, Integer) =
                    Function(index)
                        Throw New InvalidOperationException("失敗")
                    End Function
                Assert.ThrowsExactly(Of InvalidOperationException)(Sub() store.ReadLong(failing))
                Await store.Submit(Sub(index) index.Add(0, "after.md", EntryFlags.None, 0US, 0, 0))
            Finally
                finishLong.Set()
            End Try
            inLong.Dispose()
            finishLong.Dispose()
        End Using
    End Function

    ''' <summary>中身が変わらなかったまとまり（同じ値の更新・すでに削除済みの削除）では ContentVersion を進めない。足す・消す・書き換えると進む（B-IX-11）。</summary>
    <TestMethod>
    Public Async Function ContentVersionCountsOnlyRealChanges() As Task
        Using store As IndexStore = CreateStore()
            Dim file As Integer = 0
            Await store.Submit(Sub(index) file = index.Add(0, "a.md", EntryFlags.None, 0US, 10, 5))
            Dim afterAdd As Long = store.ContentVersion
            Dim versionAfterAdd As Long = store.Version
            Await store.Submit(Sub(index) index.Update(file, EntryFlags.None, 10, 5))
            Await store.Submit(Sub(index) index.Count.ToString())
            Assert.AreEqual(afterAdd, store.ContentVersion, "同じ値の更新では進まない")
            Assert.IsTrue(store.Version > versionAfterAdd, "まとまりの数は進む")
            Await store.Submit(Sub(index) index.Update(file, EntryFlags.None, 11, 5))
            Assert.AreEqual(afterAdd + 1, store.ContentVersion)
            Await store.Submit(Sub(index) index.Delete(file))
            Assert.AreEqual(afterAdd + 2, store.ContentVersion)
            Await store.Submit(Sub(index) index.Delete(file))
            Assert.AreEqual(afterAdd + 2, store.ContentVersion, "すでに削除済みなら進まない")
        End Using
    End Function

    ''' <summary>列が上限まで満ちると入れる側は待ち、取り消せる。空けば入る。</summary>
    <TestMethod>
    Public Async Function SubmitWaitsWhenQueueIsFull() As Task
        Using store As IndexStore = CreateStore()
            Dim gate As New ManualResetEventSlim(False)
            Dim entered As New ManualResetEventSlim(False)
            Dim blocker As Task = store.Submit(
                Sub(index)
                    entered.Set()
                    gate.Wait()
                End Sub)
            Assert.IsTrue(entered.Wait(Timeout))
            Dim queued As New List(Of Task)()
            For i As Integer = 1 To IndexStore.QueueCapacity
                queued.Add(store.Submit(Sub(index) index.Count.ToString()))
            Next
            Using cancel As New CancellationTokenSource(TimeSpan.FromMilliseconds(200))
                Assert.ThrowsExactly(Of OperationCanceledException)(Sub() store.Submit(Sub(index) index.Count.ToString(), cancel.Token), "満ちているので待ち、取り消された")
            End Using
            Dim waiting As Task = Task.Run(Function() store.Submit(Sub(index) index.Add(0, "late.md", EntryFlags.None, 0US, 0, 0)))
            ' 否定の確認（まだ起きていないこと）
            Await Task.Delay(100)
            Assert.IsFalse(waiting.IsCompleted, "満ちている間は入れる側が待つ")
            gate.Set()
            Await Task.WhenAll(queued)
            Await blocker
            Await waiting
            Assert.IsTrue(store.Read(Function(index) index.FindPath("C:\late.md")) > 0)
            gate.Dispose()
            entered.Dispose()
        End Using
    End Function

    ''' <summary>索引が使えなくなったら知らせ、以後の読み書きを拒む。列に残っていたまとまりは適用しない。</summary>
    <TestMethod>
    Public Async Function CorruptedIndexRejectsFurtherUse() As Task
        Using store As IndexStore = CreateStore()
            Dim notified As New ManualResetEventSlim(False)
            AddHandler store.Corrupted, Sub(sender, e) notified.Set()
            Dim gate As New ManualResetEventSlim(False)
            Dim breaking As Task = store.Submit(
                Sub(index)
                    gate.Wait()
                    index.MarkCorrupted()
                End Sub)
            Dim afterwards As Task = store.Submit(Sub(index) index.Add(0, "never.md", EntryFlags.None, 0US, 0, 0))
            gate.Set()
            Await breaking
            Await Assert.ThrowsExactlyAsync(Of InvalidOperationException)(Function() afterwards)
            Assert.IsTrue(notified.Wait(Timeout))
            Assert.IsTrue(store.IsCorrupted)
            Assert.ThrowsExactly(Of InvalidOperationException)(Sub() store.Read(Function(index) index.Count))
            Assert.ThrowsExactly(Of InvalidOperationException)(Sub() store.Submit(Sub(index) index.Count.ToString()))
            gate.Dispose()
            notified.Dispose()
        End Using
    End Function

    ''' <summary>使えなくなった索引は、<see cref="IndexStore.ResetCorrupted"/> で空の索引に差し替えると、また読み書きできる。使えるうちは何もしない。</summary>
    <TestMethod>
    Public Async Function ResetCorruptedMakesStoreUsableAgain() As Task
        Using store As IndexStore = CreateStore()
            Assert.IsFalse(store.ResetCorrupted(), "使えるうちは差し替えない")
            Assert.AreEqual(1, store.Read(Function(index) index.Count))
            Dim notified As New ManualResetEventSlim(False)
            AddHandler store.Corrupted, Sub(sender, e) notified.Set()
            Await store.Submit(Sub(index) index.MarkCorrupted())
            Assert.IsTrue(notified.Wait(Timeout))
            Dim version As Long = store.Version
            Assert.IsTrue(store.ResetCorrupted())
            Assert.IsFalse(store.IsCorrupted)
            Assert.IsTrue(store.Version > version)
            Assert.AreEqual(0, store.Read(Function(index) index.Count))
            Await store.Submit(Sub(index) index.Add(-1, "C:\other", EntryFlags.Directory, 1US, 0, 0))
            Assert.AreEqual(1, store.Read(Function(index) index.Count))
            notified.Dispose()
        End Using
    End Function

    ''' <summary>
    ''' 破棄すると、残っているまとまりを適用し終えてから止まり、以後は受け付けない。読み取りの途中に破棄しても、読み取りはそのまま終わる。
    ''' 書き込みのスレッドの中からの破棄・まとまりの追加は拒む。
    ''' </summary>
    <TestMethod>
    Public Async Function DisposeDrainsPendingBatches() As Task
        Dim store As IndexStore = CreateStore()
        ' 先に読み取りを始めて、読み取りのロックを持たせておく（書き込みはこれが終わるまで待つ）
        Dim reading As New ManualResetEventSlim(False)
        Dim release As New ManualResetEventSlim(False)
        Dim reader As Task(Of Integer) = Task.Run(
            Function()
                Return store.Read(
                    Function(index)
                        reading.Set()
                        release.Wait()
                        Return 42
                    End Function)
            End Function)
        Assert.IsTrue(reading.Wait(Timeout))
        Dim insideErrors As New ConcurrentQueue(Of Exception)()
        Dim tasks As New List(Of Task) From {store.Submit(
            Sub(index)
                Try
                    store.Dispose()
                Catch ex As InvalidOperationException
                    insideErrors.Enqueue(ex)
                End Try
                Try
                    store.Submit(Sub(other) other.Count.ToString())
                Catch ex As InvalidOperationException
                    insideErrors.Enqueue(ex)
                End Try
            End Sub)}
        For i As Integer = 0 To 9
            Dim number As Integer = i
            tasks.Add(store.Submit(Sub(index) index.Add(0, "p" & number.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 0US, 0, 0)))
        Next
        ' 読み取りの途中で破棄を始め、その後で読み取りを終わらせる
        Dim disposing As Task = Task.Run(Sub() store.Dispose())
        ' 破棄が読み取りの終わりを待ち始めるための余裕（観測できる条件がない。待ちが短くても長くても表明は同じ結果になる）
        Await Task.Delay(50)
        release.Set()
        Assert.AreEqual(42, Await reader)
        Await disposing
        Assert.AreEqual(2, insideErrors.Count, "書き込みのスレッドの中からの破棄と追加は拒む")
        Assert.IsTrue(tasks.All(Function(task) task.Status = TaskStatus.RanToCompletion))
        Assert.ThrowsExactly(Of ObjectDisposedException)(Sub() store.Submit(Sub(index) index.Count.ToString()))
        Assert.ThrowsExactly(Of ObjectDisposedException)(Sub() store.Read(Function(index) index.Count))
        store.Dispose()
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                Dim unused As New IndexStore(Nothing)
            End Sub)
        reading.Dispose()
        release.Dispose()
    End Function

End Class
