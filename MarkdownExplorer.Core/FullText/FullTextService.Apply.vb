Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ' 本文索引のサービスのうち、名前索引との突き合わせ・作り直し・変更の当て方。（FullTextService の一部。クラスの説明は FullTextService.vb に書く。部分クラスの XML コメントは 1 つだけ）
    Partial Public NotInheritable Class FullTextService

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

    End Class

End Namespace
