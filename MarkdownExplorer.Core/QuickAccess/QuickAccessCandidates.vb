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

        ''' <param name="displayPath">表示用の表記（07 §1 #315。Nothing なら path）。</param>
        Public Sub New(path As String, isFolder As Boolean, section As CandidateSection, Optional displayPath As String = Nothing)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            Me.DisplayPath = If(String.IsNullOrEmpty(displayPath), path, displayPath)
            Me.IsFolder = isFolder
            Me.Section = section
        End Sub

        ''' <summary>照合用の表記（索引から引く・場所の状態・並びのキーに使う。<see cref="UsageEntry.Path"/>・<see cref="RecentEntry.Path"/>）。</summary>
        Public ReadOnly Property Path As String
        ''' <summary>
        ''' 表示用の表記（出す文字・ヒント・移る先・パスのコピー・ドラッグに使う。<see cref="UsageEntry.DisplayPath"/>・<see cref="RecentEntry.DisplayPath"/>。
        ''' 02 §4.2、07 §1 #315）。
        ''' </summary>
        Public ReadOnly Property DisplayPath As String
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
        ''' ピン留めでは除かない）。orders を渡すと、起動している間の並びを保つ（M4-07。上位から外れた項目も残り、件数が増えることがある）。
        ''' </summary>
        Public Shared Function SelectFrequent(usage As UsageStore, kind As UsageKind, Optional pins As PinStore = Nothing,
                                              Optional count As Integer = QuickAccessSettings.DefaultFrequentCount,
                                              Optional orders As QuickAccessOrders = Nothing) As List(Of UsageEntry)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            Dim pinned As HashSet(Of String) = PinnedKeys(pins)
            If orders IsNot Nothing Then
                Dim eligible As List(Of UsageEntry) = usage.GetTop(Integer.MaxValue, kind).Where(Function(entry) Not pinned.Contains(entry.PathKey)).ToList()
                Return orders.Frequent.Arrange(SidebarFrequentList & kind.ToString(), eligible.Take(count), eligible, Function(entry) entry.PathKey, count)
            End If
            ' ピン留め済みの分を除いても足りるよう、多めに読む
            Return usage.GetTop(count + pinned.Count, kind).Where(Function(entry) Not pinned.Contains(entry.PathKey)).Take(count).ToList()
        End Function

        ''' <summary>
        ''' サイドバーの「最近使った」（02 §4.4）: kind の種類を新しい順に count 件（よく使う・ピンに出した場所も除かない。種類で絞ってから数える。M4-60）。
        ''' orders を渡すと、起動している間の並びを保つ（M4-07。種類ごとに別の並び）。
        ''' </summary>
        Public Shared Function SelectRecent(recent As RecentStore, kind As UsageKind, Optional count As Integer = QuickAccessSettings.DefaultRecentCount,
                                            Optional orders As QuickAccessOrders = Nothing) As List(Of RecentEntry)
            If recent Is Nothing Then Throw New ArgumentNullException(NameOf(recent))
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            ' 表に残すのは最大 RecentStore.MaxEntries 件なので、種類で絞るときは全部を読んでから絞る
            Dim eligible As List(Of RecentEntry) = recent.GetLatest(If(orders Is Nothing AndAlso kind = UsageKind.All, count, Integer.MaxValue)).
                Where(Function(entry) kind = UsageKind.All OrElse (kind = UsageKind.Folders) = entry.IsFolder).ToList()
            If orders Is Nothing Then Return eligible.Take(count).ToList()
            Return orders.Recent.Arrange(SidebarRecentList & kind.ToString(), eligible.Take(count), eligible, Function(entry) AppDatabase.PathKey(entry.Path), count)
        End Function

        ''' <summary>並びを保つ一覧の名前（<see cref="StableOrder"/>。サイドバーのよく使う・最近使ったは、表示の切り替えの種類を後ろに付ける）。</summary>
        Private Const SidebarFrequentList As String = "sidebar-frequent-"
        Private Const SidebarRecentList As String = "sidebar-recent-"
        Private Const CandidatesFrequentList As String = "candidates-frequent"
        Private Const CandidatesRecentList As String = "candidates-recent"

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
        ''' orders を渡すと、起動している間の並びを保つ（M4-07。最近使ったは、よく使うの欄に出した場所を除いてから並べる）。
        ''' </summary>
        Public Shared Function [Select](usage As UsageStore, recent As RecentStore, Optional pins As PinStore = Nothing,
                                        Optional frequentCount As Integer = QuickAccessSettings.DefaultFrequentCount,
                                        Optional recentCount As Integer = QuickAccessSettings.DefaultRecentCount,
                                        Optional orders As QuickAccessOrders = Nothing) As List(Of CandidatePath)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            If recent Is Nothing Then Throw New ArgumentNullException(NameOf(recent))
            If frequentCount < 0 Then Throw New ArgumentOutOfRangeException(NameOf(frequentCount))
            If recentCount < 0 Then Throw New ArgumentOutOfRangeException(NameOf(recentCount))
            Dim pinned As HashSet(Of String) = PinnedKeys(pins)
            Dim candidates As New List(Of CandidatePath)()
            Dim shown As New HashSet(Of String)(StringComparer.Ordinal)
            If orders IsNot Nothing Then
                Dim frequent As List(Of UsageEntry) = usage.GetTop(Integer.MaxValue).Where(Function(entry) Not pinned.Contains(entry.PathKey)).ToList()
                For Each entry As UsageEntry In orders.Frequent.Arrange(CandidatesFrequentList, frequent.Take(frequentCount), frequent, Function(item) item.PathKey, frequentCount)
                    shown.Add(entry.PathKey)
                    candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Frequent, entry.DisplayPath))
                Next
                Dim latest As List(Of RecentEntry) = recent.GetLatest(Integer.MaxValue).Where(Function(entry) Not shown.Contains(AppDatabase.PathKey(entry.Path))).ToList()
                For Each entry As RecentEntry In orders.Recent.Arrange(CandidatesRecentList, latest.Take(recentCount), latest, Function(item) AppDatabase.PathKey(item.Path), recentCount)
                    candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Recent, entry.DisplayPath))
                Next
                Return candidates
            End If
            ' ピン留め済みの分を除いても足りるよう、多めに読む
            For Each entry As UsageEntry In usage.GetTop(frequentCount + pinned.Count)
                If shown.Count >= frequentCount Then Exit For
                If pinned.Contains(entry.PathKey) OrElse Not shown.Add(entry.PathKey) Then Continue For
                candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Frequent, entry.DisplayPath))
            Next
            Dim recentShown As Integer = 0
            For Each entry As RecentEntry In recent.GetLatest(recentCount + shown.Count)
                If recentShown >= recentCount Then Exit For
                If Not shown.Add(AppDatabase.PathKey(entry.Path)) Then Continue For
                candidates.Add(New CandidatePath(entry.Path, entry.IsFolder, CandidateSection.Recent, entry.DisplayPath))
                recentShown += 1
            Next
            Return candidates
        End Function

    End Class

End Namespace
