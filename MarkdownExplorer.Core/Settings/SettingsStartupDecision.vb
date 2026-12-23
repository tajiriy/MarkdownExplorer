Namespace Settings

    ''' <summary>設定を読めたあと、壊れていたときに利用者へどう続けるか（<see cref="SettingsStartupDecision.AfterRead"/> の出力）。</summary>
    Public Enum SettingsBrokenAction
        ''' <summary>何もしない（読めた・ファイルがなかった）。</summary>
        None
        ''' <summary><c>.bak</c> で起動するかを利用者に確かめる。はいなら <c>.bak</c> を読む。</summary>
        AskUseBackup
        ''' <summary><c>.bak</c> がないので、既定の設定で起動することを知らせる。</summary>
        NotifyNoBackup
    End Enum

    ''' <summary>設定を読めなかった（使用中・権限がない）ときの、その起動のふるまい（<see cref="SettingsStartupDecision.OnReadFailed"/> の出力）。</summary>
    Public NotInheritable Class SettingsReadFailedPlan
        Public Sub New(saveMode As SettingsSaveMode, indexHoldReason As String)
            Me.SaveMode = saveMode
            Me.IndexHoldReason = indexHoldReason
        End Sub

        ''' <summary>保存のしかた（読めなかったので <see cref="SettingsSaveMode.Never"/>）。</summary>
        Public ReadOnly Property SaveMode As SettingsSaveMode

        ''' <summary>索引の更新を止める理由（画面に出る）。</summary>
        Public ReadOnly Property IndexHoldReason As String
    End Class

    ''' <summary>設定を読めた（ファイルがなかった・壊れていた）ときの、続きの段取り（<see cref="SettingsStartupDecision.AfterRead"/> の出力）。</summary>
    Public NotInheritable Class SettingsAfterReadPlan
        Public Sub New(initialHoldReason As String, brokenAction As SettingsBrokenAction)
            Me.InitialHoldReason = initialHoldReason
            Me.BrokenAction = brokenAction
        End Sub

        ''' <summary>索引の更新を止める理由の最初の値（壊れていたときだけ。なければ <c>Nothing</c>）。</summary>
        Public ReadOnly Property InitialHoldReason As String

        ''' <summary>壊れていたときに、利用者へどう続けるか。</summary>
        Public ReadOnly Property BrokenAction As SettingsBrokenAction
    End Class

    ''' <summary>起動時の設定の読み込みを終えたときの、その起動のふるまい（<see cref="SettingsStartupDecision.Finish"/> の出力）。</summary>
    Public NotInheritable Class SettingsStartupOutcome
        Public Sub New(saveMode As SettingsSaveMode, indexHoldReason As String, settingsUncertain As Boolean, setupPending As Boolean)
            Me.SaveMode = saveMode
            Me.IndexHoldReason = indexHoldReason
            Me.SettingsUncertain = settingsUncertain
            Me.SetupPending = setupPending
        End Sub

        ''' <summary>保存のしかた。<see cref="SettingsSaveMode.OnlyByUser"/> なら、自動の保存をしないことを記録する。</summary>
        Public ReadOnly Property SaveMode As SettingsSaveMode

        ''' <summary>索引の更新を止める理由（止めないなら <c>Nothing</c>）。</summary>
        Public ReadOnly Property IndexHoldReason As String

        ''' <summary>ルートの設定が不確か（壊れていた・読めなかった）か。残っている索引を使えるので、「ルートがない」知らせを出さない。</summary>
        Public ReadOnly Property SettingsUncertain As Boolean

        ''' <summary>初回セットアップを出すか。</summary>
        Public ReadOnly Property SetupPending As Boolean
    End Class

    ''' <summary>
    ''' 起動時の設定の読み込みの結果から、どう続けるか（既定で始める・保存を止める・索引を止める・知らせる）を決める（04 §11、02 §2.2。M4-357a）。
    ''' <c>AppServices.LoadSettings</c> の分岐を表にしたもの。判断だけを持ち、ファイルは読まない。
    ''' </summary>
    Public NotInheritable Class SettingsStartupDecision

        ''' <summary>索引の更新を止める理由: 設定を読めなかった。</summary>
        Public Const HoldReasonReadFailed As String = "索引の更新を止めています（設定を読めなかったため）"

        ''' <summary>索引の更新を止める理由: 設定が壊れていた。</summary>
        Public Const HoldReasonBroken As String = "索引の更新を止めています（設定が壊れていたため）"

        ''' <summary>索引の更新を止める理由: 初回セットアップの前。</summary>
        Public Const HoldReasonNoRoots As String = "索引のルートがまだありません（初回セットアップの前）"

        Private Sub New()
        End Sub

        ''' <summary>設定のファイルを読めなかった（読み込みが例外で終わった）ときの、その起動のふるまい。設定は保存せず、索引の更新を止める。</summary>
        Public Shared Function OnReadFailed() As SettingsReadFailedPlan
            Return New SettingsReadFailedPlan(SettingsSavePolicy.Decide(readFailed:=True, status:=SettingsLoadStatus.Loaded, usedBackup:=False), HoldReasonReadFailed)
        End Function

        ''' <summary>設定を読めたあとの段取り。壊れていたら、索引を止めて、<c>.bak</c> があれば確かめ、なければ知らせる。</summary>
        Public Shared Function AfterRead(status As SettingsLoadStatus, backupAvailable As Boolean) As SettingsAfterReadPlan
            If status <> SettingsLoadStatus.Broken Then Return New SettingsAfterReadPlan(Nothing, SettingsBrokenAction.None)
            Return New SettingsAfterReadPlan(HoldReasonBroken, If(backupAvailable, SettingsBrokenAction.AskUseBackup, SettingsBrokenAction.NotifyNoBackup))
        End Function

        ''' <summary>
        ''' 読み込みと <c>.bak</c> の確かめを終えたときの、その起動のふるまい。
        ''' </summary>
        ''' <param name="status">読めたときの結果。</param>
        ''' <param name="usedBackup">壊れていたので、<c>.bak</c> で起動した。</param>
        ''' <param name="holdReason">ここまでの、索引を止める理由（<c>.bak</c> で起動できたら <c>Nothing</c>）。</param>
        ''' <param name="needsSetup">設定のルートがまだない（<c>Indexing.NeedsSetup</c>）。</param>
        Public Shared Function Finish(status As SettingsLoadStatus, usedBackup As Boolean, holdReason As String, needsSetup As Boolean) As SettingsStartupOutcome
            Dim saveMode As SettingsSaveMode = SettingsSavePolicy.Decide(readFailed:=False, status:=status, usedBackup:=usedBackup)
            Dim uncertain As Boolean = holdReason IsNot Nothing
            Dim setupPending As Boolean = False
            If holdReason Is Nothing AndAlso needsSetup Then
                holdReason = HoldReasonNoRoots
                setupPending = True
            End If
            Return New SettingsStartupOutcome(saveMode, holdReason, uncertain, setupPending)
        End Function

    End Class

End Namespace
