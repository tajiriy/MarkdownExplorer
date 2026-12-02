Imports System.Collections.Concurrent
Imports System.IO
Imports System.Threading

''' <summary>
''' 04 §4.4 の変更監視を、索引への反映を除いて再現する（T7）。
''' ルートごとの FileSystemWatcher のイベントをキューに入れ、200ms ごとにまとめて取り出し、同じ項目の連続イベントを統合し、
''' 除外ルール（簡略版）に該当するものを捨て、作成・変更は実在と属性を確かめる。件数と時間を数える。
''' </summary>
Friend NotInheritable Class WatchSession
    Implements IDisposable

    Friend Enum EventKind
        Created
        Changed
        Deleted
        Renamed
    End Enum

    Private Structure QueuedEvent
        Friend Kind As EventKind
        Friend FullPath As String
        Friend OldFullPath As String
    End Structure

    Private ReadOnly _watchers As New List(Of FileSystemWatcher)()
    Private ReadOnly _queue As New ConcurrentQueue(Of QueuedEvent)()
    Private ReadOnly _cancel As New CancellationTokenSource()
    Private ReadOnly _batchTask As Task
    Private ReadOnly _excluded As ExclusionRules
    Private ReadOnly _folderCounts As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _folderLock As New Object()

    ' イベントの数（FileSystemWatcher のスレッドから Interlocked で数える）
    Private _created As Long
    Private _changed As Long
    Private _deleted As Long
    Private _renamed As Long
    Private _errors As Long
    ' まとめて処理した結果（バッチのスレッドだけが書く）
    Private _batches As Long
    Private _drained As Long
    Private _coalesced As Long
    Private _excludedCount As Long
    Private _checked As Long
    Private _missing As Long
    Private _batchTicks As Long
    ' 想定外の例外（項目ごとの失敗と、バッチ全体の失敗）。黙って止まらないように数えて表示する
    Private _failed As Long
    Private _batchFailures As Long
    Private _lastBatchError As String
    ' バッチを処理中なら 1（Drain が、取り出し済みで処理中のものを待つため）
    Private _busy As Integer
    Private ReadOnly _profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)

    ''' <summary>Error イベントを受けたルート（再スキャンの予約。04 §4.4）。</summary>
    Friend ReadOnly RescanRequests As New ConcurrentQueue(Of String)()

    ''' <summary>recordPaths のとき、反映した（作成・変更・名前変更の後の）項目のパス。バッファあふれの確認（M0-31）で、取りこぼしを数えるため。</summary>
    Friend ReadOnly SeenPaths As New ConcurrentDictionary(Of String, Byte)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _recordPaths As Boolean

    ''' <summary>イベントの処理を遅らせる時間（ms）。0 より大きいと、イベントごとに待つ。高い負荷で通知の受け取りが遅れた状態を再現して、バッファをあふれさせる（M0-31）。</summary>
    Friend Property HandlerDelayMilliseconds As Integer

    ''' <summary>excluded が Nothing なら、除外しない。</summary>
    Friend Sub New(roots As IEnumerable(Of String), includeAttributes As Boolean, bufferBytes As Integer, excluded As ExclusionRules, recordPaths As Boolean)
        _excluded = excluded
        _recordPaths = recordPaths
        Dim filter As NotifyFilters = NotifyFilters.FileName Or NotifyFilters.DirectoryName Or NotifyFilters.Size Or NotifyFilters.LastWrite
        If includeAttributes Then filter = filter Or NotifyFilters.Attributes
        For Each root As String In roots
            Dim watcher As New FileSystemWatcher(root) With {
                .IncludeSubdirectories = True,
                .InternalBufferSize = bufferBytes,
                .NotifyFilter = filter}
            AddHandler watcher.Created, Sub(sender, e) Enqueue(EventKind.Created, e.FullPath, Nothing, _created)
            AddHandler watcher.Changed, Sub(sender, e) Enqueue(EventKind.Changed, e.FullPath, Nothing, _changed)
            AddHandler watcher.Deleted, Sub(sender, e) Enqueue(EventKind.Deleted, e.FullPath, Nothing, _deleted)
            AddHandler watcher.Renamed, Sub(sender, e) Enqueue(EventKind.Renamed, e.FullPath, e.OldFullPath, _renamed)
            AddHandler watcher.Error,
                Sub(sender, e)
                    Interlocked.Increment(_errors)
                    RescanRequests.Enqueue(String.Format("{0}（{1}: {2}）", root, e.GetException().GetType().Name, e.GetException().Message))
                End Sub
            watcher.EnableRaisingEvents = True
            _watchers.Add(watcher)
        Next
        _batchTask = Task.Run(AddressOf BatchLoop)
    End Sub

    Private Sub Enqueue(kind As EventKind, fullPath As String, oldFullPath As String, ByRef counter As Long)
        Interlocked.Increment(counter)
        If HandlerDelayMilliseconds > 0 Then Thread.Sleep(HandlerDelayMilliseconds)
        _queue.Enqueue(New QueuedEvent With {.Kind = kind, .FullPath = fullPath, .OldFullPath = oldFullPath})
    End Sub

    ''' <summary>200ms ごとにキューを取り出して処理する（04 §4.4）。</summary>
    Private Sub BatchLoop()
        While Not _cancel.IsCancellationRequested
            Try
                Task.Delay(200, _cancel.Token).Wait()
            Catch ex As AggregateException
                Exit While
            End Try
            Interlocked.Exchange(_busy, 1)
            Try
                ProcessBatch()
            Catch ex As Exception
                ' スパイクの測定が黙って止まらないように、数えて記録し、次のバッチへ進む
                _batchFailures += 1
                _lastBatchError = ex.GetType().Name & ": " & ex.Message
            Finally
                Interlocked.Exchange(_busy, 0)
            End Try
        End While
    End Sub

    Private Sub ProcessBatch()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        ' 同じ項目の連続イベントは、最後の種類にまとめる
        Dim latest As New Dictionary(Of String, EventKind)(StringComparer.OrdinalIgnoreCase)
        Dim item As New QueuedEvent()
        Dim drained As Integer = 0
        While _queue.TryDequeue(item)
            drained += 1
            If item.Kind = EventKind.Renamed AndAlso item.OldFullPath IsNot Nothing Then latest(item.OldFullPath) = EventKind.Deleted
            latest(item.FullPath) = If(item.Kind = EventKind.Renamed, EventKind.Created, item.Kind)
        End While
        If drained = 0 Then Return
        _batches += 1
        _drained += drained
        _coalesced += latest.Count
        For Each pair As KeyValuePair(Of String, EventKind) In latest
            If _excluded IsNot Nothing AndAlso _excluded.IsExcluded(pair.Key) Then
                _excludedCount += 1
                Continue For
            End If
            CountFolder(pair.Key)
            If pair.Value = EventKind.Deleted Then
                If _recordPaths Then
                    Dim removed As Byte
                    SeenPaths.TryRemove(pair.Key, removed)
                End If
                Continue For
            End If
            If _recordPaths Then SeenPaths(pair.Key) = 0
            ' 作成・変更は、実在と属性を確かめてから反映する（04 §4.4）
            _checked += 1
            Try
                File.GetAttributes(pair.Key)
            Catch ex As FileNotFoundException
                _missing += 1
            Catch ex As DirectoryNotFoundException
                _missing += 1
            Catch ex As UnauthorizedAccessException
                _missing += 1
            Catch ex As IOException
                _missing += 1
            Catch ex As ArgumentException
                _failed += 1
            Catch ex As NotSupportedException
                _failed += 1
            End Try
        Next
        _batchTicks += watch.ElapsedTicks
    End Sub

    ''' <summary>イベントの多いフォルダを知るため、除外の後に残った項目を、ルートから 4 階層までのフォルダで数える。</summary>
    Private Sub CountFolder(path As String)
        Dim parts As String() = path.Split(IO.Path.DirectorySeparatorChar)
        Dim key As String = String.Join("\", parts.Take(Math.Min(parts.Length - 1, 5)))
        If key.StartsWith(_profile, StringComparison.OrdinalIgnoreCase) Then key = "%USERPROFILE%" & key.Substring(_profile.Length)
        SyncLock _folderLock
            Dim count As Integer = 0
            _folderCounts.TryGetValue(key, count)
            _folderCounts(key) = count + 1
        End SyncLock
    End Sub

    Friend Function Describe() As String
        Return String.Format(
            "イベント {0:N0}（作成 {1:N0}、変更 {2:N0}、削除 {3:N0}、名前変更 {4:N0}、Error {5:N0}）、まとめた後 {6:N0}（除外 {7:N0}、確かめた {8:N0}、見つからない {9:N0}）、バッチ {10:N0} 回・合計 {11:F0} ms",
            _created + _changed + _deleted + _renamed, _created, _changed, _deleted, _renamed, _errors,
            _coalesced, _excludedCount, _checked, _missing, _batches, _batchTicks * 1000.0 / Stopwatch.Frequency) &
            If(_failed + _batchFailures > 0, String.Format("、失敗 {0:N0}（バッチ {1:N0}。最後: {2}）", _failed, _batchFailures, _lastBatchError), "")
    End Function

    Friend ReadOnly Property ErrorCount As Long
        Get
            Return Interlocked.Read(_errors)
        End Get
    End Property

    Friend ReadOnly Property TotalEvents As Long
        Get
            Return Interlocked.Read(_created) + Interlocked.Read(_changed) + Interlocked.Read(_deleted) + Interlocked.Read(_renamed)
        End Get
    End Property

    Friend Function TopFolders(count As Integer) As List(Of KeyValuePair(Of String, Integer))
        SyncLock _folderLock
            Return _folderCounts.OrderByDescending(Function(pair) pair.Value).Take(count).ToList()
        End SyncLock
    End Function

    ''' <summary>
    ''' 届いたイベントを処理し終えるまで待つ（最大 60 秒）。FileSystemWatcher からの通知は遅れて届くことがあるので、
    ''' キューが空でバッチも処理中でない状態が 2 回続く（500ms 空ける）まで待つ。
    ''' </summary>
    Friend Sub Drain()
        Dim idle As Integer = 0
        Dim watch As Stopwatch = Stopwatch.StartNew()
        While idle < 2 AndAlso watch.ElapsedMilliseconds < 60000
            Thread.Sleep(500)
            idle = If(_queue.IsEmpty AndAlso Volatile.Read(_busy) = 0, idle + 1, 0)
        End While
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each watcher As FileSystemWatcher In _watchers
            watcher.EnableRaisingEvents = False
            watcher.Dispose()
        Next
        _cancel.Cancel()
        _batchTask.Wait()
        _cancel.Dispose()
    End Sub

End Class
