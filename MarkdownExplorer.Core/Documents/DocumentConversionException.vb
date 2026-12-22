Namespace Documents

    ''' <summary>
    ''' Markdown の変換（構文木・HTML・サニタイズ）の中で起きた想定外の例外を包んだもの（M4-286。B-MD-04）。変換の中の <c>ArgumentException</c> などは、
    ''' そのままだと、呼び出し側で「ファイルを読めなかった」という想定内の失敗に分類され、スタックの記録が残らない。元の例外は <c>InnerException</c>。
    ''' </summary>
    Public NotInheritable Class DocumentConversionException
        Inherits Exception

        Public Sub New(message As String, innerException As Exception)
            MyBase.New(message, innerException)
        End Sub

    End Class

End Namespace
