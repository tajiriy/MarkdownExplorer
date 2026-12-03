Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class QuickAccessRankingTests

    Private _folder As String
    Private _now As DateTime
    Private _usage As UsageStore
    Private _pins As PinStore
    Private _ranking As QuickAccessRanking

    <TestInitialize>
    Public Sub CreateStores()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        _now = New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        _usage = New UsageStore(database, clock:=Function() _now)
        _pins = New PinStore(database, Function() _now)
        _ranking = New QuickAccessRanking(_usage, _pins, Function() _now)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary>
    ''' 「パス → 利用実績・ピン」の辞書（M1-78）: よく使うとピンを合わせる。大文字小文字だけが違うパスは同じ。ピンの別名。使ったことのないピンのスコアは 0。
    ''' </summary>
    <TestMethod>
    Public Sub MergesUsageAndPins()
        _usage.RecordUse("D:\docs", True)
        _usage.RecordUse("D:\docs", True)
        _usage.RecordUse("D:\a.md", False)
        _usage.SetHidden("D:\a.md", True)
        Dim pin As Pin = _pins.AddPin("d:\DOCS", True)
        _pins.SetAlias(pin.Id, "資料")
        _pins.AddPin("E:\never", True)
        Dim snapshot As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.AreEqual(3, snapshot.Entries.Count)
        Dim docs As QuickAccessEntry = snapshot.Find("D:\Docs")
        Assert.AreEqual(2.0, docs.Score, 0.000001)
        Assert.IsTrue(docs.IsPinned)
        Assert.AreEqual("資料", docs.Alias)
        Assert.AreEqual("d:\DOCS", docs.Path, "ピンがあればピンの表記")
        Assert.AreEqual(1.0, snapshot.Find("D:\a.md").Score, 0.000001, "「よく使うから外す」としたものも数える")
        Assert.IsFalse(snapshot.Find("D:\a.md").IsPinned)
        Assert.AreEqual(0.0, snapshot.Find("E:\never").Score)
        Assert.IsNull(snapshot.Find("F:\none"))
        Assert.IsNull(snapshot.Find(""))
    End Sub

    ''' <summary>
    ''' 変わったら作り直す（よく使う・ピンのどちらでも）。変わっていなければ同じ写しを返し、作ってから 10 分を過ぎたら作り直す（スコアの減衰）。
    ''' ピン・別名の変化の回数は、ピンが変わったときだけ増える（インクリメンタル最適化の条件。04 §5）。
    ''' </summary>
    <TestMethod>
    Public Sub RebuildsOnChangesAndInterval()
        Dim first As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.AreSame(first, _ranking.GetSnapshot(), "変わっていなければ同じ写し")
        _usage.RecordUse("D:\x", True)
        Dim afterUsage As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.AreNotSame(first, afterUsage)
        Assert.AreEqual(first.PinsVersion, afterUsage.PinsVersion, "利用実績の変化ではピンの回数は増えない")
        Dim pin As Pin = _pins.AddPin("D:\x", True)
        Dim afterPin As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.IsTrue(afterPin.PinsVersion > afterUsage.PinsVersion)
        Assert.IsTrue(afterPin.Find("D:\x").IsPinned)
        _pins.SetAlias(pin.Id, "エックス")
        Dim afterAlias As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.IsTrue(afterAlias.PinsVersion > afterPin.PinsVersion, "別名の変化でも増える")
        _now = _now.AddMinutes(5)
        Assert.AreSame(afterAlias, _ranking.GetSnapshot(), "10 分までは同じ写し")
        _now = _now.AddMinutes(6)
        Dim refreshed As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.AreNotSame(afterAlias, refreshed, "10 分を過ぎたら作り直す（スコアの減衰）")
        Assert.AreEqual(afterAlias.PinsVersion, refreshed.PinsVersion, "時間で作り直しても、ピンの回数は増えない")
        Assert.IsTrue(refreshed.Find("D:\x").Score < afterAlias.Find("D:\x").Score)
        _now = _now.AddMinutes(-30)
        Assert.AreNotSame(refreshed, _ranking.GetSnapshot(), "時計が戻ったら作り直す")

        ' よく使うの削除・全消去、ピンを外すでも作り直す
        Dim beforeClear As QuickAccessSnapshot = _ranking.GetSnapshot()
        _usage.Clear()
        Dim afterClear As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.AreNotSame(beforeClear, afterClear)
        Assert.AreEqual(0.0, afterClear.Find("D:\x").Score, "ピンだけが残る")
        Assert.AreEqual("D:\x", afterClear.Find("D:\x").Path)
        _pins.RemovePin(pin.Id)
        Assert.IsNull(_ranking.GetSnapshot().Find("D:\x"), "ピンを外すと消える")
        _usage.RecordUse("D:\old", True)
        _now = _now.AddDays(100)
        Dim beforePrune As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.AreEqual(1, _usage.Prune())
        Assert.IsNull(_ranking.GetSnapshot().Find("D:\old"), "消した行は消える")
        Assert.IsNotNull(beforePrune.Find("D:\old"))
    End Sub

    ''' <summary>読めないときは例外で、今の写しは変えない（直った後に読むと作り直す）。</summary>
    <TestMethod>
    Public Sub RetriesAfterFailedRebuild()
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "late.db"))
        Dim usage As New UsageStore(database, clock:=Function() _now)
        Dim pins As New PinStore(database, Function() _now)
        Dim ranking As New QuickAccessRanking(usage, pins, Function() _now)
        Assert.ThrowsExactly(Of Microsoft.Data.Sqlite.SqliteException)(Function() ranking.GetSnapshot(), "表がまだない")
        database.Initialize()
        usage.RecordUse("D:\x", True)
        Assert.AreEqual(1.0, ranking.GetSnapshot().Find("D:\x").Score, 0.000001)
    End Sub

    ''' <summary>読む・書くを複数のスレッドから同時に行っても、固まらず、例外にならない。最後には書いたものがすべて見える。</summary>
    <TestMethod>
    Public Sub WorksConcurrently()
        Dim errors As New Concurrent.ConcurrentQueue(Of Exception)()
        Threading.Tasks.Parallel.For(0, 60, New Threading.Tasks.ParallelOptions With {.MaxDegreeOfParallelism = 4},
                                     Sub(i)
                                         Try
                                             Select Case i Mod 3
                                                 Case 0
                                                     _usage.RecordUse("D:\u" & (i Mod 6).ToString(Globalization.CultureInfo.InvariantCulture), True)
                                                 Case 1
                                                     _pins.AddPin("D:\p" & i.ToString(Globalization.CultureInfo.InvariantCulture), True)
                                                 Case Else
                                                     _ranking.GetSnapshot()
                                             End Select
                                         Catch ex As Exception
                                             errors.Enqueue(ex)
                                         End Try
                                     End Sub)
        Assert.AreEqual(0, errors.Count, If(errors.IsEmpty, "", errors.First().ToString()))
        Dim snapshot As QuickAccessSnapshot = _ranking.GetSnapshot()
        Assert.AreEqual(2 + 20, snapshot.Entries.Count, "使ったもの 2 つ（u0・u3）とピン 20")
        Assert.AreEqual(10.0, snapshot.Find("D:\u0").Score, 0.000001)
    End Sub

End Class
