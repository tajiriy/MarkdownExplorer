Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FileChangeQueueTests

    ''' <summary>入れた順に取り出す。取り出したら空になる（04 §4.4、M1-51）。</summary>
    <TestMethod>
    Public Sub TakesAllInOrder()
        Dim queue As New FileChangeQueue()
        Dim factory As New FakeFileWatcherFactory()
        Dim watcher As FakeFileWatcher = DirectCast(factory.Watch("C:\data", queue), FakeFileWatcher)
        watcher.RaiseCreated("C:\data\a.md")
        watcher.RaiseChanged("C:\data\a.md")
        watcher.RaiseRenamed("C:\data\a.md", "C:\data\b.md")
        watcher.RaiseDeleted("C:\data\b.md")
        Assert.AreEqual(4, queue.Count)

        Dim taken As List(Of FileChange) = queue.TakeAll()
        CollectionAssert.AreEqual({FileChangeKind.Created, FileChangeKind.Changed, FileChangeKind.Renamed, FileChangeKind.Deleted}, taken.Select(Function(change) change.Kind).ToArray())
        Assert.AreEqual("C:\data\b.md", taken(2).Path)
        Assert.AreEqual("C:\data\a.md", taken(2).OldPath)
        Assert.IsTrue(taken.All(Function(change) change.Source Is watcher))
        Assert.AreEqual(0, queue.Count)
        Assert.AreEqual(0, queue.TakeAll().Count)
    End Sub

    ''' <summary>複数のスレッドから同時に入れても、取りこぼさない。</summary>
    <TestMethod>
    Public Sub AcceptsConcurrentPosts()
        Dim queue As New FileChangeQueue()
        Dim factory As New FakeFileWatcherFactory()
        Dim watchers As FakeFileWatcher() = Enumerable.Range(0, 4).Select(Function(i) DirectCast(factory.Watch("C:\r" & i.ToString(Globalization.CultureInfo.InvariantCulture), queue), FakeFileWatcher)).ToArray()
        Dim taken As New List(Of FileChange)()
        Dim posting As Task = Task.WhenAll(watchers.Select(
            Function(watcher) Task.Run(
                Sub()
                    For i As Integer = 0 To 9999
                        watcher.RaiseChanged(watcher.Path & "\f" & i.ToString(Globalization.CultureInfo.InvariantCulture))
                    Next
                End Sub)))
        ' 入れている間にも取り出す
        While Not posting.IsCompleted
            taken.AddRange(queue.TakeAll())
        End While
        posting.Wait()
        taken.AddRange(queue.TakeAll())
        Assert.AreEqual(40000, taken.Count)
        For Each watcher As FakeFileWatcher In watchers
            ' 同じ監視の変更は、入れた順のまま
            Dim own As String() = taken.Where(Function(change) change.Source Is watcher).Select(Function(change) change.Path).ToArray()
            CollectionAssert.AreEqual(Enumerable.Range(0, 10000).Select(Function(i) watcher.Path & "\f" & i.ToString(Globalization.CultureInfo.InvariantCulture)).ToArray(), own)
        Next
        Assert.AreEqual(0, queue.Count)
    End Sub

    ''' <summary>
    ''' 上限を超えた変更は捨て、取り出すときに、あふれた監視ごとに 1 件のエラー（バッファあふれ）を付ける。あふれの印は、知らせたら消える。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsOverflowOncePerWatcher()
        Dim queue As New FileChangeQueue(3)
        Dim factory As New FakeFileWatcherFactory()
        Dim first As FakeFileWatcher = DirectCast(factory.Watch("C:\a", queue), FakeFileWatcher)
        Dim second As FakeFileWatcher = DirectCast(factory.Watch("D:\b", queue), FakeFileWatcher)
        Dim third As FakeFileWatcher = DirectCast(factory.Watch("E:\c", queue), FakeFileWatcher)
        first.RaiseCreated("C:\a\1")
        second.RaiseCreated("D:\b\1")
        third.RaiseCreated("E:\c\1")
        first.RaiseCreated("C:\a\2")
        first.RaiseCreated("C:\a\3")
        second.RaiseCreated("D:\b\2")
        Assert.AreEqual(3, queue.Count)

        Dim taken As List(Of FileChange) = queue.TakeAll()
        CollectionAssert.AreEqual({"C:\a\1", "D:\b\1", "E:\c\1"}, taken.Take(3).Select(Function(change) change.Path).ToArray())
        Dim errors As List(Of FileChange) = taken.Skip(3).ToList()
        Assert.AreEqual(2, errors.Count)
        Assert.IsTrue(errors.All(Function(change) change.Kind = FileChangeKind.Error AndAlso TypeOf change.Failure Is InternalBufferOverflowException))
        CollectionAssert.AreEquivalent({"C:\a", "D:\b"}, errors.Select(Function(change) change.Path).ToArray())
        CollectionAssert.AreEquivalent(New IFileWatcher() {first, second}, errors.Select(Function(change) change.Source).ToArray())

        ' 空いたら、また入る。印は消えている
        first.RaiseCreated("C:\a\4")
        CollectionAssert.AreEqual({"C:\a\4"}, queue.TakeAll().Select(Function(change) change.Path).ToArray())
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() New FileChangeQueue(0))
    End Sub

    ''' <summary>満杯でも、切断などのエラーは「あふれた」に置き換えずにそのまま入れる（監視が止まったことを伝えるため）。</summary>
    <TestMethod>
    Public Sub KeepsErrorsWhenFull()
        Dim queue As New FileChangeQueue(1)
        Dim factory As New FakeFileWatcherFactory()
        Dim watcher As FakeFileWatcher = DirectCast(factory.Watch("\\nas\share", queue), FakeFileWatcher)
        watcher.RaiseCreated("\\nas\share\a.md")
        Dim disconnected As New IOException("切断")
        watcher.RaiseFailure(disconnected)
        Assert.AreEqual(2, queue.Count)

        Dim taken As List(Of FileChange) = queue.TakeAll()
        Assert.AreEqual(2, taken.Count, "あふれていないので、あふれのエラーは付かない")
        Assert.AreEqual(FileChangeKind.Created, taken(0).Kind)
        Assert.AreEqual(FileChangeKind.Error, taken(1).Kind)
        Assert.AreSame(disconnected, taken(1).Failure)
        Assert.AreEqual(0, queue.Count)
    End Sub

    ''' <summary>偽の監視は、本物と同じく、止まった・破棄した後の変更を入れない。監視できないフォルダは例外にできる（M1-52 以降のテストで使う）。</summary>
    <TestMethod>
    Public Sub FakeWatcherFollowsContract()
        Dim queue As New FileChangeQueue()
        Dim factory As New FakeFileWatcherFactory()
        factory.FailFor("\\nas\share") = New IOException("切断")
        Assert.ThrowsExactly(Of IOException)(Sub() factory.Watch("\\nas\share", queue))

        Dim watcher As FakeFileWatcher = DirectCast(factory.Watch("C:\data", queue), FakeFileWatcher)
        Assert.IsTrue(watcher.IsActive)
        watcher.RaiseOverflow()
        Assert.IsTrue(watcher.IsActive, "あふれても監視は続く")
        watcher.RaiseFailure(New IOException("切断"))
        Assert.IsFalse(watcher.IsActive, "切断などでは止まる")
        watcher.RaiseCreated("C:\data\a.md")
        Dim taken As List(Of FileChange) = queue.TakeAll()
        CollectionAssert.AreEqual({FileChangeKind.Error, FileChangeKind.Error}, taken.Select(Function(change) change.Kind).ToArray())
        Assert.AreEqual("C:\data", taken(1).Path)

        Dim other As IFileWatcher = factory.Watch("D:\docs", queue)
        Assert.AreSame(other, factory.Find("d:\DOCS"))
        other.Dispose()
        Assert.IsFalse(other.IsActive)
        Assert.IsNull(factory.Find("D:\docs"))
        DirectCast(other, FakeFileWatcher).RaiseCreated("D:\docs\a.md")
        Assert.AreEqual(0, queue.Count)
    End Sub

End Class
