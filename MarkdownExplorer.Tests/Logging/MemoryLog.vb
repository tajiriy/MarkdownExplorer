Imports System.Collections.Concurrent
Imports MarkdownExplorer.Core.Logging

''' <summary>テスト用のログ。書いたものをメモリに残す（複数のスレッドから書いてよい）。</summary>
Friend NotInheritable Class MemoryLog
    Implements ILog

    Public ReadOnly Entries As New ConcurrentQueue(Of Tuple(Of LogLevel, String, Exception))()

    Public Property MinimumLevel As LogLevel = LogLevel.Debug Implements ILog.MinimumLevel

    Public Sub Write(level As LogLevel, message As String, Optional exception As Exception = Nothing) Implements ILog.Write
        If level < MinimumLevel Then Return
        Entries.Enqueue(Tuple.Create(level, message, exception))
    End Sub

End Class
