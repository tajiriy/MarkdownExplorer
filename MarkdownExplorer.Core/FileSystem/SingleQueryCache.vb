Imports System.Threading
Imports System.Threading.Tasks

Namespace FileSystem

    ''' <summary>
    ''' 鍵（場所）ごとに 1 本までの問い合わせと、その結果の覚え（サイドバーのドライブ・共有の空き。02 §4.1。04 §14。M4-260）。頼まれたら、頼まれた古さ
    ''' （maxAge）より新しく始めた問い合わせの結果を返す: そういう問い合わせの途中ならそれを、終えた結果を覚えていればそれを返し、どちらもなければ問い合わせを
    ''' 始める。それより前に始めた問い合わせの途中なら、重ねて始めずに、それを終えてから同じように決める（ファイル操作の後などに、操作の前の値を返さない。
    ''' 返らない場所で、待つスレッドを増やさない）。問い合わせが例外で終わったら覚えない（次に頼まれたら問い合わせ直す）。鍵は大文字と小文字を区別しない。
    ''' どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class SingleQueryCache(Of TResult)

        Private ReadOnly _query As Func(Of String, TResult)
        Private ReadOnly _start As Func(Of Func(Of TResult), Task(Of TResult))
        Private ReadOnly _clock As Func(Of DateTime)
        Private ReadOnly _gate As New Object()
        ''' <summary>途中の問い合わせ（鍵 → 始めた時刻と、その問い合わせ）。</summary>
        Private ReadOnly _running As New Dictionary(Of String, KeyValuePair(Of DateTime, Task(Of TResult)))(StringComparer.OrdinalIgnoreCase)
        ''' <summary>終えた結果（鍵 → 始めた時刻と、その結果）。</summary>
        Private ReadOnly _known As New Dictionary(Of String, KeyValuePair(Of DateTime, TResult))(StringComparer.OrdinalIgnoreCase)

        ''' <summary>
        ''' query は鍵の問い合わせ（start が始めたスレッドで呼ぶ）。start は問い合わせを始める（既定は、長く待つ処理として専用のスレッドで。スレッドプールを
        ''' 返らない問い合わせで埋めないため。テストでは差し替える）。clock は今の時刻（UTC。テストでは差し替える）。
        ''' </summary>
        Public Sub New(query As Func(Of String, TResult), Optional start As Func(Of Func(Of TResult), Task(Of TResult)) = Nothing,
                       Optional clock As Func(Of DateTime) = Nothing)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            _query = query
            _start = start
            If _start Is Nothing Then _start = AddressOf StartLongRunning
            _clock = If(clock, Function() DateTime.UtcNow)
        End Sub

        ''' <summary>run を、長く待つ処理として専用のスレッドで始める（既定の始め方）。</summary>
        Private Shared Function StartLongRunning(run As Func(Of TResult)) As Task(Of TResult)
            Return Task.Factory.StartNew(run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
        End Function

        ''' <summary>
        ''' key の結果のうち、今から maxAge 前より後に始めた問い合わせのもの（maxAge が 0 なら、覚えた結果は使わず、今から始める問い合わせのもの。
        ''' 途中の問い合わせが今始めたものなら、それを分け合う）。
        ''' </summary>
        Public Function GetAsync(key As String, maxAge As TimeSpan) As Task(Of TResult)
            If key Is Nothing Then Throw New ArgumentNullException(NameOf(key))
            If maxAge < TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(maxAge))
            Dim now As DateTime = _clock.Invoke()
            Dim since As DateTime = If(maxAge >= now - DateTime.MinValue, DateTime.MinValue, now - maxAge)
            Return GetSince(key, since, now)
        End Function

        ''' <summary>
        ''' key の、時刻 since より後に始めた問い合わせの結果（途中の問い合わせは since ちょうどに始めたものも分け合う）。requested は頼まれた時刻（ここで
        ''' 始める問い合わせの、始めた時刻にする）。
        ''' </summary>
        Private Function GetSince(key As String, since As DateTime, requested As DateTime) As Task(Of TResult)
            SyncLock _gate
                Dim running As KeyValuePair(Of DateTime, Task(Of TResult))
                If _running.TryGetValue(key, running) Then
                    If running.Key >= since Then Return running.Value
                    ' 頼まれた古さより前に始めた問い合わせ（操作の前の値かもしれない）。重ねて始めず、それを終えてから決め直す
                    Return running.Value.ContinueWith(Function(done) GetSince(key, since, _clock.Invoke()),
                                                      CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap()
                End If
                Dim known As KeyValuePair(Of DateTime, TResult)
                If _known.TryGetValue(key, known) AndAlso known.Key > since Then Return Task.FromResult(known.Value)
                Dim started As Task(Of TResult) = _start.Invoke(Function() Run(key, requested))
                ' 問い合わせは、終えるときにこの錠を取るので、錠を持っている間には終わらない（同じスレッドで始めて、もう終えたときだけ終わっている）
                If Not started.IsCompleted Then _running(key) = New KeyValuePair(Of DateTime, Task(Of TResult))(requested, started)
                Return started
            End SyncLock
        End Function

        ''' <summary>key を問い合わせ、結果を始めた時刻 started と覚える（例外なら覚えない）。終えたら、途中の問い合わせから外す。</summary>
        Private Function Run(key As String, started As DateTime) As TResult
            Try
                Dim result As TResult = _query.Invoke(key)
                SyncLock _gate
                    _known(key) = New KeyValuePair(Of DateTime, TResult)(started, result)
                End SyncLock
                Return result
            Finally
                SyncLock _gate
                    _running.Remove(key)
                End SyncLock
            End Try
        End Function

    End Class

End Namespace
