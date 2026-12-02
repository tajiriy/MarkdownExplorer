Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 名前検索を、バックグラウンドで索引の読み取りのロックの中で走らせる（04 §5、M1-71）。新しい検索を始めると、前の検索を取り消す
    ''' （インクリメンタル検索で、入力のたびに検索し直すため。02 §3.1）。取り消しが間に合えば、その検索は結果を返さない（Task は取り消し済み）。
    ''' 間に合わず結果を返し終えた検索もあるので、受け取る側（UI スレッド）は、結果を使う前に <see cref="IsCurrent"/> で今の検索か確かめる
    ''' （<see cref="Start"/>・<see cref="Cancel"/> と受け取りを同じ UI スレッドで行えば、古いクエリの結果で一覧を上書きしない）。
    ''' </summary>
    Public NotInheritable Class NameSearchRunner
        Implements IDisposable

        Private ReadOnly _store As IndexStore
        Private ReadOnly _gate As New Object()

        ''' <summary>
        ''' 今の検索の取り消し（ないときは Nothing）。取り消しと破棄は、<see cref="_gate"/> の中で行う（破棄した後に取り消さないように）。
        ''' 始まる前に取り消された検索の CancellationTokenSource は破棄されないが、待機ハンドルもタイマーも使わないので GC に任せる。
        ''' </summary>
        Private _current As CancellationTokenSource

        ''' <summary>いちばん新しい検索の Task（<see cref="Cancel"/> の後は Nothing）と、検索を始めた回数。</summary>
        Private _latest As Task
        Private _generation As Long

        Private _disposed As Boolean

        Public Sub New(store As IndexStore)
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            _store = store
        End Sub

        ''' <summary>
        ''' 前の検索を取り消し、新しい検索を始める。
        ''' - project は、検索と同じ読み取りのロックの中で、スレッドプールのスレッドから呼ぶ。結果を表示用の形にする（項目の番号はロックの外へ
        '''   持ち越さない。<see cref="SearchHit.EntryIndex"/>）。UI のコントロールには触らない。
        ''' - 取り消されたら（次の検索を始めた、<see cref="Cancel"/> を呼んだ）、Task は取り消し済みになる（Await すると TaskCanceledException）。
        '''   検索の例外（まだ扱えない語、索引が使えないなど）は Task に入る。
        ''' - 受け取ったら、<see cref="IsCurrent"/> で今の検索か確かめてから使う。
        ''' </summary>
        ''' <exception cref="ObjectDisposedException">破棄した後。</exception>
        Public Function Start(Of T)(query As SearchQuery, options As SearchOptions, project As Func(Of NameIndex, NameSearchResult, T)) As Task(Of T)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If project Is Nothing Then Throw New ArgumentNullException(NameOf(project))
            Dim source As New CancellationTokenSource()
            Dim generation As Long
            SyncLock _gate
                If _disposed Then
                    source.Dispose()
                    Throw New ObjectDisposedException(NameOf(NameSearchRunner))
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
                        Dim projected As T = _store.Read(
                            Function(index As NameIndex) As T
                                Dim result As NameSearchResult = NameSearcher.Search(index, query, options, token)
                                token.ThrowIfCancellationRequested()
                                Return project(index, result)
                            End Function)
                        ' 表示用の形にしている間に取り消されたら、結果は返さない
                        token.ThrowIfCancellationRequested()
                        Return projected
                    Finally
                        SyncLock _gate
                            If _current Is source Then _current = Nothing
                            source.Dispose()
                        End SyncLock
                    End Try
                End Function, token)
            SyncLock _gate
                ' ほかのスレッドから次の検索を始めていたら、こちらは今の検索ではない
                If _generation = generation Then _latest = started
            End SyncLock
            Return started
        End Function

        ''' <summary>
        ''' task が今の検索（いちばん新しく始め、まだ取り消していないもの）か。結果を返し終えた後でも、次の検索を始めるか <see cref="Cancel"/> を
        ''' 呼ぶまでは True。
        ''' </summary>
        Public Function IsCurrent(task As Task) As Boolean
            If task Is Nothing Then Return False
            SyncLock _gate
                Return task Is _latest
            End SyncLock
        End Function

        ''' <summary>今の検索を取り消す（クエリを消して候補表示に戻るときなど）。検索していなければ何もしない。</summary>
        Public Sub Cancel()
            SyncLock _gate
                _latest = Nothing
                If _current IsNot Nothing Then
                    _current.Cancel()
                    _current = Nothing
                End If
            End SyncLock
        End Sub

        ''' <summary>今の検索を取り消し、以後の検索を受け付けない。</summary>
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
