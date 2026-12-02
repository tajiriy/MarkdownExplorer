Imports System.IO
Imports System.Text

Namespace Settings

    ''' <summary>
    ''' <c>settings.json</c> の読み書き（04 §11）。UI スレッドから呼ばない（ファイル I/O のため。呼び出し側がバックグラウンドで呼ぶ）。
    ''' 一時ファイルを経由した書き込みと、壊れていたときの扱い（<c>.bak</c>）は M1-08 で足す。
    ''' </summary>
    Public NotInheritable Class SettingsStore

        Private ReadOnly _path As String

        ''' <summary>path は <c>settings.json</c> のパス（<see cref="Storage.AppDataPaths.SettingsFile"/>）。</summary>
        Public Sub New(path As String)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("設定のファイルのパスが空です。", NameOf(path))
            _path = path
        End Sub

        ''' <summary>設定のファイルのパス。</summary>
        Public ReadOnly Property Path As String
            Get
                Return _path
            End Get
        End Property

        ''' <summary>読む。ファイルがなければ既定値を返す。</summary>
        ''' <exception cref="SettingsFormatException">ファイルが壊れている。</exception>
        ''' <exception cref="IOException">読めない（使用中など）。</exception>
        ''' <exception cref="UnauthorizedAccessException">読む権限がない。</exception>
        Public Function Load() As AppSettings
            If Not File.Exists(_path) Then Return New AppSettings()
            Return SettingsSerializer.Deserialize(File.ReadAllText(_path, Encoding.UTF8))
        End Function

        ''' <summary>書く（UTF-8、BOM なし）。フォルダがなければ作る。</summary>
        ''' <exception cref="IOException">書けない（使用中、ディスクがいっぱいなど）。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない。</exception>
        Public Sub Save(settings As AppSettings)
            Directory.CreateDirectory(IO.Path.GetDirectoryName(_path))
            File.WriteAllText(_path, SettingsSerializer.Serialize(settings), New UTF8Encoding(False))
        End Sub

    End Class

End Namespace
