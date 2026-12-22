Imports System.Collections.Concurrent
Imports MarkdownExplorer.Core.Logging

Namespace FileSystem

    ''' <summary>場所の確かめの結果（<see cref="LocationProbe"/>）。</summary>
    Public NotInheritable Class LocationProbeResult

        Public Sub New(status As LocationStatus, entry As FileEntry, Optional timedOut As Boolean = False, Optional placeUnreachable As Boolean = False)
            Me.Status = status
            Me.Entry = entry
            Me.TimedOut = timedOut
            Me.PlaceUnreachable = placeUnreachable OrElse (timedOut AndAlso status = LocationStatus.Unavailable)
        End Sub

        ''' <summary>
        ''' 「未接続」の原因が、場所（ドライブ・共有）そのものに届かないこと（時間切れ・切断・ドライブの準備ができていない・ドライブがない）。共有違反など、その項目だけの失敗では
        ''' False（同じ場所のほかの項目を、まとめて未接続にしない）。
        ''' </summary>
        Public ReadOnly Property PlaceUnreachable As Boolean

        Public ReadOnly Property Status As LocationStatus

        ''' <summary>読めた項目（属性・大きさ・更新日時）。読めなかった（アクセス拒否なども）・確かめなかったときは Nothing。</summary>
        Public ReadOnly Property Entry As FileEntry

        ''' <summary>時間内に確かめ終わらなかった（<see cref="Status"/> は「未接続」）。</summary>
        Public ReadOnly Property TimedOut As Boolean

    End Class

    ''' <summary>
    ''' 場所の状態の確かめ（02 §2.7 の「場所の状態」。M2-00a）。サイドバー・候補表示・開く前の確かめ（M2 のプレビュー、M3 の右クリックメニューも）が使う。
    '''
    ''' - 未接続のルートの中（呼び出し側が渡す関数で判定する）は、読まずに「未接続」にする。
    ''' - それ以外は、属性・大きさ・更新日時を読み（中身は読まないので、クラウドのみのファイルもダウンロードしない）、読めなければ、その失敗から
    '''   <see cref="LocationChecker.Classify"/> で見分ける（パスは読み直さない）。
    ''' - 場所（<see cref="ReadGate.PlaceOf"/> と同じ鍵。UNC は共有、ドライブは文字）ごとに、まず 1 本だけ確かめ（先頭の確かめ）、ほかは待つ。先頭の確かめが
    '''   「未接続」なら、待っていたものは読まずにまとめて「未接続」にする。届いた（ある・見つからない）なら、残りを <see cref="PlaceParallelism"/> 本までで
    '''   確かめる。止まった共有に項目が何十あっても、塞がれる確かめの I/O は 1 本（B-FS-01）。確かめは専用のスレッド（スレッドプールを使わない）で動かす。
    ''' - 確かめている途中のパスは、重ねて確かめずに前の確かめを待つ（止まった場所で、塞がれるスレッドを積み上げない）。確かめは時間を区切って待ち、
    '''   時間切れは「未接続」（<see cref="LocationProbeResult.TimedOut"/>）にする。時間切れの後も、確かめ自体は裏で終わるまで続く（その間に同じパスを
    '''   確かめれば、それを待つ）。
    ''' </summary>
    Public NotInheritable Class LocationProbe

        ''' <summary>一覧（サイドバー・候補表示）の表示のために待つ上限。</summary>
        Public Shared ReadOnly ListTimeout As TimeSpan = TimeSpan.FromSeconds(2)

        ''' <summary>開く前の確かめで待つ上限（02 §2.7 の接続確認と同じ 5 秒）。</summary>
        Public Shared ReadOnly OpenTimeout As TimeSpan = TimeSpan.FromSeconds(5)

        ''' <summary>届くと分かった場所で、同時に確かめる数の上限。</summary>
        Public Const PlaceParallelism As Integer = 4

        Private NotInheritable Class PlaceState
            Public ReadOnly Gate As New Object()
            ''' <summary>先頭の確かめの結果（確かめている間だけ。終わったら Nothing に戻す）。</summary>
            Public Scout As Task(Of LocationProbeResult)
            Public ReadOnly Slots As New Threading.SemaphoreSlim(PlaceParallelism, PlaceParallelism)
        End Class

        Private ReadOnly _places As New ConcurrentDictionary(Of String, PlaceState)(StringComparer.OrdinalIgnoreCase)

        Private Shared ReadOnly UnavailableResult As New LocationProbeResult(LocationStatus.Unavailable, Nothing, placeUnreachable:=True)
        ''' <summary>想定外の失敗（その項目だけの失敗。場所に届かないとは言えない）。</summary>
        Private Shared ReadOnly FailedResult As New LocationProbeResult(LocationStatus.Unavailable, Nothing)
        Private Shared ReadOnly TimedOutResult As New LocationProbeResult(LocationStatus.Unavailable, Nothing, timedOut:=True)

        Private ReadOnly _entries As IFileEntryReader
        Private ReadOnly _attributes As IFileAttributesReader
        Private ReadOnly _isInUnavailableRoot As Func(Of String, Boolean)
        Private ReadOnly _log As ILog
        ''' <summary>
        ''' 確かめている途中のパスと、その確かめ。Lazy に包んで、並べて登録しても確かめを 1 回だけ始める（ConcurrentDictionary.GetOrAdd は、競ったときに
        ''' 作る関数を複数回呼ぶことがあり、負けた側の確かめが重ねて動くため）。
        ''' </summary>
        Private ReadOnly _pending As New ConcurrentDictionary(Of String, Lazy(Of Task(Of LocationProbeResult)))(StringComparer.OrdinalIgnoreCase)

        ''' <param name="entries">項目の情報を読む（本体の Platform の実装。テストでは偽物）。</param>
        ''' <param name="attributes">見つからないときに、ドライブ・共有の有無を読む。</param>
        ''' <param name="isInUnavailableRoot">path が未接続の索引のルートの中か（Nothing なら見ない）。</param>
        Public Sub New(entries As IFileEntryReader, attributes As IFileAttributesReader, isInUnavailableRoot As Func(Of String, Boolean), Optional log As ILog = Nothing)
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            If attributes Is Nothing Then Throw New ArgumentNullException(NameOf(attributes))
            _entries = entries
            _attributes = attributes
            _isInUnavailableRoot = isInUnavailableRoot
            _log = If(log, DirectCast(NullLog.Instance, ILog))
        End Sub

        ''' <summary>
        ''' 確かめを始める（同じパスを確かめている途中なら、その確かめを返す）。待たずに戻る。readInsideUnavailableRoot が True なら、未接続のルートの中でも
        ''' 読みに行く（未接続のルートの項目を開く前に、つながったかを確かめるとき）。
        ''' </summary>
        Public Function Start(path As String, Optional readInsideUnavailableRoot As Boolean = False) As Task(Of LocationProbeResult)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If Not readInsideUnavailableRoot AndAlso _isInUnavailableRoot IsNot Nothing AndAlso _isInUnavailableRoot(path) Then Return Task.FromResult(UnavailableResult)
            Dim created As Lazy(Of Task(Of LocationProbeResult)) = NewPending(path)
            Dim entry As Lazy(Of Task(Of LocationProbeResult)) = _pending.GetOrAdd(path, created)
            ' ほかの呼び出しが始めて終わった確かめが残っていることがある（取り除く処理〔NewPending の ContinueWith〕がまだ動いていない）。その古い
            ' 結果は返さず、外して始め直す（ファイルを作った・つながり直した後に、古い結果を返さない。始め直すのは 1 回だけ）
            If Not ReferenceEquals(entry, created) AndAlso entry.Value.IsCompleted Then
                RemovePending(path, entry)
                created = NewPending(path)
                entry = _pending.GetOrAdd(path, created)
            End If
            ' この呼び出しで始めた確かめがすぐに終わったときは、次の呼び出しのために外す
            If entry.Value.IsCompleted Then RemovePending(path, entry)
            Return entry.Value
        End Function

        ''' <summary>path の確かめを外す（entry が今も登録されているものと同じときだけ。ほかの呼び出しが登録した新しい確かめは外さない）。</summary>
        Private Sub RemovePending(path As String, entry As Lazy(Of Task(Of LocationProbeResult)))
            DirectCast(_pending, ICollection(Of KeyValuePair(Of String, Lazy(Of Task(Of LocationProbeResult))))).Remove(
                New KeyValuePair(Of String, Lazy(Of Task(Of LocationProbeResult)))(path, entry))
        End Sub

        ''' <summary>終わった確かめを、確かめている途中の一覧に残す（取り除く処理がまだ動いていない状態を作る。テスト用）。</summary>
        Friend Sub LeaveCompletedForTest(path As String, result As LocationProbeResult)
            _pending(path) = New Lazy(Of Task(Of LocationProbeResult))(Function() Task.FromResult(result))
        End Sub

        ''' <summary>paths を並べて確かめ、timeout まで待つ（呼んだスレッドを塞ぐので、UI スレッドからは呼ばない）。パス（大文字小文字を区別しない）→ 結果。</summary>
        Public Function Check(paths As IEnumerable(Of String), timeout As TimeSpan) As Dictionary(Of String, LocationProbeResult)
            If paths Is Nothing Then Throw New ArgumentNullException(NameOf(paths))
            Dim checks As New Dictionary(Of String, Task(Of LocationProbeResult))(StringComparer.OrdinalIgnoreCase)
            For Each path As String In paths
                If Not String.IsNullOrEmpty(path) AndAlso Not checks.ContainsKey(path) Then checks(path) = Start(path)
            Next
            If checks.Count > 0 Then
                Try
                    Task.WaitAll(checks.Values.Cast(Of Task)().ToArray(), timeout)
                Catch ex As AggregateException
                    ' 確かめは失敗を結果にして返すので、ここに来るのは想定外のとき（下で「未接続」にする）
                    _log.Write(LogLevel.Warning, "場所を確かめる途中で想定外のエラー", ex)
                End Try
            End If
            Dim result As New Dictionary(Of String, LocationProbeResult)(StringComparer.OrdinalIgnoreCase)
            For Each pair As KeyValuePair(Of String, Task(Of LocationProbeResult)) In checks
                result(pair.Key) = ResultOf(pair.Value)
            Next
            Return result
        End Function

        ''' <summary>path を確かめ、timeout まで待つ（スレッドを塞がずに待つ）。readInsideUnavailableRoot は <see cref="Start"/> と同じ。</summary>
        Public Async Function CheckAsync(path As String, timeout As TimeSpan, Optional readInsideUnavailableRoot As Boolean = False) As Task(Of LocationProbeResult)
            Dim check As Task(Of LocationProbeResult) = Start(path, readInsideUnavailableRoot)
            If check.IsCompleted Then Return ResultOf(check)
            ' 確かめが先に終わったら、待ちのタイマーを止める（候補表示などで続けて呼んでも、タイマーを残さない）
            Using delay As New Threading.CancellationTokenSource()
                Await Task.WhenAny(check, Task.Delay(timeout, delay.Token)).ConfigureAwait(False)
                delay.Cancel()
            End Using
            Return ResultOf(check)
        End Function

        ''' <summary>確かめのタスクの結果（終わっていなければ時間切れ、想定外の失敗なら「未接続」）。</summary>
        Private Function ResultOf(check As Task(Of LocationProbeResult)) As LocationProbeResult
            Select Case check.Status
                Case TaskStatus.RanToCompletion
                    Return check.Result
                Case TaskStatus.Faulted, TaskStatus.Canceled
                    Return UnavailableResult
                Case Else
                    Return TimedOutResult
            End Select
        End Function

        ''' <summary>
        ''' 確かめの登録を作る。確かめは、登録が決まって最初に値を読んだときに UI スレッドの外で始め、終わったら確かめている途中の一覧から外す
        ''' （登録で負けた側の Lazy は読まれないので、確かめは始まらない）。
        ''' </summary>
        Private Function NewPending(path As String) As Lazy(Of Task(Of LocationProbeResult))
            Dim entry As Lazy(Of Task(Of LocationProbeResult)) = Nothing
            entry = New Lazy(Of Task(Of LocationProbeResult))(
                Function()
                    ' 場所ごとの絞りは ProbeInPlaceAsync（UI スレッドでは何も読まない）
                    Dim check As Task(Of LocationProbeResult) = Task.Run(Function() ProbeInPlaceAsync(path))
                    check.ContinueWith(Sub(done) RemovePending(path, entry), TaskScheduler.Default)
                    Return check
                End Function)
            Return entry
        End Function

        ''' <summary>専用のスレッドで 1 回確かめる（スレッドプールを塞がない）。</summary>
        Private Function ProbeOnDedicatedThread(path As String) As Task(Of LocationProbeResult)
            Return Task.Factory.StartNew(Function() Probe(path), Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
        End Function

        ''' <summary>
        ''' 場所ごとの絞りをかけて確かめる。場所の先頭の確かめはすぐ始め、同じ場所のほかの確かめは先頭の結果を待つ（未接続ならまとめて未接続、届くなら残りを
        ''' <see cref="PlaceParallelism"/> 本までで確かめる）。場所が分からないパス（相対パスなど）は絞らない。
        ''' </summary>
        Private Async Function ProbeInPlaceAsync(path As String) As Task(Of LocationProbeResult)
            Dim key As String = ReadGate.PlaceOf(path)
            If key Is Nothing Then Return Await ProbeOnDedicatedThread(path).ConfigureAwait(False)
            Dim state As PlaceState = _places.GetOrAdd(key, Function(k) New PlaceState())
            Dim source As TaskCompletionSource(Of LocationProbeResult) = Nothing
            Dim scout As Task(Of LocationProbeResult)
            SyncLock state.Gate
                If state.Scout Is Nothing Then
                    source = New TaskCompletionSource(Of LocationProbeResult)()
                    state.Scout = source.Task
                End If
                scout = state.Scout
            End SyncLock
            If source IsNot Nothing Then
                ' この確かめが、場所の先頭。終わったら、次に来た確かめが新しい先頭になる
                Dim own As LocationProbeResult
                Try
                    own = Await ProbeOnDedicatedThread(path).ConfigureAwait(False)
                Catch ex As Exception
                    _log.Write(LogLevel.Warning, "場所を確かめる途中で想定外のエラー: " & path, ex)
                    own = FailedResult
                End Try
                SyncLock state.Gate
                    state.Scout = Nothing
                End SyncLock
                source.SetResult(own)
                Return own
            End If
            Dim first As LocationProbeResult = Await scout.ConfigureAwait(False)
            ' 先頭が届かなかった場所は、読まずにまとめて未接続にする
            If first.Status = LocationStatus.Unavailable AndAlso first.PlaceUnreachable Then Return UnavailableResult
            Await state.Slots.WaitAsync().ConfigureAwait(False)
            Try
                Return Await ProbeOnDedicatedThread(path).ConfigureAwait(False)
            Finally
                state.Slots.Release()
            End Try
        End Function

        Private Function Probe(path As String) As LocationProbeResult
            Try
                Dim failure As Exception
                Try
                    Return New LocationProbeResult(LocationStatus.Available, _entries.GetEntry(path))
                Catch ex As Exception When LocationChecker.IsExpected(ex)
                    ' 見つからない・切断・アクセス拒否・パスの形が不正など。その失敗から見分ける（パスは読み直さない）
                    failure = ex
                End Try
                Dim status As LocationStatus = LocationChecker.Classify(_attributes, path, failure)
                Return New LocationProbeResult(status, Nothing, placeUnreachable:=status = LocationStatus.Unavailable AndAlso LocationChecker.IsPlaceUnreachable(failure))
            Catch ex As Exception
                ' 想定外。記録して「未接続」にする（ほかの場所の確かめは続ける）
                _log.Write(LogLevel.Warning, "場所を確かめられなかった: " & path, ex)
                Return FailedResult
            End Try
        End Function

    End Class

End Namespace
