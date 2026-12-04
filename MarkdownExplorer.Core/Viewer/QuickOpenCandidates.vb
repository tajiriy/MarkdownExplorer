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
            Dim extensions As String() = If(markdownExtensions, Enumerable.Empty(Of String)()).Where(Function(extension) Not String.IsNullOrEmpty(extension)).ToArray()
            Dim candidates As New List(Of CandidatePath)()
            Dim shown As New HashSet(Of String)(StringComparer.Ordinal)
            Add(candidates, shown, frequentPaths, CandidateSection.Frequent, extensions, maxCount)
            Add(candidates, shown, recentPaths, CandidateSection.Recent, extensions, maxCount)
            Return candidates
        End Function

        Private Shared Sub Add(candidates As List(Of CandidatePath), shown As HashSet(Of String), paths As IEnumerable(Of String), section As CandidateSection,
                               extensions As String(), maxCount As Integer)
            If paths Is Nothing Then Return
            For Each path As String In paths
                If candidates.Count >= maxCount Then Return
                If String.IsNullOrEmpty(path) OrElse Not extensions.Any(Function(extension) path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) Then Continue For
                If Not shown.Add(AppDatabase.PathKey(path)) Then Continue For
                candidates.Add(New CandidatePath(path, False, section))
            Next
        End Sub

    End Class

End Namespace
