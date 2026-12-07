Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Update

''' <summary>更新の準備の段階（ダイアログの進み具合。03 §3.3）。</summary>
Friend Enum UpdateStage
    Downloading
    Extracting
End Enum

''' <summary>更新の準備の進み具合。</summary>
Friend NotInheritable Class UpdateProgress

    Friend Sub New(stage As UpdateStage, received As Long, total As Long)
        Me.Stage = stage
        Me.Received = received
        Me.Total = total
    End Sub

    Friend ReadOnly Property Stage As UpdateStage
    Friend ReadOnly Property Received As Long
    Friend ReadOnly Property Total As Long

End Class

''' <summary>準備のできた更新（展開した新しい版。02 §11.3 の 6）。</summary>
Friend NotInheritable Class PreparedUpdate

    Friend Sub New(release As ReleaseInfo, packageRoot As String)
        Me.Release = release
        Me.PackageRoot = packageRoot
    End Sub

    Friend ReadOnly Property Release As ReleaseInfo
    ''' <summary>展開した新しい版のフォルダ（根のフォルダの中。更新用の exe もここにある）。</summary>
    Friend ReadOnly Property PackageRoot As String

    Friend ReadOnly Property Version As Version
        Get
            Return Release.Version
        End Get
    End Property

End Class

''' <summary>更新の準備ができなかった（わけは画面に出す文）。</summary>
Friend NotInheritable Class UpdatePrepareException
    Inherits Exception

    Friend Sub New(message As String, Optional inner As Exception = Nothing)
        MyBase.New(message, inner)
    End Sub

End Class

''' <summary>
''' 更新の準備（02 §11.3 の 1〜5。04 §10.1）: exe のあるフォルダに書き込めるかを確かめ、保存データの <c>update\</c> の前の残りを消し（置き換えの記録は残す）、
''' アセットを選んでダウンロードし（大きさと SHA-256 を確かめる）、展開して、展開した exe の版がタグの版と同じことを確かめる。UI スレッドで待たない
''' （ダウンロードは非同期、展開は UI スレッドの外）。
''' </summary>
Friend NotInheritable Class UpdatePreparer

    Private ReadOnly _client As UpdateClient
    Private ReadOnly _updateFolder As String
    Private ReadOnly _appFolder As String

    Friend Sub New(client As UpdateClient, updateFolder As String, appFolder As String)
        _client = client
        _updateFolder = updateFolder
        _appFolder = appFolder
    End Sub

    ''' <summary>準備する。できなければ <see cref="UpdatePrepareException"/>（取り消しは OperationCanceledException）。</summary>
    Friend Async Function PrepareAsync(release As ReleaseInfo, progress As IProgress(Of UpdateProgress), cancellation As CancellationToken) As Task(Of PreparedUpdate)
        If release Is Nothing OrElse release.Version Is Nothing Then Throw New ArgumentException("版の形のリリースではありません。", NameOf(release))
        Dim writable As Boolean = Await Task.Run(Function() CanWrite(_appFolder)).ConfigureAwait(False)
        If Not writable Then
            Throw New UpdatePrepareException("このフォルダには書き込めないので、自動では更新できません。リリースのページから zip をダウンロードして、展開し直してください。" &
                                             vbCrLf & _appFolder)
        End If
        Dim problem As String = Nothing
        Dim asset As ReleaseAsset = UpdateCheck.FindPackage(release, problem, _client.AllowedPrefix)
        If asset Is Nothing Then Throw New UpdatePrepareException(problem & "。")
        Await Task.Run(Sub() CleanUpdateFolder(_updateFolder)).ConfigureAwait(False)
        Dim zip As String = Path.Combine(_updateFolder, asset.Name)
        Try
            ' 接続の開始（プロキシの解決など）で UI スレッドを止めないよう、UI スレッドの外で始める
            Await Task.Run(Function() _client.DownloadAsync(asset, zip, New DownloadProgress(progress, asset.Size), cancellation)).ConfigureAwait(False)
        Catch ex As UpdateDownloadException
            Throw New UpdatePrepareException(ex.Message & "。", ex)
        End Try
        If cancellation.IsCancellationRequested Then
            ' ダウンロードを終えた直後に取り消された。大きな zip を残さない
            Await Task.Run(Sub() TryDeleteFile(zip)).ConfigureAwait(False)
            cancellation.ThrowIfCancellationRequested()
        End If
        If progress IsNot Nothing Then progress.Report(New UpdateProgress(UpdateStage.Extracting, asset.Size, asset.Size))
        Dim version As Version = release.Version
        Dim destination As String = Path.Combine(_updateFolder, "v" & UpdateCheck.VersionText(version))
        Dim packageRoot As String = Await Task.Run(Function() Extract(zip, destination, version)).ConfigureAwait(False)
        Return New PreparedUpdate(release, packageRoot)
    End Function

    ''' <summary>展開し、exe の版を確かめる（合わなければ展開したものを消す）。ダウンロードした zip は消す。</summary>
    Private Shared Function Extract(zip As String, destination As String, version As Version) As String
        Dim packageRoot As String
        Try
            packageRoot = UpdatePackage.Extract(zip, destination, UpdateCheck.PackageFolderName(version))
        Catch ex As Exception When TypeOf ex Is InvalidDataException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Throw New UpdatePrepareException("ダウンロードした zip を展開できませんでした（" & ex.Message & "）。", ex)
        Finally
            TryDeleteFile(zip)
        End Try
        Dim exeVersion As Version = UpdatePackage.ReadMainExeVersion(packageRoot)
        If exeVersion Is Nothing OrElse UpdateCheck.Normalize(exeVersion) <> UpdateCheck.Normalize(version) Then
            TryDeleteFolder(destination)
            Throw New UpdatePrepareException(String.Format("ダウンロードした MarkdownExplorer.exe の版（{0}）が、リリースの版（{1}）と違います。",
                                                           If(exeVersion Is Nothing, "読めません", exeVersion.ToString()), UpdateCheck.VersionText(version)))
        End If
        Return packageRoot
    End Function

    ''' <summary>folder に書き込めるか（試しにファイルを作って消す。02 §11.3 の 1）。UI スレッドから呼ばない。</summary>
    Friend Shared Function CanWrite(folder As String) As Boolean
        Dim probe As String = Path.Combine(folder, ".mdexplorer-write-test-" & Guid.NewGuid().ToString("N") & ".tmp")
        Try
            Using stream As New FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)
            End Using
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Security.SecurityException
            AppServicesLog(LogLevel.Info, "exe のあるフォルダに書き込めない: " & folder & "（" & ex.Message & "）")
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 保存データの <c>update\</c> の前の残り（ダウンロード・展開したもの）を消す。置き換えの記録（<c>journal.txt</c>・<c>journal-*.txt</c>）は残す（02 §11.4）。
    ''' 消せないものは記録して残す（次の起動・更新で片付ける）。UI スレッドから呼ばない。
    ''' </summary>
    Friend Shared Sub CleanUpdateFolder(folder As String)
        If Not Directory.Exists(folder) Then Return
        Dim entries As List(Of String)
        Try
            entries = Directory.EnumerateFileSystemEntries(folder).ToList()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServicesLog(LogLevel.Warning, "更新のフォルダを読めなかった（片付けない）: " & folder & "（" & ex.Message & "）")
            Return
        End Try
        For Each entry As String In entries
            Dim name As String = Path.GetFileName(entry)
            If name.StartsWith("journal", StringComparison.OrdinalIgnoreCase) AndAlso name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) Then Continue For
            If Directory.Exists(entry) Then TryDeleteFolder(entry) Else TryDeleteFile(entry)
        Next
    End Sub

    Private Shared Sub TryDeleteFile(path As String)
        Try
            If File.Exists(path) Then File.Delete(path)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServicesLog(LogLevel.Warning, "更新の残りを消せなかった（次の起動・更新で片付ける）: " & path & "（" & ex.Message & "）")
        End Try
    End Sub

    Private Shared Sub TryDeleteFolder(path As String)
        Try
            If Directory.Exists(path) Then Directory.Delete(path, True)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServicesLog(LogLevel.Warning, "更新の残りを消せなかった（次の起動・更新で片付ける）: " & path & "（" & ex.Message & "）")
        End Try
    End Sub

    ''' <summary>受け取ったバイト数を、ダウンロードの段の進み具合にして渡す。</summary>
    Private NotInheritable Class DownloadProgress
        Implements IProgress(Of Long)

        Private ReadOnly _target As IProgress(Of UpdateProgress)
        Private ReadOnly _total As Long

        Friend Sub New(target As IProgress(Of UpdateProgress), total As Long)
            _target = target
            _total = total
        End Sub

        Public Sub Report(value As Long) Implements IProgress(Of Long).Report
            If _target IsNot Nothing Then _target.Report(New UpdateProgress(UpdateStage.Downloading, value, _total))
        End Sub

    End Class

    ''' <summary>ログに書く（単体テストでは、ログがないこともある）。</summary>
    Private Shared Sub AppServicesLog(level As LogLevel, message As String)
        If AppServices.Log IsNot Nothing Then AppServices.Log.Write(level, message)
    End Sub

End Class
