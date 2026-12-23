Imports System.Collections.Concurrent
Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ChangeBatcherTests

    ''' <summary>テストの組み立て: ルート、偽の索引（フォルダのフラグ）、偽の監視。</summary>
    Private NotInheritable Class Fixture
        Implements IDisposable

        Public ReadOnly Queue As New FileChangeQueue()
        Public ReadOnly Factory As New FakeFileWatcherFactory()
        Public ReadOnly Folders As New Dictionary(Of String, EntryFlags)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Lookups As New List(Of String)()
        Public ReadOnly Roots As New List(Of IndexRoot)()
        Public ReadOnly Batcher As ChangeBatcher

        Public Sub New(roots As IEnumerable(Of IndexRoot), ParamArray rules As ExclusionRule())
            Me.Roots.AddRange(roots)
            Batcher = New ChangeBatcher(Queue, RootLayout.Create(Me.Roots), RuleSet.Compile(rules),
                                        Function(path)
                                            Lookups.Add(path)
                                            Dim flags As EntryFlags
                                            If Folders.TryGetValue(path, flags) Then Return flags
                                            Return Nothing
                                        End Function,
                                        Sub(batch)
                                        End Sub)
        End Sub

        ''' <summary>索引にフォルダを入れる（flags にフォルダの印を足す）。</summary>
        Public Function Folder(path As String, Optional flags As EntryFlags = EntryFlags.None) As Fixture
            Folders(path) = flags Or EntryFlags.Directory
            Return Me
        End Function

        ''' <summary>root を監視して登録する。</summary>
        Public Function Watch(root As IndexRoot) As FakeFileWatcher
            Dim watcher As FakeFileWatcher = DirectCast(Factory.Watch(root.Path, Queue), FakeFileWatcher)
            Batcher.Register(watcher, root)
            Return watcher
        End Function

        Public Function Process() As String()
            Return Batcher.ProcessPending().Select(Function(change) change.ToString()).ToArray()
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Batcher.Dispose()
        End Sub

    End Class

    Private Shared Function Root(path As String, Optional maxDepth As Integer? = Nothing, Optional includeHidden As Boolean = False) As IndexRoot
        Dim result As IndexRoot = IndexRoot.Create(path, RootKind.Folder)
        result.MaxDepth = maxDepth
        result.IncludeHidden = includeHidden
        Return result
    End Function

    ''' <summary>作成・変更・削除は、パスごとに「合わせ直し」1 件にまとめる（最初に知らされた順）。04 §4.4、M1-51a。</summary>
    <TestMethod>
    Public Sub CoalescesByPath()
        Dim data As IndexRoot = Root("C:\data")
        Using fixture As New Fixture({data})
            fixture.Folder("C:\data\docs")
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            watcher.RaiseCreated("C:\data\docs\a.md")
            watcher.RaiseChanged("C:\data\docs\a.md")
            watcher.RaiseChanged("C:\data\docs")
            watcher.RaiseChanged("C:\data\DOCS\A.md")
            watcher.RaiseDeleted("C:\data\b.md")
            watcher.RaiseCreated("C:\data\docs\a.md")
            CollectionAssert.AreEqual({"Refresh C:\data\docs\a.md", "Refresh C:\data\docs", "Refresh C:\data\b.md"}, fixture.Process())
            Assert.AreEqual(0, fixture.Process().Length, "取り出したら空")
        End Using
    End Sub

    ''' <summary>
    ''' 名前の変更は起きた順に先に渡し、それより前の合わせ直しは、変更後のパスに付け替える。名前を変えたフォルダ（索引にはまだ前の名前で
    ''' 入っている）の中の変更も捨てない。
    ''' </summary>
    <TestMethod>
    Public Sub FallsBackToRescanWhenTooManyRenames()
        Dim data As IndexRoot = Root("C:\data")
        Using fixture As New Fixture({data})
            fixture.Folder("C:\data\old")
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            For i As Integer = 0 To ChangeBatcher.MaxRenamesPerBatch
                watcher.RaiseRenamed("C:\data\old\a" & i.ToString(Globalization.CultureInfo.InvariantCulture), "C:\data\old\b" & i.ToString(Globalization.CultureInfo.InvariantCulture))
            Next
            watcher.RaiseChanged("C:\data\other.md")
            Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Dim result As String() = fixture.Process()
            Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(2), "件数の 2 乗の処理にならない: " & watch.Elapsed.ToString())
            Assert.AreEqual(1, result.Length, "名前の変更が多すぎるまとまりは、細かく扱わない")
            StringAssert.StartsWith(result(0), "WatchError")
        End Using
    End Sub

    <TestMethod>
    Public Sub KeepsRenamesAndMovesEarlierChanges()
        Dim data As IndexRoot = Root("C:\data")
        Using fixture As New Fixture({data})
            fixture.Folder("C:\data\old")
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            watcher.RaiseChanged("C:\data\old\x.md")
            watcher.RaiseChanged("C:\data\old")
            watcher.RaiseChanged("C:\data\other.md")
            watcher.RaiseRenamed("C:\data\old", "C:\data\new")
            watcher.RaiseChanged("C:\data\new\x.md")
            watcher.RaiseRenamed("C:\data\new\x.md", "C:\data\new\y.md")
            watcher.RaiseCreated("C:\data\old")
            CollectionAssert.AreEqual({
                "Rename C:\data\old -> C:\data\new",
                "Rename C:\data\new\x.md -> C:\data\new\y.md",
                "Refresh C:\data\new\y.md",
                "Refresh C:\data\new",
                "Refresh C:\data\other.md",
                "Refresh C:\data\old"}, fixture.Process())
        End Using
    End Sub

    ''' <summary>
    ''' 続けて起きた名前の変更（連続・入れ替え・大文字小文字だけ）も、その時点の名前で判定する。索引は前の名前で引く。名前の変更で空いた名前に
    ''' 新しくできたフォルダ（索引にない）の中の変更は捨てる（フォルダの作成を受けて配下をスキャンする）。
    ''' </summary>
    <TestMethod>
    Public Sub FollowsSuccessiveRenames()
        Dim data As IndexRoot = Root("C:\data")
        Using fixture As New Fixture({data}, New ExclusionRule(ExclusionKind.ExcludeContents, "hide"))
            fixture.Folder("C:\data\a").Folder("C:\data\x").Folder("C:\data\y").Folder("C:\data\Foo").Folder("C:\data\hide", EntryFlags.Hidden)
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            ' 連続: a → b → c。c の中の変更は、索引の a で判定する
            watcher.RaiseRenamed("C:\data\a", "C:\data\b")
            watcher.RaiseRenamed("C:\data\b", "C:\data\c")
            watcher.RaiseChanged("C:\data\c\1.md")
            ' 入れ替え: x と y を t を介して入れ替える
            watcher.RaiseRenamed("C:\data\x", "C:\data\t")
            watcher.RaiseRenamed("C:\data\y", "C:\data\x")
            watcher.RaiseRenamed("C:\data\t", "C:\data\y")
            watcher.RaiseChanged("C:\data\x\2.md")
            ' 大文字小文字だけ
            watcher.RaiseChanged("C:\data\Foo\3.md")
            watcher.RaiseRenamed("C:\data\Foo", "C:\data\foo")
            ' 空いた名前に新しいフォルダ a ができた。その中の変更は捨てる
            watcher.RaiseCreated("C:\data\a")
            watcher.RaiseCreated("C:\data\a\new.md")
            CollectionAssert.AreEqual({
                "Rename C:\data\a -> C:\data\b",
                "Rename C:\data\b -> C:\data\c",
                "Rename C:\data\x -> C:\data\t",
                "Rename C:\data\y -> C:\data\x",
                "Rename C:\data\t -> C:\data\y",
                "Rename C:\data\Foo -> C:\data\foo",
                "Refresh C:\data\c\1.md",
                "Refresh C:\data\x\2.md",
                "Refresh C:\data\foo\3.md",
                "Refresh C:\data\a"}, fixture.Process())
            ' 入れ替えた後の x は、索引の y（隠しでない）で判定している
            Assert.IsTrue(fixture.Lookups.Contains("C:\data\y"))
        End Using
    End Sub

    ''' <summary>
    ''' 判定が変わって合わせ直しに分けた名前の変更も、後の名前の変更（親のフォルダの名前の変更など）で付け替える。
    ''' </summary>
    <TestMethod>
    Public Sub MovesSplitRenamesWithLaterRenames()
        Dim data As IndexRoot = Root("C:\data")
        Using fixture As New Fixture({data}, New ExclusionRule(ExclusionKind.Exclude, "*.tmp"))
            fixture.Folder("C:\data\a")
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            watcher.RaiseRenamed("C:\data\a\y.md", "C:\data\a\y.tmp")
            watcher.RaiseRenamed("C:\data\a", "C:\data\c")
            CollectionAssert.AreEqual({"Rename C:\data\a -> C:\data\c", "Refresh C:\data\c\y.md"}, fixture.Process())
        End Using
    End Sub

    ''' <summary>除外ルール（完全除外・中身を除外・階層制限）に該当するものを捨てる。親の子の扱いを渡す。</summary>
    <TestMethod>
    Public Sub DropsExcludedPaths()
        Dim data As IndexRoot = Root("C:\data")
        Dim shallow As IndexRoot = Root("D:\shallow", maxDepth:=1)
        Using fixture As New Fixture({data, shallow},
                                     New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules"),
                                     New ExclusionRule(ExclusionKind.Exclude, "*.tmp"),
                                     New ExclusionRule(ExclusionKind.DepthLimit, "C:\data\deep", 1))
            fixture.Folder("C:\data\app").Folder("C:\data\app\node_modules").Folder("C:\data\deep").Folder("C:\data\deep\one").Folder("D:\shallow\sub")
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            watcher.RaiseCreated("C:\data\app\node_modules")
            watcher.RaiseCreated("C:\data\app\node_modules\lib\index.js")
            watcher.RaiseCreated("C:\data\app\a.tmp")
            watcher.RaiseCreated("C:\data\deep\one\b.md")
            watcher.RaiseCreated("C:\data\deep\c.md")
            Dim other As FakeFileWatcher = fixture.Watch(shallow)
            other.RaiseCreated("D:\shallow\top.md")
            other.RaiseCreated("D:\shallow\sub\below.md")
            Dim changes As List(Of PendingChange) = fixture.Batcher.ProcessPending()
            CollectionAssert.AreEqual({"Refresh C:\data\app\node_modules", "Refresh C:\data\deep\c.md", "Refresh D:\shallow\top.md"},
                                      changes.Select(Function(change) change.ToString()).ToArray())
            Assert.AreSame(data, changes(0).Root)
            Assert.AreEqual(ChildMode.IncludeAll, changes(0).ParentPolicy.Mode)
            Assert.AreEqual(ChildMode.Limited, changes(1).ParentPolicy.Mode)
            Assert.AreEqual(1, changes(1).ParentPolicy.Remaining)
            Assert.AreSame(shallow, changes(2).Root)
            Assert.AreEqual(1, changes(2).ParentPolicy.Remaining)
        End Using
    End Sub

    ''' <summary>
    ''' 途中のフォルダの隠し・システムの属性は索引から引く。隠しのフォルダの配下は捨てる（ルートが隠しを含めるなら捨てない）。途中のフォルダが
    ''' 索引にないなら捨てる。索引を引くのは、まとまりの中で途中のフォルダ 1 つにつき 1 回。
    ''' </summary>
    <TestMethod>
    Public Sub UsesIndexForAncestors()
        Dim data As IndexRoot = Root("C:\data")
        Dim open As IndexRoot = Root("D:\open", includeHidden:=True)
        Using fixture As New Fixture({data, open}, New ExclusionRule(ExclusionKind.Exception, "C:\data\.cache\keep"))
            fixture.Folder("C:\data\.git", EntryFlags.Hidden).Folder("C:\data\.cache", EntryFlags.Hidden).Folder("C:\data\.cache\keep").
                Folder("C:\data\docs").Folder("C:\data\link", EntryFlags.ReparsePoint).Folder("D:\open\.git", EntryFlags.Hidden)
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            watcher.RaiseChanged("C:\data\.git\index")
            watcher.RaiseChanged("C:\data\.git")
            watcher.RaiseChanged("C:\data\.cache\other")
            watcher.RaiseChanged("C:\data\.cache\keep\a.md")
            watcher.RaiseChanged("C:\data\docs\a.md")
            watcher.RaiseChanged("C:\data\docs\b.md")
            watcher.RaiseChanged("C:\data\new\a.md")
            watcher.RaiseChanged("C:\data\link\a.md")
            fixture.Watch(open).RaiseChanged("D:\open\.git\index")
            CollectionAssert.AreEqual({
                "Refresh C:\data\.git",
                "Refresh C:\data\.cache\keep\a.md",
                "Refresh C:\data\docs\a.md",
                "Refresh C:\data\docs\b.md",
                "Refresh D:\open\.git\index"}, fixture.Process())
            Assert.AreEqual(1, fixture.Lookups.Where(Function(path) path = "C:\data\docs").Count())
        End Using
    End Sub

    ''' <summary>内側のルートの範囲の変更は、外側の監視からは捨て、内側の監視からのものだけを内側のルートとして渡す。</summary>
    <TestMethod>
    Public Sub LeavesInnerRootsToTheirWatchers()
        Dim outer As IndexRoot = Root("C:\data")
        Dim inner As IndexRoot = Root("C:\data\inner")
        Using fixture As New Fixture({outer, inner})
            fixture.Folder("C:\data\inner\sub")
            Dim outerWatcher As FakeFileWatcher = fixture.Watch(outer)
            Dim innerWatcher As FakeFileWatcher = fixture.Watch(inner)
            outerWatcher.RaiseChanged("C:\data\inner")
            outerWatcher.RaiseChanged("C:\data\inner\sub\a.md")
            outerWatcher.RaiseChanged("C:\data\a.md")
            innerWatcher.RaiseChanged("C:\data\inner\sub\a.md")
            ' 内側から外側への移動は、外側では新しい項目として、内側では消えた項目として扱う
            outerWatcher.RaiseRenamed("C:\data\inner\sub\moved.md", "C:\data\moved.md")
            innerWatcher.RaiseDeleted("C:\data\inner\sub\moved.md")
            Dim changes As List(Of PendingChange) = fixture.Batcher.ProcessPending()
            CollectionAssert.AreEqual({"Refresh C:\data\a.md", "Refresh C:\data\moved.md", "Refresh C:\data\inner\sub\a.md", "Refresh C:\data\inner\sub\moved.md"},
                                      changes.Select(Function(change) change.ToString()).ToArray())
            Assert.AreSame(outer, changes(1).Root)
            Assert.AreSame(inner, changes(2).Root)
        End Using
    End Sub

    ''' <summary>名前の変更で判定が変わる（除外の範囲への出入り・階層の違い）なら、索引に入りうる側だけを合わせ直す。</summary>
    <TestMethod>
    Public Sub SplitsRenamesAcrossRuleBoundaries()
        Dim data As IndexRoot = Root("C:\data")
        Using fixture As New Fixture({data},
                                     New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules"),
                                     New ExclusionRule(ExclusionKind.Exclude, "*.tmp"))
            fixture.Folder("C:\data\a").Folder("C:\data\b")
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            watcher.RaiseRenamed("C:\data\a\x.md", "C:\data\b\x.md")
            watcher.RaiseRenamed("C:\data\docs", "C:\data\node_modules")
            watcher.RaiseRenamed("C:\data\a\y.md", "C:\data\a\y.tmp")
            watcher.RaiseRenamed("C:\data\a\z.tmp", "C:\data\a\z.md")
            watcher.RaiseRenamed("C:\data\a\w.tmp", "C:\data\a\v.tmp")
            CollectionAssert.AreEqual({
                "Rename C:\data\a\x.md -> C:\data\b\x.md",
                "Refresh C:\data\docs",
                "Refresh C:\data\node_modules",
                "Refresh C:\data\a\y.md",
                "Refresh C:\data\a\z.md"}, fixture.Process())
        End Using
    End Sub

    ''' <summary>エラーはそのまま渡す（ルートのパスで）。登録していない監視の変更は、エラーも含めて捨てる。</summary>
    <TestMethod>
    Public Sub PassesErrorsAndDropsUnregisteredWatchers()
        Dim data As IndexRoot = Root("C:\data")
        Dim nas As IndexRoot = Root("\\nas\share")
        Using fixture As New Fixture({data, nas})
            Dim watcher As FakeFileWatcher = fixture.Watch(data)
            Dim gone As FakeFileWatcher = fixture.Watch(nas)
            watcher.RaiseOverflow()
            watcher.RaiseCreated("C:\data\a.md")
            ' 続けて届いたエラーは、まとまりごとに 1 件（最初のもの）
            watcher.RaiseFailure(New IOException("切断"))
            gone.RaiseCreated("\\nas\share\a.md")
            gone.RaiseFailure(New IOException("切断"))
            fixture.Batcher.Unregister(gone)
            Dim changes As List(Of PendingChange) = fixture.Batcher.ProcessPending()
            CollectionAssert.AreEqual({"Refresh C:\data\a.md", "WatchError C:\data"}, changes.Select(Function(change) change.ToString()).ToArray())
            Assert.IsInstanceOfType(Of InternalBufferOverflowException)(changes(1).Failure)
            Assert.AreSame(watcher, changes(1).Source)

            ' 設定からなくなったルートの監視の変更も捨てる
            fixture.Batcher.Configure(RootLayout.Create({nas}), RuleSet.Compile(New ExclusionRule() {}))
            watcher.RaiseCreated("C:\data\b.md")
            Assert.AreEqual(0, fixture.Process().Length)
        End Using
    End Sub

    ''' <summary>
    ''' 監視を始めてから登録するまでに届いた変更は、次のまとまりまで待つ（その間に登録されれば渡す）。登録されないまま、または破棄した監視の変更は捨てる。
    ''' </summary>
    <TestMethod>
    Public Sub WaitsOneBatchForRegistration()
        Dim data As IndexRoot = Root("C:\data")
        Using fixture As New Fixture({data})
            Dim early As FakeFileWatcher = DirectCast(fixture.Factory.Watch("C:\data", fixture.Queue), FakeFileWatcher)
            early.RaiseCreated("C:\data\early.md")
            Assert.AreEqual(0, fixture.Process().Length)
            fixture.Batcher.Register(early, data)
            early.RaiseCreated("C:\data\later.md")
            CollectionAssert.AreEqual({"Refresh C:\data\early.md", "Refresh C:\data\later.md"}, fixture.Process())

            Dim never As FakeFileWatcher = DirectCast(fixture.Factory.Watch("C:\data", fixture.Queue), FakeFileWatcher)
            never.RaiseCreated("C:\data\never.md")
            Assert.AreEqual(0, fixture.Process().Length)
            Assert.AreEqual(0, fixture.Process().Length, "持ち越すのは 1 回だけ")
            fixture.Batcher.Register(never, data)
            Assert.AreEqual(0, fixture.Process().Length)

            Dim disposed As FakeFileWatcher = DirectCast(fixture.Factory.Watch("C:\data", fixture.Queue), FakeFileWatcher)
            disposed.RaiseCreated("C:\data\gone.md")
            disposed.Dispose()
            Assert.AreEqual(0, fixture.Process().Length)
            fixture.Batcher.Register(disposed, data)
            Assert.AreEqual(0, fixture.Process().Length, "破棄した監視の変更は持ち越さない")
        End Using
    End Sub

    ''' <summary>
    ''' 専用のスレッドが 200ms ごと（テストでは短く）にまとめて渡す。handler が失敗したら、記録して、そのまとまりのルートのエラーを渡し直す
    ''' （再スキャンで取り直すため）。破棄したら止まる。
    ''' </summary>
    <TestMethod>
    Public Sub RunsOnItsOwnThread()
        Dim data As IndexRoot = Root("C:\data")
        Dim queue As New FileChangeQueue()
        Dim received As New BlockingCollection(Of IReadOnlyList(Of PendingChange))()
        Dim log As New MemoryLog()
        Dim calls As Integer = 0
        Dim batcher As New ChangeBatcher(queue, RootLayout.Create({data}), RuleSet.Compile(New ExclusionRule() {}), Function(path) Nothing,
                                         Sub(batch)
                                             If Interlocked.Increment(calls) = 1 Then Throw New InvalidOperationException("反映の不具合")
                                             received.Add(batch)
                                         End Sub, TimeSpan.FromMilliseconds(20), log)
        Using batcher
            Dim watcher As FakeFileWatcher = DirectCast(New FakeFileWatcherFactory().Watch("C:\data", queue), FakeFileWatcher)
            batcher.Register(watcher, data)
            batcher.Start()
            watcher.RaiseCreated("C:\data\lost.md")
            ' 1 回目は失敗して記録され、ルートのエラーが渡し直される
            Dim batch As IReadOnlyList(Of PendingChange) = Nothing
            Assert.IsTrue(received.TryTake(batch, TimeSpan.FromSeconds(10)))
            Assert.AreEqual("WatchError C:\data", batch.Single().ToString())
            Assert.IsInstanceOfType(Of InvalidOperationException)(batch.Single().Failure)
            Assert.AreEqual(LogLevel.Error, log.Entries.Single().Item1)
            ' 次のまとまりは届く
            watcher.RaiseCreated("C:\data\a.md")
            Assert.IsTrue(received.TryTake(batch, TimeSpan.FromSeconds(10)))
            Assert.AreEqual("Refresh C:\data\a.md", batch.Single().ToString())
            Assert.ThrowsExactly(Of InvalidOperationException)(Sub() batcher.Start())
        End Using
        Dim before As Integer = Volatile.Read(calls)
        queue.Post(New FileChange(New FakeFileWatcher("C:\data", queue), FileChangeKind.Created, "C:\data\after.md"))
        ' 否定の確認（まだ起きていないこと）: 破棄した後は、少し待っても渡さない
        Thread.Sleep(100)
        Assert.AreEqual(before, Volatile.Read(calls), "破棄した後は渡さない")
    End Sub

    ''' <summary>
    ''' アプリ内のファイル操作の変更（M3-18）: 監視を登録していないルートでも、受け持つルート（いちばん内側）の変更として同じ規則で絞る。ルートをまたぐ
    ''' 名前の変更は、変更前と変更後の合わせ直しにする。どのルートにも入らないパスは捨てる。出どころは、監視でなくアプリ内の操作と分かる。
    ''' </summary>
    <TestMethod>
    Public Sub PostsAppOperations()
        Dim data As IndexRoot = Root("C:\data")
        Dim inner As IndexRoot = Root("C:\data\inner")
        Dim nas As IndexRoot = Root("\\nas\share")
        Using fixture As New Fixture({data, inner, nas})
            fixture.Folder("C:\data\docs")
            fixture.Batcher.PostOperation(FileChangeKind.Renamed, "C:\data\docs\b.md", "C:\data\docs\a.md")
            fixture.Batcher.PostOperation(FileChangeKind.Created, "C:\data\inner\x.md")
            fixture.Batcher.PostOperation(FileChangeKind.Renamed, "\\nas\share\moved.md", "C:\data\docs\b.md")
            fixture.Batcher.PostOperation(FileChangeKind.Deleted, "D:\elsewhere\x.md")
            Dim changes As List(Of PendingChange) = fixture.Batcher.ProcessPending()
            CollectionAssert.AreEqual({
                "Rename C:\data\docs\a.md -> C:\data\docs\b.md",
                "Refresh C:\data\docs\b.md",
                "Refresh C:\data\inner\x.md",
                "Refresh \\nas\share\moved.md"}, changes.Select(Function(change) change.ToString()).ToArray())
            Assert.AreSame(inner, changes(2).Root, "内側のルートが受け持つ")
            Assert.AreSame(nas, changes(3).Root)
            Assert.IsTrue(changes.All(Function(change) ChangeBatcher.IsOperationSource(change.Source)))
            Assert.IsFalse(ChangeBatcher.IsOperationSource(fixture.Watch(data)))
        End Using
    End Sub

    ''' <summary>アプリ内のファイル操作の変更でキューがあふれたら、その出どころのエラーにする（反映する側が、そのルートを再スキャンする。M3-18）。</summary>
    <TestMethod>
    Public Sub ReportsOverflowOfAppOperations()
        Dim data As IndexRoot = Root("C:\data")
        Dim queue As New FileChangeQueue(capacity:=1)
        Using batcher As New ChangeBatcher(queue, RootLayout.Create({data}), RuleSet.Compile(New ExclusionRule() {}), Function(path) CType(EntryFlags.Directory, EntryFlags?),
                                           Sub(batch)
                                           End Sub)
            batcher.PostOperation(FileChangeKind.Created, "C:\data\a.md")
            batcher.PostOperation(FileChangeKind.Created, "C:\data\b.md")
            Dim changes As List(Of PendingChange) = batcher.ProcessPending()
            CollectionAssert.AreEqual({"Refresh C:\data\a.md", "WatchError C:\data"}, changes.Select(Function(change) change.ToString()).ToArray())
            Assert.IsTrue(ChangeBatcher.IsOperationSource(changes(1).Source))
            Assert.AreSame(data, changes(1).Root)
        End Using
    End Sub

End Class
