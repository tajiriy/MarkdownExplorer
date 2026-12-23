Imports System.Text
Imports System.Text.RegularExpressions
Imports Markdig.Syntax

Namespace Editing

    ''' <summary>表の列の寄せ（02 §7.7 の「列の寄せ」）。</summary>
    Public Enum ColumnAlignment
        ''' <summary>指定なし（<c>---</c>）。</summary>
        None
        ''' <summary>左寄せ（<c>:--</c>）。</summary>
        Left
        ''' <summary>中央寄せ（<c>:-:</c>）。</summary>
        Center
        ''' <summary>右寄せ（<c>--:</c>）。</summary>
        Right
    End Enum

    ''' <summary>
    ''' 表（パイプテーブル）のソースの扱い（02 §7.7 の「列の寄せ」「数値の列を右寄せ」「行を削除」、04 §7.4。M4-49・M4-51）。
    ''' </summary>
    Public NotInheritable Class TableAlignment

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 区切りの行の形（<c>|</c>・<c>:</c>・<c>-</c>・空白だけで、<c>-</c> を含む。引用の中の表は、行頭の <c>&gt;</c> を許す。リストの中の表は字下げ）。
        ''' </summary>
        Private Shared ReadOnly DelimiterRow As New Regex("^(\s*>)*[\s|:\-]*-[\s|:\-]*$", RegexOptions.CultureInvariant)

        ''' <summary>行頭の引用の印と字下げ（表の中身の前）。</summary>
        Private Shared ReadOnly LinePrefix As New Regex("^(\s*>)*\s*", RegexOptions.CultureInvariant)

        ''' <summary>数値のセル（NFKC で半角にし、− を - にしてから）。符号・通貨の記号・3 桁ごとの , ・小数・% を許す。</summary>
        Private Shared ReadOnly NumericCell As New Regex("^[+-]?[¥$€£]?(\d{1,3}(,\d{3})+|\d+)(\.\d+)?%?$", RegexOptions.CultureInvariant)

        ''' <summary>line が表の区切りの行か（<c>|:--|--:|</c> など）。</summary>
        Public Shared Function IsDelimiterRow(line As String) As Boolean
            Return line IsNot Nothing AndAlso DelimiterRow.IsMatch(line)
        End Function

        ''' <summary>行のセル（行頭の印・前後の | を除き、エスケープしていない | で分けたもの。文字の位置は行の中の位置）。</summary>
        Private NotInheritable Class Cell
            Public Start As Integer
            Public Length As Integer
        End Class

        Private Shared Function SplitCells(line As String) As List(Of Cell)
            Dim result As New List(Of Cell)()
            Dim position As Integer = LinePrefix.Match(line).Length
            Dim [end] As Integer = line.Length
            While [end] > position AndAlso Char.IsWhiteSpace(line([end] - 1))
                [end] -= 1
            End While
            If position < [end] AndAlso line(position) = "|"c Then position += 1
            If [end] > position AndAlso line([end] - 1) = "|"c AndAlso Not (([end] - 2) >= position AndAlso line([end] - 2) = "\"c) Then [end] -= 1
            Dim start As Integer = position
            Dim i As Integer = position
            While i < [end]
                If line(i) = "\"c Then
                    i += 2
                    Continue While
                End If
                If line(i) = "|"c Then
                    result.Add(New Cell With {.Start = start, .Length = i - start})
                    start = i + 1
                End If
                i += 1
            End While
            result.Add(New Cell With {.Start = start, .Length = Math.Min(i, [end]) - start})
            Return result
        End Function

        ''' <summary>
        ''' 列（0 から）の寄せを替える置き換え（区切りの行の 1 行を替える。<c>-</c> の数は保ち、<c>:</c> を足す分だけ減らす。1 つは残す）。区切りの行が
        ''' 読めない・列がない・変わらないときは Nothing。
        ''' </summary>
        Public Shared Function SetAlignment(text As String, table As EditBlock, column As Integer, alignment As ColumnAlignment) As TextEdit
            Return SetAlignments(text, table, New Dictionary(Of Integer, ColumnAlignment) From {{column, alignment}})
        End Function

        ''' <summary>
        ''' 列（0 から）ごとの寄せ（区切りの行のセルの <c>:</c> から。表の行を足す入力欄の列の数と寄せ。M4-126）。列の数は区切りの行のセルの数
        ''' （<see cref="BlockInsertion.TableRows"/> が受けるセルの数。Markdig の表示は、セルの多い行に合わせて列を増やすことがあるが、足す行は区切りの
        ''' 行に合わせる）。区切りの行が読めないときは空。
        ''' </summary>
        Public Shared Function Alignments(text As String, table As EditBlock) As List(Of ColumnAlignment)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            Dim result As New List(Of ColumnAlignment)()
            If table.Table Is Nothing Then Return result
            Dim line As String = New LineIndex(text).LineText(table.Table.DelimiterLine)
            If Not IsDelimiterRow(line) Then Return result
            For Each cell As Cell In SplitCells(line)
                Dim body As String = line.Substring(cell.Start, cell.Length).Trim()
                Dim left As Boolean = body.StartsWith(":", StringComparison.Ordinal)
                Dim right As Boolean = body.Length > 1 AndAlso body.EndsWith(":", StringComparison.Ordinal)
                If left AndAlso right Then
                    result.Add(ColumnAlignment.Center)
                ElseIf left Then
                    result.Add(ColumnAlignment.Left)
                ElseIf right Then
                    result.Add(ColumnAlignment.Right)
                Else
                    result.Add(ColumnAlignment.None)
                End If
            Next
            Return result
        End Function

        ''' <summary>
        ''' 見出しの行を除くセルのうち、空でないセルが 1 つ以上あり、それがすべて数値の列（0 から）。
        ''' </summary>
        Public Shared Function NumericColumns(text As String, table As EditBlock) As List(Of Integer)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            Dim result As New List(Of Integer)()
            If table.Table Is Nothing Then Return result
            Dim lines As New LineIndex(text)
            Dim count As Integer = SplitCells(lines.LineText(table.Table.DelimiterLine)).Count
            Dim numeric(count - 1) As Boolean
            Dim filled(count - 1) As Boolean
            For c As Integer = 0 To count - 1
                numeric(c) = True
            Next
            For Each line As Integer In table.Table.BodyLines
                Dim row As String = lines.LineText(line)
                Dim cells As List(Of Cell) = SplitCells(row)
                For c As Integer = 0 To Math.Min(count, cells.Count) - 1
                    Dim value As String = row.Substring(cells(c).Start, cells(c).Length).Trim()
                    If value.Length = 0 Then Continue For
                    filled(c) = True
                    If Not IsNumericCell(value) Then numeric(c) = False
                Next
            Next
            For c As Integer = 0 To count - 1
                If filled(c) AndAlso numeric(c) Then result.Add(c)
            Next
            Return result
        End Function

        ''' <summary>セルの文字が数値か（NFKC で全角を半角にし、− を - にしてから。正規化できない文字〔対のないサロゲート〕は数値でない）。</summary>
        Private Shared Function IsNumericCell(value As String) As Boolean
            Dim normalized As String
            Try
                normalized = value.Normalize(NormalizationForm.FormKC)
            Catch ex As ArgumentException
                Return False
            End Try
            Return NumericCell.IsMatch(normalized.Replace(ChrW(&H2212), "-"c))
        End Function

        ''' <summary>数値の列をすべて右寄せにする置き換え（数値の列がない・変わらないときは Nothing）。</summary>
        Public Shared Function RightAlignNumericColumns(text As String, table As EditBlock) As TextEdit
            Dim alignments As New Dictionary(Of Integer, ColumnAlignment)()
            For Each column As Integer In NumericColumns(text, table)
                alignments(column) = ColumnAlignment.Right
            Next
            If alignments.Count = 0 Then Return Nothing
            Return SetAlignments(text, table, alignments)
        End Function

        ''' <summary>列ごとの寄せを替える置き換え（区切りの行の 1 行を替える）。</summary>
        Private Shared Function SetAlignments(text As String, table As EditBlock, alignments As Dictionary(Of Integer, ColumnAlignment)) As TextEdit
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            If table.Table Is Nothing Then Return Nothing
            Dim lines As New LineIndex(text)
            Dim line As String = lines.LineText(table.Table.DelimiterLine)
            If Not IsDelimiterRow(line) Then Return Nothing
            Dim cells As List(Of Cell) = SplitCells(line)
            Dim builder As New StringBuilder(line)
            ' 後ろの列から替える（前の列の長さが変わっても、後ろの列の位置がずれないように）
            For c As Integer = cells.Count - 1 To 0 Step -1
                Dim alignment As ColumnAlignment
                If Not alignments.TryGetValue(c, alignment) Then Continue For
                Dim raw As String = line.Substring(cells(c).Start, cells(c).Length)
                Dim lead As Integer = raw.Length - raw.TrimStart().Length
                Dim body As String = raw.Trim()
                If body.Length = 0 Then Continue For
                Dim width As Integer = body.Length
                Dim left As Boolean = alignment = ColumnAlignment.Left OrElse alignment = ColumnAlignment.Center
                Dim right As Boolean = alignment = ColumnAlignment.Right OrElse alignment = ColumnAlignment.Center
                Dim colons As Integer = If(left, 1, 0) + If(right, 1, 0)
                Dim dashes As Integer = Math.Max(1, width - colons)
                Dim replaced As String = If(left, ":", "") & New String("-"c, dashes) & If(right, ":", "")
                builder.Remove(cells(c).Start + lead, body.Length).Insert(cells(c).Start + lead, replaced)
            Next
            Dim result As String = builder.ToString()
            If String.Equals(result, line, StringComparison.Ordinal) Then Return Nothing
            Return New TextEdit(lines.StartOf(table.Table.DelimiterLine), line, result)
        End Function

        ' ---- 列を折り返さない（02 §7.7 の「列を折り返さない」、04 §7.4。M4-227） ----

        ''' <summary>列を折り返さない印（見出しのセルに書く）。</summary>
        Public Const NoWrapMark As String = "<!-- nowrap -->"

        ''' <summary>見出しの行のセルが足りないときのわけ。</summary>
        Friend Const UnreadableHeader As String = "見出しの行のセルを読めないので、この列を折り返さない設定にできません（「ソースを編集」で直せます）"

        ''' <summary>印の形（<c>&lt;!--</c> と <c>--&gt;</c> の間が空白と nowrap だけ。変換の判定と同じ）。</summary>
        Private Shared ReadOnly NoWrapPattern As New Regex("^<!--\s*nowrap\s*-->$", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

        ''' <summary>見出しのセルに列を折り返さない印のある列（0 から。編集用の変換の構文木で決めたもの）。</summary>
        Public Shared Function NoWrapColumns(table As EditBlock) As List(Of Integer)
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            Dim result As New List(Of Integer)()
            If table.Table Is Nothing OrElse table.Table.NoWrapMarks Is Nothing Then Return result
            For c As Integer = 0 To table.Table.NoWrapMarks.Count - 1
                If table.Table.NoWrapMarks(c).Count > 0 Then result.Add(c)
            Next
            Return result
        End Function

        ''' <summary>
        ''' 列（0 から）を折り返さない印を付ける・外す置き換え（見出しの行の 1 行の中）。外すときは、その列の見出しのセルの印をすべて、それぞれの前の
        ''' 空白とともに消す。付けるときは、見出しの行のセルの中身の後ろ（後ろの空白の前）に
        ''' <see cref="NoWrapMark"/> を足す（前に空白を入れない。中身がエスケープしていない <c>\</c> で終わるときは、<c>\&lt;</c> にならないように空白を
        ''' 1 つ挟む）。見出しの行のセルが列まで足りなければ断る。すでにその状態なら何もしない（<see cref="EditAttempt.None"/>。印の位置が今のソースと
        ''' 合わないときも）。
        ''' </summary>
        ''' <remarks>外すときの前の空白は、前の文字がエスケープしていない <c>\</c> なら、印の後ろが空白のときだけ消す。</remarks>
        Public Shared Function SetNoWrap(text As String, table As EditBlock, column As Integer, noWrap As Boolean) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            If table.Table Is Nothing OrElse column < 0 Then Return EditAttempt.None
            Dim marks As IReadOnlyList(Of SourceSpan) = If(table.Table.NoWrapMarks IsNot Nothing AndAlso column < table.Table.NoWrapMarks.Count,
                table.Table.NoWrapMarks(column), Nothing)
            Dim lines As New LineIndex(text)
            Dim lineStart As Integer = lines.StartOf(table.Table.HeaderLine)
            Dim line As String = lines.LineText(table.Table.HeaderLine)
            If Not noWrap Then
                If marks Is Nothing OrElse marks.Count = 0 Then Return EditAttempt.None
                Return RemoveNoWrap(text, lineStart, line, marks)
            End If
            If marks IsNot Nothing AndAlso marks.Count > 0 Then Return EditAttempt.None
            ' 見出しのセルの位置は、構文木のセルから取る（行を | で分けると、リストの印と同じ行の表や、見出しのコードの中の | でずれる。B-ED-07）
            Dim cells As IReadOnlyList(Of SourceSpan) = table.Table.HeaderCells
            If cells Is Nothing OrElse column >= cells.Count Then Return EditAttempt.Refuse(UnreadableHeader)
            Dim lineEnd As Integer = lineStart + line.Length
            Dim cellStart As Integer = HeaderCellStart(text, cells, column, lineStart, lineEnd)
            If cellStart < 0 Then Return EditAttempt.Refuse(UnreadableHeader)
            Dim span As SourceSpan = cells(column)
            ' 空のセルの範囲は空（始めも終わりも使えない）。中身の終わりは、セルの始め
            Dim contentEnd As Integer = If(span.End < span.Start, cellStart, Math.Min(span.End + 1, lineEnd))
            While contentEnd > cellStart AndAlso Char.IsWhiteSpace(text(contentEnd - 1))
                contentEnd -= 1
            End While
            Dim inserted As String = If(EndsWithEscape(text.Substring(cellStart, contentEnd - cellStart)), " " & NoWrapMark, NoWrapMark)
            Return EditAttempt.Done(New TextEdit(contentEnd, "", inserted))
        End Function

        ''' <summary>
        ''' 見出しのセル column の始めの位置（ソース。見出しの行の中）。構文木のセルの範囲から取る。空のセル（範囲が空）は、前のセルの後ろの <c>|</c> の次
        ''' （最初のセルなら、行頭の <c>|</c> の次）。取れないときは -1。
        ''' </summary>
        Private Shared Function HeaderCellStart(text As String, cells As IReadOnlyList(Of SourceSpan), column As Integer, lineStart As Integer, lineEnd As Integer) As Integer
            Dim span As SourceSpan = cells(column)
            If span.End >= span.Start Then
                Return If(span.Start >= lineStart AndAlso span.Start <= lineEnd, span.Start, -1)
            End If
            Dim from As Integer
            If column = 0 Then
                from = lineStart
            Else
                Dim before As Integer = HeaderCellStart(text, cells, column - 1, lineStart, lineEnd)
                If before < 0 Then Return -1
                Dim previous As SourceSpan = cells(column - 1)
                from = If(previous.End >= previous.Start, previous.End + 1, before)
            End If
            Dim i As Integer = from
            While i < lineEnd
                If text(i) = "\"c Then
                    i += 2
                    Continue While
                End If
                If text(i) = "|"c Then Return i + 1
                i += 1
            End While
            Return -1
        End Function

        ''' <summary>見出しの行（line。ソースでは lineStart から）の中の印を、前の空白とともに消す 1 つの置き換え。</summary>
        Private Shared Function RemoveNoWrap(text As String, lineStart As Integer, line As String, marks As IReadOnlyList(Of SourceSpan)) As EditAttempt
            Dim lineEnd As Integer = lineStart + line.Length
            Dim ranges As New List(Of KeyValuePair(Of Integer, Integer))()
            For Each mark As SourceSpan In marks.OrderBy(Function(span) span.Start)
                Dim start As Integer = mark.Start
                Dim [end] As Integer = mark.End + 1
                ' 印の位置が今のソースの見出しの行の中で、印の形をしているか（合わなければ何もしない）
                If start < lineStart OrElse [end] > lineEnd OrElse Not NoWrapPattern.IsMatch(text.Substring(start, [end] - start)) Then Return EditAttempt.None
                Dim from As Integer = start
                While from > lineStart AndAlso (text(from - 1) = " "c OrElse text(from - 1) = vbTab)
                    from -= 1
                End While
                ' 前の空白の前がエスケープしていない \ なら、印の後ろが空白のときだけ消す（\| などのエスケープにしない）
                If from < start AndAlso EndsWithEscape(text.Substring(lineStart, from - lineStart)) AndAlso
                    Not ([end] < lineEnd AndAlso (text([end]) = " "c OrElse text([end]) = vbTab)) Then from = start
                If ranges.Count > 0 AndAlso from < ranges(ranges.Count - 1).Value Then from = ranges(ranges.Count - 1).Value
                ranges.Add(New KeyValuePair(Of Integer, Integer)(from, [end]))
            Next
            Dim first As Integer = ranges(0).Key
            Dim last As Integer = ranges(ranges.Count - 1).Value
            Dim builder As New StringBuilder()
            Dim position As Integer = first
            For Each range As KeyValuePair(Of Integer, Integer) In ranges
                builder.Append(text, position, range.Key - position)
                position = range.Value
            Next
            Return EditAttempt.Done(New TextEdit(first, text.Substring(first, last - first), builder.ToString()))
        End Function

        ''' <summary>value が、エスケープしていない <c>\</c> で終わるか（終わりの <c>\</c> の並びが奇数）。</summary>
        Private Shared Function EndsWithEscape(value As String) As Boolean
            Dim count As Integer = 0
            For i As Integer = value.Length - 1 To 0 Step -1
                If value(i) <> "\"c Then Exit For
                count += 1
            Next
            Return count Mod 2 = 1
        End Function

        ''' <summary>行のセルの数（行頭の印・前後の <c>|</c> を除き、エスケープしていない <c>|</c> で分けた数。M4-119）。</summary>
        Friend Shared Function CellCount(line As String) As Integer
            If line Is Nothing Then Throw New ArgumentNullException(NameOf(line))
            Return SplitCells(line).Count
        End Function

        ''' <summary>
        ''' 足す行（M4-119）。区切りの行（delimiterLine）の行頭の印と、先頭・末尾の <c>|</c> の有無に合わせ、セル（ソースに書く文字）を <c> | </c> で区切る
        ''' （列の幅はそろえない）。先頭の <c>|</c> がない表でも、leadingPipe なら先頭に <c>| </c> を付ける。行の終わりの空白は除く。
        ''' </summary>
        Friend Shared Function NewRow(delimiterLine As String, cells As IList(Of String), leadingPipe As Boolean) As String
            If delimiterLine Is Nothing Then Throw New ArgumentNullException(NameOf(delimiterLine))
            If cells Is Nothing Then Throw New ArgumentNullException(NameOf(cells))
            Dim prefix As String = LinePrefix.Match(delimiterLine).Value
            Dim body As String = delimiterLine.Substring(prefix.Length).TrimEnd()
            Dim leading As Boolean = leadingPipe OrElse body.StartsWith("|", StringComparison.Ordinal)
            Dim trailing As Boolean = body.Length > 1 AndAlso body.EndsWith("|", StringComparison.Ordinal)
            Dim builder As New StringBuilder(prefix)
            If leading Then builder.Append("| ")
            builder.Append(String.Join(" | ", cells))
            If trailing Then builder.Append(" |")
            Return builder.ToString().TrimEnd()
        End Function

        ''' <summary>表の本文の行（bodyIndex。0 から）を消す置き換え（その 1 行と改行。最後の行なら前の改行）。</summary>
        Public Shared Function DeleteRow(text As String, table As EditBlock, bodyIndex As Integer) As TextEdit
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            If table.Table Is Nothing OrElse bodyIndex < 0 OrElse bodyIndex >= table.Table.BodyLines.Count Then Return Nothing
            Dim lines As New LineIndex(text)
            Dim line As Integer = table.Table.BodyLines(bodyIndex)
            Dim start As Integer = lines.StartOf(line)
            Dim [end] As Integer = If(line + 1 < lines.Count, lines.StartOf(line + 1), text.Length)
            If [end] = text.Length AndAlso start > 0 AndAlso lines.ContentEndOf(line) = text.Length Then
                ' 文書の最後の行（改行がない）は、前の改行も消す
                start = lines.ContentEndOf(line - 1)
            End If
            Return New TextEdit(start, text.Substring(start, [end] - start), "")
        End Function

    End Class

End Namespace
