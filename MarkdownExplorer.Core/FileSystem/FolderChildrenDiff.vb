Namespace FileSystem

    ''' <summary>ツリーのフォルダの項目の、今の子の 1 つ（<see cref="FolderChildrenDiff"/> の入力）。</summary>
    Public Structure FolderChild

        Public Sub New(text As String, isFolder As Boolean)
            Me.Text = text
            Me.IsFolder = isFolder
        End Sub

        ''' <summary>子の名前（項目の文字）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>フォルダの項目か（仮の行など、フォルダでない子は除く）。</summary>
        Public ReadOnly Property IsFolder As Boolean

    End Structure

    ''' <summary>読んだ順の名前 1 つに対する手順（<see cref="FolderChildrenDiff.Steps"/>）。</summary>
    Public Structure FolderChildStep

        Public Sub New(existingIndex As Integer, rename As Boolean, move As Boolean)
            Me.ExistingIndex = existingIndex
            Me.Rename = rename
            Me.Move = move
        End Sub

        ''' <summary>残った子（除いた後の並びの番号）を使うならその番号、なければ新しく作るので -1。</summary>
        Public ReadOnly Property ExistingIndex As Integer

        ''' <summary>大文字小文字だけ変わった（文字・パスを付け直す）。</summary>
        Public ReadOnly Property Rename As Boolean

        ''' <summary>この名前の位置へ動かす必要がある（並びが同じなら動かさない）。</summary>
        Public ReadOnly Property Move As Boolean

    End Structure

    ''' <summary>
    ''' ツリーのフォルダの項目の下を、読み直した名前の並びに合わせる差分の計算（M4-353d。RF-08）。なくなったフォルダと仮の行を除き、残った項目は使い回して
    ''' 並べ（並びが同じなら動かさない。開いている下のフォルダを保つため）、増えたフォルダは作る。<c>TreeView</c> の操作・読み込み・間引きは画面の側。
    ''' </summary>
    Public NotInheritable Class FolderChildrenDiff

        Private Sub New(removeIndices As List(Of Integer), remainingCount As Integer, steps As List(Of FolderChildStep))
            Me.RemoveIndices = removeIndices
            Me.RemainingCount = remainingCount
            Me.Steps = steps
        End Sub

        ''' <summary>除く子の、今の並びでの番号（大きい順。この順に除けば、番号がずれない）。フォルダでない子と、読んだ名前にない子。</summary>
        Public ReadOnly Property RemoveIndices As IReadOnlyList(Of Integer)

        ''' <summary>除いた後に残る子の数。0 なら、まとめて足す（<see cref="Steps"/> は空）。</summary>
        Public ReadOnly Property RemainingCount As Integer

        ''' <summary>読んだ名前ごとの手順（names と同じ順）。<see cref="RemainingCount"/> が 0 のときは空。</summary>
        Public ReadOnly Property Steps As IReadOnlyList(Of FolderChildStep)

        ''' <summary>
        ''' children（今の子の並び）を names（読んだ順の名前）に合わせる手順を作る。名前の比べ方は大文字小文字を区別しない（残った子を名前で引くとき、
        ''' 大文字小文字だけ違う名前が 2 つあれば最初のもの。引かれなかった子は、手順の後に並びの後ろへ残るので、画面の側が除く）。
        ''' </summary>
        Public Shared Function Compute(children As IReadOnlyList(Of FolderChild), names As IReadOnlyList(Of String)) As FolderChildrenDiff
            If children Is Nothing Then Throw New ArgumentNullException(NameOf(children))
            If names Is Nothing Then Throw New ArgumentNullException(NameOf(names))
            Dim wanted As New HashSet(Of String)(names, StringComparer.OrdinalIgnoreCase)
            Dim remaining As New List(Of Integer)()
            Dim removed As New List(Of Integer)()
            For i As Integer = 0 To children.Count - 1
                If Not children(i).IsFolder OrElse Not wanted.Contains(children(i).Text) Then
                    removed.Add(i)
                Else
                    remaining.Add(i)
                End If
            Next
            removed.Reverse()
            Dim steps As New List(Of FolderChildStep)()
            If remaining.Count = 0 Then Return New FolderChildrenDiff(removed, 0, steps)
            ' 残った子を名前で引く
            Dim existing As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            For position As Integer = 0 To remaining.Count - 1
                Dim text As String = children(remaining(position)).Text
                If Not existing.ContainsKey(text) Then existing.Add(text, position)
            Next
            ' 並びの今の様子（残った子の番号。新しい子は、残った子の数以上の番号）を、手順に沿って進める
            Dim order As New List(Of Integer)(Enumerable.Range(0, remaining.Count))
            For k As Integer = 0 To names.Count - 1
                Dim position As Integer
                If existing.TryGetValue(names(k), position) Then
                    existing.Remove(names(k))
                    Dim rename As Boolean = Not String.Equals(children(remaining(position)).Text, names(k), StringComparison.Ordinal)
                    Dim move As Boolean = k >= order.Count OrElse order(k) <> position
                    If move Then
                        order.Remove(position)
                        order.Insert(k, position)
                    End If
                    steps.Add(New FolderChildStep(position, rename, move))
                Else
                    order.Insert(k, remaining.Count + k)
                    steps.Add(New FolderChildStep(-1, False, False))
                End If
            Next
            Return New FolderChildrenDiff(removed, remaining.Count, steps)
        End Function

    End Class

End Namespace
