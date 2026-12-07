Imports System.IO
Imports System.Threading

''' <summary>置き換えの結果（04 §10.1）。</summary>
Public Enum InstallResult
    ''' <summary>すべて置き換えた。</summary>
    Succeeded
    ''' <summary>置き換えられなかったが、元に戻した（元の版のまま）。</summary>
    Restored
    ''' <summary>戻すのにも失敗した（記録を残す。02 §11.4）。</summary>
    RestoreFailed
End Enum

''' <summary>
''' exe のあるフォルダのファイルを、展開した新しい版で置き換える（04 §10.1 の 2 段階の置き換え）。(1) 新しいファイルを置き換える先に
''' <c>&lt;名前&gt;.new-update</c> で写す（失敗したら写したものを消して終わる。元の版はそのまま）。(2) ファイルごとに <c>File.Replace</c> で入れ替え、元を
''' <c>&lt;名前&gt;.old-update</c> に退避する（本体の exe は最後）。失敗したら（想定外の例外も）、替えたものと失敗したものを戻す。進みは記録（journal）に書き、
''' 終えたら消す。新しい版にないファイルは残す。例外は外へ出さず、結果で返す（記録を書けないときも続ける）。
''' </summary>
Public NotInheritable Class UpdateInstaller

    ''' <summary>新しいファイルを写した一時の名前の後ろ。</summary>
    Public Const NewSuffix As String = ".new-update"

    ''' <summary>元のファイルを退避した名前の後ろ。</summary>
    Public Const OldSuffix As String = ".old-update"

    Private ReadOnly _source As String
    Private ReadOnly _target As String
    Private ReadOnly _journal As String
    Private ReadOnly _log As Action(Of String)
    Private ReadOnly _retryCount As Integer
    Private ReadOnly _retryDelay As TimeSpan

    ''' <summary>source（展開した新しい版）・target（exe のあるフォルダ）・journal（記録のファイル）。使用中のときは retryDelay おきに retryCount 回までやり直す。</summary>
    Public Sub New(source As String, target As String, journal As String, log As Action(Of String),
                   Optional retryCount As Integer = 10, Optional retryDelay As TimeSpan = Nothing)
        _source = source
        _target = target
        _journal = journal
        _log = If(log, Sub(message As String)
                       End Sub)
        _retryCount = Math.Max(1, retryCount)
        _retryDelay = If(retryDelay = TimeSpan.Zero, TimeSpan.FromMilliseconds(500), retryDelay)
    End Sub

    ''' <summary>置き換える計画（source の全ファイルの相対パス。本体の exe を最後にする）。</summary>
    Public Shared Function Plan(source As String) As List(Of String)
        Dim prefix As String = source.TrimEnd("\"c) & "\"
        Return Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).
            Select(Function(file) file.Substring(prefix.Length)).
            OrderBy(Function(relative) String.Equals(relative, UpdaterArguments.MainExeName, StringComparison.OrdinalIgnoreCase)).
            ThenBy(Function(relative) relative, StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    ''' <summary>置き換える。</summary>
    Public Function Install() As InstallResult
        Dim files As List(Of String)
        Try
            files = Plan(_source)
        Catch ex As Exception
            _log("展開したフォルダを読めなかった（元の版のまま）: " & ex.ToString())
            Return InstallResult.Restored
        End Try
        WriteJournal("plan " & files.Count.ToString(Globalization.CultureInfo.InvariantCulture), append:=False)
        ' (1) 新しいファイルを、置き換える先に一時の名前で写す
        Try
            For Each relative As String In files
                Dim staged As String = Path.Combine(_target, relative) & NewSuffix
                Directory.CreateDirectory(Path.GetDirectoryName(staged))
                File.Copy(Path.Combine(_source, relative), staged, True)
            Next
        Catch ex As Exception
            _log("新しいファイルを写せなかった（元の版のまま）: " & ex.ToString())
            DeleteStaged(files)
            DeleteJournal()
            Return InstallResult.Restored
        End Try
        WriteJournal("copied", append:=True)
        ' (2) ファイルごとに入れ替える（本体の exe は最後）
        Dim done As New List(Of Tuple(Of String, Boolean))()
        Dim current As Tuple(Of String, Boolean) = Nothing
        Try
            For Each relative As String In files
                Dim path As String = IO.Path.Combine(_target, relative)
                If File.Exists(path) Then
                    ' 前から残っていた退避は、やり直しの外で 1 回だけ消す（やり直しの中で消すと、途中まで進んだ置き換えの退避〔元のファイル〕を消してしまう）。
                    ' 消せなければ、このファイルは何も替えていないので、戻しの対象に入れずに止める（古い退避を元のファイルと取り違えないため）
                    Dim backup As String = path & OldSuffix
                    If File.Exists(backup) Then Retry(Sub() File.Delete(backup))
                    current = Tuple.Create(relative, True)
                    Retry(Sub() ReplaceOne(path))
                Else
                    current = Tuple.Create(relative, False)
                    Retry(Sub() File.Move(path & NewSuffix, path))
                End If
                done.Add(current)
                current = Nothing
                WriteJournal("replaced " & relative, append:=True)
            Next
        Catch ex As Exception
            _log("置き換えられなかったので、元に戻す: " & ex.ToString())
            If current IsNot Nothing Then done.Add(current)
            Return Restore(done, files)
        End Try
        ' 終わった。記録を先に消し（成功の印）、今回の退避と、前から残っていた一時のファイル・記録を片付ける（片付けの失敗は成功を変えない）
        DeleteJournal()
        Try
            For Each relative As String In files
                TryDelete(IO.Path.Combine(_target, relative) & OldSuffix)
            Next
            DeleteLeftovers(_target)
            Dim journalFolder As String = IO.Path.GetDirectoryName(_journal)
            If Directory.Exists(journalFolder) Then
                For Each stale As String In Directory.EnumerateFiles(journalFolder, "journal-*.txt")
                    TryDelete(stale)
                Next
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _log("置き換えた後の片付けが途中で止まった（次の起動で片付ける）: " & ex.Message)
        End Try
        _log("置き換えた: " & files.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 個")
        Return InstallResult.Succeeded
    End Function

    ''' <summary>
    ''' 1 つのファイルを入れ替える。前の試みの <c>File.Replace</c> が途中まで進んで失敗していたら（元が退避に移り、置き換える先がない）、退避から戻してからやり直す。
    ''' </summary>
    Friend Shared Sub ReplaceOne(path As String)
        Dim backup As String = path & OldSuffix
        If Not File.Exists(path) AndAlso File.Exists(backup) Then File.Move(backup, path)
        File.Replace(path & NewSuffix, path, backup)
    End Sub

    ''' <summary>
    ''' 替えたファイル（と失敗したファイル）を退避から戻し、写した一時のファイルを消す。done の Item2 は、元のファイルがあったか。
    ''' 戻せないものがあれば、記録を残して RestoreFailed。
    ''' </summary>
    Private Function Restore(done As List(Of Tuple(Of String, Boolean)), files As List(Of String)) As InstallResult
        Dim failed As Boolean = False
        For index As Integer = done.Count - 1 To 0 Step -1
            Dim path As String = IO.Path.Combine(_target, done(index).Item1)
            Dim backup As String = path & OldSuffix
            Try
                If done(index).Item2 Then
                    ' 元のファイルが退避にあれば戻す（置き換えが途中まで進んで、置き換える先がないときも）。退避がなければ、元のまま（置き換わっていない）
                    If File.Exists(backup) Then
                        Retry(Sub()
                                  If File.Exists(path) Then File.Replace(backup, path, Nothing) Else File.Move(backup, path)
                              End Sub)
                    End If
                Else
                    Retry(Sub()
                              If File.Exists(path) Then File.Delete(path)
                          End Sub)
                End If
            Catch ex As Exception
                failed = True
                _log("戻せなかった: " & path & "（" & ex.Message & "）")
            End Try
        Next
        DeleteStaged(files)
        If failed Then
            WriteJournal("restore-failed", append:=True)
            Return InstallResult.RestoreFailed
        End If
        DeleteJournal()
        Return InstallResult.Restored
    End Function

    ''' <summary>計画のファイルの一時のもの（<c>*.new-update</c>）を消す（写す途中で止まった書きかけも）。</summary>
    Private Sub DeleteStaged(files As List(Of String))
        For Each relative As String In files
            TryDelete(Path.Combine(_target, relative) & NewSuffix)
        Next
    End Sub

    ''' <summary>前から残っていた一時のファイル（<c>*.new-update</c>・<c>*.old-update</c>）を消す（消せないものは記録して残す）。</summary>
    Private Sub DeleteLeftovers(folder As String)
        For Each pattern As String In {"*" & NewSuffix, "*" & OldSuffix}
            For Each file As String In Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories)
                TryDelete(file)
            Next
        Next
    End Sub

    ''' <summary>action を、使用中などで失敗したら間を置いてやり直す（最後の失敗は投げる）。</summary>
    Private Sub Retry(action As Action)
        For attempt As Integer = 1 To _retryCount
            Try
                action()
                Return
            Catch ex As Exception When (TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException) AndAlso attempt < _retryCount
                Thread.Sleep(_retryDelay)
            End Try
        Next
    End Sub

    Private Sub TryDelete(path As String)
        Try
            If File.Exists(path) Then File.Delete(path)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _log("消せなかった（次の起動で片付ける）: " & path & "（" & ex.Message & "）")
        End Try
    End Sub

    ''' <summary>記録に書く（書けなくても続ける。記録は途中で止まったときの知らせのためのもの）。</summary>
    Private Sub WriteJournal(line As String, append As Boolean)
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(_journal))
            Dim text As String = line & Environment.NewLine
            If append Then File.AppendAllText(_journal, text) Else File.WriteAllText(_journal, text)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _log("置き換えの記録を書けなかった: " & ex.Message)
        End Try
    End Sub

    Private Sub DeleteJournal()
        TryDelete(_journal)
    End Sub

End Class
