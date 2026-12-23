Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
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
        ''' <summary>次に始めるサービスに渡す、更新を止めるわけ（Nothing なら止めない）。</summary>
        Public HoldReason As String
        ''' <summary>次に始めるサービスを、読み込むだけにする（M2-57）。</summary>
        Public LoadOnly As Boolean
        Public ConnectionTimeout As TimeSpan = TimeSpan.FromSeconds(30)
        ''' <summary>LOH を圧縮した回数（本物の GC の代わりに数える。M4-188）。</summary>
        Public Compactions As Integer
        ''' <summary>LOH を圧縮するときに呼ぶ（読み込みの途中で止めるため。始める前に入れる）。</summary>
        Public OnCompact As Action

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
                .EnumerationTimeout = TimeSpan.FromSeconds(5), .ConnectionTimeout = ConnectionTimeout,
                .ChangeInterval = TimeSpan.FromMilliseconds(20), .ReconnectInterval = TimeSpan.FromMilliseconds(50),
                .MaxScheduleWait = TimeSpan.FromMilliseconds(50), .SaveInterval = SaveInterval, .Log = Log, .OverflowQuietPeriod = TimeSpan.Zero,
                .CompactHeap = Sub()
                                   Interlocked.Increment(Compactions)
                                   If OnCompact IsNot Nothing Then OnCompact.Invoke()
                               End Sub})
            Service.Start(Settings, HoldReason, LoadOnly)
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

            Dim scanned As New Concurrent.ConcurrentQueue(Of String)()
            AddHandler fixture.Service.FolderScanned, Sub(path) scanned.Enqueue(path)
            fixture.Tree.AddFile("C:\data\fresh\inner\x.md", 9)
            watcher.RaiseCreated("C:\data\fresh")
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\fresh\inner\x.md")), "現れたフォルダの配下をスキャンする")
            Assert.IsTrue(Fixture.Eventually(Function() scanned.Contains("C:\data\fresh")), "スキャンし終えたフォルダを知らせる（本文索引が配下を当て直す。M3-50）")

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
            ' 否定の確認（まだ起きていないこと）: 期限の確認が何回か回る間、同じルートを重ねてスキャンしない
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
            Assert.IsTrue(WaitFor.Until(Function() enumerations() >= 1), "最初のスキャンが走った")
            ' 否定の確認（まだ起きていないこと）: 失敗した後、期限の確認が何回か回る間、回し直さない
            Thread.Sleep(300)
            Assert.AreEqual(1, enumerations(), "失敗した後は、期限が来たままでも回し直さない")

            fixture.Tree.FailAt("C:\data\docs", 0, Nothing)
            fixture.Service.RequestRescan(fixture.Data)
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\docs\b.md")), "手動の再スキャンは待たない" & Environment.NewLine & fixture.LogText())
            Assert.AreEqual(2, enumerations())
        End Using
    End Sub

    ''' <summary>
    ''' LOH を 1 回圧縮する時点（04 §4.1、07 §4 の 3、M4-188）: スナップショットを読めた後と、ルートのスキャンを終えた後（1 回の束で 1 回）。
    ''' スナップショットがなかったときの読み込みの後、変更監視の反映、現れたフォルダの配下のスキャンの後には圧縮しない。
    ''' </summary>
    <TestMethod>
    Public Sub CompactsHeapAfterLoadingAndScans()
        Using fixture As New Fixture()
            fixture.Restart()
            Assert.AreEqual(1, Volatile.Read(fixture.Compactions), "初めての起動: 読み込むものはなく、起動時のスキャン（2 つのルートを 1 回の束で）の後に 1 回" & Environment.NewLine & fixture.LogText())

            Dim watcher As FakeFileWatcher = fixture.Factory.Find("C:\data")
            fixture.Tree.AddFile("C:\data\live.md", 8).AddFile("C:\data\fresh\x.md", 9)
            watcher.RaiseCreated("C:\data\live.md")
            watcher.RaiseCreated("C:\data\fresh")
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\live.md") AndAlso fixture.Has("C:\data\fresh\x.md")))
            Assert.IsTrue(fixture.Service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(1, Volatile.Read(fixture.Compactions), "変更監視の反映と、現れたフォルダの配下のスキャンでは圧縮しない")

            fixture.Service.RequestRescan(fixture.Data)
            Assert.IsTrue(Fixture.Eventually(Function() Volatile.Read(fixture.Compactions) = 2), "手動の再スキャンを終えたら 1 回" & Environment.NewLine & fixture.LogText())

            Volatile.Write(fixture.Compactions, 0)
            fixture.Restart()
            Assert.AreEqual(SnapshotLoadStatus.Loaded, fixture.Service.SnapshotStatus)
            Assert.AreEqual(2, Volatile.Read(fixture.Compactions), "2 回目の起動: 読み込んだ後に 1 回、起動時のスキャン（共有のルートは「起動時」）の後に 1 回" & Environment.NewLine & fixture.LogText())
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
                ' 止まりは 30 秒続く。時間を測らず、15 秒以内に破棄が返ること（止まりを待てば返らない）で確かめる（T-09）
                Dim disposing As Task = Task.Run(Sub() service.Dispose())
                Assert.IsTrue(disposing.Wait(TimeSpan.FromSeconds(15)), "接続の確認（30 秒）を待たない")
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

    ''' <summary>
    ''' 閲覧時補正（02 §2.5、M1-59）: 表示したフォルダの直下を列挙し直して、足す・消す・書き換える（隠しはルールどおり入れない）。新しいフォルダは配下を
    ''' スキャンする。列挙の後にほかの経路が変えた項目は巻き戻さない。索引の外のフォルダ・未接続のルートでは何もしない。
    ''' </summary>
    <TestMethod>
    Public Sub CorrectsDisplayedFolders()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            ' 変更監視の知らせなしに変わった（監視していない間など）
            fixture.Tree.AddFile("C:\data\docs\new.md", 5).AddFile("C:\data\docs\secret.md", 6, FileAttributes.Hidden).
                AddFile("C:\data\docs\more\deep.md", 7).SetFile("C:\data\docs\b.md", 99)
            fixture.Tree.AddFile("C:\data\gone.md", 1)
            Dim correction As FolderCorrection = service.CorrectFolder("C:\data\docs")
            Assert.AreEqual(2, correction.Added, "new.md と more")
            Assert.AreEqual(1, correction.Updated, "b.md のサイズ")
            Assert.AreEqual("C:\data\docs\more", correction.NewFolders.Single().Path)
            Assert.IsTrue(fixture.Has("C:\data\docs\new.md"))
            Assert.IsFalse(fixture.Has("C:\data\docs\secret.md"), "隠しはルールどおり入れない")
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\docs\more\deep.md")), "新しいフォルダは配下をスキャンする")
            Assert.IsFalse(fixture.Has("C:\data\gone.md"), "補正するのは表示したフォルダの直下だけ")

            ' 消えた項目は消す。列挙を始めた後にほかの経路が変えた項目は残す
            fixture.Tree.Remove("C:\data\docs\new.md").Remove("C:\data\docs\b.md")
            fixture.Tree.OnEnumerate =
                Sub(path)
                    If path = "C:\data\docs" Then service.Store.Journal.Touch("C:\data\docs\b.md")
                End Sub
            correction = service.CorrectFolder("C:\data\docs")
            fixture.Tree.OnEnumerate = Nothing
            Assert.AreEqual(1, correction.Removed)
            Assert.IsFalse(fixture.Has("C:\data\docs\new.md"))
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"), "列挙の後に変えられた項目は巻き戻さない")

            ' 索引の外・未接続のルートでは何もしない
            Assert.AreEqual(0, service.CorrectFolder("D:\elsewhere").Added)
            fixture.Tree.AddFile("\\nas\share\late.md", 8)
            service.Connections.MarkUnavailable(fixture.Nas, RootConnectionState.Disconnected)
            fixture.Tree.FailEntry("\\nas\share", New IOException("切断"))
            Assert.AreEqual(0, service.CorrectFolder("\\nas\share").Added)
            Assert.IsFalse(fixture.Has("\\nas\share\late.md"))
        End Using
    End Sub

    ''' <summary>
    ''' アプリ内のファイル操作の反映（M3-18）: 名前の変更は、変更監視の知らせなしに（監視しないルートでも）配下を保って差し替える（配下を列挙し直さない）。
    ''' 受け持つルートが替わる名前の変更は、消して、移った先で配下ごと足す。足した・消したフォルダは直下を列挙し直す（現れたフォルダは配下もスキャンする）。
    ''' 索引の外では何もしない。
    ''' </summary>
    <TestMethod>
    Public Sub ReflectsFileOperations()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\data\docs\sub\e.md", 4)
            Dim service As IndexService = fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\docs\sub\e.md"))

            ' 名前の変更（フォルダ）。配下は列挙し直さない
            Dim enumerations As Func(Of Integer) = fixture.CountEnumerations("C:\data\notes\sub")
            fixture.Tree.Rename("C:\data\docs", "C:\data\notes")
            service.ReflectFileOperation(New String() {}, {New KeyValuePair(Of String, String)("C:\data\docs", "C:\data\notes")}).Wait()
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\notes\sub\e.md")), fixture.LogText())
            Assert.IsFalse(fixture.Has("C:\data\docs"))
            Assert.AreEqual(0, enumerations(), "名前の差し替えで済ませる")
            fixture.Tree.OnEnumerate = Nothing

            ' 監視しないルートの名前の変更（ファイル）
            fixture.Tree.Rename("\\nas\share\c.md", "\\nas\share\c2.md")
            service.ReflectFileOperation(New String() {}, {New KeyValuePair(Of String, String)("\\nas\share\c.md", "\\nas\share\c2.md")}).Wait()
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("\\nas\share\c2.md") AndAlso Not fixture.Has("\\nas\share\c.md")))

            ' ルートをまたぐ名前の変更（移動）は、消して、移った先で配下ごと足す
            fixture.Tree.Rename("C:\data\notes\sub", "\\nas\share\sub")
            service.ReflectFileOperation(New String() {}, {New KeyValuePair(Of String, String)("C:\data\notes\sub", "\\nas\share\sub")}).Wait()
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("\\nas\share\sub\e.md") AndAlso Not fixture.Has("C:\data\notes\sub")))

            ' 消した・足した（コピー・新しいフォルダ）フォルダは、直下を列挙し直す
            fixture.Tree.Remove("C:\data\a.md").AddFile("C:\data\copied\x.md", 5)
            service.ReflectFileOperation({"C:\data", "c:\DATA\"}).Wait()
            Assert.IsFalse(fixture.Has("C:\data\a.md"))
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\data\copied\x.md")), "現れたフォルダの配下をスキャンする")

            ' 索引の外では何もしない（例外にしない）
            service.ReflectFileOperation({"D:\elsewhere"}, {New KeyValuePair(Of String, String)("D:\x", "D:\y")}).Wait()
        End Using
    End Sub

    ''' <summary>
    ''' このフォルダ以下を再スキャン（M3-26a）: 配下の差分を当て、配下で見なかった項目を消す（フォルダの外は、なくなっていても消さない。フォルダ自身は残す）。
    ''' ルートそのものはルートの再スキャンに回し、索引の外・索引にないフォルダでは行わない。
    ''' </summary>
    <TestMethod>
    Public Sub RescansFolderSubtree()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\data\docs\sub\e.md", 4)
            Dim service As IndexService = fixture.Restart()
            fixture.Tree.Remove("C:\data\docs\b.md").Remove("C:\data\docs\sub\e.md").AddFile("C:\data\docs\sub\new.md", 5).SetFile("C:\data\docs\sub\new.md", 6)
            fixture.Tree.Remove("C:\data\a.md")
            Dim result As FolderRescanResult = service.RescanFolderAsync("C:\data\docs\").Result
            Assert.AreEqual(FolderRescanOutcome.Rescanned, result.Outcome, fixture.LogText())
            Assert.AreEqual(2, result.Scan.RemovedCount, "b.md と sub\e.md")
            Assert.IsFalse(fixture.Has("C:\data\docs\b.md"))
            Assert.IsFalse(fixture.Has("C:\data\docs\sub\e.md"))
            Assert.IsTrue(fixture.Has("C:\data\docs\sub\new.md"))
            Assert.IsTrue(fixture.Has("C:\data\docs"), "フォルダ自身は残す")
            Assert.IsTrue(fixture.Has("C:\data\a.md"), "フォルダの外は消さない")
            Assert.AreEqual(FolderRescanOutcome.RootQueued, service.RescanFolderAsync("C:\data").Result.Outcome, "ルートはルートの再スキャンに回す")
            Assert.AreEqual(FolderRescanOutcome.NotRescanned, service.RescanFolderAsync("D:\elsewhere").Result.Outcome)
            Assert.AreEqual(FolderRescanOutcome.NotRescanned, service.RescanFolderAsync("C:\data\missing").Result.Outcome, "索引にないフォルダ")
        End Using
    End Sub

    ''' <summary>
    ''' このフォルダ以下を再スキャンの掃除の範囲（M3-26a）: 列挙できなかった配下のフォルダの項目は残す。スキャンの間に、対象のフォルダが索引から消えたら
    ''' 何も消さない（ルート全体の掃除にしない）。
    ''' </summary>
    <TestMethod>
    Public Sub FolderRescanKeepsUnreadableAndMissingScope()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\data\docs\locked\x.md", 4).AddFile("C:\data\docs\open\y.md", 5)
            Dim service As IndexService = fixture.Restart()
            ' 列挙できないフォルダの配下は、なくなったように見えても消さない
            fixture.Tree.FailAt("C:\data\docs\locked", 0, New UnauthorizedAccessException("拒否"))
            fixture.Tree.Remove("C:\data\docs\open\y.md")
            Dim result As FolderRescanResult = service.RescanFolderAsync("C:\data\docs").Result
            Assert.AreEqual(FolderRescanOutcome.Rescanned, result.Outcome, fixture.LogText())
            Assert.IsTrue(fixture.Has("C:\data\docs\locked\x.md"), "列挙できなかった配下は残す")
            Assert.IsFalse(fixture.Has("C:\data\docs\open\y.md"))
            fixture.Tree.FailAt("C:\data\docs\locked", 0, Nothing)

            ' スキャンの間に、対象のフォルダがほかの経路で索引から消えた。ルート全体を掃除しない（なくなった a.md も、掃除では消さない）
            fixture.Tree.Remove("C:\data\a.md")
            fixture.Tree.OnEnumerate =
                Sub(path)
                    If path = "C:\data\docs\open" Then
                        service.Store.Submit(Sub(index) index.Delete(index.FindPath("C:\data\docs"))).Wait()
                    End If
                End Sub
            result = service.RescanFolderAsync("C:\data\docs").Result
            fixture.Tree.OnEnumerate = Nothing
            Assert.IsFalse(fixture.Has("C:\data\docs"))
            Assert.IsTrue(fixture.Has("C:\data\a.md"), "対象のフォルダが消えたら、何も消さない")
        End Using
    End Sub

    ''' <summary>
    ''' 閲覧時補正の細部: フォルダとファイルの入れ替わりは消して足し直す。大文字小文字だけの変更は名前を書き換える（配下は残る）。隠しになった項目は消す。
    ''' 再解析ポイントのフォルダは足すが、配下はスキャンしない（表示しても補正しない）。除外ルールで中に降りないフォルダ・列挙できないフォルダでは何もしない。
    ''' </summary>
    <TestMethod>
    Public Sub CorrectsEdgeCases()
        Using fixture As New Fixture()
            fixture.Settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.ExcludeContents, "cache"))
            fixture.Tree.AddFile("C:\data\cache\x.md", 1)
            Dim service As IndexService = fixture.Restart()

            ' 入れ替わり（docs\b.md がフォルダになった）
            fixture.Tree.Remove("C:\data\docs\b.md").AddFolder("C:\data\docs\b.md")
            Dim swapped As FolderCorrection = service.CorrectFolder("C:\data\docs")
            Assert.AreEqual(1, swapped.Added)
            Assert.IsTrue(service.Store.Read(Function(index) index.IsDirectory(index.FindPath("C:\data\docs\b.md"))), "消して、フォルダとして足し直す")

            ' 大文字小文字だけ（docs → Docs）と、隠しになった項目（a.md）
            Dim deep As Integer = service.Store.Read(Function(index) index.FindPath("C:\data\docs\b.md"))
            fixture.Tree.Rename("C:\data\docs", "C:\data\Docs").SetFile("C:\data\a.md", 1, FileAttributes.Hidden)
            Dim renamed As FolderCorrection = service.CorrectFolder("C:\data")
            Assert.AreEqual(1, renamed.Updated)
            Assert.AreEqual("Docs", service.Store.Read(Function(index) index.GetName(index.FindPath("C:\data\docs"))))
            Assert.AreEqual(deep, service.Store.Read(Function(index) index.FindPath("C:\data\Docs\b.md")), "配下は残る")
            Assert.IsFalse(fixture.Has("C:\data\a.md"), "隠しになったので消す")

            ' 再解析ポイントのフォルダ
            fixture.Tree.AddFolder("C:\data\link", FileAttributes.ReparsePoint).AddFile("C:\data\link\inside.md", 2)
            Dim linked As FolderCorrection = service.CorrectFolder("C:\data")
            Assert.IsTrue(fixture.Has("C:\data\link"))
            Assert.AreEqual(0, linked.NewFolders.Count, "再解析ポイントには降りない")
            Assert.AreEqual(0, service.CorrectFolder("C:\data\link").Added)
            Assert.IsFalse(fixture.Has("C:\data\link\inside.md"))

            ' 中身を除外したフォルダ・列挙できないフォルダ
            Assert.AreEqual(0, service.CorrectFolder("C:\data\cache").Added)
            Assert.IsFalse(fixture.Has("C:\data\cache\x.md"))
            fixture.Tree.AddFile("C:\data\Docs\more.md", 3).FailAt("C:\data\Docs", 0, New IOException("切断"))
            Dim failed As FolderCorrection = service.CorrectFolder("C:\data\Docs")
            Assert.AreEqual(0, failed.Added + failed.Removed)
            Assert.IsTrue(fixture.Has("C:\data\Docs\b.md"), "列挙できなければ、索引は変えない")
        End Using
    End Sub

    ''' <summary>
    ''' 検索の範囲にしたフォルダの状況（02 §3.3、M1-88）: 中身が索引の対象なら Indexed。ルートの外・中身を除外したフォルダ・階層制限の末端・再解析ポイント・
    ''' 完全除外のフォルダは NotIndexed。中身が対象でなくても、中に別のルートがあれば Partial。判定は閲覧時補正と同じ。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsScopeCoverage()
        Using fixture As New Fixture()
            fixture.Settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.ExcludeContents, "cache"))
            fixture.Settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "trash"))
            fixture.Settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.DepthLimit, "C:\data\deep", 1))
            fixture.Tree.AddFile("C:\data\cache\x.md", 1).AddFile("C:\data\trash\y.md", 1).AddFile("C:\data\deep\one\two\z.md", 1).
                AddFolder("C:\data\link", FileAttributes.ReparsePoint).AddFile("C:\data\link\inside.md", 2)
            Dim service As IndexService = fixture.Restart()
            Dim coverage As Func(Of String, ScopeCoverage) = Function(folder) service.Store.Read(Function(index) service.GetScopeCoverage(index, folder))
            For Each folder As String In {"C:\data", "c:\DATA\docs\", "C:\data\deep", "\\nas\share"}
                Assert.AreEqual(ScopeCoverage.Indexed, coverage(folder), folder)
            Next
            For Each folder As String In {"C:\data\cache", "C:\data\trash", "C:\data\deep\one", "C:\data\link", "D:\elsewhere", "relative"}
                Assert.AreEqual(ScopeCoverage.NotIndexed, coverage(folder), folder)
            Next
            Assert.AreEqual(ScopeCoverage.Partial, coverage("C:\"), "中に C:\data がある")
        End Using
    End Sub

    ''' <summary>パスが使えるルートの中か（利用を記録する表記をそろえる。07 §1 #71、M1-91）。ルートそのもの・中は True、外・相対パスは False。</summary>
    <TestMethod>
    Public Sub TellsWhetherPathIsInsideRoot()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            For Each path As String In {"C:\data", "c:\DATA\docs\b.md", "\\nas\share", "\\NAS\share\c.md", "C:\data\not-scanned-yet"}
                Assert.IsTrue(service.IsInsideRoot(path), path)
            Next
            For Each path As String In {"C:\", "C:\database", "D:\data", "\\nas\other", "relative\path", ""}
                Assert.IsFalse(service.IsInsideRoot(path), path)
            Next
        End Using
    End Sub

    ''' <summary>
    ''' 無効にしたルート（とサブルート）は、使えるルートとして扱わない（範囲は「対象外」、外側のルートは「一部だけ」、ルートの中ではない。M1 のレビュー）。
    ''' </summary>
    <TestMethod>
    Public Sub TreatsDisabledRootsAsNotIndexed()
        Using fixture As New Fixture()
            fixture.Nas.Enabled = False
            Dim docs As IndexRoot = IndexRoot.Create("C:\data\docs", RootKind.Folder)
            docs.Enabled = False
            fixture.Settings.Indexing.Roots.Add(docs)
            Dim service As IndexService = fixture.Restart()
            Dim coverage As Func(Of String, ScopeCoverage) = Function(folder) service.Store.Read(Function(index) service.GetScopeCoverage(index, folder))
            Assert.AreEqual(ScopeCoverage.NotIndexed, coverage("\\nas\share"))
            Assert.AreEqual(ScopeCoverage.NotIndexed, coverage("C:\data\docs"), "無効にしたサブルートの範囲は、外側でも索引しない")
            Assert.AreEqual(ScopeCoverage.Indexed, coverage("C:\data"))
            Assert.AreEqual(ScopeCoverage.Partial, coverage("C:\"), "中にある有効なルートは C:\data だけ")
            Assert.IsFalse(service.IsInsideRoot("\\nas\share\c.md"))
            Assert.IsFalse(service.IsInsideRoot("C:\data\docs\b.md"))
            Assert.IsTrue(service.IsInsideRoot("C:\data\a.md"))
        End Using
    End Sub

    ''' <summary>
    ''' 未接続（フォルダがないときも）のルートの番号を返す（検索結果のグレー表示。02 §2.7、M1-90）。つながったら外れる。接続の状態が変わったら知らせる
    ''' （本文索引の突き合わせ。M4-180）。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsUnavailableRootIds()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Dim changes As Integer = 0
            AddHandler service.RootConnectionChanged, Sub(sender, e) Threading.Interlocked.Increment(changes)
            Assert.AreEqual(0, service.GetUnavailableRootIds().Count)
            Dim nasId As UShort = service.Store.Read(Function(index) index.GetRootId(index.FindPath("\\nas\share")))
            Dim dataId As UShort = service.Store.Read(Function(index) index.GetRootId(index.FindPath("C:\data")))
            Assert.AreNotEqual(nasId, dataId)
            ' 状態を変えるたびに知らせる（起動の接続の確かめが別に知らせることがあるので、増えたかを見る）
            Dim before As Integer = Threading.Volatile.Read(changes)
            service.Connections.MarkUnavailable(fixture.Nas, RootConnectionState.Disconnected)
            CollectionAssert.AreEquivalent({nasId}, service.GetUnavailableRootIds().ToArray())
            Assert.IsTrue(Threading.Volatile.Read(changes) > before, "未接続になったら知らせる")
            before = Threading.Volatile.Read(changes)
            service.Connections.MarkUnavailable(fixture.Data, RootConnectionState.Missing)
            CollectionAssert.AreEquivalent({nasId, dataId}, service.GetUnavailableRootIds().ToArray())
            Assert.IsTrue(Threading.Volatile.Read(changes) > before, "フォルダがなくなったら知らせる")
            before = Threading.Volatile.Read(changes)
            service.Connections.MarkConnected(fixture.Nas)
            CollectionAssert.AreEquivalent({dataId}, service.GetUnavailableRootIds().ToArray())
            Assert.IsTrue(Threading.Volatile.Read(changes) > before, "つながったら知らせる")
        End Using
    End Sub

    ''' <summary>
    ''' ルートの設定が不確か（設定ファイルを読めず、ルートが 0 件の既定値で起動したなど）なら、スナップショットを読み込んで検索はできるが、ルートの項目を
    ''' 消さず、スキャン・保存・開けなかった項目の削除もしない（04 §4.6、M1-99a）。設定を読めた次の起動では、元どおりに続く。
    ''' </summary>
    <TestMethod>
    Public Sub HoldsIndexWhenRootsAreUncertain()
        Using fixture As New Fixture()
            fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            Dim roots As List(Of IndexRoot) = fixture.Settings.Indexing.Roots.ToList()
            fixture.Settings.Indexing.Roots.Clear()
            fixture.HoldReason = "索引の更新を止めています（テスト）"
            Dim listings As Func(Of Integer) = fixture.CountEnumerations("C:\data")
            Dim service As IndexService = fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"), "ルートが 0 件でも、項目を消さない")
            Assert.IsTrue(fixture.Has("\\nas\share\c.md"))
            Assert.AreEqual(0, listings(), "スキャンしない")
            Assert.AreEqual(fixture.HoldReason, service.HoldReason)
            Assert.AreEqual(fixture.HoldReason, service.GetStatus().WatchText, "ステータスバーにわけを出す")
            Assert.IsNull(service.GetFullTextRootIds(), "止めている間は、本文索引のルートも決めない（本文索引の文書を消さない。M3-49）")
            Assert.IsFalse(service.SaveSnapshot(), "スナップショットを上書きしない")
            fixture.Tree.Remove("C:\data\a.md")
            Assert.AreEqual(MissingItemOutcome.NotIndexed, service.RemoveIfMissing("C:\data\a.md", New IO.FileNotFoundException()))
            Assert.IsTrue(fixture.Has("C:\data\a.md"), "開けなかった項目も消さない")
            fixture.Tree.AddFile("C:\data\new.md", 4)
            service.CorrectFolder("C:\data")
            Assert.IsFalse(fixture.Has("C:\data\new.md"), "閲覧時補正もしない")
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            Assert.IsFalse(service.SaveSnapshotIfChanged())
            ' 設定を読めた次の起動では、元どおり（止めていた間のスナップショットはそのまま）
            For Each root As IndexRoot In roots
                fixture.Settings.Indexing.Roots.Add(root)
            Next
            fixture.HoldReason = Nothing
            service = fixture.Restart()
            Assert.IsNull(service.HoldReason)
            Assert.IsNotNull(service.GetFullTextRootIds(), "ふつうの起動では、ルートを決める")
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
        End Using
    End Sub

    ''' <summary>名前が name の項目の数（削除済みを除く）。</summary>
    Private Shared Function CountNamed(service As IndexService, name As String) As Integer
        Return service.Store.Read(
            Function(index)
                Dim count As Integer = 0
                For i As Integer = 0 To index.Count - 1
                    If Not index.IsDeleted(i) AndAlso index.GetName(i) = name Then count += 1
                Next
                Return count
            End Function)
    End Function

    ''' <summary>
    ''' 設定の差し替え（04 §4.6、M1-100）: 外したルートの項目を消し、足したルートをスキャンし、差し替えたことを知らせる。終えたスキャンは新しい設定の
    ''' ハッシュで記録するので、起動し直しても、もうスキャンしない。
    ''' </summary>
    <TestMethod>
    Public Sub AppliesAddedAndRemovedRoots()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\other\x.md", 5)
            Dim service As IndexService = fixture.Restart()
            Assert.IsTrue(fixture.Has("\\nas\share\c.md"))
            Dim changed As Integer = 0
            AddHandler service.ConfigurationChanged, Sub(sender, e) Interlocked.Increment(changed)
            fixture.Settings.Indexing.Roots.Remove(fixture.Nas)
            Dim other As IndexRoot = IndexRoot.Create("C:\other", RootKind.Folder)
            other.Rescan = RescanPolicy.Interval
            other.RescanIntervalHours = 24
            fixture.Settings.Indexing.Roots.Add(other)
            service.ApplySettings(fixture.Settings)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsFalse(fixture.Has("\\nas\share\c.md"), "外したルートの項目を消す")
            Assert.IsTrue(fixture.Has("C:\other\x.md"), "足したルートをスキャンする")
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"), "変わらないルートはそのまま")
            Assert.AreEqual(1, changed)
            Assert.AreEqual(2, service.GetStatus().RootCount)
            Dim listings As Func(Of Integer) = fixture.CountEnumerations("C:\other")
            fixture.Restart()
            Assert.AreEqual(0, listings(), "設定どおりと記録したので、起動し直してもスキャンしない")
            Assert.IsFalse(fixture.Has("\\nas\share\c.md"))
        End Using
    End Sub

    ''' <summary>除外ルールを変えたとき、「今すぐ」ならすぐスキャンし、「次の起動時」なら次の起動でスキャンする（ハッシュを空にしておく）。</summary>
    <TestMethod>
    Public Sub AppliesRuleChangeNowOrAtNextStart()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            fixture.Settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "docs"))
            service.ApplySettings(fixture.Settings, rescanNow:=False)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"), "次の起動時なら、まだスキャンしない")
            service = fixture.Restart()
            Assert.IsFalse(fixture.Has("C:\data\docs\b.md"), "次の起動でスキャンして、除外した")
            fixture.Settings.Indexing.Rules.Clear()
            service.ApplySettings(fixture.Settings)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"), "ルールを外して、今すぐスキャンした")
        End Using
    End Sub

    ''' <summary>
    ''' 「次の起動時」を選んだら、新しいルート・サブルートは、この起動の間はスキャンしない（方針の期限でも）。サブルートの範囲は外側の木に残す（穴をあけない）。
    ''' 次の起動でスキャンする。
    ''' </summary>
    <TestMethod>
    Public Sub DefersNewRootsUntilNextStart()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\other\x.md", 5)
            Dim service As IndexService = fixture.Restart()
            fixture.Settings.Indexing.Roots.Add(IndexRoot.Create("C:\other", RootKind.Folder))
            fixture.Settings.Indexing.Roots.Add(IndexRoot.Create("C:\data\docs", RootKind.Folder))
            service.ApplySettings(fixture.Settings, rescanNow:=False)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            ' 方針の期限の確かめ（50 ms ごと）を何回か回しても、スキャンしない（否定の確認: まだ起きていないこと）
            Thread.Sleep(400)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsFalse(fixture.Has("C:\other\x.md"), "次の起動時なら、新しいルートはまだスキャンしない")
            Assert.AreEqual("次の起動でスキャン", service.GetRootSummaries()("C:\other").Text)
            Assert.AreEqual("次の起動でスキャン", service.GetRootSummaries()("C:\data\docs").Text)
            Assert.AreEqual(1, CountNamed(service, "b.md"), "サブルートの範囲は外側の木に残す")
            service = fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\other\x.md"), "次の起動でスキャンした")
            Assert.AreEqual(1, CountNamed(service, "b.md"), "サブルートにしても、2 度出さない")
        End Using
    End Sub

    ''' <summary>
    ''' すべて再構築（02 §2.6、M1-102）: つながっているルートの項目を消して空からスキャンし直す（終わるまで項目は消えている）。未接続のルートの項目は残す。
    ''' </summary>
    <TestMethod>
    Public Sub RebuildsConnectedRootsAndKeepsUnavailable()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            fixture.Tree.FailEntry("\\nas\share", New IOException("切断"))
            service.Connections.MarkUnavailable(fixture.Nas, RootConnectionState.Disconnected)
            ' C:\data の列挙を遅らせて、その間に項目が消えていることを確かめる
            Dim listed As Func(Of Integer) = fixture.CountEnumerations("C:\data", delay:=500)
            service.RebuildAll()
            Assert.IsTrue(Fixture.Eventually(Function() listed() > 0), fixture.LogText())
            Assert.IsFalse(fixture.Has("C:\data\a.md"), "空からスキャンし直す（終わるまで、項目は消えている）")
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsTrue(fixture.Has("C:\data\a.md"), fixture.LogText())
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            Assert.AreEqual(1, CountNamed(service, "a.md"), "2 度出さない")
            Assert.AreEqual("4 件", service.GetRootSummaries()("C:\data").Text)
            Assert.IsTrue(fixture.Has("\\nas\share\c.md"), "未接続のルートの項目は残す")
            StringAssert.Contains(fixture.LogText(), "すべて再構築: 1 個のルートを空からスキャンし直す（未接続の 1 個は項目を残す）")
        End Using
    End Sub

    ''' <summary>
    ''' すべて再構築が、設定の差し替え（「次の起動時」）を待っている間に走っても、消した項目を消えたままにしない（差し替えのために止めたスキャンは、
    ''' 延期にしても必ずやり直す。M1-102 のレビュー）。
    ''' </summary>
    <TestMethod>
    Public Sub RebuildIsRedoneWhenApplyingForNextStart()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            ' 作業のスレッドを、遅いスキャンでふさいでおく（その間に、再構築と差し替えを同じ列に並べる）
            Dim listed As Func(Of Integer) = fixture.CountEnumerations("\\nas\share", delay:=500)
            service.RescanNow(fixture.Nas)
            Assert.IsTrue(Fixture.Eventually(Function() listed() > 0))
            service.RebuildAll()
            fixture.Settings.Indexing.Rules.Add(New ExclusionRule(ExclusionKind.Exclude, "*.tmp"))
            service.ApplySettings(fixture.Settings, rescanNow:=False)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsTrue(fixture.Has("C:\data\a.md"), fixture.LogText())
            Assert.IsTrue(fixture.Has("\\nas\share\c.md"), fixture.LogText())
        End Using
    End Sub

    ''' <summary>設定画面の「再スキャン」（M1-102）: 「次の起動時」を選んだルートも、求められたらスキャンする。未接続のルートは何もしない。</summary>
    <TestMethod>
    Public Sub RescansRootOnRequest()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\other\x.md", 5)
            Dim service As IndexService = fixture.Restart()
            fixture.Settings.Indexing.Roots.Add(IndexRoot.Create("C:\other", RootKind.Folder))
            service.ApplySettings(fixture.Settings, rescanNow:=False)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsFalse(fixture.Has("C:\other\x.md"))
            ' 設定の別の写しを渡してよい（パスで突き合わせる）
            service.RescanNow(IndexRoot.Create("C:\other", RootKind.Folder))
            Assert.IsTrue(Fixture.Eventually(Function() fixture.Has("C:\other\x.md")), fixture.LogText())
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual("2 件", service.GetRootSummaries()("C:\other").Text)

            fixture.Tree.AddFile("\\nas\share\late.md", 8)
            fixture.Tree.FailEntry("\\nas\share", New IOException("切断"))
            service.Connections.MarkUnavailable(fixture.Nas, RootConnectionState.Disconnected)
            service.RescanNow(fixture.Nas)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsFalse(fixture.Has("\\nas\share\late.md"), "未接続のルートは再スキャンしない")
        End Using
    End Sub

    ''' <summary>ルートごとの状態（設定ウィンドウの状態の列。M1-100a）: 件数・未接続・フォルダがない・未スキャン・スキャン中・次の起動でスキャン。</summary>
    <TestMethod>
    Public Sub SummarizesRoots()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Dim summaries As Dictionary(Of String, RootSummary) = service.GetRootSummaries()
            Assert.AreEqual(2, summaries.Count)
            Assert.AreEqual("4 件", summaries("C:\data").Text, "ルートの項目の数（C:\data・a.md・docs・b.md）")
            service.Connections.MarkUnavailable(fixture.Nas, RootConnectionState.Disconnected)
            Assert.AreEqual("未接続", service.GetRootSummaries()("\\nas\share").Text)
            service.Connections.MarkUnavailable(fixture.Data, RootConnectionState.Missing)
            Assert.AreEqual("フォルダがない", service.GetRootSummaries()("C:\data").Text)
            Assert.AreEqual("未スキャン", New RootSummary("D:\x", RootConnectionState.Connected, 0, False, False, False).Text)
            Assert.AreEqual("スキャン中", New RootSummary("D:\x", RootConnectionState.Connected, 0, False, True, False).Text)
            Assert.AreEqual("次の起動でスキャン", New RootSummary("D:\x", RootConnectionState.Connected, 5, True, False, True).Text)
        End Using
    End Sub

    ''' <summary>更新を止めていたら（M1-99a）、差し替えで止めた状態を外し、設定のルートで起動の流れの 2 以降を行う。</summary>
    <TestMethod>
    Public Sub ReleasesHoldOnApply()
        Using fixture As New Fixture()
            fixture.Restart()
            Dim roots As List(Of IndexRoot) = fixture.Settings.Indexing.Roots.ToList()
            fixture.Settings.Indexing.Roots.Clear()
            fixture.HoldReason = "止めている"
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual("止めている", service.HoldReason)
            Assert.IsNull(service.GetFullTextRootIds())
            Dim configured As Integer = 0
            AddHandler service.RootsConfigured, Sub(sender, e) Interlocked.Increment(configured)
            fixture.Tree.AddFile("C:\other\x.md", 5)
            For Each root As IndexRoot In roots
                fixture.Settings.Indexing.Roots.Add(root)
            Next
            fixture.Settings.Indexing.Roots.Add(IndexRoot.Create("C:\other", RootKind.Folder))
            service.ApplySettings(fixture.Settings)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsNull(service.HoldReason)
            Assert.AreEqual(1, Volatile.Read(configured), "止めた状態を外したら、ルートを決めたことを知らせる（本文索引が突き合わせる。M3-49）")
            Assert.IsNotNull(service.GetFullTextRootIds())
            Assert.IsTrue(fixture.Has("C:\other\x.md"), "新しいルートをスキャンした")
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"), "前からのルートの項目は残る")
            Assert.AreNotEqual(String.Empty, service.GetStatus().WatchText, "監視を始めた")
            Assert.IsTrue(service.SaveSnapshot(), "保存できる")
            fixture.HoldReason = Nothing
        End Using
    End Sub

    ''' <summary>
    ''' 止めている間の適用で消えるルート（04 §4.6、07 §4 の 5、M4-189）: 読み込んだスナップショットにあって、適用する設定にない・無効なルートを、
    ''' 最後にスキャンしたときの件数とともに返す。止めていなければ空。スナップショットがなかったときも空。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsRootsRemovedByApplyWhileHeld()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(0, service.HeldRootRemovals(New IndexingSettings()).Count, "止めていなければ確かめない")
            fixture.HoldReason = "止めている"
            service = fixture.Restart()

            Dim onlyData As New IndexingSettings()
            onlyData.Roots.Add(IndexRoot.Create("C:\data", RootKind.Folder))
            Dim removed As IReadOnlyList(Of SnapshotRoot) = service.HeldRootRemovals(onlyData)
            Assert.AreEqual(1, removed.Count)
            Assert.AreEqual("\\nas\share", removed(0).Path)
            Assert.IsTrue(removed(0).EntryCount >= 1, "最後にスキャンしたときの件数（\\nas\share\c.md を含む）")

            Dim empty As IReadOnlyList(Of SnapshotRoot) = service.HeldRootRemovals(New IndexingSettings())
            Assert.AreEqual(2, empty.Count, "既定値（ルート 0 件）なら、すべてのルートが消える")

            Dim disabled As IndexingSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(fixture.Settings)).Indexing
            disabled.Roots.Single(Function(root) root.Path = "\\nas\share").Enabled = False
            Assert.AreEqual("\\nas\share", service.HeldRootRemovals(disabled).Single().Path, "無効にしたルートも消える")
            Assert.AreEqual(0, service.HeldRootRemovals(fixture.Settings.Indexing).Count, "同じルートなら消えない（除外ルールが変わってもスキャンし直すだけ）")

            ' 読み込み終える前（以前のルートがまだ分からない）は Nothing。読み込みの後の LOH の圧縮（以前のルートを覚える前）で止める
            Using entered As New ManualResetEventSlim(False), release As New ManualResetEventSlim(False)
                fixture.OnCompact = Sub()
                                        entered.Set()
                                        release.Wait(TimeSpan.FromSeconds(20))
                                    End Sub
                Try
                    service = fixture.StartOnly()
                    Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(20)), "スナップショットを読み込まない")
                    Assert.IsNull(service.HeldRootRemovals(New IndexingSettings()), "読み込み終える前は分からない")
                Finally
                    release.Set()
                End Try
                Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)), "起動の流れが終わらない")
                fixture.OnCompact = Nothing
            End Using
            Assert.AreEqual(2, service.HeldRootRemovals(New IndexingSettings()).Count, "読み込み終えたら分かる")

            ' スナップショットがなければ、以前のルートは 0 個
            File.Delete(fixture.SnapshotPath)
            service.Dispose()
            fixture.Service = Nothing
            service = fixture.Restart()
            Assert.AreEqual(SnapshotLoadStatus.NotFound, service.SnapshotStatus)
            Assert.AreEqual(0, service.HeldRootRemovals(New IndexingSettings()).Count)
            fixture.HoldReason = Nothing
        End Using
    End Sub

    ''' <summary>
    ''' サブルートを足すと、外側の木からその範囲を先に消してから内側をスキャンする（同じ項目を 2 度出さない）。外すと、範囲が欠けないよう、「次の起動時」でも
    ''' 外側をスキャンする。
    ''' </summary>
    <TestMethod>
    Public Sub AppliesSubrootWithoutDuplicatesOrGaps()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Dim inner As IndexRoot = IndexRoot.Create("C:\data\docs", RootKind.Folder)
            fixture.Settings.Indexing.Roots.Add(inner)
            service.ApplySettings(fixture.Settings)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(1, CountNamed(service, "b.md"), "サブルートを足しても、2 度出さない")
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            Assert.IsTrue(fixture.Has("C:\data\a.md"))
            fixture.Settings.Indexing.Roots.Remove(inner)
            service.ApplySettings(fixture.Settings, rescanNow:=False)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(1, CountNamed(service, "b.md"), "サブルートを外しても、範囲を欠かさない")
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
        End Using
    End Sub

    ''' <summary>パスが未接続のルートの中か（02 §2.7 の「場所の状態」、M1-98a）。ルートの外・つながっているルートの中は False。</summary>
    <TestMethod>
    Public Sub TellsWhetherPathIsInUnavailableRoot()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Assert.IsFalse(service.IsInUnavailableRoot("\\nas\share\docs"))
            service.Connections.MarkUnavailable(fixture.Nas, RootConnectionState.Disconnected)
            Assert.IsTrue(service.IsInUnavailableRoot("\\nas\share\docs\a.md"))
            Assert.IsTrue(service.IsInUnavailableRoot("\\NAS\share"), "ルートそのものも。大文字小文字は区別しない")
            Assert.IsFalse(service.IsInUnavailableRoot("C:\data\docs"), "つながっているルート")
            Assert.IsFalse(service.IsInUnavailableRoot("E:\elsewhere"), "ルートの外")
            Assert.IsFalse(service.IsInUnavailableRoot("relative\path"))
            service.Connections.MarkUnavailable(fixture.Data, RootConnectionState.Missing)
            Assert.IsTrue(service.IsInUnavailableRoot("C:\data\docs"), "ルートのフォルダがないときも")
            service.Connections.MarkConnected(fixture.Nas)
            Assert.IsFalse(service.IsInUnavailableRoot("\\nas\share\docs\a.md"))
        End Using
    End Sub

    ''' <summary>補正が走っている間に同じフォルダを頼まれたら、すぐに戻り、走っている補正が終わった後にもう一度列挙して当てる。</summary>
    <TestMethod>
    Public Sub RepeatsCorrectionRequestedWhileRunning()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Dim listings As Integer = 0
            Dim during As FolderCorrection = Nothing
            fixture.Tree.OnEnumerate =
                Sub(path)
                    If path <> "C:\data\docs" Then Return
                    If Interlocked.Increment(listings) = 1 Then
                        ' 1 回目の列挙の最中に、変更と、同じフォルダの補正の頼みが届いた
                        fixture.Tree.AddFile("C:\data\docs\late.md", 9)
                        during = Task.Run(Function() service.CorrectFolder("C:\data\docs")).Result
                    End If
                End Sub
            Dim result As FolderCorrection = service.CorrectFolder("C:\data\docs")
            fixture.Tree.OnEnumerate = Nothing
            Assert.AreEqual(0, during.Added, "走っている間の頼みは、すぐに戻る")
            Assert.AreEqual(2, listings, "終わった後に、もう一度列挙する")
            Assert.IsTrue(fixture.Has("C:\data\docs\late.md"))
            Assert.AreEqual(1, result.Added)
        End Using
    End Sub

    ''' <summary>
    ''' 開けなかった項目を索引から消すのは、「見つからない」で、確かめ直しても見つからず、親フォルダにアクセスできるときだけ（02 §2.7、M1-60）。
    ''' 「切断」「アクセス拒否」「確かめ直したらあった」「親にアクセスできない（ない・切断・止まった）」では消さない。
    ''' </summary>
    <TestMethod>
    Public Sub RemovesOnlyMissingItems()
        Using fixture As New Fixture()
            fixture.ConnectionTimeout = TimeSpan.FromMilliseconds(500)
            Dim service As IndexService = fixture.Restart()

            ' 切断・アクセス拒否では消さない（本当になくても）
            fixture.Tree.Remove("C:\data\a.md")
            Assert.AreEqual(MissingItemOutcome.NotMissing, service.RemoveIfMissing("C:\data\a.md", New IOException("ネットワーク名が見つかりません")))
            Assert.AreEqual(MissingItemOutcome.NotMissing, service.RemoveIfMissing("C:\data\a.md", New UnauthorizedAccessException("拒否")))
            Assert.IsTrue(fixture.Has("C:\data\a.md"))
            ' 見つからず、親にアクセスできる: 消す
            Assert.AreEqual(MissingItemOutcome.Removed, service.RemoveIfMissing("C:\data\a.md", New FileNotFoundException("ない")))
            Assert.IsFalse(fixture.Has("C:\data\a.md"))
            Assert.AreEqual(MissingItemOutcome.NotIndexed, service.RemoveIfMissing("C:\data\a.md", New FileNotFoundException("ない")))

            ' 「見つからない」と言われても、確かめ直したらあれば消さない。確かめ直しで拒否・切断なら、見つからないとは言えないので消さない
            Assert.AreEqual(MissingItemOutcome.NotMissing, service.RemoveIfMissing("C:\data\docs\b.md", New FileNotFoundException("ない")))
            fixture.Tree.FailEntry("C:\data\docs\b.md", New UnauthorizedAccessException("拒否"))
            Assert.AreEqual(MissingItemOutcome.NotMissing, service.RemoveIfMissing("C:\data\docs\b.md", New FileNotFoundException("ない")))
            fixture.Tree.FailEntry("C:\data\docs\b.md", New IOException("切断"))
            Assert.AreEqual(MissingItemOutcome.NotMissing, service.RemoveIfMissing("C:\data\docs\b.md", New FileNotFoundException("ない")))
            fixture.Tree.FailEntry("C:\data\docs\b.md", Nothing)
            ' 親がフォルダでない（同じ名前のファイルに替わった）: 消さない
            fixture.Tree.Remove("C:\data\docs").AddFile("C:\data\docs", 1)
            Assert.AreEqual(MissingItemOutcome.ParentUnavailable, service.RemoveIfMissing("C:\data\docs\b.md", New FileNotFoundException("ない")))
            ' 親（docs）ごとない: 消さない（ドライブや共有が外れたのかもしれない）
            fixture.Tree.Remove("C:\data\docs")
            Assert.AreEqual(MissingItemOutcome.ParentUnavailable, service.RemoveIfMissing("C:\data\docs\b.md", New DirectoryNotFoundException("ない")))
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            ' フォルダ（docs）は、親（ルート）にアクセスできるので、配下ごと消す。Win32 のエラー番号 3（パスが見つからない）でもよい
            Assert.AreEqual(MissingItemOutcome.Removed, service.RemoveIfMissing("C:\data\docs", New ComponentModel.Win32Exception(3)))
            Assert.IsFalse(fixture.Has("C:\data\docs\b.md"))

            ' 親が切断・応答しない: 消さない。ルートそのものは消さない
            fixture.Tree.Remove("\\nas\share\c.md").FailEntry("\\nas\share", New IOException("切断"))
            Assert.AreEqual(MissingItemOutcome.ParentUnavailable, service.RemoveIfMissing("\\nas\share\c.md", New FileNotFoundException("ない")))
            fixture.Tree.FailEntry("\\nas\share", Nothing)
            Using release As New ManualResetEventSlim(False)
                fixture.Tree.OnGetAttributes = Sub(path) release.Wait(TimeSpan.FromSeconds(10))
                Try
                    Assert.AreEqual(MissingItemOutcome.ParentUnavailable, service.RemoveIfMissing("\\nas\share\c.md", New FileNotFoundException("ない")))
                Finally
                    release.Set()
                    fixture.Tree.OnGetAttributes = Nothing
                End Try
            End Using
            Assert.IsTrue(fixture.Has("\\nas\share\c.md"))
            Assert.AreEqual(MissingItemOutcome.NotIndexed, service.RemoveIfMissing("C:\data", New DirectoryNotFoundException("ない")), "ルートは消さない")
            ' Win32 のエラー番号 2（ファイルが見つからない。ShellExecuteEx などから）でもよい
            Assert.AreEqual(MissingItemOutcome.Removed, service.RemoveIfMissingAsync("\\nas\share\c.md", New ComponentModel.Win32Exception(2)).Result)
        End Using
    End Sub

    ''' <summary>
    ''' ステータスバー向けの状態（M1-61）: 件数・監視しているルート・未接続のルート・走っているスキャンの進捗・最後に終わったスキャン。変わったら知らせる。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsStatus()
        Using fixture As New Fixture()
            fixture.Tree.FailEntry("\\nas\share", New IOException("切断"))
            Dim changes As Integer = 0
            Dim scanning As IndexStatus = Nothing
            Dim service As IndexService = fixture.StartOnly()
            AddHandler service.StatusChanged,
                Sub(sender, e)
                    Interlocked.Increment(changes)
                    Dim status As IndexStatus = service.GetStatus()
                    If status.Scans.Count > 0 Then Volatile.Write(scanning, status)
                End Sub
            fixture.CountEnumerations("C:\data\docs", delay:=300)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Dim final As IndexStatus = service.GetStatus()
            Assert.IsTrue(final.Loaded)
            Assert.AreEqual(4, final.EntryCount, "C:\data・a.md・docs・b.md（ルートも数える）。共有は未接続なので入っていない")
            Assert.AreEqual(2, final.RootCount)
            Assert.AreEqual(1, final.WatchingCount)
            Assert.AreEqual(1, final.UnavailableCount)
            Assert.AreEqual(0, final.Scans.Count)
            Assert.AreEqual("C:\data スキャン完了", final.ScanText)
            Assert.IsTrue(Volatile.Read(changes) > 0)
            Assert.IsNotNull(Volatile.Read(scanning), "スキャンの最中の状態も知らせる")
            Assert.AreEqual("C:\data", scanning.Scans.Single().Job.RootFolder)
        End Using
    End Sub

    ''' <summary>スナップショットを読めなかった（使用中など）ときは、空の索引で始め、同じファイルを上書きしない（M1-41）。</summary>
    ''' <summary>
    ''' 読み込むだけ（Markdown から起動したとき。04 §10、M2-57）: スナップショットは読み込んで検索に使えるが、起動時の再スキャン・監視はせず、
    ''' 保存もしない（ルートの情報がないため）。続けると、起動の流れの 2 以降を 1 回だけ行う。
    ''' </summary>
    <TestMethod>
    Public Sub LoadsOnlyUntilContinued()
        Using fixture As New Fixture()
            fixture.Restart()
            Dim listings As Func(Of Integer) = fixture.CountEnumerations("\\nas\share")
            fixture.LoadOnly = True
            fixture.StartOnly()
            Dim service As IndexService = fixture.Service
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(SnapshotLoadStatus.Loaded, service.SnapshotStatus)
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"), "スナップショットは検索に使える")
            Assert.AreEqual(0, listings(), "起動時の再スキャンをしない")
            Assert.IsNull(fixture.Factory.Find("C:\data"), "監視しない")
            Assert.IsNull(service.Connections, "接続を確かめない")
            Assert.IsFalse(service.SaveSnapshot(), "ルートの情報がないので保存しない")
            StringAssert.Contains(fixture.LogText(), "読み込むだけにする")
            Assert.IsNull(service.GetFullTextRootIds(), "ルートを決める前は、本文索引のルートは決まっていない（空ではない。M3-49）")
            Assert.IsFalse(service.IsRootLayoutReady, "ルートを決める前は、範囲の対象かを判定できない（M4-23）")
            Dim configured As Integer = 0
            AddHandler service.RootsConfigured, Sub(sender, e) Interlocked.Increment(configured)
            service.ContinueStartup()
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(1, Volatile.Read(configured), "続けると、ルートを決めたことを知らせる")
            Assert.IsNotNull(service.GetFullTextRootIds())
            Assert.IsTrue(service.IsRootLayoutReady)
            Assert.IsTrue(Fixture.Eventually(Function() listings() = 1), "続けると、起動時の再スキャンをする")
            Assert.IsNotNull(fixture.Factory.Find("C:\data"), "続けると監視する")
            Assert.IsTrue(service.SaveSnapshot())
            ' 2 回目は何もしない
            service.ContinueStartup()
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(1, listings())
            ' 続けた後のスナップショットは、ルートの情報を持つ（次の普通の起動で、ルートを外したものとして消さない）
            fixture.LoadOnly = False
            fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\docs\b.md"))
            Assert.IsTrue(fixture.Has("\\nas\share\c.md"))
        End Using
    End Sub

    ''' <summary>読み込むだけの間に設定を差し替えると、先に起動の流れの 2 以降を行ってから差し替える。スナップショットがないときも、保存しない。</summary>
    <TestMethod>
    Public Sub ContinuesStartupBeforeApplyingSettings()
        Using fixture As New Fixture()
            fixture.LoadOnly = True
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(SnapshotLoadStatus.NotFound, service.SnapshotStatus)
            Assert.IsFalse(service.SaveSnapshotIfChanged(), "読み込むだけの間は、空の索引を書かない")
            Assert.IsFalse(File.Exists(fixture.SnapshotPath))
            Assert.IsFalse(fixture.Has("C:\data\a.md"))
            service.ApplySettings(fixture.Settings)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsTrue(fixture.Has("C:\data\a.md"), "起動の流れの 2 以降でスキャンした")
            Assert.IsNotNull(service.Connections)
            Assert.IsTrue(File.Exists(fixture.SnapshotPath), "空から作ったので書き直した")
        End Using
    End Sub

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

    ''' <summary>
    ''' ルートごとの統計（設定ウィンドウの索引のページ。02 §2.6。M3-43）: スキャンした後は、フォルダ・ファイルの数、最終スキャン、所要時間、飛ばしたフォルダの数、
    ''' 状態が取れる。ルートの並びは設定のまま。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsRootStatistics()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Dim statistics As List(Of RootStatistics) = service.GetRootStatistics()
            CollectionAssert.AreEqual({"C:\data", "\\nas\share"}, statistics.Select(Function(item) item.Path).ToArray())
            Dim data As RootStatistics = statistics(0)
            Assert.AreEqual(1, data.FolderCount, "docs（ルート自体は数えない）")
            Assert.AreEqual(2, data.FileCount, "a.md・b.md")
            Assert.AreEqual(fixture.Now, data.LastScanUtc.Value)
            Assert.IsTrue(data.ScanDuration.HasValue)
            Assert.AreEqual(0, data.SkippedFolders.Value)
            Assert.IsNotNull(data.Summary)
            Assert.AreEqual("監視中", data.StateText, "監視するルート")
            Assert.AreEqual("つながっている", statistics(1).StateText, "監視しないルート")
            Assert.AreEqual(0, statistics(1).FolderCount)
            Assert.AreEqual(1, statistics(1).FileCount, "c.md")
        End Using
    End Sub

    ''' <summary>
    ''' 入れ子のルート（M3-43）: 内側のルートの項目は内側だけで数え、内側のルートの一番上のフォルダは、どちらのフォルダとしても数えない。
    ''' </summary>
    <TestMethod>
    Public Sub CountsNestedRootsSeparately()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\data\docs\sub\c.md", 4)
            fixture.Settings.Indexing.Roots.Add(IndexRoot.Create("C:\data\docs", RootKind.Folder))
            Dim service As IndexService = fixture.Restart()
            Dim statistics As List(Of RootStatistics) = service.GetRootStatistics()
            Dim outer As RootStatistics = statistics.Single(Function(item) item.Path = "C:\data")
            Dim inner As RootStatistics = statistics.Single(Function(item) item.Path = "C:\data\docs")
            Assert.AreEqual(0, outer.FolderCount, "docs は内側のルート")
            Assert.AreEqual(1, outer.FileCount, "a.md")
            Assert.AreEqual(1, inner.FolderCount, "sub（docs 自体は数えない）")
            Assert.AreEqual(2, inner.FileCount, "b.md・sub\c.md")
        End Using
    End Sub

    ''' <summary>
    ''' ひらがなとカタカナの同一視の切り替え（設定ウィンドウの検索のページ。M3-35）: 動いている索引の検索用の名前を作り直し、検索にすぐ効く。同じ値なら何もしない。
    ''' </summary>
    <TestMethod>
    Public Sub ChangesKanaUnification()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\data\カタログ.md", 9)
            Dim service As IndexService = fixture.Restart()
            Dim found As Func(Of String, Integer) =
                Function(text) service.Store.Read(Function(index) NameSearcher.Search(index, SearchQuery.Parse(text)).TotalCount)
            Assert.AreEqual(1, found("かたろぐ"), "既定は同一視する")
            service.ChangeKanaUnificationAsync(False).Wait()
            Assert.AreEqual(0, found("かたろぐ"), "同一視しない")
            Assert.AreEqual(1, found("カタログ"))
            Assert.IsFalse(service.Store.Read(Function(index) index.Normalizer.UnifyKana))
            service.ChangeKanaUnificationAsync(False).Wait()
            service.ChangeKanaUnificationAsync(True).Wait()
            Assert.AreEqual(1, found("かたろぐ"), "戻す")
        End Using
    End Sub

    ''' <summary>
    ''' 索引を読み込んでいる途中（始めた直後）に同一視を切り替えても、読み込みの後で作り直す（起動の流れは、始めたときの設定の値で索引を作るため。M3-35）。
    ''' </summary>
    <TestMethod>
    Public Sub ChangesKanaUnificationWhileLoading()
        Using fixture As New Fixture()
            fixture.Tree.AddFile("C:\data\カタログ.md", 9)
            fixture.Restart()
            ' 2 回目の起動（スナップショットから読む）の直後に切り替える
            Dim service As IndexService = fixture.StartOnly()
            Dim change As Task = service.ChangeKanaUnificationAsync(False)
            Assert.IsTrue(change.Wait(TimeSpan.FromSeconds(20)), "読み込みの後で作り直し終える")
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsFalse(service.Store.Read(Function(index) index.Normalizer.UnifyKana), "設定の値（同一視しない）の正規化になる")
            Assert.AreEqual(0, service.Store.Read(Function(index) NameSearcher.Search(index, SearchQuery.Parse("かたろぐ")).TotalCount))
        End Using
    End Sub

    ''' <summary>
    ''' スキャンの途中でルートが外れて、列挙できないフォルダが出たら、完了として記録せず未接続にする。つながっていれば、そのまま完了にする（B-IX-03）。
    ''' </summary>
    <TestMethod>
    Public Sub DoesNotCompleteScanWhenRootDisconnectsMidway()
        Using fixture As New Fixture()
            Dim down As Integer = 0
            ' docs が列挙できず（切断）、そのあとルートの属性も読めない
            fixture.Tree.FailAt("C:\data\docs", 0, New IOException("切断"))
            fixture.Tree.OnEnumerate = Sub(path) If String.Equals(path, "C:\data\docs", StringComparison.OrdinalIgnoreCase) Then Volatile.Write(down, 1)
            fixture.Tree.OnGetAttributes = Sub(path) If Volatile.Read(down) = 1 AndAlso String.Equals(path, "C:\data", StringComparison.OrdinalIgnoreCase) Then Throw New IOException("切断")
            Dim service As IndexService = fixture.StartOnly()
            Assert.IsTrue(Fixture.Eventually(Function() service.Connections IsNot Nothing AndAlso service.Connections.StateOf(fixture.Data) <> RootConnectionState.Connected), "未接続にならない: " & fixture.LogText())
            Assert.IsTrue(fixture.LogText().Contains("スキャンの途中でルートが外れたので、完了にしない"), fixture.LogText())
        End Using
        ' つながっているなら、飛ばしたフォルダがあっても完了にする
        Using fixture As New Fixture()
            fixture.Tree.FailAt("C:\data\docs", 0, New IOException("読めない"))
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(RootConnectionState.Connected, service.Connections.StateOf(fixture.Data))
            Assert.IsFalse(fixture.LogText().Contains("完了にしない"))
        End Using
    End Sub

    ''' <summary>保存は、中身が変わったときだけ。変わらなかったまとまりでは、保存し直さない（B-IX-11）。</summary>
    <TestMethod>
    Public Sub SavesSnapshotOnlyWhenContentChanged()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            service.SaveSnapshot()
            Assert.IsFalse(service.HasUnsavedChanges)
            Dim store As IndexStore = service.Store
            Dim entry As Integer = store.Read(Function(index) index.FindPath("C:\data\a.md"))
            store.Submit(Sub(index) index.Update(entry, index.GetFlags(entry), index.GetSize(entry), index.GetLastWriteTime(entry))).Wait()
            Assert.IsFalse(service.HasUnsavedChanges, "変わらなかったまとまりでは書かない")
            store.Submit(Sub(index) index.Update(entry, index.GetFlags(entry), index.GetSize(entry) + 1, index.GetLastWriteTime(entry))).Wait()
            Assert.IsTrue(service.HasUnsavedChanges)
            Assert.IsTrue(service.SaveSnapshotIfChanged())
            Assert.IsFalse(service.SaveSnapshotIfChanged())
        End Using
    End Sub

    ''' <summary>
    ''' つながっているルートを、未接続にしない（B-IX-04）: 監視を作れないだけなら監視なしで続け、ルートの列挙がアクセス拒否なら、失敗として扱う。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsConnectedRootsConnected()
        Using fixture As New Fixture()
            fixture.Factory.FailFor("C:\data") = New IO.IOException("開けない")
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(RootConnectionState.Connected, service.Connections.StateOf(fixture.Data), "監視を作れないだけ")
            Assert.IsNull(fixture.Factory.Find("C:\data"))
            Assert.IsTrue(fixture.Has("C:\data\a.md"), "監視なしでもスキャンする")
        End Using
        Using fixture As New Fixture()
            fixture.Tree.FailAt("\\nas\share", 0, New UnauthorizedAccessException("拒否"))
            Dim service As IndexService = fixture.Restart()
            Assert.AreEqual(RootConnectionState.Connected, service.Connections.StateOf(fixture.Nas), "列挙がアクセス拒否")
        End Using
    End Sub

    ''' <summary>
    ''' スキャンの最中に索引が使えなくなっても、スキャンは止まり、作り直しの後で、失敗の間隔を待たずに全ルートがスキャンし直される（B-IX-02）。
    ''' </summary>
    <TestMethod>
    Public Sub RescansImmediatelyAfterCorruptionDuringScan()
        Using fixture As New Fixture()
            Dim corrupted As Integer = 0
            fixture.Tree.OnEnumerate =
                Sub(path)
                    If String.Equals(path, "C:\data\docs", StringComparison.OrdinalIgnoreCase) AndAlso Interlocked.Exchange(corrupted, 1) = 0 Then
                        fixture.Service.Store.Submit(Sub(index) index.MarkCorrupted()).Wait()
                    End If
                End Sub
            fixture.StartOnly()
            ' 壊れている間は読めない（例外になる）ので、読めるようになるまで待つ
            Dim rebuilt As Func(Of Boolean) =
                Function()
                    Try
                        Return Volatile.Read(corrupted) = 1 AndAlso fixture.Has("C:\data\docs\b.md") AndAlso fixture.Has("\\nas\share\c.md")
                    Catch ex As InvalidOperationException
                        Return False
                    End Try
                End Function
            Assert.IsTrue(Fixture.Eventually(rebuilt), "作り直されない: " & fixture.LogText())
        End Using
    End Sub

    ''' <summary>
    ''' ルートの直下が空で返ったのに前は多かったら、項目を消さず、統計の状態の文に出す。警告は 1 起動 1 回だけ。中身が戻れば、状態は消える（B-IX-16）。
    ''' </summary>
    <TestMethod>
    Public Sub ShowsEmptyRootAsStateAndWarnsOnce()
        Using fixture As New Fixture()
            fixture.Data.Rescan = RescanPolicy.OnStartup
            Dim names As New List(Of String)()
            For i As Integer = 0 To 24
                Dim path As String = "C:\data\keep" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md"
                names.Add(path)
                fixture.Tree.AddFile(path, 1)
            Next
            fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\keep3.md"))
            For Each path As String In names
                fixture.Tree.Remove(path)
            Next
            fixture.Tree.Remove("C:\data\a.md").Remove("C:\data\docs")
            Dim service As IndexService = fixture.Restart()
            Assert.IsTrue(fixture.Has("C:\data\keep3.md"), "消さずに残す")
            Dim statistics As RootStatistics = service.GetRootStatistics().First(Function(item) item.Path = "C:\data")
            Assert.IsTrue(statistics.EmptyKept)
            Assert.AreEqual(RootStatistics.EmptyKeptText, statistics.StateText)
            ' 次の再スキャンでも警告はくり返さない
            service.RescanNow(fixture.Data)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.AreEqual(1, fixture.Log.Entries.Where(Function(entry) entry.Item2.Contains("ルートの直下が空で返ったので、項目を消さずに残した")).Count())
            ' 中身が戻れば、状態は消える
            fixture.Tree.AddFile("C:\data\back.md", 1)
            service.RescanNow(fixture.Data)
            Assert.IsTrue(service.WaitForIdle(TimeSpan.FromSeconds(20)))
            Assert.IsTrue(Fixture.Eventually(Function() Not service.GetRootStatistics().First(Function(item) item.Path = "C:\data").EmptyKept))
        End Using
    End Sub

    ''' <summary>索引が使えなくなったら、新しい索引に差し替えて、つながっている全ルートをスキャンし直す（04 §4.1。B-IX-02）。</summary>
    <TestMethod>
    Public Sub RebuildsIndexWhenItBecomesCorrupted()
        Using fixture As New Fixture()
            Dim service As IndexService = fixture.Restart()
            Dim store As IndexStore = service.Store
            Assert.IsTrue(fixture.Has("C:\data\a.md"))
            Dim versionBefore As Long = store.Version
            store.Submit(Sub(index) index.MarkCorrupted()).Wait()
            Assert.IsTrue(Fixture.Eventually(Function() Not store.IsCorrupted AndAlso store.Version > versionBefore), "作り直されない: " & fixture.LogText())
            Assert.AreSame(store, service.Store, "置き場所は同じまま、中の索引だけを差し替える")
            Assert.IsTrue(Fixture.Eventually(Function() Not store.IsCorrupted AndAlso fixture.Has("C:\data\docs\b.md") AndAlso fixture.Has("\\nas\share\c.md")), "スキャンし直されない: " & fixture.LogText())
        End Using
    End Sub

End Class
