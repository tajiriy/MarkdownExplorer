Imports System.Text
Imports System.Text.RegularExpressions
Imports MarkdownExplorer.Core.Logging

Namespace QuickAccess

    ''' <summary>読んだバックアップ（ファイルのパスと中身）。</summary>
    Public NotInheritable Class PinBackup

        Friend Sub New(path As String, export As PinExport)
            Me.Path = path
            Me.Export = export
        End Sub

        Public ReadOnly Property Path As String
        Public ReadOnly Property Export As PinExport

        ''' <summary>ピンの数。</summary>
        Public ReadOnly Property PinCount As Integer
            Get
                Return Export.Groups.Sum(Function(group) group.Pins.Count)
            End Get
        End Property

    End Class

    ''' <summary>
    ''' ピン・グループの自動バックアップ（04 §11、M1-77）。変わるたびに、エクスポートと同じ形の JSON を <c>backups\pins-yyyyMMdd-HHmmss-fff.json</c>
    ''' （UTC の日時）として書き、新しいものから <see cref="Generations"/> 世代だけ残す。<c>app.db</c> が壊れたときに、ここから戻す（M1-77a）。
    '''
    ''' - 中身が最も新しい世代と同じなら書かない（折りたたみを繰り返すだけで、古いよい世代が押し出されないように。07 §1 #59）。
    ''' - 一時ファイル（<c>.tmp</c>）に書いてから名前を変える（途中で落ちても、半端なファイルを残さない）。失敗したら一時ファイルを消し、次に書くときにも
    '''   残っている一時ファイルを消す。
    ''' - 書くのは 1 本ずつ（同じインスタンスの中で）。書き出し（<see cref="Save(Func(Of PinExport))"/> の引数）も同じロックの中で取るので、後から
    '''   取った状態が新しい名前で書かれる。
    ''' - ファイルの I/O なので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class PinBackups

        ''' <summary>残す世代の数。</summary>
        Public Const Generations As Integer = 10

        Private Shared ReadOnly NamePattern As New Regex("^pins-(\d{8}-\d{6}-\d{3})(?:-(\d+))?\.json$", RegexOptions.CultureInvariant Or RegexOptions.IgnoreCase)

        Private ReadOnly _folder As String
        Private ReadOnly _clock As Func(Of DateTime)
        Private ReadOnly _log As ILog
        Private ReadOnly _gate As New Object()

        ''' <param name="folder">置き場所（<see cref="Storage.AppDataPaths.BackupsFolder"/>）。なければ作る。</param>
        ''' <param name="clock">ファイルの名前の日時（UTC。テストで差し替える。既定は <see cref="DateTime.UtcNow"/>。夏時間や時計の戻りで並びが逆に
        ''' ならないよう UTC にする）。</param>
        ''' <param name="log">古い世代や一時ファイルを消せなかったこと、読めないバックアップを飛ばしたことを記録する（既定は記録しない）。</param>
        Public Sub New(folder As String, Optional clock As Func(Of DateTime) = Nothing, Optional log As ILog = Nothing)
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            _folder = folder
            _clock = If(clock, Function() DateTime.UtcNow)
            _log = If(log, CType(NullLog.Instance, ILog))
        End Sub

        Public ReadOnly Property Folder As String
            Get
                Return _folder
            End Get
        End Property

        ''' <summary>export を書く（<see cref="Save(Func(Of PinExport))"/>）。</summary>
        Public Function Save(export As PinExport) As String
            If export Is Nothing Then Throw New ArgumentNullException(NameOf(export))
            Return Save(Function() export)
        End Function

        ''' <summary>
        ''' 書き出しを取り（getExport）、最も新しい世代と中身が違えば書いて、古い世代を消す。書いたファイル（同じなら最も新しい世代）のパスを返す。
        ''' </summary>
        ''' <exception cref="IO.IOException">書けない。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない。</exception>
        Public Function Save(getExport As Func(Of PinExport)) As String
            If getExport Is Nothing Then Throw New ArgumentNullException(NameOf(getExport))
            SyncLock _gate
                IO.Directory.CreateDirectory(_folder)
                DeleteTemporaryFiles()
                Dim export As PinExport = getExport()
                Dim latest As String = List().FirstOrDefault()
                If latest IsNot Nothing AndAlso SameContent(latest, export) Then Return latest
                Dim stamp As String = _clock().ToString("yyyyMMdd-HHmmss-fff", Globalization.CultureInfo.InvariantCulture)
                Dim path As String = IO.Path.Combine(_folder, "pins-" & stamp & ".json")
                Dim suffix As Integer = 1
                While IO.File.Exists(path)
                    path = IO.Path.Combine(_folder, "pins-" & stamp & "-" & suffix.ToString(Globalization.CultureInfo.InvariantCulture) & ".json")
                    suffix += 1
                End While
                Dim temporary As String = path & ".tmp"
                Try
                    IO.File.WriteAllText(temporary, PinExportSerializer.Serialize(export), New UTF8Encoding(False))
                    IO.File.Move(temporary, path)
                Catch
                    DeleteFile(temporary)
                    Throw
                End Try
                For Each old As String In List().Skip(Generations)
                    DeleteFile(old)
                Next
                Return path
            End SyncLock
        End Function

        ''' <summary>
        ''' ファイル path の中身が、export と同じ（書き出した日時と、グループの開閉は比べない。開閉を繰り返すたびに世代を書いて、誤操作の前の世代を
        ''' 10 世代の枠から押し出さないように。M1-98c）。読めなければ違うとみなす。
        ''' </summary>
        Private Function SameContent(path As String, export As PinExport) As Boolean
            Try
                Return Comparable(Load(path)) = Comparable(export)
            Catch ex As Exception When TypeOf ex Is PinExportFormatException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Return False
            End Try
        End Function

        Private Shared Function Comparable(export As PinExport) As String
            Dim groups As List(Of PinExportGroup) = export.Groups.Select(Function(group) New PinExportGroup With {.Name = group.Name, .Pins = group.Pins}).ToList()
            Return PinExportSerializer.Serialize(New PinExport With {.Version = export.Version, .Groups = groups})
        End Function

        ''' <summary>前に書けずに残った一時ファイルを消す。</summary>
        Private Sub DeleteTemporaryFiles()
            For Each temporary As String In IO.Directory.GetFiles(_folder, "pins-*.json.tmp")
                DeleteFile(temporary)
            Next
        End Sub

        ''' <summary>消す。消せなくても、次に書くときにもう一度消す（記録して続ける）。</summary>
        Private Sub DeleteFile(path As String)
            Try
                IO.File.Delete(path)
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "ピンのバックアップのファイルを消せなかった: " & path, ex)
            End Try
        End Sub

        ''' <summary>
        ''' バックアップのファイル（新しい順）。名前の形に合うものだけ。今より 1 日以上先の日時の名前（時計が進んでいた間に書いたもの）は、いちばん古いものとして
        ''' 並べる（いつまでも「最新」として選ばれ、新しい世代を押し出さないように。B-QA-02）。
        ''' </summary>
        Public Function List() As List(Of String)
            If Not IO.Directory.Exists(_folder) Then Return New List(Of String)()
            Dim limit As String = (_clock() + FutureTolerance).ToString("yyyyMMdd-HHmmss-fff", Globalization.CultureInfo.InvariantCulture)
            Return IO.Directory.GetFiles(_folder, "pins-*.json").
                Select(Function(path) New With {.Path = path, .Match = NamePattern.Match(IO.Path.GetFileName(path))}).
                Where(Function(item) item.Match.Success).
                OrderByDescending(Function(item) If(String.CompareOrdinal(item.Match.Groups(1).Value, limit) > 0, "", item.Match.Groups(1).Value), StringComparer.Ordinal).
                ThenByDescending(Function(item) SuffixOf(item.Match)).
                Select(Function(item) item.Path).ToList()
        End Function

        ''' <summary>これだけ先の日時の名前は、時計が進んでいたとみなす。</summary>
        Private Shared ReadOnly FutureTolerance As TimeSpan = TimeSpan.FromDays(1)

        ''' <summary>同じ日時の名前の後ろの番号（なければ 0。あふれる番号は 0。手で置いたファイルでも並べられるように）。</summary>
        Private Shared Function SuffixOf(match As Match) As Integer
            Dim number As Integer
            If match.Groups(2).Success AndAlso Integer.TryParse(match.Groups(2).Value, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, number) Then Return number
            Return 0
        End Function

        ''' <summary>読む。</summary>
        ''' <exception cref="PinExportFormatException">壊れている。</exception>
        ''' <exception cref="IO.IOException">読めない。</exception>
        Public Function Load(path As String) As PinExport
            Return PinExportSerializer.Deserialize(IO.File.ReadAllText(path, Encoding.UTF8))
        End Function

        ''' <summary>
        ''' 読める最も新しいバックアップ（壊れている・読めないものは飛ばして記録する）。requirePins が True なら、ピンが 1 つ以上あるものだけ
        ''' （復元に使う。空の状態のバックアップで、ピンを空にしないため）。なければ Nothing。
        ''' </summary>
        Public Function LoadLatest(Optional requirePins As Boolean = False) As PinBackup
            For Each path As String In List()
                Try
                    Dim backup As New PinBackup(path, Load(path))
                    If Not requirePins OrElse backup.PinCount > 0 Then Return backup
                Catch ex As Exception When TypeOf ex Is PinExportFormatException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    _log.Write(LogLevel.Warning, "ピンのバックアップを読めなかったので、次に新しいものを読む: " & path, ex)
                End Try
            Next
            Return Nothing
        End Function

    End Class

End Namespace
