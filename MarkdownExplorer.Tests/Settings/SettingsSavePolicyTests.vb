Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>その起動で設定をどう保存してよいか（04 §11、07 §4 の 4 の推奨 (d)。M3-00c）。</summary>
<TestClass>
Public Class SettingsSavePolicyTests

    ''' <summary>読めなかったら保存しない。壊れていて既定値で起動したら、利用者が適用したときだけ。.bak で起動した・読めた・なかったら、いつでも。</summary>
    <TestMethod>
    Public Sub DecidesSaveMode()
        Assert.AreEqual(SettingsSaveMode.Never, SettingsSavePolicy.Decide(True, SettingsLoadStatus.Loaded, False))
        Assert.AreEqual(SettingsSaveMode.OnlyByUser, SettingsSavePolicy.Decide(False, SettingsLoadStatus.Broken, False))
        Assert.AreEqual(SettingsSaveMode.Always, SettingsSavePolicy.Decide(False, SettingsLoadStatus.Broken, True))
        Assert.AreEqual(SettingsSaveMode.Always, SettingsSavePolicy.Decide(False, SettingsLoadStatus.Loaded, False))
        Assert.AreEqual(SettingsSaveMode.Always, SettingsSavePolicy.Decide(False, SettingsLoadStatus.NotFound, False))
    End Sub

    ''' <summary>自動の保存（終了時・その場の保存）と、利用者が設定ウィンドウで適用した保存の許し方。</summary>
    <TestMethod>
    Public Sub AllowsSavesByMode()
        Assert.IsTrue(SettingsSavePolicy.Allows(SettingsSaveMode.Always, byUser:=False))
        Assert.IsTrue(SettingsSavePolicy.Allows(SettingsSaveMode.Always, byUser:=True))
        Assert.IsFalse(SettingsSavePolicy.Allows(SettingsSaveMode.OnlyByUser, byUser:=False))
        Assert.IsTrue(SettingsSavePolicy.Allows(SettingsSaveMode.OnlyByUser, byUser:=True))
        Assert.IsFalse(SettingsSavePolicy.Allows(SettingsSaveMode.Never, byUser:=False))
        Assert.IsFalse(SettingsSavePolicy.Allows(SettingsSaveMode.Never, byUser:=True))
    End Sub

End Class
