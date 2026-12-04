Imports System.Threading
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

    ''' <summary>
    ''' 本文索引のサービス（02 §3.9、04 §6。M3-02）。名前索引で変わったパス（<see cref="ChangeJournal.Touched"/>。変更監視・閲覧時補正・アプリ内のファイル操作）
    ''' を集め、知らせが止んでから（<see cref="QuietPeriod"/>。続いても <see cref="MaxDelay"/> で）作業のスレッドで、名前索引と取り込み済みの文書を突き合わせ
    ''' （<see cref="FullTextChangePlanner"/>）、消す・パスを書き換えるを当て、取り込む文書を <see cref="Ingests"/> に入れる（取り込むのは M3-03）。
    ''' スキャンで変わった項目は知らせが来ないので、スキャンの後の突き合わせ（M3-03a）で拾う。
    ''' 失敗（ファイルを読めない・書けないなど）は記録して、その知らせを捨てる（次の突き合わせで拾い直す）。
    ''' </summary>
    Public NotInheritable Class FullTextService
        Implements IDisposable

        ''' <summary>最後の知らせから、当てるまでの待ち（エディタの保存などで続けて届く知らせを 1 回にまとめる）。</summary>
        Public Shared ReadOnly QuietPeriod As TimeSpan = TimeSpan.FromMilliseconds(500)

        ''' <summary>知らせが続いても、最初の知らせからこれだけたてば当てる。</summary>
        Public Shared ReadOnly MaxDelay As TimeSpan = TimeSpan.FromSeconds(5)

        Private ReadOnly _database As FullTextDatabase
        Private ReadOnly _store As IndexStore
        Private ReadOnly _target As Func(Of FullTextTarget)
        Private ReadOnly _log As ILog
        Private ReadOnly _quiet As TimeSpan
        Private ReadOnly _maxDelay As TimeSpan
        Private ReadOnly _gate As New Object()
        Private _pending As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Private _firstPending As DateTime
        Private _lastPending As DateTime
        Private ReadOnly _signal As New SemaphoreSlim(0)
        Private ReadOnly _cancel As New CancellationTokenSource()
        Private ReadOnly _worker As Task
        Private _disposed As Integer

        ''' <param name="database">開いた本文索引（<see cref="FullTextDatabase.OpenOrRecreate"/> の後）。</param>
        ''' <param name="store">名前索引（変わったパスの知らせを受け、今の状態を読む）。</param>
        ''' <param name="target">取り込む対象の判定（当てるたびに呼ぶ。設定・ルートが変わっても、今の判定で決める）。</param>
        ''' <param name="quietPeriod">知らせが止んでから当てるまでの待ち（テストで短くする。既定は <see cref="QuietPeriod"/>）。</param>
        Public Sub New(database As FullTextDatabase, store As IndexStore, target As Func(Of FullTextTarget), log As ILog,
                       Optional quietPeriod As TimeSpan? = Nothing, Optional maxDelay As TimeSpan? = Nothing)
            If database Is Nothing Then Throw New ArgumentNullException(NameOf(database))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
            _database = database
            _store = store
            _target = target
            _log = If(log, CType(NullLog.Instance, ILog))
            _quiet = If(quietPeriod, FullTextService.QuietPeriod)
            _maxDelay = If(maxDelay, FullTextService.MaxDelay)
            AddHandler _store.Journal.Touched, AddressOf OnTouched
            _worker = Task.Run(AddressOf RunAsync)
        End Sub

        ''' <summary>取り込む文書の待ち行列（取り込むのは M3-03）。</summary>
        Public ReadOnly Property Ingests As New FullTextIngestQueue()

        ''' <summary>本文索引の変更を当て終えた（作業のスレッドで起きる。テストと記録に使う）。</summary>
        Public Event Applied As EventHandler(Of FullTextAppliedEventArgs)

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
            If Not first Then Return
            Try
                _signal.Release()
            Catch ex As ObjectDisposedException
                ' 止めている途中に届いた（索引を書き換えるまとまりの中から呼ばれるので、例外を外へ出さない。止めた後の知らせは要らない）
            End Try
        End Sub

        Private Async Function RunAsync() As Task
            Dim token As CancellationToken = _cancel.Token
            While Not token.IsCancellationRequested
                Try
                    Await _signal.WaitAsync(token).ConfigureAwait(False)
                    ' 知らせが止むまで待つ（続いても、最初の知らせから上限まで）
                    Do
                        Dim wait As TimeSpan
                        SyncLock _gate
                            Dim now As DateTime = DateTime.UtcNow
                            Dim quietUntil As DateTime = _lastPending + _quiet
                            Dim limit As DateTime = _firstPending + _maxDelay
                            Dim due As DateTime = If(quietUntil < limit, quietUntil, limit)
                            wait = due - now
                        End SyncLock
                        If wait <= TimeSpan.Zero Then Exit Do
                        Await Task.Delay(wait, token).ConfigureAwait(False)
                    Loop
                    Dim paths As HashSet(Of String)
                    SyncLock _gate
                        paths = _pending
                        _pending = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                    End SyncLock
                    If paths.Count > 0 Then ApplyChanges(paths)
                Catch ex As OperationCanceledException When token.IsCancellationRequested
                    Exit While
                Catch ex As Exception
                    ' 想定外（記録して続ける。作業のスレッドを止めない）
                    _log.Write(LogLevel.Error, "本文索引の変更を当てる途中で想定外のエラー", ex)
                End Try
            End While
        End Function

        ''' <summary>変わったパスを、本文索引に当てる（作業のスレッドで）。</summary>
        Private Sub ApplyChanges(paths As HashSet(Of String))
            Dim target As FullTextTarget = _target()
            Dim facts As List(Of FullTextChangeFacts) = _store.Read(Function(index) FullTextChangePlanner.Gather(index, paths, target))
            Dim plan As FullTextPlan
            Try
                Using connection As Microsoft.Data.Sqlite.SqliteConnection = _database.OpenConnection()
                    plan = FullTextChangePlanner.Plan(connection, facts, target)
                    FullTextChangePlanner.Apply(connection, plan)
                End Using
            Catch ex As Exception When TypeOf ex Is Data.Common.DbException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 読めない・書けない（使用中・壊れているなど）。この知らせは捨てる（次の突き合わせで拾い直す。壊れていたら作り直す経路は M3-11）
                _log.Write(LogLevel.Warning, "本文索引に変更を当てられなかった（" & paths.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " 件の知らせを捨てる）", ex)
                Return
            End Try
            ' 取り込む対象から外れたもの（まだ取り込んでいない文書も）は、取り込みの待ち行列から外す
            For Each document As FullTextDocument In plan.Deletions
                Ingests.Remove(document.Path)
            Next
            For Each path As String In plan.Excluded
                Ingests.Remove(path)
            Next
            For Each folder As String In plan.ExcludedFolders
                Ingests.RemoveUnder(folder)
            Next
            Ingests.AddRange(plan.Ingests)
            If Not plan.IsEmpty Then
                _log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture, "本文索引: 変更を当てた（消す {0}、パスを書き換える {1}、取り込む {2}）",
                                                         plan.Deletions.Count, plan.Renames.Count, plan.Ingests.Count))
            End If
            RaiseEvent Applied(Me, New FullTextAppliedEventArgs(plan))
        End Sub

        ''' <summary>知らせを受けるのをやめ、作業のスレッドを止める（待っている知らせは捨てる）。</summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            RemoveHandler _store.Journal.Touched, AddressOf OnTouched
            _cancel.Cancel()
            ' 作業のスレッドは、取り消しを受けて終わる（例外は中で記録している）。当てている途中なら、終わるまで少し待つ
            If Not _worker.Wait(TimeSpan.FromSeconds(5)) Then _log.Write(LogLevel.Warning, "本文索引の作業のスレッドが 5 秒で止まらなかった")
            _cancel.Dispose()
            _signal.Dispose()
        End Sub

    End Class

End Namespace
