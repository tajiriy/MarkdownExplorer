Imports System.Text

Namespace Documents

    ''' <summary>スタイルエディタの範囲の状態（02 §7.8.1・04 §7.5）。</summary>
    Public Enum StyleEditorRangeState
        ''' <summary>範囲がない（始めと終わりの印のどちらもない）。</summary>
        None
        ''' <summary>範囲がある。</summary>
        Found
        ''' <summary>印が壊れている（始めか終わりの印しかない・どちらかが 2 つ以上・終わりが始めより前）。</summary>
        Broken
        ''' <summary>
        ''' 範囲の前（範囲がなければ文字の終わり）で、コメントか <c>{</c> が閉じていない（範囲を書くと、コメントや規則の中に入って効かない）。
        ''' </summary>
        Unclosed
    End Enum

    ''' <summary>ファイルの中のスタイルエディタの範囲（<see cref="StyleEditorSheet.FindRange"/>）。</summary>
    Public NotInheritable Class StyleEditorRange

        Friend Sub New(state As StyleEditorRangeState, start As Integer, length As Integer, text As String)
            Me.State = state
            Me.Start = start
            Me.Length = length
            Me.Text = text
        End Sub

        Public ReadOnly Property State As StyleEditorRangeState

        ''' <summary>範囲の始め（始めの印のコメントの <c>/*</c>。範囲があるときだけ）。</summary>
        Public ReadOnly Property Start As Integer

        ''' <summary>範囲の長さ（終わりの印のコメントの <c>*/</c> まで。範囲があるときだけ）。</summary>
        Public ReadOnly Property Length As Integer

        ''' <summary>範囲の文字（範囲があるときだけ。ないときは Nothing）。</summary>
        Public ReadOnly Property Text As String

    End Class

    ''' <summary>ファイルの CSS から範囲を読んだ結果（<see cref="StyleEditorSheet.Read"/>）。</summary>
    Public NotInheritable Class StyleEditorRead

        Friend Sub New(range As StyleEditorRange, values As StyleEditorValues, unhandled As Integer)
            Me.Range = range
            Me.Values = values
            Me.Unhandled = unhandled
        End Sub

        Public ReadOnly Property Range As StyleEditorRange

        ''' <summary>範囲から読んだ値（範囲がない・壊れているときは空）。</summary>
        Public ReadOnly Property Values As StyleEditorValues

        ''' <summary>範囲の中の、扱えない記述の数（02 §7.8.1。保存すると消える）。</summary>
        Public ReadOnly Property Unhandled As Integer

    End Class

    ''' <summary>
    ''' スタイルエディタの範囲の CSS（02 §7.8.1・04 §7.5。M4-139）。ファイルの CSS の中の範囲を探し、範囲から値を読み、値から範囲を作り、ファイルの中の範囲を
    ''' 差し替える。範囲の外は変えない。文字だけを扱う（ファイルには触れない）。
    ''' </summary>
    Public NotInheritable Class StyleEditorSheet

        Private Sub New()
        End Sub

        ''' <summary>始めの印（コメントの 1 行目にこの文字があれば始めの印。2 行目より後の説明の中では印にならない）。</summary>
        Public Const BeginToken As String = "MarkdownExplorer style editor: begin"

        ''' <summary>終わりの印（コメントの 1 行目）。</summary>
        Public Const EndToken As String = "MarkdownExplorer style editor: end"

        ''' <summary>@media の、配色ごとの条件（そろえた形）。</summary>
        Private Const LightMedia As String = "@media (prefers-color-scheme:light)"
        Private Const DarkMedia As String = "@media (prefers-color-scheme:dark)"

        ''' <summary>文字がないことを表す値。</summary>
        Private Const NoChar As Char = ChrW(0)

        ' ---- 範囲を探す ----

        ''' <summary>
        ''' css の中の範囲を探す。印はコメントの 1 行目だけで探す（文字列・<c>url()</c> の中は見ない）。範囲は、始めの印のコメントの <c>/*</c> から、終わりの印の
        ''' コメントの <c>*/</c> まで。印が壊れていれば <see cref="StyleEditorRangeState.Broken"/>、範囲の前（範囲がなければ文字の終わり）でコメントか
        ''' <c>{</c> が閉じていなければ <see cref="StyleEditorRangeState.Unclosed"/>（どちらも範囲の位置は持たない）。
        ''' </summary>
        Public Shared Function FindRange(css As String) As StyleEditorRange
            If css Is Nothing Then Throw New ArgumentNullException(NameOf(css))
            Dim begins As New List(Of Tuple(Of Integer, Integer))()
            Dim ends As New List(Of Tuple(Of Integer, Integer))()
            For Each comment As Tuple(Of Integer, Integer) In Comments(css)
                Dim head As String = FirstLine(css.Substring(comment.Item1, comment.Item2))
                If head.IndexOf(BeginToken, StringComparison.Ordinal) >= 0 Then begins.Add(comment)
                If head.IndexOf(EndToken, StringComparison.Ordinal) >= 0 Then ends.Add(comment)
            Next
            If begins.Count = 0 AndAlso ends.Count = 0 Then
                If IsOpen(css, css.Length) Then Return New StyleEditorRange(StyleEditorRangeState.Unclosed, 0, 0, Nothing)
                Return New StyleEditorRange(StyleEditorRangeState.None, 0, 0, Nothing)
            End If
            If begins.Count <> 1 OrElse ends.Count <> 1 OrElse ends(0).Item1 <= begins(0).Item1 Then
                Return New StyleEditorRange(StyleEditorRangeState.Broken, 0, 0, Nothing)
            End If
            Dim start As Integer = begins(0).Item1
            If IsOpen(css, start) Then Return New StyleEditorRange(StyleEditorRangeState.Unclosed, 0, 0, Nothing)
            Dim finish As Integer = ends(0).Item1 + ends(0).Item2
            Return New StyleEditorRange(StyleEditorRangeState.Found, start, finish - start, css.Substring(start, finish - start))
        End Function

        ''' <summary>text の 1 行目（最初の改行の前まで）。</summary>
        Private Shared Function FirstLine(text As String) As String
            Dim newline As Integer = text.IndexOfAny({ChrW(13), ChrW(10)})
            Return If(newline < 0, text, text.Substring(0, newline))
        End Function

        ''' <summary>css の limit より前で、コメントか <c>{</c> が閉じていないか。</summary>
        Private Shared Function IsOpen(css As String, limit As Integer) As Boolean
            Dim open As Tuple(Of Boolean, Integer) = OpenState(css, limit)
            Return open.Item1 OrElse open.Item2 > 0
        End Function

        ''' <summary>
        ''' css の limit より前の、閉じていないコメントがあるか（Item1）と、<c>}</c> で閉じていない <c>{</c> の数（Item2）。文字列・<c>url()</c> の中は数えない。
        ''' 余分な <c>}</c> は数えない。
        ''' </summary>
        Private Shared Function OpenState(css As String, limit As Integer) As Tuple(Of Boolean, Integer)
            Dim depth As Integer = 0
            Dim index As Integer = 0
            While index < limit
                Dim c As Char = css(index)
                If c = "/"c AndAlso index + 1 < css.Length AndAlso css(index + 1) = "*"c Then
                    Dim close As Integer = css.IndexOf("*/", index + 2, StringComparison.Ordinal)
                    If close < 0 Then Return Tuple.Create(True, depth)
                    index = close + 2
                ElseIf c = """"c OrElse c = "'"c Then
                    index = SkipString(css, index)
                ElseIf (c = "u"c OrElse c = "U"c) AndAlso IsUrlStart(css, index) Then
                    index = SkipUrl(css, index)
                Else
                    If c = "{"c Then depth += 1
                    If c = "}"c Then depth = Math.Max(0, depth - 1)
                    index += 1
                End If
            End While
            Return Tuple.Create(False, depth)
        End Function

        ''' <summary>css の終わりで閉じていないコメントと <c>{</c> を閉じる文字（閉じていれば空）。見本で、保存できない CSS の後ろに範囲を足すときに使う。</summary>
        Private Shared Function Closers(css As String) As String
            Dim open As Tuple(Of Boolean, Integer) = OpenState(css, css.Length)
            Return If(open.Item1, " */", "") & New String("}"c, open.Item2)
        End Function

        ''' <summary>css のコメント（始まりの位置と長さ）。文字列（引用符）と <c>url(</c> の中は飛ばす。</summary>
        Private Shared Iterator Function Comments(css As String) As IEnumerable(Of Tuple(Of Integer, Integer))
            Dim index As Integer = 0
            While index < css.Length
                Dim c As Char = css(index)
                If c = "/"c AndAlso index + 1 < css.Length AndAlso css(index + 1) = "*"c Then
                    Dim close As Integer = css.IndexOf("*/", index + 2, StringComparison.Ordinal)
                    Dim finish As Integer = If(close < 0, css.Length, close + 2)
                    Yield Tuple.Create(index, finish - index)
                    index = finish
                ElseIf c = """"c OrElse c = "'"c Then
                    index = SkipString(css, index)
                ElseIf (c = "u"c OrElse c = "U"c) AndAlso IsUrlStart(css, index) Then
                    index = SkipUrl(css, index)
                Else
                    index += 1
                End If
            End While
        End Function

        ''' <summary>index の引用符で始まる文字列の後ろ（閉じていなければ行の終わり・文字の終わり）。</summary>
        Private Shared Function SkipString(css As String, index As Integer) As Integer
            Dim quote As Char = css(index)
            Dim position As Integer = index + 1
            While position < css.Length
                Dim c As Char = css(position)
                If c = "\"c Then
                    position += 2
                    Continue While
                End If
                If c = quote Then Return position + 1
                If c = ChrW(10) OrElse c = ChrW(13) Then Return position
                position += 1
            End While
            Return css.Length
        End Function

        ''' <summary>index から <c>url(</c> が始まるか（前が名前の文字でない）。</summary>
        Private Shared Function IsUrlStart(css As String, index As Integer) As Boolean
            If index + 4 > css.Length OrElse Not String.Equals(css.Substring(index, 4), "url(", StringComparison.OrdinalIgnoreCase) Then Return False
            Return index = 0 OrElse Not (Char.IsLetterOrDigit(css(index - 1)) OrElse css(index - 1) = "-"c OrElse css(index - 1) = "_"c)
        End Function

        ''' <summary><c>url(</c> の後ろの、閉じ括弧の後ろ（引用符の文字列は飛ばす）。</summary>
        Private Shared Function SkipUrl(css As String, index As Integer) As Integer
            Dim position As Integer = index + 4
            While position < css.Length
                Dim c As Char = css(position)
                If c = """"c OrElse c = "'"c Then
                    position = SkipString(css, position)
                    Continue While
                End If
                If c = "\"c Then
                    position += 2
                    Continue While
                End If
                If c = ")"c Then Return position + 1
                position += 1
            End While
            Return css.Length
        End Function

        ' ---- 範囲を読む ----

        ''' <summary>css の範囲を探して、値を読む（範囲がない・印が壊れている・閉じていないときは空の値）。</summary>
        Public Shared Function Read(css As String) As StyleEditorRead
            Dim range As StyleEditorRange = FindRange(css)
            Dim values As New StyleEditorValues()
            If range.State <> StyleEditorRangeState.Found Then Return New StyleEditorRead(range, values, 0)
            Dim inner As String = StripComments(range.Text)
            Dim reader As New BlockReader(inner, values)
            reader.ReadTop()
            Return New StyleEditorRead(range, values, reader.Unhandled)
        End Function

        ''' <summary>コメントを空白 1 つに替える（文字列・<c>url()</c> の中は残す）。</summary>
        Private Shared Function StripComments(css As String) As String
            Dim builder As New StringBuilder(css.Length)
            Dim last As Integer = 0
            For Each comment As Tuple(Of Integer, Integer) In Comments(css)
                builder.Append(css, last, comment.Item1 - last).Append(" "c)
                last = comment.Item1 + comment.Item2
            Next
            builder.Append(css, last, css.Length - last)
            Return builder.ToString()
        End Function

        ''' <summary>（配色、セレクタ、性質）から、項目と、値を読む性質か（False なら組のもう片方）を引く表。</summary>
        Private Shared ReadOnly _index As Dictionary(Of String, Tuple(Of StyleEditorItem, Boolean)) = BuildIndex()

        Private Shared Function BuildIndex() As Dictionary(Of String, Tuple(Of StyleEditorItem, Boolean))
            Dim index As New Dictionary(Of String, Tuple(Of StyleEditorItem, Boolean))(StringComparer.Ordinal)
            For Each item As StyleEditorItem In StyleEditorCatalog.AllItems()
                For Each owned As KeyValuePair(Of String, Boolean) In item.OwnedProperties()
                    Dim key As String = IndexKey(item.Scheme, NormalizeSelector(item.Selector), owned.Key)
                    If index.ContainsKey(key) Then Throw New InvalidOperationException("項目の性質が重なっています: " & key)
                    index.Add(key, Tuple.Create(item, owned.Value))
                Next
            Next
            Return index
        End Function

        Private Shared Function IndexKey(scheme As StyleColorScheme, selector As String, [property] As String) As String
            Return CInt(scheme).ToString(Globalization.CultureInfo.InvariantCulture) & "|" & selector & "|" & [property]
        End Function

        ''' <summary>
        ''' セレクタをそろえる（並びは「, 」で区切り、連なった空白を 1 つにし、<c>&gt;</c>・<c>+</c>・<c>~</c> の前後に空白を 1 つ置き、括弧の内側の空白を除く）。
        ''' </summary>
        Friend Shared Function NormalizeSelector(selector As String) As String
            Dim parts As New List(Of String)()
            For Each part As String In SplitTopLevel(selector, ","c)
                Dim builder As New StringBuilder()
                Dim depth As Integer = 0
                For Each c As Char In part.Trim()
                    If c = "("c Then depth += 1
                    If c = ")"c Then depth = Math.Max(0, depth - 1)
                    If depth = 0 AndAlso (c = ">"c OrElse c = "+"c OrElse c = "~"c) Then
                        TrimEndSpace(builder)
                        builder.Append(" "c).Append(c).Append(" "c)
                    ElseIf Char.IsWhiteSpace(c) Then
                        If depth > 0 Then Continue For
                        If builder.Length > 0 AndAlso builder(builder.Length - 1) <> " "c Then builder.Append(" "c)
                    Else
                        builder.Append(c)
                    End If
                Next
                Dim normalized As String = builder.ToString().Trim()
                If normalized.Length > 0 Then parts.Add(normalized)
            Next
            Return String.Join(", ", parts)
        End Function

        Private Shared Sub TrimEndSpace(builder As StringBuilder)
            While builder.Length > 0 AndAlso builder(builder.Length - 1) = " "c
                builder.Length -= 1
            End While
        End Sub

        ''' <summary>text を、括弧・引用符の外の separator で分ける。</summary>
        Private Shared Function SplitTopLevel(text As String, separator As Char) As List(Of String)
            Dim result As New List(Of String)()
            Dim depth As Integer = 0
            Dim quote As Char = NoChar
            Dim start As Integer = 0
            Dim index As Integer = 0
            While index < text.Length
                Dim c As Char = text(index)
                If quote <> NoChar Then
                    If c = "\"c Then
                        index += 2
                        Continue While
                    End If
                    If c = quote Then quote = NoChar
                ElseIf c = """"c OrElse c = "'"c Then
                    quote = c
                ElseIf c = "("c Then
                    depth += 1
                ElseIf c = ")"c Then
                    depth = Math.Max(0, depth - 1)
                ElseIf c = separator AndAlso depth = 0 Then
                    result.Add(text.Substring(start, index - start))
                    start = index + 1
                End If
                index += 1
            End While
            result.Add(text.Substring(Math.Min(start, text.Length)))
            Return result
        End Function

        ''' <summary>範囲の中（コメントを除いたもの）を読む。規則と配色の @media だけを受け、ほかは扱えない記述として数える。</summary>
        Private NotInheritable Class BlockReader

            Private ReadOnly _text As String
            Private ReadOnly _values As StyleEditorValues
            Private _position As Integer

            Friend Sub New(text As String, values As StyleEditorValues)
                _text = text
                _values = values
            End Sub

            ''' <summary>扱えない記述の数。</summary>
            Friend Property Unhandled As Integer

            ''' <summary>いちばん外を読む。</summary>
            Friend Sub ReadTop()
                ReadRules(StyleColorScheme.None, False)
            End Sub

            ''' <summary>規則を読む（inMedia なら、閉じ括弧で戻る）。</summary>
            Private Sub ReadRules(scheme As StyleColorScheme, inMedia As Boolean)
                Do
                    SkipSpace()
                    If _position >= _text.Length Then
                        If inMedia Then Unhandled += 1
                        Return
                    End If
                    Dim c As Char = _text(_position)
                    If c = "}"c Then
                        _position += 1
                        If inMedia Then Return
                        Unhandled += 1
                        Continue Do
                    End If
                    If c = ";"c Then
                        _position += 1
                        Continue Do
                    End If
                    ' セレクタか @ 規則の頭（{ か ; まで。引用符・括弧の中は見ない）
                    Dim headStart As Integer = _position
                    Dim terminator As Char = ScanHead()
                    Dim head As String = _text.Substring(headStart, _position - headStart).Trim()
                    If terminator = NoChar Then
                        ' 閉じていない（壊れた規則）
                        Unhandled += 1
                        Return
                    End If
                    If terminator = "}"c Then
                        ' { のない文字（壊れた規則。1 つと数える）。@media の中なら、} はその @media を閉じるものなので次に読む。いちばん外なら、
                        ' } もこの壊れた規則の一部として読み飛ばす（余った } として、もう 1 つ数えない）
                        Unhandled += 1
                        If Not inMedia Then _position += 1
                        Continue Do
                    End If
                    _position += 1
                    If terminator = ";"c Then
                        ' @import など
                        Unhandled += 1
                        Continue Do
                    End If
                    If head.StartsWith("@", StringComparison.Ordinal) Then
                        Dim media As StyleColorScheme? = MediaScheme(head)
                        If media.HasValue AndAlso Not inMedia Then
                            ReadRules(media.Value, True)
                        Else
                            Unhandled += 1
                            SkipBlock()
                        End If
                        Continue Do
                    End If
                    ReadDeclarations(scheme, NormalizeSelector(head))
                Loop
            End Sub

            ''' <summary>{ か ; か } の前まで進み、見つけたものを返す（括弧・引用符の中は見ない）。見つからなければ <see cref="NoChar"/>。</summary>
            Private Function ScanHead() As Char
                Dim depth As Integer = 0
                While _position < _text.Length
                    Dim c As Char = _text(_position)
                    If c = """"c OrElse c = "'"c Then
                        _position = SkipString(_text, _position)
                        Continue While
                    End If
                    If c = "("c Then depth += 1
                    If c = ")"c Then depth = Math.Max(0, depth - 1)
                    If depth = 0 AndAlso (c = "{"c OrElse c = ";"c OrElse c = "}"c) Then Return c
                    _position += 1
                End While
                Return NoChar
            End Function

            ''' <summary>{ の中を、対応する } の後ろまで飛ばす。</summary>
            Private Sub SkipBlock()
                Dim depth As Integer = 1
                While _position < _text.Length
                    Dim c As Char = _text(_position)
                    If c = """"c OrElse c = "'"c Then
                        _position = SkipString(_text, _position)
                        Continue While
                    End If
                    _position += 1
                    If c = "{"c Then depth += 1
                    If c = "}"c Then
                        depth -= 1
                        If depth = 0 Then Return
                    End If
                End While
            End Sub

            ''' <summary>規則の中の宣言を読む（{ の後ろから、対応する } の後ろまで）。入れ子の { } は扱えない記述として飛ばす。</summary>
            Private Sub ReadDeclarations(scheme As StyleColorScheme, selector As String)
                Dim depth As Integer = 0
                Dim builder As New StringBuilder()
                While _position < _text.Length
                    Dim c As Char = _text(_position)
                    If c = """"c OrElse c = "'"c Then
                        Dim finish As Integer = SkipString(_text, _position)
                        builder.Append(_text, _position, finish - _position)
                        _position = finish
                        Continue While
                    End If
                    If c = "("c Then depth += 1
                    If c = ")"c Then depth = Math.Max(0, depth - 1)
                    If depth = 0 AndAlso c = "{"c Then
                        ' 入れ子の規則（扱えない）。直前の ; の後ろ（入れ子のセレクタ）は宣言に入れない
                        builder.Length = builder.ToString().LastIndexOf(";"c) + 1
                        _position += 1
                        SkipBlock()
                        Unhandled += 1
                        Continue While
                    End If
                    If depth = 0 AndAlso c = "}"c Then
                        _position += 1
                        ReadDeclarationList(scheme, selector, builder.ToString())
                        Return
                    End If
                    builder.Append(c)
                    _position += 1
                End While
                ' 閉じていない規則
                Unhandled += 1
            End Sub

            Private Sub ReadDeclarationList(scheme As StyleColorScheme, selector As String, text As String)
                For Each declaration As String In SplitTopLevel(text, ";"c)
                    Dim trimmed As String = declaration.Trim()
                    If trimmed.Length = 0 Then Continue For
                    Dim colon As Integer = trimmed.IndexOf(":"c)
                    If colon <= 0 Then
                        Unhandled += 1
                        Continue For
                    End If
                    Dim name As String = trimmed.Substring(0, colon).Trim().ToLowerInvariant()
                    Dim value As String = trimmed.Substring(colon + 1).Trim()
                    If IsImportant(value) Then
                        Unhandled += 1
                        Continue For
                    End If
                    Dim found As Tuple(Of StyleEditorItem, Boolean) = Nothing
                    If Not _index.TryGetValue(IndexKey(scheme, selector, name), found) Then
                        Unhandled += 1
                        Continue For
                    End If
                    If Not found.Item2 Then Continue For
                    Dim read As Object = found.Item1.ReadValue(name, value)
                    If read Is Nothing Then
                        Unhandled += 1
                        Continue For
                    End If
                    _values.SetRaw(found.Item1, read)
                Next
            End Sub

            Private Shared Function IsImportant(value As String) As Boolean
                Dim bang As Integer = value.LastIndexOf("!"c)
                If bang < 0 Then Return False
                Return String.Equals(value.Substring(bang + 1).Trim(), "important", StringComparison.OrdinalIgnoreCase)
            End Function

            ''' <summary>@media の頭が配色の条件なら、その配色（ほかは Nothing）。</summary>
            Private Shared Function MediaScheme(head As String) As StyleColorScheme?
                Dim builder As New StringBuilder()
                For Each c As Char In head.ToLowerInvariant()
                    If Char.IsWhiteSpace(c) Then
                        If builder.Length > 0 AndAlso builder(builder.Length - 1) <> " "c Then builder.Append(" "c)
                    Else
                        builder.Append(c)
                    End If
                Next
                Dim normalized As String = builder.ToString().Replace("( ", "(").Replace(" )", ")").Replace(" :", ":").Replace(": ", ":").Trim()
                If normalized = LightMedia Then Return StyleColorScheme.Light
                If normalized = DarkMedia Then Return StyleColorScheme.Dark
                Return Nothing
            End Function

            Private Sub SkipSpace()
                While _position < _text.Length AndAlso Char.IsWhiteSpace(_text(_position))
                    _position += 1
                End While
            End Sub

        End Class

        ' ---- 範囲を作る ----

        ''' <summary>
        ''' values から範囲の文字を作る（始めの印のコメントの <c>/*</c> から、終わりの印のコメントの <c>*/</c> まで。最後の改行は付けない）。改行は newline。
        ''' 配色を持たない項目の規則、ライトの <c>@media</c>、ダークの <c>@media</c> の順に、部位の順に書く（値のない部位・配色は書かない）。
        ''' </summary>
        Public Shared Function Block(values As StyleEditorValues, newline As String) As String
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            If newline <> vbCrLf AndAlso newline <> vbLf Then Throw New ArgumentException("改行は CRLF か LF です。", NameOf(newline))
            Dim lines As New List(Of String)()
            lines.Add("/* ==== スタイルエディタの範囲: ここから（" & BeginToken & "） ====")
            lines.Add("   この範囲は、MarkdownExplorer のスタイルエディタが保存のたびに書き直します（範囲の中に手で書いたもののうち、")
            lines.Add("   スタイルエディタで扱えない記述は消えます）。手で書く CSS は、この範囲の外に書いてください。範囲より前に書いた規則は、")
            lines.Add("   同じ強さなら範囲の規則に負けます（範囲より後ろに書いた規則が勝ちます）。 */")
            AppendRules(lines, values, StyleColorScheme.None, "")
            For Each scheme As StyleColorScheme In {StyleColorScheme.Light, StyleColorScheme.Dark}
                Dim rules As New List(Of String)()
                AppendRules(rules, values, scheme, "  ")
                If rules.Count = 0 Then Continue For
                lines.Add("@media (prefers-color-scheme: " & If(scheme = StyleColorScheme.Light, "light", "dark") & ") {")
                lines.AddRange(rules)
                lines.Add("}")
            Next
            lines.Add("/* ==== スタイルエディタの範囲: ここまで（" & EndToken & "） ==== */")
            Return String.Join(newline, lines)
        End Function

        ''' <summary>scheme の項目の規則を、部位ごとに（部位の名前のコメントを付けて）lines に足す。同じ部位の同じセレクタの宣言は、1 つの規則にまとめる。</summary>
        Private Shared Sub AppendRules(lines As List(Of String), values As StyleEditorValues, scheme As StyleColorScheme, indent As String)
            For Each part As StyleEditorPart In StyleEditorCatalog.Parts
                Dim selectors As New List(Of String)()
                Dim declarations As New Dictionary(Of String, List(Of KeyValuePair(Of String, String)))(StringComparer.Ordinal)
                For Each item As StyleEditorItem In part.Items
                    If item.Scheme <> scheme Then Continue For
                    Dim value As Object = values.RawValue(item)
                    If value Is Nothing Then Continue For
                    If Not declarations.ContainsKey(item.Selector) Then
                        selectors.Add(item.Selector)
                        declarations.Add(item.Selector, New List(Of KeyValuePair(Of String, String))())
                    End If
                    declarations(item.Selector).AddRange(item.Declarations(value))
                Next
                If selectors.Count = 0 Then Continue For
                lines.Add(indent & "/* " & part.Name & " */")
                For Each selector As String In selectors
                    Dim list As List(Of String) = SplitTopLevel(selector, ","c).Select(Function(one) one.Trim()).ToList()
                    For index As Integer = 0 To list.Count - 1
                        lines.Add(indent & list(index) & If(index < list.Count - 1, ",", " {"))
                    Next
                    For Each declaration As KeyValuePair(Of String, String) In declarations(selector)
                        lines.Add(indent & "  " & declaration.Key & ": " & declaration.Value & ";")
                    Next
                    lines.Add(indent & "}")
                Next
            Next
        End Sub

        ' ---- ファイルの中で差し替える ----

        ''' <summary>css の改行（最初に現れる改行の形。CRLF か LF。改行がなければ CRLF。02 §7.7 の保存と同じ）。</summary>
        Public Shared Function NewlineOf(css As String) As String
            If css Is Nothing Then Throw New ArgumentNullException(NameOf(css))
            Dim lf As Integer = css.IndexOf(ChrW(10))
            If lf > 0 AndAlso css(lf - 1) = ChrW(13) Then Return vbCrLf
            If lf >= 0 Then Return vbLf
            Return vbCrLf
        End Function

        ''' <summary>
        ''' css の範囲を values で書き直したファイルの文字（02 §7.8.1 の「保存」）。範囲があれば、その位置で差し替える（範囲の外は変えない）。範囲がなければ
        ''' 終わりに足す（前に空行を 1 つ置き、最後に改行を付ける）。値がなく範囲もなければ、css をそのまま返す。印が壊れている・範囲の前でコメントか
        ''' <c>{</c> が閉じていなければ <see cref="InvalidOperationException"/>。
        ''' </summary>
        Public Shared Function Apply(css As String, values As StyleEditorValues) As String
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            Dim range As StyleEditorRange = FindRange(css)
            Select Case range.State
                Case StyleEditorRangeState.Broken
                    Throw New InvalidOperationException("スタイルエディタの範囲の印が壊れています。")
                Case StyleEditorRangeState.Unclosed
                    Throw New InvalidOperationException("スタイルエディタの範囲の前で、コメントか { が閉じていません。")
                Case StyleEditorRangeState.Found
                    Dim newline As String = NewlineOf(css)
                    Return css.Substring(0, range.Start) & Block(values, newline) & css.Substring(range.Start + range.Length)
                Case Else
                    If values.Count = 0 Then Return css
                    Return Append(css, values)
            End Select
        End Function

        ''' <summary>
        ''' 見本に当てる CSS（02 §7.8.1 の「見本」）。<see cref="Apply"/> と同じだが、印が壊れている・閉じていないときは、css の終わりで閉じていない
        ''' コメントと <c>{</c> を閉じ、その後ろに範囲を足したもの（保存はできないが、値の見え方は見せる）。
        ''' </summary>
        Public Shared Function Preview(css As String, values As StyleEditorValues) As String
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            Select Case FindRange(css).State
                Case StyleEditorRangeState.Broken, StyleEditorRangeState.Unclosed
                    Dim closers As String = StyleEditorSheet.Closers(css)
                    If closers.Length = 0 Then Return Append(css, values)
                    Dim separator As String = If(css.EndsWith(vbLf, StringComparison.Ordinal), "", NewlineOf(css))
                    Return Append(css & separator & closers, values)
                Case Else
                    Return Apply(css, values)
            End Select
        End Function

        Private Shared Function Append(css As String, values As StyleEditorValues) As String
            Dim newline As String = NewlineOf(css)
            Dim builder As New StringBuilder(css)
            If css.Length > 0 Then
                If Not css.EndsWith(vbLf, StringComparison.Ordinal) Then builder.Append(newline)
                builder.Append(newline)
            End If
            builder.Append(Block(values, newline)).Append(newline)
            Return builder.ToString()
        End Function

    End Class

End Namespace
