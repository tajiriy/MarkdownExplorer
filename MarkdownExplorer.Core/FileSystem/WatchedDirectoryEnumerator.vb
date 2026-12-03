Imports System.Collections.Concurrent
Imports System.Runtime.ExceptionServices
Imports System.Threading

Namespace FileSystem

    ''' <summary>列挙が時間内に応答しなかった（02 §2.7。スキャンは、そのフォルダを飛ばすのではなく、ルートを未接続にして中断する）。</summary>
    Public NotInheritable Class EnumerationTimeoutException
        Inherits Exception

        Public Sub New(path As String, timeout As TimeSpan)
            MyBase.New(String.Format(Globalization.CultureInfo.InvariantCulture, "列挙が {0} 秒応答しませんでした: {1}", timeout.TotalSeconds, path))
            Me.Path = path
        End Sub

        Public ReadOnly Property Path As String

    End Class

    ''' <summary>
    ''' 列挙を専用の作業スレッドで行い、応答を見張る（02 §2.7、04 §4.3、M1-50）。<c>FindFirstFileExW</c> には時間切れがなく、切断したネットワークで
    ''' 止まると呼んだスレッドごと返らないため。
    '''
    ''' - 次の項目（か終わり）が <see cref="DefaultTimeout"/> 以内に届かなければ <see cref="EnumerationTimeoutException"/> を投げる
    '''   （大きなフォルダを遅いネットワーク越しに読んでいても、少しずつ届いていれば止めない）。
    ''' - 項目は、作業スレッドが <see cref="ChunkSize"/> 件か <see cref="FlushInterval"/> ごとにまとめて渡す（1 件ずつスレッド間で受け渡すと、
    '''   大きなフォルダで待機と起床の手間が目立つため）。まとまりを渡すのは項目を受け取ったときなので、時間切れは、実際に項目が途切れた時間より
    '''   最大で <see cref="FlushInterval"/> だけ早く起きうる。時間切れのときは、手元にためていた項目は渡さない（スキャンはやめるので要らない）。
    ''' - 作業スレッドは使い回す（フォルダごとに作らない）。最後まで読んだものだけを空きとして貯めておき、時間切れ・取り消し・途中でやめたものは
    '''   捨てる（止まった呼び出しは、OS が返すまで裏に残る）。
    ''' - 中の列挙の例外（アクセス拒否など）は、それまでの項目を渡した後で、型を保って呼び出し側に渡す。
    ''' - 破棄すると、空いている作業スレッドを止める。
    ''' </summary>
    Public NotInheritable Class WatchedDirectoryEnumerator
        Implements IDirectoryEnumerator, IDisposable

        ''' <summary>次の項目を待つ時間の既定（02 §2.7）。</summary>
        Public Shared ReadOnly DefaultTimeout As TimeSpan = TimeSpan.FromSeconds(30)

        ''' <summary>1 度に渡す項目の上限。</summary>
        Friend Const ChunkSize As Integer = 256

        ''' <summary>まとまりが満ちなくても渡す間隔（遅いネットワークで、届いた項目を手元にためておかない）。</summary>
        Friend Shared ReadOnly FlushInterval As TimeSpan = TimeSpan.FromMilliseconds(50)

        ''' <summary>作業スレッドが先に読んでおくまとまりの上限（呼び出し側が遅いときに、メモリにためすぎない）。</summary>
        Private Const ChannelCapacity As Integer = 16

        Private ReadOnly _inner As IDirectoryEnumerator
        Private ReadOnly _timeout As TimeSpan
        Private ReadOnly _idle As New ConcurrentBag(Of Worker)()
        Private _disposed As Integer

        Public Sub New(inner As IDirectoryEnumerator, Optional timeout As TimeSpan? = Nothing)
            If inner Is Nothing Then Throw New ArgumentNullException(NameOf(inner))
            _inner = inner
            _timeout = If(timeout, DefaultTimeout)
        End Sub

        Public Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
            If Volatile.Read(_disposed) <> 0 Then Throw New ObjectDisposedException(NameOf(WatchedDirectoryEnumerator))
            Return EnumerateCore(path, cancellationToken)
        End Function

        Private Iterator Function EnumerateCore(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry)
            Dim worker As Worker = Nothing
            If Not _idle.TryTake(worker) Then worker = New Worker(_inner)
            Dim request As New Request(path, cancellationToken)
            worker.Submit(request)
            ' 終わりか失敗を受け取った（作業スレッドは、もう止まらずに次の頼みへ進む）
            Dim finished As Boolean = False
            Try
                Do
                    Dim item As Item = Nothing
                    If Not request.Output.TryTake(item, CInt(Math.Min(Integer.MaxValue, _timeout.TotalMilliseconds)), cancellationToken) Then
                        Throw New EnumerationTimeoutException(path, _timeout)
                    End If
                    If item.IsEnd OrElse item.Failure IsNot Nothing Then finished = True
                    If item.Entries IsNot Nothing Then
                        For Each entry As FileEntry In item.Entries
                            Yield entry
                        Next
                    End If
                    If item.Failure IsNot Nothing Then ExceptionDispatchInfo.Capture(item.Failure).Throw()
                    If item.IsEnd Then Exit Do
                Loop
            Finally
                If finished Then
                    _idle.Add(worker)
                    ' 破棄と行き違ったら、戻したものも止める
                    If Interlocked.CompareExchange(_disposed, 0, 0) <> 0 Then ShutdownIdle()
                Else
                    ' 時間切れ・取り消し・呼び出し側が途中でやめた。作業スレッドに止めるよう伝える。作業スレッドは、止まった呼び出しの中にいるかも
                    ' しれないので使い回さない（次の列挙をその後ろに並べると、関係のないフォルダが時間切れになる）。呼び出しが返れば、そのまま終わる
                    request.Stop()
                    worker.Shutdown()
                End If
            End Try
        End Function

        ''' <summary>空いている作業スレッドを止める（列挙の途中のものは、終わったときに止まる）。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            ShutdownIdle()
        End Sub

        Private Sub ShutdownIdle()
            Dim worker As Worker = Nothing
            While _idle.TryTake(worker)
                worker.Shutdown()
            End While
        End Sub

        ''' <summary>作業スレッドが渡すもの（項目のまとまりと、最後のものには失敗か終わり。受け渡しの回数を減らすため、最後のまとまりに同乗させる）。</summary>
        Private NotInheritable Class Item

            Public Sub New(entries As FileEntry(), failure As Exception, isEnd As Boolean)
                Me.Entries = entries
                Me.Failure = failure
                Me.IsEnd = isEnd
            End Sub

            Public ReadOnly Property Entries As FileEntry()
            Public ReadOnly Property Failure As Exception
            Public ReadOnly Property IsEnd As Boolean

        End Class

        ''' <summary>フォルダ 1 つの列挙の頼み。呼び出し側がやめたら <see cref="Stopping"/> で作業スレッドに伝える。</summary>
        Private NotInheritable Class Request

            Private ReadOnly _stop As CancellationTokenSource
            ' 呼び出し側の Stop と、作業スレッドの Dispose を排他にする（CancellationTokenSource は、破棄と他の操作を同時に呼べない）
            Private ReadOnly _gate As New Object()
            Private _disposed As Boolean

            Public Sub New(path As String, cancellationToken As CancellationToken)
                Me.Path = path
                _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                Me.Output = New BlockingCollection(Of Item)(ChannelCapacity)
            End Sub

            Public ReadOnly Property Path As String
            Public ReadOnly Property Output As BlockingCollection(Of Item)

            ''' <summary>呼び出し側の取り消しか、呼び出し側がやめたとき。作業スレッドが、頼みを処理し始める前に読む。</summary>
            Public ReadOnly Property Stopping As CancellationToken
                Get
                    Return _stop.Token
                End Get
            End Property

            Public Sub [Stop]()
                SyncLock _gate
                    If Not _disposed Then _stop.Cancel()
                End SyncLock
            End Sub

            ''' <summary>
            ''' 作業スレッドが、頼みを処理し終えたときに呼ぶ（呼び出し側の取り消しへの登録を外す）。止まったまま返らない呼び出しの頼みは破棄されず、
            ''' 登録は呼び出し側のトークンが片付くまで残る（時間切れでスキャンをやめるので、1 回のスキャンで高々 1 つ）。
            ''' </summary>
            Public Sub Dispose()
                SyncLock _gate
                    _disposed = True
                    _stop.Dispose()
                End SyncLock
            End Sub

        End Class

        ''' <summary>列挙を行う作業スレッド 1 本。頼みを 1 つずつ処理する。</summary>
        Private NotInheritable Class Worker

            Private ReadOnly _inner As IDirectoryEnumerator
            Private ReadOnly _requests As New BlockingCollection(Of Request)()

            Public Sub New(inner As IDirectoryEnumerator)
                _inner = inner
                Dim workerThread As New Thread(AddressOf Run) With {.IsBackground = True, .Name = "MarkdownExplorer.Enumerate", .Priority = ThreadPriority.BelowNormal}
                workerThread.Start()
            End Sub

            Public Sub Submit(request As Request)
                _requests.Add(request)
            End Sub

            ''' <summary>これ以上頼まない（今の頼みが終われば、スレッドは終わる）。</summary>
            Public Sub Shutdown()
                _requests.CompleteAdding()
            End Sub

            Private Sub Run()
                For Each request As Request In _requests.GetConsumingEnumerable()
                    Dim token As CancellationToken = request.Stopping
                    Dim chunk As New List(Of FileEntry)()
                    Try
                        Dim clock As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
                        For Each entry As FileEntry In _inner.Enumerate(request.Path, token)
                            chunk.Add(entry)
                            If chunk.Count >= ChunkSize OrElse clock.Elapsed >= FlushInterval Then
                                Flush(request, chunk, token)
                                clock.Restart()
                            End If
                        Next
                        request.Output.Add(New Item(TakeChunk(chunk), Nothing, True), token)
                    Catch ex As OperationCanceledException When token.IsCancellationRequested
                        ' 呼び出し側がやめた・取り消した（呼び出し側は自分の取り消しで気づく）
                    Catch ex As Exception
                        ' 列挙の失敗（アクセス拒否・切断など）は、それまでの項目を渡してから、呼び出し側のスレッドで投げ直す
                        PassFailure(request, chunk, ex, token)
                    Finally
                        request.Dispose()
                    End Try
                Next
            End Sub

            Private Shared Sub Flush(request As Request, chunk As List(Of FileEntry), token As CancellationToken)
                If chunk.Count = 0 Then Return
                request.Output.Add(New Item(TakeChunk(chunk), Nothing, False), token)
            End Sub

            ''' <summary>ためた項目を取り出して空にする（なければ Nothing）。</summary>
            Private Shared Function TakeChunk(chunk As List(Of FileEntry)) As FileEntry()
                If chunk.Count = 0 Then Return Nothing
                Dim entries As FileEntry() = chunk.ToArray()
                chunk.Clear()
                Return entries
            End Function

            ''' <summary>それまでの項目と失敗を呼び出し側に渡す（列が満ちていれば空くまで待つ。呼び出し側がやめていれば渡さない）。</summary>
            Private Shared Sub PassFailure(request As Request, chunk As List(Of FileEntry), failure As Exception, token As CancellationToken)
                Try
                    request.Output.Add(New Item(TakeChunk(chunk), failure, False), token)
                Catch ex As OperationCanceledException
                    ' 呼び出し側はもう待っていない
                End Try
            End Sub

        End Class

    End Class

End Namespace
