Imports System.Text

Namespace Documents

    ''' <summary>
    ''' 文書の生の HTML（<c>HtmlBlock</c>・<c>HtmlInline</c>）から、アプリが意味を持たせている属性（<c>data-line</c>）と class を落とす（M4-287。S-14）。
    ''' <c>class="warmup"</c>・<c>edit-source-hidden</c>・<c>math-pending</c> で中を見えなくでき、<c>data-line</c> で外部エディタの行をずらせるため。
    ''' サニタイズは Markdig が作った要素と生の HTML を区別できないので、生の HTML の文字を描く段階（<see cref="MarkdownConverter"/> の描き手）で、
    ''' 開始タグの属性だけを HTML の字句の規則どおりに読んで取り除く（それ以外の文字は変えない）。
    ''' </summary>
    Friend NotInheritable Class RawHtmlAttributes

        Private Sub New()
        End Sub

        ''' <summary>生の HTML から落とす属性。</summary>
        Private Const SourceLine As String = "data-line"

        ''' <summary>アプリが意味を持たせている class か（<c>edit-</c> で始まるもの、ページ・変換が付けるもの）。</summary>
        Friend Shared Function IsReservedClass(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return False
            If name.StartsWith("edit-", StringComparison.OrdinalIgnoreCase) Then Return True
            Select Case name.ToLowerInvariant()
                Case "warmup", "math-pending", "print-split", "find-hit", "mermaid-diagram", "code-block"
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        ''' <summary>html の開始タグの <c>data-line</c> を除き、<c>class</c> からアプリの class を除く（空になれば属性ごと除く）。ほかの文字はそのまま。</summary>
        Friend Shared Function Clean(html As String) As String
            If html Is Nothing Then Throw New ArgumentNullException(NameOf(html))
            If html.IndexOf("<"c) < 0 Then Return html
            Dim output As StringBuilder = Nothing
            Dim copied As Integer = 0
            Dim length As Integer = html.Length
            Dim position As Integer = 0
            Dim commentOpen As Boolean = True
            While position < length
                Dim start As Integer = html.IndexOf("<"c, position)
                If start < 0 Then Exit While
                If String.CompareOrdinal(html, start, "<!--", 0, 4) = 0 Then
                    Dim close As Integer = If(commentOpen, html.IndexOf("-->", start + 4, StringComparison.Ordinal), -1)
                    If close < 0 Then
                        commentOpen = False
                        position = start + 1
                    Else
                        position = close + 3
                    End If
                    Continue While
                End If
                Dim cursor As Integer = start + 1
                If cursor >= length OrElse Not IsAsciiLetter(html(cursor)) Then
                    ' 閉じタグ・宣言・ただの "<" は、属性を持たない（閉じタグの属性は無視される）
                    position = start + 1
                    Continue While
                End If
                While cursor < length AndAlso Not IsSpace(html(cursor)) AndAlso html(cursor) <> "/"c AndAlso html(cursor) <> ">"c
                    cursor += 1
                End While
                ' 属性を読む
                While cursor < length
                    While cursor < length AndAlso (IsSpace(html(cursor)) OrElse html(cursor) = "/"c)
                        cursor += 1
                    End While
                    If cursor >= length OrElse html(cursor) = ">"c Then Exit While
                    Dim attributeStart As Integer = cursor
                    ' 名前（先頭の "=" は名前の一部。空白・"/"・">"・"=" まで）
                    cursor += 1
                    While cursor < length AndAlso Not IsSpace(html(cursor)) AndAlso html(cursor) <> "/"c AndAlso html(cursor) <> ">"c AndAlso html(cursor) <> "="c
                        cursor += 1
                    End While
                    Dim name As String = html.Substring(attributeStart, cursor - attributeStart)
                    Dim afterName As Integer = cursor
                    While afterName < length AndAlso IsSpace(html(afterName))
                        afterName += 1
                    End While
                    Dim valueStart As Integer = -1
                    Dim valueEnd As Integer = -1
                    Dim attributeEnd As Integer = cursor
                    If afterName < length AndAlso html(afterName) = "="c Then
                        cursor = afterName + 1
                        While cursor < length AndAlso IsSpace(html(cursor))
                            cursor += 1
                        End While
                        If cursor < length AndAlso (html(cursor) = """"c OrElse html(cursor) = "'"c) Then
                            Dim quote As Char = html(cursor)
                            Dim closeQuote As Integer = html.IndexOf(quote, cursor + 1)
                            If closeQuote < 0 Then closeQuote = length - 1
                            valueStart = cursor + 1
                            valueEnd = closeQuote
                            cursor = Math.Min(closeQuote + 1, length)
                        Else
                            valueStart = cursor
                            While cursor < length AndAlso Not IsSpace(html(cursor)) AndAlso html(cursor) <> ">"c
                                cursor += 1
                            End While
                            valueEnd = cursor
                        End If
                        attributeEnd = cursor
                    End If
                    Dim replacement As String = Nothing
                    Dim change As Boolean = False
                    If String.Equals(name, SourceLine, StringComparison.OrdinalIgnoreCase) Then
                        change = True
                    ElseIf String.Equals(name, "class", StringComparison.OrdinalIgnoreCase) AndAlso valueStart >= 0 Then
                        ' 値は属性値の実体参照を解いてから判定する（ブラウザも解く。&#119;armup は warmup）。書き直すときは、残すトークンを符号化して
                        ' 必ず二重引用符で包む（元が単一引用符・引用符なしでも、値が途中で閉じて属性を差し込めないように）
                        Dim kept As New List(Of String)()
                        Dim reserved As Boolean = False
                        For Each token As String In System.Net.WebUtility.HtmlDecode(html.Substring(valueStart, valueEnd - valueStart)).Split({" "c, ChrW(9), ChrW(10), ChrW(13), ChrW(12)}, StringSplitOptions.RemoveEmptyEntries)
                            If IsReservedClass(token) Then reserved = True Else kept.Add(token)
                        Next
                        If reserved Then
                            change = True
                            If kept.Count > 0 Then replacement = "class=""" & System.Net.WebUtility.HtmlEncode(String.Join(" ", kept)) & """"
                        End If
                    End If
                    If change Then
                        If output Is Nothing Then output = New StringBuilder(length)
                        ' 取り除くときは、前の空白も一緒に除く（<div class="x"> → <div>）
                        Dim removeFrom As Integer = attributeStart
                        If replacement Is Nothing Then
                            While removeFrom > copied AndAlso IsSpace(html(removeFrom - 1))
                                removeFrom -= 1
                            End While
                        End If
                        output.Append(html, copied, removeFrom - copied)
                        If replacement IsNot Nothing Then output.Append(replacement)
                        copied = attributeEnd
                    End If
                End While
                position = Math.Min(cursor + 1, length)
            End While
            If output Is Nothing Then Return html
            output.Append(html, copied, length - copied)
            Return output.ToString()
        End Function

        Private Shared Function IsSpace(c As Char) As Boolean
            Return c = " "c OrElse c = ChrW(9) OrElse c = ChrW(10) OrElse c = ChrW(13) OrElse c = ChrW(12)
        End Function

        Private Shared Function IsAsciiLetter(c As Char) As Boolean
            Return (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c)
        End Function

    End Class

End Namespace
