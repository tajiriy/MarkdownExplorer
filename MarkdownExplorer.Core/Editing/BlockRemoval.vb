Namespace Editing

    ''' <summary>
    ''' ブロックの削除とソースの編集の置き換えを作る（02 §7.7 の「&lt;種類&gt;を削除」「ソースを編集」、04 §7.4。M4-51）。ブロックの行をまるごと扱う
    ''' （行頭の <c>&gt;</c>・字下げ・リストの印も含む。同じ行の中に、ほかのブロックの中身はないため）。
    ''' </summary>
    Public NotInheritable Class BlockRemoval

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ブロックを削除する置き換え（削除の対象〔<see cref="EditBlock.DeleteTarget"/>〕の行を消す）。消した後、前後の行がどちらも空行（空白と、引用の中では
        ''' <c>&gt;</c> だけの行）なら 1 行にそろえ（前が引用の空行で後ろがふつうの空行なら前を、ほかは後ろを消す）、文書の最初のブロックなら後ろの空行を、
        ''' 最後のブロックなら前の空行を消す。
        ''' </summary>
        Public Shared Function Delete(text As String, map As EditMap, blockIndex As Integer) As TextEdit
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            Dim target As EditBlock = map.Blocks(map.Blocks(blockIndex).DeleteTarget)
            Dim sharing As TextEdit = DeleteItemSharingOuterLine(text, map, target)
            If sharing IsNot Nothing Then Return sharing
            Dim firstLine As Integer = target.StartLine
            ' 段落の始めのリンクの参照の定義は、段落に含まれても消さない（最初の行内の要素の行から消す。B-ED-06）
            If target.Kind = EditBlockKind.Paragraph AndAlso target.Paragraph IsNot Nothing Then firstLine = Math.Max(firstLine, Math.Min(target.Paragraph.FirstLine, target.EndLine))
            Return DeleteLines(text, firstLine, target.EndLine)
        End Function

        ''' <summary>
        ''' 外側のリストの項目の印と同じ行で始まる項目（<c>- - a</c> の 2 つ目の <c>-</c>。同じ行に外側の印がある）を削除する置き換え。行ごと消すと外側の印も
        ''' 消えるので、項目の印の位置から次の項目の印の前までを、文字の範囲で消す。そうでなければ Nothing（B-ED-05）。
        ''' </summary>
        Private Shared Function DeleteItemSharingOuterLine(text As String, map As EditMap, target As EditBlock) As TextEdit
            If target.Kind <> EditBlockKind.ListItem OrElse target.ListItem Is Nothing Then Return Nothing
            Dim markerStart As Integer = target.ListItem.MarkerStart
            Dim lines As New LineIndex(text)
            If markerStart < 0 OrElse markerStart > text.Length OrElse target.StartLine >= lines.Count Then Return Nothing
            Dim lineStart As Integer = lines.StartOf(target.StartLine)
            If markerStart < lineStart Then Return Nothing
            Dim sharesLine As Boolean = False
            For i As Integer = lineStart To markerStart - 1
                If text(i) <> " "c AndAlso text(i) <> vbTab AndAlso text(i) <> ">"c Then sharesLine = True
            Next
            If Not sharesLine Then Return Nothing
            Dim nextStart As Integer = Integer.MaxValue
            For Each block As EditBlock In map.Blocks
                If block.Kind = EditBlockKind.ListItem AndAlso block.Parent = target.Parent AndAlso block.ListItem IsNot Nothing AndAlso
                    block.ListItem.MarkerStart > markerStart AndAlso block.ListItem.MarkerStart < nextStart Then nextStart = block.ListItem.MarkerStart
            Next
            If nextStart = Integer.MaxValue OrElse nextStart > text.Length Then Return Nothing
            Return New TextEdit(markerStart, text.Substring(markerStart, nextStart - markerStart), "")
        End Function

        ''' <summary>行 startLine〜endLine（0 から）を消す置き換え（空行のそろえ方は <see cref="Delete"/> と同じ）。</summary>
        Friend Shared Function DeleteLines(text As String, startLine As Integer, endLine As Integer) As TextEdit
            Dim lines As New LineIndex(text)
            Dim first As Integer = startLine
            Dim last As Integer = endLine
            Dim prevBlank As Boolean = first > 0 AndAlso lines.IsBlank(first - 1)
            Dim nextBlank As Boolean = last + 1 < lines.Count AndAlso lines.IsBlank(last + 1)
            Dim isLast As Boolean = True
            For line As Integer = last + 1 To lines.Count - 1
                If Not lines.IsBlank(line) Then
                    isLast = False
                    Exit For
                End If
            Next
            If isLast Then
                ' 最後のブロック: 前の空行も消し、文書の終わりまで消す（前の行の改行は残す）
                While first > 0 AndAlso lines.IsBlank(first - 1)
                    first -= 1
                End While
                last = lines.Count - 1
            ElseIf first = 0 Then
                ' 最初のブロック: 後ろの空行も消す
                While last + 1 < lines.Count AndAlso lines.IsBlank(last + 1)
                    last += 1
                End While
            ElseIf prevBlank AndAlso nextBlank Then
                If IsQuoteBlank(lines.LineText(first - 1)) AndAlso Not IsQuoteBlank(lines.LineText(last + 1)) Then
                    first -= 1
                Else
                    last += 1
                End If
            End If
            Dim start As Integer = lines.StartOf(first)
            Dim [end] As Integer = If(last + 1 < lines.Count, lines.StartOf(last + 1), text.Length)
            ' 最後のブロックを消すとき、文書が改行で終わっていなければ、前の行の改行も消す（文書の終わり方を変えない）
            If isLast AndAlso first > 0 AndAlso text.Length > 0 AndAlso text(text.Length - 1) <> vbLf AndAlso text(text.Length - 1) <> vbCr Then
                start = lines.ContentEndOf(first - 1)
            End If
            Return New TextEdit(start, text.Substring(start, [end] - start), "")
        End Function

        ''' <summary>引用の中の空行（&gt; を含み、ほかは空白だけ）か。</summary>
        Private Shared Function IsQuoteBlank(line As String) As Boolean
            Return line.IndexOf(">"c) >= 0 AndAlso line.Replace(">", "").Trim().Length = 0
        End Function

        ''' <summary>ブロックのソースの行（改行を除く。行の間の改行は文書のまま）。ソースの編集の入力欄に出す。</summary>
        Public Shared Function SourceOf(text As String, block As EditBlock) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If block Is Nothing Then Throw New ArgumentNullException(NameOf(block))
            Dim lines As New LineIndex(text)
            Dim start As Integer = lines.StartOf(block.StartLine)
            Return text.Substring(start, lines.ContentEndOf(block.EndLine) - start)
        End Function

        ''' <summary>
        ''' ソースの編集を確定する置き換え。edited の改行は、文書で最初に現れる改行の形（<see cref="NewlineOf"/>）にし、前後の改行は除く。空（空白だけ）なら、
        ''' そのブロックを削除する（<see cref="Delete"/>）。変わらなければ Nothing。
        ''' </summary>
        Public Shared Function ReplaceSource(text As String, map As EditMap, blockIndex As Integer, edited As String) As TextEdit
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If edited Is Nothing Then Throw New ArgumentNullException(NameOf(edited))
            Dim block As EditBlock = map.Blocks(blockIndex)
            If edited.Trim().Length = 0 Then Return Delete(text, map, blockIndex)
            ' 前後の改行は除く（入力欄の最後の Enter で、ブロックの後に空行ができないように。字下げ・行頭の空白は残す）
            Dim lf As String = edited.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Trim(ChrW(10))
            Dim newline As String = NewlineOf(text)
            Dim normalized As String = lf.Replace(vbLf, newline)
            Dim lines As New LineIndex(text)
            Dim start As Integer = lines.StartOf(block.StartLine)
            Dim old As String = text.Substring(start, lines.ContentEndOf(block.EndLine) - start)
            ' 変わらなければ何もしない（改行の形だけの違いも、変わらないとみなす）
            If String.Equals(old.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf), lf, StringComparison.Ordinal) Then Return Nothing
            Return New TextEdit(start, old, normalized)
        End Function

        ''' <summary>文書で最初に現れる改行の形（CRLF・LF・CR。改行がなければ CRLF）。</summary>
        Public Shared Function NewlineOf(text As String) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            For i As Integer = 0 To text.Length - 1
                If text(i) = vbLf Then Return vbLf
                If text(i) = vbCr Then Return If(i + 1 < text.Length AndAlso text(i + 1) = vbLf, vbCrLf, vbCr)
            Next
            Return vbCrLf
        End Function

    End Class

End Namespace
