Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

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
    Partial Public NotInheritable Class FullTextService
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
