Imports System.Collections.Concurrent
Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Index

    ''' <summary>ルートの監視を始めた結果（<see cref="RootWatchers.Start"/>）。</summary>
    Public Enum WatchStartResult
        ''' <summary>監視を始めた（すでに監視していた場合も含む）。</summary>
        Started
        ''' <summary>つながっているが、監視を作れなかった（248 文字以上のパス・変更の通知に対応しない共有など）。監視なしで続ける（再スキャンで取り直す。B-IX-04）。</summary>
        StartedWithoutWatching
        ''' <summary>つながっていない（02 §2.7。索引は保持し、再スキャンと変更監視は止める。5 分ごとの確認は M1-56）。</summary>
        Disconnected
        ''' <summary>ドライブはあるが、ルートのフォルダがない（未接続と同じに扱い、設定画面で知らせる）。</summary>
        Missing
    End Enum

    ''' <summary>監視のエラーを扱った結果（<see cref="RootWatchers.HandleErrors"/>）。</summary>
    Public NotInheritable Class WatchErrorOutcome

        ''' <summary>監視が止まっていたので、作り直したルート。</summary>
        Public ReadOnly Property Restarted As New List(Of IndexRoot)()

        ''' <summary>監視が止まり、作り直せなかった（つながっていない・フォルダがない）ルート。未接続として扱う（M1-56）。</summary>
        Public ReadOnly Property Stopped As New List(Of IndexRoot)()

    End Class

    ''' <summary>
    ''' ルートごとの変更監視を受け持つ（04 §4.4、M1-54）。監視を始める・やめる（<see cref="ChangeBatcher"/> への登録も行う）、監視のエラーを扱う。
    '''
    ''' - 監視のエラー（バッファあふれ・切断など。<see cref="ChangeAction.WatchError"/>）を受けたら、そのルートの再スキャンを予約する（取りこぼしが
    '''   あるため。技術検証 T7）。エラーは続けて届くことがあるので、予約はルートごとに 1 つにまとめる（取り出すまで）。
    ''' - 監視が止まっていたら（切断・監視しているフォルダが消えたなど。.NET Framework の FileSystemWatcher は、あふれ以外のエラーで止まる）、
    '''   接続を確かめて作り直す。作り直せなければ未接続として返す（再スキャンの予約は残し、監視を始め直すまで取り出さない。02 §2.7）。
    ''' - 前の監視から遅れて届いたエラー（作り直した後・やめた後）は扱わない。
    ''' - ルートはパスで突き合わせる（設定を変えて <see cref="IndexRoot"/> が作り直されても、同じルートとして扱う）。
    ''' - 監視を始めるときはフォルダを開く（切断したネットワークでは止まることがある）ので、UI スレッドからは呼ばない。どのスレッドから呼んでもよい。
    ''' </summary>
    Public NotInheritable Class RootWatchers
        Implements IDisposable

        Private ReadOnly _factory As IFileWatcherFactory
        Private ReadOnly _queue As FileChangeQueue
        Private ReadOnly _batcher As ChangeBatcher
        Private ReadOnly _checker As RootConnectionChecker
        Private ReadOnly _log As ILog
        Private ReadOnly _gate As New Object()
        ' ルートのパス（そろえた形） → 今の監視
        Private ReadOnly _watchers As New Dictionary(Of String, IFileWatcher)(StringComparer.OrdinalIgnoreCase)
        ' ルートのパス → 再スキャンの予約（ルートごとに 1 つ）
        Private ReadOnly _rescans As New ConcurrentDictionary(Of String, IndexRoot)(StringComparer.OrdinalIgnoreCase)
        ' ルートのパス → 最後に再スキャンを求められた日時（UTC）。最後の取りこぼしから静けさを置くため
        Private ReadOnly _lastRequested As New ConcurrentDictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        ' 最初に再スキャンを求められた日時（取り出すまで）。静けさを待ち続けて、再スキャンがいつまでも始まらないことのないよう、上限を決める
        Private ReadOnly _firstRequested As New ConcurrentDictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _quietPeriod As TimeSpan

        ''' <summary>取りこぼしが続いても、最初の予約からこの時間がたてば、静けさにかかわらず取り出す。</summary>
        Public Shared ReadOnly MaxQuietDelay As TimeSpan = TimeSpan.FromMinutes(5)
        Private ReadOnly _clock As Func(Of DateTime)
        Private _disposed As Boolean
        ' 監視を ON にしているのに作れず、監視なしで続けているルートのパス（_gate で守る。B-IX-04）
        Private ReadOnly _unwatched As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>取りこぼしによる再スキャンの前に置く静けさの既定（最後の取りこぼしから）。B-IX-13。</summary>
        Public Shared ReadOnly DefaultQuietPeriod As TimeSpan = TimeSpan.FromSeconds(30)

        ''' <param name="quietPeriod">最後の取りこぼし（<see cref="RequestRescan"/>）からこの時間たつまで、再スキャンを取り出させない（続けて起きる間は取り直さない）。省略すると待たない。</param>
        ''' <param name="clock">今の日時（UTC）。省略すると <see cref="DateTime.UtcNow"/>。</param>
        Public Sub New(factory As IFileWatcherFactory, queue As FileChangeQueue, batcher As ChangeBatcher, checker As RootConnectionChecker, Optional log As ILog = Nothing,
                       Optional quietPeriod As TimeSpan? = Nothing, Optional clock As Func(Of DateTime) = Nothing)
            _quietPeriod = If(quietPeriod, TimeSpan.Zero)
            _clock = If(clock, Function() DateTime.UtcNow)
            If factory Is Nothing Then Throw New ArgumentNullException(NameOf(factory))
            If queue Is Nothing Then Throw New ArgumentNullException(NameOf(queue))
            If batcher Is Nothing Then Throw New ArgumentNullException(NameOf(batcher))
            If checker Is Nothing Then Throw New ArgumentNullException(NameOf(checker))
            _factory = factory
            _queue = queue
            _batcher = batcher
            _checker = checker
            _log = If(log, DirectCast(NullLog.Instance, ILog))
        End Sub

        ''' <summary>root を監視しているか（止まった監視は数えない。止まったことはエラーで届き、<see cref="HandleErrors"/> が作り直す）。</summary>
        Public Function IsWatching(root As IndexRoot) As Boolean
            Dim watcher As IFileWatcher = Nothing
            SyncLock _gate
                Return _watchers.TryGetValue(KeyOf(root), watcher) AndAlso watcher.IsActive
            End SyncLock
        End Function

        ''' <summary>
        ''' root の監視を始める。先に接続を確かめ（時間を区切る。<see cref="RootConnectionChecker"/>）、つながっていれば監視を作って
        ''' <see cref="ChangeBatcher"/> に登録する。すでに監視していれば何もしない。監視を作れなければ未接続として返す（記録する）。
        ''' </summary>
        Public Function Start(root As IndexRoot, cancellationToken As CancellationToken, Optional quietRetry As Boolean = False) As WatchStartResult
            Dim result As WatchStartResult = StartCore(root, cancellationToken, quietRetry)
            Dim unwatchedKey As String = KeyOf(root)
            SyncLock _gate
                If result = WatchStartResult.StartedWithoutWatching Then
                    _unwatched.Add(unwatchedKey)
                ElseIf result = WatchStartResult.Started Then
                    _unwatched.Remove(unwatchedKey)
                End If
            End SyncLock
            Return result
        End Function

        ''' <summary>監視を ON にしているのに作れず、監視なしで続けているか（方針にかかわらず、期限で再スキャンして取り直す。作り直しは <see cref="Start"/> の quietRetry で試す）。</summary>
        Public Function WatchFailed(root As IndexRoot) As Boolean
            SyncLock _gate
                Return _unwatched.Contains(KeyOf(root))
            End SyncLock
        End Function

        Private Function StartCore(root As IndexRoot, cancellationToken As CancellationToken, quietRetry As Boolean) As WatchStartResult
            Dim key As String = KeyOf(root)
            SyncLock _gate
                If _disposed Then Throw New ObjectDisposedException(NameOf(RootWatchers))
                If _watchers.ContainsKey(key) Then Return WatchStartResult.Started
            End SyncLock
            Dim connection As RootConnectionResult = _checker.Check(key, cancellationToken)
            Select Case connection.State
                Case RootConnectionState.Missing
                    Return WatchStartResult.Missing
                Case RootConnectionState.Disconnected
                    Return WatchStartResult.Disconnected
            End Select
            Dim watcher As IFileWatcher
            Try
                watcher = _factory.Watch(key, _queue)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 確かめた後に切れた・開けない（FileSystemWatcher は理由を区別しない）
                ' 監視を作れないだけで、つながっているなら、未接続にせず監視なしで続ける（索引と再スキャンは使える。B-IX-04）。確かめ直して、切れていたら未接続
                Dim again As RootConnectionResult = _checker.Check(key, cancellationToken)
                Select Case again.State
                    Case RootConnectionState.Connected
                        ' 作り直しの試し（quietRetry）で、また作れなかったときは、警告をくり返さない
                        _log.Write(If(quietRetry, LogLevel.Debug, LogLevel.Warning), "変更監視を始められないので、監視なしで続ける: " & key, ex)
                        Return WatchStartResult.StartedWithoutWatching
                    Case RootConnectionState.Missing
                        Return WatchStartResult.Missing
                End Select
                _log.Write(LogLevel.Warning, "変更監視を始められないので、未接続として扱う: " & key, ex)
                Return WatchStartResult.Disconnected
            End Try
            SyncLock _gate
                If _disposed OrElse _watchers.ContainsKey(key) Then
                    ' 破棄と行き違った・ほかのスレッドが先に始めた
                    watcher.Dispose()
                    If _disposed Then Throw New ObjectDisposedException(NameOf(RootWatchers))
                    Return WatchStartResult.Started
                End If
                _watchers.Add(key, watcher)
                _batcher.Register(watcher, root)
                ' 作ってから登録するまでに止まったなら、そのエラーは ChangeBatcher が捨てている（登録していない止まった監視）ので、ここで扱う
                If watcher.IsActive Then Return WatchStartResult.Started
                _watchers.Remove(key)
                _batcher.Unregister(watcher)
            End SyncLock
            watcher.Dispose()
            _log.Write(LogLevel.Warning, "変更監視が始めた直後に止まったので、未接続として扱う: " & key)
            RequestRescan(root)
            Return WatchStartResult.Disconnected
        End Function

        ''' <summary>root の監視をやめる（登録を外してから破棄する）。監視していなければ何もしない。再スキャンの予約は残す。</summary>
        Public Sub [Stop](root As IndexRoot)
            Dim key As String = KeyOf(root)
            Dim watcher As IFileWatcher = Nothing
            SyncLock _gate
                If Not _watchers.TryGetValue(key, watcher) Then Return
                _watchers.Remove(key)
                _batcher.Unregister(watcher)
            End SyncLock
            watcher.Dispose()
        End Sub

        ''' <summary>root の再スキャンを予約する（予約はルートごとに 1 つ。すでにあれば、新しい root〔設定を変えた後のもの〕に置き換える）。</summary>
        Public Sub RequestRescan(root As IndexRoot)
            Dim key As String = KeyOf(root)
            _rescans.AddOrUpdate(key, root, Function(existingKey, existing) root)
            _lastRequested(key) = _clock.Invoke()
            _firstRequested.TryAdd(key, _lastRequested(key))
        End Sub

        ''' <summary>
        ''' 予約された再スキャンを取り出す（取り出したものは消える）。監視していないルート（未接続など）の予約は、監視を始め直すまで残す。
        ''' </summary>
        Public Function TakeRescanRequests() As List(Of IndexRoot)
            Dim taken As New List(Of IndexRoot)()
            SyncLock _gate
                For Each key As String In _rescans.Keys.ToList()
                    Dim watcher As IFileWatcher = Nothing
                    ' 監視していないルート（未接続）の予約は残す。監視を作れず、監視なしで続けているルートは取り出す（B-IX-04）
                    If Not (_unwatched.Contains(key) OrElse (_watchers.TryGetValue(key, watcher) AndAlso watcher.IsActive)) Then Continue For
                    ' 取りこぼしが続いている間は、取り出さない（最後の取りこぼしから静けさを置く。B-IX-13。上限は後の変更で足す）
                    Dim last As DateTime
                    Dim first As DateTime
                    Dim now As DateTime = _clock.Invoke()
                    Dim tooLong As Boolean = _firstRequested.TryGetValue(key, first) AndAlso now - first >= MaxQuietDelay
                    If Not tooLong AndAlso _quietPeriod > TimeSpan.Zero AndAlso _lastRequested.TryGetValue(key, last) AndAlso now - last < _quietPeriod Then Continue For
                    Dim root As IndexRoot = Nothing
                    If _rescans.TryRemove(key, root) Then
                        taken.Add(root)
                        _lastRequested.TryRemove(key, last)
                        _firstRequested.TryRemove(key, first)
                    End If
                Next
            End SyncLock
            Return taken
        End Function

        ''' <summary>
        ''' roots（今の設定の有効なルート）にないルートの再スキャンの予約を捨て、あるものは新しい <see cref="IndexRoot"/> に置き換える
        ''' （設定を変えたとき。外したルートの予約が残り続けないように）。
        ''' </summary>
        Public Sub PruneRescans(roots As IEnumerable(Of IndexRoot))
            If roots Is Nothing Then Throw New ArgumentNullException(NameOf(roots))
            Dim current As New Dictionary(Of String, IndexRoot)(StringComparer.OrdinalIgnoreCase)
            For Each root As IndexRoot In roots
                Dim key As String = RootPath.Normalize(root.Path)
                If key IsNot Nothing AndAlso Not current.ContainsKey(key) Then current.Add(key, root)
            Next
            For Each key As String In _rescans.Keys.ToList()
                Dim root As IndexRoot = Nothing
                If current.TryGetValue(key, root) Then
                    _rescans(key) = root
                Else
                    Dim removed As IndexRoot = Nothing
                    _rescans.TryRemove(key, removed)
                End If
            Next
        End Sub

        ''' <summary>
        ''' 監視のエラー（<see cref="ChangeApplyResult.Errors"/>）を扱う。今の監視からのエラーなら、そのルートの再スキャンを予約し、監視が止まって
        ''' いれば作り直す（接続を確かめるので、最大で接続確認の時間だけ待つ）。
        ''' </summary>
        Public Function HandleErrors(errors As IEnumerable(Of PendingChange), cancellationToken As CancellationToken) As WatchErrorOutcome
            If errors Is Nothing Then Throw New ArgumentNullException(NameOf(errors))
            Dim outcome As New WatchErrorOutcome()
            For Each change As PendingChange In errors
                If change.Action <> ChangeAction.WatchError Then Continue For
                Dim key As String = KeyOf(change.Root)
                Dim current As IFileWatcher = Nothing
                SyncLock _gate
                    ' 破棄した後（アプリの終了中）は扱わない
                    If _disposed Then Return outcome
                    If Not _watchers.TryGetValue(key, current) Then Continue For
                End SyncLock
                ' 前の監視から遅れて届いたエラー（作り直した後など）は扱わない
                If current IsNot change.Source Then Continue For
                RequestRescan(change.Root)
                If change.Source.IsActive Then
                    _log.Write(LogLevel.Info, "変更監視で取りこぼしがあったので、再スキャンを予約した: " & key, change.Failure)
                    Continue For
                End If
                ' 監視が止まった（切断・監視しているフォルダが消えたなど）。接続を確かめて作り直す
                _log.Write(LogLevel.Warning, "変更監視が止まったので、作り直す: " & key, change.Failure)
                [Stop](change.Root)
                Dim started As WatchStartResult
                Try
                    started = Start(change.Root, cancellationToken)
                Catch ex As ObjectDisposedException
                    ' 作り直している間に破棄された（アプリの終了中）
                    Return outcome
                End Try
                If started = WatchStartResult.Started Then
                    outcome.Restarted.Add(change.Root)
                ElseIf started <> WatchStartResult.StartedWithoutWatching Then
                    outcome.Stopped.Add(change.Root)
                End If
            Next
            Return outcome
        End Function

        ''' <summary>すべての監視をやめ、再スキャンの予約を捨てる。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            Dim watchers As List(Of IFileWatcher)
            SyncLock _gate
                If _disposed Then Return
                _disposed = True
                watchers = _watchers.Values.ToList()
                For Each watcher As IFileWatcher In watchers
                    _batcher.Unregister(watcher)
                Next
                _watchers.Clear()
                _rescans.Clear()
            End SyncLock
            For Each watcher As IFileWatcher In watchers
                watcher.Dispose()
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
