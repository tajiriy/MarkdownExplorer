Namespace QuickAccess

    ''' <summary>候補表示の欄（02 §3.1・03 §1.3）。</summary>
    Public Enum CandidateSection
        ''' <summary>よく使う（02 §4.3）。</summary>
        Frequent
        ''' <summary>最近使った（02 §4.4）。</summary>
        Recent
    End Enum

    ''' <summary>候補表示に出す場所 1 つ（M1-86）。</summary>
    Public NotInheritable Class CandidatePath

        Public Sub New(path As String, isFolder As Boolean, section As CandidateSection)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            Me.IsFolder = isFolder
            Me.Section = section
        End Sub

        Public ReadOnly Property Path As String
        Public ReadOnly Property IsFolder As Boolean
        Public ReadOnly Property Section As CandidateSection

    End Class

    ''' <summary>
    ''' 検索ボックスが空のときに一覧に出す候補（「よく使う」「最近使った」。02 §3.1・§4.3・§4.4、03 §1.3、M1-86）を選ぶ。
    ''' データベースを読むので、UI スレッドから呼ばない。
    ''' - よく使う: 上位 <see cref="FrequentCount"/> 件。「よく使うから外す」とした場所と、ピン留め済みの場所は除く（02 §4.3）。
    ''' - 最近使った: 新しい順に <see cref="RecentCount"/> 件。「よく使う」に出した場所は除く（同じ場所を 2 度並べない。07 §1 #75）。
    ''' </summary>
    Public NotInheritable Class QuickAccessCandidates

        Private Sub New()
        End Sub

        ''' <summary>「よく使う」の件数（02 §4.3 の上位 15 件）。</summary>
        Public Const FrequentCount As Integer = 15

        ''' <summary>「最近使った」の件数（02 §4.4 の最新 20 件）。</summary>
        Public Const RecentCount As Integer = 20

        ''' <summary>
        ''' サイドバーの「よく使う」（02 §4.3、M1-96）: kind の種類の上位 count 件。「よく使うから外す」とした場所と、ピン留め済みの場所は除く（pins が Nothing なら、
        ''' ピン留めでは除かない）。
        ''' </summary>
        Public Shared Function SelectFrequent(usage As UsageStore, kind As UsageKind, Optional pins As PinStore = Nothing,
                                              Optional count As Integer = FrequentCount) As List(Of UsageEntry)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            Dim pinned As HashSet(Of String) = PinnedKeys(pins)
            ' ピン留め済みの分を除いても足りるよう、多めに読む
            Return usage.GetTop(count + pinned.Count, kind).Where(Function(entry) Not pinned.Contains(entry.PathKey)).Take(count).ToList()
        End Function

        ''' <summary>ピン留め済みの場所のキー（pins が Nothing なら空）。</summary>
        Private Shared Function PinnedKeys(pins As PinStore) As HashSet(Of String)
            Dim pinned As New HashSet(Of String)(StringComparer.Ordinal)
            If pins IsNot Nothing Then
                For Each pin As Pin In pins.GetPins()
                    pinned.Add(pin.PathKey)
                Next
            End If
            Return pinned
        End Function

        ''' <summary>候補を、よく使う → 最近使った の順に返す。pins が Nothing なら、ピン留めでは除かない。</summary>
        Public Shared Function [Select](usage As UsageStore, recent As RecentStore, Optional pins As PinStore = Nothing) As List(Of CandidatePath)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            If recent Is Nothing Then Throw New ArgumentNullException(NameOf(recent))
            Dim pinned As New HashSet(Of String)(StringComparer.Ordinal)
            If pins IsNot Nothing Then
                For Each pin As Pin In pins.GetPins()
                    pinned.Add(pin.PathKey)
                Next
            End If
            Dim candidates As New List(Of CandidatePath)()
            Dim shown As New HashSet(Of String)(StringComparer.Ordinal)
            ' ピン留め済みの分を除いても足りるよう、多めに読む
            For Each entry As UsageEntry In usage.GetTop(FrequentCount + pinned.Count)
                If pinned.Contains(entry.PathKey) OrElse Not shown.Add(entry.PathKey) Then Continue For
                candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Frequent))
                If shown.Count >= FrequentCount Then Exit For
            Next
            Dim recentShown As Integer = 0
            For Each entry As RecentEntry In recent.GetLatest(RecentCount + shown.Count)
                If Not shown.Add(AppDatabase.PathKey(entry.Path)) Then Continue For
                candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Recent))
                recentShown += 1
                If recentShown >= RecentCount Then Exit For
            Next
            Return candidates
        End Function

    End Class

End Namespace
