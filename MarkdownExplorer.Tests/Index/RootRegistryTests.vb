Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RootRegistryTests

    Private Shared ReadOnly Now0 As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)

    ''' <summary>ルートを 2 つ（C:\data と C:\other）決めた台帳。スナップショットは空（どちらも新しいルート）。</summary>
    Private NotInheritable Class Fixture

        Public ReadOnly Registry As New RootRegistry(New Object())
        Public ReadOnly Scheduler As New RescanScheduler(Function() Now0)
        Public ReadOnly Data As IndexRoot = IndexRoot.Create("C:\data", RootKind.Folder)
        Public ReadOnly Other As IndexRoot = IndexRoot.Create("C:\other", RootKind.Folder)
        Public Layout As RootLayout
        Public Rules As RuleSet
        Public Changes As RootChanges

        Public Sub New(Optional previous As IEnumerable(Of SnapshotRoot) = Nothing)
            Data.FullText = True
            Other.FullText = False
            Layout = RootLayout.Create({Data, Other})
            Rules = RuleSet.Compile(New List(Of ExclusionRule)())
            Registry.SetLayout(Layout, Rules)
            Changes = RootChanges.Compare(Layout, New List(Of ExclusionRule)(), If(previous, New List(Of SnapshotRoot)()))
            Registry.Configure(Layout, Changes.Roots.ToList(), Scheduler)
        End Sub

        Public Function RootIdOf(root As IndexRoot) As UShort
            Return Changes.Roots.First(Function(state) state.Root Is root).RootId
        End Function

        Public Function Accept(roots As IEnumerable(Of IndexRoot), ignoreBackoff As Boolean, Optional now As DateTime = Nothing, Optional connected As Boolean = True) As List(Of IndexRoot)
            Return Registry.AcceptRescans(roots, ignoreBackoff, If(now = Nothing, Now0, now), TimeSpan.FromHours(1), Function(root) connected)
        End Function

    End Class

    <TestMethod>
    Public Sub ルートを決めるまでは台帳は空()
        Dim registry As New RootRegistry(New Object())
        Assert.IsFalse(registry.IsLayoutReady)
        Assert.IsNull(registry.FullTextRootIds())
        Assert.IsNull(registry.RootsWithIds())
        Assert.IsNull(registry.SummarySources())
        Assert.IsNull(registry.StatisticsSources())
        Assert.IsFalse(registry.IsInsideUsableRoot("C:\data\a"))
        Assert.AreEqual(0, registry.RootsCopy().Count)
    End Sub

    <TestMethod>
    Public Sub 決めたルートは番号と並びで引ける()
        Dim fixture As New Fixture()
        Dim registry As RootRegistry = fixture.Registry
        Assert.IsTrue(registry.IsLayoutReady)
        Assert.AreEqual(2, registry.RootsCopy().Count)
        Assert.IsTrue(registry.HasRootId("C:\data"))
        Assert.IsTrue(registry.IsInsideUsableRoot("C:\data\docs"))
        Assert.IsFalse(registry.IsInsideUsableRoot("D:\x"))
        Assert.AreSame(fixture.Data, registry.ResolveRoot("C:\data"))
        Assert.IsNull(registry.ResolveRoot("C:\data\docs"))
        Dim ids As HashSet(Of UShort) = registry.FullTextRootIds()
        Assert.AreEqual(1, ids.Count)
        Assert.IsTrue(ids.Contains(fixture.RootIdOf(fixture.Data)))
    End Sub

    <TestMethod>
    Public Sub 新しいルートは設定のハッシュを空にして台帳の回数を進める()
        Dim fixture As New Fixture()
        Assert.AreEqual(2L, fixture.Registry.RootsRevision)
        Dim snapshot As SnapshotRoot = fixture.Registry.SnapshotRootList().First(Function(item) item.Path = "C:\data")
        Assert.AreEqual(String.Empty, snapshot.ConfigHash)
    End Sub

    <TestMethod>
    Public Sub 変わらないルートはスナップショットのまま使う()
        Dim first As New Fixture()
        Dim saved As New List(Of SnapshotRoot)()
        For Each state As RootState In first.Changes.Roots
            saved.Add(New SnapshotRoot(state.RootId, first.Layout.PathOf(state.Root), state.ConfigHash, Now0.AddHours(-1), TimeSpan.FromSeconds(3), 10))
        Next
        Dim second As New Fixture(saved)
        Assert.AreEqual(0L, second.Registry.RootsRevision)
        Assert.AreEqual(Now0.AddHours(-1), second.Scheduler.LastScan(second.Data).Value)
        Assert.AreEqual(10, second.Registry.SnapshotRootList().First(Function(item) item.Path = "C:\data").EntryCount)
    End Sub

    <TestMethod>
    Public Sub 再スキャンの予約は同じルートを重ねない()
        Dim fixture As New Fixture()
        Assert.AreEqual(1, fixture.Accept({fixture.Data}, ignoreBackoff:=False).Count)
        Assert.AreEqual(0, fixture.Accept({fixture.Data}, ignoreBackoff:=True).Count)
        ' 列から取り出したら、また予約できる
        Dim batch As RescanBatch = fixture.Registry.BeginRescans({fixture.Data}.ToList(), Function() 0)
        Assert.AreEqual(1, batch.Jobs.Count)
        fixture.Registry.EndRescans(batch.Jobs)
        Assert.AreEqual(1, fixture.Accept({fixture.Data}, ignoreBackoff:=False).Count)
    End Sub

    <TestMethod>
    Public Sub つながっていないルートと設定にないルートは予約しない()
        Dim fixture As New Fixture()
        Assert.AreEqual(0, fixture.Accept({fixture.Data}, ignoreBackoff:=True, connected:=False).Count)
        Dim stranger As IndexRoot = IndexRoot.Create("C:\stranger", RootKind.Folder)
        Assert.AreEqual(0, fixture.Accept({stranger}, ignoreBackoff:=True).Count)
    End Sub

    <TestMethod>
    Public Sub 走っている間と失敗の間は期限の予約を入れず_手動と監視のエラーは入れる()
        Dim fixture As New Fixture()
        Dim batch As RescanBatch = fixture.Registry.BeginRescans({fixture.Data}.ToList(), Function() 0)
        Assert.AreEqual(0, fixture.Accept({fixture.Data}, ignoreBackoff:=False).Count)
        Assert.AreEqual(1, fixture.Accept({fixture.Data}, ignoreBackoff:=True).Count)
        fixture.Registry.EndRescans(batch.Jobs)
        Dim batch2 As RescanBatch = fixture.Registry.BeginRescans({fixture.Data}.ToList(), Function() 0)
        fixture.Registry.EndRescans(batch2.Jobs)
        fixture.Registry.RecordFailure("C:\data", Now0)
        Assert.AreEqual(0, fixture.Accept({fixture.Data}, ignoreBackoff:=False, now:=Now0.AddMinutes(30)).Count)
        Assert.AreEqual(1, fixture.Accept({fixture.Data}, ignoreBackoff:=False, now:=Now0.AddMinutes(61)).Count)
    End Sub

    <TestMethod>
    Public Sub 再スキャンの始まりは設定のハッシュと見込みの件数を写す()
        Dim fixture As New Fixture()
        Dim batch As RescanBatch = fixture.Registry.BeginRescans({fixture.Data}.ToList(), Function() 0)
        Assert.AreEqual(1, batch.Jobs.Count)
        Assert.AreEqual("C:\data", batch.Jobs(0).RootFolder)
        Assert.AreEqual(fixture.RootIdOf(fixture.Data), batch.Jobs(0).RootId)
        Assert.IsTrue(batch.Hashes.ContainsKey("C:\data"))
        Assert.IsFalse(String.IsNullOrEmpty(batch.Hashes("C:\data")))
        Assert.IsTrue(fixture.Registry.SummarySources().First(Function(item) item.Item2 = "C:\data").Item4)
    End Sub

    <TestMethod>
    Public Sub 差し替えを待つ間は走らせず_差し替えの始まりで取り出す()
        Dim fixture As New Fixture()
        Dim batch As RescanBatch = fixture.Registry.BeginRescans({fixture.Data}.ToList(), Function() 1)
        Assert.AreEqual(0, batch.Jobs.Count)
        Dim started As ApplyStart = fixture.Registry.BeginApply()
        CollectionAssert.AreEqual({"C:\data"}, started.Cancelled)
        Assert.AreEqual(2, started.OldRoots.Count)
        Assert.AreSame(fixture.Layout, started.OldLayout)
        ' 取り出した後は空
        Assert.AreEqual(0, fixture.Registry.BeginApply().Cancelled.Count)
    End Sub

    <TestMethod>
    Public Sub スキャンの完了は始めたときのハッシュを書き_外したルートの結果は書かない()
        Dim fixture As New Fixture()
        Dim batch As RescanBatch = fixture.Registry.BeginRescans({fixture.Data}.ToList(), Function() 0)
        fixture.Scheduler.MarkScanned(fixture.Data)
        Dim before As Long = fixture.Registry.RootsRevision
        Assert.IsTrue(fixture.Registry.RecordScanCompleted("C:\data", fixture.Data, fixture.RootIdOf(fixture.Data), batch.Hashes, fixture.Scheduler, 2, TimeSpan.FromSeconds(5), 42))
        Assert.AreEqual(before + 1, fixture.Registry.RootsRevision)
        Dim snapshot As SnapshotRoot = fixture.Registry.SnapshotRootList().First(Function(item) item.Path = "C:\data")
        Assert.AreEqual(batch.Hashes("C:\data"), snapshot.ConfigHash)
        Assert.AreEqual(42, snapshot.EntryCount)
        Assert.AreEqual(2, CInt(fixture.Registry.StatisticsSources().First(Function(item) item.Item1 = "C:\data").Item4))
        ' 設定から外した後の結果は書かない
        Assert.IsFalse(fixture.Registry.RecordScanCompleted("C:\gone", fixture.Data, 9US, batch.Hashes, fixture.Scheduler, 0, TimeSpan.Zero, 0))
    End Sub

    <TestMethod>
    Public Sub 空で返ったルートの警告は最初の1回だけ()
        Dim fixture As New Fixture()
        Assert.IsTrue(fixture.Registry.RecordEmptyKept("C:\data", Now0))
        Assert.IsFalse(fixture.Registry.RecordEmptyKept("C:\data", Now0))
        Assert.IsTrue(fixture.Registry.IsEmptyKept("C:\data"))
        ' 失敗として間隔を置く
        Assert.AreEqual(0, fixture.Accept({fixture.Data}, ignoreBackoff:=False, now:=Now0.AddMinutes(1)).Count)
    End Sub

    <TestMethod>
    Public Sub 設定の差し替えで外したルートを忘れ_次の起動時なら延期する()
        Dim fixture As New Fixture()
        Dim added As IndexRoot = IndexRoot.Create("C:\added", RootKind.Folder)
        Dim layout As RootLayout = RootLayout.Create({fixture.Data, added})
        Dim previous As List(Of SnapshotRoot) = fixture.Registry.SnapshotRootList()
        Dim changes As RootChanges = RootChanges.Compare(layout, New List(Of ExclusionRule)(), previous)
        fixture.Registry.ApplyChanges(layout, RuleSet.Compile(New List(Of ExclusionRule)()), changes, rescanNow:=False)
        Assert.IsFalse(fixture.Registry.HasRootId("C:\other"))
        Assert.IsTrue(fixture.Registry.HasRootId("C:\added"))
        Assert.AreSame(layout, fixture.Registry.Layout)
        Assert.AreEqual(2, fixture.Registry.RootsCopy().Count)
        ' 「次の起動時」: 新しいルートは、この起動の間は予約されない
        Assert.AreEqual(0, fixture.Accept({added}, ignoreBackoff:=True).Count)
        Assert.IsTrue(fixture.Registry.SummarySources().First(Function(item) item.Item2 = "C:\added").Item5)
        ' 延期を外せば予約できる
        fixture.Registry.ClearDeferred("C:\added")
        Assert.AreEqual(1, fixture.Accept({added}, ignoreBackoff:=True).Count)
    End Sub

    <TestMethod>
    Public Sub 設定画面の再スキャンは延期を外し_つながっていなければ残す()
        Dim fixture As New Fixture()
        Dim layout As RootLayout = RootLayout.Create({fixture.Data, fixture.Other})
        Dim changes As RootChanges = RootChanges.Compare(layout, New List(Of ExclusionRule)(), New List(Of SnapshotRoot)())
        fixture.Registry.ApplyChanges(layout, fixture.Rules, changes, rescanNow:=False)
        Assert.IsFalse(fixture.Registry.TryClearDeferredForRescan("C:\data", Function(root) False))
        Assert.AreEqual(0, fixture.Accept({fixture.Data}, ignoreBackoff:=True).Count)
        Assert.IsTrue(fixture.Registry.TryClearDeferredForRescan("C:\data", Function(root) True))
        Assert.AreEqual(1, fixture.Accept({fixture.Data}, ignoreBackoff:=True).Count)
        Assert.IsFalse(fixture.Registry.TryClearDeferredForRescan("C:\nothing", Function(root) True))
    End Sub

    <TestMethod>
    Public Sub すべて再構築はつながっているルートだけを対象にして_設定のハッシュを空にする()
        Dim fixture As New Fixture()
        Dim saved As New List(Of SnapshotRoot)()
        For Each state As RootState In fixture.Changes.Roots
            saved.Add(New SnapshotRoot(state.RootId, fixture.Layout.PathOf(state.Root), state.ConfigHash, Now0, TimeSpan.FromSeconds(1), 7))
        Next
        Dim again As New Fixture(saved)
        Dim plan As RebuildPlan = again.Registry.PrepareRebuild(Function(root) root Is again.Data)
        Assert.AreEqual(1, plan.Targets.Count)
        Assert.AreSame(again.Data, plan.Targets(0))
        Assert.AreEqual(1, plan.Kept)
        Assert.IsTrue(plan.Ids.ContainsKey("C:\data"))
        Dim data As SnapshotRoot = again.Registry.SnapshotRootList().First(Function(item) item.Path = "C:\data")
        Dim other As SnapshotRoot = again.Registry.SnapshotRootList().First(Function(item) item.Path = "C:\other")
        Assert.AreEqual(String.Empty, data.ConfigHash)
        Assert.AreEqual(7, data.EntryCount)
        Assert.IsFalse(String.IsNullOrEmpty(other.ConfigHash))
    End Sub

    <TestMethod>
    Public Sub 索引を作り直すときは全ルートの設定のハッシュを空にして_件数を0にする()
        Dim fixture As New Fixture()
        fixture.Registry.RecordFailure("C:\data", Now0)
        Dim roots As List(Of IndexRoot) = fixture.Registry.ResetForCorruption(fixture.Scheduler)
        Assert.AreEqual(2, roots.Count)
        For Each snapshot As SnapshotRoot In fixture.Registry.SnapshotRootList()
            Assert.AreEqual(String.Empty, snapshot.ConfigHash)
            Assert.AreEqual(0, snapshot.EntryCount)
        Next
        ' 失敗の記録も忘れる
        Assert.AreEqual(1, fixture.Accept({fixture.Data}, ignoreBackoff:=False, now:=Now0.AddMinutes(1)).Count)
    End Sub

End Class
