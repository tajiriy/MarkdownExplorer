Imports System.Collections.Concurrent
Imports System.Threading

Namespace FileSystem

    ''' <summary><see cref="ReadGate"/> を通した読み込みの結果の種類。</summary>
    Public Enum GateOutcome
        ''' <summary>時間内に読み終えた（<see cref="GateResult(Of T).Value"/> に結果）。</summary>
        Completed
        ''' <summary>時間内に終わらなかった（前の読み込みを待つ間の時間切れを含む）。</summary>
        TimedOut
        ''' <summary>同じ場所で、前の読み込みが止まったまま返っていないので、読みに行かなかった。</summary>
        Busy
    End Enum

    ''' <summary><see cref="ReadGate.RunAsync"/> の結果。</summary>
    Public NotInheritable Class GateResult(Of T)

        Friend Sub New(outcome As GateOutcome, value As T)
            Me.Outcome = outcome
            Me.Value = value
        End Sub

        Public ReadOnly Property Outcome As GateOutcome

        ''' <summary><see cref="GateOutcome.Completed"/> のときの読み込みの結果。</summary>
        Public ReadOnly Property Value As T

    End Class

    ''' <summary>
    ''' 場所（UNC の共有・ドライブ）ごとの読み込みの関所（04 §14、M2-07）。プレビューの読み込み（Markdown が参照する画像など）に使う。
    '''
    ''' - 同じ場所への読み込みは 1 本ずつにする。
    ''' - 読み込みは UI スレッドの外で行う。順番を待つ時間と読む時間を合わせて、1 回の要求は時間（コンストラクターの timeout）までで打ち切る。
    '''   時間内に返らなかった読み込みは止まったとみなし、返るまでは同じ場所へ読みに行かない
    '''   （<see cref="GateOutcome.Busy"/>。止まった SMB の読み込みは取り消せないので、塞がれるスレッドを積み上げない）。返ったら、また読みに行く。
    ''' </summary>
    Public NotInheritable Class ReadGate

        Private ReadOnly _timeout As TimeSpan
        Private ReadOnly _places As New ConcurrentDictionary(Of String, Place)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>場所ごとの状態。</summary>
        Private NotInheritable Class Place
            ''' <summary>読み込みの順番（1 本ずつ）。止まった読み込みは、返るまで持ったままにする。</summary>
            Public ReadOnly Turn As New SemaphoreSlim(1, 1)
            ''' <summary>止まった読み込み（返るまでは読みに行かない）。なければ Nothing。</summary>
            Public Stalled As Task
        End Class

        ''' <param name="timeout">1 回の要求に使える時間（順番を待つ時間と、読む時間を合わせたもの）。</param>
        Public Sub New(timeout As TimeSpan)
            If timeout <= TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(timeout))
            _timeout = timeout
        End Sub

        ''' <summary>
        ''' 場所のキー。UNC は <c>\\server\share</c>、ドライブは <c>X:\</c>（ネットワークドライブも、ドライブごとに 1 本）。どちらでもなければ Nothing。
        ''' </summary>
        Public Shared Function PlaceOf(path As String) As String
            If String.IsNullOrEmpty(path) Then Return Nothing
            If path.StartsWith("\\", StringComparison.Ordinal) Then
                Dim parts As String() = path.Substring(2).Split("\"c)
                If parts.Length < 2 OrElse parts(0).Length = 0 OrElse parts(1).Length = 0 Then Return Nothing
                Return "\\" & parts(0) & "\" & parts(1)
            End If
            If path.Length >= 2 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c Then Return Char.ToUpperInvariant(path(0)) & ":\"
            Return Nothing
        End Function

        ''' <summary>
        ''' path の場所の順番を待ってから、work を UI スレッドの外で動かし、時間を区切って待つ。work の例外（ファイルがないなど）は、時間内に
        ''' 終わったときはそのまま投げる。時間切れの後の例外は記録せずに捨てる（呼び出し側はもう待っていない）。場所が分からないパスは、順番を待たずに動かす。
        ''' </summary>
        ''' <exception cref="OperationCanceledException">cancellation で取り消した（順番を待つ間、読み込みを待つ間）。</exception>
        Public Async Function RunAsync(Of T)(path As String, work As Func(Of T), Optional cancellation As CancellationToken = Nothing) As Task(Of GateResult(Of T))
            If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
            Dim key As String = PlaceOf(path)
            Dim place As Place = If(key Is Nothing, New Place(), _places.GetOrAdd(key, Function(k) New Place()))
            Dim stalled As Task = Volatile.Read(Of Task)(place.Stalled)
            If stalled IsNot Nothing AndAlso Not stalled.IsCompleted Then Return New GateResult(Of T)(GateOutcome.Busy, Nothing)
            Dim watch As Stopwatch = Stopwatch.StartNew()
            If Not Await place.Turn.WaitAsync(_timeout, cancellation).ConfigureAwait(False) Then
                ' 前の読み込みが長い・止まった
                stalled = Volatile.Read(Of Task)(place.Stalled)
                Return New GateResult(Of T)(If(stalled IsNot Nothing AndAlso Not stalled.IsCompleted, GateOutcome.Busy, GateOutcome.TimedOut), Nothing)
            End If
            ' 順番を待った分を引いた残りの時間で読む（残りがなければ読みに行かない）
            Dim remaining As TimeSpan = _timeout - watch.Elapsed
            If remaining <= TimeSpan.Zero Then
                place.Turn.Release()
                Return New GateResult(Of T)(GateOutcome.TimedOut, Nothing)
            End If
            Dim read As Task(Of T)
            Try
                read = Task.Run(work)
            Catch
                place.Turn.Release()
                Throw
            End Try
            Dim finished As Task
            Using delay As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
                finished = Await Task.WhenAny(read, Task.Delay(remaining, delay.Token)).ConfigureAwait(False)
                delay.Cancel()
            End Using
            If finished Is read Then
                place.Turn.Release()
                Return New GateResult(Of T)(GateOutcome.Completed, Await read.ConfigureAwait(False))
            End If
            ' 時間切れ（または取り消し）。返るまでは止まったとみなし、順番も持ったままにする。返ったら、順番を返して止まった印を外す
            Volatile.Write(Of Task)(place.Stalled, read)
            ' 続きは待たない（呼び出し側には時間切れを返す）
            Dim reopen As Task = read.ContinueWith(
                Sub(done)
                    ' 後から失敗しても、待っている人はいない（例外は見たことにして捨てる）
                    Dim ignored As AggregateException = done.Exception
                    Interlocked.CompareExchange(Of Task)(place.Stalled, Nothing, read)
                    place.Turn.Release()
                End Sub, TaskScheduler.Default)
            cancellation.ThrowIfCancellationRequested()
            Return New GateResult(Of T)(GateOutcome.TimedOut, Nothing)
        End Function

    End Class

End Namespace
