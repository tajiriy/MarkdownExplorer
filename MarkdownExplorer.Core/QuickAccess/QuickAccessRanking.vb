Namespace QuickAccess

    ''' <summary>検索の並びに使う、場所 1 つ分の利用実績とピン（M1-78）。</summary>
    Public NotInheritable Class QuickAccessEntry

        Friend Sub New(pathKey As String, path As String, score As Double, isPinned As Boolean, [alias] As String)
            Me.PathKey = pathKey
            Me.Path = path
            Me.Score = score
            Me.IsPinned = isPinned
            Me.Alias = [alias]
        End Sub

        ''' <summary>パスの照合用のキー（<see cref="AppDatabase.PathKey"/>）。</summary>
        Public ReadOnly Property PathKey As String
        ''' <summary>パス（ピンがあればピンの表記、なければ最後に使ったときの表記）。</summary>
        Public ReadOnly Property Path As String
        ''' <summary>利用実績の現在のスコア（02 §4.3。使ったことがなければ 0。「よく使うから外す」としたものも数える）。</summary>
        Public ReadOnly Property Score As Double
        ''' <summary>ピン留めしている。</summary>
        Public ReadOnly Property IsPinned As Boolean
        ''' <summary>ピンの別名（なければ Nothing。検索の対象にもなる。M1-80）。</summary>
        Public ReadOnly Property [Alias] As String

    End Class

    ''' <summary>
    ''' 検索の並びに使う「パス → 利用実績・ピン」の辞書のある時点の写し（02 §3.7 のグループ 1、M1-78）。作った後は変わらないので、複数のスレッドから
    ''' 同時に読んでよい。
    ''' </summary>
    Public NotInheritable Class QuickAccessSnapshot

        Friend Sub New(pinsVersion As Long, entries As Dictionary(Of String, QuickAccessEntry))
            Me.PinsVersion = pinsVersion
            Me.Entries = entries
        End Sub

        ''' <summary>
        ''' ピン・別名が変わった回数（インクリメンタル最適化〔04 §5〕で、前回の検索の後にピン・別名が変わっていないかを見る）。利用実績の変化では増えない。
        ''' </summary>
        Public ReadOnly Property PinsVersion As Long

        ''' <summary>照合用のキー → 利用実績・ピン（序数で比べる）。</summary>
        Public ReadOnly Property Entries As IReadOnlyDictionary(Of String, QuickAccessEntry)

        ''' <summary>パスの利用実績・ピン（なければ Nothing）。</summary>
        Public Function Find(path As String) As QuickAccessEntry
            If String.IsNullOrEmpty(path) Then Return Nothing
            Dim entry As QuickAccessEntry = Nothing
            Entries.TryGetValue(AppDatabase.PathKey(path), entry)
            Return entry
        End Function

    End Class

    ''' <summary>
    ''' 検索で使う「パス → 利用実績・ピン」の辞書を出す（02 §3.7、04 §5、M1-78）。よく使う（<see cref="UsageStore"/>）とピン（<see cref="PinStore"/>）を
    ''' 合わせた写しを作っておき、どちらかが変わったら作り直す。スコアは時間とともに減衰するので、<see cref="RefreshInterval"/> を過ぎても作り直す。
    ''' 写しを作るときはファイルを読むので、UI スレッドから呼ばない。複数のスレッドから呼んでよい。1 つの <see cref="UsageStore"/>・<see cref="PinStore"/>
    ''' に対して 1 つだけ作る（両方の変化のイベントを購読したまま、外さない）。
    ''' </summary>
    Public NotInheritable Class QuickAccessRanking

        ''' <summary>変わっていなくても作り直す間隔（スコアの減衰を反映するため。半減期 14 日に対して十分に短い）。</summary>
        Public Shared ReadOnly RefreshInterval As TimeSpan = TimeSpan.FromMinutes(10)

        Private ReadOnly _usage As UsageStore
        Private ReadOnly _pins As PinStore
        Private ReadOnly _clock As Func(Of DateTime)
        ''' <summary>状態（下の 5 つ）を守るロック。データベースを読む間は持たない（書いたスレッドの <see cref="Invalidate"/> を待たせないため）。</summary>
        Private ReadOnly _gate As New Object()
        Private _snapshot As QuickAccessSnapshot
        Private _builtAt As DateTime
        ''' <summary>変わった回数（<see cref="Invalidate"/> のたびに増える）と、今の写しを作り始めたときの回数。</summary>
        Private _generation As Long
        Private _snapshotGeneration As Long = -1
        Private _pinsVersion As Long

        ''' <param name="clock">今の日時（作り直す間隔を測る。テストで差し替える。既定は <see cref="DateTime.UtcNow"/>）。</param>
        Public Sub New(usage As UsageStore, pins As PinStore, Optional clock As Func(Of DateTime) = Nothing)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            If pins Is Nothing Then Throw New ArgumentNullException(NameOf(pins))
            _usage = usage
            _pins = pins
            _clock = If(clock, Function() DateTime.UtcNow)
            AddHandler usage.Changed, Sub(sender, e) Invalidate(pinsChanged:=False)
            AddHandler pins.Changed, Sub(sender, e) Invalidate(pinsChanged:=True)
        End Sub

        ''' <summary>次に読むときに作り直す。</summary>
        Private Sub Invalidate(pinsChanged As Boolean)
            SyncLock _gate
                _generation += 1
                If pinsChanged Then _pinsVersion += 1
            End SyncLock
        End Sub

        ''' <summary>
        ''' 今の写し（変わっていたか、作ってから <see cref="RefreshInterval"/> を過ぎたか、時計が戻っていれば作り直す）。データベースはロックの外で読む。
        ''' 読む間に変わったら、作った写しは返すが今の写しにはせず、次に読むときにもう一度作り直す。読めなければ例外（今の写しは変えないので、次に
        ''' 読むときにもう一度作り直す）。
        ''' </summary>
        Public Function GetSnapshot() As QuickAccessSnapshot
            Dim now As DateTime = _clock()
            Dim generation As Long
            Dim version As Long
            SyncLock _gate
                If _snapshot IsNot Nothing AndAlso _snapshotGeneration = _generation AndAlso now >= _builtAt AndAlso now - _builtAt < RefreshInterval Then Return _snapshot
                generation = _generation
                version = _pinsVersion
            End SyncLock
            Dim entries As New Dictionary(Of String, QuickAccessEntry)(StringComparer.Ordinal)
            For Each usage As UsageEntry In _usage.GetAll()
                entries(usage.PathKey) = New QuickAccessEntry(usage.PathKey, usage.Path, usage.Score, False, Nothing)
            Next
            For Each pin As Pin In _pins.GetPins()
                Dim used As QuickAccessEntry = Nothing
                Dim score As Double = If(entries.TryGetValue(pin.PathKey, used), used.Score, 0)
                entries(pin.PathKey) = New QuickAccessEntry(pin.PathKey, pin.Path, score, True, pin.Alias)
            Next
            Dim built As New QuickAccessSnapshot(version, entries)
            SyncLock _gate
                If _generation = generation Then
                    _snapshot = built
                    _snapshotGeneration = generation
                    _builtAt = now
                End If
            End SyncLock
            Return built
        End Function

    End Class

End Namespace
