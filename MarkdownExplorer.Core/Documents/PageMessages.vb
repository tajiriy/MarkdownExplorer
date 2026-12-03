Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Documents

    ''' <summary>
    ''' プレビュー・ビューワのページ（<c>Assets/web/app.js</c>）とホストの間のメッセージ（JSON。04 §7、M2-19）。ホストからは <c>render</c>（本文の HTML）・
    ''' <c>notice</c>（知らせの文字）・<c>clear</c>、ページからは <c>ready</c>（準備ができた）を送る。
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

        Private Shared Function Serialize(message As JObject) As String
            Return message.ToString(Formatting.None)
        End Function

    End Class

End Namespace
