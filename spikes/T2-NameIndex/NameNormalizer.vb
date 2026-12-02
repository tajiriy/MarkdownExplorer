Imports System.Text

''' <summary>
''' 検索用の正規化（04 §4.2）: NFKC → 小文字化 → カタカナをひらがなに統一 → / を \ に統一。
''' 引き当て（ハッシュのキー）には使わない（04 §4.1）。
''' </summary>
Friend NotInheritable Class NameNormalizer

    Private Sub New()
    End Sub

    Friend Shared Function Normalize(name As String) As String
        Dim text As String = name
        ' ASCII だけなら NFKC で変わらないので省く（ほとんどの名前がこれに当たる）
        If Not IsAscii(text) Then
            Try
                text = text.Normalize(NormalizationForm.FormKC)
            Catch ex As ArgumentException
                ' NTFS の名前には、対になっていないサロゲートのような不正な UTF-16 が入りうる。
                ' Normalize はそれに例外を投げるので、NFKC だけを省いて続ける（想定内。本体では記録する。M1-27）
                text = name
            End Try
        End If
        Dim chars As Char() = text.ToLowerInvariant().ToCharArray()
        For i As Integer = 0 To chars.Length - 1
            Dim c As Char = chars(i)
            If c >= ChrW(&H30A1) AndAlso c <= ChrW(&H30F6) Then
                ' カタカナ（ァ〜ヶ）をひらがな（ぁ〜ゖ）にそろえる
                chars(i) = ChrW(AscW(c) - &H60)
            ElseIf c = "/"c Then
                chars(i) = "\"c
            End If
        Next
        Return New String(chars)
    End Function

    Private Shared Function IsAscii(text As String) As Boolean
        For Each c As Char In text
            If AscW(c) > &H7F Then Return False
        Next
        Return True
    End Function

End Class
