Namespace Documents

    ''' <summary>
    ''' HTML の文字列の中のタグを、1 回の走査（入力の長さに比例する時間）で数える（M4-286。B-MD-01）。正規表現で数えると、閉じない <c>&lt;a &lt;a &lt;a …</c> を並べた
    ''' 1MB の入力で、長さの 2 乗の時間になった（変換は取り消せない）。目安で数える（HTML の解析ではない）。
    ''' </summary>
    Friend NotInheritable Class RawHtmlTags

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 開いたままとみなさない要素（<see cref="Result.Balance"/>）。中身を持たない要素（閉じタグを書かない）と、閉じタグを省ける要素（<c>p</c>・<c>li</c>・<c>td</c> など。
        ''' 後の要素で暗黙に閉じるので、閉じずに書いた文書でも、以降を区切れるように）。
        ''' </summary>
        Private Shared ReadOnly OptionalEnd As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "p", "li", "dt", "dd", "tr", "td", "th", "thead", "tbody", "tfoot", "option", "optgroup", "colgroup", "rb", "rt", "rp"}

        ''' <summary>中身を持たない要素。</summary>
        Private Shared ReadOnly VoidElements As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"}

        ''' <summary>1 回の走査の結果。</summary>
        Friend NotInheritable Class Result

            ''' <summary>開いたタグの数から閉じたタグの数を引いたもの（中身を持たない要素・閉じタグを省ける要素・自分で閉じたタグは数えない）。</summary>
            Friend Balance As Integer

            ''' <summary>
            ''' 入れ子の深さの最大（開いたタグを積み、閉じタグで、同じ名前の最も近い開いたタグまで閉じる。HTML の解析と同じく、段落の終わりで中の閉じ忘れの
            ''' 要素も閉じる。中身を持たない要素・自分で閉じたタグは積まない。<c>li</c>・<c>p</c> などは、同じ要素が続くと前のものを閉じる）。
            ''' </summary>
            Friend MaxDepth As Integer

        End Class

        ''' <summary>html のタグ（コメントを除く）を数える。</summary>
        Friend Shared Function Scan(html As String) As Result
            If html Is Nothing Then Throw New ArgumentNullException(NameOf(html))
            Dim result As New Result()
            Dim stack As New List(Of String)()
            Dim counts As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            Dim commentClosed As Boolean = True
            Dim position As Integer = 0
            Dim length As Integer = html.Length
            While position < length
                Dim start As Integer = html.IndexOf("<"c, position)
                If start < 0 Then Exit While
                If String.CompareOrdinal(html, start, "<!--", 0, 4) = 0 Then
                    ' コメント（閉じがなければ、ふつうの文字。閉じがないと分かったら、もう探さない）
                    Dim close As Integer = If(commentClosed, html.IndexOf("-->", start + 4, StringComparison.Ordinal), -1)
                    If close < 0 Then
                        commentClosed = False
                        position = start + 1
                    Else
                        position = close + 3
                    End If
                    Continue While
                End If
                Dim cursor As Integer = start + 1
                Dim closing As Boolean = cursor < length AndAlso html(cursor) = "/"c
                If closing Then cursor += 1
                If cursor >= length OrElse Not IsAsciiLetter(html(cursor)) Then
                    position = start + 1
                    Continue While
                End If
                Dim nameStart As Integer = cursor
                While cursor < length AndAlso (IsAsciiLetter(html(cursor)) OrElse (html(cursor) >= "0"c AndAlso html(cursor) <= "9"c) OrElse html(cursor) = "-"c)
                    cursor += 1
                End While
                Dim name As String = html.Substring(nameStart, cursor - nameStart)
                ' タグの終わり（">"。途中の "<" は属性の中の文字とみなす）。ないなら、これより後にタグはない
                Dim finish As Integer = html.IndexOf(">"c, cursor)
                If finish < 0 Then Exit While
                position = finish + 1
                Dim selfClosed As Boolean = html(finish - 1) = "/"c
                If VoidElements.Contains(name) OrElse selfClosed Then Continue While
                If Not OptionalEnd.Contains(name) Then result.Balance += If(closing, -1, 1)
                If closing Then
                    Dim open As Integer = 0
                    If counts.TryGetValue(name, open) AndAlso open > 0 Then
                        While stack.Count > 0
                            Dim top As String = stack(stack.Count - 1)
                            stack.RemoveAt(stack.Count - 1)
                            counts(top) -= 1
                            If String.Equals(top, name, StringComparison.OrdinalIgnoreCase) Then Exit While
                        End While
                    End If
                Else
                    If OptionalEnd.Contains(name) AndAlso stack.Count > 0 AndAlso String.Equals(stack(stack.Count - 1), name, StringComparison.OrdinalIgnoreCase) Then
                        stack.RemoveAt(stack.Count - 1)
                        counts(name) -= 1
                    End If
                    stack.Add(name)
                    Dim current As Integer = 0
                    counts.TryGetValue(name, current)
                    counts(name) = current + 1
                    If stack.Count > result.MaxDepth Then result.MaxDepth = stack.Count
                End If
            End While
            Return result
        End Function

        Private Shared Function IsAsciiLetter(c As Char) As Boolean
            Return (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c)
        End Function

    End Class

End Namespace
