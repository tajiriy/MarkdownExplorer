Imports System.Collections.Concurrent
Imports System.IO
Imports System.Threading

Namespace FileSystem

    ''' <summary>
    ''' 変更監視のイベントをためるキュー（04 §4.4、M1-51）。監視のイベント処理（OS の通知を受けるスレッド）は <see cref="Post"/> で入れるだけにし、
    ''' すぐ戻る（技術検証 T7: イベント処理で 1 件あたり 1 ms 待つと、OS のバッファがあふれた）。取り出してまとめるのは別のスレッド（M1-51a）。
    '''
    ''' - 複数のスレッドから同時に入れてよい。取り出すのは 1 つのスレッドから。
    ''' - 取り出す側が止まってたまりすぎたら、それ以上は入れずに捨て、その監視について「あふれた」エラーを 1 件だけ知らせる
    '''   （OS のバッファあふれと同じく、そのルートを再スキャンして取り直す。M1-54）。
    ''' </summary>
    Public NotInheritable Class FileChangeQueue

        ''' <summary>ためておく件数の上限の既定（1 件あたり数百バイトなので、数十 MB まで）。</summary>
        Public Const DefaultCapacity As Integer = 100000

        Private ReadOnly _items As New ConcurrentQueue(Of FileChange)()
        Private ReadOnly _overflowed As New ConcurrentDictionary(Of IFileWatcher, Byte)()
        Private ReadOnly _capacity As Integer
        Private _count As Integer

        Public Sub New(Optional capacity As Integer = DefaultCapacity)
            If capacity < 1 Then Throw New ArgumentOutOfRangeException(NameOf(capacity))
            _capacity = capacity
        End Sub

        ''' <summary>ためている件数（目安）。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return Volatile.Read(_count)
            End Get
        End Property

        ''' <summary>
        ''' 変更を入れる。上限を超えたら捨てて、その監視の「あふれた」を覚える（<see cref="TakeAll"/> で知らせる）。エラーは上限を超えても入れる
        ''' （切断などのエラーを「あふれた」に置き換えると、監視が止まったことが伝わらない。エラーは監視ごとに数件しか来ない）。
        ''' </summary>
        Public Sub Post(change As FileChange)
            If change Is Nothing Then Throw New ArgumentNullException(NameOf(change))
            If change.Kind = FileChangeKind.Error Then
                Interlocked.Increment(_count)
                _items.Enqueue(change)
                Return
            End If
            If Interlocked.Increment(_count) > _capacity Then
                Interlocked.Decrement(_count)
                _overflowed.TryAdd(change.Source, 0)
                Return
            End If
            _items.Enqueue(change)
        End Sub

        ''' <summary>
        ''' ためている変更を、入れた順にすべて取り出す。あふれた監視があれば、その後ろに、監視ごとに 1 件のエラー
        ''' （<see cref="InternalBufferOverflowException"/>）を付ける。
        ''' </summary>
        Public Function TakeAll() As List(Of FileChange)
            Dim taken As New List(Of FileChange)()
            Dim change As FileChange = Nothing
            While _items.TryDequeue(change)
                Interlocked.Decrement(_count)
                taken.Add(change)
            End While
            For Each source As IFileWatcher In _overflowed.Keys
                Dim removed As Byte
                If _overflowed.TryRemove(source, removed) Then
                    taken.Add(New FileChange(source, FileChangeKind.Error, source.Path,
                                             failure:=New InternalBufferOverflowException("変更監視のキューがあふれたので、変更を捨てた: " & source.Path)))
                End If
            Next
            Return taken
        End Function

    End Class

End Namespace
