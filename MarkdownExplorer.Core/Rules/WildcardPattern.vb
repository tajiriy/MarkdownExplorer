Namespace Rules

    ''' <summary>
    ''' 名前のワイルドカード（「*」は 0 文字以上、「?」は 1 文字。02 §2.3）。大文字小文字を区別しない（Windows の名前と同じ）。
    ''' スキャンで項目ごとに呼ぶので、正規表現を使わずに照合する。
    ''' </summary>
    Public NotInheritable Class WildcardPattern

        Private ReadOnly _pattern As String

        Public Sub New(pattern As String)
            If pattern Is Nothing Then Throw New ArgumentNullException(NameOf(pattern))
            _pattern = pattern
        End Sub

        Public ReadOnly Property Pattern As String
            Get
                Return _pattern
            End Get
        End Property

        ''' <summary>name 全体がパターンに合うか。「*」の後で合わなければ、直前の「*」の位置からやり直す（後戻りは「*」1 つ分だけで足りる）。</summary>
        Public Function IsMatch(name As String) As Boolean
            If name Is Nothing Then Return False
            Dim p As Integer = 0
            Dim n As Integer = 0
            Dim starP As Integer = -1
            Dim starN As Integer = 0
            While n < name.Length
                If p < _pattern.Length AndAlso _pattern(p) = "*"c Then
                    starP = p
                    starN = n
                    p += 1
                ElseIf p < _pattern.Length AndAlso (_pattern(p) = "?"c OrElse SameChar(_pattern(p), name(n))) Then
                    p += 1
                    n += 1
                ElseIf starP >= 0 Then
                    p = starP + 1
                    starN += 1
                    n = starN
                Else
                    Return False
                End If
            End While
            While p < _pattern.Length AndAlso _pattern(p) = "*"c
                p += 1
            End While
            Return p = _pattern.Length
        End Function

        Private Shared Function SameChar(a As Char, b As Char) As Boolean
            Return a = b OrElse Char.ToUpperInvariant(a) = Char.ToUpperInvariant(b)
        End Function

    End Class

End Namespace
