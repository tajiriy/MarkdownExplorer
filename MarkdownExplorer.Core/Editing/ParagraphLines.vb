Imports System.Text
Imports Markdig.Extensions.Footnotes
Imports Markdig.Syntax
Imports MarkdownExplorer.Core.Documents

Namespace Editing

    ''' <summary>
    ''' 段落の中の行（ソースの 1 行）を消す・足す置き換えを作る（02 §7.7 の「行を削除する（段落の中）」「段落・行・項目を足す」の段落の中の行、04 §7.4。
    ''' M4-121）。行の番号と中身の始めの列は <see cref="EditBlock.Paragraph"/> から取り、中身の終わりと終わりの改行の印（行末の 2 つ以上の空白か、行末の
    ''' <c>\</c> の並びが奇数のときの最後の <c>\</c>）は、今のソースの行の文字から求める（ランに打った後〔確かめの前〕でも、今のソースの位置になる）。
    ''' 当てる前に、当てた後の段落の中身の行だけを変換し、1 つの段落のままかを確かめる。
    ''' </summary>
    Public NotInheritable Class ParagraphLines

        Private Sub New()
        End Sub

        Private Const NotFound As String = "行が見つかりませんでした。"
        Private Const JoinedDelete As String = "この行は、前後の行と書式（強調・リンク・行の中のコードなど）でつながっているので、消せません（「ソースを編集」で直せます）。"
        Private Const JoinedInsert As String = "ここは、前後の行と書式（強調・リンク・行の中のコードなど）でつながっているので、行を足せません（「ソースを編集」で足せます）。"
        Private Const ShapeDelete As String = "行を消すと段落の形が変わるので、消せません（「ソースを編集」で直せます）。"
        Private Const ShapeInsert As String = "足すと段落の形が変わるので、行を足せません（「Markdown を追加」か「ソースを編集」で足せます）。"

        ''' <summary>行の終わりの改行の印。</summary>
        Private Enum BreakMark
            ''' <summary>印なし。</summary>
            None
            ''' <summary>行末の 2 つ以上の空白。</summary>
            Spaces
            ''' <summary>行末の <c>\</c>（並びが奇数）。</summary>
            Backslash
        End Enum

        ''' <summary>段落の行の、今のソースでの位置。</summary>
        Private NotInheritable Class LineSpan
            ''' <summary>行の始め。</summary>
            Public Start As Integer
            ''' <summary>中身の始め。</summary>
            Public ContentStart As Integer
            ''' <summary>中身の終わり（行末の空白の前）。</summary>
            Public ContentEnd As Integer
            ''' <summary>行の終わり（改行の前）。</summary>
            Public [End] As Integer
            ''' <summary>終わりの改行の印。</summary>
            Public Mark As BreakMark
            ''' <summary>終わりの改行の印の始め（印がなければ中身の終わり）。</summary>
            Public MarkStart As Integer
        End Class

        ''' <summary>
        ''' 段落（blockIndex）の行（line。0 から）を消す。1 行目なら 2 行目の文字を 1 行目に上げ（行頭の印〔リストの印・チェックボックスなど〕は残る）、
        ''' 最後の行なら前の行の終わりの改行の印も消す。1 行の段落・つながった境目に接する行・消すと段落の形が変わる（<c>\</c> を付けても）ときは断る。
        ''' </summary>
        Public Shared Function Delete(text As String, map As EditMap, blockIndex As Integer, line As Integer) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            Dim info As EditParagraph = ParagraphOf(map, blockIndex)
            If info Is Nothing OrElse line < 0 OrElse line >= info.LineCount Then Return EditAttempt.Refuse(NotFound)
            Dim lines As New LineIndex(text)
            Dim spans As List(Of LineSpan) = SpansOf(text, lines, info)
            If spans Is Nothing Then Return EditAttempt.Refuse(NotFound)
            Dim count As Integer = info.LineCount
            If count < 2 Then Return EditAttempt.Refuse("1 行の段落の行は消せません（「段落を削除」で消せます）。")
            If (line > 0 AndAlso info.Joints(line - 1) <> LineJoint.Break) OrElse (line < count - 1 AndAlso info.Joints(line) <> LineJoint.Break) Then
                Return EditAttempt.Refuse(JoinedDelete)
            End If
            Dim edit As TextEdit
            If line < count - 1 Then
                ' 行の中身の始めから、次の行の中身の始めまで（次の行の行頭の印も消え、この行の行頭の印が残る）
                Dim start As Integer = spans(line).ContentStart
                If line = 0 Then
                    ' 2 行目の文字が 1 行目になる: 行の始めの規則で記号になる文字に \ を付ける
                    Dim moved As String = text.Substring(spans(1).ContentStart, spans(1).End - spans(1).ContentStart)
                    edit = New TextEdit(start, text.Substring(start, spans(1).End - start), EscapeLineStart(moved))
                Else
                    Dim [end] As Integer = spans(line + 1).ContentStart
                    edit = New TextEdit(start, text.Substring(start, [end] - start), "")
                End If
            Else
                ' 最後の行: 前の行の終わりの改行の印の始めから、この行の中身の終わりまで
                Dim start As Integer = spans(line - 1).MarkStart
                Dim [end] As Integer = spans(line).ContentEnd
                edit = New TextEdit(start, text.Substring(start, [end] - start), "")
            End If
            If Not KeepsParagraph(Applied(text, edit), info.FirstLine, spans(0).ContentStart, count - 1) Then Return EditAttempt.Refuse(ShapeDelete)
            Return EditAttempt.Done(edit)
        End Function

        ''' <summary>
        ''' 段落（blockIndex）の行（line）の上・下に、打った行（texts。入力欄ごと。前後の空白を除いて空になるものは足さない。足すものがなければ
        ''' <see cref="EditAttempt.None"/>）を足す。続きの行の行頭の印は 2 行目に合わせ（1 行の段落では、1 行目の行頭の印の <c>&gt;</c> と空白のほかを
        ''' 空白にしたもの）、足した行と隣の行の間の改行の印は、隣の改行の印にそろえる。1 行目の上に足すと、元の 1 行目は 2 行目に送られる。足す所が
        ''' つながった境目・足すと段落の形が変わる（<c>\</c> を付けても）ときは断る。
        ''' </summary>
        Public Shared Function Insert(text As String, map As EditMap, blockIndex As Integer, line As Integer, below As Boolean, texts As IEnumerable(Of String)) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If texts Is Nothing Then Throw New ArgumentNullException(NameOf(texts))
            Dim written As List(Of String) = BlockInsertion.WrittenLines(texts)
            If written.Count = 0 Then Return EditAttempt.None
            Dim info As EditParagraph = ParagraphOf(map, blockIndex)
            If info Is Nothing OrElse line < 0 OrElse line >= info.LineCount Then Return EditAttempt.Refuse(NotFound)
            Dim lines As New LineIndex(text)
            Dim spans As List(Of LineSpan) = SpansOf(text, lines, info)
            If spans Is Nothing Then Return EditAttempt.Refuse(NotFound)
            Dim count As Integer = info.LineCount
            If below AndAlso line < count - 1 AndAlso info.Joints(line) <> LineJoint.Break Then Return EditAttempt.Refuse(JoinedInsert)
            If Not below AndAlso line > 0 AndAlso info.Joints(line - 1) <> LineJoint.Break Then Return EditAttempt.Refuse(JoinedInsert)
            ' 足した行と隣の行の間の改行の印: 下は行 k の印、上は行 k-1 の印、段落の最初・最後は、ほかの境目の印がすべて同じならその印
            Dim mark As BreakMark
            If below AndAlso line < count - 1 Then
                mark = spans(line).Mark
            ElseIf Not below AndAlso line > 0 Then
                mark = spans(line - 1).Mark
            Else
                mark = CommonMark(spans)
            End If
            Dim markText As String = MarkString(mark)
            Dim newline As String = BlockRemoval.NewlineOf(text)
            Dim continuation As String = ContinuationPrefix(text, spans)
            Dim builder As New StringBuilder()
            Dim edit As TextEdit
            If below AndAlso line < count - 1 Then
                ' 行 k の終わり（終わりの改行の印の後ろ）に「改行 + 続きの行の印 + 中身 + 印」
                For Each value As String In written
                    builder.Append(newline).Append(continuation).Append(value).Append(markText)
                Next
                edit = New TextEdit(spans(line).End, "", builder.ToString())
            ElseIf below Then
                ' 最後の行の下: 終わりの空白を「（\ の並びが奇数なら \）+ 印 + 改行 + 続きの行の印 + 中身」に置き換える（段落の終わりで文字として出ていた \ を残す）
                Dim last As LineSpan = spans(line)
                If OddBackslashes(text, last.ContentStart, last.ContentEnd) Then builder.Append("\"c)
                For i As Integer = 0 To written.Count - 1
                    builder.Append(markText).Append(newline).Append(continuation).Append(written(i))
                Next
                edit = New TextEdit(last.ContentEnd, text.Substring(last.ContentEnd, last.End - last.ContentEnd), builder.ToString())
            Else
                ' 上: 行 k の中身の始めに「中身 + 印 + 改行 + 行 k の行頭の印（行 0 なら続きの行の印）」
                Dim target As LineSpan = spans(line)
                Dim prefix As String = If(line = 0, continuation, text.Substring(target.Start, target.ContentStart - target.Start))
                For Each value As String In written
                    builder.Append(value).Append(markText).Append(newline).Append(prefix)
                Next
                If line = 0 Then
                    ' 元の 1 行目が 2 行目に送られる: 行の始めの規則で記号になる文字（=== など）に \ を付ける
                    Dim moved As String = text.Substring(target.ContentStart, target.End - target.ContentStart)
                    builder.Append(EscapeLineStart(moved))
                    edit = New TextEdit(target.ContentStart, moved, builder.ToString())
                Else
                    edit = New TextEdit(target.ContentStart, "", builder.ToString())
                End If
            End If
            If Not KeepsParagraph(Applied(text, edit), info.FirstLine, spans(0).ContentStart, count + written.Count) Then Return EditAttempt.Refuse(ShapeInsert)
            Return EditAttempt.Done(edit)
        End Function

        ''' <summary>段落の行の情報（段落でない・範囲の外は Nothing）。</summary>
        Private Shared Function ParagraphOf(map As EditMap, blockIndex As Integer) As EditParagraph
            If blockIndex < 0 OrElse blockIndex >= map.Blocks.Count Then Return Nothing
            Return map.Blocks(blockIndex).Paragraph
        End Function

        ''' <summary>段落の行の、今のソースでの位置（行がソースにない・中身の始めが行の外なら Nothing）。</summary>
        Private Shared Function SpansOf(text As String, lines As LineIndex, info As EditParagraph) As List(Of LineSpan)
            If info.FirstLine + info.LineCount > lines.Count Then Return Nothing
            Dim result As New List(Of LineSpan)()
            For k As Integer = 0 To info.LineCount - 1
                Dim number As Integer = info.FirstLine + k
                Dim span As New LineSpan With {.Start = lines.StartOf(number), .End = lines.ContentEndOf(number)}
                span.ContentStart = span.Start + info.ContentStarts(k)
                If span.ContentStart > span.End Then Return Nothing
                Dim trailing As Integer = span.End
                While trailing > span.ContentStart AndAlso (text(trailing - 1) = " "c OrElse text(trailing - 1) = vbTab)
                    trailing -= 1
                End While
                span.ContentEnd = trailing
                Dim spaces As Integer = 0
                While span.End - spaces > span.ContentStart AndAlso text(span.End - spaces - 1) = " "c
                    spaces += 1
                End While
                If spaces >= 2 Then
                    span.Mark = BreakMark.Spaces
                    span.MarkStart = trailing
                ElseIf trailing = span.End AndAlso OddBackslashes(text, span.ContentStart, span.End) Then
                    span.Mark = BreakMark.Backslash
                    span.MarkStart = span.End - 1
                Else
                    span.Mark = BreakMark.None
                    span.MarkStart = trailing
                End If
                result.Add(span)
            Next
            Return result
        End Function

        ''' <summary>start から end の前までの文字が、奇数個の <c>\</c> で終わるか。</summary>
        Private Shared Function OddBackslashes(text As String, start As Integer, [end] As Integer) As Boolean
            Dim count As Integer = 0
            While [end] - count > start AndAlso text([end] - count - 1) = "\"c
                count += 1
            End While
            Return count Mod 2 = 1
        End Function

        ''' <summary>段落の境目（最後の行を除く行の終わり）の印がすべて同じならその印（境目がない・そろわないなら印なし）。</summary>
        Private Shared Function CommonMark(spans As List(Of LineSpan)) As BreakMark
            If spans.Count < 2 Then Return BreakMark.None
            Dim first As BreakMark = spans(0).Mark
            For k As Integer = 1 To spans.Count - 2
                If spans(k).Mark <> first Then Return BreakMark.None
            Next
            Return first
        End Function

        ''' <summary>改行の印のソースの文字（2 つの空白・<c>\</c>・なし）。</summary>
        Private Shared Function MarkString(mark As BreakMark) As String
            Select Case mark
                Case BreakMark.Spaces
                    Return "  "
                Case BreakMark.Backslash
                    Return "\"
                Case Else
                    Return ""
            End Select
        End Function

        ''' <summary>
        ''' 続きの行の行頭の印（2 行目の、行の始めから中身の始めまで。1 行の段落では、1 行目の行頭の印の <c>&gt;</c> と空白のほか〔リストの印・脚注の名札・
        ''' チェックボックス〕を空白にしたもの）。
        ''' </summary>
        Private Shared Function ContinuationPrefix(text As String, spans As List(Of LineSpan)) As String
            If spans.Count >= 2 Then Return text.Substring(spans(1).Start, spans(1).ContentStart - spans(1).Start)
            Dim first As String = text.Substring(spans(0).Start, spans(0).ContentStart - spans(0).Start)
            Dim builder As New StringBuilder(first.Length)
            For Each c As Char In first
                builder.Append(If(c = ">"c OrElse c = vbTab, c, " "c))
            Next
            Return builder.ToString()
        End Function

        ''' <summary>
        ''' 行の中身（ソースの文字）のうち、行の始めにあると記号になる文字（行の始めの規則だけで <c>\</c> が要る文字）に <c>\</c> を付ける。<c>[ ]</c>・<c>[x]</c> で
        ''' 始まるなら <c>[</c> にも付ける（リストの項目の 1 行目に上がると、チェックボックスになるため）。
        ''' </summary>
        Private Shared Function EscapeLineStart(content As String) As String
            Dim atStart As EscapeNeed() = InlineEscaper.Needs(content, inTable:=False, inHeading:=False, atLineStart:=True, atLineEnd:=False, nextSource:=Nothing)
            Dim inside As EscapeNeed() = InlineEscaper.Needs(content, inTable:=False, inHeading:=False, atLineStart:=False, atLineEnd:=False, nextSource:=Nothing)
            Dim builder As New StringBuilder(content.Length + 1)
            If content.Length >= 3 AndAlso content(0) = "["c AndAlso (content(1) = " "c OrElse content(1) = "x"c OrElse content(1) = "X"c) AndAlso content(2) = "]"c Then
                builder.Append("\"c)
            End If
            For i As Integer = 0 To content.Length - 1
                If atStart(i) <> inside(i) Then builder.Append("\"c)
                builder.Append(content(i))
            Next
            Return builder.ToString()
        End Function

        Private Shared Function Applied(text As String, edit As TextEdit) As String
            Return text.Substring(0, edit.Start) & edit.Inserted & text.Substring(edit.Start + edit.Removed.Length)
        End Function

        ''' <summary>
        ''' 当てた後の段落（firstLine から count 行。1 行目の中身は firstContentStart から）の中身の行（行頭の印を除く）だけを変換し、count 行の 1 つの段落に
        ''' なるか。
        ''' </summary>
        Private Shared Function KeepsParagraph(text As String, firstLine As Integer, firstContentStart As Integer, count As Integer) As Boolean
            Dim lines As New LineIndex(text)
            If firstLine + count > lines.Count OrElse firstContentStart > lines.ContentEndOf(firstLine) Then Return False
            Dim parts As New List(Of String) From {text.Substring(firstContentStart, lines.ContentEndOf(firstLine) - firstContentStart)}
            For k As Integer = 1 To count - 1
                Dim value As String = lines.LineText(firstLine + k)
                parts.Add(value.Substring(EditMap.LeadingMarks(value)))
            Next
            Dim content As String = String.Join(vbLf, parts)
            Dim document As MarkdownDocument
            Try
                document = MarkdownConverter.Parse(content, forEditing:=True)
            Catch ex As DocumentTooComplexException
                Return False
            End Try
            Dim paragraph As ParagraphBlock = Nothing
            For Each block As Block In document
                ' 中身のない脚注・リンクの参照の定義のまとまりは数えない（Markdig が足すことがある）
                Dim container As ContainerBlock = TryCast(block, ContainerBlock)
                If container IsNot Nothing AndAlso container.Count = 0 AndAlso (TypeOf block Is FootnoteGroup OrElse TypeOf block Is LinkReferenceDefinitionGroup) Then Continue For
                If paragraph IsNot Nothing OrElse Not TypeOf block Is ParagraphBlock Then Return False
                paragraph = DirectCast(block, ParagraphBlock)
            Next
            If paragraph Is Nothing OrElse paragraph.Line <> 0 Then Return False
            Dim contentLines As New LineIndex(content)
            Return paragraph.Span.End >= 0 AndAlso contentLines.LineOf(Math.Min(paragraph.Span.End, content.Length - 1)) = count - 1
        End Function

    End Class

End Namespace
