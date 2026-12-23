Namespace Index

    ''' <summary>
    ''' 再スキャン方針（起動時／N 時間ごと／手動。02 §2.2、§2.6）の期限を判定する（M1-55）。判定だけを受け持ち、スキャンは呼び出し側が行う
    ''' （<see cref="ScanCoordinator"/>）。時刻は差し替えられる（テスト用）。ルートはパスで突き合わせる（設定を変えて <see cref="IndexRoot"/> が
    ''' 作り直されても、同じルートとして扱う）。
    '''
    ''' - 一度もスキャンしていない（索引にない）ルートは、方針によらず期限が来ている（索引を作るため）。
    ''' - 起動時: この起動でまだ再スキャンしていなければ、期限が来ている（接続に戻ったときも同じ。02 §2.7）。
    ''' - N 時間ごと: 最後のスキャンから N 時間たてば、期限が来ている（起動時も、接続に戻ったときも同じ）。
    ''' - 手動: 期限は来ない（ユーザーが頼んだときだけ）。
    ''' - スキャンが最後まで終わったら <see cref="MarkScanned"/> を呼ぶ（取り消し・時間切れ・まとまりの失敗では呼ばない。期限は来たまま）。
    ''' - 最後のスキャンの日時が今より後（時計を戻した・壊れた値）なら、期限が来ているとみなす（1 回スキャンすれば、今の時刻に戻る）。
    ''' - 日時は UTC で扱う（種類が Local なら UTC に直し、Unspecified は UTC とみなす）。
    ''' - どのスレッドから呼んでもよい。
    ''' </summary>
    Public NotInheritable Class RescanScheduler

        ''' <summary>「N 時間ごと」の間隔の上限（100 年。手で編集した設定の極端な値で、日時の計算があふれないように）。</summary>
        Private Const MaxIntervalHours As Integer = 24 * 365 * 100

        Private ReadOnly _clock As Func(Of DateTime)
        Private ReadOnly _gate As New Object()
        ' ルートのパス（そろえた形） → 最後のスキャンが終わった日時（UTC）
        Private ReadOnly _lastScan As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        ' この起動でスキャンを終えたルート
        Private ReadOnly _scannedThisSession As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>監視を ON にしているのに作れず、監視なしで続けているルートか（<see cref="IsDue"/> が、方針にかかわらず取り直す印にする）。</summary>
        Public Property WatchFailedProbe As Func(Of IndexRoot, Boolean)

        ''' <param name="clock">今の日時（UTC）。省略すると <see cref="DateTime.UtcNow"/>。</param>
        Public Sub New(Optional clock As Func(Of DateTime) = Nothing)
            _clock = If(clock, Function() DateTime.UtcNow)
        End Sub

        ''' <summary>
        ''' 起動時に、スナップショットの最終スキャン日時（<see cref="SnapshotRoot.LastScanUtc"/>）を覚える。この起動でスキャンしたことにはしない。
        ''' 設定が変わったルート（<see cref="RootChangeKind.Changed"/>）は、呼び出し側がスキャンするので覚えなくてよい。
        ''' 日時が最小値（スキャンしていない）なら覚えない（スキャンしていないものとして扱う）。
        ''' </summary>
        Public Sub Restore(root As IndexRoot, lastScanUtc As DateTime)
            Dim key As String = KeyOf(root)
            If lastScanUtc.Ticks = 0 Then Return
            SyncLock _gate
                _lastScan(key) = ToUtc(lastScanUtc)
            End SyncLock
        End Sub

        ''' <summary>root のスキャンが最後まで終わった（終えた日時を覚え、この起動でスキャンしたことにする）。</summary>
        Public Sub MarkScanned(root As IndexRoot)
            Dim key As String = KeyOf(root)
            Dim now As DateTime = CurrentTime()
            SyncLock _gate
                _lastScan(key) = now
                _scannedThisSession.Add(key)
            End SyncLock
        End Sub

        ''' <summary>root を忘れる（設定から外したとき）。</summary>
        Public Sub Forget(root As IndexRoot)
            Dim key As String = KeyOf(root)
            SyncLock _gate
                _lastScan.Remove(key)
                _scannedThisSession.Remove(key)
            End SyncLock
        End Sub

        ''' <summary>root の最後のスキャンの日時（UTC。一度もスキャンしていなければ Nothing）。</summary>
        Public Function LastScan(root As IndexRoot) As DateTime?
            Dim key As String = KeyOf(root)
            SyncLock _gate
                Dim value As DateTime
                If _lastScan.TryGetValue(key, value) Then Return value
                Return Nothing
            End SyncLock
        End Function

        ''' <summary>root の再スキャンの期限が来ているか（起動時・定期の確認・接続に戻ったとき。02 §2.5、§2.7）。</summary>
        Public Function IsDue(root As IndexRoot) As Boolean
            Dim key As String = KeyOf(root)
            Dim now As DateTime = CurrentTime()
            Dim probe As Func(Of IndexRoot, Boolean) = WatchFailedProbe
            Dim watchFailed As Boolean = root.Watch AndAlso probe IsNot Nothing AndAlso probe.Invoke(root)
            SyncLock _gate
                Dim last As DateTime
                If Not _lastScan.TryGetValue(key, last) Then Return True
                If watchFailed AndAlso root.Rescan <> RescanPolicy.Interval Then
                    ' 監視を ON にしたのに作れなかったルートは、方針にかかわらず、この起動で 1 回と、その後は 24 時間ごとに取り直す（B-IX-04）
                    If Not _scannedThisSession.Contains(key) Then Return True
                    Return last > now OrElse now >= last.AddHours(24)
                End If
                Select Case root.Rescan
                    Case RescanPolicy.OnStartup
                        Return Not _scannedThisSession.Contains(key)
                    Case RescanPolicy.Interval
                        ' 最後のスキャンが今より後（時計を戻した・壊れた値）なら、期限が来ているとみなす
                        Return last > now OrElse now >= DueTime(root, last)
                    Case Else
                        Return False
                End Select
            End SyncLock
        End Function

        ''' <summary>roots のうち、期限が来ているもの（渡した順）。</summary>
        Public Function DueRoots(roots As IEnumerable(Of IndexRoot)) As List(Of IndexRoot)
            If roots Is Nothing Then Throw New ArgumentNullException(NameOf(roots))
            Return roots.Where(Function(root) IsDue(root)).ToList()
        End Function

        ''' <summary>
        ''' roots のうち、まだ期限が来ていない「N 時間ごと」のルートの、いちばん早い期限（UTC）。なければ Nothing。
        ''' 起動中の定期の確認で、次に起きる時刻を決めるのに使う。
        ''' </summary>
        Public Function NextDue(roots As IEnumerable(Of IndexRoot)) As DateTime?
            If roots Is Nothing Then Throw New ArgumentNullException(NameOf(roots))
            Dim now As DateTime = CurrentTime()
            Dim earliest As DateTime? = Nothing
            SyncLock _gate
                For Each root As IndexRoot In roots
                    If root.Rescan <> RescanPolicy.Interval Then Continue For
                    Dim last As DateTime
                    If Not _lastScan.TryGetValue(KeyOf(root), last) Then Continue For
                    If last > now Then Continue For
                    Dim due As DateTime = DueTime(root, last)
                    If due <= now Then Continue For
                    If Not earliest.HasValue OrElse due < earliest.Value Then earliest = due
                Next
            End SyncLock
            Return earliest
        End Function

        ''' <summary>「N 時間ごと」の期限（最後のスキャン + 間隔。間隔は 1 時間〜100 年に丸め、表せない日時になるなら最大値）。</summary>
        Private Shared Function DueTime(root As IndexRoot, last As DateTime) As DateTime
            Dim hours As Long = Math.Min(MaxIntervalHours, Math.Max(1, root.RescanIntervalHours))
            Dim ticks As Long = hours * TimeSpan.TicksPerHour
            If last.Ticks > DateTime.MaxValue.Ticks - ticks Then Return DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
            Return New DateTime(last.Ticks + ticks, DateTimeKind.Utc)
        End Function

        ''' <summary>今の日時（UTC）。</summary>
        Private Function CurrentTime() As DateTime
            Return ToUtc(_clock.Invoke())
        End Function

        ''' <summary>UTC にそろえる（Local は UTC に直し、Unspecified は UTC とみなす）。</summary>
        Private Shared Function ToUtc(value As DateTime) As DateTime
            If value.Kind = DateTimeKind.Local Then Return value.ToUniversalTime()
            Return DateTime.SpecifyKind(value, DateTimeKind.Utc)
        End Function

        Private Shared Function KeyOf(root As IndexRoot) As String
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            Dim key As String = RootPath.Normalize(root.Path)
            If key Is Nothing Then Throw New ArgumentException("ルートにできるパスではありません: " & root.Path, NameOf(root))
            Return key
        End Function

    End Class

End Namespace
