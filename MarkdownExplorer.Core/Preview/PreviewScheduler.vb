Imports System.Threading

Namespace Preview

    ''' <summary>
    ''' 選択してからプレビューを読み込むまでの待ち（02 §6.1。M2-29）。選択が変わるたびに <see cref="WaitAsync"/> を呼ぶ。前の待ちは取り消し、待ちが
    ''' 終わったときに最後の呼び出しだけが True を返す（↑↓ で素早く移ったときに、途中の項目を読み込まないため）。呼んだスレッドの同期の文脈に戻る
    ''' （UI スレッドから呼べば、UI スレッドで続きを行える）。
    ''' </summary>
    Public NotInheritable Class PreviewScheduler

        ''' <summary>選択してから読み込むまでの待ち（02 §6.1 の 150ms）。</summary>
        Public Shared ReadOnly DefaultDelay As TimeSpan = TimeSpan.FromMilliseconds(150)

        Private _delay As TimeSpan
        Private ReadOnly _wait As Func(Of TimeSpan, CancellationToken, Task)
        Private _current As CancellationTokenSource

        ''' <param name="delay">待つ時間。</param>
        ''' <param name="wait">待ち方（テストで差し替える）。Nothing なら <see cref="Task.Delay(TimeSpan, CancellationToken)"/>。</param>
        Public Sub New(delay As TimeSpan, Optional wait As Func(Of TimeSpan, CancellationToken, Task) = Nothing)
            If delay < TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(delay))
            _delay = delay
            _wait = If(wait, New Func(Of TimeSpan, CancellationToken, Task)(AddressOf DelayAsync))
        End Sub

        Private Shared Function DelayAsync(delay As TimeSpan, token As CancellationToken) As Task
            Return Task.Delay(delay, token)
        End Function

        ''' <summary>待つ時間（設定のプレビューのページで変えられる。次の <see cref="WaitAsync"/> から効く。M3-38）。UI スレッドで読み書きする。</summary>
        Public Property Delay As TimeSpan
            Get
                Return _delay
            End Get
            Set(value As TimeSpan)
                If value < TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _delay = value
            End Set
        End Property

        ''' <summary>
        ''' 待つ。待ちが終わるまでに次の <see cref="WaitAsync"/>・<see cref="Cancel"/> が呼ばれたら False（読み込まない）、呼ばれなければ True（読み込む）。
        ''' </summary>
        Public Async Function WaitAsync() As Task(Of Boolean)
            Dim source As New CancellationTokenSource()
            Dim previous As CancellationTokenSource = Interlocked.Exchange(_current, source)
            If previous IsNot Nothing Then previous.Cancel()
            Try
                Await _wait(_delay, source.Token)
            Catch ex As OperationCanceledException
                Return False
            End Try
            Return Not source.IsCancellationRequested AndAlso ReferenceEquals(Volatile.Read(_current), source)
        End Function

        ''' <summary>待っているものを取り消す（ウィンドウを閉じるとき・待たずに出すとき）。</summary>
        Public Sub Cancel()
            Dim previous As CancellationTokenSource = Interlocked.Exchange(_current, Nothing)
            If previous IsNot Nothing Then previous.Cancel()
        End Sub

    End Class

End Namespace
