Namespace Settings

    ''' <summary>
    ''' 設定ファイルに名前で書かれた列挙の値の読み方（名前の前後の空白と大文字小文字は無視する。数字は受け付けない）。
    ''' 知らない名前（新しい版で足した値など）は読めなかったものとして扱う（呼び出し側が既定値にする。名前はそのまま書き戻される）。
    ''' </summary>
    Friend NotInheritable Class EnumNames

        Private Sub New()
        End Sub

        ''' <summary>名前を列挙の値に直す。空・知らない名前なら False（<paramref name="result"/> は既定値）。</summary>
        Public Shared Function TryParseName(Of T As Structure)(name As String, ByRef result As T) As Boolean
            result = Nothing
            If String.IsNullOrWhiteSpace(name) Then Return False
            For Each candidate As String In [Enum].GetNames(GetType(T))
                If String.Equals(candidate, name.Trim(), StringComparison.OrdinalIgnoreCase) Then
                    result = DirectCast([Enum].Parse(GetType(T), candidate), T)
                    Return True
                End If
            Next
            Return False
        End Function

        ''' <summary>名前を列挙の値に直す。空・知らない名前なら <paramref name="fallback"/>。</summary>
        Public Shared Function ParseName(Of T As Structure)(name As String, fallback As T) As T
            Dim value As T = Nothing
            If TryParseName(name, value) Then Return value
            Return fallback
        End Function

    End Class

End Namespace
