Namespace QuickAccess

    ''' <summary>
    ''' 壊れた <c>app.db</c> を作り直したときに、ピン・グループをバックアップから戻す（04 §11、M1-77a）。戻すかは利用者に確かめる（呼び出し側）。
    ''' ファイルの I/O なので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class PinRecovery

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 戻すかを確かめるバックアップ（ピンが 1 つ以上ある、読める最も新しい世代）。次のどれかなら Nothing（確かめない）:
        ''' 起動時に作り直していない（<see cref="AppDatabaseOpenStatus.Recovered"/> でない）、戻せるバックアップがない、作り直した後にもうピンがある。
        ''' </summary>
        Public Shared Function FindRestorable(openResult As AppDatabaseOpenResult, pins As PinStore, backups As PinBackups) As PinBackup
            If openResult Is Nothing OrElse pins Is Nothing OrElse backups Is Nothing Then Return Nothing
            If openResult.Status <> AppDatabaseOpenStatus.Recovered Then Return Nothing
            If pins.GetPins().Count > 0 Then Return Nothing
            Return backups.LoadLatest(requirePins:=True)
        End Function

        ''' <summary>
        ''' バックアップのピン・グループを戻す。戻したピンの数を返す。置き換えではなく足す（同じ名前のグループへ足し、ピン留め済みの場所は飛ばす）ので、
        ''' 作り直した空の app.db では置き換えと同じになり、確かめている間に足されたピンも消さない。
        ''' </summary>
        Public Shared Function Restore(pins As PinStore, backup As PinBackup) As Integer
            If pins Is Nothing Then Throw New ArgumentNullException(NameOf(pins))
            If backup Is Nothing Then Throw New ArgumentNullException(NameOf(backup))
            Return pins.Import(backup.Export, replace:=False).PinCount
        End Function

    End Class

End Namespace
