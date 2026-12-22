Imports MarkdownExplorer.Core.Index
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RescanSchedulerTests

    Private Shared Function Root(path As String, policy As RescanPolicy, Optional hours As Integer = 24) As IndexRoot
        Dim result As IndexRoot = IndexRoot.Create(path, RootKind.Folder)
        result.Rescan = policy
        result.RescanIntervalHours = hours
        Return result
    End Function

    ''' <summary>
    ''' 起動時: 一度もスキャンしていないルートは方針によらず期限が来ている。「起動時」は、この起動でまだスキャンしていなければ期限が来ている。
    ''' 「N 時間ごと」は、最後のスキャンから N 時間たっていれば。「手動」は来ない（02 §2.5、M1-55）。
    ''' </summary>
    <TestMethod>
    Public Sub DecidesDueRootsAtStartup()
        Dim now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)
        Dim scheduler As New RescanScheduler(Function() now)
        Dim onStartup As IndexRoot = Root("C:\a", RescanPolicy.OnStartup)
        Dim fresh As IndexRoot = Root("C:\b", RescanPolicy.Interval, 24)
        Dim stale As IndexRoot = Root("C:\c", RescanPolicy.Interval, 24)
        Dim manual As IndexRoot = Root("C:\d", RescanPolicy.Manual)
        Dim manualNew As IndexRoot = Root("C:\e", RescanPolicy.Manual)
        scheduler.Restore(onStartup, now.AddMinutes(-5))
        scheduler.Restore(fresh, now.AddHours(-23))
        scheduler.Restore(stale, now.AddHours(-24))
        scheduler.Restore(manual, now.AddDays(-100))
        CollectionAssert.AreEqual({onStartup, stale, manualNew}, scheduler.DueRoots({onStartup, fresh, stale, manual, manualNew}))
        Assert.AreEqual(now.AddHours(1), scheduler.NextDue({onStartup, fresh, stale, manual, manualNew}))
        Assert.IsNull(scheduler.LastScan(manualNew))
    End Sub

    ''' <summary>監視を ON にしたのに作れなかったルートは、方針が手動・起動時でも、この起動で 1 回と、その後は 24 時間ごとに取り直す。監視 OFF のルートは方針のまま（B-IX-04）。</summary>
    <TestMethod>
    Public Sub RescansRootsWhoseWatchFailedRegardlessOfPolicy()
        Dim now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)
        Dim scheduler As New RescanScheduler(Function() now)
        Dim failed As IndexRoot = Root("C:\a", RescanPolicy.Manual)
        failed.Watch = True
        Dim unwatchedOff As IndexRoot = Root("C:\b", RescanPolicy.Manual)
        unwatchedOff.Watch = False
        scheduler.WatchFailedProbe = Function(item) True
        scheduler.Restore(failed, now.AddDays(-30))
        scheduler.Restore(unwatchedOff, now.AddDays(-30))
        Assert.IsTrue(scheduler.IsDue(failed), "この起動でまだ取り直していない")
        Assert.IsFalse(scheduler.IsDue(unwatchedOff), "監視 OFF は方針のまま")
        scheduler.MarkScanned(failed)
        Assert.IsFalse(scheduler.IsDue(failed))
        now = now.AddHours(23)
        Assert.IsFalse(scheduler.IsDue(failed))
        now = now.AddHours(2)
        Assert.IsTrue(scheduler.IsDue(failed), "24 時間たったら取り直す")
    End Sub

    ''' <summary>
    ''' スキャンを終えたら期限が延びる（「起動時」は、この起動ではもう来ない）。時刻が進めば「N 時間ごと」の期限が来る。接続に戻ったときも同じ判定。
    ''' 設定を変えて IndexRoot が作り直されても、パスで同じルートとして扱う。
    ''' </summary>
    <TestMethod>
    Public Sub FollowsTimeAndScans()
        Dim now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)
        Dim scheduler As New RescanScheduler(Function() now)
        Dim onStartup As IndexRoot = Root("C:\a", RescanPolicy.OnStartup)
        Dim hourly As IndexRoot = Root("\\nas\share", RescanPolicy.Interval, 2)
        scheduler.Restore(onStartup, now.AddDays(-1))
        scheduler.Restore(hourly, now.AddHours(-3))
        Assert.IsTrue(scheduler.IsDue(onStartup))
        Assert.IsTrue(scheduler.IsDue(hourly))

        scheduler.MarkScanned(onStartup)
        scheduler.MarkScanned(hourly)
        Assert.IsFalse(scheduler.IsDue(onStartup))
        Assert.IsFalse(scheduler.IsDue(Root("C:\A", RescanPolicy.OnStartup)), "同じパスなら同じルート")
        Assert.IsFalse(scheduler.IsDue(hourly))
        Assert.AreEqual(now.AddHours(2), scheduler.NextDue({onStartup, hourly}))
        Assert.AreEqual(now, scheduler.LastScan(hourly))

        now = now.AddHours(2)
        Assert.IsTrue(scheduler.IsDue(hourly))
        Assert.IsFalse(scheduler.IsDue(onStartup), "起動時のルートは、この起動ではもう再スキャンしない")
        Assert.IsNull(scheduler.NextDue({onStartup, hourly}), "期限が来たものは次の期限に数えない")

        ' 方針を変えたら、新しい方針で判定する
        Dim nowManual As IndexRoot = Root("C:\a", RescanPolicy.Manual)
        Assert.IsFalse(scheduler.IsDue(nowManual))
        Dim nowHourly As IndexRoot = Root("C:\a", RescanPolicy.Interval, 1)
        Assert.IsTrue(scheduler.IsDue(nowHourly))

        scheduler.Forget(onStartup)
        Assert.IsTrue(scheduler.IsDue(onStartup), "忘れたルートは、スキャンしていないものとして扱う")
    End Sub

    ''' <summary>
    ''' 極端な値でも例外にしない。最後のスキャンが今より後（時計を戻した・壊れた値）なら期限が来ているとみなし、スキャンすれば今の時刻に戻る。
    ''' 極端に長い間隔は 100 年に丸める。最小値（スキャンしていない）は戻さない。Local の日時は UTC に直す。
    ''' </summary>
    <TestMethod>
    Public Sub ToleratesExtremeTimes()
        Dim now As New DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)
        Dim scheduler As New RescanScheduler(Function() now)
        Dim future As IndexRoot = Root("C:\a", RescanPolicy.Interval, 24)
        scheduler.Restore(future, DateTime.MaxValue.AddMinutes(-1))
        Assert.IsTrue(scheduler.IsDue(future), "時計を戻したときは、待たずにスキャンする")
        Assert.IsNull(scheduler.NextDue({future}))
        scheduler.MarkScanned(future)
        Assert.IsFalse(scheduler.IsDue(future))

        Dim huge As IndexRoot = Root("C:\b", RescanPolicy.Interval, Integer.MaxValue)
        scheduler.Restore(huge, now.AddHours(-1))
        Assert.IsFalse(scheduler.IsDue(huge))
        Assert.AreEqual(now.AddHours(-1).AddDays(365 * 100), scheduler.NextDue({huge}))
        scheduler.Restore(huge, DateTime.MaxValue.AddYears(-50))
        Assert.IsTrue(scheduler.IsDue(huge))

        Dim manual As IndexRoot = Root("C:\c", RescanPolicy.Manual)
        scheduler.Restore(manual, New DateTime(0L))
        Assert.IsTrue(scheduler.IsDue(manual), "スキャンしていない（最小値）なら、手動でもスキャンする")

        Dim local As IndexRoot = Root("C:\d", RescanPolicy.Interval, 1)
        scheduler.Restore(local, now.AddHours(-2).ToLocalTime())
        Assert.AreEqual(now.AddHours(-2), scheduler.LastScan(local).Value)
        Assert.AreEqual(DateTimeKind.Utc, scheduler.LastScan(local).Value.Kind)
    End Sub

End Class
