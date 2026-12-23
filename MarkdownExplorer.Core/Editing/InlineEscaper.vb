Imports System.Text
Imports System.Text.RegularExpressions

Namespace Editing

    ''' <summary>ランの文字のうち、ソースに書くときに <c>\</c> を付ける文字の種類（<see cref="InlineEscaper.Needs"/>）。</summary>
    Public Enum EscapeNeed
        ''' <summary>付けない。</summary>
        None
        ''' <summary>書くときは付ける（打った所の中だけ。打っていない所は、前の書き方のまま）。<c>*</c>・<c>_</c> など、いつも付ける文字。</summary>
        Always
        ''' <summary>
        ''' 前後の文字との組み合わせで、Markdown の記号として働く（行の始めの <c>-</c>、文字の参照の <c>&amp;</c> など）。打った所の外でも、ソースで <c>\</c> が
        ''' 付いていなければ、書き直す範囲に含める（打った文字で、打っていない文字が記号になるのを防ぐ）。
        ''' </summary>
        Context
    End Enum

    ''' <summary>
    ''' 打った文字を、Markdown の記号として働かないようにソースに書く（02 §7.7、04 §7.4。M4-50）。打った所だけに <c>\</c> を付け、ファイルの書き方を
    ''' なるべく変えない。どの文字に付けるかは、ランの文字全体と、ランの置かれた所（表のセル・見出し・行の始めと終わり・ランの直後のソースの文字）で決める。
    ''' </summary>
    Public NotInheritable Class InlineEscaper

        Private Sub New()
        End Sub

        ''' <summary>いつも <c>\</c> を付ける文字（強調・コード・リンク・HTML・取り消し線・数式の記号と、<c>\</c> 自身）。</summary>
        Private Const AlwaysCharacters As String = "\`*_[]<~$"

        ''' <summary>行の始めの見出し（<c>#</c> が 1〜6 個の後に、空白か終わり。空白は NBSP・改行も含む〔Write で空白にする〕）。</summary>
        Private Shared ReadOnly HeadingStart As New Regex("^#{1,6}(\s|$)", RegexOptions.CultureInvariant)
        ''' <summary>行の始めのリストの印（<c>-</c>・<c>+</c> の後に、空白か終わり）。</summary>
        Private Shared ReadOnly BulletStart As New Regex("^[-+](\s|$)", RegexOptions.CultureInvariant)
        ''' <summary>行の始めの番号付きのリストの印（数字の後に <c>.</c>・<c>)</c>、その後に空白か終わり）。</summary>
        Private Shared ReadOnly OrderedStart As New Regex("^\d{1,9}[.)](\s|$)", RegexOptions.CultureInvariant)
        ''' <summary>行全体が区切り線・見出しの下線になる（<c>-</c> と空白だけで 3 つ以上、<c>=</c> だけ、<c>-</c> だけ）。</summary>
        Private Shared ReadOnly LineMarks As New Regex("^((-[ \t]*){3,}|=+[ \t]*|-+[ \t]*)$", RegexOptions.CultureInvariant)
        ''' <summary>見出しの終わりの <c>#</c> の並び（前が空白か、見出しの始め）。</summary>
        Private Shared ReadOnly ClosingHashes As New Regex("(^|\s)(#+)\s*$", RegexOptions.CultureInvariant)
        ''' <summary>文字の参照。</summary>
        Private Shared ReadOnly EntityReference As New Regex("&(#[0-9]{1,7}|#[xX][0-9a-fA-F]{1,6}|[A-Za-z][A-Za-z0-9]{1,31});", RegexOptions.CultureInvariant)
        ''' <summary>
        ''' 絵文字のショートコードの始めの <c>:</c>（名前に英字を含むか、英字のない名前の <c>+1</c>・<c>-1</c>・<c>100</c>・<c>1234</c>。時刻の <c>12:30:45</c> には
        ''' 合わない。次の <c>:</c> を読み進めないので、続いたもの〔<c>:a:b:</c>〕も見つける）。
        ''' </summary>
        Private Shared ReadOnly EmojiStart As New Regex(":(?=(?:[A-Za-z0-9_+\-]*[A-Za-z][A-Za-z0-9_+\-]*|\+1|-1|100|1234):)", RegexOptions.CultureInvariant)
        ''' <summary>自動リンクになるスキームの後の <c>:</c>（Markdig の自動リンクの <c>http:</c>・<c>https:</c>・<c>ftp:</c>・<c>mailto:</c>・<c>tel:</c>）。</summary>
        Private Shared ReadOnly SchemeColon As New Regex("(?:https?|ftp|mailto|tel)(:)", RegexOptions.CultureInvariant Or RegexOptions.IgnoreCase)

        ''' <summary>
        ''' ランの文字（text）の文字ごとに、<c>\</c> を付けるかを返す。atLineStart・atLineEnd は、ランが行の始め・終わりにあるか。nextSource は、ソースの
        ''' ランの直後の文字（なければ Nothing）。
        ''' </summary>
        Public Shared Function Needs(text As String, inTable As Boolean, inHeading As Boolean, atLineStart As Boolean, atLineEnd As Boolean, nextSource As Char?) As EscapeNeed()
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Dim marks(text.Length - 1) As EscapeNeed
            For i As Integer = 0 To text.Length - 1
                Dim c As Char = text(i)
                If AlwaysCharacters.IndexOf(c) >= 0 OrElse (inTable AndAlso c = "|"c) Then marks(i) = EscapeNeed.Always
            Next
            If atLineStart Then
                ' 行の始めの空白は書かない（Write）ので、空白を読み飛ばした後の文字で見る
                Dim lead As Integer = 0
                While lead < text.Length AndAlso IsBlank(text(lead))
                    lead += 1
                End While
                If lead < text.Length Then
                    Dim rest As String = text.Substring(lead)
                    If rest(0) = ">"c OrElse HeadingStart.IsMatch(rest) OrElse BulletStart.IsMatch(rest) OrElse LineMarks.IsMatch(rest) Then marks(lead) = EscapeNeed.Context
                    Dim ordered As Match = OrderedStart.Match(rest)
                    If ordered.Success Then marks(lead + ordered.Groups(0).Value.TrimEnd().Length - 1) = EscapeNeed.Context
                End If
            End If
            If inHeading AndAlso atLineEnd Then
                Dim closing As Match = ClosingHashes.Match(text)
                If closing.Success Then
                    For i As Integer = closing.Groups(2).Index To closing.Groups(2).Index + closing.Groups(2).Length - 1
                        marks(i) = EscapeNeed.Context
                    Next
                End If
            End If
            For Each match As Match In EntityReference.Matches(text)
                marks(match.Index) = EscapeNeed.Context
            Next
            For Each match As Match In EmojiStart.Matches(text)
                marks(match.Index) = EscapeNeed.Context
            Next
            For Each match As Match In SchemeColon.Matches(text)
                marks(match.Groups(1).Index) = EscapeNeed.Context
            Next
            ' ランの最後の ! の直後がリンク（[）なら、画像（![）にしない
            If text.Length > 0 AndAlso text(text.Length - 1) = "!"c AndAlso nextSource.HasValue AndAlso nextSource.Value = "["c Then
                marks(text.Length - 1) = EscapeNeed.Context
            End If
            Return marks
        End Function

        ''' <summary>表のセルの中の改行（M4-228。07 §1 の 440）。</summary>
        Public Const LineBreakTag As String = "<br>"

        ''' <summary>
        ''' text の start から end の前までを、ソースに書く文字にする（needs が None でない文字の前に <c>\</c> を付ける。改行と NBSP は空白にする）。trimStart で
        ''' start が 0 なら先頭の空白を、trimEnd で end が文字の終わりなら後ろの空白を除く（ランがブロックの中身の始め・終わりにあるとき。表示されない。
        ''' 行の終わりの 2 つ以上の空白は改行になり、行の始めの 4 つの空白はコードになるため）。inTableCell なら（表のセルの文字のラン・足す行のセル。M4-228）、
        ''' 改行（LF）を <see cref="LineBreakTag"/> にし（見えている文字は改行のまま。ソースの 4 文字に対応させる）、先頭の改行は除かない（後ろの改行は、
        ''' セルの終わりの <c>&lt;br&gt;</c> が表示されないので、空白と同じく除く）。trimEndBreaks で end が文字の終わりなら、trimEnd でなくても、後ろの
        ''' 空白に改行があれば、その空白ごと除く（表のセルの見えている中身の終わり。後ろに見えない印だけがあるラン。M4-232）。結果は、ソースに書く文字と、
        ''' 見えている文字と、見えている文字ごとのソースの文字数。
        ''' </summary>
        Public Shared Function Write(text As String, start As Integer, [end] As Integer, needs As EscapeNeed(), trimStart As Boolean, trimEnd As Boolean,
                                     Optional inTableCell As Boolean = False, Optional trimEndBreaks As Boolean = False) As EscapedText
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If needs Is Nothing OrElse needs.Length <> text.Length Then Throw New ArgumentException("文字ごとの印の数が合いません。", NameOf(needs))
            If start < 0 OrElse [end] > text.Length OrElse start > [end] Then Throw New ArgumentOutOfRangeException(NameOf(start))
            Dim first As Integer = start
            Dim last As Integer = [end]
            If trimStart AndAlso start = 0 Then
                While first < last AndAlso IsBlank(text(first), inTableCell) AndAlso Not (inTableCell AndAlso text(first) = vbLf)
                    first += 1
                End While
            End If
            If trimEnd AndAlso [end] = text.Length Then
                While last > first AndAlso IsBlank(text(last - 1), inTableCell)
                    last -= 1
                End While
            ElseIf trimEndBreaks AndAlso [end] = text.Length Then
                Dim blank As Integer = last
                While blank > first AndAlso IsBlank(text(blank - 1), inTableCell)
                    blank -= 1
                End While
                If text.IndexOf(ChrW(10), blank, last - blank) >= 0 Then last = blank
            End If
            Dim source As New StringBuilder()
            Dim visible As New StringBuilder()
            Dim widths As New List(Of Integer)()
            For i As Integer = first To last - 1
                Dim c As Char = text(i)
                If inTableCell AndAlso c = vbLf Then
                    source.Append(LineBreakTag)
                    visible.Append(c)
                    widths.Add(LineBreakTag.Length)
                    Continue For
                End If
                If c = vbCr OrElse c = vbLf OrElse c = ChrW(&HA0) Then c = " "c
                If needs(i) <> EscapeNeed.None Then
                    source.Append("\"c)
                    widths.Add(2)
                Else
                    widths.Add(1)
                End If
                source.Append(c)
                visible.Append(c)
            Next
            Return New EscapedText(source.ToString(), visible.ToString(), widths.ToArray())
        End Function

        ''' <summary>行の始め・終わりで除く空白（空白・タブ・改行・NBSP）。</summary>
        Private Shared Function IsBlank(c As Char) As Boolean
            Return c = " "c OrElse c = vbTab OrElse c = vbCr OrElse c = vbLf OrElse c = ChrW(&HA0)
        End Function

        ''' <summary>
        ''' <see cref="IsBlank(Char)"/> に加えて、inTable なら Unicode の空白すべて（全角空白など）。表のセルの前後の空白は、パーサがそれらすべてを除くので、
        ''' 書いたものが変換し直すと変わらないようにそろえる（段落・見出しでは全角空白は除かれずに残る。B-ED-08）。
        ''' </summary>
        Private Shared Function IsBlank(c As Char, inTable As Boolean) As Boolean
            Return IsBlank(c) OrElse (inTable AndAlso Char.IsWhiteSpace(c))
        End Function

        ''' <summary>
        ''' 行の中のコードのランに書けるか（<c>`</c>・改行は書けない。表のセルの中では <c>|</c> も）。書けなければ、そのわけ（ステータスバーに出す）。
        ''' </summary>
        Public Shared Function CodeRefusal(text As String, inTable As Boolean) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If text.IndexOf("`"c) >= 0 Then Return "行の中のコードには「`」を入れられません（右クリックの「ソースを編集」で直せます）。"
            If text.IndexOf(vbCr) >= 0 OrElse text.IndexOf(vbLf) >= 0 Then Return "行の中のコードには改行を入れられません。"
            If inTable AndAlso text.IndexOf("|"c) >= 0 Then Return "表のセルの中のコードには「|」を入れられません（右クリックの「ソースを編集」で直せます）。"
            Return Nothing
        End Function

    End Class

    ''' <summary>ソースに書く文字（<see cref="InlineEscaper.Write"/>）。</summary>
    Public NotInheritable Class EscapedText

        Friend Sub New(source As String, visible As String, widths As Integer())
            Me.Source = source
            Me.Visible = visible
            Me.Widths = widths
        End Sub

        ''' <summary>ソースに書く文字（<c>\</c> を付けたもの）。</summary>
        Public ReadOnly Property Source As String

        ''' <summary>見えている文字（行の始め・終わりで除いた空白を除いて、改行・NBSP を空白にしたもの。表のセルの改行は改行のまま）。</summary>
        Public ReadOnly Property Visible As String

        ''' <summary>見えている文字ごとの、ソースの文字数（<c>\</c> を付けたものは 2）。</summary>
        Public ReadOnly Property Widths As Integer()

    End Class

End Namespace
