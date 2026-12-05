Namespace Tabs

    ''' <summary>
    ''' エクスプローラのタブの帯（02 §5.1。07 §1 #252。M4-17）の幅と位置の計算。入りきらないときは、長いタブから同じ幅まで縮め（最小の幅まで）、それでも
    ''' 入らなければ送る（帯の左右の矢印・ホイール）。座標は帯の中身の座標（左端が 0。送った分は呼ぶ側が引く）。
    ''' </summary>
    Public NotInheritable Class TabStripLayout

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 各タブの幅。preferred（文字に合わせた幅）を minWidth〜maxWidth に収め、合計が available を超えるなら、長いものから同じ幅（cap）に縮める
        ''' （cap は minWidth より小さくしない。それでも超えるなら、合計は available より大きくなる＝送る）。
        ''' </summary>
        Public Shared Function Widths(preferred As IReadOnlyList(Of Integer), available As Integer, minWidth As Integer, maxWidth As Integer) As Integer()
            If preferred Is Nothing Then Throw New ArgumentNullException(NameOf(preferred))
            If minWidth < 1 Then Throw New ArgumentOutOfRangeException(NameOf(minWidth))
            If maxWidth < minWidth Then Throw New ArgumentOutOfRangeException(NameOf(maxWidth))
            Dim count As Integer = preferred.Count
            Dim desired(count - 1) As Integer
            Dim total As Long = 0
            For i As Integer = 0 To count - 1
                desired(i) = Math.Max(minWidth, Math.Min(maxWidth, preferred(i)))
                total += desired(i)
            Next
            If total <= available Then Return desired
            ' 短いものから順に、そのままの幅で入るかを見て、入らなくなったところで残りを同じ幅に分ける
            Dim sorted As Integer() = DirectCast(desired.Clone(), Integer())
            Array.Sort(sorted)
            Dim remaining As Long = Math.Max(0, available)
            Dim cap As Integer = maxWidth
            For i As Integer = 0 To count - 1
                Dim rest As Integer = count - i
                If CLng(sorted(i)) * rest <= remaining Then
                    remaining -= sorted(i)
                Else
                    cap = CInt(remaining \ rest)
                    Exit For
                End If
            Next
            cap = Math.Max(minWidth, cap)
            Dim result(count - 1) As Integer
            For i As Integer = 0 To count - 1
                result(i) = Math.Min(desired(i), cap)
            Next
            Return result
        End Function

        ''' <summary>幅の合計。</summary>
        Public Shared Function Total(widths As IReadOnlyList(Of Integer)) As Integer
            If widths Is Nothing Then Return 0
            Dim sum As Integer = 0
            For Each width As Integer In widths
                sum += width
            Next
            Return sum
        End Function

        ''' <summary>index のタブの左端（中身の座標）。</summary>
        Public Shared Function LeftOf(widths As IReadOnlyList(Of Integer), index As Integer) As Integer
            If widths Is Nothing Then Return 0
            Dim left As Integer = 0
            For i As Integer = 0 To Math.Min(index, widths.Count) - 1
                left += widths(i)
            Next
            Return left
        End Function

        ''' <summary>中身の座標 x にあるタブ（なければ -1）。</summary>
        Public Shared Function IndexAt(widths As IReadOnlyList(Of Integer), x As Integer) As Integer
            If widths Is Nothing OrElse x < 0 Then Return -1
            Dim left As Integer = 0
            For i As Integer = 0 To widths.Count - 1
                If x < left + widths(i) Then Return i
                left += widths(i)
            Next
            Return -1
        End Function

        ''' <summary>送る量（offset）を、0〜（合計 − 見える幅）に収める。</summary>
        Public Shared Function ClampOffset(widths As IReadOnlyList(Of Integer), offset As Integer, viewport As Integer) As Integer
            Return Math.Max(0, Math.Min(offset, Math.Max(0, Total(widths) - viewport)))
        End Function

        ''' <summary>index のタブがすべて見えるように送る量（今の offset から、いちばん少なく動かす）。</summary>
        Public Shared Function EnsureVisible(widths As IReadOnlyList(Of Integer), index As Integer, offset As Integer, viewport As Integer) As Integer
            If widths Is Nothing OrElse index < 0 OrElse index >= widths.Count Then Return ClampOffset(widths, offset, viewport)
            Dim left As Integer = LeftOf(widths, index)
            Dim right As Integer = left + widths(index)
            Dim result As Integer = offset
            If right > result + viewport Then result = right - viewport
            If left < result Then result = left
            Return ClampOffset(widths, result, viewport)
        End Function

        ''' <summary>
        ''' ドラッグで並べ替えるときの移し先。タブをつかんで、中身の座標 x に指がある。指の下のタブの位置（帯の左より左なら先頭、右より右なら末尾）。
        ''' </summary>
        Public Shared Function MoveTarget(widths As IReadOnlyList(Of Integer), x As Integer) As Integer
            If widths Is Nothing OrElse widths.Count = 0 Then Return -1
            If x < 0 Then Return 0
            Dim index As Integer = IndexAt(widths, x)
            If index < 0 Then Return widths.Count - 1
            Return index
        End Function

        ''' <summary>次（forward）・前のタブ（端では反対の端へ回る）。タブがなければ -1。</summary>
        Public Shared Function NextIndex(count As Integer, current As Integer, forward As Boolean) As Integer
            If count <= 0 Then Return -1
            If current < 0 OrElse current >= count Then Return 0
            Return If(forward, (current + 1) Mod count, (current - 1 + count) Mod count)
        End Function

    End Class

End Namespace
