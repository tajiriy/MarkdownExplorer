Imports System.Collections.Concurrent
Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings

Namespace Index

    ''' <summary>索引のサービスに渡すもの（OS に依存する部分は本体の Platform の実装を渡す。テストでは偽の実装）。</summary>
    Public NotInheritable Class IndexServiceOptions

        ''' <summary>フォルダの列挙（<see cref="WatchedDirectoryEnumerator"/> で包んで使う）。</summary>
        Public Property Enumerator As IDirectoryEnumerator

        ''' <summary>変更監視の反映で、実物を確かめる読み手。</summary>
        Public Property EntryReader As IFileEntryReader

        ''' <summary>接続確認の読み手。</summary>
        Public Property AttributesReader As IFileAttributesReader

        Public Property WatcherFactory As IFileWatcherFactory

        ''' <summary>スナップショット（<c>index.bin</c>）のパス。</summary>
        Public Property SnapshotPath As String

        ''' <summary>ボリュームの見分け方と並列度（<see cref="ScanCoordinator"/>。Nothing なら既定）。</summary>
        Public Property VolumeOf As Func(Of String, String)
        Public Property ParallelismOf As Func(Of String, Integer)

        ''' <summary>今の日時（UTC。テストで差し替える）。</summary>
        Public Property Clock As Func(Of DateTime)

        ''' <summary>環境変数の展開（テストで差し替える）。</summary>
        Public Property ExpandEnvironment As Func(Of String, String)

        Public Property Log As ILog

        Public Property EnumerationTimeout As TimeSpan = WatchedDirectoryEnumerator.DefaultTimeout
        Public Property ConnectionTimeout As TimeSpan = RootConnectionChecker.DefaultTimeout
        Public Property ChangeInterval As TimeSpan = ChangeBatcher.DefaultInterval
        Public Property ReconnectInterval As TimeSpan = RootConnectionMonitor.DefaultInterval

        ''' <summary>再スキャンの期限を確かめる間隔の上限（時計の変更に備える）。</summary>
        Public Property MaxScheduleWait As TimeSpan = TimeSpan.FromHours(1)

        ''' <summary>スキャンが失敗したルートを、方針の期限で回し直さない時間（確かめるたびに再スキャンしないように）。</summary>
        Public Property FailureBackoff As TimeSpan = TimeSpan.FromHours(1)

        ''' <summary>スナップショットの定期の保存の間隔（変わっていれば保存する。04 §4.5）。</summary>
        Public Property SaveInterval As TimeSpan = TimeSpan.FromMinutes(10)

    End Class

    ''' <summary>開けなかった項目を索引から消そうとした結果（<see cref="IndexService.RemoveIfMissingAsync"/>。02 §2.7、M1-60）。</summary>
    Public Enum MissingItemOutcome
        ''' <summary>見つからず、親フォルダにはアクセスできたので、索引から消した（フォルダなら配下も）。</summary>
        Removed
        ''' <summary>開けなかった理由が「見つからない」ではない（切断・時間切れ・アクセス拒否など）か、確かめ直したらあった。消していない。</summary>
        NotMissing
        ''' <summary>親フォルダにアクセスできない（ない・切断・アクセス拒否・時間切れ）。消していない。</summary>
        ParentUnavailable
        ''' <summary>索引にない（ルートそのもの・索引の外の項目も含む）。</summary>
        NotIndexed
    End Enum

    ''' <summary>閲覧時補正の結果（<see cref="IndexService.CorrectFolderAsync"/>）。</summary>
    Public NotInheritable Class FolderCorrection

        Public Property Added As Integer
        Public Property Updated As Integer

        ''' <summary>削除済みにした項目の数（フォルダの配下を含む）。</summary>
        Public Property Removed As Integer

        ''' <summary>新しく入ったフォルダ（配下をスキャンに回した）。</summary>
        Public ReadOnly Property NewFolders As New List(Of FolderToScan)()

    End Class

    ''' <summary>
    ''' 名前索引のサービス（起動時の流れと、起動中の更新の組み立て。04 §4、M1-57）。
    '''
    ''' 起動時（<see cref="Start"/>。作業のスレッドで行う）:
    ''' <list type="number">
    ''' <item>スナップショットを読み込み、すぐに検索できるようにする（<see cref="Loaded"/>）。ない・捨てたときは空の索引から作り、スキャンの後で書き直す。
    '''   読めなかったときは空の索引で始め、同じファイルへの上書きは急がない（M1-41）。</item>
    ''' <item>ルートの設定のハッシュを比べ、設定から外したルート・無効にしたルートの項目を消す（M1-42）。</item>
    ''' <item>ルートの接続を確かめ（並列に。1 つにつき最大 5 秒）、変更監視が ON のルートは監視を始める。未接続のルートは
    '''   <see cref="RootConnectionMonitor"/> が 5 分ごとに確かめる（02 §2.7）。</item>
    ''' <item>設定が変わったルート・新しいルート・方針の期限が来たルートを（つながっているものだけ）スキャンする（<see cref="ScanCoordinator"/> で並列に）。</item>
    ''' </list>
    ''' 起動中: 変更監視の変更を反映し（<see cref="ChangeBatcher"/>・<see cref="ChangeApplier"/>）、現れたフォルダの配下・監視のエラーで予約した再スキャン・
    ''' 接続に戻ったルート・方針の期限が来たルートを、作業のスレッドで順にスキャンする（同じルートのスキャンを重ねない）。
    ''' スキャンが失敗したルートは、<see cref="IndexServiceOptions.FailureBackoff"/> の間は方針の期限で回し直さない。
    ''' </summary>
    Public NotInheritable Class IndexService
        Implements IDisposable

        Private ReadOnly _options As IndexServiceOptions
        Private ReadOnly _log As ILog
        Private ReadOnly _clock As Func(Of DateTime)
        Private ReadOnly _enumerator As WatchedDirectoryEnumerator
        Private ReadOnly _checker As RootConnectionChecker
        Private ReadOnly _queue As New FileChangeQueue()
        Private ReadOnly _scheduler As RescanScheduler
        Private ReadOnly _cancel As New CancellationTokenSource()
        Private ReadOnly _work As New BlockingCollection(Of WorkItem)()
        Private ReadOnly _gate As New Object()
        ' 作業の列に入れて、まだ始めていない再スキャン（ルートごとに 1 つ）と、走っている再スキャン
        Private ReadOnly _pendingRescans As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _runningRescans As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        ' スキャンが失敗した日時（方針の期限で回し直さない間）
        Private ReadOnly _failedAt As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        ' スナップショットに書くルートの情報・ルートの番号・設定のハッシュ
        Private ReadOnly _snapshotRoots As New Dictionary(Of String, SnapshotRoot)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _rootIds As New Dictionary(Of String, UShort)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _hashes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Private _store As IndexStore
        Private _layout As RootLayout
        Private _rules As RuleSet
        Private _roots As New List(Of IndexRoot)()
        Private _batcher As ChangeBatcher
        Private _applier As ChangeApplier
        Private _watchers As RootWatchers
        Private _monitor As RootConnectionMonitor
        Private _worker As Thread
        Private _timer As Thread
        Private _saver As Thread
        Private _busy As Integer
        Private _disposed As Integer
        ' 保存は 1 本ずつ（定期の保存と終了時の保存が、同じ一時ファイルを書かないように）。前に保存した索引の版（-1 はまだ）
        Private ReadOnly _saveGate As New Object()
        Private _savedVersion As Long = -1
        ' 更新を止めている間に読み込んだスナップショットのルートの情報と状態（止めた状態を外すときに使う。M1-100）
        Private _heldRoots As IReadOnlyList(Of SnapshotRoot)
        Private _heldStatus As SnapshotLoadStatus
        ' 走っている再スキャンの取り消し（設定を差し替えるときに止める）と、差し替えのために取り消したルート（差し替えた後でやり直す）
        Private _rescanCancel As CancellationTokenSource
        Private ReadOnly _cancelledByApply As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        ' 差し替えを待っている数（その間に始まる再スキャンは、古い設定で走らせずに、差し替えた後でやり直す）
        Private _applyPending As Integer
        ' 「次の起動時」を選んだ、設定が変わった・新しいルート（この起動の間はスキャンしない。04 §4.6）
        Private ReadOnly _deferred As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Public Sub New(options As IndexServiceOptions)
            If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
            If options.Enumerator Is Nothing OrElse options.EntryReader Is Nothing OrElse options.AttributesReader Is Nothing OrElse options.WatcherFactory Is Nothing Then
                Throw New ArgumentException("列挙・読み手・監視の作り手を渡します。", NameOf(options))
            End If
            If String.IsNullOrEmpty(options.SnapshotPath) Then Throw New ArgumentException("スナップショットのパスを渡します。", NameOf(options))
            _options = options
            _log = If(options.Log, DirectCast(NullLog.Instance, ILog))
            _clock = If(options.Clock, Function() DateTime.UtcNow)
            _enumerator = New WatchedDirectoryEnumerator(options.Enumerator, options.EnumerationTimeout)
            _checker = New RootConnectionChecker(options.AttributesReader, options.ConnectionTimeout)
            _scheduler = New RescanScheduler(_clock)
        End Sub

        ''' <summary>スナップショットを読み込んで、検索できるようになった（作業のスレッドから起こす）。</summary>
        Public Event Loaded As EventHandler

        ''' <summary>
        ''' 索引の設定を差し替えた（<see cref="ApplySettings"/>。作業のスレッドから起こす）。ウィンドウはサイドバー・ステータスバーを作り直し、検索結果を
        ''' 出していれば検索し直す（04 §4.6）。
        ''' </summary>
        Public Event ConfigurationChanged As EventHandler

        ''' <summary>スキャンの進捗（スキャンのスレッドから起こす。<see cref="ScanCoordinator.Progress"/>）。</summary>
        Public Event Progress As EventHandler(Of ScanProgressEventArgs)

        ''' <summary>
        ''' 状態（<see cref="GetStatus"/>）が変わったかもしれない（読み込み・接続状態・スキャンの進捗・索引の変更。M1-61）。いろいろなスレッドから、
        ''' 続けて起こす（受け取る側は間引き、<see cref="GetStatus"/> も UI スレッドの外で呼ぶ）。
        ''' </summary>
        Public Event StatusChanged As EventHandler

        ' 走っているスキャンの最新の進捗（ルートのパス → 進捗）と、最後に終わったスキャン
        Private ReadOnly _progress As New Dictionary(Of String, ScanProgressEventArgs)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _progressOrder As New List(Of String)()
        Private _lastScan As ScanProgressEventArgs

        ''' <summary>
        ''' 今の状態の写し（ステータスバー。M1-61）。件数は索引の読み取りのロックの中で取るので、UI スレッドからは呼ばない（書き込みが長く続くと待つ）。
        ''' </summary>
        Public Function GetStatus() As IndexStatus
            Dim store As IndexStore = Me.Store
            Dim monitor As RootConnectionMonitor = Connections
            Dim count As Integer = 0
            If store IsNot Nothing Then count = store.Read(Function(index) index.Count - index.DeletedCount)
            Dim roots As List(Of IndexRoot)
            Dim scans As List(Of ScanProgressEventArgs)
            Dim last As ScanProgressEventArgs
            SyncLock _gate
                roots = _roots.ToList()
                scans = _progressOrder.Select(Function(key) _progress(key)).ToList()
                last = _lastScan
            End SyncLock
            Dim watchers As RootWatchers = _watchers
            Dim watching As Integer = If(watchers Is Nothing, 0, roots.Where(Function(root) watchers.IsWatching(root)).Count())
            Dim unavailable As Integer = If(monitor Is Nothing, 0, monitor.UnavailableRoots().Count)
            Return New IndexStatus(store IsNot Nothing, count, roots.Count, watching, unavailable, scans, last, HoldReason)
        End Function

        Private Sub RaiseStatusChanged()
            Dim handlers As EventHandler = StatusChangedEvent
            If handlers Is Nothing Then Return
            For Each handler As EventHandler In handlers.GetInvocationList()
                Try
                    handler(Me, EventArgs.Empty)
                Catch ex As Exception
                    _log.Write(LogLevel.Error, "索引の状態の知らせを受けた側が失敗した", ex)
                End Try
            Next
        End Sub

        ''' <summary>索引（スナップショットを読み込むまでは Nothing）。</summary>
        Public ReadOnly Property Store As IndexStore
            Get
                Return Volatile.Read(_store)
            End Get
        End Property

        ''' <summary>ルートの接続状態（起動の途中までは Nothing）。</summary>
        Public ReadOnly Property Connections As RootConnectionMonitor
            Get
                Return Volatile.Read(_monitor)
            End Get
        End Property

        ''' <summary>
        ''' path が、使えるルートのどれかの中（ルートそのものも）か（利用を記録するパスの表記をそろえるときに使う。07 §1 #71、M1-91）。除外ルールは見ない。
        ''' 起動の流れでルートを決める前は False。どのスレッドから呼んでもよい（このサービスのロックを短く取るだけ。I/O はしない）。
        ''' </summary>
        Public Function IsInsideRoot(path As String) As Boolean
            Dim normalized As String = FolderPath.Normalize(path)
            If normalized Is Nothing Then Return False
            SyncLock _gate
                If _layout Is Nothing Then Return False
                Dim owner As IndexRoot = _layout.OwnerOf(normalized)
                ' 無効にしたルートの範囲は、使えるルートの中ではない（無効にしたサブルートの範囲は、外側のルートも受け持たない）
                Return owner IsNot Nothing AndAlso _layout.Roots.Contains(owner) AndAlso owner.Enabled AndAlso _rootIds.ContainsKey(_layout.PathOf(owner))
            End SyncLock
        End Function

        ''' <summary>
        ''' path が、未接続（ルートのフォルダがないときも）のルートの中（ルートそのものも）か（02 §2.7 の「場所の状態」。サイドバー・候補表示で、その場所の
        ''' 属性を読まずに「未接続」とする。M1-98a）。ルートの外・起動の途中（ルートを決める前・接続を確かめる前）は False。
        ''' どのスレッドから呼んでもよい（このサービスのロックを短く取るだけ。I/O はしない）。
        ''' </summary>
        Public Function IsInUnavailableRoot(path As String) As Boolean
            Dim normalized As String = FolderPath.Normalize(path)
            Dim monitor As RootConnectionMonitor = Connections
            If normalized Is Nothing OrElse monitor Is Nothing Then Return False
            Dim owner As IndexRoot
            SyncLock _gate
                If _layout Is Nothing Then Return False
                owner = _layout.OwnerOf(normalized)
                If owner Is Nothing OrElse Not _layout.Roots.Contains(owner) Then Return False
            End SyncLock
            ' 接続の状態はパスで引く（ロックは重ねない）
            Return monitor.StateOf(owner) <> RootConnectionState.Connected
        End Function

        ''' <summary>
        ''' 未接続（フォルダがないときも）のルートの、索引でのルートの番号（<see cref="NameIndex.GetRootId"/>）。検索結果で、そのルートの項目をグレー表示する
        ''' （02 §2.7、M1-90）。起動の途中（ルートを決める前）は空。どのスレッドから呼んでもよい（索引〔IndexStore〕の読み取りのロックは取らず、
        ''' このサービスのロックを短く取るだけ。I/O はしない）。
        ''' </summary>
        Public Function GetUnavailableRootIds() As HashSet(Of UShort)
            Dim result As New HashSet(Of UShort)()
            Dim monitor As RootConnectionMonitor = Connections
            If monitor Is Nothing Then Return result
            ' 未接続のルートがなければ、すぐ返す（検索のたびに呼ぶので）
            If monitor.UnavailableRoots().Count = 0 Then Return result
            ' 今の並びのルートと番号を写してから、接続の状態を引く（状態はパスで引くので、設定を読み直したルートでもよい。ロックは重ねない）
            Dim roots As New List(Of Tuple(Of IndexRoot, UShort))()
            SyncLock _gate
                If _layout Is Nothing Then Return result
                For Each root As IndexRoot In _layout.Roots
                    Dim rootId As UShort
                    If _rootIds.TryGetValue(_layout.PathOf(root), rootId) Then roots.Add(Tuple.Create(root, rootId))
                Next
            End SyncLock
            For Each root As Tuple(Of IndexRoot, UShort) In roots
                If monitor.StateOf(root.Item1) <> RootConnectionState.Connected Then result.Add(root.Item2)
            Next
            Return result
        End Function

        ''' <summary>
        ''' 索引の更新を止めているわけ（ルートの設定が不確かなとき。04 §4.6、M1-99a）。止めていなければ Nothing。止めている間は、スナップショットを読み込んで
        ''' 検索はできるが、ルートの項目の削除・スキャン・監視・スナップショットの保存・開けなかった項目の削除をしない。
        ''' </summary>
        Public ReadOnly Property HoldReason As String
            Get
                Return Volatile.Read(_holdReason)
            End Get
        End Property

        Private _holdReason As String

        ''' <summary>
        ''' 今のルートごとの状態（設定ウィンドウの状態の列。02 §2.7、03 §3、M1-100a）。パス → 状態。起動の途中・止めている間は空。
        ''' どのスレッドから呼んでもよい（このサービスのロックを短く取るだけ。I/O はしない）。
        ''' </summary>
        Public Function GetRootSummaries() As Dictionary(Of String, RootSummary)
            Dim result As New Dictionary(Of String, RootSummary)(StringComparer.OrdinalIgnoreCase)
            Dim monitor As RootConnectionMonitor = Connections
            If monitor Is Nothing Then Return result
            Dim roots As New List(Of Tuple(Of IndexRoot, String, SnapshotRoot, Boolean, Boolean))()
            SyncLock _gate
                If _layout Is Nothing Then Return result
                For Each root As IndexRoot In _roots
                    Dim key As String = _layout.PathOf(root)
                    Dim snapshot As SnapshotRoot = Nothing
                    _snapshotRoots.TryGetValue(key, snapshot)
                    roots.Add(Tuple.Create(root, key, snapshot, _runningRescans.Contains(key) OrElse _pendingRescans.Contains(key), _deferred.Contains(key)))
                Next
            End SyncLock
            For Each item As Tuple(Of IndexRoot, String, SnapshotRoot, Boolean, Boolean) In roots
                Dim scanned As Boolean = item.Item3 IsNot Nothing AndAlso Not String.IsNullOrEmpty(item.Item3.ConfigHash)
                result(item.Item2) = New RootSummary(item.Item2, monitor.StateOf(item.Item1), If(item.Item3 Is Nothing, 0, item.Item3.EntryCount), scanned, item.Item4, item.Item5)
            Next
            Return result
        End Function

        ''' <summary>読み込んだスナップショットの状態（読み込むまでは Nothing）。</summary>
        Public ReadOnly Property SnapshotStatus As SnapshotLoadStatus?
            Get
                SyncLock _gate
                    Return _snapshotStatus
                End SyncLock
            End Get
        End Property

        Private _snapshotStatus As SnapshotLoadStatus?

        ''' <summary>
        ''' 起動の流れを始める（作業のスレッドで行い、すぐに戻る）。settings はこの時点の写しを使う（索引の設定を変えたときの扱いは設定画面のタスク）。
        ''' holdReason を渡すと、ルートの設定が不確かとして、スナップショットを読み込むだけにし、索引の更新を止める（<see cref="HoldReason"/>。
        ''' 設定ファイルを読めず既定値で起動したときなど、ルートが 0 件の既定値で、索引の全ルートの項目を消さないため。04 §4.6、M1-99a）。
        ''' </summary>
        Public Sub Start(settings As AppSettings, Optional holdReason As String = Nothing)
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            If Volatile.Read(_disposed) <> 0 Then Throw New ObjectDisposedException(NameOf(IndexService))
            If _worker IsNot Nothing Then Throw New InvalidOperationException("すでに始めています。")
            Volatile.Write(_holdReason, holdReason)
            Dim copy As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
            Enqueue(New WorkItem(Sub() Startup(copy)))
            _worker = New Thread(AddressOf WorkLoop) With {.IsBackground = True, .Name = "MarkdownExplorer.IndexService", .Priority = ThreadPriority.BelowNormal}
            _worker.Start()
        End Sub

        ''' <summary>テスト用: 作業の列が空になり、走っている作業もなくなるまで待つ。</summary>
        Friend Function WaitForIdle(timeout As TimeSpan) As Boolean
            Return SpinWait.SpinUntil(Function() Volatile.Read(_busy) = 0, timeout)
        End Function

        ''' <summary>
        ''' 索引の設定（ルート・除外ルール）を差し替える（設定ウィンドウの適用。04 §4.6 の「設定の差し替え」、M1-100）。settings はこの時点の写しを使う。
        ''' 作業のスレッドで順に行い、終わったら <see cref="ConfigurationChanged"/> を起こす。走っている再スキャンは取り消し、差し替えた後でやり直す。
        ''' rescanNow が False（「次の起動時」）なら、設定が変わったルート・新しいルートをスキャンしない（設定のハッシュを空にしておくので、次の起動で
        ''' スキャンする）。外したサブルートの外側は、範囲が欠けないよう必ずスキャンする。更新を止めていれば（<see cref="HoldReason"/>）、止めた状態を外して、
        ''' 起動の流れの 2 以降を行う。
        ''' </summary>
        Public Sub ApplySettings(settings As AppSettings, Optional rescanNow As Boolean = True)
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            If Volatile.Read(_disposed) <> 0 Then Throw New ObjectDisposedException(NameOf(IndexService))
            If _worker Is Nothing Then Throw New InvalidOperationException("まだ始めていません。")
            Dim copy As AppSettings = SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings))
            ' 走っている再スキャンを止める（古い設定のまま最後まで走らせない。止めたルートは、差し替えた後でやり直す）。列で待っている再スキャンは、
            ' 始まるときに差し替えを待っていることを見て、走らせずにやり直しに回る
            Interlocked.Increment(_applyPending)
            Dim running As CancellationTokenSource
            SyncLock _gate
                running = _rescanCancel
            End SyncLock
            If running IsNot Nothing Then
                Try
                    running.Cancel()
                Catch ex As ObjectDisposedException
                    ' ちょうど走り終えた
                End Try
            End If
            Enqueue(New WorkItem(
                Sub()
                    ' 差し替えを始めた（この中で行うスキャンは、新しい設定で走らせる）
                    Interlocked.Decrement(_applyPending)
                    ApplySettingsCore(copy, rescanNow)
                End Sub))
        End Sub

        ''' <summary>
        ''' root を再スキャンする（手動。期限・失敗の間隔によらない。つながっていなければ何もしない）。ルートはパスで突き合わせる
        ''' （設定の別の写しの <see cref="IndexRoot"/> を渡してよい）。
        ''' </summary>
        Public Sub RequestRescan(root As IndexRoot)
            QueueRescans({root}, ignoreBackoff:=True)
        End Sub

        ''' <summary>
        ''' 設定画面の「再スキャン」（02 §2.6、M1-102）: root をすぐに再スキャンする（期限・失敗の間隔によらない）。設定の差し替えで「次の起動時」を
        ''' 選んだルートも、求められたのでスキャンする。つながっていない・更新を止めている間・設定にないルートは何もしない（画面では押せない）。
        ''' ルートはパスで突き合わせる（設定の別の写しを渡してよい）。
        ''' </summary>
        Public Sub RescanNow(root As IndexRoot)
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            Dim key As String = RootPath.Normalize(root.Path)
            Dim monitor As RootConnectionMonitor = Connections
            If key Is Nothing OrElse monitor Is Nothing Then Return
            SyncLock _gate
                If _layout Is Nothing Then Return
                Dim current As IndexRoot = _layout.OwnerOf(key)
                If current Is Nothing OrElse Not String.Equals(_layout.PathOf(current), key, StringComparison.OrdinalIgnoreCase) Then Return
                ' つながっていなければ、延期の印も残す（何もしない）
                If monitor.StateOf(current) <> RootConnectionState.Connected Then Return
                _deferred.Remove(key)
            End SyncLock
            QueueRescans({root}, ignoreBackoff:=True)
        End Sub

        ''' <summary>
        ''' すべて再構築（02 §2.6、M1-102）: つながっているルートの項目を消して、空からスキャンし直す（終わるまで、そのルートの項目は検索に出ない）。
        ''' 未接続のルートの項目は残し、つながったときに方針どおりスキャンする。「次の起動時」を選んだルートもスキャンする。作業のスレッドで行うので、
        ''' 待たずに戻る（走っているスキャンがあれば、その後に始める）。更新を止めている間は何もしない。
        ''' </summary>
        Public Sub RebuildAll()
            Enqueue(New WorkItem(Sub() RebuildAllCore(_cancel.Token)))
        End Sub

        Private Sub RebuildAllCore(token As CancellationToken)
            Dim monitor As RootConnectionMonitor = Connections
            If monitor Is Nothing Then Return
            Dim targets As New List(Of IndexRoot)()
            Dim ids As New Dictionary(Of String, UShort)(StringComparer.OrdinalIgnoreCase)
            Dim kept As Integer = 0
            SyncLock _gate
                If _layout Is Nothing Then Return
                For Each root As IndexRoot In _roots
                    Dim key As String = _layout.PathOf(root)
                    Dim rootId As UShort
                    If Not root.Enabled OrElse Not _rootIds.TryGetValue(key, rootId) Then Continue For
                    If monitor.StateOf(root) <> RootConnectionState.Connected Then
                        kept += 1
                        Continue For
                    End If
                    _deferred.Remove(key)
                    targets.Add(root)
                    ids(key) = rootId
                    ' 終える前に止まった（終了など）ら、次の起動でスキャンし直すよう、設定のハッシュを空にしておく（件数は進捗の見込みに残す）
                    Dim before As SnapshotRoot = Nothing
                    If _snapshotRoots.TryGetValue(key, before) Then
                        _snapshotRoots(key) = New SnapshotRoot(rootId, key, String.Empty, before.LastScanUtc, before.ScanDuration, before.EntryCount)
                    End If
                Next
            End SyncLock
            Dim store As IndexStore = Me.Store
            For Each pair As KeyValuePair(Of String, UShort) In ids
                ' 終了するなら、ここでやめる（消していないルートの項目は残る。ハッシュは空なので、次の起動でスキャンし直す）
                token.ThrowIfCancellationRequested()
                Dim folder As String = pair.Key
                Dim rootId As UShort = pair.Value
                store.Submit(
                    Sub(index)
                        Dim entry As Integer = index.Find(-1, folder)
                        If entry >= 0 AndAlso index.GetRootId(entry) = rootId Then index.Delete(entry)
                    End Sub).GetAwaiter().GetResult()
            Next
            _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "すべて再構築: {0} 個のルートを空からスキャンし直す（未接続の {1} 個は項目を残す）",
                                                    targets.Count, kept))
            RaiseStatusChanged()
            If targets.Count > 0 Then RunRescans(targets, token)
        End Sub

        Private Sub Enqueue(item As WorkItem)
            Interlocked.Increment(_busy)
            Try
                _work.Add(item)
            Catch ex As InvalidOperationException
                ' 破棄した後（終了中）
                Interlocked.Decrement(_busy)
            End Try
        End Sub

        Private Sub WorkLoop()
            Dim token As CancellationToken = _cancel.Token
            Try
                For Each item As WorkItem In _work.GetConsumingEnumerable(token)
                    Try
                        item.Run.Invoke()
                    Catch ex As OperationCanceledException When token.IsCancellationRequested
                        Exit For
                    Catch ex As ObjectDisposedException When token.IsCancellationRequested
                        Exit For
                    Catch ex As Exception
                        _log.Write(LogLevel.Error, "索引の作業が失敗した", ex)
                    Finally
                        Interlocked.Decrement(_busy)
                    End Try
                Next
            Catch ex As OperationCanceledException
                ' 終了中
            End Try
        End Sub

        ''' <summary>起動の流れ（作業のスレッド）。</summary>
        Private Sub Startup(settings As AppSettings)
            Dim token As CancellationToken = _cancel.Token
            Dim normalizer As New TextNormalizer(settings.Search.UnifyKana)

            ' 1. スナップショットを読み込んで、すぐに検索できるようにする
            Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Dim loaded As SnapshotLoadResult = IndexSnapshot.Read(_options.SnapshotPath, normalizer)
            SyncLock _gate
                _snapshotStatus = loaded.Status
            End SyncLock
            Select Case loaded.Status
                Case SnapshotLoadStatus.Loaded
                    _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "索引のスナップショットを読んだ: {0} 件、{1:F0} ms",
                                                            loaded.Index.Count, watch.Elapsed.TotalMilliseconds))
                Case SnapshotLoadStatus.NotFound
                    _log.Write(LogLevel.Info, "索引のスナップショットがないので、空の索引から作る: " & _options.SnapshotPath)
                Case SnapshotLoadStatus.Discarded
                    _log.Write(LogLevel.Warning, "索引のスナップショットを捨てて、空の索引から作り直す（" & loaded.Reason & "）: " & _options.SnapshotPath, loaded.Exception)
                Case Else
                    _log.Write(LogLevel.Error, "索引のスナップショットを読めなかったので、空の索引で始める（上書きは急がない）: " & _options.SnapshotPath, loaded.Exception)
            End Select
            Dim index As NameIndex = If(loaded.Status = SnapshotLoadStatus.Loaded, loaded.Index, New NameIndex(normalizer))
            Dim store As New IndexStore(index, _log)
            ' 読み込んだスナップショットのままなら、保存しなくてよい（読めなかった・なかったときは、変わったものとして扱う）
            If loaded.Status = SnapshotLoadStatus.Loaded Then Interlocked.Exchange(_savedVersion, store.Version)
            Volatile.Write(_store, store)
            RaiseLoaded()
            RaiseStatusChanged()
            If HoldReason IsNot Nothing Then
                ' ルートの設定が不確か。項目を消さず、スキャン・監視・保存もしない（04 §4.6、M1-99a）。止めた状態を外すときのために、ルートの情報を覚えておく
                _log.Write(LogLevel.Warning, "ルートの設定が不確かなので、索引の更新を止める（" & HoldReason & "）")
                _heldRoots = loaded.Roots
                _heldStatus = loaded.Status
                Return
            End If
            ConfigureRoots(settings, loaded.Roots, loaded.Status, token)
        End Sub

        ''' <summary>
        ''' 起動の流れの 2 以降（ルートの設定を比べて外したルートの項目を消し、接続を確かめて監視を始め、スキャンし、定期の保存を始める）。起動時と、
        ''' 止めた状態を外すとき（<see cref="ApplySettings"/>）に、作業のスレッドで行う。
        ''' </summary>
        Private Sub ConfigureRoots(settings As AppSettings, previousRoots As IReadOnlyList(Of SnapshotRoot), loadStatus As SnapshotLoadStatus, token As CancellationToken)
            Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Dim store As IndexStore = Me.Store

            ' 2. ルートの設定を比べ、外したルートの項目を消す
            Dim allRoots As List(Of IndexRoot) = settings.Indexing.Roots.Where(Function(root) root IsNot Nothing).ToList()
            Dim layout As RootLayout = RootLayout.Create(allRoots)
            For Each warning As String In layout.Warnings
                _log.Write(LogLevel.Warning, warning)
            Next
            Dim ruleList As List(Of ExclusionRule) = RulePresets.EffectiveRules(settings.Indexing)
            Dim rules As RuleSet = RuleSet.Compile(ruleList, _options.ExpandEnvironment)
            For Each warning As String In rules.Warnings
                _log.Write(LogLevel.Warning, warning)
            Next
            SyncLock _gate
                _layout = layout
                _rules = rules
            End SyncLock
            Dim changes As RootChanges = RootChanges.Compare(layout, ruleList, If(previousRoots, New List(Of SnapshotRoot)()), _options.ExpandEnvironment)
            For Each removed As SnapshotRoot In changes.Removed
                RemoveRoot(store, removed)
            Next
            Dim states As New List(Of RootState)(changes.Roots)
            SyncLock _gate
                For Each state As RootState In states
                    Dim key As String = layout.PathOf(state.Root)
                    _rootIds(key) = state.RootId
                    _hashes(key) = state.ConfigHash
                    If state.Change = RootChangeKind.Unchanged AndAlso state.Previous IsNot Nothing Then
                        _snapshotRoots(key) = state.Previous
                        _scheduler.Restore(state.Root, state.Previous.LastScanUtc)
                    Else
                        ' スキャンを終えるまでは、設定のハッシュを空にしておく（途中で終わったら、次の起動でも設定が変わったものとしてスキャンする）
                        Dim previous As SnapshotRoot = state.Previous
                        _snapshotRoots(key) = New SnapshotRoot(state.RootId, key, String.Empty, If(previous Is Nothing, DateTime.MinValue, previous.LastScanUtc),
                                                               If(previous Is Nothing, TimeSpan.Zero, previous.ScanDuration), If(previous Is Nothing, 0, previous.EntryCount))
                    End If
                Next
                _roots = states.Select(Function(state) state.Root).ToList()
            End SyncLock

            ' 3. 変更監視・接続の確認の部品を組み立て、接続を確かめて監視を始める
            _applier = New ChangeApplier(store, _options.EntryReader, _log)
            _batcher = New ChangeBatcher(_queue, layout, rules, AddressOf IndexedFolder, AddressOf HandleChanges, _options.ChangeInterval, _log)
            _watchers = New RootWatchers(_options.WatcherFactory, _queue, _batcher, _checker, _log)
            Dim monitor As New RootConnectionMonitor(_checker, _watchers, _scheduler, AddressOf OnReconnected, _options.ReconnectInterval, _log)
            AddHandler monitor.StateChanged, Sub(sender, e) RaiseStatusChanged()
            Volatile.Write(_monitor, monitor)
            CheckConnections(states.Select(Function(state) state.Root).ToList(), token)
            RaiseStatusChanged()

            ' 4. 設定が変わった・新しい・期限が来たルートをスキャンする（つながっているものだけ）。期限の確認・接続の確認のスレッドを始める前に、
            '    列に入れた印を付ける（起動時のスキャンの最中に、同じルートを重ねて予約しないように）
            Dim toScan As List(Of IndexRoot) = states.Where(Function(state) state.Change <> RootChangeKind.Unchanged OrElse _scheduler.IsDue(state.Root)).
                Select(Function(state) state.Root).Where(Function(root) _monitor.StateOf(root) = RootConnectionState.Connected).ToList()
            ' 新しいサブルートをスキャンするなら、外側の木から、その範囲を先に消す（同じ項目を 2 度出さない。04 §4.6）
            For Each state As RootState In states.Where(Function(item) item.Change = RootChangeKind.Added AndAlso toScan.Contains(item.Root))
                RemoveOuterRange(store, layout.PathOf(state.Root), state.RootId)
            Next
            SyncLock _gate
                For Each root As IndexRoot In toScan
                    _pendingRescans.Add(layout.PathOf(root))
                Next
            End SyncLock
            ' 破棄と行き違ったら、スレッドを始めない
            token.ThrowIfCancellationRequested()
            _batcher.Start()
            _monitor.Start()
            _timer = New Thread(AddressOf ScheduleLoop) With {.IsBackground = True, .Name = "MarkdownExplorer.IndexSchedule", .Priority = ThreadPriority.BelowNormal}
            _timer.Start()
            ' 定期の保存を、起動時のスキャンの前に始める（遅い NAS の初回スキャンなどが長くても、10 分ごとに保存する。M1 のレビュー。スキャンの途中の
            ' 保存では、スキャンし終えていないルートの設定のハッシュは空か前のままなので、次の起動で取り直せる。04 §4.5。読めなかったスナップショットも、
            ' ここから先は今の索引で上書きしてよい）
            _saver = New Thread(AddressOf SaveLoop) With {.IsBackground = True, .Name = "MarkdownExplorer.IndexSave", .Priority = ThreadPriority.BelowNormal}
            _saver.Start()
            RunRescans(toScan, token)

            ' 5. スナップショットがなかった・捨てたなら、書き直す（壊れたファイルを毎回確かめて捨てないように）。取り消された（終了中）なら書かない
            token.ThrowIfCancellationRequested()
            If loadStatus = SnapshotLoadStatus.NotFound OrElse loadStatus = SnapshotLoadStatus.Discarded Then SaveSnapshot()
            _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "索引の起動の流れを終えた: {0} 件、{1:F1} 秒",
                                                    store.Read(Function(current) current.Count - current.DeletedCount), watch.Elapsed.TotalSeconds))
        End Sub

        ''' <summary>
        ''' 設定の差し替えの本体（作業のスレッド。04 §4.6 の「設定の差し替え」の順）。止めていれば、止めた状態を外して起動の流れの 2 以降を行う。
        ''' </summary>
        Private Sub ApplySettingsCore(settings As AppSettings, rescanNow As Boolean)
            Dim token As CancellationToken = _cancel.Token
            If HoldReason IsNot Nothing Then
                Dim reason As String = HoldReason
                Volatile.Write(_holdReason, Nothing)
                _log.Write(LogLevel.Info, "索引の更新を止めていたのを外し、設定のルートで始める")
                Try
                    ConfigureRoots(settings, _heldRoots, _heldStatus, token)
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    ' 始められなかった（ルートの番号が足りないなど）。止めた状態に戻す（索引を消したり、保存したりしない）
                    Volatile.Write(_holdReason, reason)
                    _log.Write(LogLevel.Error, "止めていた索引の更新を始められなかった", ex)
                    RaiseStatusChanged()
                    Return
                End Try
                RaiseConfigurationChanged()
                RaiseStatusChanged()
                Return
            End If
            Dim store As IndexStore = Me.Store
            Dim monitor As RootConnectionMonitor = Connections
            If store Is Nothing OrElse monitor Is Nothing OrElse _batcher Is Nothing Then Return

            Dim layout As RootLayout = RootLayout.Create(settings.Indexing.Roots.Where(Function(root) root IsNot Nothing).ToList())
            For Each warning As String In layout.Warnings
                _log.Write(LogLevel.Warning, warning)
            Next
            Dim ruleList As List(Of ExclusionRule) = RulePresets.EffectiveRules(settings.Indexing)
            Dim rules As RuleSet = RuleSet.Compile(ruleList, _options.ExpandEnvironment)
            For Each warning As String In rules.Warnings
                _log.Write(LogLevel.Warning, warning)
            Next
            Dim oldLayout As RootLayout
            Dim oldRoots As List(Of IndexRoot)
            Dim previous As List(Of SnapshotRoot)
            Dim cancelled As List(Of String)
            SyncLock _gate
                oldLayout = _layout
                oldRoots = _roots.ToList()
                previous = _snapshotRoots.Values.ToList()
                cancelled = _cancelledByApply.ToList()
                _cancelledByApply.Clear()
            End SyncLock
            Dim changes As RootChanges = RootChanges.Compare(layout, ruleList, previous, _options.ExpandEnvironment)
            Dim oldByKey As New Dictionary(Of String, IndexRoot)(StringComparer.OrdinalIgnoreCase)
            For Each root As IndexRoot In oldRoots
                oldByKey(oldLayout.PathOf(root)) = root
            Next

            ' 1. 外すルート: 監視をやめ、再スキャンの予約・期限・接続状態を捨てる
            For Each removed As SnapshotRoot In changes.Removed
                Dim old As IndexRoot = Nothing
                If oldByKey.TryGetValue(If(RootPath.Normalize(removed.Path), removed.Path), old) Then
                    _watchers.Stop(old)
                    _scheduler.Forget(old)
                    monitor.Forget(old)
                End If
            Next
            _watchers.PruneRescans(changes.Roots.Select(Function(state) state.Root))
            ' 2. 変更の束ねを、新しい並びとルールにする（外したルートの変更は、これ以降は当てない）
            _batcher.Configure(layout, rules)
            ' 3. 外したルートの項目を消す
            For Each removed As SnapshotRoot In changes.Removed
                RemoveRoot(store, removed)
            Next
            ' 4. 並び・ルール・番号・ハッシュを差し替える（設定が変わった・新しいルートは、スキャンを終えるまでハッシュを空にしておく）
            SyncLock _gate
                _layout = layout
                _rules = rules
                Dim keys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                For Each state As RootState In changes.Roots
                    Dim key As String = layout.PathOf(state.Root)
                    keys.Add(key)
                    _rootIds(key) = state.RootId
                    _hashes(key) = state.ConfigHash
                    If state.Change = RootChangeKind.Unchanged AndAlso state.Previous IsNot Nothing Then
                        _snapshotRoots(key) = state.Previous
                    Else
                        Dim before As SnapshotRoot = state.Previous
                        _snapshotRoots(key) = New SnapshotRoot(state.RootId, key, String.Empty, If(before Is Nothing, DateTime.MinValue, before.LastScanUtc),
                                                               If(before Is Nothing, TimeSpan.Zero, before.ScanDuration), If(before Is Nothing, 0, before.EntryCount))
                    End If
                Next
                For Each key As String In _rootIds.Keys.ToList()
                    If keys.Contains(key) Then Continue For
                    _rootIds.Remove(key)
                    _hashes.Remove(key)
                    _snapshotRoots.Remove(key)
                    _failedAt.Remove(key)
                    _deferred.Remove(key)
                Next
                ' 「次の起動時」なら、設定が変わった・新しいルートを、この起動の間はスキャンしない（方針の期限・接続に戻ったときも）。「今すぐ」なら外す
                For Each state As RootState In changes.Roots.Where(Function(item) item.Change <> RootChangeKind.Unchanged)
                    If rescanNow Then _deferred.Remove(layout.PathOf(state.Root)) Else _deferred.Add(layout.PathOf(state.Root))
                Next
                _roots = changes.Roots.Select(Function(state) state.Root).ToList()
            End SyncLock
            ' 5. 監視: 新しいルートは接続を確かめて監視を始める。監視の ON／OFF が変わったルートは始める・やめる。未接続のルートは、新しい設定で覚え直す
            '    （つながったときに、新しい設定で監視を始めるように）
            Dim toCheck As New List(Of IndexRoot)()
            For Each state As RootState In changes.Roots
                Dim old As IndexRoot = Nothing
                If Not oldByKey.TryGetValue(layout.PathOf(state.Root), old) Then
                    toCheck.Add(state.Root)
                    Continue For
                End If
                Dim connection As RootConnectionState = monitor.StateOf(old)
                If connection <> RootConnectionState.Connected Then
                    monitor.Rebind(state.Root)
                ElseIf old.Watch AndAlso Not state.Root.Watch Then
                    _watchers.Stop(old)
                ElseIf Not old.Watch AndAlso state.Root.Watch Then
                    toCheck.Add(state.Root)
                End If
            Next
            If toCheck.Count > 0 Then CheckConnections(toCheck, token)
            ' 6. 新しいサブルートを今スキャンするなら、外側の木から、その範囲を先に消す（内側をスキャンする間に、同じ項目を 2 度出さない。今スキャンしない
            '    ・つながっていないなら、外側の木を残す〔範囲に穴をあけない〕）
            If rescanNow Then
                For Each state As RootState In changes.Roots.Where(Function(item) item.Change = RootChangeKind.Added)
                    If monitor.StateOf(state.Root) = RootConnectionState.Connected Then RemoveOuterRange(store, layout.PathOf(state.Root), state.RootId)
                Next
            End If
            ' 7. スキャン: 設定が変わった・新しいルート（「次の起動時」なら、しない）、外したサブルートの外側（範囲が欠けないよう必ず）、差し替えのために止めたルート
            Dim toScan As New List(Of IndexRoot)()
            If rescanNow Then toScan.AddRange(changes.Roots.Where(Function(state) state.Change <> RootChangeKind.Unchanged).Select(Function(state) state.Root))
            For Each removed As SnapshotRoot In changes.Removed
                Dim outer As IndexRoot = layout.OwnerOf(If(RootPath.Normalize(removed.Path), removed.Path))
                If outer Is Nothing Then Continue For
                ' 外側は「次の起動時」でもスキャンする（範囲に穴をあけない）
                SyncLock _gate
                    _deferred.Remove(layout.PathOf(outer))
                End SyncLock
                toScan.Add(outer)
            Next
            For Each key As String In cancelled
                Dim root As IndexRoot = layout.OwnerOf(key)
                If root Is Nothing OrElse Not String.Equals(layout.PathOf(root), key, StringComparison.OrdinalIgnoreCase) Then Continue For
                ' 差し替えのために止めた再スキャンは、必ずやり直す（「次の起動時」で延期にしても。すべて再構築で項目を消した後なら、消えたままにしない）
                SyncLock _gate
                    _deferred.Remove(key)
                End SyncLock
                toScan.Add(root)
            Next
            QueueRescans(toScan.Distinct(), ignoreBackoff:=True)
            _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "索引の設定を差し替えた: ルート {0} 個（新しい {1}・変わった {2}・外した {3}）、{4}",
                                                    changes.Roots.Count, changes.Roots.Where(Function(state) state.Change = RootChangeKind.Added).Count(),
                                                    changes.Roots.Where(Function(state) state.Change = RootChangeKind.Changed).Count(), changes.Removed.Count,
                                                    If(rescanNow, "今すぐスキャンする", "次の起動時にスキャンする")))
            RaiseConfigurationChanged()
            RaiseStatusChanged()
        End Sub

        ''' <summary>新しいサブルート path の範囲を、外側のルートの木から消す（ルートのエントリは消さない。内側をスキャンする前に呼ぶ）。</summary>
        Private Shared Sub RemoveOuterRange(store As IndexStore, path As String, rootId As UShort)
            store.Submit(
                Sub(index)
                    Dim entry As Integer = index.FindPath(path)
                    If entry >= 0 AndAlso index.GetParent(entry) >= 0 AndAlso index.GetRootId(entry) <> rootId Then index.Delete(entry)
                End Sub).GetAwaiter().GetResult()
        End Sub

        Private Sub RaiseConfigurationChanged()
            Try
                RaiseEvent ConfigurationChanged(Me, EventArgs.Empty)
            Catch ex As Exception
                _log.Write(LogLevel.Error, "索引の設定の差し替えの知らせを受けた側が失敗した", ex)
            End Try
        End Sub

        ''' <summary>設定から外した・無効にしたルートの項目を消す（ルートのエントリを、配下ごと）。</summary>
        Private Sub RemoveRoot(store As IndexStore, removed As SnapshotRoot)
            Dim folder As String = If(RootPath.Normalize(removed.Path), removed.Path)
            store.Submit(
                Sub(index)
                    Dim entry As Integer = index.Find(-1, folder)
                    If entry >= 0 AndAlso index.GetRootId(entry) = removed.RootId Then index.Delete(entry)
                End Sub).GetAwaiter().GetResult()
            _log.Write(LogLevel.Info, "設定から外したルートの項目を索引から消した: " & folder)
        End Sub

        ''' <summary>ルートの接続を並列に確かめ、変更監視が ON のルートは監視を始める。未接続のルートは <see cref="RootConnectionMonitor"/> に知らせる。</summary>
        Private Sub CheckConnections(roots As List(Of IndexRoot), token As CancellationToken)
            Dim tasks As New List(Of Task)()
            For Each root As IndexRoot In roots
                Dim target As IndexRoot = root
                tasks.Add(Task.Run(
                    Sub()
                        Dim state As RootConnectionState
                        If target.Watch Then
                            Select Case _watchers.Start(target, token)
                                Case WatchStartResult.Started
                                    state = RootConnectionState.Connected
                                Case WatchStartResult.Missing
                                    state = RootConnectionState.Missing
                                Case Else
                                    state = RootConnectionState.Disconnected
                            End Select
                        Else
                            state = _checker.Check(_layout.PathOf(target), token).State
                        End If
                        If state <> RootConnectionState.Connected Then _monitor.MarkUnavailable(target, state)
                    End Sub, token))
            Next
            Try
                Task.WaitAll(tasks.ToArray(), token)
            Catch ex As Exception When token.IsCancellationRequested AndAlso (TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is AggregateException)
                ' 取り消された（終了中）。走っている確認が終わるのを待ってから抜ける（破棄の後に監視を始めたり、状態を変えたりしないように。確認は取り消しで打ち切れる）
                Try
                    Task.WaitAll(tasks.ToArray())
                Catch inner As AggregateException
                    ' 取り消し・終了中の失敗
                End Try
                Throw New OperationCanceledException(token)
            End Try
            _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "ルートの接続を確かめた: {0} 個のうち未接続 {1} 個、監視中 {2} 個",
                                                    roots.Count, _monitor.UnavailableRoots().Count, roots.Where(Function(root) _watchers.IsWatching(root)).Count()))
        End Sub

        ''' <summary>索引にあるフォルダのフラグ（変更監視の絞り込み。<see cref="ChangeBatcher"/>）。</summary>
        Private Function IndexedFolder(path As String) As EntryFlags?
            Return Store.Read(Of EntryFlags?)(
                Function(index)
                    Dim entry As Integer = index.FindPath(path)
                    If entry < 0 OrElse Not index.IsDirectory(entry) Then Return Nothing
                    Return index.GetFlags(entry)
                End Function)
        End Function

        ''' <summary>変更監視のまとまりを反映する（<see cref="ChangeBatcher"/> のスレッド）。</summary>
        Private Sub HandleChanges(batch As IReadOnlyList(Of PendingChange))
            Dim token As CancellationToken = _cancel.Token
            Dim result As ChangeApplyResult = _applier.Apply(batch, token)
            If result.Added + result.Updated + result.Removed + result.Moved > 0 Then RaiseStatusChanged()
            For Each folder As FolderToScan In result.NewFolders
                Dim target As FolderToScan = folder
                Enqueue(New WorkItem(Sub() ScanFolder(target)))
            Next
            If result.Errors.Count > 0 Then
                Dim outcome As WatchErrorOutcome = _watchers.HandleErrors(result.Errors, token)
                For Each root As IndexRoot In outcome.Stopped
                    _monitor.MarkUnavailable(root, RootConnectionState.Disconnected)
                Next
            End If
            QueueRescans(_watchers.TakeRescanRequests(), ignoreBackoff:=True)
        End Sub

        ''' <summary>接続に戻ったルート（<see cref="RootConnectionMonitor"/> のスレッド）。期限が来たものと、止まる前に予約した再スキャンを回す。</summary>
        Private Sub OnReconnected(roots As IReadOnlyList(Of ReconnectedRoot))
            QueueRescans(roots.Where(Function(item) item.RescanDue).Select(Function(item) item.Root), ignoreBackoff:=False)
            QueueRescans(_watchers.TakeRescanRequests(), ignoreBackoff:=True)
        End Sub

        ''' <summary>方針の期限を確かめる（専用のスレッド。次の期限か、長くても <see cref="IndexServiceOptions.MaxScheduleWait"/> ごとに起きる）。</summary>
        Private Sub ScheduleLoop()
            Dim token As CancellationToken = _cancel.Token
            While Not token.IsCancellationRequested
                Dim roots As List(Of IndexRoot)
                SyncLock _gate
                    roots = _roots.ToList()
                End SyncLock
                Dim wait As TimeSpan = _options.MaxScheduleWait
                Dim nextDue As DateTime? = _scheduler.NextDue(roots)
                If nextDue.HasValue Then
                    Dim untilDue As TimeSpan = nextDue.Value - _clock.Invoke()
                    If untilDue < wait Then wait = untilDue
                End If
                ' 期限を過ぎていても、続けて起きすぎない（1 秒か、上限の短いほう）
                Dim minimum As TimeSpan = If(_options.MaxScheduleWait < TimeSpan.FromSeconds(1), _options.MaxScheduleWait, TimeSpan.FromSeconds(1))
                If wait < minimum Then wait = minimum
                If token.WaitHandle.WaitOne(wait) Then Exit While
                Try
                    QueueRescans(_scheduler.DueRoots(roots), ignoreBackoff:=False)
                    QueueRescans(_watchers.TakeRescanRequests(), ignoreBackoff:=True)
                Catch ex As Exception When Not TypeOf ex Is ObjectDisposedException
                    _log.Write(LogLevel.Error, "再スキャンの期限を確かめられなかった", ex)
                Catch ex As ObjectDisposedException
                    Exit While
                End Try
            End While
        End Sub

        ''' <summary>
        ''' 再スキャンを作業の列に入れる（つながっているルートだけ。同じルートがまだ列にあれば入れない）。ignoreBackoff が False（方針の期限・接続に
        ''' 戻ったとき）なら、そのルートを走らせている間と、失敗してから <see cref="IndexServiceOptions.FailureBackoff"/> たっていない間は入れない。
        ''' True（監視のエラー・手動）なら、走らせている間でも入れる（走っているスキャンが、エラーの前の状態を列挙し終えているかもしれないため）。
        ''' </summary>
        Private Sub QueueRescans(roots As IEnumerable(Of IndexRoot), ignoreBackoff As Boolean)
            Dim monitor As RootConnectionMonitor = Connections
            If monitor Is Nothing Then Return
            Dim now As DateTime = _clock.Invoke()
            Dim accepted As New List(Of IndexRoot)()
            SyncLock _gate
                For Each given As IndexRoot In roots
                    If _layout Is Nothing Then Exit For
                    Dim key As String = RootPath.Normalize(given.Path)
                    If key Is Nothing OrElse Not _rootIds.ContainsKey(key) Then Continue For
                    ' 「次の起動時」を選んだルートは、この起動の間はスキャンしない
                    If _deferred.Contains(key) Then Continue For
                    ' 外から渡されたルート（設定の写しの前のものなど）は、並びの中のルートに置き換える（並びの中のものと参照で比べる部品があるため）
                    Dim root As IndexRoot = _layout.OwnerOf(key)
                    If root Is Nothing OrElse Not String.Equals(_layout.PathOf(root), key, StringComparison.OrdinalIgnoreCase) Then Continue For
                    If monitor.StateOf(root) <> RootConnectionState.Connected Then Continue For
                    If Not ignoreBackoff Then
                        If _runningRescans.Contains(key) Then Continue For
                        Dim failed As DateTime
                        If _failedAt.TryGetValue(key, failed) AndAlso now - failed < _options.FailureBackoff Then Continue For
                    End If
                    If _pendingRescans.Add(key) Then accepted.Add(root)
                Next
            End SyncLock
            If accepted.Count > 0 Then Enqueue(New WorkItem(Sub() RunRescans(accepted, _cancel.Token)))
        End Sub

        ''' <summary>roots を再スキャンする（作業のスレッド。ボリュームごとに並列に）。結果に従って、接続状態・期限・スナップショットの情報を更新する。</summary>
        Private Sub RunRescans(roots As List(Of IndexRoot), token As CancellationToken)
            Dim jobs As New List(Of ScanJob)()
            ' スキャンを始めたときの設定のハッシュ（終えたときに書く。途中で設定を差し替えても、古い設定のスキャンを「設定どおり」と記録しない。04 §4.6）
            Dim hashes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim cancel As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token)
            SyncLock _gate
                For Each given As IndexRoot In roots
                    Dim key As String = RootPath.Normalize(given.Path)
                    If key IsNot Nothing Then _pendingRescans.Remove(key)
                    ' 差し替えを待っている間は、古い設定で走らせない（差し替えた後でやり直す）
                    If key IsNot Nothing AndAlso Volatile.Read(_applyPending) > 0 Then
                        _cancelledByApply.Add(key)
                        Continue For
                    End If
                    ' 列に入れた後で設定から外したルートは、スキャンしない（項目を足し直さないように。M1-100）。今の並びのルートでスキャンする
                    If key Is Nothing OrElse _layout Is Nothing OrElse Not _rootIds.ContainsKey(key) Then Continue For
                    Dim root As IndexRoot = _layout.OwnerOf(key)
                    If root Is Nothing OrElse Not String.Equals(_layout.PathOf(root), key, StringComparison.OrdinalIgnoreCase) Then Continue For
                    ' 走っている印を付ける（走っている間は、方針の期限で重ねて予約しない）
                    _runningRescans.Add(key)
                    Dim previous As SnapshotRoot = Nothing
                    _snapshotRoots.TryGetValue(key, previous)
                    hashes(key) = _hashes(key)
                    jobs.Add(New ScanJob(root, key, _rootIds(key), rescan:=True, expectedEntries:=If(previous Is Nothing, 0, Math.Max(0, previous.EntryCount - 1))))
                Next
                If jobs.Count > 0 Then _rescanCancel = cancel
            End SyncLock
            If jobs.Count = 0 Then
                cancel.Dispose()
                Return
            End If
            Try
                Dim coordinator As New ScanCoordinator(NewScanner(), Store, _options.VolumeOf, _options.ParallelismOf, _log)
                AddHandler coordinator.Progress, AddressOf OnProgress
                Dim results As IReadOnlyList(Of ScanJobResult) = coordinator.Run(jobs, cancel.Token)
                For Each result As ScanJobResult In results
                    If result IsNot Nothing AndAlso result.Cancelled AndAlso cancel.IsCancellationRequested AndAlso Not token.IsCancellationRequested Then
                        ' 設定を差し替えるために止めた。差し替えた後でやり直す
                        SyncLock _gate
                            _cancelledByApply.Add(result.Job.RootFolder)
                        End SyncLock
                    End If
                    HandleScanResult(result, hashes)
                Next
            Finally
                SyncLock _gate
                    For Each job As ScanJob In jobs
                        _runningRescans.Remove(job.RootFolder)
                    Next
                    If _rescanCancel Is cancel Then _rescanCancel = Nothing
                End SyncLock
                cancel.Dispose()
            End Try
        End Sub

        Private Sub OnProgress(sender As Object, e As ScanProgressEventArgs)
            Dim key As String = e.Job.RootFolder
            SyncLock _gate
                If e.IsCompleted Then
                    _progress.Remove(key)
                    _progressOrder.Remove(key)
                    _lastScan = e
                Else
                    If Not _progress.ContainsKey(key) Then _progressOrder.Add(key)
                    _progress(key) = e
                End If
            End SyncLock
            Try
                RaiseEvent Progress(Me, e)
            Catch ex As Exception
                _log.Write(LogLevel.Error, "スキャンの進捗の知らせを受けた側が失敗した", ex)
            End Try
            RaiseStatusChanged()
        End Sub

        Private Sub HandleScanResult(outcome As ScanJobResult, startHashes As Dictionary(Of String, String))
            If outcome Is Nothing OrElse outcome.Cancelled Then Return
            Dim root As IndexRoot = outcome.Job.Root
            Dim key As String = outcome.Job.RootFolder
            Dim scan As RootScanResult = outcome.Result
            If outcome.Failure IsNot Nothing OrElse scan Is Nothing OrElse scan.BatchError IsNot Nothing Then
                ' 失敗は記録済み。期限は来たままなので、しばらく回し直さない
                SyncLock _gate
                    _failedAt(key) = _clock.Invoke()
                End SyncLock
                Return
            End If
            If scan.TimedOut OrElse Not scan.RootAvailable Then
                _monitor.MarkUnavailable(root, RootConnectionState.Disconnected, scan.RootError)
                Return
            End If
            _scheduler.MarkScanned(root)
            _monitor.MarkConnected(root)
            Dim rootId As UShort = outcome.Job.RootId
            Dim count As Integer = Store.Read(Function(index) CountEntries(index, rootId))
            SyncLock _gate
                _failedAt.Remove(key)
                ' 外したルートの結果は書かない。書く設定のハッシュは、スキャンを始めたときのもの
                If Not _rootIds.ContainsKey(key) Then Return
                Dim hash As String = Nothing
                If Not startHashes.TryGetValue(key, hash) Then hash = String.Empty
                _snapshotRoots(key) = New SnapshotRoot(rootId, key, hash, _scheduler.LastScan(root).Value, scan.Duration, count)
            End SyncLock
            _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "スキャンを終えた: {0}（{1} 件、追加 {2}・更新 {3}・削除 {4}、{5:F1} 秒）",
                                                    key, count, scan.EntryCount, scan.UpdatedCount, scan.RemovedCount, scan.Duration.TotalSeconds))
        End Sub

        Private Shared Function CountEntries(index As NameIndex, rootId As UShort) As Integer
            Dim count As Integer = 0
            For i As Integer = 0 To index.Count - 1
                If index.GetRootId(i) = rootId AndAlso Not index.IsDeleted(i) Then count += 1
            Next
            Return count
        End Function

        ''' <summary>現れたフォルダの配下をスキャンする（作業のスレッド）。</summary>
        Private Sub ScanFolder(folder As FolderToScan)
            If Connections.StateOf(folder.Root) <> RootConnectionState.Connected Then Return
            Dim rootFolder As String = RootPath.Normalize(folder.Root.Path)
            Dim root As IndexRoot
            SyncLock _gate
                ' 列に入れた後で設定から外したルートは、スキャンしない（項目を足し直さないように）。差し替えた後なら、今の並びのルートでスキャンする
                ' （ルートはパスで突き合わせる。M1-100）
                If rootFolder Is Nothing OrElse _layout Is Nothing OrElse Not _rootIds.ContainsKey(rootFolder) Then Return
                root = _layout.OwnerOf(rootFolder)
                If root Is Nothing OrElse Not String.Equals(_layout.PathOf(root), rootFolder, StringComparison.OrdinalIgnoreCase) Then Return
            End SyncLock
            Dim result As RootScanResult = NewScanner().ScanFolder(Store, root, rootFolder, folder.Path, folder.Children, _cancel.Token)
            If result.TimedOut Then _monitor.MarkUnavailable(root, RootConnectionState.Disconnected, result.RootError)
        End Sub

        Private Function NewScanner() As RootScanner
            Return New RootScanner(_enumerator, _rules, _layout, _log)
        End Function

        ''' <summary>
        ''' 閲覧時補正（02 §2.5、04 §4.3、M1-59）: 表示したフォルダ folder の直下を列挙し直して（隠し・システムも含めて）、除外ルールを当てて索引に
        ''' 反映する（足す・書き換える・消す。消えたフォルダは配下ごと。新しいフォルダは配下をスキャンに回す）。UI スレッドの外で行い、すぐに戻る
        ''' （結果は Task）。索引の外のフォルダ・未接続のルート・起動の途中・同じフォルダの補正が走っている間は何もしない。
        ''' 列挙を始める前から変更の記録を始め、列挙の後にほかの経路（変更監視など）が変えた項目は、この列挙の結果で巻き戻さない。
        ''' 失敗（アクセス拒否・切断など）は記録するだけで、例外にしない。
        ''' </summary>
        Public Function CorrectFolderAsync(folder As String) As Task(Of FolderCorrection)
            Return Task.Run(Function() CorrectFolder(folder))
        End Function

        ''' <summary>
        ''' 補正している（列挙から反映まで）フォルダと、その間にもう一度頼まれたか（頼まれたら、終わった後にもう一度行う。先の列挙は、後から起きた
        ''' 変更より前の状態かもしれないため）。
        ''' </summary>
        Private ReadOnly _correcting As New Dictionary(Of String, Boolean)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>
        ''' 開けなかった項目を、条件を満たすときだけ索引から消す（02 §2.7、M1-60。呼び出しは検索結果から開けなかったとき。M1-89a）。
        ''' 消すのは、開けなかった理由（failure）が「ファイルまたはパスが見つからない」で、確かめ直しても見つからず、親フォルダにはアクセスできる
        ''' ときだけ。切断・時間切れ・アクセス拒否では消さない。確かめ直しは UI スレッドの外で行い、時間を区切る（接続確認と同じ。止まったら消さない）。
        ''' 消したら、フォルダなら配下も消し、変更の記録に残す。例外は投げない（想定外の失敗は記録して、消さなかったとして返す）。
        ''' </summary>
        Public Function RemoveIfMissingAsync(path As String, failure As Exception) As Task(Of MissingItemOutcome)
            Return Task.Run(Function() RemoveIfMissing(path, failure))
        End Function

        ''' <summary><see cref="RemoveIfMissingAsync"/> の本体（呼んだスレッドで行う。テストからも呼ぶ）。</summary>
        Friend Function RemoveIfMissing(path As String, failure As Exception) As MissingItemOutcome
            Try
                If Not IsNotFound(failure) Then Return MissingItemOutcome.NotMissing
                ' 更新を止めている間は、索引から消さない（M1-99a）
                If HoldReason IsNot Nothing Then Return MissingItemOutcome.NotIndexed
                Dim store As IndexStore = Me.Store
                Dim normalized As String = FolderPath.Normalize(path)
                If store Is Nothing OrElse normalized Is Nothing Then Return MissingItemOutcome.NotIndexed
                Dim indexed As Boolean = store.Read(Function(index) IsRemovable(index, normalized))
                If Not indexed Then Return MissingItemOutcome.NotIndexed
                ' 確かめ直す（項目がないこと、親フォルダにアクセスできること）。止まったら消さない
                Dim parent As String = FolderPath.GetParent(normalized)
                Dim probe As Task(Of MissingItemOutcome) = Task.Run(Function() ProbeMissing(normalized, parent))
                If Not probe.Wait(CInt(Math.Min(Integer.MaxValue, _options.ConnectionTimeout.TotalMilliseconds)), _cancel.Token) Then
                    _log.Write(LogLevel.Info, "開けなかった項目の親フォルダが応答しないので、索引から消さなかった: " & normalized)
                    Return MissingItemOutcome.ParentUnavailable
                End If
                If probe.Result <> MissingItemOutcome.Removed Then Return probe.Result
                Dim removed As Integer = 0
                store.Submit(
                    Sub(index)
                        If Not IsRemovable(index, normalized) Then Return
                        Dim item As Integer = index.FindPath(normalized)
                        Dim paths As New List(Of String) From {index.GetFullPath(item)}
                        If index.IsDirectory(item) Then paths.AddRange(index.GetDescendants(item).Select(Function(descendant) index.GetFullPath(descendant)))
                        removed = index.Delete(item)
                        For Each touched As String In paths
                            store.Journal.Touch(touched)
                        Next
                    End Sub, _cancel.Token).GetAwaiter().GetResult()
                If removed = 0 Then Return MissingItemOutcome.NotIndexed
                _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "開けなかった項目が見つからないので、索引から消した: {0}（{1} 件）", normalized, removed))
                RaiseStatusChanged()
                Return MissingItemOutcome.Removed
            Catch ex As OperationCanceledException
                Return MissingItemOutcome.NotMissing
            Catch ex As ObjectDisposedException
                Return MissingItemOutcome.NotMissing
            Catch ex As Exception
                _log.Write(LogLevel.Error, "開けなかった項目を索引から消す途中で想定外のエラー: " & path, ex)
                Return MissingItemOutcome.NotMissing
            End Try
        End Function

        ''' <summary>「ファイルまたはパスが見つからない」か（.NET の例外と、Win32 のエラー番号 2・3）。</summary>
        Private Shared Function IsNotFound(failure As Exception) As Boolean
            If TypeOf failure Is FileNotFoundException OrElse TypeOf failure Is DirectoryNotFoundException Then Return True
            Dim win32 As ComponentModel.Win32Exception = TryCast(failure, ComponentModel.Win32Exception)
            Return win32 IsNot Nothing AndAlso (win32.NativeErrorCode = 2 OrElse win32.NativeErrorCode = 3)
        End Function

        ''' <summary>path が索引にあり、ルートそのものではないか（ルートがないときは、消さずに未接続として扱う。02 §2.7）。</summary>
        Private Shared Function IsRemovable(index As NameIndex, path As String) As Boolean
            Dim item As Integer = index.FindPath(path)
            Return item >= 0 AndAlso index.GetParent(item) >= 0
        End Function

        ''' <summary>項目がなく、親フォルダにアクセスできれば Removed（消してよい）。項目があれば NotMissing、親にアクセスできなければ ParentUnavailable。</summary>
        Private Function ProbeMissing(path As String, parent As String) As MissingItemOutcome
            Try
                _options.EntryReader.GetEntry(path)
                Return MissingItemOutcome.NotMissing
            Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
                ' 見つからない。親を確かめる
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 切断・アクセス拒否など（見つからないとは言えない）
                Return MissingItemOutcome.NotMissing
            End Try
            If parent Is Nothing Then Return MissingItemOutcome.ParentUnavailable
            Try
                Dim attributes As FileAttributes = _options.AttributesReader.GetAttributes(parent)
                Return If((attributes And FileAttributes.Directory) <> 0, MissingItemOutcome.Removed, MissingItemOutcome.ParentUnavailable)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Return MissingItemOutcome.ParentUnavailable
            End Try
        End Function

        ''' <summary><see cref="CorrectFolderAsync"/> の本体（呼んだスレッドで行う。テストからも呼ぶ）。</summary>
        Friend Function CorrectFolder(folder As String) As FolderCorrection
            Dim result As New FolderCorrection()
            Try
                Dim store As IndexStore = Me.Store
                Dim monitor As RootConnectionMonitor = Connections
                Dim normalized As String = FolderPath.Normalize(folder)
                If store Is Nothing OrElse monitor Is Nothing OrElse normalized Is Nothing OrElse Volatile.Read(_disposed) <> 0 Then Return result
                Dim layout As RootLayout
                Dim rules As RuleSet
                Dim root As IndexRoot
                Dim rootFolder As String
                Dim rootId As UShort
                SyncLock _gate
                    layout = _layout
                    rules = _rules
                    If layout Is Nothing Then Return result
                    root = layout.OwnerOf(normalized)
                    If root Is Nothing Then Return result
                    rootFolder = layout.PathOf(root)
                    If Not _rootIds.TryGetValue(rootFolder, rootId) Then Return result
                    If _correcting.ContainsKey(normalized) Then
                        ' 走っている補正が終わった後に、もう一度行う
                        _correcting(normalized) = True
                        Return result
                    End If
                    _correcting.Add(normalized, False)
                End SyncLock
                Try
                    Do
                        If monitor.StateOf(root) <> RootConnectionState.Connected Then Return result
                        CorrectOnce(store, layout, rules, root, rootFolder, rootId, normalized, result)
                        ' 走っている間に、もう一度頼まれていたら繰り返す
                        SyncLock _gate
                            If Not _correcting(normalized) Then Exit Do
                            _correcting(normalized) = False
                        End SyncLock
                    Loop
                Finally
                    SyncLock _gate
                        _correcting.Remove(normalized)
                    End SyncLock
                End Try
            Catch ex As OperationCanceledException
                ' 終了中
            Catch ex As ObjectDisposedException
                ' 終了中
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is EnumerationTimeoutException
                _log.Write(LogLevel.Info, "表示したフォルダを列挙し直せないので、索引に反映しなかった: " & folder, ex)
            Catch ex As Exception
                _log.Write(LogLevel.Error, "表示したフォルダを索引に反映する途中で想定外のエラー: " & folder, ex)
            End Try
            Return result
        End Function

        ''' <summary>1 回の補正（列挙し直して、書き込みのスレッドで当て、新しいフォルダをスキャンに回す）。結果は result に足していく。</summary>
        Private Sub CorrectOnce(store As IndexStore, layout As RootLayout, rules As RuleSet, root As IndexRoot, rootFolder As String, rootId As UShort,
                                folder As String, result As FolderCorrection)
            Dim journal As ChangeJournal = store.Journal
            Dim since As Long = journal.BeginSession()
            Dim pass As New FolderCorrection()
            Try
                Dim entries As List(Of FileEntry) = _enumerator.Enumerate(folder, _cancel.Token).ToList()
                ' 大文字小文字だけが違う兄弟（大文字小文字を区別するフォルダ）は、名前で突き合わせられないので補正しない（スキャンに任せる）
                If entries.Select(Function(entry) entry.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() <> entries.Count Then
                    _log.Write(LogLevel.Info, "大文字小文字だけが違う名前があるので、表示したフォルダを索引に反映しなかった: " & folder)
                    Return
                End If
                store.Submit(Sub(index) ApplyCorrection(index, journal, since, layout, rules, root, rootFolder, rootId, folder, entries, pass), _cancel.Token).GetAwaiter().GetResult()
            Finally
                journal.EndSession()
            End Try
            For Each newFolder As FolderToScan In pass.NewFolders
                Dim target As FolderToScan = newFolder
                Enqueue(New WorkItem(Sub() ScanFolder(target)))
                result.NewFolders.Add(newFolder)
            Next
            result.Added += pass.Added
            result.Updated += pass.Updated
            result.Removed += pass.Removed
            If pass.Added + pass.Updated + pass.Removed > 0 Then
                _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "表示したフォルダを索引に反映した: {0}（追加 {1}・更新 {2}・削除 {3}）",
                                                        folder, pass.Added, pass.Updated, pass.Removed))
                RaiseStatusChanged()
            End If
        End Sub

        ''' <summary>書き込みのスレッドで、フォルダの直下の差分を当てる。</summary>
        Private Shared Sub ApplyCorrection(index As NameIndex, journal As ChangeJournal, since As Long, layout As RootLayout, rules As RuleSet, root As IndexRoot,
                                           rootFolder As String, rootId As UShort, folder As String, entries As List(Of FileEntry), result As FolderCorrection)
            ' 補正を始めた後で、設定の差し替えがそのルートを外していたら、何もしない（外した項目を足し直さない。M1-100）
            Dim rootEntry As Integer = index.Find(-1, rootFolder)
            If rootEntry < 0 OrElse index.GetRootId(rootEntry) <> rootId Then Return
            ' フォルダの子の扱いを、ルートから判定をつないで求める（途中のフォルダが索引にない・除外されている・降りないなら、索引の外なので何もしない）
            Dim policy As ChildPolicy? = PolicyOf(index, layout, rules, root, rootFolder, folder)
            If Not policy.HasValue Then Return
            Dim parent As Integer = index.FindPath(folder)
            If parent < 0 OrElse Not index.IsDirectory(parent) Then Return
            ' 索引に入れる項目（名前は大文字小文字を区別せずに突き合わせる。大文字小文字だけが違う兄弟は、呼び出し側が除いている）
            Dim listed As New Dictionary(Of String, Tuple(Of FileEntry, RuleDecision))(StringComparer.OrdinalIgnoreCase)
            For Each entry As FileEntry In entries
                Dim path As String = CombinePath(folder, entry.Name)
                If entry.IsDirectory AndAlso layout.IsOtherRoot(root, path) Then Continue For
                Dim hidden As Boolean = (entry.IsHidden OrElse entry.IsSystem) AndAlso Not root.IncludeHidden
                Dim decision As RuleDecision = rules.Evaluate(policy.Value, path, entry.Name, hidden)
                If decision.Included AndAlso Not listed.ContainsKey(entry.Name) Then listed.Add(entry.Name, Tuple.Create(entry, decision))
            Next
            ' 列挙を始めた後にほかの経路（変更監視など）が変えた名前は、当てる前に 1 回だけ調べる（この後、自分が記録する分と混ぜないため）
            Dim children As List(Of Integer) = index.GetChildren(parent)
            Dim changedByOthers As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each name As String In children.Select(Function(child) index.GetName(child)).Concat(listed.Keys)
                If journal.TouchedAfter(CombinePath(folder, name), since) Then changedByOthers.Add(name)
            Next
            ' 消すもの: 索引にあって、入れる項目にないもの（フォルダとファイルが入れ替わったものも）。消したフォルダの配下も記録する（スキャンが足し直さないように）
            Dim deletions As New List(Of Integer)()
            For Each child As Integer In children
                Dim name As String = index.GetName(child)
                If changedByOthers.Contains(name) Then Continue For
                Dim wanted As Tuple(Of FileEntry, RuleDecision) = Nothing
                If Not listed.TryGetValue(name, wanted) OrElse wanted.Item1.IsDirectory <> index.IsDirectory(child) Then deletions.Add(child)
            Next
            If deletions.Count > 0 Then
                Dim paths As New List(Of String)()
                For Each item As Integer In deletions
                    paths.Add(index.GetFullPath(item))
                    If index.IsDirectory(item) Then paths.AddRange(index.GetDescendants(item).Select(Function(descendant) index.GetFullPath(descendant)))
                Next
                result.Removed += index.Delete(deletions)
                For Each path As String In paths
                    journal.Touch(path)
                Next
            End If
            ' 足す・書き換える
            For Each pair As KeyValuePair(Of String, Tuple(Of FileEntry, RuleDecision)) In listed
                Dim entry As FileEntry = pair.Value.Item1
                Dim decision As RuleDecision = pair.Value.Item2
                Dim path As String = CombinePath(folder, entry.Name)
                If changedByOthers.Contains(entry.Name) Then Continue For
                Dim flags As EntryFlags = RootScanner.FlagsOf(entry)
                Dim time As Long = RootScanner.FileTimeOf(entry.LastWriteTimeUtc)
                Try
                    Dim existing As Integer = index.Find(parent, entry.Name)
                    If existing >= 0 Then
                        Dim changed As Boolean = False
                        If Not String.Equals(index.GetName(existing), entry.Name, StringComparison.Ordinal) AndAlso index.ChangeCase(existing, entry.Name) Then changed = True
                        If index.Update(existing, flags, entry.Size, time) Then changed = True
                        If changed Then
                            result.Updated += 1
                            journal.Touch(path)
                        End If
                        Continue For
                    End If
                    index.Add(parent, entry.Name, flags, rootId, entry.Size, time)
                Catch ex As ArgumentException
                    ' 名前・パスが長すぎるなど（スキャンと同じく飛ばす）
                    Continue For
                End Try
                result.Added += 1
                journal.Touch(path)
                If entry.IsDirectory AndAlso Not entry.IsReparsePoint AndAlso decision.Descend Then
                    result.NewFolders.Add(New FolderToScan(root, path, decision.Children, rules))
                End If
            Next
        End Sub

        ''' <summary>
        ''' 検索の範囲（「このフォルダ以下」。02 §3.3、M1-88）にしたフォルダ folder の、索引の対象としての状況。索引の読み取りのロックの中で、その index を
        ''' 渡して呼ぶ（検索の結果を表示用の形にするときに。UI スレッドからは呼ばない）。判定は閲覧時補正と同じ（ルートから判定をつなぎ、途中のフォルダの
        ''' 属性は索引から引く）。中身が対象なら Indexed、対象でなくても中に別のルートがあれば Partial、どちらでもなければ NotIndexed
        ''' （ルートの外、除外・階層制限の範囲、中身を除外したフォルダ、再解析ポイント。07 §1 #55 の (7)）。起動の流れでルートを決める前は NotIndexed。
        ''' </summary>
        Public Function GetScopeCoverage(index As NameIndex, folder As String) As ScopeCoverage
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            Dim normalized As String = FolderPath.Normalize(folder)
            If normalized Is Nothing Then Return ScopeCoverage.NotIndexed
            Dim layout As RootLayout
            Dim rules As RuleSet
            Dim usable As HashSet(Of String)
            SyncLock _gate
                layout = _layout
                rules = _rules
                ' 使えるルート（有効で、今の並びにあるもの。無効にしたルートの範囲は対象外）
                usable = New HashSet(Of String)(_rootIds.Keys, StringComparer.OrdinalIgnoreCase)
            End SyncLock
            If layout Is Nothing OrElse rules Is Nothing Then Return ScopeCoverage.NotIndexed
            Dim owner As IndexRoot = layout.OwnerOf(normalized)
            If owner IsNot Nothing AndAlso layout.Roots.Contains(owner) AndAlso owner.Enabled AndAlso usable.Contains(layout.PathOf(owner)) AndAlso
               PolicyOf(index, layout, rules, owner, layout.PathOf(owner), normalized).HasValue Then
                Return ScopeCoverage.Indexed
            End If
            For Each root As IndexRoot In layout.Roots
                If Not root.Enabled OrElse Not usable.Contains(layout.PathOf(root)) Then Continue For
                Dim rootFolder As String = layout.PathOf(root)
                If RootPath.IsSameOrInside(rootFolder, normalized) AndAlso Not String.Equals(rootFolder, normalized, StringComparison.OrdinalIgnoreCase) Then
                    Return ScopeCoverage.Partial
                End If
            Next
            Return ScopeCoverage.NotIndexed
        End Function

        ''' <summary>フォルダ folder の子の扱い（ルートから判定をつなぐ。途中のフォルダの属性は索引から引く）。索引の外なら Nothing。</summary>
        Private Shared Function PolicyOf(index As NameIndex, layout As RootLayout, rules As RuleSet, root As IndexRoot, rootFolder As String, folder As String) As ChildPolicy?
            Dim policy As ChildPolicy = root.TopPolicy()
            If String.Equals(folder, rootFolder, StringComparison.OrdinalIgnoreCase) Then Return policy
            Dim relative As String = folder.Substring(rootFolder.Length).TrimStart("\"c)
            Dim current As String = rootFolder
            For Each part As String In relative.Split("\"c)
                current = CombinePath(current, part)
                If layout.IsOtherRoot(root, current) Then Return Nothing
                Dim entry As Integer = index.FindPath(current)
                If entry < 0 OrElse Not index.IsDirectory(entry) Then Return Nothing
                Dim flags As EntryFlags = index.GetFlags(entry)
                If (flags And EntryFlags.ReparsePoint) <> 0 Then Return Nothing
                Dim hidden As Boolean = (flags And (EntryFlags.Hidden Or EntryFlags.System)) <> 0 AndAlso Not root.IncludeHidden
                Dim decision As RuleDecision = rules.Evaluate(policy, current, part, hidden)
                If Not decision.Included OrElse Not decision.Descend Then Return Nothing
                policy = decision.Children
            Next
            Return policy
        End Function

        Private Shared Function CombinePath(folder As String, name As String) As String
            Return If(folder.EndsWith("\", StringComparison.Ordinal), folder & name, folder & "\" & name)
        End Function

        ''' <summary>前に保存した後に、索引が変わったか（読み込んだスナップショットのままなら False）。</summary>
        Public ReadOnly Property HasUnsavedChanges As Boolean
            Get
                Dim store As IndexStore = Me.Store
                Return store IsNot Nothing AndAlso store.Version <> Interlocked.Read(_savedVersion)
            End Get
        End Property

        ''' <summary>
        ''' スナップショットを書く（04 §4.5、M1-58）。索引の読み取りのロックの中では一時ファイルへの書き出しまでにし、ディスクへの書き出しと置き換えは
        ''' ロックの外で行う（スキャン・変更監視の書き込みを長く待たせない）。保存は 1 本ずつ。書けなければ記録して False を返す。
        ''' どのスレッドから呼んでもよい（UI スレッドからは呼ばない。大きな索引では数百 ms かかる）。
        ''' </summary>
        Public Function SaveSnapshot() As Boolean
            Dim store As IndexStore = Me.Store
            If store Is Nothing Then Return False
            ' 更新を止めている間は、読み込んだスナップショット（ルートの情報を含む）を上書きしない（M1-99a）
            If HoldReason IsNot Nothing Then Return False
            SyncLock _saveGate
                Dim roots As List(Of SnapshotRoot)
                SyncLock _gate
                    roots = _snapshotRoots.Values.ToList()
                End SyncLock
                Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
                Dim version As Long
                Dim locked As TimeSpan
                Try
                    store.Read(
                        Function(index)
                            ' 版は書き込みのロックの中で進むので、読み取りのロックの中で取れば、書く中身と一致する
                            version = store.Version
                            IndexSnapshot.WriteTemporary(index, roots, _options.SnapshotPath, _clock.Invoke())
                            Return True
                        End Function)
                    locked = watch.Elapsed
                    IndexSnapshot.Commit(_options.SnapshotPath)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    _log.Write(LogLevel.Error, "索引のスナップショットを書けなかった: " & _options.SnapshotPath, ex)
                    Return False
                End Try
                Interlocked.Exchange(_savedVersion, version)
                _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "索引のスナップショットを書いた: {0}（全体 {1:F0} ms、うちロックの中 {2:F0} ms）",
                                                        _options.SnapshotPath, watch.Elapsed.TotalMilliseconds, locked.TotalMilliseconds))
                Return True
            End SyncLock
        End Function

        ''' <summary>前に保存した後に索引が変わっていれば、スナップショットを書く（定期の保存・終了時の保存。M1-58）。書いたら True。</summary>
        Public Function SaveSnapshotIfChanged() As Boolean
            If Not HasUnsavedChanges Then Return False
            Return SaveSnapshot()
        End Function

        ''' <summary>定期の保存（専用のスレッド。<see cref="IndexServiceOptions.SaveInterval"/> ごとに、変わっていれば保存する）。</summary>
        Private Sub SaveLoop()
            Dim token As CancellationToken = _cancel.Token
            While Not token.WaitHandle.WaitOne(_options.SaveInterval)
                Try
                    SaveSnapshotIfChanged()
                Catch ex As Exception
                    ' 想定していない失敗。記録して、次の保存を続ける
                    _log.Write(LogLevel.Error, "索引のスナップショットの定期の保存に失敗した", ex)
                End Try
            End While
        End Sub

        Private Sub RaiseLoaded()
            Try
                RaiseEvent Loaded(Me, EventArgs.Empty)
            Catch ex As Exception
                _log.Write(LogLevel.Error, "索引の読み込みの知らせを受けた側が失敗した", ex)
            End Try
        End Sub

        ''' <summary>
        ''' 止める（スキャン・確認を取り消し、スレッドが終わるのを待つ）。スナップショットの保存は呼び出し側が先に行う（M1-58）。
        ''' UI スレッドから呼んでもよいが、受け取った側（<see cref="Progress"/> など）が UI スレッドを同期で待たないこと。
        ''' </summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            _cancel.Cancel()
            ' 先に作業のスレッドを止める（起動の流れの途中なら、部品を作り終えるか、取り消しで抜けるのを待つ）
            _work.CompleteAdding()
            If _worker IsNot Nothing Then _worker.Join()
            Dim monitor As RootConnectionMonitor = Volatile.Read(_monitor)
            If monitor IsNot Nothing Then monitor.Dispose()
            If _batcher IsNot Nothing Then _batcher.Dispose()
            If _timer IsNot Nothing Then _timer.Join()
            If _saver IsNot Nothing Then _saver.Join()
            If _watchers IsNot Nothing Then _watchers.Dispose()
            _enumerator.Dispose()
            Dim store As IndexStore = Volatile.Read(_store)
            If store IsNot Nothing Then store.Dispose()
            _cancel.Dispose()
        End Sub

        ''' <summary>作業の列に入れるもの。</summary>
        Private NotInheritable Class WorkItem

            Public Sub New(run As Action)
                Me.Run = run
            End Sub

            Public ReadOnly Property Run As Action

        End Class

    End Class

End Namespace
