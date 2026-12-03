Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Documents

    ''' <summary>
    ''' プレビュー・ビューワのページ（<c>Assets/web/app.js</c>）とホストの間のメッセージ（JSON。04 §7、M2-19）。ホストからは <c>render</c>（本文の HTML）・
    ''' <c>notice</c>（知らせの文字）・<c>clear</c>、ページからは <c>ready</c>（準備ができた）・<c>csp</c>（CSP で止めたもの。M2-21）を送る。
    ''' </summary>
    Public NotInheritable Class PageMessages

        Private Sub New()
        End Sub

        ''' <summary>本文（サニタイズ済みの HTML）を出す。</summary>
        Public Shared Function Render(html As String) As String
            If html Is Nothing Then Throw New ArgumentNullException(NameOf(html))
            Return Serialize(New JObject From {{"type", "render"}, {"html", html}})
        End Function

        ''' <summary>表示できないときの知らせ（文字だけ。ページは HTML として解釈しない）を出す。</summary>
        Public Shared Function Notice(text As String) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Return Serialize(New JObject From {{"type", "notice"}, {"text", text}})
        End Function

        ''' <summary>何も出さない。</summary>
        Public Shared Function Clear() As String
            Return Serialize(New JObject From {{"type", "clear"}})
        End Function

        ''' <summary>ページからのメッセージの種類（<c>type</c>）。JSON のオブジェクトでない・種類がないときは Nothing。</summary>
        Public Shared Function KindOf(json As String) As String
            If String.IsNullOrWhiteSpace(json) Then Return Nothing
            Try
                Dim message As JObject = TryCast(JToken.Parse(json), JObject)
                If message Is Nothing Then Return Nothing
                Dim kind As JValue = TryCast(message("type"), JValue)
                If kind Is Nothing OrElse kind.Type <> JTokenType.String Then Return Nothing
                Return CStr(kind.Value)
            Catch ex As JsonException
                ' 形の崩れたメッセージ（ページは信頼しない。無視する）
                Return Nothing
            End Try
        End Function

        ''' <summary>CSP の違反の報告の、項目ごとの長さの上限（記録を読める長さに保つ）。</summary>
        Private Const MaxReportField As Integer = 200

        ''' <summary>
        ''' ページが受けた CSP の違反の報告（<c>csp</c>。04 §7。M2-21）を、記録に書く 1 行の文にする（止めた指令・止めたもの・起きた場所）。
        ''' 種類が違う・形が崩れているときは Nothing。ページは信頼しないので、項目は文字列（場所の行は数）だけを受け、長さを区切り、制御文字は空白にする。
        ''' </summary>
        Public Shared Function DescribeCspViolation(json As String) As String
            If KindOf(json) <> "csp" Then Return Nothing
            Dim message As JObject = DirectCast(JToken.Parse(json), JObject)
            Dim directive As String = TextField(message, "directive")
            Dim blocked As String = TextField(message, "blocked")
            Dim source As String = TextField(message, "source")
            Dim line As JValue = TryCast(message("line"), JValue)
            ' 行は Long に収まる正の数だけ（とても大きな数は BigInteger になる）
            If source.Length > 0 AndAlso line IsNot Nothing AndAlso TypeOf line.Value Is Long AndAlso DirectCast(line.Value, Long) > 0 Then
                source &= ":" & DirectCast(line.Value, Long).ToString(System.Globalization.CultureInfo.InvariantCulture)
            End If
            Return "指令 " & If(directive.Length > 0, directive, "(不明)") & "、止めたもの " & If(blocked.Length > 0, blocked, "(不明)") &
                If(source.Length > 0, "、場所 " & source, "")
        End Function

        ''' <summary>文字列の項目（ないとき・文字列でないときは空）。長さを区切り、制御文字は空白にする。</summary>
        Private Shared Function TextField(message As JObject, name As String) As String
            Dim value As JValue = TryCast(message(name), JValue)
            If value Is Nothing OrElse value.Type <> JTokenType.String Then Return ""
            Dim text As String = CStr(value.Value)
            If text.Length > MaxReportField Then text = text.Substring(0, MaxReportField) & "…"
            Dim chars As Char() = text.ToCharArray()
            For i As Integer = 0 To chars.Length - 1
                If Char.IsControl(chars(i)) Then chars(i) = " "c
            Next
            Return New String(chars).Trim()
        End Function

        Private Shared Function Serialize(message As JObject) As String
            Return message.ToString(Formatting.None)
        End Function

    End Class

End Namespace
