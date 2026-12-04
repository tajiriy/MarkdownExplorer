Namespace Documents

    ''' <summary>
    ''' Markdown の入れ子が深すぎて変換できない（Markdig の上限。引用・リストなどを 128 段以上重ねたもの）。表示する側は、変換できないことを知らせる
    ''' （他人が書いた文書で、アプリを止めない）。
    ''' </summary>
    Public NotInheritable Class DocumentTooComplexException
        Inherits Exception

        Public Sub New(message As String, innerException As Exception)
            MyBase.New(message, innerException)
        End Sub

    End Class

End Namespace
