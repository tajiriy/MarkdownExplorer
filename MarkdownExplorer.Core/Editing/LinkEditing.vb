Imports System.Text
Imports System.Text.RegularExpressions

Namespace Editing

    ''' <summary>リンクのダイアログを出すか（<see cref="LinkEditing.Target"/>。M4-230）。</summary>
    Public NotInheritable Class EditLinkTarget

        Private Sub New(refusal As String, editing As Boolean, url As String, text As String)
            Me.Refusal = refusal
            Me.Editing = editing
            Me.Url = url
            Me.Text = text
        End Sub

        ''' <summary>出さないわけ（ステータスバーに出す）。出すなら Nothing。</summary>
        Public ReadOnly Property Refusal As String

        ''' <summary>リンクの文字の中か（「リンクを編集」。リンク先を替える・外す）。False なら、選んだ文字をリンクにする（「リンクを設定」）。</summary>
        Public ReadOnly Property Editing As Boolean

        ''' <summary>今のリンク先（<see cref="Editing"/> のとき。ほかは空）。</summary>
        Public ReadOnly Property Url As String

        ''' <summary>ダイアログに出す「リンクにする文字」（選んだ文字か、リンクの文字。改行は空白にしたもの）。</summary>
        Public ReadOnly Property Text As String

        Friend Shared Function Refuse(reason As String) As EditLinkTarget
            Return New EditLinkTarget(reason, False, "", "")
        End Function

        Friend Shared Function ForWrap(text As String) As EditLinkTarget
            Return New EditLinkTarget(Nothing, False, "", text)
        End Function

        Friend Shared Function ForEdit(url As String, text As String) As EditLinkTarget
            Return New EditLinkTarget(Nothing, True, url, text)
        End Function

    End Class

    ''' <summary>
    ''' リンクを付ける・リンク先を替える・外す（02 §7.7 の「リンクを設定する」、04 §7.4。07 §1 の 441。M4-230）。どれも 1 つの <see cref="TextEdit"/> を作る
    ''' （当てるのは <see cref="EditSession"/>）。位置は、確かめで作り直した対応（今のソースと合うもの）のもの。
    ''' </summary>
    Public NotInheritable Class LinkEditing

        Private Sub New()
        End Sub

        Public Const NoSelection As String = "リンクにする文字を選んでください"
        Public Const OutsideRun As String = "リンクにできるのは、その場で直せるひと続きの文字の中だけです"
        Public Const CodeRefusal As String = "行の中のコードは、リンクにできません（「ソースを編集」で直せます）"
        Public Const ReferenceRefusal As String = "参照のリンクは「ソースを編集」で直してください"
        Friend Const UnreadableLink As String = "このリンクは、その場で直せません（「ソースを編集」で直せます）"

        ''' <summary>
        ''' リンクのダイアログを出すかを決める。runIndex はカーソル・選んだ範囲のあるランの番号（範囲の両端が 1 つのランの中になければ -1）、start・end は
        ''' ランの見えている文字の中の位置、selecting はランの外で文字を選んでいるか（runIndex が -1 のときだけ見る）。
        ''' </summary>
        Public Shared Function Target(map As EditMap, runIndex As Integer, start As Integer, [end] As Integer, selecting As Boolean) As EditLinkTarget
            If map Is Nothing OrElse runIndex < 0 OrElse runIndex >= map.Runs.Count Then Return EditLinkTarget.Refuse(If(selecting, OutsideRun, NoSelection))
            Dim run As EditRun = map.Runs(runIndex)
            If run.Link IsNot Nothing Then
                If run.Link.IsReference Then Return EditLinkTarget.Refuse(ReferenceRefusal)
                ' リンクの文字（同じリンクの中のランの文字をつなぐ）
                Dim label As New StringBuilder()
                For Each other As EditRun In map.Runs
                    If other.Link IsNot Nothing AndAlso other.Link.Start = run.Link.Start AndAlso other.Block = run.Block Then label.Append(other.Text)
                Next
                Return EditLinkTarget.ForEdit(run.Link.Url, OneLine(label.ToString()))
            End If
            If run.Kind = EditRunKind.Code Then Return EditLinkTarget.Refuse(CodeRefusal)
            Dim from As Integer = Math.Max(0, Math.Min(start, [end]))
            Dim [to] As Integer = Math.Min(run.Text.Length, Math.Max(start, [end]))
            If from >= [to] Then Return EditLinkTarget.Refuse(NoSelection)
            Return EditLinkTarget.ForWrap(OneLine(run.Text.Substring(from, [to] - from)))
        End Function

        ''' <summary>改行（表のセルの中の改行）を空白にする。</summary>
        Private Shared Function OneLine(text As String) As String
            Return text.Replace(vbLf, " ")
        End Function

        ''' <summary>
        ''' リンクの中でない文字のランの、見えている位置 start〜end の文字を <c>[文字](リンク先)</c> にする。リンク先が空なら何もしない。範囲の直前が
        ''' エスケープしていない <c>!</c> なら <c>\!</c> にする（画像にしない）。
        ''' </summary>
        Public Shared Function Wrap(text As String, run As EditRun, start As Integer, [end] As Integer, url As String) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If run Is Nothing Then Return EditAttempt.Refuse(OutsideRun)
            If run.Link IsNot Nothing Then Return EditAttempt.Refuse(If(run.Link.IsReference, ReferenceRefusal, OutsideRun))
            If run.Kind = EditRunKind.Code Then Return EditAttempt.Refuse(CodeRefusal)
            If Math.Max(0, Math.Min(start, [end])) >= Math.Min(run.Text.Length, Math.Max(start, [end])) Then Return EditAttempt.Refuse(NoSelection)
            Dim destination As String = WriteDestination(url)
            If destination.Length = 0 Then Return EditAttempt.None
            Dim sourceStart As Integer = run.SourceIndex(Math.Max(0, Math.Min(start, [end])))
            Dim sourceEnd As Integer = run.SourceIndex(Math.Min(run.Text.Length, Math.Max(start, [end])))
            If sourceStart < 0 OrElse sourceEnd > text.Length OrElse sourceStart >= sourceEnd Then Return EditAttempt.Refuse(OutsideRun)
            Dim label As String = EscapeLabel(text.Substring(sourceStart, sourceEnd - sourceStart))
            Dim replaceStart As Integer = sourceStart
            Dim prefix As String = "["
            If sourceStart > 0 AndAlso text(sourceStart - 1) = "!"c AndAlso Not IsEscaped(text, sourceStart - 1) Then
                replaceStart = sourceStart - 1
                prefix = "\!["
            End If
            Dim removed As String = text.Substring(replaceStart, sourceEnd - replaceStart)
            Return EditAttempt.Done(New TextEdit(replaceStart, removed, prefix & label & "](" & destination & ")"))
        End Function

        ''' <summary>
        ''' ランを含むリンクのリンク先を替える（題は残す。リンク先が今と同じなら何もしない。空なら外す）。参照のリンクは替えない。
        ''' </summary>
        Public Shared Function Change(text As String, run As EditRun, url As String) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim refusal As String = CheckLink(text, run)
            If refusal IsNot Nothing Then Return EditAttempt.Refuse(refusal)
            Dim link As EditLink = run.Link
            Dim cleaned As String = CleanUrl(url)
            If cleaned.Length = 0 Then Return Unwrap(text, run)
            If String.Equals(cleaned, link.Url, StringComparison.Ordinal) Then Return EditAttempt.None
            Dim title As String = If(link.TitleStart >= 0, " " & text.Substring(link.TitleStart, link.TitleEnd - link.TitleStart), "")
            Dim inserted As String = "[" & text.Substring(link.LabelStart, link.LabelEnd - link.LabelStart) & "](" & WriteDestination(cleaned) & title & ")"
            Return EditAttempt.Done(New TextEdit(link.Start, text.Substring(link.Start, link.End - link.Start), inserted))
        End Function

        ''' <summary>ランを含むリンクを外し、文字だけを残す。参照のリンクは外さない。</summary>
        Public Shared Function Unwrap(text As String, run As EditRun) As EditAttempt
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim refusal As String = CheckLink(text, run)
            If refusal IsNot Nothing Then Return EditAttempt.Refuse(refusal)
            Dim link As EditLink = run.Link
            Return EditAttempt.Done(New TextEdit(link.Start, text.Substring(link.Start, link.End - link.Start),
                                                 text.Substring(link.LabelStart, link.LabelEnd - link.LabelStart)))
        End Function

        ''' <summary>
        ''' ランを含むリンクを替えられるか（リンクの範囲の始めが <c>[</c>、文字の範囲がその中で <c>]</c> の前、終わりが <c>)</c>、ランが文字の範囲の中）。
        ''' 替えられなければ、そのわけ。
        ''' </summary>
        Private Shared Function CheckLink(text As String, run As EditRun) As String
            If run Is Nothing OrElse run.Link Is Nothing Then Return OutsideRun
            Dim link As EditLink = run.Link
            If link.IsReference Then Return ReferenceRefusal
            If link.Start < 0 OrElse link.End > text.Length OrElse link.LabelStart <= link.Start OrElse link.LabelEnd < link.LabelStart OrElse
                link.LabelEnd >= link.End Then Return UnreadableLink
            If text(link.Start) <> "["c OrElse text(link.LabelEnd) <> "]"c OrElse text(link.End - 1) <> ")"c Then Return UnreadableLink
            If link.TitleStart >= 0 AndAlso (link.TitleStart <= link.LabelEnd OrElse link.TitleEnd >= link.End) Then Return UnreadableLink
            If run.Start < link.LabelStart OrElse run.Start + run.Length > link.LabelEnd Then Return UnreadableLink
            Return Nothing
        End Function

        ''' <summary>クリップボードの文字を、リンク先の初めの値にするか（02 §7.7）: 前後の空白を除いて 1 行で、URL の始め。</summary>
        Private Shared ReadOnly ClipboardUrlPattern As New Regex("^(https?:|mailto:)\S+$", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

        ''' <summary>クリップボードの初めの値にする長さの上限（長い文字を入力欄に入れない）。</summary>
        Private Const MaxClipboardUrl As Integer = 4096

        ''' <summary>
        ''' クリップボードの文字が 1 行の URL（<c>http:</c>・<c>https:</c>・<c>mailto:</c> で始まり、空白を含まない）なら、前後の空白を除いたもの。違えば空
        ''' （ダイアログの「リンクを設定...」の初めの値。02 §7.7）。
        ''' </summary>
        Public Shared Function UrlFromClipboard(text As String) As String
            If text Is Nothing Then Return ""
            Dim trimmed As String = text.Trim()
            If trimmed.Length = 0 OrElse trimmed.Length > MaxClipboardUrl OrElse Not ClipboardUrlPattern.IsMatch(trimmed) Then Return ""
            Return trimmed
        End Function

        ''' <summary>ダイアログに入れたリンク先から、前後の空白と、改行（中の改行も）を除く。</summary>
        Public Shared Function CleanUrl(url As String) As String
            If url Is Nothing Then Return ""
            Return url.Replace(vbCr, "").Replace(vbLf, "").Trim()
        End Function

        ''' <summary>文字の参照の形（<c>&amp;名前;</c>・<c>&amp;#数字;</c>）。</summary>
        Private Shared ReadOnly EntityReference As New Regex("\G&(#[0-9]{1,7}|#[xX][0-9a-fA-F]{1,6}|[A-Za-z][A-Za-z0-9]{1,31});", RegexOptions.CultureInvariant)

        ''' <summary>
        ''' リンク先をソースに書く形にする（<see cref="CleanUrl"/> で整えてから。空なら空）。空白・制御文字・<c>&lt;</c>・<c>&gt;</c> を含むなら
        ''' <c>&lt;…&gt;</c> で包んで中の <c>&lt;</c>・<c>&gt;</c>・<c>|</c> に、含まないなら <c>(</c>・<c>)</c>・<c>|</c> に <c>\</c> を付ける。<c>\</c> は、
        ''' 次の文字が ASCII の記号のとき・最後の文字のときだけ <c>\\</c> にし（Windows のパスを読みやすく保つ）、文字の参照の形を作る <c>&amp;</c> は
        ''' <c>&amp;amp;</c> にする（Markdown で読み戻すと、元のリンク先になる）。
        ''' </summary>
        Public Shared Function WriteDestination(url As String) As String
            Dim cleaned As String = CleanUrl(url)
            If cleaned.Length = 0 Then Return ""
            Dim angle As Boolean = False
            For Each c As Char In cleaned
                If Char.IsWhiteSpace(c) OrElse Char.IsControl(c) OrElse c = "<"c OrElse c = ">"c Then
                    angle = True
                    Exit For
                End If
            Next
            Dim escaped As String = If(angle, "<>|", "()|")
            Dim builder As New StringBuilder(cleaned.Length + 8)
            If angle Then builder.Append("<"c)
            For i As Integer = 0 To cleaned.Length - 1
                Dim c As Char = cleaned(i)
                If c = "\"c Then
                    If i = cleaned.Length - 1 OrElse IsAsciiPunctuation(cleaned(i + 1)) Then builder.Append("\"c)
                ElseIf c = "&"c AndAlso EntityReference.IsMatch(cleaned, i) Then
                    ' Markdig はリンク先の \& の後ろの文字の参照も解くので、& そのものを文字の参照にする
                    builder.Append("&amp;")
                    Continue For
                ElseIf escaped.IndexOf(c) >= 0 Then
                    builder.Append("\"c)
                End If
                builder.Append(c)
            Next
            If angle Then builder.Append(">"c)
            Return builder.ToString()
        End Function

        ''' <summary>
        ''' リンクにする文字のソースの、エスケープしていない <c>[</c>・<c>]</c> に <c>\</c> を付ける（リンクの文字の範囲を閉じないように）。最後の文字が、
        ''' エスケープになっていない <c>\</c> なら <c>\\</c> にする（後ろの <c>]</c> をエスケープしないように）。
        ''' </summary>
        Private Shared Function EscapeLabel(source As String) As String
            Dim builder As New StringBuilder(source.Length + 4)
            Dim i As Integer = 0
            While i < source.Length
                Dim c As Char = source(i)
                If c = "\"c Then
                    If i + 1 < source.Length AndAlso IsAsciiPunctuation(source(i + 1)) Then
                        builder.Append(c).Append(source(i + 1))
                        i += 2
                        Continue While
                    End If
                    builder.Append(If(i = source.Length - 1, "\\", "\"))
                ElseIf c = "["c OrElse c = "]"c Then
                    builder.Append("\"c).Append(c)
                Else
                    builder.Append(c)
                End If
                i += 1
            End While
            Return builder.ToString()
        End Function

        ''' <summary>text の index の文字が、前の <c>\</c>（奇数個）でエスケープされているか。</summary>
        Private Shared Function IsEscaped(text As String, index As Integer) As Boolean
            Dim count As Integer = 0
            Dim i As Integer = index - 1
            While i >= 0 AndAlso text(i) = "\"c
                count += 1
                i -= 1
            End While
            Return count Mod 2 = 1
        End Function

        ''' <summary>CommonMark の ASCII の記号（<c>\</c> でエスケープできる文字）か。</summary>
        Private Shared Function IsAsciiPunctuation(c As Char) As Boolean
            Return (c >= "!"c AndAlso c <= "/"c) OrElse (c >= ":"c AndAlso c <= "@"c) OrElse (c >= "["c AndAlso c <= "`"c) OrElse (c >= "{"c AndAlso c <= "~"c)
        End Function

    End Class

End Namespace
