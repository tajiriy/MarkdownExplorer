Imports System.Globalization
Imports System.IO
Imports System.Text

Namespace Settings

    ''' <summary>設定のファイルを読んだ結果。</summary>
    Public Enum SettingsLoadStatus
        ''' <summary>読めた。</summary>
        Loaded
        ''' <summary>ファイルがなかった（初回）。既定値を使う。</summary>
        NotFound
        ''' <summary>壊れていた。壊れたファイルは退避した。<c>.bak</c> で起動するかを利用者に確かめる。</summary>
        Broken
    End Enum

    ''' <summary><see cref="SettingsStore.Load"/> の結果。</summary>
    Public NotInheritable Class SettingsLoadResult

        Friend Sub New(status As SettingsLoadStatus, settings As AppSettings, brokenCopyPath As String, backupAvailable As Boolean, [error] As Exception,
                       Optional backupError As Exception = Nothing)
            Me.Status = status
            Me.Settings = settings
            Me.BrokenCopyPath = brokenCopyPath
            Me.BackupAvailable = backupAvailable
            Me.Error = [error]
            Me.BackupError = backupError
        End Sub

        ''' <summary>読めたが、<c>.bak</c> を作れなかったときの原因（読んだ設定はそのまま使う。呼び出し側は警告としてログに残す）。</summary>
        Public ReadOnly Property BackupError As Exception

        Public ReadOnly Property Status As SettingsLoadStatus

        ''' <summary>読めたときは読んだ設定。なかったとき・壊れていたときは既定値。</summary>
        Public ReadOnly Property Settings As AppSettings

        ''' <summary>壊れていたときに退避したファイル（<c>settings.json.broken-&lt;日時&gt;</c>）。</summary>
        Public ReadOnly Property BrokenCopyPath As String

        ''' <summary>壊れていたときに、正常に読めた最後のもの（<c>.bak</c>）があるか。</summary>
        Public ReadOnly Property BackupAvailable As Boolean

        ''' <summary>壊れていたときの原因。</summary>
        Public ReadOnly Property [Error] As Exception

    End Class

    ''' <summary>
    ''' <c>settings.json</c> の読み書き（04 §11）。設定・ルート・除外ルールは作り直せないので、次のように守る。
    ''' <list type="bullet">
    ''' <item>書き込みは一時ファイル（<c>.tmp</c>）に書いてから置き換える（途中で落ちても元のファイルが残る）。</item>
    ''' <item>正常に読めたら、そのファイルを <c>.bak</c> として 1 世代残す。</item>
    ''' <item>壊れていたら <c>settings.json.broken-&lt;日時&gt;</c> として退避し、既定値で上書きしない。<c>.bak</c> で起動するかは呼び出し側が利用者に確かめる。</item>
    ''' </list>
    ''' ファイル I/O をするので、UI スレッドで呼ぶのは起動時の 1 回（ローカルの小さなファイル）だけにする。
    ''' </summary>
    Public NotInheritable Class SettingsStore

        Private ReadOnly _path As String
        Private ReadOnly _clock As Func(Of DateTime)

        ''' <summary>path は <c>settings.json</c> のパス（<see cref="Storage.AppDataPaths.SettingsFile"/>）。clock は退避の名前の日時（テストで差し替える）。</summary>
        Public Sub New(path As String, Optional clock As Func(Of DateTime) = Nothing)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("設定のファイルのパスが空です。", NameOf(path))
            _path = path
            _clock = If(clock, Function() DateTime.Now)
        End Sub

        ''' <summary>設定のファイルのパス。</summary>
        Public ReadOnly Property Path As String
            Get
                Return _path
            End Get
        End Property

        ''' <summary>正常に読めた最後のもの。</summary>
        Public ReadOnly Property BackupPath As String
            Get
                Return _path & ".bak"
            End Get
        End Property

        Private ReadOnly Property TemporaryPath As String
            Get
                Return _path & ".tmp"
            End Get
        End Property

        ''' <summary>
        ''' 読む。読めたら <c>.bak</c> を更新する。なければ既定値を、壊れていたら退避して既定値を返す（<see cref="SettingsLoadResult.Status"/>）。
        ''' </summary>
        ''' <exception cref="IOException">読めない（使用中など）。このときは何も変えない（既定値で上書きしないよう、呼び出し側は保存を止める）。</exception>
        ''' <exception cref="UnauthorizedAccessException">読む権限がない。</exception>
        Public Function Load() As SettingsLoadResult
            If Not File.Exists(_path) Then Return New SettingsLoadResult(SettingsLoadStatus.NotFound, New AppSettings(), Nothing, False, Nothing)
            Dim settings As AppSettings
            Try
                settings = SettingsSerializer.Deserialize(File.ReadAllText(_path, Encoding.UTF8))
            Catch ex As SettingsFormatException
                Dim brokenCopy As String = UniqueBrokenCopyPath()
                File.Move(_path, brokenCopy)
                Return New SettingsLoadResult(SettingsLoadStatus.Broken, New AppSettings(), brokenCopy, File.Exists(BackupPath), ex)
            End Try
            ' .bak は守りの写しなので、作れなくても読んだ設定は捨てない（code-reviewer の指摘）
            Dim backupError As Exception = Nothing
            Try
                File.Copy(_path, BackupPath, True)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                backupError = ex
            End Try
            Return New SettingsLoadResult(SettingsLoadStatus.Loaded, settings, Nothing, False, Nothing, backupError)
        End Function

        ''' <summary>退避の名前（<c>settings.json.broken-yyyyMMdd-HHmmss</c>）。同じ名前があれば末尾に -1、-2 … を付ける。</summary>
        Private Function UniqueBrokenCopyPath() As String
            Dim basePath As String = _path & ".broken-" & _clock().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            Dim candidate As String = basePath
            Dim suffix As Integer = 1
            While File.Exists(candidate) OrElse Directory.Exists(candidate)
                candidate = basePath & "-" & suffix.ToString(CultureInfo.InvariantCulture)
                suffix += 1
            End While
            Return candidate
        End Function

        ''' <summary>正常に読めた最後のもの（<c>.bak</c>）を読む。読めたら、それを <c>settings.json</c> に戻す。</summary>
        ''' <exception cref="SettingsFormatException"><c>.bak</c> も壊れている。</exception>
        ''' <exception cref="FileNotFoundException"><c>.bak</c> がない。</exception>
        Public Function LoadBackup() As AppSettings
            Dim settings As AppSettings = SettingsSerializer.Deserialize(File.ReadAllText(BackupPath, Encoding.UTF8))
            Save(settings)
            Return settings
        End Function

        ''' <summary>書く（UTF-8、BOM なし）。一時ファイルに書いてから置き換える。フォルダがなければ作る。</summary>
        ''' <exception cref="IOException">書けない（使用中、ディスクがいっぱいなど）。元のファイルは残る。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない。</exception>
        Public Sub Save(settings As AppSettings)
            Dim json As String = SettingsSerializer.Serialize(settings)
            Directory.CreateDirectory(IO.Path.GetDirectoryName(_path))
            Using stream As New FileStream(TemporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)
                Using writer As New StreamWriter(stream, New UTF8Encoding(False))
                    writer.Write(json)
                End Using
            End Using
            If File.Exists(_path) Then
                File.Replace(TemporaryPath, _path, Nothing)
            Else
                File.Move(TemporaryPath, _path)
            End If
        End Sub

    End Class

End Namespace
