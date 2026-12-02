Namespace FileSystem

    ''' <summary>一覧の並べ替えの列（M1-13）。</summary>
    Public Enum SortColumn
        Name
        Modified
        Type
        Size
    End Enum

    ''' <summary>
    ''' 一覧の並べ替え（M1-13）。標準エクスプローラと同じく、フォルダはいつもファイルより前に置き、名前は数字を数として比べる
    ''' （file2 は file10 より前）。同じ値の項目は名前の順にする。
    ''' </summary>
    Public NotInheritable Class FolderSort

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 並べ替えの比較を作る。typeName は種類の列で並べるときの種類の名前（OS から取る。Nothing なら拡張子）で、
        ''' 並べ替えを呼んだスレッドで呼ばれる。
        ''' </summary>
        Public Shared Function CreateComparison(column As SortColumn, descending As Boolean,
                                                Optional typeName As Func(Of FileEntry, String) = Nothing) As Comparison(Of FileEntry)
            Dim typeNameOf As Func(Of FileEntry, String) = typeName
            If typeNameOf Is Nothing Then typeNameOf = Function(entry) IO.Path.GetExtension(entry.Name)
            Return Function(x, y)
                       ' フォルダは並べ替えの向きにかかわらず前に置く
                       If x.IsDirectory <> y.IsDirectory Then Return If(x.IsDirectory, -1, 1)
                       Dim result As Integer
                       Select Case column
                           Case SortColumn.Modified
                               result = x.LastWriteTimeUtc.CompareTo(y.LastWriteTimeUtc)
                           Case SortColumn.Type
                               result = NaturalStringComparer.Instance.Compare(typeNameOf(x), typeNameOf(y))
                           Case SortColumn.Size
                               result = x.Size.CompareTo(y.Size)
                           Case Else
                               result = 0
                       End Select
                       If result = 0 Then result = NaturalStringComparer.Instance.Compare(x.Name, y.Name)
                       Return If(descending, -result, result)
                   End Function
        End Function

        ''' <summary>entries を並べ替えた新しいリストを返す（<see cref="CreateComparison"/>）。</summary>
        Public Shared Function Sort(entries As IEnumerable(Of FileEntry), column As SortColumn, descending As Boolean,
                                    Optional typeName As Func(Of FileEntry, String) = Nothing) As List(Of FileEntry)
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim sorted As New List(Of FileEntry)(entries)
            sorted.Sort(CreateComparison(column, descending, typeName))
            Return sorted
        End Function

    End Class

    ''' <summary>
    ''' 数字の並びを数として比べる、大文字小文字を区別しない比較（標準エクスプローラの名前の並びに近いもの）。
    ''' 「file2」は「file10」より前。数として同じなら短いほう（先頭の 0 が少ないほう）を前にし、最後に序数で比べて順序を決める。
    ''' 数字は ASCII の 0〜9 だけを数として扱う（全角の数字などは 1 文字ずつ比べる）。
    ''' </summary>
    Public NotInheritable Class NaturalStringComparer
        Implements IComparer(Of String)

        Public Shared ReadOnly Instance As New NaturalStringComparer()

        Private Sub New()
        End Sub

        Public Function Compare(x As String, y As String) As Integer Implements IComparer(Of String).Compare
            If ReferenceEquals(x, y) Then Return 0
            If x Is Nothing Then Return -1
            If y Is Nothing Then Return 1
            Dim i As Integer = 0
            Dim j As Integer = 0
            While i < x.Length AndAlso j < y.Length
                If IsAsciiDigit(x(i)) AndAlso IsAsciiDigit(y(j)) Then
                    ' 先頭の 0 を飛ばしてから、数字の並びの長さ（桁数）を比べる。大きな数でもあふれない
                    While i < x.Length - 1 AndAlso x(i) = "0"c AndAlso IsAsciiDigit(x(i + 1))
                        i += 1
                    End While
                    While j < y.Length - 1 AndAlso y(j) = "0"c AndAlso IsAsciiDigit(y(j + 1))
                        j += 1
                    End While
                    Dim startX As Integer = i
                    Dim startY As Integer = j
                    While i < x.Length AndAlso IsAsciiDigit(x(i))
                        i += 1
                    End While
                    While j < y.Length AndAlso IsAsciiDigit(y(j))
                        j += 1
                    End While
                    Dim lengthX As Integer = i - startX
                    Dim lengthY As Integer = j - startY
                    If lengthX <> lengthY Then Return lengthX.CompareTo(lengthY)
                    Dim numeric As Integer = String.CompareOrdinal(x, startX, y, startY, lengthX)
                    If numeric <> 0 Then Return numeric
                Else
                    Dim result As Integer = String.Compare(x, i, y, j, 1, StringComparison.OrdinalIgnoreCase)
                    If result <> 0 Then Return result
                    i += 1
                    j += 1
                End If
            End While
            If i < x.Length Then Return 1
            If j < y.Length Then Return -1
            ' 同じに見えるもの（大文字小文字、先頭の 0 の数だけが違う）も、順序が決まるようにする
            Dim lengthResult As Integer = x.Length.CompareTo(y.Length)
            If lengthResult <> 0 Then Return lengthResult
            Return String.CompareOrdinal(x, y)
        End Function

        ''' <summary>
        ''' 文字の配列の一部どうしを、<see cref="Compare(String, String)"/> と同じ規則で比べる（文字列を作らずに、名前プールの名前を比べるため。
        ''' 検索結果の並び。M1-72）。大文字小文字を区別しない比較は、1 文字ずつ <see cref="Char.ToUpperInvariant"/> でそろえる（序数で大文字小文字を
        ''' 区別しない比較と同じ）。
        ''' </summary>
        Public Shared Function Compare(x As Char(), xStart As Integer, xLength As Integer, y As Char(), yStart As Integer, yLength As Integer) As Integer
            Dim i As Integer = 0
            Dim j As Integer = 0
            While i < xLength AndAlso j < yLength
                Dim a As Char = x(xStart + i)
                Dim b As Char = y(yStart + j)
                If IsAsciiDigit(a) AndAlso IsAsciiDigit(b) Then
                    While i < xLength - 1 AndAlso x(xStart + i) = "0"c AndAlso IsAsciiDigit(x(xStart + i + 1))
                        i += 1
                    End While
                    While j < yLength - 1 AndAlso y(yStart + j) = "0"c AndAlso IsAsciiDigit(y(yStart + j + 1))
                        j += 1
                    End While
                    Dim startX As Integer = i
                    Dim startY As Integer = j
                    While i < xLength AndAlso IsAsciiDigit(x(xStart + i))
                        i += 1
                    End While
                    While j < yLength AndAlso IsAsciiDigit(y(yStart + j))
                        j += 1
                    End While
                    Dim lengthX As Integer = i - startX
                    Dim lengthY As Integer = j - startY
                    If lengthX <> lengthY Then Return lengthX.CompareTo(lengthY)
                    For k As Integer = 0 To lengthX - 1
                        Dim digitX As Char = x(xStart + startX + k)
                        Dim digitY As Char = y(yStart + startY + k)
                        If digitX <> digitY Then Return AscW(digitX) - AscW(digitY)
                    Next
                Else
                    If a <> b Then
                        Dim upperA As Char = Char.ToUpperInvariant(a)
                        Dim upperB As Char = Char.ToUpperInvariant(b)
                        If upperA <> upperB Then Return AscW(upperA) - AscW(upperB)
                    End If
                    i += 1
                    j += 1
                End If
            End While
            If i < xLength Then Return 1
            If j < yLength Then Return -1
            Dim lengthResult As Integer = xLength.CompareTo(yLength)
            If lengthResult <> 0 Then Return lengthResult
            For k As Integer = 0 To xLength - 1
                Dim charX As Char = x(xStart + k)
                Dim charY As Char = y(yStart + k)
                If charX <> charY Then Return AscW(charX) - AscW(charY)
            Next
            Return 0
        End Function

        Private Shared Function IsAsciiDigit(c As Char) As Boolean
            Return c >= "0"c AndAlso c <= "9"c
        End Function

    End Class

End Namespace
