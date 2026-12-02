Imports System.IO
Imports System.Text

''' <summary>
''' 記録を %LOCALAPPDATA%\MarkdownExplorer.Spikes\T8-SingleInstance\t8.log に追記する（T8）。
''' 複数のプロセスが書くので、時刻（ミリ秒）と PID を付け、書き込みが重なったら少し待ってやり直す。
''' </summary>
Friend Module SpikeLog

    Private ReadOnly LogPath As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownExplorer.Spikes", "T8-SingleInstance", "t8.log")

    Private ReadOnly ProcessId As Integer = GetProcessId()

    Private Function GetProcessId() As Integer
        Using self As Process = Process.GetCurrentProcess()
            Return self.Id
        End Using
    End Function

    Friend Sub Write(text As String)
        Dim line As String = String.Format("{0:HH:mm:ss.fff} [{1}] {2}{3}", DateTime.Now, ProcessId, text, Environment.NewLine)
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath))
        For attempt As Integer = 1 To 10
            Try
                File.AppendAllText(LogPath, line, Encoding.UTF8)
                Return
            Catch ex As IOException
                Threading.Thread.Sleep(20)
            End Try
        Next
    End Sub

    ''' <summary>このプロセスが起動してからの時間（ミリ秒）。</summary>
    Friend Function SinceProcessStart() As Double
        Using self As Process = Process.GetCurrentProcess()
            Return (DateTime.Now - self.StartTime).TotalMilliseconds
        End Using
    End Function

End Module

''' <summary>コマンドラインの引数（パスと、検証用のオプション）。</summary>
Friend NotInheritable Class SpikeOptions

    ''' <summary>開くパス（なければ Nothing）。</summary>
    Friend Property Path As String
    ''' <summary>ウィンドウを自動で閉じるまでの時間（0 なら閉じない）。画面のロック中に、閉じる操作を再現するため。</summary>
    Friend Property AutoCloseMilliseconds As Integer
    ''' <summary>最後のウィンドウを閉じた後の保存（スナップショットの保存の代わり）にかける時間。</summary>
    Friend Property SaveMilliseconds As Integer = 3000

    Friend Shared Function Parse(args As IEnumerable(Of String)) As SpikeOptions
        Dim options As New SpikeOptions()
        For Each arg As String In args
            If arg.StartsWith("--auto-close=", StringComparison.Ordinal) Then
                options.AutoCloseMilliseconds = Integer.Parse(arg.Substring("--auto-close=".Length), Globalization.CultureInfo.InvariantCulture)
            ElseIf arg.StartsWith("--save=", StringComparison.Ordinal) Then
                options.SaveMilliseconds = Integer.Parse(arg.Substring("--save=".Length), Globalization.CultureInfo.InvariantCulture)
            ElseIf Not arg.StartsWith("--", StringComparison.Ordinal) AndAlso options.Path Is Nothing Then
                options.Path = arg
            End If
        Next
        Return options
    End Function

End Class
