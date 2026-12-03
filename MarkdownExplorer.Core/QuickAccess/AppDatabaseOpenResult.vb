Namespace QuickAccess

    ''' <summary>起動時に app.db を開いた結果（<see cref="AppDatabase.InitializeOrRecover"/>。M1-73a）。</summary>
    Public Enum AppDatabaseOpenStatus
        ''' <summary>あったものを開いた。</summary>
        Opened
        ''' <summary>なかったので作った（初回の起動）。</summary>
        Created
        ''' <summary>壊れていたので退避して、空で作り直した。</summary>
        Recovered
    End Enum

    ''' <summary>起動時に app.db を開いた結果（M1-73a）。</summary>
    Public NotInheritable Class AppDatabaseOpenResult

        Friend Sub New(status As AppDatabaseOpenStatus, brokenCopyPath As String, [error] As Exception)
            Me.Status = status
            Me.BrokenCopyPath = brokenCopyPath
            Me.Error = [error]
        End Sub

        Public ReadOnly Property Status As AppDatabaseOpenStatus

        ''' <summary>
        ''' 退避したファイル（<c>app.db.broken-&lt;日時&gt;</c>）。壊れていたとき（<see cref="AppDatabaseOpenStatus.Recovered"/>）と、app.db がないのに
        ''' -wal・-shm だけが残っていたとき（<see cref="AppDatabaseOpenStatus.Created"/>。退避したのは -wal・-shm だけ）。それ以外は Nothing。
        ''' </summary>
        Public ReadOnly Property BrokenCopyPath As String

        ''' <summary>壊れていたときの内容（SQLite の例外か、整合性の確認で見つかった問題）。それ以外は Nothing。</summary>
        Public ReadOnly Property [Error] As Exception

    End Class

    ''' <summary>壊れた app.db を退避した後で、作り直せなかった（M1-73a）。退避した先を持つ（記録に残すため）。</summary>
    Public NotInheritable Class AppDatabaseRecoveryException
        Inherits Exception

        Public Sub New(brokenCopyPath As String, innerException As Exception)
            MyBase.New("壊れた app.db を退避したが、作り直せなかった（退避した先: " & brokenCopyPath & "）", innerException)
            Me.BrokenCopyPath = brokenCopyPath
        End Sub

        ''' <summary>退避した先。</summary>
        Public ReadOnly Property BrokenCopyPath As String

    End Class

    ''' <summary>整合性の確認（<c>PRAGMA quick_check</c>）で問題が見つかった（M1-73a）。</summary>
    Public NotInheritable Class AppDatabaseCorruptException
        Inherits Exception

        Public Sub New(message As String)
            MyBase.New("app.db の整合性の確認で問題が見つかった: " & message)
        End Sub

    End Class

End Namespace
