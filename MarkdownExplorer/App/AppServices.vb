Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Storage

''' <summary>
''' アプリ全体で 1 つずつ使うもの（保存先、ログ、設定）。起動時に <see cref="Initialize"/> と <see cref="LoadSettings"/>、
''' 終了時に <see cref="Shutdown"/> を呼ぶ。
''' </summary>
Friend NotInheritable Class AppServices

    Private Shared _paths As AppDataPaths
    Private Shared _log As FileLog
    Private Shared _settingsStore As SettingsStore
    Private Shared _settings As New AppSettings()
    Private Shared _canSaveSettings As Boolean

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

    ''' <summary>設定（02 §10）。読む前は既定値。</summary>
    Friend Shared ReadOnly Property Settings As AppSettings
        Get
            Return _settings
        End Get
    End Property

    ''' <summary>
    ''' 設定を保存してよいか。設定のファイルを読めなかった（使用中・権限がない）ときは False にして、
    ''' 既定値で元のファイルを上書きしないようにする。
    ''' </summary>
    Friend Shared ReadOnly Property CanSaveSettings As Boolean
        Get
            Return _canSaveSettings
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

    ''' <summary>
    ''' 起動時に設定を読む（04 §11。ローカルの小さなファイルなので、起動時のこの 1 回だけ UI を出す前に読む）。
    ''' 壊れていたら、<c>.bak</c> があれば askUseBackup で利用者に確かめ、なければ既定値で起動して notify で知らせる。
    ''' </summary>
    Friend Shared Sub LoadSettings(askUseBackup As Func(Of SettingsLoadResult, Boolean), notify As Action(Of String))
        _settingsStore = New SettingsStore(_paths.SettingsFile)
        Dim result As SettingsLoadResult
        Try
            result = _settingsStore.Load()
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Log.Write(LogLevel.Error, "設定のファイルを読めなかった: " & _settingsStore.Path, ex)
            _canSaveSettings = False
            notify("設定のファイルを読めませんでした。既定の設定で起動します。" & vbCrLf &
                   "元のファイルを守るため、今回の起動では設定を保存しません。" & vbCrLf & vbCrLf & _settingsStore.Path)
            Return
        End Try

        _canSaveSettings = True
        _settings = result.Settings
        Select Case result.Status
            Case SettingsLoadStatus.Loaded
                Log.Write(LogLevel.Info, "設定を読んだ: " & _settingsStore.Path)
                If result.BackupError IsNot Nothing Then Log.Write(LogLevel.Warning, "設定の .bak を作れなかった: " & _settingsStore.BackupPath, result.BackupError)
            Case SettingsLoadStatus.NotFound
                Log.Write(LogLevel.Info, "設定のファイルがないので、既定の設定で起動する")
            Case SettingsLoadStatus.Broken
                Log.Write(LogLevel.Warning, "設定のファイルが壊れていたので退避した: " & result.BrokenCopyPath, result.Error)
                If result.BackupAvailable AndAlso askUseBackup(result) Then
                    Try
                        _settings = _settingsStore.LoadBackup()
                        Log.Write(LogLevel.Info, "前回の設定（.bak）で起動する: " & _settingsStore.BackupPath)
                    Catch ex As Exception When TypeOf ex Is SettingsFormatException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        Log.Write(LogLevel.Error, "前回の設定（.bak）で起動できなかった: " & _settingsStore.BackupPath, ex)
                        notify("前回の設定（.bak）で起動できませんでした。既定の設定で起動します。" & vbCrLf & vbCrLf & ex.Message)
                    End Try
                ElseIf Not result.BackupAvailable Then
                    notify("設定のファイルが壊れていたため、既定の設定で起動します。" & vbCrLf &
                           "壊れたファイルは次の名前で残しています。" & vbCrLf & vbCrLf & result.BrokenCopyPath)
                End If
        End Select
        If _log IsNot Nothing Then _log.MinimumLevel = _settings.General.LogLevel
    End Sub

    ''' <summary>ログを書き終えてから閉じる。</summary>
    Friend Shared Sub Shutdown()
        If _log IsNot Nothing Then _log.Dispose()
    End Sub

End Class
