Namespace Logging

    ''' <summary>未処理の例外を利用者に知らせる文面（04 §12。詳しい内容はログに残し、画面には簡潔に出す）。</summary>
    Public NotInheritable Class ErrorReport

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 利用者に見せる文面を作る。willExit はアプリを終えるかどうか（バックグラウンドのスレッドの例外では、.NET がプロセスを終える）。
        ''' logFolder はログの場所（詳しい内容の案内に使う。Nothing なら書かない）。
        ''' </summary>
        Public Shared Function UserMessage(exception As Exception, willExit As Boolean, logFolder As String) As String
            If exception Is Nothing Then Throw New ArgumentNullException(NameOf(exception))
            Dim text As New Text.StringBuilder()
            text.AppendLine("予期しないエラーが起きました。")
            text.AppendLine()
            text.Append(exception.GetType().Name).Append(": ").AppendLine(exception.Message)
            text.AppendLine()
            text.AppendLine(If(willExit, "アプリを終了します。", "作業を続けられますが、動作がおかしいときはアプリを再起動してください。"))
            If logFolder IsNot Nothing Then text.Append("詳しい内容はログにあります: ").Append(logFolder)
            Return text.ToString().TrimEnd()
        End Function

        ''' <summary>
        ''' 想定内のエラー（アクセス拒否・切断など）を、ログの 1 行に収まる「例外の種類: メッセージ」にする（スタックトレースは付けない。数が多くなりやすく、
        ''' ほかの記録が埋もれるため。04 §12。M4-148）。メッセージの改行は空白にする。
        ''' </summary>
        Public Shared Function Brief(exception As Exception) As String
            If exception Is Nothing Then Throw New ArgumentNullException(NameOf(exception))
            Dim message As String = If(exception.Message, String.Empty).Replace(vbCrLf, " ").Replace(vbCr, " ").Replace(vbLf, " ").Trim()
            Return exception.GetType().Name & ": " & message
        End Function

    End Class

End Namespace
