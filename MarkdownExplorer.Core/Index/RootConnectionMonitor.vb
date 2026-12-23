Imports System.Threading
Imports MarkdownExplorer.Core.Logging

Namespace Index

    ''' <summary>接続に戻ったルート（<see cref="RootConnectionMonitor.CheckNow"/>）。</summary>
    Public NotInheritable Class ReconnectedRoot

        Friend Sub New(root As IndexRoot, watching As Boolean, rescanDue As Boolean)
            Me.Root = root
            Me.Watching = watching
            Me.RescanDue = rescanDue
        End Sub

        Public ReadOnly Property Root As IndexRoot

        ''' <summary>変更監視を再開した（変更監視が OFF のルートでは False）。</summary>
        Public ReadOnly Property Watching As Boolean

        ''' <summary>再スキャン方針の期限が来ている（<see cref="RescanScheduler.IsDue"/>。呼び出し側が再スキャンする）。</summary>
        Public ReadOnly Property RescanDue As Boolean

    End Class

    ''' <summary>ルートの接続状態が変わった（<see cref="RootConnectionMonitor.StateChanged"/>）。</summary>
    Public NotInheritable Class RootStateChangedEventArgs
        Inherits EventArgs

        Friend Sub New(root As IndexRoot, state As RootConnectionState)
            Me.Root = root
            Me.State = state
        End Sub

        Public ReadOnly Property Root As IndexRoot
        Public ReadOnly Property State As RootConnectionState

    End Class

    ''' <summary>
    ''' ルートの接続状態を持ち、未接続のルートを定期的に（既定 5 分ごと）確かめる（02 §2.7、M1-56）。
    '''
    ''' - 未接続・フォルダがないことは、呼び出し側が知らせる（<see cref="MarkUnavailable"/>。起動時の接続確認・監視を始められなかった・スキャンの
    '''   時間切れ・監視が止まって作り直せなかった〔<see cref="WatchErrorOutcome.Stopped"/>〕）。知らせていないルートは、つながっているとみなす。
    ''' - 確かめるのは未接続のルートだけ（<see cref="RootConnectionChecker"/>。1 つにつき最大 5 秒）。つながったら、変更監視が ON のルートは監視を
    '''   再開し（<see cref="RootWatchers.Start"/>）、再スキャン方針の期限が来ているか（<see cref="RescanScheduler.IsDue"/>）を添えて知らせる
    '''   （接続に戻っただけでは再スキャンしない。止まる前に予約された再スキャンは、<see cref="RootWatchers.TakeRescanRequests"/> で取り出せる）。
    ''' - 状態が変わったときだけ記録し、<see cref="StateChanged"/> を起こす（検索結果のグレー表示・ステータスバー。M1-61・M1-90）。
    ''' - ルートはパスで突き合わせる。どのスレッドから呼んでもよい（イベントは、状態を変えたスレッドから起こす）。
    ''' </summary>
    Public NotInheritable Class RootConnectionMonitor
        Implements IDisposable

        ''' <summary>未接続のルートを確かめる間隔の既定（02 §2.7）。</summary>
        Public Shared ReadOnly DefaultInterval As TimeSpan = TimeSpan.FromMinutes(5)

        Private ReadOnly _checker As RootConnectionChecker
        Private ReadOnly _watchers As RootWatchers
        Private ReadOnly _scheduler As RescanScheduler
        Private ReadOnly _onReconnected As Action(Of IReadOnlyList(Of ReconnectedRoot))
        Private ReadOnly _interval As TimeSpan
        Private ReadOnly _log As ILog
        Private ReadOnly _gate As New Object()
        ' ルートのパス（そろえた形） → 未接続のルートとその状態
        Private ReadOnly _unavailable As New Dictionary(Of String, Tuple(Of IndexRoot, RootConnectionState))(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _stopping As New ManualResetEventSlim(False)
        ' 破棄したら、確認の最中でも取り消す（未接続のルートが多いと、確認は 1 つにつき最大 5 秒かかるため）
        Private ReadOnly _cancel As New CancellationTokenSource()
        Private _thread As Thread
        Private _disposed As Integer

        ''' <summary>
        ''' onReconnected は、定期の確認で接続に戻ったルートがあれば、確認のスレッドから呼ぶ（呼び出し側が、期限の来たものを再スキャンする）。
        ''' </summary>
        Public Sub New(checker As RootConnectionChecker, watchers As RootWatchers, scheduler As RescanScheduler,
                       onReconnected As Action(Of IReadOnlyList(Of ReconnectedRoot)), Optional interval As TimeSpan? = Nothing, Optional log As ILog = Nothing)
            If checker Is Nothing Then Throw New ArgumentNullException(NameOf(checker))
            If watchers Is Nothing Then Throw New ArgumentNullException(NameOf(watchers))
            If scheduler Is Nothing Then Throw New ArgumentNullException(NameOf(scheduler))
            If onReconnected Is Nothing Then Throw New ArgumentNullException(NameOf(onReconnected))
            Dim span As TimeSpan = If(interval, DefaultInterval)
            If span <= TimeSpan.Zero OrElse span.TotalMilliseconds > Integer.MaxValue Then Throw New ArgumentOutOfRangeException(NameOf(interval))
            _checker = checker
            _watchers = watchers
            _scheduler = scheduler
            _onReconnected = onReconnected
            _interval = If(interval, DefaultInterval)
            _log = If(log, DirectCast(NullLog.Instance, ILog))
        End Sub

        ''' <summary>
        ''' 状態が変わった（未接続になった・フォルダがない・つながった）。状態を変えたスレッドから起こすので、別々のスレッドで続けて変わると、
        ''' 届く順が変わった順と逆になることがある（最新の状態は <see cref="StateOf"/> で取る）。
        ''' </summary>
        Public Event StateChanged As EventHandler(Of RootStateChangedEventArgs)

        ''' <summary>root の接続状態（知らされていなければ Connected）。</summary>
        Public Function StateOf(root As IndexRoot) As RootConnectionState
            SyncLock _gate
                Dim entry As Tuple(Of IndexRoot, RootConnectionState) = Nothing
                If _unavailable.TryGetValue(KeyOf(root), entry) Then Return entry.Item2
                Return RootConnectionState.Connected
            End SyncLock
        End Function

        ''' <summary>未接続のルート（確かめる対象）。</summary>
        Public Function UnavailableRoots() As List(Of IndexRoot)
            SyncLock _gate
                Return _unavailable.Values.Select(Function(entry) entry.Item1).ToList()
            End SyncLock
        End Function

        ''' <summary>
        ''' root が未接続（Disconnected）か、フォルダがない（Missing）と知らせる。変更監視をやめる（索引は保持する）。状態が変わったら記録する
        ''' （reason は記録用）。Connected を渡したら <see cref="MarkConnected"/> と同じ。
        ''' </summary>
        Public Sub MarkUnavailable(root As IndexRoot, state As RootConnectionState, Optional reason As Exception = Nothing)
            If state = RootConnectionState.Connected Then
                MarkConnected(root)
                Return
            End If
            SetUnavailable(root, state, reason, expected:=Nothing)
        End Sub

        ''' <summary>
        ''' 未接続の記録を書く（expected を渡したら、記録にあるルートが expected と同じ参照のときだけ書き換える。確かめている間に設定の差し替えで
        ''' 外された・覚え直されたルートを、古い設定で記録し直さないため。比べるのと書き換えるのは同じロックの中。M2-00c）。変更監視をやめ、状態が
        ''' 変わったら記録する。
        ''' </summary>
        Private Sub SetUnavailable(root As IndexRoot, state As RootConnectionState, reason As Exception, expected As IndexRoot)
            Dim key As String = KeyOf(root)
            Dim changed As Boolean
            SyncLock _gate
                Dim previous As Tuple(Of IndexRoot, RootConnectionState) = Nothing
                Dim tracked As Boolean = _unavailable.TryGetValue(key, previous)
                If expected IsNot Nothing AndAlso (Not tracked OrElse previous.Item1 IsNot expected) Then Return
                changed = Not tracked OrElse previous.Item2 <> state
                _unavailable(key) = Tuple.Create(root, state)
            End SyncLock
            _watchers.Stop(root)
            If changed Then
                _log.Write(LogLevel.Warning, If(state = RootConnectionState.Missing, "ルートのフォルダがない: ", "ルートが未接続になった: ") & key, reason)
                RaiseStateChanged(root, state)
            End If
        End Sub

        ''' <summary>root がつながっている（スキャンが最後まで終わったときなど）と知らせる。状態が変わったら記録する。</summary>
        Public Sub MarkConnected(root As IndexRoot)
            SetConnected(root, expected:=Nothing)
        End Sub

        ''' <summary>
        ''' 未接続の記録を消す（expected を渡したら、記録にあるルートが expected と同じ参照のときだけ消す。比べるのと消すのは同じロックの中。M2-00c）。
        ''' 消したら True。
        ''' </summary>
        Private Function SetConnected(root As IndexRoot, expected As IndexRoot) As Boolean
            Dim key As String = KeyOf(root)
            Dim changed As Boolean
            SyncLock _gate
                Dim entry As Tuple(Of IndexRoot, RootConnectionState) = Nothing
                If expected IsNot Nothing AndAlso (Not _unavailable.TryGetValue(key, entry) OrElse entry.Item1 IsNot expected) Then Return False
                changed = _unavailable.Remove(key)
            End SyncLock
            If changed Then
                _log.Write(LogLevel.Info, "ルートが接続に戻った: " & key)
                RaiseStateChanged(root, RootConnectionState.Connected)
            End If
            Return changed
        End Function

        ''' <summary>
        ''' 未接続のルートの記録を、新しい設定の root（同じパス）に替える（設定の差し替えで、つながったときに新しい設定で監視を始めるように。状態・記録・
        ''' イベントはそのまま。M1-100）。記録になければ何もしない。
        ''' </summary>
        Public Sub Rebind(root As IndexRoot)
            Dim key As String = KeyOf(root)
            SyncLock _gate
                Dim entry As Tuple(Of IndexRoot, RootConnectionState) = Nothing
                If _unavailable.TryGetValue(key, entry) Then _unavailable(key) = Tuple.Create(root, entry.Item2)
            End SyncLock
        End Sub

        ''' <summary>
        ''' root を忘れる（設定から外したとき。記録もイベントもない）。呼び出し側は、変更監視をやめる前に呼ぶ（確かめている途中のルートの監視を、
        ''' 確かめた側が始めてから外したことに気づいて止めるため。<see cref="CheckOne"/>。M2-00c）。
        ''' </summary>
        Public Sub Forget(root As IndexRoot)
            SyncLock _gate
                _unavailable.Remove(KeyOf(root))
            End SyncLock
        End Sub

        ''' <summary>
        ''' 未接続のルートを今すぐ確かめる（定期の確認から呼ぶ。テストからも呼ぶ）。つながったルートは、変更監視が ON なら監視を再開し、
        ''' 再スキャンの期限を添えて返す。監視を始められなければ（確かめた直後に切れたなど）、未接続のまま。
        ''' </summary>
        Public Function CheckNow(cancellationToken As CancellationToken) As List(Of ReconnectedRoot)
            Dim reconnected As New List(Of ReconnectedRoot)()
            For Each root As IndexRoot In UnavailableRoots()
                cancellationToken.ThrowIfCancellationRequested()
                Try
                    Dim item As ReconnectedRoot = CheckOne(root, cancellationToken)
                    If item IsNot Nothing Then reconnected.Add(item)
                Catch ex As OperationCanceledException When cancellationToken.IsCancellationRequested
                    Throw
                Catch ex As ObjectDisposedException
                    ' 監視の受け持ちが先に破棄された（終了中）
                    Throw
                Catch ex As Exception
                    ' 想定していない失敗。このルートは未接続のまま次の確認で確かめ直し、ほかのルートの確認は続ける
                    _log.Write(LogLevel.Error, "未接続のルートを確かめられなかった: " & root.Path, ex)
                End Try
            Next
            Return reconnected
        End Function

        ''' <summary>
        ''' 1 つのルートを確かめる。つながって監視を再開できたら（変更監視が OFF なら、つながったら）結果を返す。確かめている間（最大 5 秒）に、設定の
        ''' 差し替えでルートが外された・覚え直された（M1-100）ことがあるので、確かめた後は記録にある今のルートで続ける。外されていたら何もしない
        ''' （監視を始めない、未接続と記録し直さない。M2-00c）。監視を始めている間に外された・覚え直されたら、始めた監視を止める。
        ''' </summary>
        Private Function CheckOne(root As IndexRoot, cancellationToken As CancellationToken) As ReconnectedRoot
            Dim key As String = KeyOf(root)
            Dim result As RootConnectionResult = _checker.Check(key, cancellationToken)
            Dim current As IndexRoot = TrackedRoot(key)
            If current Is Nothing Then Return Nothing
            If result.State <> RootConnectionState.Connected Then
                ' 状態が変わったとき（未接続 ⇔ フォルダがない）だけ記録する
                SetUnavailable(current, result.State, result.Failure, expected:=current)
                Return Nothing
            End If
            Dim watching As Boolean = False
            If current.Watch Then
                Dim started As WatchStartResult = _watchers.Start(current, cancellationToken)
                If started <> WatchStartResult.Started AndAlso started <> WatchStartResult.StartedWithoutWatching Then
                    SetUnavailable(current, If(started = WatchStartResult.Missing, RootConnectionState.Missing, RootConnectionState.Disconnected), Nothing, expected:=current)
                    Return Nothing
                End If
                watching = started = WatchStartResult.Started
            End If
            Dim due As Boolean = _scheduler.IsDue(current)
            ' 記録にあるのが確かめたルートのままのときだけ、つながったとする（監視を始めている間に外された・覚え直されたら、始めた監視を止めて、
            ' 次の確認で今のルートで確かめ直す。外したときは、差し替えが記録を外してから監視をやめるので、どちらが先でも監視は残らない）
            If Not SetConnected(current, expected:=current) Then
                If watching Then _watchers.Stop(current)
                Return Nothing
            End If
            Return New ReconnectedRoot(current, watching, due)
        End Function

        ''' <summary>未接続の記録にある、パスが key のルート（なければ Nothing）。</summary>
        Private Function TrackedRoot(key As String) As IndexRoot
            SyncLock _gate
                Dim entry As Tuple(Of IndexRoot, RootConnectionState) = Nothing
                Return If(_unavailable.TryGetValue(key, entry), entry.Item1, Nothing)
            End SyncLock
        End Function

        ''' <summary>定期の確認を始める（専用のスレッド。優先度を下げる）。</summary>
        Public Sub Start()
            If Volatile.Read(_disposed) <> 0 Then Throw New ObjectDisposedException(NameOf(RootConnectionMonitor))
            If _thread IsNot Nothing Then Throw New InvalidOperationException("すでに始めています。")
            _thread = New Thread(AddressOf Run) With {.IsBackground = True, .Name = "MarkdownExplorer.ConnectionMonitor", .Priority = ThreadPriority.BelowNormal}
            _thread.Start()
        End Sub

        Private Sub Run()
            Dim token As CancellationToken = _cancel.Token
            While Not _stopping.Wait(_interval)
                Dim reconnected As List(Of ReconnectedRoot)
                Try
                    reconnected = CheckNow(token)
                Catch ex As OperationCanceledException When token.IsCancellationRequested
                    Exit While
                Catch ex As ObjectDisposedException
                    ' 終了中（監視の受け持ちが先に破棄された）
                    Exit While
                End Try
                If reconnected.Count = 0 OrElse _stopping.IsSet Then Continue While
                Try
                    _onReconnected.Invoke(reconnected)
                Catch ex As Exception
                    ' 受け取った側の失敗（再スキャンの手配など）。記録して、次の確認を続ける
                    _log.Write(LogLevel.Error, "接続に戻ったルートの知らせを受けた側が失敗した", ex)
                End Try
            End While
        End Sub

        ''' <summary>
        ''' 定期の確認をやめ（確認の最中なら取り消し）、確認のスレッドが終わるのを待つ（onReconnected の中から呼んだときは待たない）。
        ''' onReconnected が UI スレッドを同期で待つなら、UI スレッドから呼ばない。
        ''' </summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            _stopping.Set()
            _cancel.Cancel()
            Dim running As Thread = _thread
            If running Is Thread.CurrentThread Then Return
            If running IsNot Nothing Then running.Join()
            _stopping.Dispose()
            _cancel.Dispose()
        End Sub

        Private Sub RaiseStateChanged(root As IndexRoot, state As RootConnectionState)
            Dim handlers As EventHandler(Of RootStateChangedEventArgs) = StateChangedEvent
            If handlers Is Nothing Then Return
            Dim args As New RootStateChangedEventArgs(root, state)
            For Each handler As EventHandler(Of RootStateChangedEventArgs) In handlers.GetInvocationList()
                Try
                    handler(Me, args)
                Catch ex As Exception
                    _log.Write(LogLevel.Error, "ルートの接続状態の知らせを受けた側が失敗した", ex)
                End Try
            Next
        End Sub

        Private Shared Function KeyOf(root As IndexRoot) As String
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            Dim key As String = RootPath.Normalize(root.Path)
            If key Is Nothing Then Throw New ArgumentException("ルートにできるパスではありません: " & root.Path, NameOf(root))
            Return key
        End Function

    End Class

End Namespace
