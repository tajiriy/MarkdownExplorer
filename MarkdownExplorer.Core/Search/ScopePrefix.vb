Namespace Search

    ''' <summary>
    ''' クエリの先頭の <c>./</c>（02 §3.4、M4-05）。そのクエリだけ、範囲を「このフォルダ直下」にする印。<c>.</c> と <c>/</c>・<c>\</c> は全角
    ''' （<c>．</c>・<c>／</c>・<c>＼</c>）でもよい。前の空白（全角の空白も）と、印の後の空白は無視する。クエリの解析（<see cref="SearchQuery.Parse"/>・
    ''' 本文のクエリ）より先に外すので、モード・正規表現・フルパスのボタンによらない。引用符の中・<c>!</c> の後は、先頭ではないので働かない。
    ''' </summary>
    Public NotInheritable Class ScopePrefix

        Private Sub New()
        End Sub

        ''' <summary>text が先頭の <c>./</c> で始まるなら True を返し、rest に印と前後の空白を除いた残りを入れる。始まらなければ False（rest は text のまま）。</summary>
        Public Shared Function TryStrip(text As String, ByRef rest As String) As Boolean
            rest = text
            If String.IsNullOrEmpty(text) Then Return False
            Dim position As Integer = 0
            While position < text.Length AndAlso IsSpace(text(position))
                position += 1
            End While
            ' 印の 2 文字（. と区切り）がなければ、印ではない
            If position + 2 > text.Length Then Return False
            If Not IsDot(text(position)) OrElse Not IsSeparator(text(position + 1)) Then Return False
            position += 2
            While position < text.Length AndAlso IsSpace(text(position))
                position += 1
            End While
            rest = text.Substring(position)
            Return True
        End Function

        ''' <summary>text が先頭の <c>./</c> で始まるか。</summary>
        Public Shared Function HasPrefix(text As String) As Boolean
            Dim rest As String = Nothing
            Return TryStrip(text, rest)
        End Function

        Private Shared Function IsSpace(c As Char) As Boolean
            Return c = " "c OrElse c = ChrW(&H3000) OrElse c = ChrW(9)
        End Function

        Private Shared Function IsDot(c As Char) As Boolean
            Return c = "."c OrElse c = "．"c
        End Function

        Private Shared Function IsSeparator(c As Char) As Boolean
            Return c = "/"c OrElse c = "\"c OrElse c = "／"c OrElse c = "＼"c
        End Function

    End Class

End Namespace
