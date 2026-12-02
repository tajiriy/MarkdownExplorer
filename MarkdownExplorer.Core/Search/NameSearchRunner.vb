Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 名前検索を、バックグラウンドで索引の読み取りのロックの中で走らせる（04 §5、M1-71）。新しい検索を始めると、前の検索を取り消す
    ''' （インクリメンタル検索で、入力のたびに検索し直すため。02 §3.1）。取り消しが間に合えば、その検索は結果を返さない（Task は取り消し済み）。
    ''' 間に合わず結果を返し終えた検索もあるので、受け取る側（UI スレッド）は、結果を使う前に <see cref="IsCurrent"/> で今の検索か確かめる
    ''' （<see cref="Start"/>・<see cref="Cancel"/> と受け取りを同じ UI スレッドで行えば、古いクエリの結果で一覧を上書きしない）。
    '''
    ''' 走査し終えた検索を覚えておき、次の検索が 04 §5 の条件を満たせば、前回のヒットだけを照合し直す（インクリメンタル最適化。M1-81。
    ''' <see cref="PreviousSearch"/>）。走査の途中で取り消された検索は覚えない。前後して終わった検索のどちらを覚えても、それぞれのヒットはそのクエリについて
    ''' そろっているので、次の検索の結果は変わらない。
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

        ''' <summary>走査し終えた、いちばん最近の検索（次の検索で絞り込みに使えなければ Nothing。読み書きは Volatile で）。</summary>
        Private _previous As PreviousSearch

        ''' <summary>前回のヒットだけを照合し直した回数（テスト用）。</summary>
        Private _refinedCount As Integer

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
                                Dim result As NameSearchResult = SearchOrRefine(index, query, options, token)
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
        ''' 前回の検索から絞り込めれば前回のヒットだけを、そうでなければ全件を照合し、走査し終えた検索を次の検索の前回として覚える。
        ''' 読み取りのロックの中で呼ぶ（版は、書き込みのまとまりがロックを放す前に上げるので、ロックの中では変わらない）。
        ''' </summary>
        Private Function SearchOrRefine(index As NameIndex, query As SearchQuery, options As SearchOptions, token As CancellationToken) As NameSearchResult
            Dim version As Long = _store.Version
            Dim previous As PreviousSearch = Volatile.Read(_previous)
            Dim result As NameSearchResult
            If previous IsNot Nothing AndAlso previous.CanRefine(_store, version, index, query, options) Then
                result = NameSearcher.Refine(index, query, options, previous.Hits, token)
                Interlocked.Increment(_refinedCount)
            Else
                result = NameSearcher.Search(index, query, options, token)
            End If
            Dim remembered As PreviousSearch = PreviousSearch.Create(_store, version, index, query, options, result)
            SyncLock _gate
                ' 破棄した後・取り消した後に走り終えた検索は覚えない（Cancel → Reset で放した前回のヒットを、走っていた検索が覚え直さないように）
                If Not _disposed AndAlso Not token.IsCancellationRequested Then Volatile.Write(_previous, remembered)
            End SyncLock
            Return result
        End Function

        ''' <summary>
        ''' 前回の検索を忘れ、前回のヒット（最大で索引の件数 × 8 バイト）を放す（候補表示・フォルダ表示へ移ったとき。04 §5、M1-86）。
        ''' 次の検索は全件を走査する。
        ''' </summary>
        Public Sub Reset()
            Volatile.Write(_previous, Nothing)
        End Sub

        ''' <summary>前回のヒットだけを照合し直した回数（テストで、最適化が働いたかを確かめる）。</summary>
        Friend ReadOnly Property RefinedCount As Integer
            Get
                Return Volatile.Read(_refinedCount)
            End Get
        End Property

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
                ' 前回のヒット（最大で索引の件数分）を放す
                Volatile.Write(_previous, Nothing)
                If _current IsNot Nothing Then
                    _current.Cancel()
                    _current = Nothing
                End If
            End SyncLock
        End Sub

    End Class

End Namespace
