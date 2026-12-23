Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>起動時の設定の読み込みの結果から、どう続けるかの決定表（M4-357a）。</summary>
<TestClass>
Public Class SettingsStartupDecisionTests

    <TestMethod>
    Public Sub ReadFailed_NeverSavesAndHoldsIndex()
        Dim plan As SettingsReadFailedPlan = SettingsStartupDecision.OnReadFailed()
        Assert.AreEqual(SettingsSaveMode.Never, plan.SaveMode)
        Assert.AreEqual("索引の更新を止めています（設定を読めなかったため）", plan.IndexHoldReason)
    End Sub

    <TestMethod>
    Public Sub AfterRead_TableByStatusAndBackup()
        ' 読めた・なかった: 止めず、何もしない
        For Each status As SettingsLoadStatus In {SettingsLoadStatus.Loaded, SettingsLoadStatus.NotFound}
            For Each backup As Boolean In {True, False}
                Dim plan As SettingsAfterReadPlan = SettingsStartupDecision.AfterRead(status, backup)
                Assert.IsNull(plan.InitialHoldReason)
                Assert.AreEqual(SettingsBrokenAction.None, plan.BrokenAction)
            Next
        Next
        ' 壊れていた: 索引を止める。.bak があれば確かめ、なければ知らせる
        Dim withBackup As SettingsAfterReadPlan = SettingsStartupDecision.AfterRead(SettingsLoadStatus.Broken, True)
        Assert.AreEqual("索引の更新を止めています（設定が壊れていたため）", withBackup.InitialHoldReason)
        Assert.AreEqual(SettingsBrokenAction.AskUseBackup, withBackup.BrokenAction)
        Dim noBackup As SettingsAfterReadPlan = SettingsStartupDecision.AfterRead(SettingsLoadStatus.Broken, False)
        Assert.AreEqual("索引の更新を止めています（設定が壊れていたため）", noBackup.InitialHoldReason)
        Assert.AreEqual(SettingsBrokenAction.NotifyNoBackup, noBackup.BrokenAction)
    End Sub

    <TestMethod>
    Public Sub Finish_Loaded_WithRootsOrWithout()
        Dim withRoots As SettingsStartupOutcome = SettingsStartupDecision.Finish(SettingsLoadStatus.Loaded, False, Nothing, needsSetup:=False)
        Assert.AreEqual(SettingsSaveMode.Always, withRoots.SaveMode)
        Assert.IsNull(withRoots.IndexHoldReason)
        Assert.IsFalse(withRoots.SettingsUncertain)
        Assert.IsFalse(withRoots.SetupPending)

        Dim noRoots As SettingsStartupOutcome = SettingsStartupDecision.Finish(SettingsLoadStatus.Loaded, False, Nothing, needsSetup:=True)
        Assert.AreEqual(SettingsSaveMode.Always, noRoots.SaveMode)
        Assert.AreEqual("索引のルートがまだありません（初回セットアップの前）", noRoots.IndexHoldReason)
        Assert.IsFalse(noRoots.SettingsUncertain)
        Assert.IsTrue(noRoots.SetupPending)
    End Sub

    <TestMethod>
    Public Sub Finish_NotFound_FirstRunShowsSetup()
        Dim outcome As SettingsStartupOutcome = SettingsStartupDecision.Finish(SettingsLoadStatus.NotFound, False, Nothing, needsSetup:=True)
        Assert.AreEqual(SettingsSaveMode.Always, outcome.SaveMode)
        Assert.IsTrue(outcome.SetupPending)
        Assert.IsFalse(outcome.SettingsUncertain)
    End Sub

    <TestMethod>
    Public Sub Finish_Broken_DefaultsKeepHoldAndSaveOnlyByUser()
        ' 既定値で起動（.bak なし・いいえ・読めなかった）: 利用者が適用したときだけ保存。索引は止めたまま。初回セットアップは出さない
        Dim outcome As SettingsStartupOutcome = SettingsStartupDecision.Finish(SettingsLoadStatus.Broken, False, SettingsStartupDecision.HoldReasonBroken, needsSetup:=True)
        Assert.AreEqual(SettingsSaveMode.OnlyByUser, outcome.SaveMode)
        Assert.AreEqual(SettingsStartupDecision.HoldReasonBroken, outcome.IndexHoldReason)
        Assert.IsTrue(outcome.SettingsUncertain)
        Assert.IsFalse(outcome.SetupPending)
    End Sub

    <TestMethod>
    Public Sub Finish_Broken_BackupUsed()
        ' .bak で起動: 止めを外し、いつでも保存。ルートがなければ初回セットアップ
        Dim ok As SettingsStartupOutcome = SettingsStartupDecision.Finish(SettingsLoadStatus.Broken, True, Nothing, needsSetup:=False)
        Assert.AreEqual(SettingsSaveMode.Always, ok.SaveMode)
        Assert.IsNull(ok.IndexHoldReason)
        Assert.IsFalse(ok.SettingsUncertain)
        Assert.IsFalse(ok.SetupPending)

        Dim noRoots As SettingsStartupOutcome = SettingsStartupDecision.Finish(SettingsLoadStatus.Broken, True, Nothing, needsSetup:=True)
        Assert.AreEqual(SettingsStartupDecision.HoldReasonNoRoots, noRoots.IndexHoldReason)
        Assert.IsTrue(noRoots.SetupPending)
    End Sub

End Class
