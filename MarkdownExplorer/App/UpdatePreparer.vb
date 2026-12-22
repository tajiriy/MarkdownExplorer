Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Update

''' <summary>更新の準備の段階（ダイアログの進み具合。03 §3.3）。</summary>
Friend Enum UpdateStage
    Downloading
    ''' <summary>配布フォルダの zip を読み込んでいる（02 §11.5）。</summary>
    ReadingFolder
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

    Friend Sub New(release As ReleaseInfo, packageRoot As String, Optional packageFile As String = Nothing, Optional sha256 As String = Nothing,
                   Optional packageFileSize As Long = 0)
        Me.Release = release
        Me.PackageRoot = packageRoot
        Me.PackageFile = packageFile
        Me.Sha256 = sha256
        Me.PackageFileSize = packageFileSize
    End Sub

    Friend ReadOnly Property Release As ReleaseInfo
    ''' <summary>展開した新しい版のフォルダ（根のフォルダの中。更新用の exe もここにある）。</summary>
    Friend ReadOnly Property PackageRoot As String
    ''' <summary>配布フォルダへ写すために残した zip（<c>update\</c> の中。残さないときは Nothing。02 §11.5）。</summary>
    Friend ReadOnly Property PackageFile As String
    ''' <summary><see cref="PackageFile"/> の SHA-256（小文字の 16 進。確かめた値）。</summary>
    Friend ReadOnly Property Sha256 As String
    ''' <summary><see cref="PackageFile"/> の大きさ（バイト。写す進み具合に使う）。</summary>
    Friend ReadOnly Property PackageFileSize As Long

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
    Private ReadOnly _folderClient As UpdateFolderClient
    Private ReadOnly _updateFolder As String
    Private ReadOnly _appFolder As String
    Private ReadOnly _keepPackage As Boolean
    Private ReadOnly _elevated As Boolean

    ''' <summary>
    ''' folderClient は配布フォルダの読み書き（配布フォルダのリリースを準備するときに使う）。keepPackage なら、GitHub からダウンロードした zip を展開の後も
    ''' 消さずに残す（配布フォルダへ写すため。02 §11.5）。
    ''' </summary>
    Friend Sub New(client As UpdateClient, updateFolder As String, appFolder As String, Optional folderClient As UpdateFolderClient = Nothing,
                   Optional keepPackage As Boolean = False, Optional elevated As Boolean = False)
        _client = client
        _folderClient = folderClient
        _updateFolder = updateFolder
        _appFolder = appFolder
        _keepPackage = keepPackage
        _elevated = elevated
    End Sub

    ''' <summary>準備する。できなければ <see cref="UpdatePrepareException"/>（取り消しは OperationCanceledException）。</summary>
    Friend Async Function PrepareAsync(release As ReleaseInfo, progress As IProgress(Of UpdateProgress), cancellation As CancellationToken) As Task(Of PreparedUpdate)
        If release Is Nothing OrElse release.Version Is Nothing Then Throw New ArgumentException("版の形のリリースではありません。", NameOf(release))
        ' 展開先（保存データの update\）と exe のフォルダが重なる配置は、置き換えられない。準備の最初で断る（B-UP-01）
        Dim placement As String = UpdaterCommandLine.CheckPlacement(_appFolder, _updateFolder)
        If placement IsNot Nothing Then
            Throw New UpdatePrepareException(placement & ManualInstallText(release.PackageFolder) & vbCrLf & _appFolder)
        End If
        ' 管理者として実行しているときは、利用者が書ける場所の exe と引数を、昇格したまま使うことになる。断って、手で展開し直す案内を出す（S-21）
        If _elevated Then
            Throw New UpdatePrepareException("管理者として実行しているので、自動では更新できません。" & ManualInstallText(release.PackageFolder) & vbCrLf & _appFolder)
        End If
        Dim writable As Boolean = Await Task.Run(Function() CanWrite(_appFolder)).ConfigureAwait(False)
        If Not writable Then
            Throw New UpdatePrepareException("このフォルダには書き込めないので、自動では更新できません。" & ManualInstallText(release.PackageFolder) & vbCrLf & _appFolder)
        End If
        If release.IsFromFolder Then Return Await PrepareFromFolderAsync(release, progress, cancellation).ConfigureAwait(False)
        Dim problem As String = Nothing
        Dim asset As ReleaseAsset = UpdateCheck.FindPackage(release, problem, _client.AllowedPrefix)
        If asset Is Nothing Then Throw New UpdatePrepareException(problem & "。")
        Await Task.Run(Sub() CleanUpdateFolder(_updateFolder)).ConfigureAwait(False)
        Dim zip As String = Path.Combine(_updateFolder, asset.Name)
        Try
            ' 接続の開始（プロキシの解決など）で UI スレッドを止めないよう、UI スレッドの外で始める
            Await Task.Run(Function() _client.DownloadAsync(asset, zip, New StageProgress(progress, UpdateStage.Downloading, asset.Size), cancellation)).ConfigureAwait(False)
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
        Dim keep As Boolean = _keepPackage
        Dim packageRoot As String = Await Task.Run(Function() Extract(zip, destination, version, keep)).ConfigureAwait(False)
        Return New PreparedUpdate(release, packageRoot, If(keep, zip, Nothing), asset.Sha256, asset.Size)
    End Function

    ''' <summary>
    ''' 配布フォルダのリリースを準備する（02 §11.5）: 前の残りを消し、配布フォルダの zip を <c>update\</c> に写して（大きさと、<c>.sha256</c> があれば SHA-256 を
    ''' 確かめる）、展開する。
    ''' </summary>
    Private Async Function PrepareFromFolderAsync(release As ReleaseInfo, progress As IProgress(Of UpdateProgress), cancellation As CancellationToken) As Task(Of PreparedUpdate)
        If _folderClient Is Nothing Then Throw New InvalidOperationException("配布フォルダの読み書きが渡されていません。")
        Await Task.Run(Sub() CleanUpdateFolder(_updateFolder)).ConfigureAwait(False)
        Dim zip As String = Path.Combine(_updateFolder, release.PackageName)
        If progress IsNot Nothing Then progress.Report(New UpdateProgress(UpdateStage.ReadingFolder, 0, release.PackageSize))
        Try
            Await Task.Run(Function() _folderClient.CopyInAsync(release, zip, New StageProgress(progress, UpdateStage.ReadingFolder, release.PackageSize), cancellation)).ConfigureAwait(False)
        Catch ex As UpdateFolderException
            Throw New UpdatePrepareException(ex.Message & "。", ex)
        End Try
        If cancellation.IsCancellationRequested Then
            ' 写し終えた直後に取り消された。大きな zip を残さない
            Await Task.Run(Sub() TryDeleteFile(zip)).ConfigureAwait(False)
            cancellation.ThrowIfCancellationRequested()
        End If
        If progress IsNot Nothing Then progress.Report(New UpdateProgress(UpdateStage.Extracting, release.PackageSize, release.PackageSize))
        Dim version As Version = release.Version
        Dim destination As String = Path.Combine(_updateFolder, "v" & UpdateCheck.VersionText(version))
        Dim packageRoot As String = Await Task.Run(Function() Extract(zip, destination, version, False)).ConfigureAwait(False)
        Return New PreparedUpdate(release, packageRoot)
    End Function

    ''' <summary>
    ''' zip を入れ直すときの案内（02 §11.3 の 1・§11.5）: packageFolder（配布フォルダ。GitHub なら Nothing）があれば配布フォルダの zip、なければリリースのページ。
    ''' </summary>
    Friend Shared Function ManualInstallText(packageFolder As String) As String
        If String.IsNullOrEmpty(packageFolder) Then Return "リリースのページから zip をダウンロードして、展開し直してください。"
        Return "配布フォルダ（" & packageFolder & "）の zip を展開し直してください。"
    End Function

    ''' <summary>
    ''' 展開し、exe の版を確かめる（合わなければ展開したものを消す）。zip は消す（keepZip なら、展開して版が合ったときだけ残す。配布フォルダへ写すため）。
    ''' </summary>
    Private Shared Function Extract(zip As String, destination As String, version As Version, keepZip As Boolean) As String
        Dim packageRoot As String
        Dim extracted As Boolean = False
        Try
            packageRoot = UpdatePackage.Extract(zip, destination, UpdateCheck.PackageFolderName(version))
            extracted = True
        Catch ex As Exception When TypeOf ex Is InvalidDataException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Throw New UpdatePrepareException("zip を展開できませんでした（" & ex.Message & "）。", ex)
        Finally
            If Not (keepZip AndAlso extracted) Then TryDeleteFile(zip)
        End Try
        Dim exeVersion As Version = UpdatePackage.ReadMainExeVersion(packageRoot)
        If exeVersion Is Nothing OrElse UpdateCheck.Normalize(exeVersion) <> UpdateCheck.Normalize(version) Then
            TryDeleteFolder(destination)
            If keepZip Then TryDeleteFile(zip)
            Throw New UpdatePrepareException(String.Format("zip の中の MarkdownExplorer.exe の版（{0}）が、リリースの版（{1}）と違います。",
                                                           If(exeVersion Is Nothing, "読めません", exeVersion.ToString()), UpdateCheck.VersionText(version)))
        End If
        Return packageRoot
    End Function

    <Runtime.InteropServices.DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function GetTokenInformation(tokenHandle As IntPtr, tokenInformationClass As Integer, ByRef tokenInformation As Integer,
                                                tokenInformationLength As Integer, ByRef returnLength As Integer) As Boolean
    End Function

    ''' <summary>
    ''' この起動が、UAC の「管理者として実行」で昇格しているか（トークンの昇格の種類が Full のとき）。標準ユーザー・昇格していない管理者・UAC が無効な PC・
    ''' 組み込みの Administrator（昇格の種類が Default）は False（自動更新を断らない）。調べられなければ False。
    ''' </summary>
    Friend Shared Function IsElevated() As Boolean
        Try
            Using identity As Security.Principal.WindowsIdentity = Security.Principal.WindowsIdentity.GetCurrent()
                Dim elevationType As Integer
                Dim returned As Integer
                ' TokenElevationType = 18。1 = Default、2 = Full（昇格した）、3 = Limited
                If Not GetTokenInformation(identity.Token, 18, elevationType, 4, returned) Then Return False
                Return elevationType = 2
            End Using
        Catch ex As Exception When TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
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

    ''' <summary>受け取ったバイト数を、その段（ダウンロード・配布フォルダの読み込み）の進み具合にして渡す。</summary>
    Private NotInheritable Class StageProgress
        Implements IProgress(Of Long)

        Private ReadOnly _target As IProgress(Of UpdateProgress)
        Private ReadOnly _stage As UpdateStage
        Private ReadOnly _total As Long

        Friend Sub New(target As IProgress(Of UpdateProgress), stage As UpdateStage, total As Long)
            _target = target
            _stage = stage
            _total = total
        End Sub

        Public Sub Report(value As Long) Implements IProgress(Of Long).Report
            If _target IsNot Nothing Then _target.Report(New UpdateProgress(_stage, value, _total))
        End Sub

    End Class

    ''' <summary>ログに書く（単体テストでは、ログがないこともある）。</summary>
    Friend Shared Sub AppServicesLog(level As LogLevel, message As String)
        If AppServices.Log IsNot Nothing Then AppServices.Log.Write(level, message)
    End Sub

End Class
