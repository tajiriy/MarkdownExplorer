Imports MarkdownExplorer.Core.Rules
Imports System.Threading

Namespace Index

    ''' <summary>設定の差し替えを始めるときに写す、台帳の中身（<see cref="RootRegistry.BeginApply"/>）。</summary>
    Friend NotInheritable Class ApplyStart

        Public Sub New(oldLayout As RootLayout, oldRoots As List(Of IndexRoot), previous As List(Of SnapshotRoot), cancelled As List(Of String))
            Me.OldLayout = oldLayout
            Me.OldRoots = oldRoots
            Me.Previous = previous
            Me.Cancelled = cancelled
        End Sub

        Public ReadOnly Property OldLayout As RootLayout
        Public ReadOnly Property OldRoots As List(Of IndexRoot)
        Public ReadOnly Property Previous As List(Of SnapshotRoot)

        ''' <summary>差し替えのために止めた再スキャンのルート（キー）。台帳からは取り除いてある。</summary>
        Public ReadOnly Property Cancelled As List(Of String)

    End Class

    ''' <summary>すべて再構築の対象（<see cref="RootRegistry.PrepareRebuild"/>）。</summary>
    Friend NotInheritable Class RebuildPlan

        Public Sub New(targets As List(Of IndexRoot), ids As Dictionary(Of String, UShort), kept As Integer)
            Me.Targets = targets
            Me.Ids = ids
            Me.Kept = kept
        End Sub

        Public ReadOnly Property Targets As List(Of IndexRoot)
        Public ReadOnly Property Ids As Dictionary(Of String, UShort)

        ''' <summary>未接続で、項目を残したルートの数。</summary>
        Public ReadOnly Property Kept As Integer

    End Class

    ''' <summary>再スキャンを始めるときに台帳から決めた仕事（<see cref="RootRegistry.BeginRescans"/>）。</summary>
    Friend NotInheritable Class RescanBatch

        Public Sub New(jobs As List(Of ScanJob), hashes As Dictionary(Of String, String))
            Me.Jobs = jobs
            Me.Hashes = hashes
        End Sub

        Public ReadOnly Property Jobs As List(Of ScanJob)

        ''' <summary>スキャンを始めたときの設定のハッシュ（終えたときに書く。途中で設定を差し替えても、古い設定のスキャンを「設定どおり」と記録しない。04 §4.6）。</summary>
        Public ReadOnly Property Hashes As Dictionary(Of String, String)

    End Class

    ''' <summary>
    ''' ルートの台帳（M4-356c。<see cref="IndexService"/> から出した）。今の並び（<see cref="RootLayout"/>）・除外ルール・有効なルートの並び・ルートの番号・
    ''' 設定のハッシュ・スナップショットに書くルートの情報・飛ばしたフォルダの数・スキャンの失敗の時刻・「次の起動時」の延期・空で返ったルート・
    ''' 再スキャンの予約（列にあるもの・走っているもの・設定の差し替えで止めたもの）を持ち、その移りの規則をここに集める。
    '''
    ''' 排他: すべて、呼び出し側（<see cref="IndexService"/>）から渡された <c>gate</c>（<c>_gate</c>）で守る。このクラスの各メソッドは gate を短く取る
    ''' （<c>SyncLock</c> は同じスレッドなら重ねて取れるので、呼び出し側が gate を持ったまま呼んでもよい）。
    ''' <b>gate を持ったまま、索引（<see cref="IndexStore"/>）のロックを取らない</b>決まりは、ここでも同じ（索引に触れるのは呼び出し側だけ）。
    ''' <see cref="Layout"/>・<see cref="Rules"/> は、gate を取らずに読む口（以前の <c>_layout</c>・<c>_rules</c> の読み方のまま。作業のスレッドと、
    ''' 組み立て後の読み手が使う）。イベントは起こさない（呼び出し側が、gate の外で起こす）。
    ''' </summary>
    Friend NotInheritable Class RootRegistry

        Private ReadOnly _gate As Object
        Private _layout As RootLayout
        Private _rules As RuleSet
        Private _roots As New List(Of IndexRoot)()
        ' スナップショットに書くルートの情報・ルートの番号・設定のハッシュ
        Private ReadOnly _snapshotRoots As New Dictionary(Of String, SnapshotRoot)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _rootIds As New Dictionary(Of String, UShort)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _hashes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        ' ルートを決めた（起動の流れの 2 で、並びと番号をそろえた。M3-49）
        Private _rootsConfigured As Boolean
        ' 最後のスキャンで飛ばしたフォルダの数（ルートのパス → 数。統計に出す。この起動でスキャンしたルートだけ。M3-43）
        Private ReadOnly _skippedFolders As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        ' スキャンが失敗した日時（方針の期限で回し直さない間）
        Private ReadOnly _failedAt As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        ' 作業の列に入れて、まだ始めていない再スキャン（ルートごとに 1 つ）と、走っている再スキャン
        Private ReadOnly _pendingRescans As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _runningRescans As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        ' 差し替えのために取り消したルート（差し替えた後でやり直す）
        Private ReadOnly _cancelledByApply As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        ' 「次の起動時」を選んだ、設定が変わった・新しいルート（この起動の間はスキャンしない。04 §4.6）
        Private ReadOnly _deferred As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        ' ルートの直下が空で返ったので、項目を残しているルートのパス（B-IX-16）
        Private ReadOnly _emptyKept As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        ' スナップショットに書くルートの情報の台帳（_snapshotRoots）を変えた回数（最終スキャン日時・設定のハッシュ・件数の更新、ルートの追加・外し）
        Private _rootsRevision As Long

        Public Sub New(gate As Object)
            If gate Is Nothing Then Throw New ArgumentNullException(NameOf(gate))
            _gate = gate
        End Sub

#Region "読み取り"

        ''' <summary>今の並び（gate を取らずに読む。ルートを決める前は Nothing）。</summary>
        Public ReadOnly Property Layout As RootLayout
            Get
                Return _layout
            End Get
        End Property

        ''' <summary>今の除外ルール（gate を取らずに読む。ルートを決める前は Nothing）。</summary>
        Public ReadOnly Property Rules As RuleSet
            Get
                Return _rules
            End Get
        End Property

        ''' <summary>ルートの情報の台帳を変えた回数（保存の判定に使う）。</summary>
        Public ReadOnly Property RootsRevision As Long
            Get
                Return Interlocked.Read(_rootsRevision)
            End Get
        End Property

        ''' <summary>ルート（並びと除外ルール）を決めたか。</summary>
        Public ReadOnly Property IsLayoutReady As Boolean
            Get
                SyncLock _gate
                    Return _layout IsNot Nothing AndAlso _rules IsNot Nothing
                End SyncLock
            End Get
        End Property

        ''' <summary>有効なルートの並びの写し。</summary>
        Public Function RootsCopy() As List(Of IndexRoot)
            SyncLock _gate
                Return _roots.ToList()
            End SyncLock
        End Function

        ''' <summary>スナップショットに書くルートの情報の写し。</summary>
        Public Function SnapshotRootList() As List(Of SnapshotRoot)
            SyncLock _gate
                Return _snapshotRoots.Values.ToList()
            End SyncLock
        End Function

        ''' <summary>キーの番号があるか（設定から外したルートは取り除かれている）。</summary>
        Public Function HasRootId(key As String) As Boolean
            SyncLock _gate
                Return _rootIds.ContainsKey(key)
            End SyncLock
        End Function

        Public Function TryGetRootId(key As String, ByRef rootId As UShort) As Boolean
            SyncLock _gate
                Return _rootIds.TryGetValue(key, rootId)
            End SyncLock
        End Function

        ''' <summary>
        ''' path が、使えるルートのどれかの中（ルートそのものも）か。無効にしたルートの範囲は、使えるルートの中ではない
        ''' （無効にしたサブルートの範囲は、外側のルートも受け持たない）。ルートを決める前は False。
        ''' </summary>
        Public Function IsInsideUsableRoot(normalized As String) As Boolean
            SyncLock _gate
                If _layout Is Nothing Then Return False
                Dim owner As IndexRoot = _layout.OwnerOf(normalized)
                Return owner IsNot Nothing AndAlso _layout.Roots.Contains(owner) AndAlso owner.Enabled AndAlso _rootIds.ContainsKey(_layout.PathOf(owner))
            End SyncLock
        End Function

        ''' <summary>path を受け持つ、今の並びのルート（ルートを決める前・ルートの外は Nothing）。</summary>
        Public Function OwnerInLayout(normalized As String) As IndexRoot
            SyncLock _gate
                If _layout Is Nothing Then Return Nothing
                Dim owner As IndexRoot = _layout.OwnerOf(normalized)
                If owner Is Nothing OrElse Not _layout.Roots.Contains(owner) Then Return Nothing
                Return owner
            End SyncLock
        End Function

        ''' <summary>本文索引が ON の有効なルートの番号。ルートを決める前は Nothing（空の集まりと区別する。M3-49）。</summary>
        Public Function FullTextRootIds() As HashSet(Of UShort)
            Dim result As New HashSet(Of UShort)()
            SyncLock _gate
                If _layout Is Nothing OrElse Not _rootsConfigured Then Return Nothing
                For Each root As IndexRoot In _layout.Roots
                    Dim rootId As UShort
                    If root.Enabled AndAlso root.FullText AndAlso _rootIds.TryGetValue(_layout.PathOf(root), rootId) Then result.Add(rootId)
                Next
            End SyncLock
            Return result
        End Function

        ''' <summary>今の並びのルートと番号の写し（ルートを決める前は Nothing）。</summary>
        Public Function RootsWithIds() As List(Of Tuple(Of IndexRoot, UShort))
            Dim roots As New List(Of Tuple(Of IndexRoot, UShort))()
            SyncLock _gate
                If _layout Is Nothing Then Return Nothing
                For Each root As IndexRoot In _layout.Roots
                    Dim rootId As UShort
                    If _rootIds.TryGetValue(_layout.PathOf(root), rootId) Then roots.Add(Tuple.Create(root, rootId))
                Next
            End SyncLock
            Return roots
        End Function

        ''' <summary>ルートごとの状態の材料（ルート・キー・スナップショットのルート情報・再スキャン中か・延期か）。ルートを決める前は Nothing。</summary>
        Public Function SummarySources() As List(Of Tuple(Of IndexRoot, String, SnapshotRoot, Boolean, Boolean))
            Dim roots As New List(Of Tuple(Of IndexRoot, String, SnapshotRoot, Boolean, Boolean))()
            SyncLock _gate
                If _layout Is Nothing Then Return Nothing
                For Each root As IndexRoot In _roots
                    Dim key As String = _layout.PathOf(root)
                    Dim snapshot As SnapshotRoot = Nothing
                    _snapshotRoots.TryGetValue(key, snapshot)
                    roots.Add(Tuple.Create(root, key, snapshot, _runningRescans.Contains(key) OrElse _pendingRescans.Contains(key), _deferred.Contains(key)))
                Next
            End SyncLock
            Return roots
        End Function

        ''' <summary>ルートごとの統計の材料（キー・番号・スナップショットのルート情報・飛ばしたフォルダの数・監視するか）。ルートを決める前は Nothing。</summary>
        Public Function StatisticsSources() As List(Of Tuple(Of String, UShort?, SnapshotRoot, Integer?, Boolean))
            Dim roots As New List(Of Tuple(Of String, UShort?, SnapshotRoot, Integer?, Boolean))()
            SyncLock _gate
                If _layout Is Nothing Then Return Nothing
                For Each root As IndexRoot In _roots
                    Dim key As String = _layout.PathOf(root)
                    Dim rootId As UShort
                    Dim id As UShort? = If(_rootIds.TryGetValue(key, rootId), rootId, CType(Nothing, UShort?))
                    Dim snapshot As SnapshotRoot = Nothing
                    _snapshotRoots.TryGetValue(key, snapshot)
                    Dim skipped As Integer
                    roots.Add(Tuple.Create(key, id, snapshot, If(_skippedFolders.TryGetValue(key, skipped), skipped, CType(Nothing, Integer?)), root.Watch))
                Next
            End SyncLock
            Return roots
        End Function

        Public Function IsEmptyKept(key As String) As Boolean
            SyncLock _gate
                Return _emptyKept.Contains(key)
            End SyncLock
        End Function

        ''' <summary>検索の範囲の判定の材料（並び・ルール・使えるルートのキーの集まり）。ルートを決める前は、並びとルールが Nothing。</summary>
        Public Sub GetCoverageContext(ByRef layout As RootLayout, ByRef rules As RuleSet, ByRef usable As HashSet(Of String))
            SyncLock _gate
                layout = _layout
                rules = _rules
                ' 使えるルート（有効で、今の並びにあるもの。無効にしたルートの範囲は対象外）
                usable = New HashSet(Of String)(_rootIds.Keys, StringComparer.OrdinalIgnoreCase)
            End SyncLock
        End Sub

        ''' <summary>
        ''' キーのルートを、今の並びの中のルートとして引く（外から渡されたルートは、並びの中のルートに置き換える）。ルートを決める前・設定から外した
        ''' ルート・並びに見つからないルートは Nothing。
        ''' </summary>
        Public Function ResolveRoot(key As String) As IndexRoot
            SyncLock _gate
                If key Is Nothing OrElse _layout Is Nothing OrElse Not _rootIds.ContainsKey(key) Then Return Nothing
                Dim root As IndexRoot = _layout.OwnerOf(key)
                If root Is Nothing OrElse Not String.Equals(_layout.PathOf(root), key, StringComparison.OrdinalIgnoreCase) Then Return Nothing
                Return root
            End SyncLock
        End Function

#End Region

#Region "ルートを決める・差し替える"

        ''' <summary>並びと除外ルールを入れる（起動の流れの 2）。</summary>
        Public Sub SetLayout(layout As RootLayout, rules As RuleSet)
            SyncLock _gate
                _layout = layout
                _rules = rules
            End SyncLock
        End Sub

        ''' <summary>
        ''' 起動の流れの 2: ルートの番号・設定のハッシュ・スナップショットのルート情報を入れ、有効なルートの並びを決める。設定が変わった・新しいルートは、
        ''' スキャンを終えるまで設定のハッシュを空にしておく（途中で終わったら、次の起動でも設定が変わったものとしてスキャンする）。
        ''' </summary>
        Public Sub Configure(layout As RootLayout, states As List(Of RootState), scheduler As RescanScheduler)
            SyncLock _gate
                For Each state As RootState In states
                    Dim key As String = layout.PathOf(state.Root)
                    _rootIds(key) = state.RootId
                    _hashes(key) = state.ConfigHash
                    If state.Change = RootChangeKind.Unchanged AndAlso state.Previous IsNot Nothing Then
                        _snapshotRoots(key) = state.Previous
                        scheduler.Restore(state.Root, state.Previous.LastScanUtc)
                    Else
                        ' スキャンを終えるまでは、設定のハッシュを空にしておく（途中で終わったら、次の起動でも設定が変わったものとしてスキャンする）
                        Dim previous As SnapshotRoot = state.Previous
                        _snapshotRoots(key) = New SnapshotRoot(state.RootId, key, String.Empty, If(previous Is Nothing, DateTime.MinValue, previous.LastScanUtc),
                                                               If(previous Is Nothing, TimeSpan.Zero, previous.ScanDuration), If(previous Is Nothing, 0, previous.EntryCount))
                        Interlocked.Increment(_rootsRevision)
                    End If
                Next
                _roots = states.Select(Function(state) state.Root).ToList()
                _rootsConfigured = True
            End SyncLock
        End Sub

        ''' <summary>起動時にスキャンするルートの再スキャンを、列に入れた印にする（期限の確認・接続の確認のスレッドを始める前に）。</summary>
        Public Sub MarkPending(keys As IEnumerable(Of String))
            SyncLock _gate
                For Each key As String In keys
                    _pendingRescans.Add(key)
                Next
            End SyncLock
        End Sub

        ''' <summary>設定の差し替えを始める: 今の台帳を写し、差し替えのために止めたルートの記録を取り出す（台帳からは空にする）。</summary>
        Public Function BeginApply() As ApplyStart
            SyncLock _gate
                Dim result As New ApplyStart(_layout, _roots.ToList(), _snapshotRoots.Values.ToList(), _cancelledByApply.ToList())
                _cancelledByApply.Clear()
                Return result
            End SyncLock
        End Function

        ''' <summary>
        ''' 設定の差し替えの 4: 並び・ルール・番号・ハッシュを差し替える（設定が変わった・新しいルートは、スキャンを終えるまでハッシュを空にしておく）。
        ''' rescanNow が False（「次の起動時」）なら、設定が変わった・新しいルートを、この起動の間はスキャンしない（方針の期限・接続に戻ったときも）。
        ''' </summary>
        Public Sub ApplyChanges(layout As RootLayout, rules As RuleSet, changes As RootChanges, rescanNow As Boolean)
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
                        Interlocked.Increment(_rootsRevision)
                        ' 設定が変わった・足したルートの飛ばした数は、次にスキャンするまで出さない（統計。M3-43）
                        _skippedFolders.Remove(key)
                    End If
                Next
                For Each key As String In _rootIds.Keys.ToList()
                    If keys.Contains(key) Then Continue For
                    _rootIds.Remove(key)
                    _hashes.Remove(key)
                    _snapshotRoots.Remove(key)
                    Interlocked.Increment(_rootsRevision)
                    _failedAt.Remove(key)
                    _deferred.Remove(key)
                    _skippedFolders.Remove(key)
                Next
                ' 「次の起動時」なら、設定が変わった・新しいルートを、この起動の間はスキャンしない（方針の期限・接続に戻ったときも）。「今すぐ」なら外す
                For Each state As RootState In changes.Roots.Where(Function(item) item.Change <> RootChangeKind.Unchanged)
                    If rescanNow Then _deferred.Remove(layout.PathOf(state.Root)) Else _deferred.Add(layout.PathOf(state.Root))
                Next
                _roots = changes.Roots.Select(Function(state) state.Root).ToList()
            End SyncLock
        End Sub

        ''' <summary>「次の起動時」の延期の印を外す。</summary>
        Public Sub ClearDeferred(key As String)
            SyncLock _gate
                _deferred.Remove(key)
            End SyncLock
        End Sub

        ''' <summary>
        ''' 設定画面の「再スキャン」: key が今の並びのルートで、isConnected(今の並びのルート) なら、延期の印を外して True。
        ''' つながっていなければ、延期の印も残して False（何もしない）。
        ''' </summary>
        Public Function TryClearDeferredForRescan(key As String, isConnected As Func(Of IndexRoot, Boolean)) As Boolean
            SyncLock _gate
                If _layout Is Nothing Then Return False
                Dim current As IndexRoot = _layout.OwnerOf(key)
                If current Is Nothing OrElse Not String.Equals(_layout.PathOf(current), key, StringComparison.OrdinalIgnoreCase) Then Return False
                ' つながっていなければ、延期の印も残す（何もしない）
                If Not isConnected(current) Then Return False
                _deferred.Remove(key)
                Return True
            End SyncLock
        End Function

        ''' <summary>
        ''' すべて再構築の対象を決める: つながっている有効なルートの延期の印を外し、終える前に止まったら次の起動でスキャンし直すよう、設定のハッシュを空にする
        ''' （件数は進捗の見込みに残す）。ルートを決める前は Nothing。
        ''' </summary>
        Public Function PrepareRebuild(isConnected As Func(Of IndexRoot, Boolean)) As RebuildPlan
            Dim targets As New List(Of IndexRoot)()
            Dim ids As New Dictionary(Of String, UShort)(StringComparer.OrdinalIgnoreCase)
            Dim kept As Integer = 0
            SyncLock _gate
                If _layout Is Nothing Then Return Nothing
                For Each root As IndexRoot In _roots
                    Dim key As String = _layout.PathOf(root)
                    Dim rootId As UShort
                    If Not root.Enabled OrElse Not _rootIds.TryGetValue(key, rootId) Then Continue For
                    If Not isConnected(root) Then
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
                        Interlocked.Increment(_rootsRevision)
                    End If
                Next
            End SyncLock
            Return New RebuildPlan(targets, ids, kept)
        End Function

        ''' <summary>
        ''' 索引を空の索引に差し替えたとき: 全ルートの予定・延期・失敗・差し替えの印を忘れ、保存する設定のハッシュを空にする（途中で終了しても、
        ''' 次の起動でスキャンし直す）。今の有効なルートの並びの写しを返す。
        ''' </summary>
        Public Function ResetForCorruption(scheduler As RescanScheduler) As List(Of IndexRoot)
            SyncLock _gate
                Dim roots As List(Of IndexRoot) = _roots.ToList()
                For Each root As IndexRoot In roots
                    Dim key As String = If(_layout Is Nothing, RootPath.Normalize(root.Path), _layout.PathOf(root))
                    Dim rootId As UShort
                    If key Is Nothing OrElse Not _rootIds.TryGetValue(key, rootId) Then Continue For
                    scheduler.Forget(root)
                    _deferred.Remove(key)
                    _failedAt.Remove(key)
                    _cancelledByApply.Remove(key)
                    _snapshotRoots(key) = New SnapshotRoot(rootId, key, String.Empty, DateTime.MinValue, TimeSpan.Zero, 0)
                    Interlocked.Increment(_rootsRevision)
                Next
                Return roots
            End SyncLock
        End Function

#End Region

#Region "再スキャンの予約と結果"

        ''' <summary>
        ''' 再スキャンを作業の列に入れてよいルートを決め、列に入れた印を付ける（つながっているルートだけ。同じルートがまだ列にあれば入れない）。
        ''' ignoreBackoff が False（方針の期限・接続に戻ったとき）なら、そのルートを走らせている間と、失敗してから backoff たっていない間は入れない。
        ''' True（監視のエラー・手動）なら、走らせている間でも入れる。「次の起動時」を選んだルートは入れない。
        ''' </summary>
        Public Function AcceptRescans(roots As IEnumerable(Of IndexRoot), ignoreBackoff As Boolean, now As DateTime, backoff As TimeSpan,
                                      isConnected As Func(Of IndexRoot, Boolean)) As List(Of IndexRoot)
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
                    If Not isConnected(root) Then Continue For
                    If Not ignoreBackoff Then
                        If _runningRescans.Contains(key) Then Continue For
                        Dim failed As DateTime
                        If _failedAt.TryGetValue(key, failed) AndAlso now - failed < backoff Then Continue For
                    End If
                    If _pendingRescans.Add(key) Then accepted.Add(root)
                Next
            End SyncLock
            Return accepted
        End Function

        ''' <summary>
        ''' 再スキャンを始める（作業のスレッド）: 列に入れた印を外し、走る仕事を決めて走っている印を付ける。差し替えを待っている間
        ''' （applyPending が 0 より大きい）は、古い設定で走らせずに、差し替えた後でやり直す印にする。列に入れた後で設定から外したルートは走らせない。
        ''' </summary>
        Public Function BeginRescans(roots As List(Of IndexRoot), applyPending As Func(Of Integer)) As RescanBatch
            Dim jobs As New List(Of ScanJob)()
            ' スキャンを始めたときの設定のハッシュ（終えたときに書く。途中で設定を差し替えても、古い設定のスキャンを「設定どおり」と記録しない。04 §4.6）
            Dim hashes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            SyncLock _gate
                For Each given As IndexRoot In roots
                    Dim key As String = RootPath.Normalize(given.Path)
                    If key IsNot Nothing Then _pendingRescans.Remove(key)
                    ' 差し替えを待っている間は、古い設定で走らせない（差し替えた後でやり直す）
                    If key IsNot Nothing AndAlso applyPending() > 0 Then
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
            End SyncLock
            Return New RescanBatch(jobs, hashes)
        End Function

        ''' <summary>再スキャンを終えた（成功・失敗・取り消しのどれでも）: 走っている印を外す。</summary>
        Public Sub EndRescans(jobs As List(Of ScanJob))
            SyncLock _gate
                For Each job As ScanJob In jobs
                    _runningRescans.Remove(job.RootFolder)
                Next
            End SyncLock
        End Sub

        ''' <summary>設定を差し替えるために止めた再スキャン。差し替えた後でやり直す。</summary>
        Public Sub AddCancelledByApply(key As String)
            SyncLock _gate
                _cancelledByApply.Add(key)
            End SyncLock
        End Sub

        ''' <summary>ルートの直下が空で返ったので項目を残した。失敗として間隔を置く。警告を出すのが初めて（この起動で 1 回目）なら True。</summary>
        Public Function RecordEmptyKept(key As String, now As DateTime) As Boolean
            SyncLock _gate
                Dim firstTime As Boolean = _emptyKept.Add(key)
                _failedAt(key) = now
                Return firstTime
            End SyncLock
        End Function

        ''' <summary>スキャンが失敗した。期限は来たままなので、しばらく回し直さない。</summary>
        Public Sub RecordFailure(key As String, now As DateTime)
            SyncLock _gate
                _failedAt(key) = now
            End SyncLock
        End Sub

        ''' <summary>
        ''' スキャンを完了として記録する。外したルートの結果は書かない（False を返す）。書く設定のハッシュは、スキャンを始めたときのもの。
        ''' 最終スキャン日時はスケジューラーの記録（<see cref="RescanScheduler.MarkScanned"/> の後）。
        ''' </summary>
        Public Function RecordScanCompleted(key As String, root As IndexRoot, rootId As UShort, startHashes As Dictionary(Of String, String), scheduler As RescanScheduler,
                                            skippedFolders As Integer, duration As TimeSpan, count As Integer) As Boolean
            SyncLock _gate
                _failedAt.Remove(key)
                _emptyKept.Remove(key)
                ' 外したルートの結果は書かない。書く設定のハッシュは、スキャンを始めたときのもの
                If Not _rootIds.ContainsKey(key) Then Return False
                _skippedFolders(key) = skippedFolders
                Dim hash As String = Nothing
                If Not startHashes.TryGetValue(key, hash) Then hash = String.Empty
                _snapshotRoots(key) = New SnapshotRoot(rootId, key, hash, scheduler.LastScan(root).Value, duration, count)
                Interlocked.Increment(_rootsRevision)
                Return True
            End SyncLock
        End Function

#End Region

    End Class

End Namespace
