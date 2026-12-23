Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ''' <summary>本文索引の変更を当て終えた知らせ（<see cref="FullTextService.Applied"/>）。</summary>
    Public NotInheritable Class FullTextAppliedEventArgs
        Inherits EventArgs

        Public Sub New(plan As FullTextPlan)
            Me.Plan = plan
        End Sub

        ''' <summary>当てた当て方（取り込みは、キューに入れたもの）。</summary>
        Public ReadOnly Property Plan As FullTextPlan

    End Class

    ''' <summary>本文索引を作り直した知らせ（<see cref="FullTextService.Rebuilt"/>。M3-11）。</summary>
    Public NotInheritable Class FullTextRebuiltEventArgs
        Inherits EventArgs

        Public Sub New(recreated As Boolean)
            Me.Recreated = recreated
        End Sub

        ''' <summary>ファイルを消して作り直せた（False なら、検索で使っていたので表を空にした）。</summary>
        Public ReadOnly Property Recreated As Boolean

    End Class

    ''' <summary>本文索引の取り込みの進み具合（<see cref="FullTextService.GetProgress"/>。M3-08）。</summary>
    Public Structure FullTextProgress

        Public Sub New(done As Integer, total As Integer, Optional stopped As Boolean = False)
            Me.Done = done
            Me.Total = total
            Me.Stopped = stopped
        End Sub

        ''' <summary>書き込みに続けて失敗したので、取り込みを止めている（待ち行列は残す。次の突き合わせ・作り直しの依頼で再開する。B-FT-03）。</summary>
        Public ReadOnly Property Stopped As Boolean

        ''' <summary>処理した件数。</summary>
        Public ReadOnly Property Done As Integer
        ''' <summary>積んだ件数（待ち行列が空なら 0）。</summary>
        Public ReadOnly Property Total As Integer

        ''' <summary>取り込みの途中か（積んだものが残っている）。</summary>
        Public ReadOnly Property IsBusy As Boolean
            Get
                Return Total > 0
            End Get
        End Property

    End Structure

    ''' <summary>本文を 1 まとまり取り込んだ知らせ（<see cref="FullTextService.Ingested"/>）。</summary>
    Public NotInheritable Class FullTextIngestedEventArgs
        Inherits EventArgs

        Public Sub New(ingested As Integer, removed As Integer, failed As Integer, remaining As Integer)
            Me.Ingested = ingested
            Me.Removed = removed
            Me.Failed = failed
            Me.Remaining = remaining
        End Sub

        ''' <summary>取り込んだ（取り込み直した）文書の数。</summary>
        Public ReadOnly Property Ingested As Integer
        ''' <summary>取り込む対象でない・なかったので消した（消そうとした）文書の数。</summary>
        Public ReadOnly Property Removed As Integer
        ''' <summary>読めなかった（使用中・時間切れなど）文書の数。</summary>
        Public ReadOnly Property Failed As Integer
        ''' <summary>まだ待っている文書の数。</summary>
        Public ReadOnly Property Remaining As Integer

    End Class

    ''' <summary>
    ''' 本文索引のサービス（02 §3.9、04 §6。M3-02）。名前索引で変わったパス（<see cref="ChangeJournal.Touched"/>。変更監視・閲覧時補正・アプリ内のファイル操作）
    ''' を集め、知らせが止んでから（<see cref="QuietPeriod"/>。続いても <see cref="MaxDelay"/> で）作業のスレッドで、名前索引と取り込み済みの文書を突き合わせ
    ''' （<see cref="FullTextChangePlanner"/>）、消す・パスを書き換えるを当て、取り込む文書を <see cref="Ingests"/> に入れる。待ち行列の文書は、同じ作業のスレッドで
    ''' <see cref="FullTextIngester.BatchSize"/> 件ずつ取り込む（M3-03。読むのは場所ごとの関所を通して。当てる時になった知らせがあれば、まとまりの間に先に当てる。
    ''' 変更の当て方と取り込みの書き込みを 1 本のスレッドで行い、前後しないようにする）。
    ''' スキャンで変わった項目は知らせが来ないので、スキャンの後の突き合わせ（M3-03a）で拾う。
    ''' 失敗は記録する。ファイルを読めない（アクセス拒否など）文書は捨てる（次の知らせ・突き合わせで拾い直す）。場所が応答しない（時間切れ・止まった）文書と、
    ''' 書けなかったまとまりは、待ち行列へ戻す（場所は <see cref="PlaceRest"/> 休ませ、書き込みの失敗は間隔を倍にして空け、<see cref="MaxWriteFailures"/> 回続けたら
    ''' 取り込みを止めて <see cref="FullTextProgress.Stopped"/> で知らせる。次の突き合わせ・作り直しの依頼で再開する。M4-304）。
    ''' </summary>
    Public NotInheritable Class FullTextService
        Implements IDisposable

        ''' <summary>最後の知らせから、当てるまでの待ち（エディタの保存などで続けて届く知らせを 1 回にまとめる）。</summary>
        Public Shared ReadOnly QuietPeriod As TimeSpan = TimeSpan.FromMilliseconds(500)

        ''' <summary>知らせが続いても、最初の知らせからこれだけたてば当てる。</summary>
        Public Shared ReadOnly MaxDelay As TimeSpan = TimeSpan.FromSeconds(5)

        ''' <summary>突き合わせの依頼から、突き合わせるまでの待ち（スキャンの終わりが続くときに、1 回にまとめる。M3-03a）。</summary>
        Public Shared ReadOnly ReconcileDelay As TimeSpan = TimeSpan.FromSeconds(2)

        ''' <summary>初回のスキャン中に突き合わせを延ばす時間の上限（最初に延ばしてから。超えたら、そろっていないルートの配下を消さない守りだけで突き合わせる。M4-303）。</summary>
        Public Shared ReadOnly MaxReconcileDeferral As TimeSpan = TimeSpan.FromMinutes(10)

        ''' <summary>場所が応答しなかったとき、その場所の取り込みを休む時間（B-FT-02）。</summary>
        Public Shared ReadOnly PlaceRest As TimeSpan = TimeSpan.FromSeconds(30)

        ''' <summary>書き込みに失敗したときに空ける間隔の最初の値（続けて失敗するたびに倍にする。上限 1 分。B-FT-03）。</summary>
        Public Shared ReadOnly WriteBackoff As TimeSpan = TimeSpan.FromSeconds(2)

        ''' <summary>書き込みに続けて失敗して、取り込みを止める回数（B-FT-03）。</summary>
        Public Const MaxWriteFailures As Integer = 5

        Private ReadOnly _database As FullTextDatabase
        Private ReadOnly _store As IndexStore
        Private ReadOnly _entries As IFileEntryReader
        Private ReadOnly _reads As ReadGate
        Private ReadOnly _target As Func(Of FullTextTarget)
        Private ReadOnly _log As ILog
        Private ReadOnly _quiet As TimeSpan
        Private ReadOnly _maxDelay As TimeSpan
        Private ReadOnly _gate As New Object()
        Private _pending As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Private _firstPending As DateTime
        Private _lastPending As DateTime
        ''' <summary>突き合わせる時（依頼がなければ Nothing。<see cref="_gate"/> の中で読み書きする）。</summary>
        Private _reconcileDue As DateTime?
        Private ReadOnly _reconcileDelay As TimeSpan
        Private ReadOnly _placeRest As TimeSpan
        Private ReadOnly _writeBackoff As TimeSpan
        Private ReadOnly _reconcileDeferLimit As TimeSpan
        ''' <summary>突き合わせを延ばし始めた時刻（延ばしていなければ Nothing。作業のスレッドだけが読み書きする）。</summary>
        Private _reconcileDeferredSince As DateTime?
        ''' <summary>場所ごとの、取り込みを休んでいる時刻（UTC）まで。作業のスレッドだけが読み書きする。</summary>
        Private ReadOnly _restingPlaces As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        ''' <summary>この時刻（UTC）までは、取り込みのまとまりを始めない（作業のスレッドだけが読み書きする）。</summary>
        Private _ingestPausedUntil As DateTime
        Private _writeFailures As Integer
        Private _ingestStopped As Integer
        ''' <summary>いま処理したまとまりのうち、待ち行列へ戻した件数（作業のスレッドだけが読み書きする）。</summary>
        Private _requeuedInBatch As Integer
        Private ReadOnly _signal As New SemaphoreSlim(0)
        Private ReadOnly _cancel As New CancellationTokenSource()
        Private ReadOnly _worker As Task
        Private _disposed As Integer

        ''' <param name="database">開いた本文索引（<see cref="FullTextDatabase.OpenOrRecreate"/> の後）。</param>
        ''' <param name="store">名前索引（変わったパスの知らせを受け、今の状態を読む）。</param>
        ''' <param name="target">取り込む対象の判定（当てるたびに呼ぶ。設定・ルートが変わっても、今の判定で決める）。</param>
        ''' <param name="entries">ファイルの属性を読むもの（取り込むときに使う。Nothing なら取り込まない〔待ち行列に入れるだけ。テスト〕）。</param>
        ''' <param name="reads">取り込みで読むときの、場所ごとの関所（entries があるときは要る）。</param>
        ''' <param name="quietPeriod">知らせが止んでから当てるまでの待ち（テストで短くする。既定は <see cref="QuietPeriod"/>）。</param>
        Public Sub New(database As FullTextDatabase, store As IndexStore, target As Func(Of FullTextTarget), log As ILog,
                       Optional entries As IFileEntryReader = Nothing, Optional reads As ReadGate = Nothing,
                       Optional quietPeriod As TimeSpan? = Nothing, Optional maxDelay As TimeSpan? = Nothing, Optional reconcileDelay As TimeSpan? = Nothing,
                       Optional placeRest As TimeSpan? = Nothing, Optional writeBackoff As TimeSpan? = Nothing,
                       Optional reconcileDeferLimit As TimeSpan? = Nothing)
            If database Is Nothing Then Throw New ArgumentNullException(NameOf(database))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
            If entries IsNot Nothing AndAlso reads Is Nothing Then Throw New ArgumentNullException(NameOf(reads))
            _database = database
            _store = store
            _entries = entries
            _reads = reads
            _target = target
            _log = If(log, CType(NullLog.Instance, ILog))
            _quiet = If(quietPeriod, FullTextService.QuietPeriod)
            _maxDelay = If(maxDelay, FullTextService.MaxDelay)
            _reconcileDelay = If(reconcileDelay, FullTextService.ReconcileDelay)
            _placeRest = If(placeRest, FullTextService.PlaceRest)
            _writeBackoff = If(writeBackoff, FullTextService.WriteBackoff)
            _reconcileDeferLimit = If(reconcileDeferLimit, FullTextService.MaxReconcileDeferral)
            AddHandler _store.Journal.Touched, AddressOf OnTouched
            AddHandler Ingests.Added, AddressOf OnIngestsAdded
            _worker = Task.Run(AddressOf RunAsync)
        End Sub

        ''' <summary>取り込む文書の待ち行列。</summary>
        Public ReadOnly Property Ingests As New FullTextIngestQueue()

        ''' <summary>本文索引（検索で、別の接続を開いて読むのに使う。M3-08）。</summary>
        Public ReadOnly Property Database As FullTextDatabase
            Get
                Return _database
            End Get
        End Property

        ''' <summary>待ち行列が空になってから処理した文書の数（取り込んだ・消した・読めなかったもの。待ち行列が空になったら 0 に戻す）。</summary>
        Private _processed As Integer

        ''' <summary>
        ''' 取り込みの進み具合（02 §3.9 の「本文索引を作成中（n／m 件）」。M3-08）。m は待ち行列が空になってから積んだ件数（処理した数 + 残り）、n は処理した件数
        ''' （取り込まなかったもの〔2MB を超える・クラウドのみ・読めない〕も数える）。待ち行列が空なら (0, 0)。どのスレッドから呼んでもよい。
        ''' </summary>
        Public Function GetProgress() As FullTextProgress
            ' 待ち行列から出して処理している最中のまとまりも、残りに数える（最後のまとまりを処理し終えるまで、終わったことにしない）
            Dim remaining As Integer = Ingests.Count + Volatile.Read(_inFlight)
            If remaining = 0 Then Return New FullTextProgress(0, 0)
            Dim done As Integer = Volatile.Read(_processed)
            Return New FullTextProgress(done, done + remaining, Volatile.Read(_ingestStopped) <> 0)
        End Function

        ''' <summary>待ち行列から出して、いま処理しているまとまりの件数。</summary>
        Private _inFlight As Integer

        ''' <summary>取り込みの進み具合が変わったかもしれない（待ち行列に入れた・取り込んだ。作業のスレッドで起きる。M3-08）。</summary>
        Public Event ProgressChanged As EventHandler

        ''' <summary>本文索引の変更を当て終えた（作業のスレッドで起きる。テストと記録に使う）。</summary>
        Public Event Applied As EventHandler(Of FullTextAppliedEventArgs)

        ''' <summary>本文を 1 まとまり取り込んだ（作業のスレッドで起きる。テストと、作成中の知らせ〔M3-08〕に使う）。</summary>
        Public Event Ingested As EventHandler(Of FullTextIngestedEventArgs)

        ''' <summary>名前索引と突き合わせた（作業のスレッドで起きる。当て方は、取り込みを待ち行列に入れたところまで）。</summary>
        Public Event Reconciled As EventHandler(Of FullTextAppliedEventArgs)

        ''' <summary>
        ''' 名前索引との突き合わせを頼む（02 §3.9。M3-03a。起動時、ルートの設定・Markdown の拡張子を変えたとき、スキャンを終えたとき）。少し待ってから
        ''' （<see cref="ReconcileDelay"/>。続けて頼まれても 1 回にまとめる）作業のスレッドで行う。どのスレッドから呼んでもよい。
        ''' </summary>
        Public Sub RequestReconcile()
            If Volatile.Read(_disposed) <> 0 Then Return
            ResumeIngest()
            SyncLock _gate
                If _reconcileDue.HasValue Then Return
                _reconcileDue = DateTime.UtcNow + _reconcileDelay
            End SyncLock
            WakeUp()
        End Sub

        ''' <summary>
        ''' 本文索引の作り直しを頼む（02 §2.6 の「本文索引の再構築」。M3-11）。作業のスレッドで、待っている知らせと取り込みの待ち行列を捨て、fulltext.db を消して
        ''' 作り直し（検索が使っていて消せなければ、表を空にする）、名前索引と突き合わせて取り込み直す。終わるまで、本文検索の結果は欠ける。どのスレッドから
        ''' 呼んでもよい。
        ''' </summary>
        Public Sub RequestRebuild()
            If Volatile.Read(_disposed) <> 0 Then Return
            ResumeIngest()
            SyncLock _gate
                _rebuildRequested = True
            End SyncLock
            WakeUp()
        End Sub

        ''' <summary>書き込みに続けて失敗して止めていた取り込みを、再開できるようにする（突き合わせ・作り直しの依頼で。B-FT-03）。</summary>
        Private Sub ResumeIngest()
            If Interlocked.Exchange(_ingestStopped, 0) <> 0 Then
                ' 失敗の回数と間隔は作業のスレッドの持ち物なので、そちらで戻してもらう（戻さないと、再開の次の 1 回の失敗ですぐ止まる）
                Volatile.Write(_resetIngestState, 1)
                WakeUp()
            End If
        End Sub

        ''' <summary>続けて書き込みに失敗した回数（テスト用。書き込みに成功する・再開すると 0 に戻る）。</summary>
        Friend ReadOnly Property WriteFailureCount As Integer
            Get
                Return Volatile.Read(_writeFailures)
            End Get
        End Property

        ''' <summary>書き込みの失敗の回数と、取り込みを始めない時刻を戻す（作業のスレッドで）。</summary>
        Friend Sub ResetIngestState()
            _writeFailures = 0
            _ingestPausedUntil = Nothing
        End Sub

        ''' <summary>止めていた取り込みを再開した（作業のスレッドが、書き込みの失敗の回数と間隔を戻す）。</summary>
        Private _resetIngestState As Integer

        ''' <summary>作り直しを頼まれている（作業のスレッドで行う）。</summary>
        Private _rebuildRequested As Boolean

        ''' <summary>この起動で、壊れていたので作り直しを頼んだ（1 回だけ。作り直しても壊れているときに、繰り返さない）。</summary>
        Private _corruptionHandled As Integer

        ''' <summary>
        ''' 本文索引を使っている間（検索・抜粋・取り込み・突き合わせ）の失敗を知らせる（M3-51）。SQLite が「壊れている」「データベースでない」と返した
        ''' （<see cref="FullTextDatabase.IsCorruption"/>）なら、その起動で 1 回だけ作り直しを頼み、True を返す（画面はその旨を知らせる。起動時の確かめ
        ''' 〔quick_check〕は FTS5 の中身を見ないので、使っている間に見つかることがある）。壊れていたのでない・2 回目以降・止めた後なら False。どのスレッドから呼んでもよい。
        ''' </summary>
        Public Function ReportFailure(ex As Exception) As Boolean
            If ex Is Nothing OrElse Volatile.Read(_disposed) <> 0 OrElse Not FullTextDatabase.IsCorruption(ex) Then Return False
            If Interlocked.Exchange(_corruptionHandled, 1) <> 0 Then Return False
            _log.Write(LogLevel.Warning, "本文索引が壊れていたので、作り直す（この起動で 1 回だけ）", ex)
            RequestRebuild()
            Return True
        End Function

        ''' <summary>本文索引を作り直した（作業のスレッドで起きる。テストと記録に使う。Recreated は、ファイルを作り直せたか〔False なら表を空にした〕）。</summary>
        Public Event Rebuilt As EventHandler(Of FullTextRebuiltEventArgs)

        ''' <summary>取り込む文書が増えた（作業のスレッドを起こす）。</summary>
        Private Sub OnIngestsAdded(sender As Object, e As EventArgs)
            WakeUp()
        End Sub

        ''' <summary>作業のスレッドを起こす（止めた後なら何もしない）。</summary>
        Private Sub WakeUp()
            Try
                _signal.Release()
            Catch ex As ObjectDisposedException
                ' 止めている途中に届いた（索引を書き換えるまとまりの中から呼ばれることがあるので、例外を外へ出さない。止めた後の知らせは要らない）
            End Try
        End Sub

        ''' <summary>名前索引で path の項目が変わった（索引を書き換えるまとまりの中から呼ばれるので、覚えるだけにする）。</summary>
        Private Sub OnTouched(path As String)
            NotifyChanged(path)
        End Sub

        ''' <summary>path（名前索引の表記）が変わったことを知らせる。どのスレッドから呼んでもよい。</summary>
        Public Sub NotifyChanged(path As String)
            If String.IsNullOrEmpty(path) OrElse Volatile.Read(_disposed) <> 0 Then Return
            Dim first As Boolean
            SyncLock _gate
                first = _pending.Count = 0
                Dim now As DateTime = DateTime.UtcNow
                If first Then _firstPending = now
                _lastPending = now
                _pending.Add(path)
            End SyncLock
            If first Then WakeUp()
        End Sub

        Private Async Function RunAsync() As Task
            Dim token As CancellationToken = _cancel.Token
            While Not token.IsCancellationRequested
                Try
                    ' 0. 作り直しを頼まれていれば、ほかより先に作り直す（M3-11）
                    Dim rebuildNow As Boolean
                    SyncLock _gate
                        rebuildNow = _rebuildRequested
                        _rebuildRequested = False
                    End SyncLock
                    If rebuildNow Then
                        Try
                            Rebuild()
                        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                            ' 作れない・表を空にできない（使用中・壊れたなど）。記録する（依頼は黙って消さない。次の起動で fulltext.db を確かめ直す）
                            _log.Write(LogLevel.Error, "本文索引を作り直せなかった", ex)
                        End Try
                        Continue While
                    End If
                    ' 1. 待っている知らせが当てる時になっていれば、先に当てる
                    Dim due As TimeSpan? = TimeUntilChangesDue()
                    If due.HasValue AndAlso due.Value <= TimeSpan.Zero Then
                        Dim paths As HashSet(Of String)
                        SyncLock _gate
                            paths = _pending
                            _pending = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                        End SyncLock
                        If paths.Count > 0 Then ApplyChanges(paths)
                        Continue While
                    End If
                    ' 2. 突き合わせる時になっていれば、突き合わせる
                    Dim reconcileWait As TimeSpan? = TimeUntilReconcileDue()
                    If reconcileWait.HasValue AndAlso reconcileWait.Value <= TimeSpan.Zero Then
                        SyncLock _gate
                            _reconcileDue = Nothing
                        End SyncLock
                        Reconcile()
                        Continue While
                    End If
                    ' 3. 取り込む文書があれば、1 まとまり取り込む（知らせが止むのを待つ間も進める）
                    ' （書き込みに続けて失敗して止めているとき・場所を休ませている間は、始めない）
                    If Interlocked.Exchange(_resetIngestState, 0) <> 0 Then ResetIngestState()
                    Dim ingestWait As TimeSpan? = Nothing
                    If _entries IsNot Nothing AndAlso Ingests.Count > 0 AndAlso Volatile.Read(_ingestStopped) = 0 Then
                        Dim rest As TimeSpan = _ingestPausedUntil - DateTime.UtcNow
                        If rest <= TimeSpan.Zero Then
                            Await IngestBatchAsync(token).ConfigureAwait(False)
                            Continue While
                        End If
                        ingestWait = rest
                    End If
                    ' 4. 知らせ・取り込む文書が来るか、当てる・突き合わせる時になるまで待つ
                    If reconcileWait.HasValue AndAlso (Not due.HasValue OrElse reconcileWait.Value < due.Value) Then due = reconcileWait
                    If ingestWait.HasValue AndAlso (Not due.HasValue OrElse ingestWait.Value < due.Value) Then due = ingestWait
                    If due.HasValue Then
                        Await _signal.WaitAsync(due.Value, token).ConfigureAwait(False)
                    Else
                        Await _signal.WaitAsync(token).ConfigureAwait(False)
                    End If
                Catch ex As OperationCanceledException When token.IsCancellationRequested
                    Exit While
                Catch ex As Exception
                    ' 想定外（記録して続ける。作業のスレッドを止めない）
                    _log.Write(LogLevel.Error, "本文索引の変更を当てる・取り込む途中で想定外のエラー", ex)
                End Try
            End While
        End Function

        ''' <summary>待っている知らせを当てる時までの時間（知らせが止んでから。続いても最初の知らせから上限まで）。待っている知らせがなければ Nothing。</summary>
        Private Function TimeUntilChangesDue() As TimeSpan?
            SyncLock _gate
                If _pending.Count = 0 Then Return Nothing
                Dim quietUntil As DateTime = _lastPending + _quiet
                Dim limit As DateTime = _firstPending + _maxDelay
                Return If(quietUntil < limit, quietUntil, limit) - DateTime.UtcNow
            End SyncLock
        End Function

        ''' <summary>突き合わせる時までの時間（依頼がなければ Nothing）。</summary>
        Private Function TimeUntilReconcileDue() As TimeSpan?
            SyncLock _gate
                If Not _reconcileDue.HasValue Then Return Nothing
                Return _reconcileDue.Value - DateTime.UtcNow
            End SyncLock
        End Function

        ''' <summary>
        ''' 本文索引を作り直す（作業のスレッドで）。待っている知らせ・突き合わせの依頼・取り込みの待ち行列を捨て、検索で使い回している接続を閉じてからファイルを
        ''' 消して作る。検索の最中で消せなければ、表を空にする（文書はすべて取り込み直すので、結果は同じ）。その後で名前索引と突き合わせ、すべて取り込み直す。
        ''' </summary>
        Private Sub Rebuild()
            SyncLock _gate
                _pending = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                _reconcileDue = Nothing
            End SyncLock
            Ingests.Clear()
            Volatile.Write(_processed, 0)
            _restingPlaces.Clear()
            _ingestPausedUntil = Nothing
            _writeFailures = 0
            _database.ReleaseReadConnections()
            Dim recreated As Boolean = False
            Try
                _database.DeleteFiles()
                _database.Initialize()
                recreated = True
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 検索・抜粋の最中で、ファイルを開いている。表を空にして作り直しに代える
                _log.Write(LogLevel.Info, "本文索引: 検索で使っているので fulltext.db を消せなかった。表を空にして作り直す（" & ex.GetType().Name & "）")
                If Not IO.File.Exists(_database.Path) Then _database.Initialize()
                _database.ResetTables()
            End Try
            _log.Write(LogLevel.Info, If(recreated, "本文索引: fulltext.db を作り直した", "本文索引: 表を空にした") & "。名前索引と突き合わせて取り込み直す")
            RaiseEvent Rebuilt(Me, New FullTextRebuiltEventArgs(recreated))
            Reconcile()
        End Sub

        ''' <summary>
        ''' 名前索引と突き合わせて当てる（作業のスレッドで。M3-03a）。本文索引が ON のルートがまだ決まっていなければ、何もしない（写しが空になり、取り込み済みの
        ''' 文書をすべて消してしまうため。ルートが決まったら、呼び出し側が突き合わせを頼み直す。M3-49）。
        ''' </summary>
        Private Sub Reconcile()
            Dim target As FullTextTarget = _target()
            If Not target.IsDetermined Then
                _log.Write(LogLevel.Debug, "本文索引: ルートがまだ決まっていないので、名前索引との突き合わせを後に回す")
                Return
            End If
            If target.ScanInProgress Then
                ' まだ 1 度もスキャンし終えていないルートをスキャンしている間は、名前索引が途中なので突き合わせない（空からのスキャンで、文書を消して取り込み直す
                ' ことになる。B-FT-01。M4-303）。スキャンを終えたときの依頼で突き合わせるが、終わる前後の順番に頼らず、少し後でもう一度見る。
                ' スキャンが長引いても延ばし続けない（最初に延ばしてから上限を過ぎたら、そろっていないルートの配下を消さない守りだけで突き合わせる）
                Dim now As DateTime = DateTime.UtcNow
                If Not _reconcileDeferredSince.HasValue Then _reconcileDeferredSince = now
                If now - _reconcileDeferredSince.Value < _reconcileDeferLimit Then
                    _log.Write(LogLevel.Debug, "本文索引: スキャンが走っているので、名前索引との突き合わせを延ばす")
                    SyncLock _gate
                        _reconcileDue = now + _reconcileDelay
                    End SyncLock
                    Return
                End If
                _log.Write(LogLevel.Info, "本文索引: スキャンが長引いているので、そろっていないルートの文書を残したまま突き合わせる")
            End If
            _reconcileDeferredSince = Nothing
            Dim watch As Stopwatch = Stopwatch.StartNew()
            ' 名前索引の全体をなめる長い読み取りなので、長い読み取りの門を通す（書き込みを待たせる間も、検索は待たされない。B-IX-11。M4-368a）。
            ' 写しを取った後の SQLite との比べ・待ち行列の予約は、門の外で行う
            Dim facts As List(Of FullTextChangeFacts) = _store.ReadLong(Function(index) FullTextReconciler.Gather(index, target))
            Dim plan As FullTextPlan
            Try
                Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection()
                    plan = FullTextChangePlanner.Plan(connection, facts, target)
                    FullTextChangePlanner.Apply(connection, plan, _cancel.Token)
                End Using
            Catch ex As Exception When TypeOf ex Is Data.Common.DbException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 読めない・書けない（使用中・壊れているなど）。次の依頼で突き合わせ直す。壊れていたら作り直す（M3-51）
                _log.Write(LogLevel.Warning, "本文索引を名前索引と突き合わせられなかった", ex)
                ReportFailure(ex)
                Return
            End Try
            ' 待ち行列のうち、今の写しで取り込む対象でないもの（本文索引を OFF にした・ルートを外した。まだ取り込んでいなくても）と、未接続のルートのもの
            ' （読めない。M4-180）は外す
            Dim keep As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each fact As FullTextChangeFacts In facts.Where(Function(value) value.IsEverything)
                For Each file As FullTextIndexItem In fact.Files
                    If target.ShouldIngest(file.Name, file.Flags, file.Size, file.RootId) Then keep.Add(file.Path)
                Next
            Next
            Dim dropped As Integer = Ingests.RetainOnly(keep)
            If dropped > 0 Then _log.Write(LogLevel.Info, "本文索引: 取り込む対象でなくなった " & dropped.ToString(Globalization.CultureInfo.InvariantCulture) & " 件を、取り込みの待ち行列から外した")
            ApplyQueue(plan)
            _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture,
                                                    "本文索引: 名前索引と突き合わせた（対象 {0}、消す {1}、パスを書き換える {2}、取り込む {3}。{4:F0} ms）",
                                                    facts.Sum(Function(fact) fact.Files.Count), plan.Deletions.Count, plan.Renames.Count, plan.Ingests.Count,
                                                    watch.Elapsed.TotalMilliseconds))
            RaiseEvent Reconciled(Me, New FullTextAppliedEventArgs(plan))
            RaiseEvent ProgressChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>当て方に合わせて、取り込みの待ち行列を直す（外れたものを外し、取り込むものを入れる）。</summary>
        Private Sub ApplyQueue(plan As FullTextPlan)
            For Each document As FullTextDocument In plan.Deletions
                Ingests.Remove(document.Path)
            Next
            For Each path As String In plan.Excluded
                Ingests.Remove(path)
            Next
            Ingests.RemoveUnderAny(plan.ExcludedFolders)
            Ingests.AddRange(plan.Ingests)
        End Sub

        ''' <summary>
        ''' 待ち行列から 1 まとまり取り出して取り込む（作業のスレッドで）。読むのは場所ごとの関所を通して（止まった場所・時間切れの文書は捨てる）。読んだ中身と、
        ''' 対象でない・なかった文書の消去を、1 つのトランザクションで書く。
        ''' </summary>
        Private Async Function IngestBatchAsync(token As CancellationToken) As Task
            Dim batch As List(Of FullTextIngestRequest) = Ingests.Take(FullTextIngester.BatchSize)
            If batch.Count = 0 Then Return
            Volatile.Write(_inFlight, batch.Count)
            _requeuedInBatch = 0
            Try
                Await IngestAsync(batch, token).ConfigureAwait(False)
            Finally
                ' 取り消したまとまりも、処理したものとして数える（待ち行列からは出している）。待ち行列へ戻した分は数えない（まだ残りに入っている）。
                ' 処理した数を先に直してから、処理中の数を外す
                If Ingests.Count = 0 Then
                    Volatile.Write(_processed, 0)
                Else
                    Interlocked.Add(_processed, Math.Max(0, batch.Count - _requeuedInBatch))
                End If
                Volatile.Write(_inFlight, 0)
                RaiseEvent ProgressChanged(Me, EventArgs.Empty)
            End Try
        End Function

        ''' <summary>
        ''' 休ませている場所の印から、期限（now より前）の切れたものを消し、残った印のうち最も早く休みが明ける時刻を返す（残りがなければ Nothing）。
        ''' 切れた印を混ぜると、休み明けの時刻が過去になり、休みを待たずに待ち行列を回し続けるため。
        ''' </summary>
        Friend Shared Function PruneAndNextResume(resting As Dictionary(Of String, DateTime), now As DateTime) As DateTime?
            Dim earliest As DateTime? = Nothing
            For Each place As String In resting.Where(Function(pair) pair.Value <= now).Select(Function(pair) pair.Key).ToList()
                resting.Remove(place)
            Next
            For Each expiry As DateTime In resting.Values
                If Not earliest.HasValue OrElse expiry < earliest.Value Then earliest = expiry
            Next
            Return earliest
        End Function

        Private Async Function IngestAsync(batch As List(Of FullTextIngestRequest), token As CancellationToken) As Task
            Dim contents As New List(Of FullTextContent)()
            Dim removed As New List(Of String)()
            Dim chars As Long = 0
            Dim ingested As Integer = 0
            Dim removedCount As Integer = 0
            Dim failed As Integer = 0
            ' 書くまでの間にためた文書（書けなければ、待ち行列へ戻す）と、場所が応答しなかったので休ませて待ち行列へ戻す文書
            Dim unwritten As New List(Of FullTextIngestRequest)()
            Dim deferred As New List(Of FullTextIngestRequest)()
            For index As Integer = 0 To batch.Count - 1
                Dim request As FullTextIngestRequest = batch(index)
                token.ThrowIfCancellationRequested()
                Dim path As String = request.Path
                Dim place As String = ReadGate.PlaceOf(path)
                Dim restUntil As DateTime
                If place IsNot Nothing AndAlso _restingPlaces.TryGetValue(place, restUntil) Then
                    If restUntil > DateTime.UtcNow Then
                        deferred.Add(request)
                        Continue For
                    End If
                    _restingPlaces.Remove(place)
                End If
                Try
                    Dim result As GateResult(Of FullTextPrepared) = Await _reads.RunAsync(path, Function() FullTextIngester.Prepare(path, _entries), token).ConfigureAwait(False)
                    If result.Outcome <> GateOutcome.Completed Then
                        ' 場所が応答しない（止まった・時間切れ）。その場所を少し休ませ、文書は待ち行列へ戻す（捨てると、次に変更の知らせが来るまで取り込まれない。B-FT-02）
                        If place Is Nothing Then
                            ' 場所が分からないパスは休ませる単位がない（戻すと待ち行列を回し続ける）。読めなかったものとして捨てる
                            failed += 1
                            Continue For
                        End If
                        If Not _restingPlaces.ContainsKey(place) Then
                            _log.Write(LogLevel.Info, "本文索引: " & place & " が応答しないので、取り込みを " & CInt(_placeRest.TotalSeconds).ToString(Globalization.CultureInfo.InvariantCulture) & " 秒休む")
                        End If
                        _restingPlaces(place) = DateTime.UtcNow + _placeRest
                        deferred.Add(request)
                        Continue For
                    End If
                    If result.Value.Outcome = FullTextIngestOutcome.Ingested Then
                        contents.Add(result.Value.Content.WithIndexStamp(request.Size, request.LastWriteTime))
                        chars += result.Value.Content.Body.Length
                    Else
                        removed.Add(path)
                    End If
                    unwritten.Add(request)
                Catch ex As OperationCanceledException When token.IsCancellationRequested
                    Throw
                Catch ex As Exception When LocationChecker.IsExpected(ex) AndAlso Not TypeOf ex Is ArgumentException
                    ' アクセス拒否・使用中・切断・ドライブが外れているなど（想定内）。捨てる
                    failed += 1
                    _log.Write(LogLevel.Debug, "本文索引: 読めなかったので取り込まなかった: " & path & "（" & ex.GetType().Name & "）")
                Catch ex As Exception
                    ' 想定外（正規化できない文字など）。この文書だけを捨てて、まとまりの残りは続ける
                    failed += 1
                    _log.Write(LogLevel.Warning, "本文索引: 取り込めなかった文書を飛ばした: " & path, ex)
                End Try
                ' ためた本文が大きくなったら、まとまりの途中でも書く（メモリを膨らませない）
                If chars >= FullTextIngester.MaxBatchChars Then
                    If Not WriteBatch(contents, removed) Then
                        ' 書けなかった。ためた分と、まだ読んでいない残りを待ち行列へ戻す
                        Requeue(unwritten.Concat(deferred).Concat(batch.Skip(index + 1)))
                        Return
                    End If
                    ingested += contents.Count
                    removedCount += removed.Count
                    contents.Clear()
                    removed.Clear()
                    unwritten.Clear()
                    chars = 0
                End If
            Next
            If Not WriteBatch(contents, removed) Then
                Requeue(unwritten.Concat(deferred))
                Return
            End If
            ingested += contents.Count
            removedCount += removed.Count
            If deferred.Count > 0 Then
                Requeue(deferred)
                ' 全部が休んでいる場所のものなら、いちばん早く休みが明ける時刻まで始めない（待ち行列を回し続けない）
                ' （期限の切れた印は、その場所の文書に出会うまで残るので、ここで消し、これから先の時刻だけで決める）
                Dim resumeAt As DateTime? = PruneAndNextResume(_restingPlaces, DateTime.UtcNow)
                If deferred.Count = batch.Count AndAlso resumeAt.HasValue Then _ingestPausedUntil = resumeAt.Value
            End If
            Dim remaining As Integer = Ingests.Count
            _log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture, "本文索引: 取り込んだ（取り込む {0}、消す {1}、読めない {2}、残り {3}）",
                                                     ingested, removedCount, failed, remaining))
            RaiseEvent Ingested(Me, New FullTextIngestedEventArgs(ingested, removedCount, failed, remaining))
        End Function

        ''' <summary>
        ''' 読んだ中身と消す文書を書く。書けなければ記録して False（呼び出し側が、そのまとまりを待ち行列へ戻す。続けて失敗したら取り込みを止める。B-FT-03）。
        ''' </summary>
        Private Function WriteBatch(contents As List(Of FullTextContent), removed As List(Of String)) As Boolean
            If contents.Count = 0 AndAlso removed.Count = 0 Then Return True
            Try
                Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection()
                    FullTextIngester.Write(connection, contents, removed, DateTime.UtcNow.ToFileTimeUtc())
                End Using
                _writeFailures = 0
                Return True
            Catch ex As Exception When TypeOf ex Is Data.Common.DbException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 書けない（ディスクがいっぱい・使用中・壊れているなど）。壊れていたら作り直す（M3-51）。そうでなければ、間隔を空けて（倍にしていく）やり直し、
                ' 続けて失敗したら止めて知らせる
                _writeFailures += 1
                Dim stopNow As Boolean = _writeFailures >= MaxWriteFailures
                _log.Write(If(stopNow, LogLevel.Error, LogLevel.Warning),
                           "本文索引に書き込めなかった（" & (contents.Count + removed.Count).ToString(Globalization.CultureInfo.InvariantCulture) & " 件。" &
                           _writeFailures.ToString(Globalization.CultureInfo.InvariantCulture) & " 回続けて" & If(stopNow, "。取り込みを止める", "。待ち行列へ戻してやり直す") & "）", ex)
                If stopNow Then
                    Volatile.Write(_ingestStopped, 1)
                Else
                    Dim wait As TimeSpan = TimeSpan.FromTicks(Math.Min(TimeSpan.FromMinutes(1).Ticks, _writeBackoff.Ticks * (1L << Math.Min(_writeFailures - 1, 10))))
                    _ingestPausedUntil = DateTime.UtcNow + wait
                End If
                ' 壊れていれば作り直しを頼む（頼むと、止めていた取り込みも再開する。止める印を先に付けておく）
                ReportFailure(ex)
                Return False
            End Try
        End Function

        ''' <summary>取り込めなかった文書を、待ち行列の後ろへ戻す（まとまりの処理した数に数えない）。</summary>
        Private Sub Requeue(requests As IEnumerable(Of FullTextIngestRequest))
            Dim list As List(Of FullTextIngestRequest) = requests.ToList()
            If list.Count = 0 Then Return
            _requeuedInBatch += list.Count
            Ingests.AddRange(list)
        End Sub

        ''' <summary>
        ''' 変わったパスを、本文索引に当てる（作業のスレッドで）。本文索引が ON のルートがまだ決まっていなければ、知らせを捨てる（ルートが決まったときの
        ''' 突き合わせで拾う。M3-49）。
        ''' </summary>
        Private Sub ApplyChanges(paths As HashSet(Of String))
            Dim target As FullTextTarget = _target()
            If Not target.IsDetermined Then
                _log.Write(LogLevel.Debug, "本文索引: ルートがまだ決まっていないので、" & paths.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 件の知らせを捨てる（ルートが決まったら突き合わせる）")
                Return
            End If
            Dim facts As List(Of FullTextChangeFacts) = _store.Read(Function(index) FullTextChangePlanner.Gather(index, paths, target))
            Dim plan As FullTextPlan
            Try
                Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection()
                    plan = FullTextChangePlanner.Plan(connection, facts, target)
                    FullTextChangePlanner.Apply(connection, plan, _cancel.Token)
                End Using
            Catch ex As Exception When TypeOf ex Is Data.Common.DbException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 読めない・書けない（使用中・壊れているなど）。この知らせは捨てる（次の突き合わせで拾い直す。壊れていたら作り直す。M3-51）
                _log.Write(LogLevel.Warning, "本文索引に変更を当てられなかった（" & paths.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 件の知らせを捨てる）", ex)
                ReportFailure(ex)
                Return
            End Try
            ' 取り込む対象から外れたもの（まだ取り込んでいない文書も）は、取り込みの待ち行列から外す
            ApplyQueue(plan)
            If Not plan.IsEmpty Then
                _log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture, "本文索引: 変更を当てた（消す {0}、パスを書き換える {1}、取り込む {2}）",
                                                         plan.Deletions.Count, plan.Renames.Count, plan.Ingests.Count))
            End If
            RaiseEvent Applied(Me, New FullTextAppliedEventArgs(plan))
            RaiseEvent ProgressChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>知らせを受けるのをやめ、作業のスレッドを止める（待っている知らせは捨てる）。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            RemoveHandler _store.Journal.Touched, AddressOf OnTouched
            RemoveHandler Ingests.Added, AddressOf OnIngestsAdded
            _cancel.Cancel()
            ' 作業のスレッドは、取り消しを受けて終わる（例外は中で記録している）。当てている途中なら、終わるまで少し待つ
            If Not _worker.Wait(TimeSpan.FromSeconds(5)) Then _log.Write(LogLevel.Warning, "本文索引の作業のスレッドが 5 秒で止まらなかった")
            _cancel.Dispose()
            _signal.Dispose()
            ' 検索で使い回していた読む接続を閉じる（ファイルを開いたままにしない）
            _database.ReleaseReadConnections()
        End Sub

    End Class

End Namespace
