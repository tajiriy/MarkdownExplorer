Namespace Logging

    ''' <summary>何も書かないログ。ログを用意する前（起動の途中で失敗した場合など）に、呼び出し側が Nothing を気にせずに済むように使う。</summary>
    Public NotInheritable Class NullLog
        Implements ILog

        ''' <summary>共有のインスタンス。</summary>
        Public Shared ReadOnly Instance As New NullLog()

        Private Sub New()
        End Sub

        Public Property MinimumLevel As LogLevel = LogLevel.Error Implements ILog.MinimumLevel

        Public Sub Write(level As LogLevel, message As String, Optional exception As Exception = Nothing) Implements ILog.Write
        End Sub

    End Class

End Namespace
