Imports MarkdownExplorer.Core.QuickAccess

Namespace Viewer

    ''' <summary>
    ''' Markdown クイックオープン（02 §7.4・03 §2.1。M2-52）で、入力が空のときに出す候補（よく使う・最近使った Markdown）を選ぶ。よく使う → 最近使った の順に、
    ''' Markdown の拡張子のファイルだけを、同じパス（大文字小文字の違いを除く）は 1 回だけ、上限まで並べる。
    ''' </summary>
    Public NotInheritable Class QuickOpenCandidates

        Private Sub New()
        End Sub

        ''' <summary>
        ''' frequentPaths（よく使うファイル。多い順）と recentPaths（最近使ったファイル。新しい順）から選ぶ。フォルダは呼び出し側で除いておく。
        ''' </summary>
        Public Shared Function [Select](frequentPaths As IEnumerable(Of String), recentPaths As IEnumerable(Of String), markdownExtensions As IEnumerable(Of String),
                                        maxCount As Integer) As List(Of CandidatePath)
            Return SelectPairs(If(frequentPaths, Enumerable.Empty(Of String)()).Select(Function(path) Tuple.Create(path, CType(Nothing, String))),
                               If(recentPaths, Enumerable.Empty(Of String)()).Select(Function(path) Tuple.Create(path, CType(Nothing, String))),
                               markdownExtensions, maxCount)
        End Function

        ''' <summary>（照合用の表記、表示用の表記）の並びから選ぶ（パスだけの <c>Select</c> と同じ決まり。表示用の表記は候補に添える。07 §1 #315）。</summary>
        Private Shared Function SelectPairs(frequent As IEnumerable(Of Tuple(Of String, String)), recent As IEnumerable(Of Tuple(Of String, String)),
                                            markdownExtensions As IEnumerable(Of String), maxCount As Integer) As List(Of CandidatePath)
            Dim extensions As String() = If(markdownExtensions, Enumerable.Empty(Of String)()).Where(Function(extension) Not String.IsNullOrEmpty(extension)).ToArray()
            Dim candidates As New List(Of CandidatePath)()
            Dim shown As New HashSet(Of String)(StringComparer.Ordinal)
            Add(candidates, shown, frequent, CandidateSection.Frequent, extensions, maxCount)
            Add(candidates, shown, recent, CandidateSection.Recent, extensions, maxCount)
            Return candidates
        End Function

        ''' <summary>
        ''' 利用の記録から選ぶ（よく使うファイル → 最近使ったファイル。Markdown だけ）。orders を渡すと、起動している間の並びを保つ（02 §4.3、M4-07。
        ''' Markdown に絞ってから並べる。一覧は maxCount 件で切るので、並びを保つ件数も maxCount までにし、今の上位に入っていない古い項目から外す。M4-24）。
        ''' 候補には表示用の表記を添える（入力が空のときの一覧に出す。02 §4.2、07 §1 #315）。
        ''' </summary>
        Public Shared Function SelectFrom(usage As UsageStore, recent As RecentStore, markdownExtensions As IEnumerable(Of String), maxCount As Integer,
                                          Optional orders As QuickAccessOrders = Nothing) As List(Of CandidatePath)
            If usage Is Nothing Then Throw New ArgumentNullException(NameOf(usage))
            If recent Is Nothing Then Throw New ArgumentNullException(NameOf(recent))
            Dim extensions As String() = If(markdownExtensions, Enumerable.Empty(Of String)()).Where(Function(extension) Not String.IsNullOrEmpty(extension)).ToArray()
            Dim isMarkdown As Func(Of String, Boolean) = Function(path) Not String.IsNullOrEmpty(path) AndAlso extensions.Any(Function(extension) path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            Dim frequent As List(Of UsageEntry) = usage.GetTop(Integer.MaxValue, UsageKind.Files).Where(Function(entry) isMarkdown(entry.Path)).ToList()
            Dim latest As List(Of RecentEntry) = recent.GetLatest(Integer.MaxValue).Where(Function(entry) Not entry.IsFolder AndAlso isMarkdown(entry.Path)).ToList()
            Dim frequentPaths As IEnumerable(Of Tuple(Of String, String))
            Dim recentPaths As IEnumerable(Of Tuple(Of String, String))
            If orders Is Nothing Then
                frequentPaths = frequent.Select(Function(entry) Tuple.Create(entry.Path, entry.DisplayPath))
                recentPaths = latest.Select(Function(entry) Tuple.Create(entry.Path, entry.DisplayPath))
            Else
                frequentPaths = orders.Frequent.Arrange(FrequentList, frequent.Take(maxCount), frequent, Function(entry) entry.PathKey, maxCount, limit:=maxCount).
                    Select(Function(entry) Tuple.Create(entry.Path, entry.DisplayPath))
                recentPaths = orders.Recent.Arrange(RecentList, latest.Take(maxCount), latest, Function(entry) AppDatabase.PathKey(entry.Path), maxCount, limit:=maxCount).
                    Select(Function(entry) Tuple.Create(entry.Path, entry.DisplayPath))
            End If
            Return SelectPairs(frequentPaths, recentPaths, extensions, maxCount)
        End Function

        ''' <summary>並びを保つ一覧の名前（<see cref="StableOrder"/>）。</summary>
        Private Const FrequentList As String = "quickopen-frequent"
        Private Const RecentList As String = "quickopen-recent"

        ''' <summary>paths（照合用の表記、表示用の表記〔Nothing なら照合用〕）のうち、Markdown で、まだ出していない場所を上限まで足す。</summary>
        Private Shared Sub Add(candidates As List(Of CandidatePath), shown As HashSet(Of String), paths As IEnumerable(Of Tuple(Of String, String)), section As CandidateSection,
                               extensions As String(), maxCount As Integer)
            For Each item As Tuple(Of String, String) In paths
                If candidates.Count >= maxCount Then Return
                Dim path As String = item.Item1
                If String.IsNullOrEmpty(path) OrElse Not extensions.Any(Function(extension) path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) Then Continue For
                If Not shown.Add(AppDatabase.PathKey(path)) Then Continue For
                candidates.Add(New CandidatePath(path, False, section, item.Item2))
            Next
        End Sub

    End Class

End Namespace
