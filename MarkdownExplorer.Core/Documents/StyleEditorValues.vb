Imports System.Globalization
Imports System.Text
Imports MarkdownExplorer.Core.Viewer

Namespace Documents

    ''' <summary>スタイルエディタ（02 §7.8.1。M4-138）の色の項目の値。<see cref="A"/> は不透明度（255 で不透明）。</summary>
    Public Structure StyleColor
        Implements IEquatable(Of StyleColor)

        Public Sub New(r As Byte, g As Byte, b As Byte, Optional a As Byte = 255)
            Me.R = r
            Me.G = g
            Me.B = b
            Me.A = a
        End Sub

        Public ReadOnly Property R As Byte
        Public ReadOnly Property G As Byte
        Public ReadOnly Property B As Byte
        Public ReadOnly Property A As Byte

        Public Overloads Function Equals(other As StyleColor) As Boolean Implements IEquatable(Of StyleColor).Equals
            Return R = other.R AndAlso G = other.G AndAlso B = other.B AndAlso A = other.A
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            Return TypeOf obj Is StyleColor AndAlso Equals(DirectCast(obj, StyleColor))
        End Function

        Public Overrides Function GetHashCode() As Integer
            Return (CInt(R) << 24) Or (CInt(G) << 16) Or (CInt(B) << 8) Or CInt(A)
        End Function

        ''' <summary>CSS の値（不透明なら <c>#rrggbb</c>、透明度があれば <c>rgba(r, g, b, a)</c>。a は小数 2 桁まで）。</summary>
        Public Overrides Function ToString() As String
            Return StyleValueText.FormatColor(Me)
        End Function

    End Structure

    ''' <summary>
    ''' スタイルエディタの値と CSS の値の文字の行き来（02 §7.8.1・04 §7.5。M4-138）。数は不変カルチャで書き、小数は決まった桁まで（末尾の 0 は書かない）。
    ''' 読むときは、書く形と、手で書きそうな近い形（<c>#rgb</c>・<c>rgb()</c>・単位のない 0 など）を受ける。
    ''' </summary>
    Public NotInheritable Class StyleValueText

        Private Sub New()
        End Sub

        ''' <summary>透明（<c>transparent</c>。黒の透明度 0）。</summary>
        Public Shared ReadOnly Transparent As New StyleColor(0, 0, 0, 0)

        ''' <summary>数を書く（places 桁で丸める。末尾の 0 と小数点は書かない）。</summary>
        Public Shared Function FormatNumber(value As Decimal, places As Integer) As String
            Dim rounded As Decimal = Decimal.Round(value, places, MidpointRounding.AwayFromZero)
            Return rounded.ToString(If(places <= 0, "0", "0." & New String("#"c, places)), CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' 単位の付いた数を読む（unit が空なら単位なし）。単位のない 0 は、どの単位でも受ける。読めなければ Nothing。指数・<c>+</c> の符号は受けない。
        ''' </summary>
        Public Shared Function ParseNumber(text As String, unit As String) As Decimal?
            Dim value As String = If(text, "").Trim()
            Dim number As String = value
            If unit.Length > 0 AndAlso value.EndsWith(unit, StringComparison.OrdinalIgnoreCase) Then number = value.Substring(0, value.Length - unit.Length)
            Dim parsed As Decimal
            If number.Length = 0 OrElse Not Decimal.TryParse(number, NumberStyles.AllowDecimalPoint Or NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, parsed) Then Return Nothing
            If number.StartsWith("+", StringComparison.Ordinal) Then Return Nothing
            ' 単位を省けるのは 0 だけ（単位なしの項目は別）
            If unit.Length > 0 AndAlso number.Length = value.Length AndAlso parsed <> 0D Then Return Nothing
            Return parsed
        End Function

        ''' <summary>
        ''' 全角の英数字・記号（U+FF01〜U+FF5E）と全角の空白を半角に、マイナス記号（U+2212）を <c>-</c> にする（画面で打った値を読む前。
        ''' 02 §7.8.1 の「値」。M4-140）。
        ''' </summary>
        Public Shared Function ToHalfWidth(text As String) As String
            If text Is Nothing Then Return ""
            Dim chars As Char() = text.ToCharArray()
            For index As Integer = 0 To chars.Length - 1
                Dim code As Integer = AscW(chars(index))
                If code >= &HFF01 AndAlso code <= &HFF5E Then
                    chars(index) = ChrW(code - &HFF01 + &H21)
                ElseIf code = &H3000 Then
                    chars(index) = " "c
                ElseIf code = &H2212 Then
                    chars(index) = "-"c
                End If
            Next
            Return New String(chars)
        End Function

        ''' <summary>
        ''' 画面で打った数を読む（02 §7.8.1 の「値」。M4-140）。全角は半角にし、後ろの単位 unit（大文字小文字を区別しない）は省いてよい。空・数でない・
        ''' 指数・<c>+</c> の符号・ほかの単位は Nothing。範囲に収めるのは値の側（<see cref="StyleEditorValues.SetNumber"/>）。
        ''' </summary>
        Public Shared Function ParseTypedNumber(text As String, unit As String) As Decimal?
            Dim value As String = ToHalfWidth(text).Trim()
            If unit IsNot Nothing AndAlso unit.Length > 0 AndAlso value.EndsWith(unit, StringComparison.OrdinalIgnoreCase) Then
                value = value.Substring(0, value.Length - unit.Length).TrimEnd()
            End If
            Dim parsed As Decimal
            If value.Length = 0 OrElse value.StartsWith("+", StringComparison.Ordinal) OrElse
                Not Decimal.TryParse(value, NumberStyles.AllowDecimalPoint Or NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, parsed) Then
                Return Nothing
            End If
            Return parsed
        End Function

        ''' <summary>色を書く（不透明なら <c>#rrggbb</c>〔小文字〕、透明度があれば <c>rgba(r, g, b, a)</c>）。</summary>
        Public Shared Function FormatColor(color As StyleColor) As String
            If color.Equals(Transparent) Then Return "transparent"
            If color.A = 255 Then
                Return "#" & color.R.ToString("x2", CultureInfo.InvariantCulture) & color.G.ToString("x2", CultureInfo.InvariantCulture) &
                    color.B.ToString("x2", CultureInfo.InvariantCulture)
            End If
            Return "rgba(" & color.R.ToString(CultureInfo.InvariantCulture) & ", " & color.G.ToString(CultureInfo.InvariantCulture) & ", " &
                color.B.ToString(CultureInfo.InvariantCulture) & ", " & FormatNumber(CDec(color.A) / 255D, 2) & ")"
        End Function

        ''' <summary>
        ''' 色を読む（<c>#rgb</c>・<c>#rrggbb</c>・<c>#rrggbbaa</c>・<c>rgb(r, g, b)</c>・<c>rgba(r, g, b, a)</c>・<c>transparent</c>。r・g・b は 0〜255 の整数、a は 0〜1 の数）。
        ''' 色の名前（<c>red</c> など）・<c>hsl()</c> は読まない。
        ''' </summary>
        Public Shared Function TryParseColor(text As String, ByRef color As StyleColor) As Boolean
            color = Nothing
            Dim value As String = If(text, "").Trim().ToLowerInvariant()
            If value.StartsWith("#", StringComparison.Ordinal) Then Return TryParseHex(value.Substring(1), color)
            If value = "transparent" Then
                color = Transparent
                Return True
            End If
            Dim alpha As Boolean
            If value.StartsWith("rgba(", StringComparison.Ordinal) Then
                alpha = True
                value = value.Substring(5)
            ElseIf value.StartsWith("rgb(", StringComparison.Ordinal) Then
                alpha = False
                value = value.Substring(4)
            Else
                Return False
            End If
            If Not value.EndsWith(")", StringComparison.Ordinal) Then Return False
            Dim parts As String() = value.Substring(0, value.Length - 1).Split(","c)
            If parts.Length <> If(alpha, 4, 3) Then Return False
            Dim channels(2) As Byte
            For index As Integer = 0 To 2
                Dim channel As Integer
                If Not Integer.TryParse(parts(index).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, channel) OrElse channel > 255 Then Return False
                channels(index) = CByte(channel)
            Next
            Dim opacity As Byte = 255
            If alpha Then
                Dim a As Decimal? = ParseNumber(parts(3), "")
                If Not a.HasValue OrElse a.Value < 0D OrElse a.Value > 1D Then Return False
                opacity = CByte(Decimal.Round(a.Value * 255D, 0, MidpointRounding.AwayFromZero))
            End If
            color = New StyleColor(channels(0), channels(1), channels(2), opacity)
            Return True
        End Function

        Private Shared Function TryParseHex(digits As String, ByRef color As StyleColor) As Boolean
            If digits.Length <> 3 AndAlso digits.Length <> 6 AndAlso digits.Length <> 8 Then Return False
            For Each c As Char In digits
                If Not Uri.IsHexDigit(c) Then Return False
            Next
            If digits.Length = 3 Then
                digits = New String({digits(0), digits(0), digits(1), digits(1), digits(2), digits(2)})
            End If
            Dim r As Byte = Byte.Parse(digits.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            Dim g As Byte = Byte.Parse(digits.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            Dim b As Byte = Byte.Parse(digits.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            Dim a As Byte = If(digits.Length = 8, Byte.Parse(digits.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture), CByte(255))
            color = New StyleColor(r, g, b, a)
            Return True
        End Function

        ''' <summary>フォントの名前を、CSS の文字列として引用し、見つからないときの書体（generic。<c>sans-serif</c>・<c>monospace</c>）を後ろに付ける。</summary>
        Public Shared Function FormatFont(name As String, generic As String) As String
            Return """" & name.Replace("\", "\\").Replace("""", "\""") & """, " & generic
        End Function

        ''' <summary>
        ''' <c>font-family</c> の値の最初のフォントの名前を読む（引用符を外し、エスケープを戻す）。名前がビューワのフォントの欄の決まり（02 §10）に合わない・
        ''' 総称の書体（<c>sans-serif</c> など）だけなら Nothing。
        ''' </summary>
        Public Shared Function ParseFont(text As String) As String
            Dim value As String = If(text, "").Trim()
            If value.Length = 0 Then Return Nothing
            Dim name As String
            If value(0) = """"c OrElse value(0) = "'"c Then
                Dim quote As Char = value(0)
                Dim builder As New StringBuilder()
                Dim index As Integer = 1
                Dim closed As Boolean = False
                While index < value.Length
                    Dim c As Char = value(index)
                    If c = "\"c AndAlso index + 1 < value.Length Then
                        builder.Append(value(index + 1))
                        index += 2
                        Continue While
                    End If
                    If c = quote Then
                        closed = True
                        Exit While
                    End If
                    builder.Append(c)
                    index += 1
                End While
                If Not closed Then Return Nothing
                name = builder.ToString()
            Else
                Dim comma As Integer = value.IndexOf(","c)
                name = If(comma < 0, value, value.Substring(0, comma)).Trim()
                If IsGenericFamily(name) Then Return Nothing
            End If
            Dim problem As String = Nothing
            Dim validated As String = ViewerFont.ValidateFamily(name, problem)
            Return If(String.IsNullOrEmpty(validated), Nothing, validated)
        End Function

        Private Shared Function IsGenericFamily(name As String) As Boolean
            Select Case name.ToLowerInvariant()
                Case "serif", "sans-serif", "monospace", "cursive", "fantasy", "system-ui", "ui-monospace", "ui-sans-serif", "ui-serif", "inherit", "initial", "unset"
                    Return True
                Case Else
                    Return False
            End Select
        End Function

    End Class

    ''' <summary>
    ''' スタイルエディタの値（02 §7.8.1。M4-138）。項目（<see cref="StyleEditorItem"/>）ごとに、値があるもの（既定でないもの）だけを持つ。数は項目の範囲に収め、
    ''' 項目の桁で丸めて持つ。UI スレッドで使う（スレッドをまたいで共有しない）。
    ''' </summary>
    Public NotInheritable Class StyleEditorValues

        Private ReadOnly _values As New Dictionary(Of String, Object)(StringComparer.Ordinal)

        ''' <summary>値のある項目の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _values.Count
            End Get
        End Property

        ''' <summary>item に値があるか（既定でないか）。</summary>
        Public Function HasValue(item As StyleEditorItem) As Boolean
            If item Is Nothing Then Throw New ArgumentNullException(NameOf(item))
            Return _values.ContainsKey(item.Id)
        End Function

        ''' <summary>数の項目の値（既定なら Nothing）。</summary>
        Public Function GetNumber(item As StyleEditorItem) As Decimal?
            RequireNumber(item)
            Dim value As Object = Nothing
            If Not _values.TryGetValue(item.Id, value) Then Return Nothing
            Return DirectCast(value, Decimal)
        End Function

        ''' <summary>数の項目の値を入れる（Nothing なら既定に戻す）。項目の範囲に収め、項目の桁で丸める。</summary>
        Public Sub SetNumber(item As StyleEditorItem, value As Decimal?)
            RequireNumber(item)
            If Not value.HasValue Then
                _values.Remove(item.Id)
                Return
            End If
            _values(item.Id) = item.Normalize(value.Value)
        End Sub

        ''' <summary>色の項目の値（既定なら Nothing）。</summary>
        Public Function GetColor(item As StyleEditorItem) As StyleColor?
            Require(item, StyleItemKind.Color)
            Dim value As Object = Nothing
            If Not _values.TryGetValue(item.Id, value) Then Return Nothing
            Return DirectCast(value, StyleColor)
        End Function

        ''' <summary>色の項目の値を入れる（Nothing なら既定に戻す）。</summary>
        Public Sub SetColor(item As StyleEditorItem, value As StyleColor?)
            Require(item, StyleItemKind.Color)
            If value.HasValue Then
                _values(item.Id) = value.Value
            Else
                _values.Remove(item.Id)
            End If
        End Sub

        ''' <summary>フォント・選択肢の項目の値（フォントの名前・選択肢の <see cref="StyleEditorChoice.Key"/>。既定なら Nothing）。</summary>
        Public Function GetText(item As StyleEditorItem) As String
            RequireText(item)
            Dim value As Object = Nothing
            If Not _values.TryGetValue(item.Id, value) Then Return Nothing
            Return DirectCast(value, String)
        End Function

        ''' <summary>
        ''' フォント・選択肢の項目の値を入れる（Nothing・空白だけなら既定に戻す）。フォントは前後の空白を除き、ビューワのフォントの欄の決まり（02 §10）に
        ''' 合わなければ <see cref="ArgumentException"/>（わけはメッセージ）。選択肢は項目の選択肢の Key でなければ <see cref="ArgumentException"/>。
        ''' </summary>
        Public Sub SetText(item As StyleEditorItem, value As String)
            RequireText(item)
            If String.IsNullOrWhiteSpace(value) Then
                _values.Remove(item.Id)
                Return
            End If
            If item.Kind = StyleItemKind.Choice Then
                If item.FindChoice(value) Is Nothing Then Throw New ArgumentException("選択肢にない値です: " & value, NameOf(value))
                _values(item.Id) = item.FindChoice(value).Key
                Return
            End If
            Dim problem As String = Nothing
            Dim name As String = ViewerFont.ValidateFamily(value, problem)
            If problem IsNot Nothing Then Throw New ArgumentException(problem, NameOf(value))
            _values(item.Id) = name
        End Sub

        ''' <summary>item を既定に戻す。</summary>
        Public Sub Reset(item As StyleEditorItem)
            If item Is Nothing Then Throw New ArgumentNullException(NameOf(item))
            _values.Remove(item.Id)
        End Sub

        ''' <summary>値の写し。</summary>
        Public Function Clone() As StyleEditorValues
            Dim copy As New StyleEditorValues()
            For Each pair As KeyValuePair(Of String, Object) In _values
                copy._values.Add(pair.Key, pair.Value)
            Next
            Return copy
        End Function

        ''' <summary>item の値（型は項目の種類による。既定なら Nothing。CSS を作るときに使う）。</summary>
        Friend Function RawValue(item As StyleEditorItem) As Object
            Dim value As Object = Nothing
            Return If(_values.TryGetValue(item.Id, value), value, Nothing)
        End Function

        ''' <summary>item の値を、項目の種類に合った型で入れる（CSS を読んだとき）。</summary>
        Friend Sub SetRaw(item As StyleEditorItem, value As Object)
            Select Case item.Kind
                Case StyleItemKind.Color
                    SetColor(item, DirectCast(value, StyleColor))
                Case StyleItemKind.Font, StyleItemKind.MonospaceFont, StyleItemKind.Choice
                    SetText(item, DirectCast(value, String))
                Case Else
                    SetNumber(item, DirectCast(value, Decimal))
            End Select
        End Sub

        Private Shared Sub Require(item As StyleEditorItem, kind As StyleItemKind)
            If item Is Nothing Then Throw New ArgumentNullException(NameOf(item))
            If item.Kind <> kind Then Throw New ArgumentException("項目の種類が違います: " & item.Id, NameOf(item))
        End Sub

        Private Shared Sub RequireNumber(item As StyleEditorItem)
            If item Is Nothing Then Throw New ArgumentNullException(NameOf(item))
            If Not item.IsNumber Then Throw New ArgumentException("数の項目ではありません: " & item.Id, NameOf(item))
        End Sub

        Private Shared Sub RequireText(item As StyleEditorItem)
            If item Is Nothing Then Throw New ArgumentNullException(NameOf(item))
            If item.Kind <> StyleItemKind.Font AndAlso item.Kind <> StyleItemKind.MonospaceFont AndAlso item.Kind <> StyleItemKind.Choice Then
                Throw New ArgumentException("フォント・選択肢の項目ではありません: " & item.Id, NameOf(item))
            End If
        End Sub

    End Class

End Namespace
