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

        ''' <summary>
        ''' 同じ結果の種類で、値を value にしたもの（関所を 2 回通す読み込みで、1 回目が時間切れ・確認中のとき、その種類を 2 回目の結果の型で返す。
        ''' ビューワの zip の中の文書。M4-108a）。
        ''' </summary>
        Public Function WithValue(Of TOther)(value As TOther) As GateResult(Of TOther)
            Return New GateResult(Of TOther)(Outcome, value)
        End Function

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
            ''' <summary>長い読み込み（<see cref="RunLongAsync"/>）の順番（1 本ずつ。ふつうの読み込みとは別）。止まった長い読み込みは、返るまで持ったままにする。</summary>
            Public ReadOnly LongTurn As New SemaphoreSlim(1, 1)
            ''' <summary>止まった長い読み込み（返るまでは、次の長い読み込みを読みに行かせない）。なければ Nothing。</summary>
            Public LongStalled As Task
        End Class

        ''' <summary>left の後で、read がまだ終わっていなければ、place を止まったとみなす（取り消しのとき。待たずに戻る）。</summary>
        Private Shared Sub MarkStalledAfter(place As Place, read As Task, left As TimeSpan)
            Task.Delay(If(left > TimeSpan.Zero, left, TimeSpan.Zero)).ContinueWith(
                Sub(done)
                    If Not read.IsCompleted Then Volatile.Write(Of Task)(place.Stalled, read)
                End Sub, TaskScheduler.Default)
        End Sub

        ''' <summary>
        ''' 利用者が始めた、長くかかりうる読み込み（<see cref="RunLongAsync"/>）の時間の上限（ビューワで開く文書の本文、ダウンロードを許したクラウドのみのファイル）。
        ''' </summary>
        Public Shared ReadOnly LongReadTimeout As TimeSpan = TimeSpan.FromMinutes(2)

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
            ' 取り消しの場合は、元の期限（順番を待った分を引いた残り）を過ぎてから止まった印を付ける（取り消しに応えない読み込みを、すぐ「止まった」と
            ' みなして、元気な場所の次の読み込みを Busy にしないため。B-FS-05）
            If cancellation.IsCancellationRequested Then
                MarkStalledAfter(place, read, _timeout - watch.Elapsed)
            Else
                Volatile.Write(Of Task)(place.Stalled, read)
            End If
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

        ''' <summary>
        ''' 利用者が始めた、長くかかりうる読み込み（ビューワで開く文書の本文、ダウンロードを許したクラウドのみのファイル。M2 のレビュー）。ふつうの読み込み
        ''' （<see cref="RunAsync"/>）とは別の順番で、場所ごとに 1 本ずつ、順番を待つ時間と読む時間を合わせて timeout まで待つ（長く読んでいる間も、同じ場所の
        ''' プレビューは読める）。時間内に返らなかった長い読み込みは、返るまで次の長い読み込みを読みに行かせない（<see cref="GateOutcome.Busy"/>。止まった SMB で
        ''' 塞がれるスレッドを積み上げない）が、ふつうの読み込みは止めない（ダウンロード中・大きいファイルで遅いだけのことがあるため）。ふつうの読み込みが
        ''' 止まっている場所へは、読みに行かない（Busy）。work の例外の扱いは <see cref="RunAsync"/> と同じ。
        ''' turnCancellation は、順番を待つ間だけを取り消す（読み始めたら、読み終えるか時間切れまで待つ。読んでいる途中で取り消すと止まった扱いになり、次の
        ''' 長い読み込みが Busy になるため）。ビューワで別の文書を開いたときに、追い越された文書が順番を待ってから読むのをやめさせる（02 §7.2。M4-100）。
        ''' </summary>
        ''' <exception cref="OperationCanceledException">cancellation で取り消した。turnCancellation で、順番を待つ間に取り消した。</exception>
        Public Async Function RunLongAsync(Of T)(path As String, work As Func(Of T), timeout As TimeSpan, Optional cancellation As CancellationToken = Nothing,
                                                 Optional turnCancellation As CancellationToken = Nothing) As Task(Of GateResult(Of T))
            If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
            If timeout <= TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(timeout))
            Dim key As String = PlaceOf(path)
            Dim place As Place = If(key Is Nothing, New Place(), _places.GetOrAdd(key, Function(k) New Place()))
            If IsRunning(place.Stalled) OrElse IsRunning(place.LongStalled) Then Return New GateResult(Of T)(GateOutcome.Busy, Nothing)
            Dim watch As Stopwatch = Stopwatch.StartNew()
            Dim acquired As Boolean
            Using turnWait As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation, turnCancellation)
                acquired = Await place.LongTurn.WaitAsync(timeout, turnWait.Token).ConfigureAwait(False)
            End Using
            If Not acquired Then
                Return New GateResult(Of T)(If(IsRunning(place.LongStalled), GateOutcome.Busy, GateOutcome.TimedOut), Nothing)
            End If
            ' 順番が来たのと同時に取り消されていたら、読まずに順番を返す
            If turnCancellation.IsCancellationRequested Then
                place.LongTurn.Release()
                turnCancellation.ThrowIfCancellationRequested()
            End If
            Dim remaining As TimeSpan = timeout - watch.Elapsed
            If remaining <= TimeSpan.Zero Then
                place.LongTurn.Release()
                Return New GateResult(Of T)(GateOutcome.TimedOut, Nothing)
            End If
            Dim read As Task(Of T)
            Try
                read = Task.Run(work)
            Catch
                place.LongTurn.Release()
                Throw
            End Try
            Dim finished As Task
            Using delay As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
                finished = Await Task.WhenAny(read, Task.Delay(remaining, delay.Token)).ConfigureAwait(False)
                delay.Cancel()
            End Using
            If finished Is read Then
                place.LongTurn.Release()
                Return New GateResult(Of T)(GateOutcome.Completed, Await read.ConfigureAwait(False))
            End If
            ' 時間切れ（または取り消し）。返るまでは、次の長い読み込みを読みに行かせない（順番も持ったまま）。返ったら、順番を返して印を外す
            Volatile.Write(Of Task)(place.LongStalled, read)
            Dim reopen As Task = read.ContinueWith(
                Sub(done)
                    ' 後から失敗しても、待っている人はいない（例外は見たことにして捨てる）
                    Dim ignored As AggregateException = done.Exception
                    Interlocked.CompareExchange(Of Task)(place.LongStalled, Nothing, read)
                    place.LongTurn.Release()
                End Sub, TaskScheduler.Default)
            cancellation.ThrowIfCancellationRequested()
            Return New GateResult(Of T)(GateOutcome.TimedOut, Nothing)
        End Function

        ''' <summary>
        ''' path の場所で、時間内に返らなかった読み込み（ふつう・長いもの）が、まだ返っていないか（M3-00a）。場所を開く処理（変更の監視を張るなど）を、
        ''' 止まった場所で始めて、塞がれるスレッドを積み上げないように使う。場所が分からないパスは False。
        ''' </summary>
        Public Function IsStalled(path As String) As Boolean
            Dim key As String = PlaceOf(path)
            Dim place As Place = Nothing
            If key Is Nothing OrElse Not _places.TryGetValue(key, place) Then Return False
            Return IsRunning(place.Stalled) OrElse IsRunning(place.LongStalled)
        End Function

        ''' <summary>止まった読み込みの印（task）が、まだ返っていないか。</summary>
        Private Shared Function IsRunning(ByRef stalled As Task) As Boolean
            Dim current As Task = Volatile.Read(Of Task)(stalled)
            Return current IsNot Nothing AndAlso Not current.IsCompleted
        End Function

    End Class

End Namespace
