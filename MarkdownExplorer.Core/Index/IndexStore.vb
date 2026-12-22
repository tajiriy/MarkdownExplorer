Imports System.Collections.Concurrent
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Logging

Namespace Index

    ''' <summary>詰め直しの知らせ（<see cref="IndexStore.Compacted"/>）。</summary>
    Public NotInheritable Class IndexCompactedEventArgs
        Inherits EventArgs

        Public Sub New(map As Integer())
            Me.Map = map
        End Sub

        ''' <summary>元の番号から新しい番号への対応（取り除いたものは -1）。</summary>
        Public ReadOnly Property Map As Integer()

    End Class

    ''' <summary>
    ''' 名前索引と、その排他（04 §4.1、M1-39）。更新は 1 つの書き込みのスレッドが、まとまり（<see cref="Submit"/>）ごとに書き込みのロックの中で適用する。
    ''' 検索などの読み取りは、読み取りのロックの中で行う（<see cref="Read"/>）。1 回の検索は数十 ms なので、書き込みの待ちは短い。
    '''
    ''' - まとまりの列には上限（<see cref="QueueCapacity"/>）があり、満ちていると <see cref="Submit"/> は空くまで待つ（列挙が書き込みに先行して
    '''   未処理のまとまりがたまり、メモリが増えるのを防ぐ。技術検証 T2 の M0-11）。UI スレッドからは呼ばない。まとまりは小さく（数千件まで）する
    '''   （まとまりの間は書き込みのロックを持ち続け、検索を待たせるため）。
    ''' - まとまりを適用した後、削除済みがたまっていれば（<see cref="NameIndex.ShouldCompact"/>）同じロックの中で詰め直し、<see cref="Compacted"/> で知らせる。
    '''   番号は詰め直しで変わるので、読み取りのロックの外で番号を持ち越さない（持ち越すなら <see cref="Version"/> で変わったかを見る）。
    ''' - まとまりの失敗はログに残し、そのまとまりの Task にも入れる（書き込みのスレッドは止めない）。
    ''' - 詰め直しの途中で失敗して索引が使えなくなったら（<see cref="NameIndex.IsCorrupted"/>）、<see cref="Corrupted"/> で知らせ、以後の読み書きを拒む
    '''   （呼び出し側は、この置き場所を捨てて、新しい索引でスキャンし直す）。
    ''' - 書き込みのスレッドは優先度を下げる（04 §4.3）。ただし書き込みのロックを持つ間は戻す（ロックを持ったまま後回しにされ、検索が待たされないように）。
    ''' </summary>
    Public NotInheritable Class IndexStore
        Implements IDisposable

        ''' <summary>まとまりの列の上限（M0-11 で測った値）。</summary>
        Public Const QueueCapacity As Integer = 64

        Private _index As NameIndex
        Private ReadOnly _log As ILog
        ' ロックは破棄しない（破棄すると、読み取りの途中に破棄したときに ExitReadLock が失敗する。持っているのは待ちのイベントだけ）
        Private ReadOnly _lock As New ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion)
        Private ReadOnly _queue As New BlockingCollection(Of WriteRequest)(QueueCapacity)
        Private ReadOnly _writer As Thread
        Private _version As Long
        Private _contentVersion As Long
        ' 長い読み取り（<see cref="ReadLong"/>）の間、書き込みをロックの手前で止める門。開いている（Set）ときだけ書き込みが進む。
        ' 書き込みを待たせると、ReaderWriterLockSlim は後から来た読み取り（検索）も待たせるため（04 §4.5。B-IX-11）
        Private ReadOnly _writeGate As New ManualResetEventSlim(True)
        Private ReadOnly _gateLock As New Object()
        Private _longReads As Integer
        Private _disposed As Integer
        Private _corrupted As Integer

        ''' <param name="log">まとまりの失敗を記録する先（省略すると記録しない）。</param>
        Public Sub New(index As NameIndex, Optional log As ILog = Nothing)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            _index = index
            _log = If(log, DirectCast(NullLog.Instance, ILog))
            _writer = New Thread(AddressOf WriteLoop) With {.IsBackground = True, .Name = "MarkdownExplorer.IndexWriter", .Priority = ThreadPriority.BelowNormal}
            _writer.Start()
        End Sub

        ''' <summary>
        ''' 詰め直したときに、書き込みのスレッドで、書き込みのロックの中で呼ぶ（番号を覚えている側が付け直すため）。
        ''' ここで <see cref="Read"/>・<see cref="Submit"/>・<see cref="Dispose"/> を呼ばない。ハンドラの例外は記録して、ほかのハンドラは続けて呼ぶ。
        ''' </summary>
        Public Event Compacted As EventHandler(Of IndexCompactedEventArgs)

        ''' <summary>索引が使えなくなったときに 1 回だけ、書き込みのスレッドで呼ぶ（ロックの外）。ハンドラの例外は記録する。</summary>
        Public Event Corrupted As EventHandler

        ''' <summary>
        ''' 適用したまとまりのうち、索引の中身が変わった（項目を足した・消した・書き換えた・名前を変えた）ものの数（<see cref="NameIndex.ContentVersion"/> が進んだまとまり）。
        ''' 変わらなかった再スキャンなどでは進まない。スナップショットを書き直すかの判定に使う（B-IX-11）。索引を差し替えたときも進める。
        ''' </summary>
        Public ReadOnly Property ContentVersion As Long
            Get
                Return Interlocked.Read(_contentVersion)
            End Get
        End Property

        ''' <summary>適用したまとまりの数（失敗したものも含む）。読み取りの結果をとっておく側が、索引が変わったかを見るのに使う。</summary>
        Public ReadOnly Property Version As Long
            Get
                Return Interlocked.Read(_version)
            End Get
        End Property

        ''' <summary>
        ''' ほかの経路で項目を変えた時刻の記録（M1-46）。変更監視などで索引を書き換えるまとまりは、書き換えた項目のパスを <see cref="ChangeJournal.Touch"/> で
        ''' 記録する（スキャンが、遅れて届いた列挙の結果で巻き戻さないように）。
        ''' </summary>
        Public ReadOnly Property Journal As New ChangeJournal()

        ''' <summary>
        ''' 使えなくなった索引を捨てて、空の索引に差し替え、使える状態に戻す（04 §4.1。呼び出し側は、この後で全ルートをスキャンし直す）。
        ''' 書き込みのロックの中で差し替えるので、読み取りの途中の検索は終わるまで待つ。差し替えで項目の番号がすべて無効になるので、<see cref="Version"/> を進める。
        ''' 使えなくなっていなければ何もしない（False を返す）。書き込みのスレッドの中（まとまりや <see cref="Compacted"/>・<see cref="Corrupted"/> の処理）から呼ばない。
        ''' </summary>
        Public Function ResetCorrupted() As Boolean
            ThrowIfDisposed()
            If Thread.CurrentThread Is _writer Then Throw New InvalidOperationException("書き込みのスレッドの中からは、索引を差し替えられません。")
            _lock.EnterWriteLock()
            Try
                If Volatile.Read(_corrupted) = 0 Then Return False
                _index = New NameIndex(_index.Normalizer)
                Interlocked.Increment(_version)
                Interlocked.Increment(_contentVersion)
                Volatile.Write(_corrupted, 0)
                Return True
            Finally
                _lock.ExitWriteLock()
            End Try
        End Function

        ''' <summary>索引が使えなくなったか（<see cref="Corrupted"/>）。</summary>
        Public ReadOnly Property IsCorrupted As Boolean
            Get
                Return Volatile.Read(_corrupted) <> 0
            End Get
        End Property

        ''' <summary>
        ''' 書き込みのまとまりを列に入れる。apply は書き込みのスレッドで、書き込みのロックの中で呼ぶ（索引を直接書き換えてよい。ここで <see cref="Read"/>・
        ''' <see cref="Submit"/> を呼ばない）。返す Task は、適用し終えたら完了する（apply の例外はその Task に入れ、記録もする）。
        ''' 列は先に入れたものから順に適用する。列が満ちていると空くまで待つ（cancellationToken で待つのをやめられる）。
        ''' </summary>
        ''' <exception cref="ObjectDisposedException">破棄した後。</exception>
        ''' <exception cref="InvalidOperationException">索引が使えなくなった後。書き込みのスレッドの中から呼んだ（列が満ちていると自分を待ち続けるため）。</exception>
        Public Function Submit(apply As Action(Of NameIndex), Optional cancellationToken As CancellationToken = Nothing) As Task
            If apply Is Nothing Then Throw New ArgumentNullException(NameOf(apply))
            ThrowIfDisposed()
            ThrowIfCorrupted()
            If Thread.CurrentThread Is _writer Then Throw New InvalidOperationException("書き込みのスレッドの中からは、まとまりを入れられません。")
            Dim request As New WriteRequest(apply)
            Try
                _queue.Add(request, cancellationToken)
            Catch ex As InvalidOperationException
                ' 破棄と同時に入れようとした（列はもう受け付けない。ObjectDisposedException もここに来る）
                Throw New ObjectDisposedException(NameOf(IndexStore), ex)
            End Try
            Return request.Completion.Task
        End Function

        ''' <summary>読み取りのロックの中で query を呼び、その結果を返す（検索・表示など。query の中で書き換えない）。</summary>
        ''' <exception cref="ObjectDisposedException">破棄した後。</exception>
        ''' <exception cref="InvalidOperationException">索引が使えなくなった後。</exception>
        Public Function Read(Of T)(query As Func(Of NameIndex, T)) As T
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            ThrowIfDisposed()
            _lock.EnterReadLock()
            Try
                ' 索引の印はロックの中で付くので、ロックの中で見る（置き場所の印は、ロックを出た後で付く）
                If _index.IsCorrupted Then Throw New InvalidOperationException("索引が使えなくなりました。スキャンし直してください。")
                Return query(_index)
            Finally
                _lock.ExitReadLock()
            End Try
        End Function

        ''' <summary>
        ''' <see cref="Read"/> と同じだが、時間のかかる読み取り（スナップショットの保存・全項目をなめる統計など。目安は数十 ms 以上）に使う。
        ''' 読んでいる間は、書き込みのスレッドを、ロックの手前の門で待たせる。ロックの中で書き込みを待たせると、ReaderWriterLockSlim は後から来た読み取り（検索）も
        ''' 書き込みが終わるまで待たせ、検索が長い読み取りの分だけ止まるため（04 §4.5。B-IX-11）。門を抜けた直後の書き込みとは、まれに重なる（そのときは従来どおり検索が待つ）。
        ''' 待たせた書き込みは、読み取りが終わったら進む。画面からくり返し呼ばないこと（書き込みが進まなくなる）
        ''' （書き込みのまとまりの列が満ちると <see cref="Submit"/> が待つのは、これまでと同じ）。
        ''' query の中で、書き込みを待たないこと（<see cref="Submit"/> の Task を待つと、門が開かず、終わらない）。
        ''' </summary>
        ''' <exception cref="ObjectDisposedException">破棄した後。</exception>
        ''' <exception cref="InvalidOperationException">索引が使えなくなった後。</exception>
        Public Function ReadLong(Of T)(query As Func(Of NameIndex, T)) As T
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            ThrowIfDisposed()
            SyncLock _gateLock
                _longReads += 1
                _writeGate.Reset()
            End SyncLock
            Try
                Return Read(query)
            Finally
                SyncLock _gateLock
                    _longReads -= 1
                    If _longReads = 0 Then _writeGate.Set()
                End SyncLock
            End Try
        End Function

        ''' <summary>
        ''' 列を閉じ、残っているまとまりを適用し終えるまで待ってから、書き込みのスレッドを止める。読み取りの途中でも呼んでよい（読み取りはそのまま終わる）。
        ''' 2 回目以降はすぐ戻る（1 回目が待っている途中でも）。
        ''' </summary>
        ''' <exception cref="InvalidOperationException">書き込みのスレッドの中（まとまりや <see cref="Compacted"/> の処理）から呼んだ。</exception>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Thread.CurrentThread Is _writer Then Throw New InvalidOperationException("書き込みのスレッドの中からは破棄できません。")
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            _queue.CompleteAdding()
            _writer.Join()
            _queue.Dispose()
        End Sub

        Private Sub WriteLoop()
            For Each request As WriteRequest In _queue.GetConsumingEnumerable()
                If IsCorrupted Then
                    request.Completion.TrySetException(New InvalidOperationException("索引が使えなくなったので、まとまりを適用しませんでした。"))
                    Continue For
                End If
                Dim failure As Exception = Nothing
                Thread.CurrentThread.Priority = ThreadPriority.Normal
                ' 長い読み取りの間は、ロックの手前で待つ（ロックで待つと、後から来た検索まで待たされる）
                WaitWriteGate()
                _lock.EnterWriteLock()
                Dim contentBefore As Long = _index.ContentVersion
                Dim writtenIndex As NameIndex = _index
                Try
                    request.Apply.Invoke(_index)
                    If _index.ShouldCompact Then
                        Dim map As Integer() = _index.Compact()
                        RaiseCompacted(map)
                    End If
                Catch ex As Exception
                    ' 想定外も含めて記録し、まとまりの Task に渡す（書き込みのスレッドは止めない）
                    failure = ex
                Finally
                    ' フォルダの名前の変更で後に回したパスのキャッシュの作り直しを、ロックを放す前に済ませる（読み取りの側に、古いキャッシュを見せない）
                    Try
                        _index.FlushFolderPaths()
                    Catch ex As Exception
                        ' 後に回す前に長さを確かめているので、起きないはず。起きたらキャッシュと項目が食い違うので、使えない印を付ける
                        _index.MarkCorrupted()
                        If failure Is Nothing Then failure = ex
                    End Try
                    Interlocked.Increment(_version)
                    If writtenIndex.ContentVersion <> contentBefore Then Interlocked.Increment(_contentVersion)
                    _lock.ExitWriteLock()
                    Thread.CurrentThread.Priority = ThreadPriority.BelowNormal
                End Try
                ' 壊れた印は、まとまりの完了を知らせる前に付ける（完了を待った側が、すぐ次を入れても拒めるように）
                Dim becameCorrupted As Boolean = _index.IsCorrupted AndAlso Interlocked.Exchange(_corrupted, 1) = 0
                If failure Is Nothing Then
                    request.Completion.TrySetResult(True)
                Else
                    _log.Write(LogLevel.Error, "索引の書き込みのまとまりが失敗した", failure)
                    request.Completion.TrySetException(failure)
                End If
                If becameCorrupted Then RaiseCorrupted()
            Next
        End Sub

        ''' <summary>長い読み取りが終わるまで待つ（書き込みのスレッドが、書き込みのロックを取る前に呼ぶ）。</summary>
        Private Sub WaitWriteGate()
            ' 門が開くのを待つ。長い読み取りは有限なので、待ち続けて詰まることはない
            _writeGate.Wait()
        End Sub

        Private Sub RaiseCompacted(map As Integer())
            Dim handlers As EventHandler(Of IndexCompactedEventArgs) = CompactedEvent
            If handlers Is Nothing Then Return
            Dim args As New IndexCompactedEventArgs(map)
            For Each handler As EventHandler(Of IndexCompactedEventArgs) In handlers.GetInvocationList()
                Try
                    handler(Me, args)
                Catch ex As Exception
                    _log.Write(LogLevel.Error, "索引の詰め直しの知らせを受けた側が失敗した", ex)
                End Try
            Next
        End Sub

        Private Sub RaiseCorrupted()
            _log.Write(LogLevel.Error, "索引が詰め直しの途中で壊れたので、使えなくなった（スキャンし直す）")
            Dim handlers As EventHandler = CorruptedEvent
            If handlers Is Nothing Then Return
            For Each handler As EventHandler In handlers.GetInvocationList()
                Try
                    handler(Me, EventArgs.Empty)
                Catch ex As Exception
                    _log.Write(LogLevel.Error, "索引が使えなくなった知らせを受けた側が失敗した", ex)
                End Try
            Next
        End Sub

        Private Sub ThrowIfDisposed()
            If Volatile.Read(_disposed) <> 0 Then Throw New ObjectDisposedException(NameOf(IndexStore))
        End Sub

        Private Sub ThrowIfCorrupted()
            If IsCorrupted Then Throw New InvalidOperationException("索引が使えなくなりました。スキャンし直してください。")
        End Sub

        ''' <summary>書き込みのまとまり 1 つ。</summary>
        Private NotInheritable Class WriteRequest

            Public Sub New(apply As Action(Of NameIndex))
                Me.Apply = apply
            End Sub

            Public ReadOnly Property Apply As Action(Of NameIndex)

            ''' <summary>適用し終えたら完了する（続きの処理は書き込みのスレッドで動かさない）。</summary>
            Public ReadOnly Property Completion As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)

        End Class

    End Class

End Namespace
