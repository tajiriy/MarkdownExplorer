Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class WatchedDirectoryEnumeratorTests

    ''' <summary>時間切れを見るところの時間（止まらない部分の手間〔作業スレッドの起動など〕より十分長く、テストを遅くしない程度）。</summary>
    Private Shared ReadOnly ShortTimeout As TimeSpan = TimeSpan.FromMilliseconds(500)

    ''' <summary>項目を 1 件ずつ、間を空けて返す。HangAfter 件を返した後は、放すまで止まる（-1 なら止まらない）。</summary>
    Private NotInheritable Class SlowEnumerator
        Implements IDirectoryEnumerator

        Public ReadOnly Release As New ManualResetEventSlim(False)
        Public Property Count As Integer = 5
        Public Property Delay As TimeSpan = TimeSpan.Zero
        Public Property HangAfter As Integer = -1
        Public Property Failure As Exception

        Public Iterator Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
            For i As Integer = 0 To Count - 1
                If i = HangAfter Then Release.Wait(TimeSpan.FromSeconds(30))
                If Delay > TimeSpan.Zero Then Thread.Sleep(Delay)
                If Failure IsNot Nothing AndAlso i = 2 Then Throw Failure
                Yield New FileEntry("f" & i.ToString(Globalization.CultureInfo.InvariantCulture), FileAttributes.Archive, i, DateTime.UtcNow)
            Next
        End Function

    End Class

    ''' <summary>大きなフォルダを想定して、項目をたくさん返す。</summary>
    Private NotInheritable Class ManyEnumerator
        Implements IDirectoryEnumerator

        Public Property Count As Integer

        Public Iterator Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
            Dim modified As DateTime = DateTime.UtcNow
            For i As Integer = 0 To Count - 1
                Yield New FileEntry("f" & i.ToString(Globalization.CultureInfo.InvariantCulture), FileAttributes.Archive, i, modified)
            Next
        End Function

    End Class

    ''' <summary>
    ''' 項目はそのまま（まとまりの境目をまたいでも順を保って）、中の例外は、それまでの項目の後に型を保って渡す。作業スレッドは使い回す
    ''' （02 §2.7、M1-50）。
    ''' </summary>
    <TestMethod>
    Public Sub PassesEntriesAndFailuresThrough()
        Dim inner As New SlowEnumerator()
        Using watched As New WatchedDirectoryEnumerator(inner, TimeSpan.FromSeconds(10))
            CollectionAssert.AreEqual({"f0", "f1", "f2", "f3", "f4"}, watched.Enumerate("C:\x", CancellationToken.None).Select(Function(entry) entry.Name).ToArray())
            CollectionAssert.AreEqual({"f0", "f1", "f2", "f3", "f4"}, watched.Enumerate("C:\y", CancellationToken.None).Select(Function(entry) entry.Name).ToArray())
            inner.Failure = New UnauthorizedAccessException("拒否")
            Dim seen As New List(Of String)()
            Assert.ThrowsExactly(Of UnauthorizedAccessException)(
                Sub()
                    For Each entry As FileEntry In watched.Enumerate("C:\z", CancellationToken.None)
                        seen.Add(entry.Name)
                    Next
                End Sub)
            CollectionAssert.AreEqual({"f0", "f1"}, seen)
            ' 途中でやめても、次の列挙はできる
            inner.Failure = Nothing
            Assert.AreEqual("f0", watched.Enumerate("C:\a", CancellationToken.None).First().Name)
            Assert.AreEqual(5, watched.Enumerate("C:\b", CancellationToken.None).Count())
        End Using

        Dim many As New ManyEnumerator() With {.Count = WatchedDirectoryEnumerator.ChunkSize * 3 + 7}
        Using watched As New WatchedDirectoryEnumerator(many, TimeSpan.FromSeconds(10))
            Dim names As String() = watched.Enumerate("C:\many", CancellationToken.None).Select(Function(entry) entry.Name).ToArray()
            CollectionAssert.AreEqual(many.Enumerate("C:\many", CancellationToken.None).Select(Function(entry) entry.Name).ToArray(), names)
        End Using
        ' 破棄した後は、呼んだ時点で断る
        Dim disposed As New WatchedDirectoryEnumerator(inner)
        disposed.Dispose()
        Assert.ThrowsExactly(Of ObjectDisposedException)(Sub() disposed.Enumerate("C:\x", CancellationToken.None))
    End Sub

    ''' <summary>次の項目が時間内に届かなければ時間切れ。少しずつ届いていれば、全体が時間より長くても止めない。</summary>
    <TestMethod>
    Public Sub TimesOutOnlyWhenNoProgress()
        Dim steady As New SlowEnumerator() With {.Count = 12, .Delay = TimeSpan.FromMilliseconds(100)}
        Using watched As New WatchedDirectoryEnumerator(steady, TimeSpan.FromSeconds(1))
            Assert.AreEqual(12, watched.Enumerate("C:\slow", CancellationToken.None).Count(), "全体は 1.2 秒だが、1 件ずつは 100 ms")
        End Using

        Dim hanging As New SlowEnumerator() With {.HangAfter = 2}
        Try
            Using watched As New WatchedDirectoryEnumerator(hanging, ShortTimeout)
                Dim seen As New List(Of String)()
                Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
                Dim thrown As EnumerationTimeoutException = Assert.ThrowsExactly(Of EnumerationTimeoutException)(
                    Sub()
                        For Each entry As FileEntry In watched.Enumerate("\\nas\share", CancellationToken.None)
                            seen.Add(entry.Name)
                        Next
                    End Sub)
                Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "止まった呼び出しを待たない")
                Assert.AreEqual("\\nas\share", thrown.Path)
                ' 止まる前の項目は、まとまりの中に残っていれば渡されない（スキャンはやめるので要らない）
                Assert.IsTrue(seen.Count <= 2)
                ' 止まった作業スレッドは捨てて、次の列挙は新しい作業スレッドで行う
                hanging.HangAfter = -1
                Assert.AreEqual(5, watched.Enumerate("C:\next", CancellationToken.None).Count())
            End Using
        Finally
            hanging.Release.Set()
        End Try
    End Sub

    ''' <summary>取り消したら待たずに返る。止まったままの作業スレッドは使い回さない（次の列挙を、その後ろに並べない）。</summary>
    <TestMethod>
    Public Sub HonorsCancellation()
        Dim hanging As New SlowEnumerator() With {.HangAfter = 0}
        Try
            Using watched As New WatchedDirectoryEnumerator(hanging, TimeSpan.FromSeconds(3))
                Using cancel As New CancellationTokenSource(TimeSpan.FromMilliseconds(100))
                    Assert.ThrowsExactly(Of OperationCanceledException)(Sub() watched.Enumerate("C:\x", cancel.Token).ToList())
                End Using
                hanging.HangAfter = -1
                Assert.AreEqual(5, watched.Enumerate("C:\y", CancellationToken.None).Count(), "前の作業スレッドの後ろに並ぶと、時間切れになる")
            End Using
        Finally
            hanging.Release.Set()
        End Try
    End Sub

    ''' <summary>
    ''' スキャン中に列挙が止まったら、そのフォルダを飛ばすのではなく、ルートを未接続としてやめる（02 §2.7、M1-50）。再スキャンでも最後の削除はしない。
    ''' ルートのフォルダの列挙で止まったら、索引は変えない。
    ''' </summary>
    <TestMethod>
    Public Sub ScannerStopsWhenEnumerationHangs()
        Dim tree As FakeDirectoryEnumerator = New FakeDirectoryEnumerator().
            AddFile("C:\data\a.md", 1).
            AddFile("C:\data\docs\b.md", 2).
            AddFile("C:\data\other\c.md", 3)
        Dim root As IndexRoot = IndexRoot.Create("C:\data", RootKind.Folder)
        Dim rules As RuleSet = RuleSet.Compile(New ExclusionRule() {})
        Using release As New ManualResetEventSlim(False)
            Dim hangAt As String = Nothing
            tree.OnEnumerate =
                Sub(path)
                    If path = Volatile.Read(hangAt) Then release.Wait(TimeSpan.FromSeconds(30))
                End Sub
            Try
                Using watched As New WatchedDirectoryEnumerator(tree, ShortTimeout)
                    Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
                        Dim initial As New RootScanner(tree, rules)
                        initial.Scan(store, root, "C:\data", 0US, CancellationToken.None)
                        Dim before As Integer = store.Read(Function(index) index.Count)
                        Dim scanner As New RootScanner(watched, rules)

                        ' 再スキャン: docs で止まる。消えた項目（a.md）も消さない
                        tree.Remove("C:\data\a.md")
                        Volatile.Write(hangAt, "C:\data\docs")
                        Dim result As RootScanResult = scanner.Rescan(store, root, "C:\data", 0US, CancellationToken.None)
                        Assert.IsTrue(result.TimedOut)
                        Assert.IsTrue(result.RootAvailable)
                        Assert.AreEqual(0, result.RemovedCount, "やめたので、最後の削除はしない")
                        Assert.AreEqual(before, store.Read(Function(index) index.Count))
                        Assert.IsTrue(store.Read(Function(index) index.FindPath("C:\data\a.md")) >= 0)

                        ' ルートのフォルダで止まる
                        Volatile.Write(hangAt, "C:\data")
                        Dim atRoot As RootScanResult = scanner.Rescan(store, root, "C:\data", 0US, CancellationToken.None)
                        Assert.IsTrue(atRoot.TimedOut)
                        Assert.IsFalse(atRoot.RootAvailable)
                        Assert.IsInstanceOfType(Of EnumerationTimeoutException)(atRoot.RootError)
                        Assert.AreEqual(before, store.Read(Function(index) index.Count))
                    End Using
                End Using
            Finally
                release.Set()
            End Try
        End Using
    End Sub

End Class
