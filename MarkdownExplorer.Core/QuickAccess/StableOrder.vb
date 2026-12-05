Namespace QuickAccess

    ''' <summary>
    ''' 起動している間、よく使う・最近使ったの一覧の並びを保つ（02 §4.3・§4.4、04 §11、M4-06）。使うたびに順位が入れ替わって、選ぼうとした項目が
    ''' 動かないようにする。並びだけを受け持ち、何を出すか（ピン留め・よく使うから外した・記録が消えたものを除く）は、呼び出し側が一覧ごとの規則で決める。
    ''' <list type="bullet">
    ''' <item>一覧に初めて出す項目に、その時の順に次の番号を振る（起動して最初に出した一覧の順が、そのまま起動時の並びになる）。番号はこの写し 1 つ
    ''' （よく使う・最近使ったのそれぞれでアプリに 1 つ）で共有するので、同じ場所はどの一覧でも同じ前後になる。</item>
    ''' <item>一覧（サイドバーの表示の切り替えごと・候補表示・クイックオープン）ごとに、出した項目を覚える。上位から外れても、出せる間は残す。</item>
    ''' <item>件数は設定の 2 倍まで（一覧を件数で切るクイックオープンは、その件数まで。M4-24）。超えたら、今の上位に入っていない項目を番号の小さい順に外す（残った項目の前後は変わらない）。</item>
    ''' <item>どの一覧にも出ていない項目が、また上位に入ったら、新しい番号を振る（末尾に足す。ピンを外した・よく使うに戻したときなど）。</item>
    ''' <item><see cref="Reset"/>（履歴の消去・記録しない場所の追加・クイックアクセスの設定の適用）で番号と覚えた項目を捨てる。次の起動では初めから。</item>
    ''' </list>
    ''' 複数のスレッドから呼んでよい（中でロックする）。番号は Reset まで捨てない（数は記録の件数までなので、増え続けない）。
    ''' 一覧が「出している」とみなすのは、最後に Arrange で並べた項目（閉じた候補表示・折りたたんだ節も、次に並べるまでは出しているとみなす）。
    ''' </summary>
    Public NotInheritable Class StableOrder

        Private ReadOnly _gate As New Object()

        ''' <summary>項目のキー → 番号。</summary>
        Private ReadOnly _numbers As New Dictionary(Of String, Long)(StringComparer.Ordinal)

        ''' <summary>一覧の名前 → その一覧に出している項目のキー。</summary>
        Private ReadOnly _lists As New Dictionary(Of String, HashSet(Of String))(StringComparer.Ordinal)

        Private _next As Long

        ''' <summary>
        ''' 一覧 list に出す項目を並べる。top は今の規則での上位（今の順。件数は設定の count 件まで）、eligible は今出せる項目すべて（top を含まなくてよい。
        ''' 前に出した項目が、まだ出せるかを見るのに使う）、keyOf は項目のキー（同じ場所なら同じ値）。limit は残す件数の上限（省くと count の 2 倍。
        ''' 一覧が決まった件数で切られるクイックオープンでは count にして、新しく上位に入った項目が切られないようにする。M4-24）。上限を超えたら、今の上位に
        ''' 入っていない項目から外す。
        ''' </summary>
        Public Function Arrange(Of T)(list As String, top As IEnumerable(Of T), eligible As IEnumerable(Of T), keyOf As Func(Of T, String), count As Integer,
                                      Optional limit As Integer? = Nothing) As List(Of T)
            If list Is Nothing Then Throw New ArgumentNullException(NameOf(list))
            If top Is Nothing Then Throw New ArgumentNullException(NameOf(top))
            If keyOf Is Nothing Then Throw New ArgumentNullException(NameOf(keyOf))
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            If limit.HasValue AndAlso limit.Value < 0 Then Throw New ArgumentOutOfRangeException(NameOf(limit))
            ' 出せる項目（キー → 項目。top の項目を優先する）
            Dim items As New Dictionary(Of String, T)(StringComparer.Ordinal)
            Dim topKeys As New List(Of String)()
            For Each item As T In top
                Dim key As String = keyOf(item)
                If key Is Nothing OrElse items.ContainsKey(key) Then Continue For
                items.Add(key, item)
                topKeys.Add(key)
            Next
            If eligible IsNot Nothing Then
                For Each item As T In eligible
                    Dim key As String = keyOf(item)
                    If key IsNot Nothing AndAlso Not items.ContainsKey(key) Then items.Add(key, item)
                Next
            End If
            SyncLock _gate
                Dim shown As HashSet(Of String) = Nothing
                If Not _lists.TryGetValue(list, shown) Then
                    shown = New HashSet(Of String)(StringComparer.Ordinal)
                    _lists.Add(list, shown)
                End If
                ' 前に出した項目のうち、今も出せるもの
                Dim keys As New List(Of String)(shown.Where(Function(key) items.ContainsKey(key)))
                Dim picked As New HashSet(Of String)(keys, StringComparer.Ordinal)
                ' 今の上位で、まだ出していないもの（今の順に）。どの一覧にも出ていなければ、新しい番号を振って末尾に足す
                For Each key As String In topKeys
                    If picked.Contains(key) Then Continue For
                    If Not _numbers.ContainsKey(key) OrElse Not ShownElsewhere(list, key) Then
                        _numbers(key) = _next
                        _next += 1
                    End If
                    keys.Add(key)
                    picked.Add(key)
                Next
                keys.Sort(Function(a, b) _numbers(a).CompareTo(_numbers(b)))
                ' 件数の上限: 今の上位に入っていない項目を、番号の小さい順に外す
                Dim keep As Integer = If(limit.HasValue, limit.Value, If(count > Integer.MaxValue \ 2, Integer.MaxValue, count * 2))
                If keys.Count > keep Then
                    Dim inTop As New HashSet(Of String)(topKeys, StringComparer.Ordinal)
                    Dim surplus As Integer = keys.Count - keep
                    Dim dropped As New HashSet(Of String)(keys.Where(Function(key) Not inTop.Contains(key)).Take(surplus), StringComparer.Ordinal)
                    keys = keys.Where(Function(key) Not dropped.Contains(key)).ToList()
                End If
                shown.Clear()
                shown.UnionWith(keys)
                Return keys.Select(Function(key) items(key)).ToList()
            End SyncLock
        End Function

        ''' <summary>key を list 以外の一覧に出しているか（ロックの中で呼ぶ）。</summary>
        Private Function ShownElsewhere(list As String, key As String) As Boolean
            For Each pair As KeyValuePair(Of String, HashSet(Of String)) In _lists
                If Not String.Equals(pair.Key, list, StringComparison.Ordinal) AndAlso pair.Value.Contains(key) Then Return True
            Next
            Return False
        End Function

        ''' <summary>番号と覚えた項目を捨てる（次に出すときに、今の順で振り直す）。</summary>
        Public Sub Reset()
            SyncLock _gate
                _numbers.Clear()
                _lists.Clear()
                _next = 0
            End SyncLock
        End Sub

    End Class

End Namespace
