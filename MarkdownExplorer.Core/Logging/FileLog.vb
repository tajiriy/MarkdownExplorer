Imports System.Collections.Concurrent
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Threading

Namespace Logging

    ''' <summary>ログの重要度（04 §12。既定は Info 以上を出す）。</summary>
    Public Enum LogLevel
        Debug = 0
        Info = 1
        Warning = 2
        [Error] = 3
    End Enum

    ''' <summary>ログの出力先。</summary>
    Public Interface ILog

        ''' <summary>出力する最も低い重要度。これより低いものは捨てる。</summary>
        Property MinimumLevel As LogLevel

        ''' <summary>1 件書く。呼び出し側を待たせない（実際の書き込みは別のスレッドで行う）。</summary>
        Sub Write(level As LogLevel, message As String, Optional exception As Exception = Nothing)

    End Interface

    ''' <summary>
    ''' 日ごとのファイル（<c>logs\yyyy-MM-dd.log</c>）に書くログ（04 §12）。
    ''' 書き込みは専用のスレッドで行い、呼び出し側（UI スレッドを含む）でファイル I/O をしない。
    ''' 7 日間（今日と、その前の 6 日）より古いファイルは <see cref="DeleteOldFiles"/> で消す。
    ''' 1 日のファイルには上限（<see cref="DefaultMaxDailyBytes"/>）があり、超えたら捨てる（エラーだけは少し余裕を持って残す）。同じ記録が続くときは 1 件にまとめる（B-IX-14）。
    ''' </summary>
    Public NotInheritable Class FileLog
        Implements ILog, IDisposable

        ''' <summary>残す日数（今日を含む）。</summary>
        Public Const RetentionDays As Integer = 7

        Private Const FileDateFormat As String = "yyyy-MM-dd"
        Private Const FileExtension As String = ".log"

        ''' <summary>更新用の exe のログ（<c>logs\update-yyyy-MM-dd.log</c>。04 §10.1）の頭。古いものは、アプリのログと同じく消す。</summary>
        Public Const UpdateLogPrefix As String = "update-"

        Private ReadOnly _folder As String
        Private ReadOnly _clock As Func(Of DateTime)
        Private ReadOnly _queue As New BlockingCollection(Of LogItem)()
        Private ReadOnly _maxDailyBytes As Long
        ' 書くスレッドだけが使う: 今のファイルに書いたバイト数、直前に書いた記録の見分け（同じ記録のまとめ用）と、まとめて書かなかった回数、上限で捨てた件数
        Private _dayBytes As Long
        Private _capped As Boolean
        Private _droppedForSize As Integer
        Private _lastKey As String
        Private _repeats As Integer

        ''' <summary>1 日のファイルの大きさの上限の既定（バイト）。超えたら、以降の記録は捨てる（エラーは、上限の後も少し残す）。</summary>
        Public Const DefaultMaxDailyBytes As Long = 10L * 1024 * 1024

        ''' <summary>上限を超えた後も残すエラーの分（バイト）。</summary>
        Private Const ErrorReserveBytes As Long = 2L * 1024 * 1024

        ''' <summary>書くスレッドに渡す 1 件。日付はファイルを選ぶために付け、見分けは同じ記録のまとめに使う。</summary>
        Private NotInheritable Class LogItem
            Public Sub New(fileDate As String, line As String, key As String, level As LogLevel)
                Me.FileDate = fileDate
                Me.Line = line
                Me.Key = key
                Me.Level = level
            End Sub
            Public ReadOnly FileDate As String
            Public ReadOnly Line As String
            Public ReadOnly Key As String
            Public ReadOnly Level As LogLevel
        End Class
        Private ReadOnly _writer As Thread
        Private _pending As Integer
        ''' <summary>Dispose が呼ばれたら 1（Interlocked で 1 回だけ入る）。</summary>
        Private _disposed As Integer
        ''' <summary>書けずに捨てた件数（書くスレッドだけが使う）。次に書けたときに 1 行で知らせる。</summary>
        Private _dropped As Integer

        ''' <summary>folder（ログのフォルダ）に書く。clock はテストで時刻を差し替えるため（省略時は現在時刻）。</summary>
        Public Sub New(folder As String, Optional minimumLevel As LogLevel = LogLevel.Info, Optional clock As Func(Of DateTime) = Nothing,
                       Optional maxDailyBytes As Long = DefaultMaxDailyBytes)
            If String.IsNullOrWhiteSpace(folder) Then Throw New ArgumentException("ログのフォルダが空です。", NameOf(folder))
            _folder = folder
            _maxDailyBytes = maxDailyBytes
            Me.MinimumLevel = minimumLevel
            _clock = If(clock, Function() DateTime.Now)
            _writer = New Thread(AddressOf WriteLoop) With {.IsBackground = True, .Name = "FileLog", .Priority = ThreadPriority.BelowNormal}
            _writer.Start()
        End Sub

        Public Property MinimumLevel As LogLevel Implements ILog.MinimumLevel

        ''' <summary>ログのフォルダ。</summary>
        Public ReadOnly Property Folder As String
            Get
                Return _folder
            End Get
        End Property

        Public Sub Write(level As LogLevel, message As String, Optional exception As Exception = Nothing) Implements ILog.Write
            If level < MinimumLevel OrElse Volatile.Read(_disposed) <> 0 Then Return
            Dim now As DateTime = _clock()
            Dim line As New StringBuilder()
            line.Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            line.Append(" [").Append(LevelLabel(level)).Append("] [").Append(Thread.CurrentThread.ManagedThreadId.ToString(CultureInfo.InvariantCulture)).Append("] ")
            line.Append(message)
            If exception IsNot Nothing Then line.AppendLine().Append(exception.ToString())
            ' 日付はファイルを選ぶために先頭に付けて渡す（書くスレッドが時刻を取り直すと、日付の境目で別のファイルに入るため）
            Interlocked.Increment(_pending)
            Try
                ' 同じ記録の見分け（重要度・文面・例外）。時刻は含めない
                Dim key As String = LevelLabel(level) & "|" & message & If(exception Is Nothing, "", "|" & exception.ToString())
                _queue.Add(New LogItem(now.ToString(FileDateFormat, CultureInfo.InvariantCulture), line.ToString(), key, level))
            Catch ex As InvalidOperationException
                ' 終了処理（CompleteAdding）の後に届いたものは捨てる
                Interlocked.Decrement(_pending)
            End Try
        End Sub

        ''' <summary>
        ''' 今日（時計の日付）と、その前の <see cref="RetentionDays"/> - 1 日より古いログのファイルを消す。消した数を返す。
        ''' 名前が <c>yyyy-MM-dd.log</c> か <c>update-yyyy-MM-dd.log</c>（更新用の exe のログ）の形のものだけを対象にする（ほかのファイルには触れない）。
        ''' 消せなかったものは残す。
        ''' </summary>
        Public Function DeleteOldFiles() As Integer
            If Not Directory.Exists(_folder) Then Return 0
            Dim oldest As DateTime = _clock().Date.AddDays(-(RetentionDays - 1))
            Dim deleted As Integer = 0
            For Each file As String In Directory.EnumerateFiles(_folder, "*" & FileExtension)
                ' 検索の「*.log」は「.logx」などにも当たるので、拡張子がちょうど .log のものだけを対象にする
                If Not String.Equals(Path.GetExtension(file), FileExtension, StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim fileDate As DateTime
                Dim stem As String = Path.GetFileNameWithoutExtension(file)
                If stem.StartsWith(UpdateLogPrefix, StringComparison.OrdinalIgnoreCase) Then stem = stem.Substring(UpdateLogPrefix.Length)
                If Not DateTime.TryParseExact(stem, FileDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, fileDate) Then Continue For
                If fileDate >= oldest Then Continue For
                Try
                    IO.File.Delete(file)
                    deleted += 1
                Catch ex As IOException
                    Write(LogLevel.Warning, "古いログを消せなかった: " & file, ex)
                Catch ex As UnauthorizedAccessException
                    Write(LogLevel.Warning, "古いログを消せなかった: " & file, ex)
                End Try
            Next
            Return deleted
        End Function

        ''' <summary>それまでに書いたものがファイルに出るまで待つ（テストと終了処理のため。timeout を過ぎたら False）。</summary>
        Public Function Flush(Optional timeout As TimeSpan = Nothing) As Boolean
            Dim limit As TimeSpan = If(timeout = TimeSpan.Zero, TimeSpan.FromSeconds(5), timeout)
            Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            While Volatile.Read(_pending) > 0
                ' 書くスレッドが終わっていれば、待っても書かれない
                If watch.Elapsed > limit OrElse Not _writer.IsAlive Then Return False
                Thread.Sleep(5)
            End While
            Return True
        End Function

        Private Shared Function LevelLabel(level As LogLevel) As String
            Select Case level
                Case LogLevel.Debug : Return "DEBUG"
                Case LogLevel.Info : Return "INFO "
                Case LogLevel.Warning : Return "WARN "
                Case Else : Return "ERROR"
            End Select
        End Function

        ''' <summary>
        ''' 書くスレッド。日付が変わったらファイルを開き直す。ほかのプロセスからも読めるように共有して開く。
        ''' 直前と同じ記録が続くときは、1 件目だけを書き、続いた回数を次の違う記録の前（か終了のとき）に 1 行で書く。
        ''' 1 日のファイルが上限に達したら、その旨を 1 行書いて、以降は捨てる（エラーは少し余裕を持って残す）（B-IX-14）。
        ''' </summary>
        Private Sub WriteLoop()
            Dim currentDate As String = Nothing
            Dim stream As StreamWriter = Nothing
            Try
                Dim item As LogItem = Nothing
                While Not _queue.IsCompleted
                    ' 5 秒、次の記録が来なければ、同じ記録のまとめを書いて出す（続いている間は書かれず、いつまでも見えないのを避ける）
                    If Not _queue.TryTake(item, IdleFlushMilliseconds) Then
                        Try
                            If stream IsNot Nothing AndAlso _repeats > 0 Then
                                WriteRepeatNote(stream)
                                stream.Flush()
                            End If
                        Catch ex As Exception
                            Diagnostics.Debug.WriteLine("FileLog: まとめを書けなかった: " & ex.Message)
                        End Try
                        Continue While
                    End If
                    Try
                        ' 同じ日の同じ記録が続いたら、数えるだけ
                        If item.FileDate = currentDate AndAlso item.Key = _lastKey AndAlso stream IsNot Nothing Then
                            _repeats += 1
                            Continue While
                        End If
                        ' 続いた回数を書く（今のファイルに。日付が変わるときも、前の日のファイルに書き終えてから切り替える）
                        If stream IsNot Nothing Then WriteRepeatNote(stream)
                        _lastKey = Nothing
                        If item.FileDate <> currentDate Then
                            ' 日が変わるときは、上限で捨てた件数も、前の日のファイルに書く
                            If stream IsNot Nothing Then
                                WriteDroppedNote(stream)
                                stream.Dispose()
                            End If
                            stream = Nothing
                            Directory.CreateDirectory(_folder)
                            Dim fileStream As New FileStream(Path.Combine(_folder, item.FileDate & FileExtension), FileMode.Append, FileAccess.Write, FileShare.ReadWrite Or FileShare.Delete)
                            stream = New StreamWriter(fileStream, New UTF8Encoding(False))
                            currentDate = item.FileDate
                            _dayBytes = fileStream.Length
                            _capped = False
                            _droppedForSize = 0
                        End If
                        If _dropped > 0 Then
                            WriteLine(stream, String.Format(CultureInfo.InvariantCulture, "（ログを {0} 件書けなかった）", _dropped), LogLevel.Info)
                            _dropped = 0
                        End If
                        WriteLine(stream, item.Line, item.Level)
                        _lastKey = item.Key
                        If _queue.Count = 0 Then stream.Flush()
                    Catch ex As Exception
                        ' ログが書けなくても、アプリは止めない（どんな例外でも、書くスレッドを終わらせない）。
                        ' ログ自身の失敗はログに書けないので、件数を数えて次に書けたときに知らせ、デバッグ出力にも出す。次の行で開き直す
                        _dropped += 1
                        Diagnostics.Debug.WriteLine("FileLog: 書けなかった: " & ex.ToString())
                        If stream IsNot Nothing Then
                            Try
                                stream.Dispose()
                            Catch disposeError As Exception
                                Diagnostics.Debug.WriteLine("FileLog: 閉じられなかった: " & disposeError.Message)
                            End Try
                        End If
                        stream = Nothing
                        currentDate = Nothing
                        _lastKey = Nothing
                        _repeats = 0
                    Finally
                        Interlocked.Decrement(_pending)
                    End Try
                End While
            Finally
                If stream IsNot Nothing Then
                    Try
                        WriteRepeatNote(stream)
                        WriteDroppedNote(stream)
                    Catch ex As Exception
                        Diagnostics.Debug.WriteLine("FileLog: 最後の行を書けなかった: " & ex.Message)
                    End Try
                    stream.Dispose()
                End If
            End Try
        End Sub

        ''' <summary>次の記録が来ないときに、同じ記録のまとめを出すまでの時間（ミリ秒）。</summary>
        Private Const IdleFlushMilliseconds As Integer = 5000

        ''' <summary>続いた同じ記録の回数を 1 行で書く（なければ何もしない）。</summary>
        Private Sub WriteRepeatNote(stream As StreamWriter)
            If _repeats = 0 Then Return
            Dim count As Integer = _repeats
            _repeats = 0
            WriteLine(stream, String.Format(CultureInfo.InvariantCulture, "（直前の記録と同じものが、さらに {0} 回続いた）", count), LogLevel.Info)
        End Sub

        ''' <summary>上限で捨てた件数を 1 行で書く（エラーの枠の中で書く。なければ何もしない）。</summary>
        Private Sub WriteDroppedNote(stream As StreamWriter)
            If _droppedForSize = 0 Then Return
            Dim count As Integer = _droppedForSize
            _droppedForSize = 0
            WriteLine(stream, String.Format(CultureInfo.InvariantCulture, "（上限のため、{0} 件を捨てた）", count), LogLevel.Error)
        End Sub

        ''' <summary>
        ''' 1 行書き、今のファイルの大きさを数える。上限に達していたら、その旨を 1 行だけ書いて以降を捨てる（エラーは <see cref="ErrorReserveBytes"/> まで残す）。
        ''' </summary>
        Private Sub WriteLine(stream As StreamWriter, line As String, level As LogLevel)
            If _capped Then
                If level < LogLevel.Error OrElse _dayBytes >= _maxDailyBytes + ErrorReserveBytes Then
                    _droppedForSize += 1
                    Return
                End If
            ElseIf _maxDailyBytes > 0 AndAlso _dayBytes >= _maxDailyBytes Then
                _capped = True
                Dim notice As String = String.Format(CultureInfo.InvariantCulture, "（このファイルが上限 {0:N0} バイトに達したので、以降の記録は捨てる。エラーだけは残す）", _maxDailyBytes)
                stream.WriteLine(notice)
                _dayBytes += Encoding.UTF8.GetByteCount(notice) + 2
                If level < LogLevel.Error Then
                    _droppedForSize += 1
                    Return
                End If
            End If
            stream.WriteLine(line)
            _dayBytes += Encoding.UTF8.GetByteCount(line) + 2
        End Sub

        ''' <summary>
        ''' 書き終えるまで待って（最大 5 秒）、書くスレッドを止める。何度呼んでもよい（2 回目以降は何もしない）。
        ''' 時間内に終わらなかったとき（ディスクが詰まっているなど）は、キューを破棄しない
        ''' （書くスレッドが破棄したキューを使って落ちないように。スレッドはバックグラウンドなので、プロセスの終了とともに消える）。
        ''' </summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            _queue.CompleteAdding()
            If _writer.Join(TimeSpan.FromSeconds(5)) Then _queue.Dispose()
        End Sub

    End Class

End Namespace
