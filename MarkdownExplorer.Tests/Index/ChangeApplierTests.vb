Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ChangeApplierTests

    Private Const RootFolder As String = "C:\data"

    ''' <summary>
    ''' テストの組み立て: 偽の木をスキャンした索引に、偽の監視の変更を ChangeBatcher でまとめて、ChangeApplier で当てる（M1-57 の組み立てと同じ流れ）。
    ''' </summary>
    Private NotInheritable Class World
        Implements IDisposable

        Public ReadOnly Tree As New FakeDirectoryEnumerator()
        Public ReadOnly Store As New IndexStore(New NameIndex(New TextNormalizer(True)))
        Public ReadOnly Queue As New FileChangeQueue()
        Public ReadOnly Root As IndexRoot
        Public ReadOnly Rules As RuleSet
        Public ReadOnly Batcher As ChangeBatcher
        Public ReadOnly Applier As ChangeApplier
        Public Watcher As FakeFileWatcher

        Public Sub New(Optional includeHidden As Boolean = False, Optional rules As ExclusionRule() = Nothing)
            Root = IndexRoot.Create(RootFolder, RootKind.Folder)
            Root.IncludeHidden = includeHidden
            Me.Rules = RuleSet.Compile(If(rules, New ExclusionRule() {}))
            Batcher = New ChangeBatcher(Queue, RootLayout.Create({Root}), Me.Rules,
                                        Function(path) Store.Read(Of EntryFlags?)(
                                            Function(index)
                                                Dim item As Integer = index.FindPath(path)
                                                If item < 0 Then Return Nothing
                                                Return index.GetFlags(item)
                                            End Function),
                                        Sub(batch)
                                        End Sub)
            Applier = New ChangeApplier(Store, Tree)
        End Sub

        ''' <summary>木をスキャンして索引を作り、監視を始める。</summary>
        Public Sub Scan()
            Dim scanner As New RootScanner(Tree, Rules)
            scanner.Scan(Store, Root, RootFolder, 3US, CancellationToken.None)
            Watcher = DirectCast(New FakeFileWatcherFactory().Watch(RootFolder, Queue), FakeFileWatcher)
            Batcher.Register(Watcher, Root)
        End Sub

        Public Function Apply() As ChangeApplyResult
            Return Applier.Apply(Batcher.ProcessPending())
        End Function

        ''' <summary>当てた結果の新しいフォルダの配下をスキャンする（M1-53。M1-57 の組み立てと同じ流れ）。</summary>
        Public Function ScanNewFolders(result As ChangeApplyResult) As List(Of RootScanResult)
            Dim scanner As New RootScanner(Tree, Rules, RootLayout.Create({Root}))
            Return result.NewFolders.Select(Function(folder) scanner.ScanFolder(Store, folder.Root, RootFolder, folder.Path, folder.Children, CancellationToken.None)).ToList()
        End Function

        Public Function Find(path As String) As Integer
            Return Store.Read(Function(index) index.FindPath(path))
        End Function

        ''' <summary>索引の今の木（削除済みを除く。パス・フラグ・サイズ）。</summary>
        Public Function Snapshot() As String()
            Return Describe(Store)
        End Function

        ''' <summary>今の木を初めからスキャンした索引。</summary>
        Public Function Fresh() As String()
            Using scanned As New IndexStore(New NameIndex(New TextNormalizer(True)))
                Dim scanner As New RootScanner(Tree, Rules)
                scanner.Scan(scanned, Root, RootFolder, 3US, CancellationToken.None)
                Return Describe(scanned)
            End Using
        End Function

        ''' <summary>
        ''' 項目ごとに、パス・フラグ・サイズ・ルート、フォルダのパスのキャッシュ（検索用）、引き当て（親と名前で自分が引けるか、パスで自分が引けるか）を並べる。
        ''' </summary>
        Private Shared Function Describe(store As IndexStore) As String()
            Return store.Read(Function(index) Enumerable.Range(0, index.Count).Where(Function(i) Not index.IsDeleted(i)).
                Select(Function(i) String.Join("|",
                    index.GetFullPath(i), index.GetFlags(i).ToString(), index.GetSize(i).ToString(Globalization.CultureInfo.InvariantCulture),
                    index.GetRootId(i).ToString(Globalization.CultureInfo.InvariantCulture),
                    If(index.GetFolderNormalizedPath(i), "-"),
                    If(index.GetParent(i) < 0 OrElse index.Find(index.GetParent(i), index.GetName(i)) = i, "found", "LOST"),
                    If(index.FindPath(index.GetFullPath(i)) = i, "path", "NOPATH"))).
                OrderBy(Function(line) line, StringComparer.Ordinal).ToArray())
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Batcher.Dispose()
            Store.Dispose()
        End Sub

    End Class

    Private Shared Function CreateWorld(Optional includeHidden As Boolean = False, Optional rules As ExclusionRule() = Nothing) As World
        Dim world As New World(includeHidden, rules)
        world.Tree.AddFile("C:\data\a.md", 1).
            AddFile("C:\data\old.md", 2).
            AddFile("C:\data\docs\b.md", 3).
            AddFile("C:\data\docs\sub\c.md", 4).
            AddFile("C:\data\Foo.md", 5).
            AddFolder("C:\data\other")
        world.Scan()
        Return world
    End Function

    ''' <summary>
    ''' 実物の確かめが応答しない（止まった NAS など）ときは、時間を区切って確かめられないものとして扱い、同じまとまりの同じボリュームの項目は
    ''' 読みに行かない（ほかのルートの反映と終了を待たせない。M2-00d）。
    ''' </summary>
    <TestMethod>
    Public Sub GivesUpOnStalledReads()
        Using world As World = CreateWorld()
            Dim gate As New ManualResetEventSlim(False)
            Dim reads As New Concurrent.ConcurrentBag(Of String)()
            Try
                world.Tree.SetFile("C:\data\a.md", 10).AddFile("C:\data\new.md", 7)
                world.Tree.OnGetEntry = Sub(path)
                                            reads.Add(path)
                                            If String.Equals(path, "C:\data\a.md", StringComparison.OrdinalIgnoreCase) Then gate.Wait(TimeSpan.FromSeconds(20))
                                        End Sub
                world.Watcher.RaiseChanged("C:\data\a.md")
                world.Watcher.RaiseCreated("C:\data\new.md")
                Dim applier As New ChangeApplier(world.Store, world.Tree, Nothing, TimeSpan.FromMilliseconds(200))
                ' 止まった読み取りは 20 秒止まる。時間を測らず、10 秒以内に返ること（止まりを待っていれば返らない）で確かめる（T-09）
                Dim pending As List(Of PendingChange) = world.Batcher.ProcessPending()
                Dim running As Task(Of ChangeApplyResult) = Task.Run(Function() applier.Apply(pending))
                Assert.IsTrue(running.Wait(TimeSpan.FromSeconds(10)), "止まった読み取りを待ち続けない")
                Dim result As ChangeApplyResult = running.Result
                Assert.AreEqual(2, result.Unreadable.Count, "同じボリュームのほかの変更も見送る")
                Assert.AreEqual(2, result.Stalled.Count, "時間切れで見送った変更は、再スキャンで取り直すために知らせる（B-IX-05）")
                Assert.IsFalse(reads.Contains("C:\data\new.md"), "止まったボリュームの項目は、このまとまりでは読みに行かない")
                Assert.IsTrue(world.Find("C:\data\new.md") < 0, "確かめられない項目は足さない")
                ' 止まった読み取りが返るまでは、次のまとまりでも同じボリュームは読みに行かない
                world.Watcher.RaiseCreated("C:\data\new.md")
                Dim following As ChangeApplyResult = applier.Apply(world.Batcher.ProcessPending())
                Assert.AreEqual(1, following.Unreadable.Count)
                Assert.IsFalse(reads.Contains("C:\data\new.md"))
                ' 返ったら、また読む（止まっていた読み取りが返るまで、読めるようになるのを条件で待つ。固定の待ちにしない。T-09）
                gate.Set()
                Dim recovered As ChangeApplyResult = Nothing
                Assert.IsTrue(WaitFor.Until(Function()
                                                world.Watcher.RaiseCreated("C:\data\new.md")
                                                recovered = applier.Apply(world.Batcher.ProcessPending())
                                                Return recovered.Unreadable.Count = 0
                                            End Function), "止まっていた読み取りが返ったら、また読む")
                Assert.AreEqual(0, recovered.Unreadable.Count)
                Assert.AreEqual(0, recovered.Stalled.Count)
                Assert.IsTrue(world.Find("C:\data\new.md") >= 0)
            Finally
                world.Tree.OnGetEntry = Nothing
                gate.Set()
            End Try
        End Using
    End Sub

    ''' <summary>作成・変更・削除を、実物を確かめて当てる。フォルダを消したら配下も消える。結果は、初めからスキャンしたときと同じ（04 §4.4、M1-52）。</summary>
    <TestMethod>
    Public Sub AppliesCreatesChangesAndDeletes()
        Using world As World = CreateWorld()
            world.Tree.AddFile("C:\data\new.md", 7).SetFile("C:\data\a.md", 10).Remove("C:\data\old.md").Remove("C:\data\docs\sub")
            world.Watcher.RaiseCreated("C:\data\new.md")
            world.Watcher.RaiseChanged("C:\data\a.md")
            world.Watcher.RaiseDeleted("C:\data\old.md")
            world.Watcher.RaiseDeleted("C:\data\docs\sub\c.md")
            world.Watcher.RaiseDeleted("C:\data\docs\sub")
            ' 変わっていない項目の通知（フォルダの更新日時など）は、何も変えない
            world.Watcher.RaiseChanged("C:\data\docs")
            Dim result As ChangeApplyResult = world.Apply()
            Assert.AreEqual(1, result.Added)
            Assert.AreEqual(1, result.Updated)
            Assert.AreEqual(3, result.Removed)
            Assert.AreEqual(0, result.NewFolders.Count)
            CollectionAssert.AreEqual(world.Fresh(), world.Snapshot())
        End Using
    End Sub

    ''' <summary>
    ''' 名前の変更・移動は、索引の名前の差し替えで済ませる（フォルダの配下はそのまま。足し直さない）。大文字小文字だけの変更も同じ。
    ''' 結果は、初めからスキャンしたときと同じ。
    ''' </summary>
    <TestMethod>
    Public Sub MovesWithoutReadding()
        Using world As World = CreateWorld()
            Dim count As Integer = world.Store.Read(Function(index) index.Count)
            Dim c As Integer = world.Find("C:\data\docs\sub\c.md")
            world.Tree.Rename("C:\data\a.md", "C:\data\z.md").Rename("C:\data\docs", "C:\data\papers").
                Rename("C:\data\papers\b.md", "C:\data\b.md").Rename("C:\data\Foo.md", "C:\data\foo.md")
            world.Watcher.RaiseRenamed("C:\data\a.md", "C:\data\z.md")
            world.Watcher.RaiseRenamed("C:\data\docs", "C:\data\papers")
            world.Watcher.RaiseRenamed("C:\data\papers\b.md", "C:\data\b.md")
            world.Watcher.RaiseRenamed("C:\data\Foo.md", "C:\data\foo.md")
            Dim result As ChangeApplyResult = world.Apply()
            Assert.AreEqual(4, result.Moved)
            Assert.AreEqual(0, result.Added)
            Assert.AreEqual(0, result.Removed)
            Assert.AreEqual(count, world.Store.Read(Function(index) index.Count), "足し直していない")
            Assert.AreEqual(c, world.Find("C:\data\papers\sub\c.md"))
            Assert.AreEqual("foo.md", world.Store.Read(Function(index) index.GetName(index.FindPath("C:\data\foo.md"))))
            Assert.AreEqual(-1, world.Find("C:\data\docs"))
            CollectionAssert.AreEqual(world.Fresh(), world.Snapshot())
            ' 詰め直した後も同じ（前の名前・引き当ての前の枠を取り除いても、引ける）
            world.Store.Submit(Sub(index) index.Compact()).Wait()
            CollectionAssert.AreEqual(world.Fresh(), world.Snapshot())
        End Using
    End Sub

    ''' <summary>
    ''' 後からできたフォルダ（索引で後の番号）への移動は、差し替えられないので、消して足し直し、配下のスキャンを求める（M1-53）。
    ''' 置き換えた名前の変更（変更後に別の項目があった）では、前の項目を消す。
    ''' </summary>
    <TestMethod>
    Public Sub ReaddsWhenMovingIntoNewerFolders()
        Using world As World = CreateWorld()
            world.Tree.AddFolder("C:\data\later")
            world.Watcher.RaiseCreated("C:\data\later")
            Dim first As ChangeApplyResult = world.Apply()
            Assert.AreEqual(1, first.Added)
            Assert.AreEqual("C:\data\later", first.NewFolders.Single().Path)

            world.Tree.Rename("C:\data\docs", "C:\data\later\docs")
            world.Tree.Remove("C:\data\a.md").Rename("C:\data\old.md", "C:\data\a.md")
            world.Watcher.RaiseRenamed("C:\data\docs", "C:\data\later\docs")
            world.Watcher.RaiseRenamed("C:\data\old.md", "C:\data\a.md")
            Dim second As ChangeApplyResult = world.Apply()
            Assert.AreEqual("C:\data\later\docs", second.NewFolders.Single().Path)
            Assert.AreEqual(ChildMode.IncludeAll, second.NewFolders.Single().Children.Mode)
            Assert.IsTrue(world.Find("C:\data\later\docs") >= 0)
            Assert.AreEqual(-1, world.Find("C:\data\docs\b.md"))
            Assert.AreEqual(-1, world.Find("C:\data\later\docs\b.md"), "配下は M1-53 のスキャンで入る")
            Assert.AreEqual(2L, world.Store.Read(Function(index) index.GetSize(index.FindPath("C:\data\a.md"))))
            Assert.AreEqual(-1, world.Find("C:\data\old.md"))
        End Using
    End Sub

    ''' <summary>
    ''' 現れたフォルダの配下をスキャンする（04 §4.4、M1-53）。変更監視が先に入れた配下の項目は、重ねて足さずに書き換える。除外ルール（階層制限・
    ''' 中身を除外）は、そのフォルダの子の扱いから判定する。後からできたフォルダへ移したフォルダも、配下が戻る。結果は初めからスキャンしたときと同じ。
    ''' </summary>
    <TestMethod>
    Public Sub ScansNewFolders()
        Using world As World = CreateWorld(rules:={New ExclusionRule(ExclusionKind.DepthLimit, "C:\data\limited", 1), New ExclusionRule(ExclusionKind.ExcludeContents, "cache")})
            world.Tree.AddFile("C:\data\fresh\one.md", 1).AddFile("C:\data\fresh\deep\two.md", 2).AddFile("C:\data\fresh\cache\skip.md", 3).
                AddFile("C:\data\limited\top.md", 4).AddFile("C:\data\limited\sub\below.md", 5).
                AddFolder("C:\data\later")
            world.Watcher.RaiseCreated("C:\data\fresh")
            ' 同じまとまりの、まだ索引にないフォルダの中の変更は捨てる（フォルダのスキャンで入る）
            world.Watcher.RaiseCreated("C:\data\fresh\deep\two.md")
            world.Watcher.RaiseCreated("C:\data\limited")
            world.Watcher.RaiseCreated("C:\data\later")
            Dim result As ChangeApplyResult = world.Apply()
            Assert.AreEqual(3, result.Added)
            CollectionAssert.AreEquivalent({"C:\data\fresh", "C:\data\limited", "C:\data\later"}, result.NewFolders.Select(Function(folder) folder.Path).ToArray())
            ' スキャンする前に、中の項目の一部を変更監視が入れる（スキャンは、重ねて足さずに書き換える）
            world.Watcher.RaiseCreated("C:\data\fresh\one.md")
            Assert.AreEqual(1, world.Apply().Added)
            Dim scans As List(Of RootScanResult) = world.ScanNewFolders(result)
            Assert.IsTrue(scans.All(Function(scan) scan.RootAvailable AndAlso scan.BatchError Is Nothing))
            CollectionAssert.AreEqual(world.Fresh(), world.Snapshot())
            Assert.AreEqual(-1, world.Find("C:\data\limited\sub\below.md"), "階層制限は、そのフォルダの子の扱いから")
            Assert.AreEqual(-1, world.Find("C:\data\fresh\cache\skip.md"))

            ' 後からできたフォルダへ、前からあるフォルダを移す（消して足し直す）。配下はスキャンで戻る
            world.Tree.Rename("C:\data\docs", "C:\data\later\docs")
            world.Watcher.RaiseRenamed("C:\data\docs", "C:\data\later\docs")
            Dim moved As ChangeApplyResult = world.Apply()
            world.ScanNewFolders(moved)
            Assert.IsTrue(world.Find("C:\data\later\docs\sub\c.md") >= 0)
            CollectionAssert.AreEqual(world.Fresh(), world.Snapshot())
        End Using
    End Sub

    ''' <summary>
    ''' フォルダの中のスキャンでも、列挙を始めた後にほかの経路が変えた項目は巻き戻さない（M1-46）。列挙が止まったら、ルートを未接続として
    ''' やめる（M1-50。それまでに入れた項目は残る）。
    ''' </summary>
    <TestMethod>
    Public Sub ScanFolderHonorsJournalAndTimeouts()
        Using world As World = CreateWorld()
            world.Tree.AddFile("C:\data\fresh\one.md", 1).AddFile("C:\data\fresh\two.md", 2).AddFile("C:\data\fresh\deep\three.md", 3)
            world.Watcher.RaiseCreated("C:\data\fresh")
            Dim result As ChangeApplyResult = world.Apply()
            Dim release As New ManualResetEventSlim(False)
            Try
                world.Tree.OnEnumerate =
                    Sub(path)
                        ' fresh を列挙し始めた後に、one.md をほかの経路が消した（索引にはない）。deep の列挙は止まる
                        If path = "C:\data\fresh" Then world.Store.Journal.Touch("C:\data\fresh\one.md")
                        If path = "C:\data\fresh\deep" Then release.Wait(TimeSpan.FromSeconds(30))
                    End Sub
                Using watched As New WatchedDirectoryEnumerator(world.Tree, TimeSpan.FromMilliseconds(500))
                    Dim scanner As New RootScanner(watched, world.Rules)
                    Dim folder As FolderToScan = result.NewFolders.Single()
                    Dim scan As RootScanResult = scanner.ScanFolder(world.Store, folder.Root, RootFolder, folder.Path, folder.Children, CancellationToken.None)
                    Assert.IsTrue(scan.TimedOut)
                    Assert.IsTrue(scan.RootAvailable)
                End Using
            Finally
                release.Set()
                release.Dispose()
            End Try
            Assert.AreEqual(-1, world.Find("C:\data\fresh\one.md"), "ほかの経路の変更を巻き戻さない")
            Assert.IsTrue(world.Find("C:\data\fresh\two.md") >= 0)
            Assert.IsTrue(world.Find("C:\data\fresh\deep") >= 0)
            Assert.AreEqual(-1, world.Find("C:\data\fresh\deep\three.md"), "止まったフォルダの配下は入らない")
        End Using
    End Sub

    ''' <summary>スキャンする前にフォルダが消えた・列挙できないときは、索引を変えない。ルートの外やルートそのものは渡せない。</summary>
    <TestMethod>
    Public Sub SkipsFoldersThatAreGone()
        Using world As World = CreateWorld()
            world.Tree.AddFile("C:\data\fresh\one.md", 1)
            world.Watcher.RaiseCreated("C:\data\fresh")
            Dim result As ChangeApplyResult = world.Apply()
            Dim before As String() = world.Snapshot()
            world.Tree.Remove("C:\data\fresh")
            Dim scan As RootScanResult = world.ScanNewFolders(result).Single()
            Assert.IsFalse(scan.RootAvailable)
            CollectionAssert.AreEqual(before, world.Snapshot())

            Dim scanner As New RootScanner(world.Tree, world.Rules)
            Assert.IsFalse(scanner.ScanFolder(world.Store, world.Root, RootFolder, "C:\data\nowhere", ChildPolicy.IncludeAll, CancellationToken.None).RootAvailable)
            Assert.ThrowsExactly(Of ArgumentException)(Function() scanner.ScanFolder(world.Store, world.Root, RootFolder, RootFolder, ChildPolicy.IncludeAll, CancellationToken.None))
            Assert.ThrowsExactly(Of ArgumentException)(Function() scanner.ScanFolder(world.Store, world.Root, RootFolder, "D:\other", ChildPolicy.IncludeAll, CancellationToken.None))
        End Using
    End Sub

    ''' <summary>
    ''' 項目の隠し・システムの属性を見て判定し直す（ルートが隠しを含めないとき）。隠しの項目は足さず、隠しになった項目は消す。
    ''' フォルダとファイルが入れ替わったら、消して足し直す。新しいフォルダは配下のスキャンを求める。
    ''' </summary>
    <TestMethod>
    Public Sub ReevaluatesAttributes()
        Using world As World = CreateWorld()
            world.Tree.AddFile("C:\data\secret.md", 1, FileAttributes.Hidden).
                SetFile("C:\data\a.md", 1, FileAttributes.Hidden Or FileAttributes.Archive).
                Remove("C:\data\old.md").AddFolder("C:\data\old.md").
                AddFolder("C:\data\fresh")
            world.Watcher.RaiseCreated("C:\data\secret.md")
            world.Watcher.RaiseChanged("C:\data\a.md")
            world.Watcher.RaiseCreated("C:\data\old.md")
            world.Watcher.RaiseCreated("C:\data\fresh")
            Dim result As ChangeApplyResult = world.Apply()
            Assert.AreEqual(-1, world.Find("C:\data\secret.md"))
            Assert.AreEqual(-1, world.Find("C:\data\a.md"))
            Assert.IsTrue(world.Store.Read(Function(index) index.IsDirectory(index.FindPath("C:\data\old.md"))))
            CollectionAssert.AreEquivalent({"C:\data\old.md", "C:\data\fresh"}, result.NewFolders.Select(Function(folder) folder.Path).ToArray())
            CollectionAssert.AreEqual(world.Fresh(), world.Snapshot())
        End Using
        ' 隠しを含めるルートでは足す
        Using world As World = CreateWorld(includeHidden:=True)
            world.Tree.AddFile("C:\data\secret.md", 1, FileAttributes.Hidden)
            world.Watcher.RaiseCreated("C:\data\secret.md")
            world.Apply()
            Assert.IsTrue(world.Find("C:\data\secret.md") >= 0)
        End Using
    End Sub

    ''' <summary>実物を確かめられない変更は、索引を変えずに返す。監視のエラーはそのまま返す。</summary>
    <TestMethod>
    Public Sub ReportsUnreadableChangesAndErrors()
        Using world As World = CreateWorld()
            Dim before As String() = world.Snapshot()
            world.Tree.Remove("C:\data\a.md").FailEntry("C:\data\a.md", New UnauthorizedAccessException("拒否")).
                FailEntry("C:\data\docs\b.md", New IOException("切断"))
            world.Watcher.RaiseDeleted("C:\data\a.md")
            world.Watcher.RaiseChanged("C:\data\docs\b.md")
            world.Watcher.RaiseOverflow()
            Dim result As ChangeApplyResult = world.Apply()
            CollectionAssert.AreEqual({"C:\data\a.md", "C:\data\docs\b.md"}, result.Unreadable.Select(Function(change) change.Path).ToArray())
            Assert.AreEqual(ChangeAction.WatchError, result.Errors.Single().Action)
            CollectionAssert.AreEqual(before, world.Snapshot())

            ' ルートそのものは、ないと分かっても消さない（未接続として扱う。02 §2.7）
            world.Tree.Remove(RootFolder)
            Dim rootGone As New PendingChange(world.Root, world.Watcher, ChangeAction.Refresh, RootFolder, Nothing, ChildPolicy.IncludeAll, Nothing, world.Rules)
            Dim gone As ChangeApplyResult = world.Applier.Apply({rootGone})
            Assert.AreSame(rootGone, gone.Unreadable.Single())
            Assert.AreEqual(0, gone.Removed)
            CollectionAssert.AreEqual(before, world.Snapshot())
        End Using
    End Sub

    ''' <summary>
    ''' スキャン中は、書き換えた項目のパスを記録する（フォルダの削除・名前の変更では配下も。スキャンが巻き戻さないように。M1-46）。
    ''' </summary>
    <TestMethod>
    Public Sub TouchesJournalDuringScans()
        Using world As World = CreateWorld()
            Dim journal As ChangeJournal = world.Store.Journal
            Dim since As Long = journal.BeginSession()
            Try
                world.Tree.Rename("C:\data\docs", "C:\data\papers").Remove("C:\data\other").SetFile("C:\data\a.md", 9)
                world.Watcher.RaiseRenamed("C:\data\docs", "C:\data\papers")
                world.Watcher.RaiseDeleted("C:\data\other")
                world.Watcher.RaiseChanged("C:\data\a.md")
                world.Apply()
                For Each path As String In {"C:\data\docs", "C:\data\docs\sub\c.md", "C:\data\papers", "C:\data\papers\sub\c.md", "C:\data\other", "C:\data\a.md"}
                    Assert.IsTrue(journal.TouchedAfter(path, since), path)
                Next
                Assert.IsFalse(journal.TouchedAfter("C:\data\Foo.md", since))
            Finally
                journal.EndSession()
            End Try
        End Using
    End Sub

End Class
