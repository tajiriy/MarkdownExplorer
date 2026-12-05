Namespace Settings

    ''' <summary>
    ''' フォントの欄（全般の画面のフォント、ビューワのフォント。02 §10、07 §1 #259、M4-13）に並べるフォントの名前をそろえる。OS から読む部分は本体にある
    ''' （<c>FontChoice</c>）。
    ''' </summary>
    Public NotInheritable Class FontNames

        Private Sub New()
        End Sub

        ''' <summary>
        ''' names（インストールされているフォントの名前）を、欄に並べる一覧にする。前後の空白を除き、空のものと縦書き用の名前（「@」で始まる）を除き、
        ''' 大文字小文字だけが違う重なりは最初のものを残し、大文字小文字を区別せずに並べる。
        ''' </summary>
        Public Shared Function Arrange(names As IEnumerable(Of String)) As IReadOnlyList(Of String)
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim result As New List(Of String)()
            If names IsNot Nothing Then
                For Each raw As String In names
                    If raw Is Nothing Then Continue For
                    Dim name As String = raw.Trim()
                    If name.Length = 0 OrElse name.StartsWith("@", StringComparison.Ordinal) Then Continue For
                    If seen.Add(name) Then result.Add(name)
                Next
            End If
            ' 同じ順に並べる（大文字小文字を区別しない比較で同じものはないので、順は決まる）
            result.Sort(StringComparer.OrdinalIgnoreCase)
            Return result
        End Function

    End Class

End Namespace
