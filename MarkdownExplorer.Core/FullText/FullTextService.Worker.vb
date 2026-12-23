Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ' 本文索引のサービスのうち、作業のスレッドの本体（待つ・当てる・突き合わせる・取り込むの順番）。（FullTextService の一部。クラスの説明は FullTextService.vb に書く。部分クラスの XML コメントは 1 つだけ）
    Partial Public NotInheritable Class FullTextService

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

    End Class

End Namespace
