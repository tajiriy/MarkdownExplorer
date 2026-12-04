Imports System.Threading
Imports System.Threading.Tasks

Namespace Search

    ''' <summary>
    ''' いちばん新しく始めた作業だけを生かす（本文検索・抜粋の作成。M3-08）。新しい作業を始めると、前の作業を取り消す（入力のたびに検索し直すため）。
    ''' 取り消しが間に合わずに結果を返し終えた作業もあるので、受け取る側（UI スレッド）は、結果を使う前に <see cref="IsCurrent"/> で今の作業か確かめる
    ''' （<see cref="Start"/>・<see cref="Cancel"/> と受け取りを同じ UI スレッドで行えば、古い結果で表示を上書きしない）。名前検索の
    ''' <see cref="NameSearchRunner"/> と同じ決まり。
    ''' </summary>
    Public NotInheritable Class LatestTaskRunner
        Implements IDisposable

        Private ReadOnly _gate As New Object()
        Private _current As CancellationTokenSource
        Private _latest As Task
        Private _generation As Long
        Private _disposed As Boolean

        ''' <summary>
        ''' 前の作業を取り消し、work をスレッドプールで始める。work は取り消しの印を受け取り、取り消されたら OperationCanceledException を投げてよい
        ''' （Task は取り消し済みになる）。ほかの例外は Task に入る。
        ''' </summary>
        ''' <exception cref="ObjectDisposedException">破棄した後。</exception>
        Public Function Start(Of T)(work As Func(Of CancellationToken, T)) As Task(Of T)
            If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
            Dim source As New CancellationTokenSource()
            Dim generation As Long
            SyncLock _gate
                If _disposed Then
                    source.Dispose()
                    Throw New ObjectDisposedException(NameOf(LatestTaskRunner))
                End If
                If _current IsNot Nothing Then _current.Cancel()
                _current = source
                _latest = Nothing
                _generation += 1
                generation = _generation
            End SyncLock
            Dim token As CancellationToken = source.Token
            Dim started As Task(Of T) = Task.Run(
                Function() As T
                    Try
                        token.ThrowIfCancellationRequested()
                        Dim result As T = work(token)
                        token.ThrowIfCancellationRequested()
                        Return result
                    Finally
                        SyncLock _gate
                            If _current Is source Then _current = Nothing
                            source.Dispose()
                        End SyncLock
                    End Try
                End Function, token)
            SyncLock _gate
                If _generation = generation Then _latest = started
            End SyncLock
            Return started
        End Function

        ''' <summary>task が今の作業（いちばん新しく始め、まだ取り消していないもの）か。</summary>
        Public Function IsCurrent(task As Task) As Boolean
            If task Is Nothing Then Return False
            SyncLock _gate
                Return task Is _latest
            End SyncLock
        End Function

        ''' <summary>今の作業を取り消す（作業していなければ何もしない）。</summary>
        Public Sub Cancel()
            SyncLock _gate
                _latest = Nothing
                If _current IsNot Nothing Then
                    _current.Cancel()
                    _current = Nothing
                End If
            End SyncLock
        End Sub

        ''' <summary>今の作業を取り消し、以後の作業を受け付けない。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            SyncLock _gate
                If _disposed Then Return
                _disposed = True
                _latest = Nothing
                If _current IsNot Nothing Then
                    _current.Cancel()
                    _current = Nothing
                End If
            End SyncLock
        End Sub

    End Class

End Namespace
