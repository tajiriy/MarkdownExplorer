Namespace FileSystem

    ''' <summary>ドライブの一覧の並べ替えの列（02 §5.7。M4-267）。</summary>
    Public Enum DriveListColumn
        Name
        Type
        Total
        Free
    End Enum

    ''' <summary>
    ''' ドライブの一覧の並べ替え（02 §5.7。M4-267）。名前の昇順はサイドバーの順（表示名の文字の順では、ドライブの文字が名前の後ろにあって意味をなさないため）、
    ''' 種類は文字の順、合計サイズ・空き領域はバイト数で比べ、分からない行はどちらの向きでも後ろに置く。同じ値ならサイドバーの順（向きによらない）。
    ''' </summary>
    Public NotInheritable Class DriveListSort

        Private Sub New()
        End Sub

        ''' <summary>並べ替えの比較を作る（descending は逆順）。</summary>
        Public Shared Function CreateComparison(column As DriveListColumn, descending As Boolean) As Comparison(Of DriveListRow)
            Return Function(x, y)
                       Dim result As Integer
                       Select Case column
                           Case DriveListColumn.Type
                               result = NaturalStringComparer.Instance.Compare(x.TypeText, y.TypeText)
                           Case DriveListColumn.Total, DriveListColumn.Free
                               ' 分からない行は、向きにかかわらず後ろ
                               If (x.Space Is Nothing) <> (y.Space Is Nothing) Then Return If(x.Space Is Nothing, 1, -1)
                               If x.Space Is Nothing Then
                                   result = 0
                               ElseIf column = DriveListColumn.Total Then
                                   result = x.Space.TotalBytes.CompareTo(y.Space.TotalBytes)
                               Else
                                   result = x.Space.FreeBytes.CompareTo(y.Space.FreeBytes)
                               End If
                           Case Else
                               result = x.Order.CompareTo(y.Order)
                       End Select
                       If result <> 0 Then Return If(descending, -result, result)
                       Return x.Order.CompareTo(y.Order)
                   End Function
        End Function

        ''' <summary>rows を並べ替えた新しいリストを返す（<see cref="CreateComparison"/>。同じ値ならサイドバーの順なので、並べ替えるたびに同じ並びになる）。</summary>
        Public Shared Function Sort(rows As IEnumerable(Of DriveListRow), column As DriveListColumn, descending As Boolean) As List(Of DriveListRow)
            If rows Is Nothing Then Throw New ArgumentNullException(NameOf(rows))
            Dim sorted As New List(Of DriveListRow)(rows)
            sorted.Sort(CreateComparison(column, descending))
            Return sorted
        End Function

    End Class

End Namespace
