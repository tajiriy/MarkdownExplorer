Imports System.Globalization
Imports System.IO
Imports System.Text

''' <summary>
''' 更新用の exe の記録（04 §10.1）。保存データの <c>logs\update-yyyy-MM-dd.log</c> に書き足す（アプリのログとは別のファイル。同時に書かないため。
''' 古いものはアプリが同じ日数で消す）。書けなくても更新は続ける（記録の失敗を記録する先がないため）。
''' </summary>
Public NotInheritable Class UpdateLog

    Private ReadOnly _folder As String

    Public Sub New(dataFolder As String)
        _folder = Path.Combine(dataFolder, "logs")
    End Sub

    Public Sub Write(message As String)
        Dim now As DateTime = DateTime.Now
        Dim line As String = now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) & " [UPDATE] " & message & Environment.NewLine
        Try
            Directory.CreateDirectory(_folder)
            File.AppendAllText(Path.Combine(_folder, "update-" & now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & ".log"), line, New UTF8Encoding(False))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' 記録の失敗は記録できない。更新は続ける
        End Try
    End Sub

End Class
