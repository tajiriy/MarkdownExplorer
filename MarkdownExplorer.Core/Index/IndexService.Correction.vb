Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>このフォルダ以下の再スキャンの結果の種類（<see cref="IndexService.RescanFolderAsync"/>）。</summary>
    Public Enum FolderRescanOutcome
        ''' <summary>配下を再スキャンした。</summary>
        Rescanned
        ''' <summary>ルートそのものだったので、ルートの再スキャンを予約した。</summary>
        RootQueued
        ''' <summary>行わなかった（索引の外・除外・未接続・起動の途中・更新を止めている間・列挙できなかった）。</summary>
        NotRescanned
    End Enum

    ''' <summary>このフォルダ以下の再スキャンの結果（M3-26a）。</summary>
    Public NotInheritable Class FolderRescanResult

        Public Shared ReadOnly NotRescanned As New FolderRescanResult(FolderRescanOutcome.NotRescanned, Nothing)

        Public Sub New(outcome As FolderRescanOutcome, scan As RootScanResult)
            Me.Outcome = outcome
            Me.Scan = scan
        End Sub

        Public ReadOnly Property Outcome As FolderRescanOutcome

        ''' <summary>スキャンの結果（配下を再スキャンしたとき・列挙できなかったとき。ほかは Nothing）。</summary>
        Public ReadOnly Property Scan As RootScanResult

    End Class

    ' 索引のサービスのうち、表示したフォルダの閲覧時補正（02 §2.5）と、開けなかった項目の削除（02 §2.7）。差分を当てる処理は CorrectionApplier、
    ' 範囲の判定は IndexScope（M2-00b で IndexService.vb から分けた）。
    Partial Public NotInheritable Class IndexService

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
        ''' アプリ内のファイル操作の結果を、索引へすぐに反映する（02 §2.5 の表の「アプリ内のファイル操作」・§5.4。M3-18）。
        ''' folders は、項目を足した・消したフォルダ（コピー・移動の先と元、消した項目の親、新しいフォルダを作った場所）で、直下を列挙し直して当てる
        ''' （<see cref="CorrectFolderAsync"/> と同じ。現れたフォルダは配下をスキャンし、消えたフォルダは配下ごと消す）。renames は名前の変更（変更前 →
        ''' 変更後）で、変更監視と同じ経路で当てる（フォルダの配下と本文索引の文書を、パスだけ書き換えて保つ。<see cref="ChangeBatcher.PostOperation"/>）。
        ''' どちらも書き換えた項目を変更の記録（<see cref="IndexStore.Journal"/>）に残すので、走っているスキャンが遅れて届いた列挙の結果で巻き戻さない
        ''' （M1-46）。UI スレッドの外で（folders は 1 本のスレッドで順に）行い、すぐに戻る（folders の反映が終わる Task を返す。名前の変更は次のまとまりで
        ''' 当たる。取りこぼしたら、そのルートを再スキャンする）。索引の外・未接続の
        ''' ルート・起動の途中・更新を止めている間は何もしない。例外は投げない（失敗は記録する）。
        ''' </summary>
        Public Function ReflectFileOperation(folders As IEnumerable(Of String), Optional renames As IEnumerable(Of KeyValuePair(Of String, String)) = Nothing) As Task
            If folders Is Nothing Then Throw New ArgumentNullException(NameOf(folders))
            If HoldReason IsNot Nothing OrElse Volatile.Read(_disposed) <> 0 Then Return Task.CompletedTask
            Dim batcher As ChangeBatcher = _batcher
            If renames IsNot Nothing AndAlso batcher IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, String) In renames
                    Try
                        If pair.Key IsNot Nothing AndAlso pair.Value IsNot Nothing Then batcher.PostOperation(FileChangeKind.Renamed, pair.Value, pair.Key)
                    Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is ObjectDisposedException
                        _log.Write(LogLevel.Warning, "名前の変更を索引に反映できなかった: " & pair.Key & " → " & pair.Value, ex)
                    End Try
                Next
            End If
            ' 1 本のスレッドで順に補正する（検索結果で親の違う項目を大量に消しても、フォルダの数だけ同時に列挙しない）
            Dim targets As List(Of String) = folders.Where(Function(path) path IsNot Nothing).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            If targets.Count = 0 Then Return Task.CompletedTask
            Return Task.Run(
                Sub()
                    For Each folder As String In targets
                        If Volatile.Read(_disposed) <> 0 Then Exit For
                        CorrectFolder(folder)
                    Next
                End Sub)
        End Function

        ''' <summary>
        ''' フォルダ folder の配下を再スキャンする（右クリックの「このフォルダ以下を再スキャン」。02 §2.5。M3-26a）。ルートの再スキャンと同じく、差分を当てて、
        ''' 今回見なかった配下の項目を消す（列挙できなかったフォルダの配下と、スキャンの間にほかの経路が変えた項目は残す。<see cref="RootScanner.RescanFolder"/>）。
        ''' 作業のスレッドで（走っているスキャンの後に）行い、終わったら結果で終わる Task を返す。ルートそのものなら、ルートの再スキャンを予約する
        ''' （<see cref="FolderRescanOutcome.RootQueued"/>）。索引の外・除外したフォルダ・未接続のルート・起動の途中・更新を止めている間は行わない
        ''' （<see cref="FolderRescanOutcome.NotRescanned"/>）。例外は投げない（失敗は記録して、行わなかったとして返す）。
        ''' </summary>
        Public Function RescanFolderAsync(folder As String) As Task(Of FolderRescanResult)
            Dim completion As New TaskCompletionSource(Of FolderRescanResult)()
            Dim normalized As String = FolderPath.Normalize(folder)
            If normalized Is Nothing OrElse HoldReason IsNot Nothing OrElse Volatile.Read(_disposed) <> 0 Then
                completion.SetResult(FolderRescanResult.NotRescanned)
                Return completion.Task
            End If
            Enqueue(New WorkItem(
                Sub()
                    Try
                        completion.TrySetResult(RescanFolder(normalized))
                    Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                        _log.Write(LogLevel.Error, "フォルダの配下を再スキャンする途中で想定外のエラー: " & normalized, ex)
                        completion.TrySetResult(FolderRescanResult.NotRescanned)
                    Finally
                        ' どの経路でも完了させる（取り消された〔終了中〕ときも）
                        completion.TrySetResult(FolderRescanResult.NotRescanned)
                    End Try
                End Sub))
            ' 列に入れる前後に破棄された（終了中）なら、項目は走らないので、ここで完了させる
            If Volatile.Read(_disposed) <> 0 Then completion.TrySetResult(FolderRescanResult.NotRescanned)
            Return completion.Task
        End Function

        ''' <summary><see cref="RescanFolderAsync"/> の本体（作業のスレッドで行う。テストからも呼ぶ）。</summary>
        Friend Function RescanFolder(folder As String) As FolderRescanResult
            Dim store As IndexStore = Me.Store
            Dim monitor As RootConnectionMonitor = Connections
            Dim normalized As String = FolderPath.Normalize(folder)
            If store Is Nothing OrElse monitor Is Nothing OrElse normalized Is Nothing OrElse HoldReason IsNot Nothing Then Return FolderRescanResult.NotRescanned
            Dim layout As RootLayout
            Dim rules As RuleSet
            Dim root As IndexRoot
            Dim rootFolder As String
            SyncLock _gate
                layout = _registry.Layout
                rules = _registry.Rules
                If layout Is Nothing Then Return FolderRescanResult.NotRescanned
                root = layout.OwnerOf(normalized)
                If root Is Nothing Then Return FolderRescanResult.NotRescanned
                rootFolder = layout.PathOf(root)
                If Not _registry.HasRootId(rootFolder) Then Return FolderRescanResult.NotRescanned
            End SyncLock
            If monitor.StateOf(root) <> RootConnectionState.Connected Then Return FolderRescanResult.NotRescanned
            If String.Equals(rootFolder, normalized, StringComparison.OrdinalIgnoreCase) Then
                RescanNow(root)
                Return New FolderRescanResult(FolderRescanOutcome.RootQueued, Nothing)
            End If
            ' 除外したフォルダ・中に降りないフォルダ・索引にないフォルダは行わない
            Dim policy As ChildPolicy? = store.Read(Function(index) IndexScope.PolicyOf(index, layout, rules, root, rootFolder, normalized))
            If Not policy.HasValue Then Return FolderRescanResult.NotRescanned
            Dim result As RootScanResult = New RootScanner(_enumerator, rules, layout, _log).RescanFolder(store, root, rootFolder, normalized, policy.Value, _cancel.Token)
            If result.TimedOut Then
                _monitor.MarkUnavailable(root, RootConnectionState.Disconnected, result.RootError)
            ElseIf result.BatchError IsNot Nothing Then
                ' 索引に当てる途中で失敗した（消すのはやめている）。行えなかったとして返す
                _log.Write(LogLevel.Warning, "フォルダの配下を再スキャンする途中で、索引に当てられなかった: " & normalized, result.BatchError)
                Return New FolderRescanResult(FolderRescanOutcome.NotRescanned, result)
            ElseIf result.RootAvailable Then
                _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "フォルダの配下を再スキャンした: {0}（追加 {1}・更新 {2}・削除 {3}、{4:F1} 秒）",
                                                        normalized, result.EntryCount, result.UpdatedCount, result.RemovedCount, result.Duration.TotalSeconds))
                If result.EntryCount + result.UpdatedCount + result.RemovedCount > 0 Then RaiseStatusChanged()
            End If
            Return New FolderRescanResult(If(result.RootAvailable, FolderRescanOutcome.Rescanned, FolderRescanOutcome.NotRescanned), result)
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
                    layout = _registry.Layout
                    rules = _registry.Rules
                    If layout Is Nothing Then Return result
                    root = layout.OwnerOf(normalized)
                    If root Is Nothing Then Return result
                    rootFolder = layout.PathOf(root)
                    If Not _registry.TryGetRootId(rootFolder, rootId) Then Return result
                    If _correcting.ContainsKey(normalized) Then
                        ' 走っている補正が終わった後に、もう一度行う
                        _correcting(normalized) = True
                        Return result
                    End If
                    _correcting.Add(normalized, False)
                End SyncLock
                Dim finished As Boolean = False
                Try
                    Do
                        If monitor.StateOf(root) <> RootConnectionState.Connected Then Return result
                        CorrectOnce(store, layout, rules, root, rootFolder, rootId, normalized, result)
                        ' 走っている間に、もう一度頼まれていたら繰り返す。頼みの確認と、走っている印の取り除きは同じロックの中で行う
                        ' （間に別の頼みが入ると、「もう一度」の頼みが取りこぼされる。B-IX-07）
                        SyncLock _gate
                            If Not _correcting(normalized) Then
                                _correcting.Remove(normalized)
                                finished = True
                                Exit Do
                            End If
                            _correcting(normalized) = False
                        End SyncLock
                    Loop
                Finally
                    If Not finished Then
                        SyncLock _gate
                            _correcting.Remove(normalized)
                        End SyncLock
                    End If
                End Try
            Catch ex As OperationCanceledException
                ' 終了中
            Catch ex As ObjectDisposedException
                ' 終了中
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is EnumerationTimeoutException
                ' 想定内（アクセス拒否・切断など）。スタックトレースを付けずに 1 行で記録する（04 §12）
                _log.Write(LogLevel.Info, "表示したフォルダを列挙し直せないので、索引に反映しなかった: " & folder & "（" & ErrorReport.Brief(ex) & "）")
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
                store.Submit(Sub(index) CorrectionApplier.Apply(index, journal, since, layout, rules, root, rootFolder, rootId, folder, entries, pass), _cancel.Token).GetAwaiter().GetResult()
            Finally
                journal.EndSession()
            End Try
            If pass.Skipped > 0 Then _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "名前・パスが長すぎるなどで、索引に足せなかった項目が {0} 件ある: {1}", pass.Skipped, folder))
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

    End Class

End Namespace
