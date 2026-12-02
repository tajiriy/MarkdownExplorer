Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class IndexServiceTests

    ''' <summary>テストの組み立て: 一時フォルダのスナップショット、偽の木（列挙・読み手）、偽の監視、時刻。</summary>
    Private NotInheritable Class Fixture
        Implements IDisposable

        Public ReadOnly Folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdx-svc-" & Guid.NewGuid().ToString("N"))
        Public ReadOnly SnapshotPath As String
        Public ReadOnly Tree As FakeDirectoryEnumerator
        Public ReadOnly Factory As New FakeFileWatcherFactory()
        Public ReadOnly Settings As New AppSettings()
        Public ReadOnly Data As IndexRoot
        Public ReadOnly Nas As IndexRoot
        Public Now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)
        Public Service As IndexService
        Public ReadOnly Log As New MemoryLog()
        Public SaveInterval As TimeSpan = TimeSpan.FromMinutes(10)

        ''' <summary>記録の中身（テストが失敗したときの手がかり）。</summary>
        Public Function LogText() As String
            Return String.Join(Environment.NewLine, Log.Entries.Select(Function(entry) entry.Item1.ToString() & " " & entry.Item2 & If(entry.Item3 Is Nothing, "", " / " & entry.Item3.GetType().Name & ": " & entry.Item3.Message)))
        End Function

        Public Sub New()
            Directory.CreateDirectory(Folder)
            SnapshotPath = IO.Path.Combine(Folder, "index.bin")
            Tree = New FakeDirectoryEnumerator().AddFile("C:\data\a.md", 1).AddFile("C:\data\docs\b.md", 2).AddFile("\\nas\share\c.md", 3)
            ' プリセットのルールは使わない（テストの木に当てはまらないように）
            For Each category As PresetCategory In RulePresets.Categories
                Settings.Indexing.SetPresetCategoryEnabled(category.Id, False)
            Next
            Data = IndexRoot.Create("C:\data", RootKind.Folder)
            Data.Watch = True
            Data.Rescan = RescanPolicy.Interval
            Data.RescanIntervalHours = 24
            Nas = IndexRoot.Create("\\nas\share", RootKind.Network)
            Nas.Watch = False
            Nas.Rescan = RescanPolicy.OnStartup
            Settings.Indexing.Roots.Add(Data)
            Settings.Indexing.Roots.Add(Nas)
        End Sub

        ''' <summary>サービスを作って始め、起動の流れが終わるのを待つ（前のサービスは保存してから止める）。</summary>
        Public Function Restart() As IndexService
            StartOnly()
            Assert.IsTrue(Service.WaitForIdle(TimeSpan.FromSeconds(20)), "起動の流れが終わらない")
            Return Service
        End Function

        ''' <summary>サービスを作って始める（起動の流れが終わるのを待たない）。</summary>
        Public Function StartOnly() As IndexService
            If Service IsNot Nothing Then
                Service.SaveSnapshot()
                Service.Dispose()
            End If
            Service = New IndexService(New IndexServiceOptions With {
                .Enumerator = Tree, .EntryReader = Tree, .AttributesReader = Tree, .WatcherFactory = Factory,
                .SnapshotPath = SnapshotPath, .Clock = Function() Now, .ExpandEnvironment = Function(text) text,
                .EnumerationTimeout = TimeSpan.FromSeconds(5), .ConnectionTimeout = TimeSpan.FromSeconds(30),
                .ChangeInterval = TimeSpan.FromMilliseconds(20), .ReconnectInterval = TimeSpan.FromMilliseconds(50),
                .MaxScheduleWait = TimeSpan.FromMilliseconds(50), .SaveInterval = SaveInterval, .Log = Log})
            Service.Start(Settings)
            Return Service
        End Function

        ''' <summary>path を列挙した回数を数え始める（delay だけ止めて、スキャンを遅くできる）。</summary>
        Public Function CountEnumerations(path As String, Optional delay As Integer = 0) As Func(Of Integer)
            Dim count As Integer = 0
            Tree.OnEnumerate =
                Sub(listed)
                    If Not String.Equals(listed, path, StringComparison.OrdinalIgnoreCase) Then Return
                    Interlocked.Increment(count)
                    If delay > 0 Then Thread.Sleep(delay)
                End Sub
            Return Function() Volatile.Read(count)
        End Function

        Public Function Has(path As String) As Boolean
            Return Service.Store.Read(Function(index) index.FindPath(path) >= 0)
        End Function

        ''' <summary>条件が満たされるまで待つ（変更監視・接続の確認は、別のスレッドで進む）。</summary>
        Public Shared Function Eventually(condition As Func(Of Boolean)) As Boolean
            Return SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(20))
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If Service IsNot Nothing Then Service.Dispose()
            Directory.Delete(Folder, True)
        End Sub

    End Class

    ''' <summary>
    ''' 初めての起動: スナップショットがないので空の索引から作り、すべてのルートをスキャンして、スナップショットを書く。変更監視が ON のルートだけ監視する
    ''' （04 §4、M1-57）。
    ''' </summary>
    <TestMethod>
    Public Sub BuildsIndexOnFirstStart()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(SnapshotLoadStatus.NotFound, service.SnapshotStatus)
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            Assert.IsTrue(fixture.Has("\\nas\share\c.md"))
            Assert.IsTrue(File.Exists(fixture.SnapshotPath), "空の索引から作ったら、スナップショットを書き直す")
            Assert.IsNotNull(fixture.Factory.Find("C:\data"))
            Assert.IsNull(fixture.Factory.Find("\\nas\share"), "変更監視が OFF")
            Assert.AreEqual(RootConnectionState.Connected, service.Connections.StateOf(fixture.Nas))
        End Using
    End Sub

    ''' <summary>
    ''' 2 回目からの起動: スナップショットを読み込み、方針に従って再スキャンする（期限が来ていない「N 時間ごと」はしない。「起動時」はする）。
    ''' 設定（除外ルール）が変わったルートは再スキャンし、設定から外したルートの項目は消す。
    ''' </summary>
    <TestMethod>
    Public Sub FollowsPoliciesAndSettingsOnRestart()
        Using fixture As New Fixture()
            fixture.Restart()
            fixture.Tree.AddFile("C:\data\later.md", 4).AddFile("\\nas\share\later.md", 5).AddFile("C:\data\skip.tmp", 6)
            fixture.Now = fixture.Now.AddHours(1)
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(SnapshotLoadStatus.Loaded, service.SnapshotStatus)
            Assert.IsTrue(fixture.Has("C:\data\a.md"), "スナップショットから")
            Assert.IsFalse(fixture.Has("C:\data\later.md"), "N 時間ごと: 期限が来ていないので再スキャンしない")
            Assert.IsTrue(fixture.Has("\\nas\share\later.md"), "起動時: 再スキャンする")

            ' 除外ルールを足した（データのルートの設定のハッシュが変わる）。共有のルートは設定から外す
            fixture.Settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "*.tmp"))
            fixture.Settings.Indexing.Roots.Remove(fixture.Nas)
            fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\later.md"), "設定が変わったので再スキャンした")
            Assert.IsFalse(fixture.Has("C:\data\skip.tmp"))
            Assert.IsFalse(fixture.Has("\\nas\share\c.md"), "外したルートの項目は消す")

            ' 期限が来たら、起動中でも再スキャンする（時刻を進めて、期限の確認を起こす）
            fixture.Tree.AddFile("C:\data\daily.md", 7)
            fixture.Now = fixture.Now.AddDays(2)
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\daily.md")))
        End Using
    End Sub

    ''' <summary>起動時に未接続のルートはスキャンも監視もしない。接続に戻ったら、期限が来ていれば（一度もスキャンしていなければ）スキャンする。</summary>
    <TestMethod>
    Public Sub WaitsForDisconnectedRoots()
        Using fixture As New Fixture()
            fixture.Nas.Watch = True
            fixture.Tree.FailEntry("\\nas\share", New IOException("ネットワーク パスが見つかりません"))
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(RootConnectionState.Disconnected, service.Connections.StateOf(fixture.Nas))
            Assert.IsFalse(fixture.Has("\\nas\share\c.md"))
            Assert.IsNull(fixture.Factory.Find("\\nas\share"))
            Assert.IsTrue(fixture.Has("C:\data\a.md"), "ほかのルートはスキャンする")

            fixture.Tree.FailEntry("\\nas\share", Nothing)
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("\\nas\share\c.md")))
            Assert.AreEqual(RootConnectionState.Connected, service.Connections.StateOf(fixture.Nas))
            Assert.IsNotNull(fixture.Factory.Find("\\nas\share"), "監視を再開した")
        End Using
    End Sub

    ''' <summary>
    ''' 起動中の変更監視: 変更を反映し、現れたフォルダの配下をスキャンし、監視のエラー（バッファあふれ）ではルートを再スキャンして取りこぼしを取り直す。
    ''' </summary>
    <TestMethod>
    Public Sub AppliesChangesWhileRunning()
        Using fixture As New Fixture()
            fixture.Restart()
            Dim watcher As FakeFileWatcher = fixture.Factory.Find("C:\data")
            fixture.Tree.AddFile("C:\data\live.md", 8)
            watcher.RaiseCreated("C:\data\live.md")
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\live.md")))

            fixture.Tree.AddFile("C:\data\fresh\inner\x.md", 9)
            watcher.RaiseCreated("C:\data\fresh")
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\fresh\inner\x.md")), "現れたフォルダの配下をスキャンする")

            fixture.Tree.AddFile("C:\data\silent.md", 10)
            watcher.RaiseOverflow()
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\silent.md")), "取りこぼしたので再スキャンする")
        End Using
    End Sub

    ''' <summary>起動時のスキャンに時間がかかっても、期限の確認が同じルートを重ねてスキャンしない（同じルートのスキャンを重ねない）。</summary>
    <TestMethod>
    Public Sub DoesNotScanTwiceDuringSlowStartup()
        Using fixture As New Fixture()
            Dim enumerations As Func(Of Integer) = fixture.CountEnumerations("C:\data", delay:=600)
            fixture.Restart()
            Thread.Sleep(300)
            Assert.IsTrue(fixture.Service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(1, enumerations(), "期限の確認は 50 ms ごとに起きるが、走っているルートは予約しない")
        End Using
    End Sub

    ''' <summary>
    ''' スキャンが失敗したルートは、しばらく方針の期限で回し直さない（確かめるたびに再スキャンしない）。手動の再スキャンは待たない。
    ''' </summary>
    <TestMethod>
    Public Sub BacksOffAfterFailedScans()
        Using fixture As New Fixture()
            fixture.Tree.FailAt("C:\data\docs", 0, New InvalidOperationException("想定外の失敗"))
            Dim enumerations As Func(Of Integer) = fixture.CountEnumerations("C:\data")
            fixture.Restart()
            Thread.Sleep(300)
            Assert.AreEqual(1, enumerations(), "失敗した後は、期限が来たままでも回し直さない")

            fixture.Tree.FailAt("C:\data\docs", 0, Nothing)
            fixture.Service.RequestRescan(fixture.Data)
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\docs\b.md")), "手動の再スキャンは待たない" & Environment.NewLine & fixture.LogText())
            Assert.AreEqual(2, enumerations())
        End Using
    End Sub

    ''' <summary>起動の途中（接続の確認が止まっている最中）に破棄しても、待たずに終わる。</summary>
    <TestMethod>
    Public Sub DisposesPromptlyDuringStartup()
        Using fixture As New Fixture(), entered As New ManualResetEventSlim(False), release As New ManualResetEventSlim(False)
            Try
                fixture.Tree.OnGetAttributes =
                    Sub(path)
                        entered.Set()
                        release.Wait(TimeSpan.FromSeconds(30))
                    End Sub
                Dim service As IndexService = fixture.StartOnly()
                Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(10)))
                Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
                service.Dispose()
                Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(5), "接続の確認（30 秒）を待たない")
                Assert.IsNull(fixture.Factory.Find("C:\data"), "破棄した後に監視を残さない")
                fixture.Service = Nothing
            Finally
                release.Set()
            End Try
        End Using
    End Sub

    ''' <summary>
    ''' スナップショットは、変わったときだけ書く（読み込んだままなら書かない）。定期の保存は、変わっていれば書くので、次の起動で変更監視の反映が
    ''' 残っている（04 §4.5、M1-58）。
    ''' </summary>
    <TestMethod>
    Public Sub SavesOnlyWhenChanged()
        Using fixture As New Fixture()
            ' 起動時に再スキャンするルートがあると、索引の版が進む（中身が変わらなくても、次の定期の保存で書く）。ここでは再スキャンしないようにする
            fixture.Nas.Rescan = RescanPolicy.Interval
            fixture.Restart()
            fixture.SaveInterval = TimeSpan.FromMilliseconds(100)
            Dim service As IndexService = fixture.Restart()
            Assert.IsFalse(service.HasUnsavedChanges, "読み込んだスナップショットのまま")
            Assert.IsFalse(service.SaveSnapshotIfChanged())

            Dim written As DateTime = File.GetLastWriteTimeUtc(fixture.SnapshotPath)
            fixture.Tree.AddFile("C:\data\live.md", 8)
            fixture.Factory.Find("C:\data").RaiseCreated("C:\data\live.md")
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\live.md")))
            Assert.IsTrue(Fixture.Eventually(Function() Not service.HasUnsavedChanges), "定期の保存で書く")
            Assert.IsTrue(File.GetLastWriteTimeUtc(fixture.SnapshotPath) >= written)

            ' 保存せずに止めても、定期の保存で書いた変更は次の起動で残る（データのルートは期限が来ていないので、再スキャンしない）
            service.Dispose()
            fixture.Service = Nothing
            fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\live.md"))
        End Using
    End Sub

    ''' <summary>スナップショットを読めなかった（使用中など）ときは、空の索引で始め、同じファイルを上書きしない（M1-41）。</summary>
    <TestMethod>
    Public Sub KeepsUnreadableSnapshot()
        Using fixture As New Fixture()
            fixture.Restart()
            fixture.Service.SaveSnapshot()
            fixture.Service.Dispose()
            fixture.Service = Nothing
            Dim before As Byte() = File.ReadAllBytes(fixture.SnapshotPath)
            Using locked As New FileStream(fixture.SnapshotPath, FileMode.Open, FileAccess.Read, FileShare.None)
                Dim service As IndexService = fixture.Restart()
                Assert.AreEqual(SnapshotLoadStatus.Failed, service.SnapshotStatus)
                Assert.IsTrue(fixture.Has("C:\data\a.md"), "空の索引から、スキャンして作る")
            End Using
            CollectionAssert.AreEqual(before, File.ReadAllBytes(fixture.SnapshotPath), "読めなかったファイルは上書きしない")
        End Using
    End Sub

End Class
