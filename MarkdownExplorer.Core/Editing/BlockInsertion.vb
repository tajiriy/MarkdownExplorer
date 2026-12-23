Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

Namespace Editing

    ''' <summary>
    ''' 足す・段落の行の操作・図の確定の結果（M4）。置き換え（<see cref="Edit"/>）か、できないわけ（<see cref="Refusal"/>。ステータスバーに出す）。どちらも
    ''' なければ、何もしない（足す文字がない・目印が古いなど）。
    ''' </summary>
    Public NotInheritable Class EditAttempt

        Private Sub New(edit As TextEdit, refusal As String)
            Me.Edit = edit
            Me.Refusal = refusal
        End Sub

        ''' <summary>当てる（当てた）置き換え（なければ Nothing）。</summary>
        Public ReadOnly Property Edit As TextEdit

        ''' <summary>できないわけ（できたとき・何もしないときは Nothing）。</summary>
        Public ReadOnly Property Refusal As String

        ''' <summary>何もしない。</summary>
        Public Shared ReadOnly Property None As New EditAttempt(Nothing, Nothing)

        Friend Shared Function Done(edit As TextEdit) As EditAttempt
            If edit Is Nothing Then Throw New ArgumentNullException(NameOf(edit))
            Return New EditAttempt(edit, Nothing)
        End Function

        Friend Shared Function Refuse(reason As String) As EditAttempt
            If String.IsNullOrEmpty(reason) Then Throw New ArgumentException("わけが空です。", NameOf(reason))
            Return New EditAttempt(Nothing, reason)
        End Function

    End Class

    ''' <summary>
    ''' 段落・Markdown・リストの項目・表の行を足す置き換えを作る（02 §7.7 の「段落・行・項目を足す」、04 §7.4。M4-118）。どれも、入れるだけの 1 つの
    ''' <see cref="TextEdit"/> にする（<c>EditSession.Apply</c> で当て、元に戻すの 1 組になる）。改行は文書で最初に現れる改行の形にし、打った文字は
    ''' <see cref="InlineEscaper"/> で、表示どおりの文字になるように書く（M4-119 で項目・表の行を足した）。
    ''' </summary>
    Public NotInheritable Class BlockInsertion

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 段落を足す。blockIndex は対象のブロック（外側へたどった、文書の直下のブロックの上・下に足す。-1 は文書の最後）、below は下に足すか。texts は
        ''' 入力欄ごとの文字（前後の空白を除いて空になるものは足さない。足すものがなければ <see cref="EditAttempt.None"/>）。段落の間は空行にする。
        ''' </summary>
        Public Shared Function Paragraphs(text As String, map As EditMap, blockIndex As Integer, below As Boolean, texts As IEnumerable(Of String)) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If texts Is Nothing Then Throw New ArgumentNullException(NameOf(texts))
            Dim written As List(Of String) = WrittenLines(texts)
            If written.Count = 0 Then Return EditAttempt.None
            Dim newline As String = BlockRemoval.NewlineOf(text)
            Return Place(text, map, blockIndex, below, String.Join(newline & newline, written))
        End Function

        ''' <summary>
        ''' 書いた Markdown を足す（<c>\</c> は付けない）。足す所は <see cref="Paragraphs"/> と同じ。改行は文書の改行の形にし、前後の空行（空白だけの行）は
        ''' 除く。空なら <see cref="EditAttempt.None"/>。
        ''' </summary>
        Public Shared Function Markdown(text As String, map As EditMap, blockIndex As Integer, below As Boolean, source As String) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            Dim parts As String() = source.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(ChrW(10))
            Dim first As Integer = 0
            While first < parts.Length AndAlso IsBlankText(parts(first))
                first += 1
            End While
            Dim last As Integer = parts.Length - 1
            While last >= first AndAlso IsBlankText(parts(last))
                last -= 1
            End While
            If first > last Then Return EditAttempt.None
            Return Place(text, map, blockIndex, below, String.Join(BlockRemoval.NewlineOf(text), parts, first, last - first + 1))
        End Function

        ''' <summary>項目の行頭の印（引用の <c>&gt;</c>・空白・外側の項目の印〔後ろに空白〕だけ）。</summary>
        Private Shared ReadOnly ItemPrefix As New Regex("^(?:[ \t>]|[-+*](?=[ \t])|\d{1,9}[.)](?=[ \t]))*$", RegexOptions.CultureInvariant)

        ''' <summary>行頭の印のうち、外側の項目の印（空白にする）。</summary>
        Private Shared ReadOnly OuterMarker As New Regex("[-+*](?=[ \t])|\d{1,9}[.)](?=[ \t])", RegexOptions.CultureInvariant)

        ''' <summary>項目の印と、印の後の空白。</summary>
        Private Shared ReadOnly ItemMarker As New Regex("^(?:(?<bullet>[-+*])|(?<number>\d{1,9})(?<delimiter>[.)]))(?<space>[ \t]*)", RegexOptions.CultureInvariant)

        ''' <summary>番号付きの項目の番号の最大（9 桁）。</summary>
        Private Const MaxOrder As Long = 999999999

        Private Const UnreadableItem As String = "この項目の印を読めないので、項目を足せません（リストの「ソースを編集」で足せます）。"

        ''' <summary>
        ''' リストの項目を足す（M4-119）。blockIndex は対象のブロック（外側へたどった、いちばん内側のリストの項目の上・下に足す）、below は下に足すか、
        ''' texts は入力欄ごとの文字（前後の空白を除いて空になるものは足さない。足すものがなければ <see cref="EditAttempt.None"/>）。項目は、対象の項目と
        ''' 同じ行頭の印（外側の項目の印は空白にする）・印・印の後の空白で書き、チェックボックスの項目なら <c>[ ] </c> を付ける。空けたリストでは項目の間を
        ''' 空ける。番号付きのリストの番号が 1 ずつ増えていれば、足した項目に続きの番号を付けて、後ろの項目の番号を足した数だけ増やす（桁が変わる項目が
        ''' あれば、後ろは変えない）。そうでなければ、対象の項目と同じ番号にする。
        ''' </summary>
        Public Shared Function ListItems(text As String, map As EditMap, blockIndex As Integer, below As Boolean, texts As IEnumerable(Of String)) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If texts Is Nothing Then Throw New ArgumentNullException(NameOf(texts))
            If blockIndex < 0 OrElse blockIndex >= map.Blocks.Count Then Throw New ArgumentOutOfRangeException(NameOf(blockIndex))
            Dim written As List(Of String) = WrittenLines(texts)
            If written.Count = 0 Then Return EditAttempt.None
            Dim index As Integer = blockIndex
            While index >= 0 AndAlso map.Blocks(index).Kind <> EditBlockKind.ListItem
                index = map.Blocks(index).Parent
            End While
            If index < 0 Then Return EditAttempt.Refuse("リストの項目の中ではないので、項目を足せません。")
            Dim item As EditBlock = map.Blocks(index)
            Dim info As EditListItem = item.ListItem
            If info Is Nothing OrElse info.MarkerStart >= text.Length Then Return EditAttempt.Refuse(UnreadableItem)
            Dim lines As New LineIndex(text)
            Dim markerLine As Integer = lines.LineOf(info.MarkerStart)
            Dim lineStart As Integer = lines.StartOf(markerLine)
            Dim prefix As String = text.Substring(lineStart, info.MarkerStart - lineStart)
            ' 脚注の名札など、引用の印・空白・外側の項目の印のほかの文字が前にある項目は、同じ形で書けない
            If Not ItemPrefix.IsMatch(prefix) Then Return EditAttempt.Refuse(UnreadableItem)
            Dim blank As String = OuterMarker.Replace(prefix, Function(m As Match) New String(" "c, m.Length))
            Dim marker As Match = ItemMarker.Match(text.Substring(info.MarkerStart, lines.ContentEndOf(markerLine) - info.MarkerStart))
            If Not marker.Success Then Return EditAttempt.Refuse(UnreadableItem)
            If info.Ordered Then
                If Not marker.Groups("number").Success OrElse marker.Groups("delimiter").Value(0) <> info.Delimiter Then Return EditAttempt.Refuse(UnreadableItem)
            ElseIf Not marker.Groups("bullet").Success OrElse marker.Groups("bullet").Value(0) <> info.Bullet Then
                Return EditAttempt.Refuse(UnreadableItem)
            End If
            ' 印の後の空白がない（空の項目）・5 つ以上（字下げのコードで始まる項目）なら 1 つ
            Dim spacing As String = marker.Groups("space").Value
            If spacing.Length = 0 OrElse spacing.Length >= 5 Then spacing = " "
            Dim checkbox As String = If(info.Task, "[ ] ", "")
            Dim markers As New List(Of String)()
            Dim renumbered As New List(Of KeyValuePair(Of Integer, String))()
            If info.Ordered Then
                OrderedMarkers(text, map, item, below, written.Count, marker.Groups("number").Value, markers, renumbered)
                For i As Integer = 0 To markers.Count - 1
                    markers(i) &= info.Delimiter
                Next
            Else
                For i As Integer = 0 To written.Count - 1
                    markers.Add(info.Bullet.ToString())
                Next
            End If
            Dim newline As String = BlockRemoval.NewlineOf(text)
            ' 空けたリストの項目の間の行（引用の中なら >）
            Dim gap As String = If(info.Loose, blank.TrimEnd() & newline, "")
            Dim inserted As New StringBuilder()
            Dim position As Integer
            If below Then
                ' 項目の終わりの行（入れ子の中身を含む）の行末
                position = lines.ContentEndOf(item.EndLine)
                For i As Integer = 0 To written.Count - 1
                    inserted.Append(newline).Append(gap).Append(blank).Append(markers(i)).Append(spacing).Append(checkbox).Append(written(i))
                Next
            Else
                ' 項目の印の前（行頭の印は元の行に残し、足した項目の後ろに、外側の印を空白にした行頭の印を置く）
                position = info.MarkerStart
                For i As Integer = 0 To written.Count - 1
                    inserted.Append(markers(i)).Append(spacing).Append(checkbox).Append(written(i)).Append(newline).Append(gap).Append(blank)
                Next
            End If
            If renumbered.Count = 0 Then Return EditAttempt.Done(New TextEdit(position, "", inserted.ToString()))
            ' 後ろの項目の番号を振り直す（足す所から、最後に振り直す番号までを 1 つの置き換えにする）
            Dim last As KeyValuePair(Of Integer, String) = renumbered(renumbered.Count - 1)
            Dim [end] As Integer = last.Key + last.Value.Length
            Dim removed As String = text.Substring(position, [end] - position)
            Dim rest As New StringBuilder(removed)
            For i As Integer = renumbered.Count - 1 To 0 Step -1
                rest.Remove(renumbered(i).Key - position, renumbered(i).Value.Length).Insert(renumbered(i).Key - position, renumbered(i).Value)
            Next
            Return EditAttempt.Done(New TextEdit(position, removed, inserted.ToString() & rest.ToString()))
        End Function

        ''' <summary>
        ''' 足す項目の番号（markers）と、振り直す後ろの項目の番号（renumbered。番号の位置と新しい番号。桁は元と同じ）。番号が 1 ずつ増えていなければ、
        ''' すべて対象の項目の番号（number。書いてあるとおり）にする。
        ''' </summary>
        Private Shared Sub OrderedMarkers(text As String, map As EditMap, item As EditBlock, below As Boolean, count As Integer, number As String,
                                          markers As List(Of String), renumbered As List(Of KeyValuePair(Of Integer, String)))
            Dim siblings As New List(Of EditBlock)()
            For Each block As EditBlock In map.Blocks
                If block.Kind = EditBlockKind.ListItem AndAlso block.Parent = item.Parent AndAlso block.ListItem IsNot Nothing Then siblings.Add(block)
            Next
            Dim position As Integer = siblings.IndexOf(item)
            Dim digits As New List(Of String)()
            For Each sibling As EditBlock In siblings
                Dim match As Match = ItemMarker.Match(text.Substring(sibling.ListItem.MarkerStart, Math.Min(text.Length - sibling.ListItem.MarkerStart, 12)))
                digits.Add(If(match.Success AndAlso match.Groups("number").Success, match.Groups("number").Value, Nothing))
            Next
            Dim consecutive As Boolean = position >= 0 AndAlso digits.All(Function(d) d IsNot Nothing)
            Dim values As New List(Of Long)()
            If consecutive Then
                For Each value As String In digits
                    values.Add(Long.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture))
                Next
                For i As Integer = 1 To values.Count - 1
                    If values(i) <> values(0) + i Then consecutive = False
                Next
            End If
            Dim first As Long = If(consecutive, values(position) + If(below, 1, 0), 0)
            If Not consecutive OrElse first + count - 1 > MaxOrder Then
                For i As Integer = 0 To count - 1
                    markers.Add(number)
                Next
                Return
            End If
            For i As Integer = 0 To count - 1
                markers.Add(NumberLike(first + i, digits(position)))
            Next
            ' 桁が変わる項目があれば、後ろは振り直さない（後ろの行の字下げの決まりが崩れるため）
            Dim changes As New List(Of KeyValuePair(Of Integer, String))()
            For i As Integer = If(below, position + 1, position) To siblings.Count - 1
                Dim value As String = NumberLike(values(i) + count, digits(i))
                If value.Length <> digits(i).Length Then Return
                changes.Add(New KeyValuePair(Of Integer, String)(siblings(i).ListItem.MarkerStart, value))
            Next
            renumbered.AddRange(changes)
        End Sub

        ''' <summary>番号の文字（like が 0 で始まる〔<c>01</c> など〕なら、like の桁まで前に 0 を付ける）。</summary>
        Private Shared Function NumberLike(value As Long, [like] As String) As String
            Dim text As String = value.ToString(CultureInfo.InvariantCulture)
            If [like].Length > 1 AndAlso [like](0) = "0"c AndAlso text.Length < [like].Length Then text = text.PadLeft([like].Length, "0"c)
            Return text
        End Function

        ''' <summary>
        ''' 表の行を足す（M4-119）。tableIndex は表のブロック、row は対象の行（見出しが 0、本文の行が 1 から。見出しの下は区切りの行の下）、below は下に
        ''' 足すか、rows は足す行ごとのセルの文字（セルの数は表の列の数。すべて空の行は足さない。足すものがなければ <see cref="EditAttempt.None"/>）。行は、
        ''' 区切りの行の形（行頭の印、先頭・末尾の <c>|</c> の有無）に合わせて書く。見出しの行の上には足さない。
        ''' </summary>
        Public Shared Function TableRows(text As String, map As EditMap, tableIndex As Integer, row As Integer, below As Boolean, rows As IEnumerable(Of String())) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If rows Is Nothing Then Throw New ArgumentNullException(NameOf(rows))
            If tableIndex < 0 OrElse tableIndex >= map.Blocks.Count Then Throw New ArgumentOutOfRangeException(NameOf(tableIndex))
            Dim table As EditBlock = map.Blocks(tableIndex)
            If table.Kind <> EditBlockKind.Table OrElse table.Table Is Nothing OrElse row < 0 OrElse row > table.Table.BodyLines.Count Then
                Return EditAttempt.Refuse("行を足す表の行が見つかりませんでした。")
            End If
            If row = 0 AndAlso Not below Then Return EditAttempt.Refuse("表の見出しの行の上には、行を足せません。")
            Dim lines As New LineIndex(text)
            Dim delimiter As String = lines.LineText(table.Table.DelimiterLine)
            Dim count As Integer = TableAlignment.CellCount(delimiter)
            Dim written As New List(Of String)()
            For Each cells As String() In rows
                If cells Is Nothing Then Continue For
                If cells.Length <> count Then Return EditAttempt.Refuse("足す行のセルの数が、表の列の数と合いません。")
                Dim values(count - 1) As String
                Dim filled As Boolean = False
                For c As Integer = 0 To count - 1
                    values(c) = WriteCell(If(cells(c), ""))
                    If values(c).Length > 0 Then filled = True
                Next
                If Not filled Then Continue For
                ' 先頭の | がない表で、最初のセルが空（| が先頭の | として読まれ、列がずれる）・行の始めの記号で始まる（表が切れる）・改行（<br>。行の
                ' 始めの生の HTML）で始まるときは、| を付ける
                written.Add(TableAlignment.NewRow(delimiter, values, values(0).Length = 0 OrElse NeedsLineStart(If(cells(0), "")) OrElse
                                                  values(0).StartsWith("<", StringComparison.Ordinal)))
            Next
            If written.Count = 0 Then Return EditAttempt.None
            Dim newline As String = BlockRemoval.NewlineOf(text)
            Dim body As String = String.Join(newline, written)
            If below Then
                Dim line As Integer = If(row = 0, table.Table.DelimiterLine, table.Table.BodyLines(row - 1))
                Return EditAttempt.Done(New TextEdit(lines.ContentEndOf(line), "", newline & body))
            End If
            Return EditAttempt.Done(New TextEdit(lines.StartOf(table.Table.BodyLines(row - 1)), "", body & newline))
        End Function

        ''' <summary>
        ''' 表のセルに打った文字を、ソースに書く文字にする（表のセルのランと同じ扱い。前後の空白と後ろの改行は除き、改行は <c>&lt;br&gt;</c> にする。M4-228）。
        ''' </summary>
        Private Shared Function WriteCell(value As String) As String
            Dim needs As EscapeNeed() = InlineEscaper.Needs(value, inTable:=True, inHeading:=False, atLineStart:=False, atLineEnd:=False, nextSource:=Nothing)
            Return InlineEscaper.Write(value, 0, value.Length, needs, trimStart:=True, trimEnd:=True, inTableCell:=True).Source
        End Function

        ''' <summary>文字が行の始めにあると、Markdown の記号として働くか（行の始めの規則で <c>\</c> が要るか）。</summary>
        Private Shared Function NeedsLineStart(value As String) As Boolean
            Dim atStart As EscapeNeed() = InlineEscaper.Needs(value, inTable:=True, inHeading:=False, atLineStart:=True, atLineEnd:=False, nextSource:=Nothing)
            Dim inside As EscapeNeed() = InlineEscaper.Needs(value, inTable:=True, inHeading:=False, atLineStart:=False, atLineEnd:=False, nextSource:=Nothing)
            For i As Integer = 0 To atStart.Length - 1
                If atStart(i) <> inside(i) Then Return True
            Next
            Return False
        End Function

        ''' <summary>入力欄ごとの文字を、ソースに書く文字にする（空になるもの・Nothing は除く）。</summary>
        Friend Shared Function WrittenLines(texts As IEnumerable(Of String)) As List(Of String)
            Dim written As New List(Of String)()
            For Each value As String In texts
                If value Is Nothing Then Continue For
                Dim line As String = WriteLine(value)
                If line.Length > 0 Then written.Add(line)
            Next
            Return written
        End Function

        ''' <summary>
        ''' 打った 1 行の文字を、ソースに書く文字にする（行の始めと終わりにあるランと同じ扱い。前後の空白は除き、改行は空白にする）。段落・リストの項目・
        ''' 段落の中の行に使う。
        ''' </summary>
        Friend Shared Function WriteLine(value As String) As String
            Dim needs As EscapeNeed() = InlineEscaper.Needs(value, inTable:=False, inHeading:=False, atLineStart:=True, atLineEnd:=True, nextSource:=Nothing)
            Return InlineEscaper.Write(value, 0, value.Length, needs, trimStart:=True, trimEnd:=True).Source
        End Function

        ''' <summary>
        ''' 中身（content。改行は文書の形）を、文書の直下のブロックの上・下（blockIndex が -1 なら文書の最後）に、前後を空行にして入れる。フロントマターの
        ''' 上と、閉じていないフェンスの下（足すと、その中身になる）と、脚注には入れない。
        ''' </summary>
        Private Shared Function Place(text As String, map As EditMap, blockIndex As Integer, below As Boolean, content As String) As EditAttempt
            If blockIndex < -1 OrElse blockIndex >= map.Blocks.Count Then Throw New ArgumentOutOfRangeException(NameOf(blockIndex))
            Dim newline As String = BlockRemoval.NewlineOf(text)
            Dim lines As New LineIndex(text)
            If blockIndex < 0 Then Return AtEnd(text, map, lines, newline, content)
            Dim top As EditBlock = map.Blocks(map.Blocks(blockIndex).Top)
            ' 脚注は文書の最後にまとめて表示されるので、足す所が表示とソースで離れる
            If top.Kind = EditBlockKind.Footnote Then Return EditAttempt.Refuse("脚注には段落を足せません（脚注の「ソースを編集」で足せます）。")
            If below Then
                If top.OpenEnded Then Return EditAttempt.Refuse(OpenEndedRefusal(top))
                ' 後ろの引用の > だけの行は、ブロックのもの（足した段落の後ろに残すと、空の引用になる）
                Dim inserted As String = newline & newline & content
                If top.OuterEndLine + 1 < lines.Count AndAlso Not lines.IsBlank(top.OuterEndLine + 1, quoteMarksAreBlank:=False) Then inserted &= newline
                Return EditAttempt.Done(New TextEdit(lines.ContentEndOf(top.OuterEndLine), "", inserted))
            End If
            If top.Kind = EditBlockKind.FrontMatter Then Return EditAttempt.Refuse("メタ情報の上には足せません。")
            Dim before As String = content & newline & newline
            If top.StartLine > 0 AndAlso Not lines.IsBlank(top.StartLine - 1, quoteMarksAreBlank:=False) Then before = newline & before
            Return EditAttempt.Done(New TextEdit(lines.StartOf(top.StartLine), "", before))
        End Function

        ''' <summary>
        ''' 文書の最後（最後の空白だけでない行の後ろ）に入れる。空白だけの文書は、先頭に入れる。文書が閉じずに終わる（<see cref="EditMap.EndsOpen"/>）ときは
        ''' 入れない。
        ''' </summary>
        Private Shared Function AtEnd(text As String, map As EditMap, lines As LineIndex, newline As String, content As String) As EditAttempt
            If map.EndsOpen Then Return EditAttempt.Refuse("文書の最後が閉じていない（コードブロック・図・数式・生の HTML）ので、最後には足せません（足すと、その中身になります）。")
            Dim last As Integer = lines.Count - 1
            While last >= 0 AndAlso lines.IsBlank(last, quoteMarksAreBlank:=False)
                last -= 1
            End While
            If last < 0 Then Return EditAttempt.Done(New TextEdit(0, "", If(text.Length = 0, content, content & newline)))
            Return EditAttempt.Done(New TextEdit(lines.ContentEndOf(last), "", newline & newline & content))
        End Function

        Private Shared Function OpenEndedRefusal(block As EditBlock) As String
            Return "閉じていない" & block.Name & "の下には足せません（足すと、" & block.Name & "の中身になります）。"
        End Function

        ''' <summary>空白だけ（空を含む）の行か。</summary>
        Private Shared Function IsBlankText(line As String) As Boolean
            Return line.Trim().Length = 0
        End Function

    End Class

End Namespace
