Namespace Documents

    ''' <summary>
    ''' アプリが意味を持たせている class の一覧（M4-287。S-14）。<c>class="warmup"</c>・<c>edit-source-hidden</c>・<c>math-pending</c> で中を見えなくできるため、
    ''' 文書に書かれた class からは、サニタイズが解析した DOM の上で除く（<see cref="ContentSanitizer"/>）。ページ（app.js）が表示の後に付けるものなので、
    ''' サニタイズの時点の HTML に、アプリが作ったものとして存在するのは、簡易編集の描き方が付ける <c>edit-run</c>・<c>edit-run-cell</c>・<c>edit-break</c>
    ''' だけ（目印の属性が編集の token で始まるときに限って残す）。
    ''' </summary>
    Friend NotInheritable Class ReservedClasses

        Private Sub New()
        End Sub

        ''' <summary>アプリが意味を持たせている class か（<c>edit-</c> で始まるもの、ページ・変換が付けるもの）。</summary>
        Friend Shared Function IsReserved(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return False
            If name.StartsWith("edit-", StringComparison.OrdinalIgnoreCase) Then Return True
            Select Case name.ToLowerInvariant()
                Case "warmup", "math-pending", "print-split", "find-hit", "mermaid-diagram", "code-block"
                    Return True
                Case Else
                    Return False
            End Select
        End Function

    End Class

End Namespace
