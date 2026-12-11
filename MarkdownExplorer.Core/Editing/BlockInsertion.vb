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
    ''' <see cref="InlineEscaper"/> で、表示どおりの文字になるように書く。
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
            Dim written As New List(Of String)()
            For Each value As String In texts
                If value Is Nothing Then Continue For
                Dim line As String = WriteLine(value)
                If line.Length > 0 Then written.Add(line)
            Next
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
