Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ' 本文索引のサービスのうち、待ち行列の文書の取り込み。（FullTextService の一部。クラスの説明は FullTextService.vb に書く。部分クラスの XML コメントは 1 つだけ）
    Partial Public NotInheritable Class FullTextService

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

    End Class

End Namespace
