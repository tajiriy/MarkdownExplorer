Imports MarkdownExplorer.Core.Settings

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
    ''' - よく使う: 上位 frequentCount 件（設定。既定 15 件）。「よく使うから外す」とした場所と、ピン留め済みの場所は除く（02 §4.3）。
    ''' - 最近使った: 新しい順に recentCount 件（設定。既定 20 件）。「よく使う」に出した場所は除く（同じ場所を 2 度並べない。07 §1 #75）。
    ''' 件数はサイドバーと同じ設定の値を使う（02 §10、07 §1 #184。M3-36）。
    ''' </summary>
    Public NotInheritable Class QuickAccessCandidates

        Private Sub New()
        End Sub

        ''' <summary>
        ''' サイドバーの「よく使う」（02 §4.3、M1-96）: kind の種類の上位 count 件。「よく使うから外す」とした場所と、ピン留め済みの場所は除く（pins が Nothing なら、
        ''' ピン留めでは除かない）。
        ''' </summary>
        Public Shared Function SelectFrequent(usage As UsageStore, kind As UsageKind, Optional pins As PinStore = Nothing,
                                              Optional count As Integer = QuickAccessSettings.DefaultFrequentCount) As List(Of UsageEntry)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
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

        ''' <summary>
        ''' 候補を、よく使う（上位 frequentCount 件）→ 最近使った（最新 recentCount 件）の順に返す。pins が Nothing なら、ピン留めでは除かない。
        ''' </summary>
        Public Shared Function [Select](usage As UsageStore, recent As RecentStore, Optional pins As PinStore = Nothing,
                                        Optional frequentCount As Integer = QuickAccessSettings.DefaultFrequentCount,
                                        Optional recentCount As Integer = QuickAccessSettings.DefaultRecentCount) As List(Of CandidatePath)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            If recent Is Nothing Then Throw New ArgumentNullException(NameOf(recent))
            If frequentCount < 0 Then Throw New ArgumentOutOfRangeException(NameOf(frequentCount))
            If recentCount < 0 Then Throw New ArgumentOutOfRangeException(NameOf(recentCount))
            Dim pinned As HashSet(Of String) = PinnedKeys(pins)
            Dim candidates As New List(Of CandidatePath)()
            Dim shown As New HashSet(Of String)(StringComparer.Ordinal)
            ' ピン留め済みの分を除いても足りるよう、多めに読む
            For Each entry As UsageEntry In usage.GetTop(frequentCount + pinned.Count)
                If shown.Count >= frequentCount Then Exit For
                If pinned.Contains(entry.PathKey) OrElse Not shown.Add(entry.PathKey) Then Continue For
                candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Frequent))
            Next
            Dim recentShown As Integer = 0
            For Each entry As RecentEntry In recent.GetLatest(recentCount + shown.Count)
                If recentShown >= recentCount Then Exit For
                If Not shown.Add(AppDatabase.PathKey(entry.Path)) Then Continue For
                candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Recent))
                recentShown += 1
            Next
            Return candidates
        End Function

    End Class

End Namespace
