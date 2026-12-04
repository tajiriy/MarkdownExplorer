Namespace Settings

    ''' <summary>その起動で、設定をどう保存してよいか（04 §11。M3-00c）。</summary>
    Public Enum SettingsSaveMode
        ''' <summary>いつでも保存する（終了時・その場の保存・設定ウィンドウ）。</summary>
        Always
        ''' <summary>利用者が設定ウィンドウで適用したときだけ保存する（自動では保存しない）。</summary>
        OnlyByUser
        ''' <summary>保存しない（読めなかった元のファイルを守る）。</summary>
        Never
    End Enum

    ''' <summary>
    ''' 起動時の設定の読み込みの結果から、その起動で設定をどう保存してよいかを決める（04 §11、07 §4 の 4 の推奨 (d)。M3-00c）。
    ''' 読めなかった（使用中・権限がない）ときは保存しない。壊れていて既定値で起動した（<c>.bak</c> で起動しなかった・できなかった）ときは、終了時やその場の
    ''' 自動の保存では書かず、利用者が設定ウィンドウで適用したときだけ書く（既定値で <c>.bak</c> を上書きして、最後に読めたよい設定を失わないため。その回の変更は、
    ''' 利用者が決めたものだけが残る）。それ以外は、いつでも保存する。
    ''' </summary>
    Public NotInheritable Class SettingsSavePolicy

        Private Sub New()
        End Sub

        ''' <param name="readFailed">設定のファイルを読めなかった（読み込みが例外で終わった）。</param>
        ''' <param name="status">読めたときの結果（readFailed のときは使わない）。</param>
        ''' <param name="usedBackup">壊れていたので、<c>.bak</c> で起動した。</param>
        Public Shared Function Decide(readFailed As Boolean, status As SettingsLoadStatus, usedBackup As Boolean) As SettingsSaveMode
            If readFailed Then Return SettingsSaveMode.Never
            If status = SettingsLoadStatus.Broken AndAlso Not usedBackup Then Return SettingsSaveMode.OnlyByUser
            Return SettingsSaveMode.Always
        End Function

        ''' <summary>mode のとき、保存してよいか。byUser は、利用者が設定ウィンドウで適用した保存か。</summary>
        Public Shared Function Allows(mode As SettingsSaveMode, byUser As Boolean) As Boolean
            Select Case mode
                Case SettingsSaveMode.Always
                    Return True
                Case SettingsSaveMode.OnlyByUser
                    Return byUser
                Case Else
                    Return False
            End Select
        End Function

    End Class

End Namespace
