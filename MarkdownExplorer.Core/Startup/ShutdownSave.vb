Imports MarkdownExplorer.Core.Logging

Namespace Startup

    ''' <summary>
    ''' OS のシャットダウン・サインアウトの保存の順（B-FS-03。M4-327）。OS の問い合わせ（まだ終わると決まっていない）の段階でも呼ぶので、窓は閉じない:
    ''' 開いている各ウィンドウに、閉じるときに設定へ書いている状態を書かせてから（確かめは出さない）、同期で保存する。状態の書き込みが失敗しても保存は続ける。
    ''' 何度呼んでもよい（シャットダウンが取り消された後の、本当の終了でもう一度保存するため）。
    ''' </summary>
    Public NotInheritable Class ShutdownSave

        Private Sub New()
        End Sub

        ''' <summary>stateWriters を順に動かし、それから save を動かす。</summary>
        Public Shared Sub Run(stateWriters As IEnumerable(Of Action), save As Action, Optional log As ILog = Nothing)
            If save Is Nothing Then Throw New ArgumentNullException(NameOf(save))
            If stateWriters IsNot Nothing Then
                For Each writer As Action In stateWriters
                    Try
                        writer()
                    Catch ex As Exception
                        If log IsNot Nothing Then log.Write(LogLevel.Warning, "シャットダウンの前に、ウィンドウの状態を設定へ書けなかった", ex)
                    End Try
                Next
            End If
            save()
        End Sub

    End Class

End Namespace
