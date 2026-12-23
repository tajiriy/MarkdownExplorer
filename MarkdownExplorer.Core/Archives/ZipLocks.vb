Imports System.Threading
Imports System.Threading.Tasks

Namespace Archives

    ''' <summary>
    ''' zip のパスごとの、読み書きの待ち合わせ（04 §15。M4-107。ウィンドウをまたいで、プロセスの中だけ。パスの大文字小文字は区別しない）。取り出し・すべて展開は
    ''' 共有（<see cref="EnterReadAsync"/>）、中の書き直し（<c>ZipRewriter</c>）は排他（<see cref="EnterWriteAsync"/>）で取る。取り出し同士は並んで動き、書き直しの
    ''' 間だけ待つ。書き直しを待っている間に来た共有は、その書き直しの後に回す（書き直しを待たせ続けない）。書き直しを終えたら、その間に待った共有を、次の
    ''' 書き直しより先に通す（共有も待たせ続けない）。待つのは取り消せる。返した IDisposable で放す（2 回目からは何もしない）。
    ''' </summary>
    Public NotInheritable Class ZipLocks

        Private ReadOnly _gate As New Object()
        Private ReadOnly _states As New Dictionary(Of String, State)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>zipPath を共有で取る（書き直しの間・書き直しを待っている間は待つ）。取り消したら <see cref="OperationCanceledException"/>。</summary>
        Public Function EnterReadAsync(zipPath As String, token As CancellationToken) As Task(Of IDisposable)
            Return Enter(zipPath, writer:=False, token:=token)
        End Function

        ''' <summary>zipPath を排他で取る（共有・ほかの書き直しがあれば待つ）。取り消したら <see cref="OperationCanceledException"/>。</summary>
        Public Function EnterWriteAsync(zipPath As String, token As CancellationToken) As Task(Of IDisposable)
            Return Enter(zipPath, writer:=True, token:=token)
        End Function

        ''' <summary>待たずに共有で取れるなら取って返す（書き直しの間・書き直しを待っている間は Nothing。ローカルファイル配信は待たない。04 §15）。</summary>
        Public Function TryEnterRead(zipPath As String) As IDisposable
            Dim key As String = KeyOf(zipPath)
            SyncLock _gate
                Dim state As State = StateOf(key)
                If state.Writing OrElse state.WaitingWriters.Count > 0 Then Return Nothing
                state.Readers += 1
                Return New Releaser(Me, key, writer:=False)
            End SyncLock
        End Function

        ''' <summary>zipPath を書き直している・書き直しを待っているか（プレビューの「zip を書き直しています…」。04 §15）。</summary>
        Public Function IsWriting(zipPath As String) As Boolean
            Dim key As String = KeyOf(zipPath)
            SyncLock _gate
                Dim state As State = Nothing
                Return _states.TryGetValue(key, state) AndAlso (state.Writing OrElse state.WaitingWriters.Count > 0)
            End SyncLock
        End Function

        ''' <summary>
        ''' zipPath を読んでいる・書き直している・書き直しを待っているか（書き直しを始めるときに、待たされるかを前もって知らせるため。B-ZP-12）。
        ''' </summary>
        Public Function IsBusy(zipPath As String) As Boolean
            Dim key As String = KeyOf(zipPath)
            SyncLock _gate
                Dim state As State = Nothing
                Return _states.TryGetValue(key, state) AndAlso (state.Readers > 0 OrElse state.Writing OrElse state.WaitingWriters.Count > 0)
            End SyncLock
        End Function

        ''' <summary>覚えている zip の数（使い終えたものは忘れる。テスト用）。</summary>
        Friend ReadOnly Property Count As Integer
            Get
                SyncLock _gate
                    Return _states.Count
                End SyncLock
            End Get
        End Property

        Private Function Enter(zipPath As String, writer As Boolean, token As CancellationToken) As Task(Of IDisposable)
            Dim key As String = KeyOf(zipPath)
            token.ThrowIfCancellationRequested()
            Dim waiter As Waiter
            SyncLock _gate
                Dim state As State = StateOf(key)
                Dim free As Boolean = Not state.Writing AndAlso state.WaitingWriters.Count = 0 AndAlso (Not writer OrElse state.Readers = 0)
                If free Then
                    If writer Then
                        state.Writing = True
                    Else
                        state.Readers += 1
                    End If
                    Return Task.FromResult(Of IDisposable)(New Releaser(Me, key, writer))
                End If
                waiter = New Waiter(Me, key, writer, token)
                waiter.Node = If(writer, state.WaitingWriters, state.WaitingReaders).AddLast(waiter)
            End SyncLock
            If token.CanBeCanceled Then
                ' 取り消しの登録は _gate の外で行う（取り消し済みなら、ここで Cancel が動く）。もう取れた・取り消したなら、登録はすぐ外す
                Dim registration As CancellationTokenRegistration = token.Register(Sub() Cancel(waiter))
                Dim keep As Boolean
                SyncLock _gate
                    keep = waiter.Node IsNot Nothing
                    If keep Then waiter.Registration = registration
                End SyncLock
                If Not keep Then registration.Dispose()
            End If
            Return waiter.Completion.Task
        End Function

        ''' <summary>待っている waiter を取り消す（もう取れていれば何もしない。取れた側が放す）。</summary>
        Private Sub Cancel(waiter As Waiter)
            Dim granted As List(Of CancellationTokenRegistration)
            SyncLock _gate
                If waiter.Node Is Nothing Then Return
                Dim state As State = _states(waiter.Key)
                waiter.Node.List.Remove(waiter.Node)
                waiter.Node = Nothing
                ' 書き直しの待ちがなくなれば、その後ろで待っていた共有・次の書き直しを通す
                granted = GrantWaiting(state, readersFirst:=False)
                RemoveIfIdle(waiter.Key, state)
            End SyncLock
            waiter.Completion.TrySetCanceled(waiter.Token)
            DisposeAll(granted)
        End Sub

        Private Sub Release(key As String, writer As Boolean)
            Dim granted As List(Of CancellationTokenRegistration)
            SyncLock _gate
                Dim state As State = _states(key)
                If writer Then
                    state.Writing = False
                Else
                    state.Readers -= 1
                End If
                granted = GrantWaiting(state, readersFirst:=writer)
                RemoveIfIdle(key, state)
            End SyncLock
            DisposeAll(granted)
        End Sub

        ''' <summary>
        ''' 待っているものを通せるだけ通す（_gate の中で呼ぶ）。待っている共有は、書き直しを待つものがいない・書き直しを終えたところ（readersFirst）なら、すべて通す。
        ''' そうでなく、共有も書き直しもなければ、先頭の書き直しを通す。通したものの取り消しの登録を返す（_gate の外で外す。外すと取り消しの処理の終わりを待つため）。
        ''' </summary>
        Private Shared Function GrantWaiting(state As State, readersFirst As Boolean) As List(Of CancellationTokenRegistration)
            Dim granted As New List(Of CancellationTokenRegistration)()
            If state.Writing Then Return granted
            If state.WaitingReaders.Count > 0 AndAlso (state.WaitingWriters.Count = 0 OrElse readersFirst) Then
                While state.WaitingReaders.Count > 0
                    Dim waiter As Waiter = state.WaitingReaders.First.Value
                    state.WaitingReaders.RemoveFirst()
                    waiter.Node = Nothing
                    state.Readers += 1
                    granted.Add(waiter.Registration)
                    waiter.Grant()
                End While
                Return granted
            End If
            If state.Readers = 0 AndAlso state.WaitingWriters.Count > 0 Then
                Dim waiter As Waiter = state.WaitingWriters.First.Value
                state.WaitingWriters.RemoveFirst()
                waiter.Node = Nothing
                state.Writing = True
                granted.Add(waiter.Registration)
                waiter.Grant()
            End If
            Return granted
        End Function

        Private Shared Sub DisposeAll(registrations As List(Of CancellationTokenRegistration))
            For Each registration As CancellationTokenRegistration In registrations
                registration.Dispose()
            Next
        End Sub

        Private Function StateOf(key As String) As State
            Dim state As State = Nothing
            If Not _states.TryGetValue(key, state) Then
                state = New State()
                _states.Add(key, state)
            End If
            Return state
        End Function

        Private Sub RemoveIfIdle(key As String, state As State)
            If Not state.Writing AndAlso state.Readers = 0 AndAlso state.WaitingReaders.Count = 0 AndAlso state.WaitingWriters.Count = 0 Then _states.Remove(key)
        End Sub

        Private Shared Function KeyOf(zipPath As String) As String
            If String.IsNullOrEmpty(zipPath) Then Throw New ArgumentException("zip のパスが空です。", NameOf(zipPath))
            Return zipPath.TrimEnd("\"c)
        End Function

        ''' <summary>1 つの zip の待ち合わせの状態（_gate の中で読み書きする）。</summary>
        Private NotInheritable Class State
            Public Property Readers As Integer
            Public Property Writing As Boolean
            Public ReadOnly Property WaitingReaders As New LinkedList(Of Waiter)()
            Public ReadOnly Property WaitingWriters As New LinkedList(Of Waiter)()
        End Class

        ''' <summary>待っている 1 つの取り手（Node・Registration は _gate の中で読み書きする）。</summary>
        Private NotInheritable Class Waiter

            Private ReadOnly _owner As ZipLocks

            Public Sub New(owner As ZipLocks, key As String, isWriter As Boolean, token As CancellationToken)
                _owner = owner
                Me.Key = key
                Me.IsWriter = isWriter
                Me.Token = token
            End Sub

            Public ReadOnly Property Key As String
            Public ReadOnly Property IsWriter As Boolean
            Public ReadOnly Property Token As CancellationToken
            ''' <summary>待ちの列の中の位置（取れた・取り消したら Nothing）。</summary>
            Public Property Node As LinkedListNode(Of Waiter)
            Public Property Registration As CancellationTokenRegistration
            ''' <summary>続きを _gate の外で動かす（取れた側の処理を、放す側のロックの中で動かさない）。</summary>
            Public ReadOnly Property Completion As New TaskCompletionSource(Of IDisposable)(TaskCreationOptions.RunContinuationsAsynchronously)

            Public Sub Grant()
                Completion.TrySetResult(New Releaser(_owner, Key, IsWriter))
            End Sub

        End Class

        ''' <summary>取ったものを 1 回だけ放す。</summary>
        Private NotInheritable Class Releaser
            Implements IDisposable

            Private ReadOnly _owner As ZipLocks
            Private ReadOnly _key As String
            Private ReadOnly _writer As Boolean
            Private _released As Integer

            Public Sub New(owner As ZipLocks, key As String, writer As Boolean)
                _owner = owner
                _key = key
                _writer = writer
            End Sub

            Public Sub Dispose() Implements IDisposable.Dispose
                If Interlocked.Exchange(_released, 1) = 0 Then _owner.Release(_key, _writer)
            End Sub

        End Class

    End Class

    ''' <summary>
    ''' 関所（場所ごとの読み込みの関所。04 §14）に入る前に取った待ち合わせ（<see cref="ZipLocks"/>）を、関所の中の作業へ渡す（04 §15。M4-108）。作業は
    ''' 使い始めるときに <see cref="TryClaim"/> し（False なら、呼び出し側がもう放したので読まない）、終えたら <see cref="Release"/> する。呼び出し側は関所の
    ''' 結果を受けたら <see cref="Abandon"/> する: 作業が使い始めていなければそこで放し、使い始めていれば作業が終えたときに放す（関所が時間切れで待つのを
    ''' やめても、作業が zip を読んでいる間は放さない）。
    ''' </summary>
    Public NotInheritable Class ZipLockHandoff

        Private Const Waiting As Integer = 0
        Private Const Claimed As Integer = 1
        Private Const Abandoned As Integer = 2

        Private ReadOnly _lease As IDisposable
        Private _state As Integer = Waiting

        Public Sub New(lease As IDisposable)
            If lease Is Nothing Then Throw New ArgumentNullException(NameOf(lease))
            _lease = lease
        End Sub

        ''' <summary>作業が使い始める（呼び出し側がもう放していたら False）。</summary>
        Public Function TryClaim() As Boolean
            Return Interlocked.CompareExchange(_state, Claimed, Waiting) = Waiting
        End Function

        ''' <summary>作業が使い終えた（放す）。</summary>
        Public Sub Release()
            _lease.Dispose()
        End Sub

        ''' <summary>呼び出し側が結果を受けた（作業が使い始めていなければ放す）。</summary>
        Public Sub Abandon()
            If Interlocked.CompareExchange(_state, Abandoned, Waiting) = Waiting Then _lease.Dispose()
        End Sub

    End Class

End Namespace
