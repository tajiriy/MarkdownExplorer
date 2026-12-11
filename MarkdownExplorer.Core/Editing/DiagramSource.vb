Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

Namespace Editing

    ''' <summary>
    ''' 図（Mermaid）の中身の読み書き（02 §7.7 の「図を編集する」、04 §7.4。M4-122）。中身は、開きの行と閉じの行を除いた中身の行から、行頭の印（行の始めから
    ''' 中身の位置まで。<see cref="EditBlock.Fence"/>）を除いて LF でつないだもの。行頭の印が空の行を除いてそろう図だけを扱う（空の行は、印の後ろの空白を
    ''' 除いたものが合えばよい）。閉じていない図・印がそろわない図は扱わない（ホストが「ソースを編集」へ案内する）。
    ''' </summary>
    Public NotInheritable Class DiagramSource

        Private Sub New()
        End Sub

        ''' <summary>図の形（行頭の印と、今の中身の行）。</summary>
        Private NotInheritable Class Shape
            Public Prefix As String
            Public Contents As List(Of String)
        End Class

        ''' <summary>図の中身（印を除き、LF でつないだもの）。図でない・閉じていない・印がそろわない図は Nothing。</summary>
        Public Shared Function Read(text As String, map As EditMap, blockIndex As Integer) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            Dim found As Shape = ShapeOf(text, map, blockIndex, New LineIndex(text))
            If found Is Nothing Then Return Nothing
            Return String.Join(vbLf, found.Contents)
        End Function

        ''' <summary>
        ''' 図の中身を content（ページの入力欄の文字。改行は LF・CRLF のどちらでもよい。後ろの改行は除く）にする置き換え。中身の行の範囲（開きの行の次から閉じの
        ''' 行の前まで）を、各行に行頭の印を付けたもの（空の行は、印の後ろの空白を除く）に置き換える。中身に閉じの行になる行があれば、開きと閉じのフェンスを、
        ''' その行のいちばん長いフェンスの文字の並びより 1 つ長くする。空（空白だけ）なら図を削除する（<see cref="BlockRemoval.Delete"/>）。変わらない・
        ''' 図を扱えないときは Nothing。
        ''' </summary>
        Public Shared Function Replace(text As String, map As EditMap, blockIndex As Integer, content As String) As TextEdit
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If map Is Nothing Then Throw New ArgumentNullException(NameOf(map))
            If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
            Dim lines As New LineIndex(text)
            Dim found As Shape = ShapeOf(text, map, blockIndex, lines)
            If found Is Nothing Then Return Nothing
            If content.Trim().Length = 0 Then Return BlockRemoval.Delete(text, map, blockIndex)
            Dim normalized As String = content.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).TrimEnd(ChrW(10))
            ' 後ろの空の行の違いだけなら変えない（入力欄の後ろの改行は除くので）
            If String.Equals(normalized, String.Join(vbLf, found.Contents).TrimEnd(ChrW(10)), StringComparison.Ordinal) Then Return Nothing
            Dim written As String() = normalized.Split(ChrW(10))
            Dim block As EditBlock = map.Blocks(blockIndex)
            Dim fence As EditFence = block.Fence
            Dim newline As String = BlockRemoval.NewlineOf(text)
            Dim body As New StringBuilder()
            For i As Integer = 0 To written.Length - 1
                If i > 0 Then body.Append(newline)
                body.Append(If(written(i).Length = 0, found.Prefix.TrimEnd(), found.Prefix & written(i)))
            Next
            ' 閉じの行になる行（行頭の空白 3 つまでの後に、フェンスの文字がフェンスの長さ以上続き、後ろは空白だけ）
            Dim closing As New Regex("^ {0,3}(" & Regex.Escape(fence.FenceChar.ToString()) & "{" & fence.FenceLength.ToString(CultureInfo.InvariantCulture) &
                                     ",})[ \t]*$", RegexOptions.CultureInvariant)
            Dim longest As Integer = 0
            For Each value As String In written
                Dim match As Match = closing.Match(value)
                If match.Success Then longest = Math.Max(longest, match.Groups(1).Length)
            Next
            Dim openLine As Integer = block.StartLine
            Dim closeLine As Integer = block.EndLine
            If longest = 0 Then
                Dim start As Integer = lines.StartOf(openLine + 1)
                Dim [end] As Integer = lines.StartOf(closeLine)
                Return New TextEdit(start, text.Substring(start, [end] - start), body.ToString() & newline)
            End If
            ' フェンスを中身の並びより 1 つ長くする（開きの行・閉じの行も置き換える）
            Dim length As Integer = longest + 1
            Dim opening As String = Lengthen(lines.LineText(openLine), fence.FenceChar, length)
            Dim closingLine As String = Lengthen(lines.LineText(closeLine), fence.FenceChar, length)
            If opening Is Nothing OrElse closingLine Is Nothing Then Return Nothing
            Dim first As Integer = lines.StartOf(openLine)
            Dim last As Integer = lines.ContentEndOf(closeLine)
            Return New TextEdit(first, text.Substring(first, last - first), opening & newline & body.ToString() & newline & closingLine)
        End Function

        ''' <summary>行の最初のフェンスの文字の並びを、length 以上の長さにする（並びがなければ Nothing）。</summary>
        Private Shared Function Lengthen(line As String, fenceChar As Char, length As Integer) As String
            Dim start As Integer = line.IndexOf(fenceChar)
            If start < 0 Then Return Nothing
            Dim [end] As Integer = start
            While [end] < line.Length AndAlso line([end]) = fenceChar
                [end] += 1
            End While
            Return line.Substring(0, start) & New String(fenceChar, Math.Max(length, [end] - start)) & line.Substring([end])
        End Function

        ''' <summary>図の形（図でない・閉じていない・行がずれている・印がそろわないときは Nothing）。</summary>
        Private Shared Function ShapeOf(text As String, map As EditMap, blockIndex As Integer, lines As LineIndex) As Shape
            If blockIndex < 0 OrElse blockIndex >= map.Blocks.Count Then Return Nothing
            Dim block As EditBlock = map.Blocks(blockIndex)
            Dim fence As EditFence = block.Fence
            If block.Kind <> EditBlockKind.Diagram OrElse block.OpenEnded OrElse fence Is Nothing Then Return Nothing
            Dim count As Integer = block.EndLine - block.StartLine - 1
            If count <> fence.ContentStarts.Count OrElse block.EndLine >= lines.Count Then Return Nothing
            Dim prefix As String = Nothing
            Dim contents As New List(Of String)()
            Dim blanks As New List(Of String)()
            For i As Integer = 0 To count - 1
                Dim line As String = lines.LineText(block.StartLine + 1 + i)
                Dim column As Integer = Math.Min(fence.ContentStarts(i), line.Length)
                Dim mark As String = line.Substring(0, column)
                Dim value As String = line.Substring(column)
                contents.Add(value)
                If value.Length = 0 Then
                    blanks.Add(mark)
                ElseIf prefix Is Nothing Then
                    prefix = mark
                ElseIf Not String.Equals(prefix, mark, StringComparison.Ordinal) Then
                    Return Nothing
                End If
            Next
            ' 中身の行がない（空の行だけの）図は、閉じの行の行頭の印（入れ物の印。閉じのフェンスの字下げは中身の字下げと別なので、開きのフェンスの
            ' 列までにし、足りなければ空白で埋める）
            If prefix Is Nothing Then
                Dim closeText As String = lines.LineText(block.EndLine)
                Dim fenceStart As Integer = closeText.IndexOf(fence.FenceChar)
                If fenceStart < 0 Then Return Nothing
                Dim kept As Integer = Math.Min(fenceStart, fence.FenceColumn)
                prefix = closeText.Substring(0, kept) & New String(" "c, fence.FenceColumn - kept)
            End If
            For Each mark As String In blanks
                If Not String.Equals(mark.TrimEnd(), prefix.TrimEnd(), StringComparison.Ordinal) Then Return Nothing
            Next
            Return New Shape With {.Prefix = prefix, .Contents = contents}
        End Function

    End Class

End Namespace
