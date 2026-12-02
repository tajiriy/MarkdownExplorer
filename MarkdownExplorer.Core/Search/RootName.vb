Namespace Search

    ''' <summary>
    ''' ルートの項目の「名前」として扱う部分（07 §1 #47、02 §3.7）。索引ではルートの名前にルートのパスを入れている（<c>D:\Development</c>）が、
    ''' 名前に当てる語・ワイルドカード・一致の質・名前順では、ほかのフォルダと同じく最後の部分（<c>Development</c>）を名前にする。
    ''' ドライブの直下（<c>C:\</c>）と共有（<c>\\server\share</c>）は、それ自体が名前なのでパス全体。
    ''' パスを含む語・除外の語（フルパスに当てる語）は、今までどおりフルパスに当てる。
    ''' </summary>
    Friend NotInheritable Class RootName

        Private Sub New()
        End Sub

        ''' <summary>chars の start から length 文字のルートのパスのうち、名前として扱う部分の始まり（chars の中の位置）。</summary>
        Public Shared Function NameStart(chars As Char(), start As Integer, length As Integer) As Integer
            If length = 0 Then Return start
            Dim last As Integer = start + length - 1
            ' ドライブの直下（c:\）: \ で終わる
            If chars(last) = "\"c Then Return start
            Dim lastSeparator As Integer = -1
            For i As Integer = last To start Step -1
                If chars(i) = "\"c Then
                    lastSeparator = i
                    Exit For
                End If
            Next
            If lastSeparator < 0 Then Return start
            ' 共有（\\server\share）: 先頭の \\ の後ろに \ が 1 つだけ
            If length >= 2 AndAlso chars(start) = "\"c AndAlso chars(start + 1) = "\"c Then
                Dim separators As Integer = 0
                For i As Integer = start + 2 To last
                    If chars(i) = "\"c Then separators += 1
                Next
                If separators <= 1 Then Return start
            End If
            Return lastSeparator + 1
        End Function

    End Class

End Namespace
