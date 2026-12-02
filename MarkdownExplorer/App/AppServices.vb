Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Storage

''' <summary>
''' アプリ全体で 1 つずつ使うもの（保存先、ログ）。起動時に <see cref="Initialize"/>、終了時に <see cref="Shutdown"/> を呼ぶ。
''' </summary>
Friend NotInheritable Class AppServices

    Private Shared _paths As AppDataPaths
    Private Shared _log As FileLog

    Private Sub New()
    End Sub

    ''' <summary>保存データの置き場所（04 §11）。</summary>
    Friend Shared ReadOnly Property Paths As AppDataPaths
        Get
            Return _paths
        End Get
    End Property

    ''' <summary>ログ（04 §12）。用意する前（起動の途中で失敗した場合など）は、何も書かないログを返す。</summary>
    Friend Shared ReadOnly Property Log As ILog
        Get
            If _log Is Nothing Then Return NullLog.Instance
            Return _log
        End Get
    End Property

    ''' <summary>保存先とログを用意する。古いログの削除はファイル I/O なので、UI スレッドの外で行う。</summary>
    Friend Shared Sub Initialize(paths As AppDataPaths)
        _paths = paths
        _log = New FileLog(paths.LogsFolder, LogLevel.Info)
        Dim log As FileLog = _log
        Task.Run(
            Sub()
                Try
                    log.DeleteOldFiles()
                Catch ex As IO.IOException
                    log.Write(LogLevel.Warning, "古いログを消せなかった: " & log.Folder, ex)
                Catch ex As UnauthorizedAccessException
                    log.Write(LogLevel.Warning, "古いログを消せなかった: " & log.Folder, ex)
                End Try
            End Sub)
    End Sub

    ''' <summary>ログを書き終えてから閉じる。</summary>
    Friend Shared Sub Shutdown()
        If _log IsNot Nothing Then _log.Dispose()
    End Sub

End Class
