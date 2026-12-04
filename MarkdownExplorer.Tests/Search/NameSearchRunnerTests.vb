Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class NameSearchRunnerTests

    Private Const WaitMilliseconds As Integer = 10000

    Private Shared Function CreateStore() As IndexStore
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        For Each name As String In {"spec.md", "readme.md", "notes.txt"}
            index.Add(docs, name, EntryFlags.None, 0US, 0, 0)
        Next
        Return New IndexStore(index)
    End Function

    Private Shared Function Paths(index As NameIndex, result As NameSearchResult) As String()
        Return result.Hits.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>検索は読み取りのロックの中で走り、結果を表示用の形にして返す（M1-71）。</summary>
    <TestMethod>
    Public Sub ReturnsProjectedResults()
        Using store As IndexStore = CreateStore(), runner As New NameSearchRunner(store)
            Dim found As Task(Of String()) = runner.Start(SearchQuery.Parse("md"), Nothing, AddressOf Paths)
            Assert.IsTrue(found.Wait(WaitMilliseconds))
            CollectionAssert.AreEqual({"D:\docs\spec.md", "D:\docs\readme.md"}, found.Result)
            Dim folders As Task(Of String()) = runner.Start(SearchQuery.Parse("d"), New SearchOptions With {.Mode = SearchMode.Folders}, AddressOf Paths)
            Assert.IsTrue(folders.Wait(WaitMilliseconds))
            CollectionAssert.AreEqual({"D:\", "D:\docs"}, folders.Result)
        End Using
    End Sub

    ''' <summary>
    ''' 新しい検索を始めると、前の検索を取り消す（入力のたびに検索し直す。02 §3.1）。取り消した検索は、結果を表示用の形にし終えていても返さない。
    ''' </summary>
    <TestMethod>
    Public Sub NewSearchCancelsPrevious()
        Using store As IndexStore = CreateStore(), runner As New NameSearchRunner(store),
              started As New ManualResetEventSlim(False), release As New ManualResetEventSlim(False)
            Dim first As Task(Of String()) = runner.Start(SearchQuery.Parse("md"), Nothing,
                Function(index As NameIndex, result As NameSearchResult) As String()
                    started.Set()
                    release.Wait(WaitMilliseconds)
                    Return Paths(index, result)
                End Function)
            Assert.IsTrue(started.Wait(WaitMilliseconds))
            Dim second As Task(Of String()) = runner.Start(SearchQuery.Parse("txt"), Nothing, AddressOf Paths)
            Assert.IsTrue(second.Wait(WaitMilliseconds), "前の検索が読み取りのロックを持っていても、次の検索は走る")
            CollectionAssert.AreEqual({"D:\docs\notes.txt"}, second.Result)
            release.Set()
            Assert.IsTrue(WaitIgnoringCancellation(first))
            Assert.IsTrue(first.IsCanceled, "取り消した検索は結果を返さない")
            Assert.IsFalse(runner.IsCurrent(first))
            Assert.IsTrue(runner.IsCurrent(second), "結果を返し終えても、次の検索を始めるまでは今の検索")
        End Using
    End Sub

    ''' <summary>
    ''' 取り消しが間に合わず結果を返し終えた検索も、次の検索を始めるか Cancel を呼べば「今の検索」ではなくなる（受け取る側が IsCurrent で捨てる）。
    ''' </summary>
    <TestMethod>
    Public Sub CompletedSearchIsNotCurrentAfterCancel()
        Using store As IndexStore = CreateStore(), runner As New NameSearchRunner(store)
            Dim done As Task(Of String()) = runner.Start(SearchQuery.Parse("md"), Nothing, AddressOf Paths)
            Assert.IsTrue(done.Wait(WaitMilliseconds))
            Assert.IsTrue(runner.IsCurrent(done))
            runner.Cancel()
            Assert.IsFalse(runner.IsCurrent(done), "結果は返し終えているが、使わない")
            Assert.AreEqual(2, done.Result.Length)
            Dim next1 As Task(Of String()) = runner.Start(SearchQuery.Parse("txt"), Nothing, AddressOf Paths)
            Dim next2 As Task(Of String()) = runner.Start(SearchQuery.Parse("spec"), Nothing, AddressOf Paths)
            WaitIgnoringCancellation(next1)
            Assert.IsTrue(next2.Wait(WaitMilliseconds))
            Assert.IsFalse(runner.IsCurrent(next1))
            Assert.IsTrue(runner.IsCurrent(next2))
            Assert.IsFalse(runner.IsCurrent(Nothing))
            Dim invalid As Task(Of String()) = runner.Start(SearchQuery.Parse("md"), New SearchOptions With {.MaxDegreeOfParallelism = 0}, AddressOf Paths)
            Dim caught As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() invalid.Wait(WaitMilliseconds))
            Assert.IsInstanceOfType(Of ArgumentOutOfRangeException)(caught.InnerException, "並列度の 0 は使えない（Task に入る）")
        End Using
    End Sub

    ''' <summary>Cancel で今の検索を取り消す。破棄すると今の検索を取り消し、以後は受け付けない。検索の例外は Task に入る。</summary>
    <TestMethod>
    Public Sub CancelsAndDisposes()
        Using store As IndexStore = CreateStore(), release As New ManualResetEventSlim(False)
            Dim runner As New NameSearchRunner(store)
            Dim blocked As Task(Of Integer) = runner.Start(SearchQuery.Parse("md"), Nothing,
                Function(index As NameIndex, result As NameSearchResult) As Integer
                    release.Wait(WaitMilliseconds)
                    Return result.Hits.Count
                End Function)
            runner.Cancel()
            release.Set()
            Assert.IsTrue(WaitIgnoringCancellation(blocked))
            Assert.IsTrue(blocked.IsCanceled)
            runner.Cancel()

            Dim failed As Task(Of Integer) = runner.Start(SearchQuery.Parse("re:(a"), Nothing, Function(index, result) result.Hits.Count)
            Dim caught As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() failed.Wait(WaitMilliseconds))
            Assert.IsInstanceOfType(Of SearchPatternException)(caught.InnerException, "正しくない正規表現")

            release.Reset()
            Dim running As Task(Of Integer) = runner.Start(SearchQuery.Parse("md"), Nothing,
                Function(index As NameIndex, result As NameSearchResult) As Integer
                    release.Wait(WaitMilliseconds)
                    Return result.Hits.Count
                End Function)
            runner.Dispose()
            release.Set()
            Assert.IsTrue(WaitIgnoringCancellation(running))
            Assert.IsTrue(running.IsCanceled)
            Assert.ThrowsExactly(Of ObjectDisposedException)(Function() runner.Start(SearchQuery.Parse("md"), Nothing, Function(index, result) 0))
            runner.Dispose()
        End Using
    End Sub

    ''' <summary>task の終わりを待つ（取り消し・例外は投げない）。時間内に終われば True。</summary>
    Private Shared Function WaitIgnoringCancellation(task As Task) As Boolean
        Try
            Return task.Wait(WaitMilliseconds)
        Catch ex As AggregateException
            Return True
        End Try
    End Function

End Class
