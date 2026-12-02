Imports System.Collections.Concurrent
Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Index

    ''' <summary>ルートの接続状態（02 §2.7、M1-49）。</summary>
    Public Enum RootConnectionState
        ''' <summary>ルートのフォルダの属性を取れた（アクセスを拒否されたときも、フォルダはあるので含める）。</summary>
        Connected
        ''' <summary>応答がない（時間切れ）・ネットワークの失敗・ドライブがない。索引は保持し、再スキャンと変更監視は止める。</summary>
        Disconnected
        ''' <summary>ドライブ（UNC なら共有）はあるが、ルートのフォルダがない。未接続と同じに扱い、設定画面で知らせる。</summary>
        Missing
    End Enum

    ''' <summary>ルートの接続確認の結果。</summary>
    Public NotInheritable Class RootConnectionResult

        Friend Sub New(state As RootConnectionState, failure As Exception, timedOut As Boolean)
            Me.State = state
            Me.Failure = failure
            Me.TimedOut = timedOut
        End Sub

        Public ReadOnly Property State As RootConnectionState

        ''' <summary>属性を取れなかった原因（記録用。時間切れなら Nothing）。</summary>
        Public ReadOnly Property Failure As Exception

        ''' <summary>時間内に応答がなかった（前の確認がまだ返っていない場合も含む）。</summary>
        Public ReadOnly Property TimedOut As Boolean

    End Class

    ''' <summary>
    ''' ルートの接続確認（02 §2.7、M1-49）。ルートのフォルダ自体の属性を、専用のスレッドで取りに行き、時間内（既定 5 秒）に応答がなければ未接続とする。
    ''' 止まった呼び出しは待たずに裏に残す（OS が返すまで）。同じパスの確認がまだ返っていなければ、新しく取りに行かずに未接続とする
    ''' （5 分ごとの確認などで、止まったスレッドを積み重ねないため）。
    ''' ルートのフォルダがないときは、ドライブ（UNC なら共有）の直下も確かめ、直下があれば「フォルダがない」、なければ未接続とする。
    ''' </summary>
    Public NotInheritable Class RootConnectionChecker

        ''' <summary>応答を待つ時間の既定（02 §2.7）。</summary>
        Public Shared ReadOnly DefaultTimeout As TimeSpan = TimeSpan.FromSeconds(5)

        Private ReadOnly _reader As IFileAttributesReader
        Private ReadOnly _timeout As TimeSpan
        Private ReadOnly _inFlight As New ConcurrentDictionary(Of String, Boolean)(StringComparer.OrdinalIgnoreCase)

        Public Sub New(reader As IFileAttributesReader, Optional timeout As TimeSpan? = Nothing)
            If reader Is Nothing Then Throw New ArgumentNullException(NameOf(reader))
            _reader = reader
            _timeout = If(timeout, DefaultTimeout)
        End Sub

        ''' <summary>
        ''' rootPath（そろえた形のルートのパス）の接続状態を確かめる。呼んだスレッドで最大で時間切れまで待つ（ドライブの直下も確かめるときは、残りの時間で）。
        ''' UI スレッドから呼ばない。
        ''' </summary>
        Public Function Check(rootPath As String, cancellationToken As CancellationToken) As RootConnectionResult
            ' 形をそろえる（\\?\・末尾の区切り・/ の違いで、同じ場所を二重に確かめたり、確認中の印が別になったりしないように）
            Dim path As String = FolderPath.Normalize(rootPath)
            If path Is Nothing Then Throw New ArgumentException("ルートのパスは絶対パスにします: " & rootPath, NameOf(rootPath))
            Dim deadline As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Dim folder As ProbeResult = Probe(path, _timeout, cancellationToken)
            Select Case folder.Kind
                Case ProbeKind.Found
                    If (folder.Attributes And FileAttributes.Directory) = 0 Then
                        Return New RootConnectionResult(RootConnectionState.Missing, Nothing, False)
                    End If
                    Return New RootConnectionResult(RootConnectionState.Connected, Nothing, False)
                Case ProbeKind.Denied
                    Return New RootConnectionResult(RootConnectionState.Connected, folder.Failure, False)
                Case ProbeKind.TimedOut
                    Return New RootConnectionResult(RootConnectionState.Disconnected, Nothing, True)
                Case ProbeKind.NotFound
                    ' ドライブ（共有）の直下はあるか
                    Dim volumeRoot As String = VolumeRootOf(path)
                    If volumeRoot Is Nothing OrElse String.Equals(volumeRoot, path, StringComparison.OrdinalIgnoreCase) Then
                        Return New RootConnectionResult(RootConnectionState.Disconnected, folder.Failure, False)
                    End If
                    Dim remaining As TimeSpan = _timeout - deadline.Elapsed
                    If remaining <= TimeSpan.Zero Then Return New RootConnectionResult(RootConnectionState.Disconnected, folder.Failure, True)
                    Dim volume As ProbeResult = Probe(volumeRoot, remaining, cancellationToken)
                    Select Case volume.Kind
                        Case ProbeKind.Found, ProbeKind.Denied
                            Return New RootConnectionResult(RootConnectionState.Missing, folder.Failure, False)
                        Case ProbeKind.TimedOut
                            Return New RootConnectionResult(RootConnectionState.Disconnected, folder.Failure, True)
                        Case Else
                            Return New RootConnectionResult(RootConnectionState.Disconnected, volume.Failure, False)
                    End Select
                Case Else
                    Return New RootConnectionResult(RootConnectionState.Disconnected, folder.Failure, False)
            End Select
        End Function

        ''' <summary>ドライブの直下（<c>C:\</c>）か UNC の共有（<c>\\server\share</c>）。分からなければ Nothing。</summary>
        Friend Shared Function VolumeRootOf(path As String) As String
            Dim normalized As String = FolderPath.Normalize(path)
            If normalized Is Nothing Then Return Nothing
            Dim current As String = normalized
            Dim parent As String = FolderPath.GetParent(current)
            While parent IsNot Nothing
                current = parent
                parent = FolderPath.GetParent(current)
            End While
            Return current
        End Function

        ''' <summary>
        ''' 専用のスレッドで属性を取り、時間内に返ったかを返す。同じパスの前の呼び出しがまだ返っていなければ、取りに行かずに時間切れとする。
        ''' </summary>
        Private Function Probe(path As String, timeout As TimeSpan, cancellationToken As CancellationToken) As ProbeResult
            If Not _inFlight.TryAdd(path, True) Then Return New ProbeResult(ProbeKind.TimedOut, Nothing, Nothing)
            Dim result As ProbeResult = Nothing
            Dim done As New ManualResetEventSlim(False)
            Dim worker As New Thread(
                Sub()
                    Try
                        result = New ProbeResult(ProbeKind.Found, _reader.GetAttributes(path), Nothing)
                    Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
                        result = New ProbeResult(ProbeKind.NotFound, Nothing, ex)
                    Catch ex As UnauthorizedAccessException
                        result = New ProbeResult(ProbeKind.Denied, Nothing, ex)
                    Catch ex As Exception
                        ' 切断など（想定外も含めて、未接続として扱う。呼び出し側が結果の Failure を記録する）
                        result = New ProbeResult(ProbeKind.Failed, Nothing, ex)
                    Finally
                        Dim removed As Boolean
                        _inFlight.TryRemove(path, removed)
                        done.Set()
                    End Try
                End Sub) With {.IsBackground = True, .Name = "MarkdownExplorer.RootProbe"}
            Try
                worker.Start()
            Catch
                ' 始められなければ、確認中の印を残さない（残すと、そのパスがずっと未接続になる）
                Dim removed As Boolean
                _inFlight.TryRemove(path, removed)
                Throw
            End Try
            If Not done.Wait(timeout, cancellationToken) Then
                ' 止まった呼び出しは裏に残す（done は、そのスレッドが最後に使うので破棄しない）
                Return New ProbeResult(ProbeKind.TimedOut, Nothing, Nothing)
            End If
            done.Dispose()
            Return result
        End Function

        Private Enum ProbeKind
            Found
            NotFound
            Denied
            Failed
            TimedOut
        End Enum

        Private NotInheritable Class ProbeResult

            Public Sub New(kind As ProbeKind, attributes As FileAttributes, failure As Exception)
                Me.Kind = kind
                Me.Attributes = attributes
                Me.Failure = failure
            End Sub

            Public ReadOnly Property Kind As ProbeKind
            Public ReadOnly Property Attributes As FileAttributes
            Public ReadOnly Property Failure As Exception

        End Class

    End Class

End Namespace
