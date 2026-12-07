Imports System.Text

Namespace Update

    ''' <summary>
    ''' プロセスに渡す引数の文字列を組み立てる（04 §10.1。本体と更新用の exe で同じ規則にするため、更新用の exe もこのファイルを共有する）。
    ''' net48 の <c>ProcessStartInfo</c> には引数の一覧（<c>ArgumentList</c>）がないので、Windows の分け方（<c>CommandLineToArgvW</c>・.NET の Main の引数）で
    ''' 元の値に戻る形にする。空白・タブ・引用符がなければそのまま、あれば引用符で囲み、引用符の前の <c>\</c> と末尾の <c>\</c> を二重にし、引用符は <c>\"</c> にする
    ''' （<c>C:\</c> を <c>"C:\"</c> とすると、閉じの引用符がエスケープされるため）。このファイルは Core にも更新用の exe にも入るので、Core のほかの型を使わない。
    ''' </summary>
    Public NotInheritable Class CommandLineText

        Private Sub New()
        End Sub

        ''' <summary>値 1 つを、引数の文字列の 1 語にする（空なら <c>""</c>）。</summary>
        Public Shared Function Quote(value As String) As String
            If value Is Nothing Then Throw New ArgumentNullException(NameOf(value))
            If value.Length > 0 AndAlso value.IndexOfAny({" "c, ChrW(9), ChrW(10), ChrW(11), """"c}) < 0 Then Return value
            Dim builder As New StringBuilder(value.Length + 2)
            builder.Append(""""c)
            Dim backslashes As Integer = 0
            For Each c As Char In value
                If c = "\"c Then
                    backslashes += 1
                    Continue For
                End If
                If c = """"c Then
                    ' 引用符の前の \ は二重にし、引用符自身も \ で逃がす
                    builder.Append("\"c, backslashes * 2 + 1)
                Else
                    builder.Append("\"c, backslashes)
                End If
                backslashes = 0
                builder.Append(c)
            Next
            ' 閉じの引用符の前の \ は二重にする
            builder.Append("\"c, backslashes * 2)
            builder.Append(""""c)
            Return builder.ToString()
        End Function

        ''' <summary>値を並べた引数の文字列（各値を <see cref="Quote"/> して空白でつなぐ）。</summary>
        Public Shared Function Join(values As IEnumerable(Of String)) As String
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            Return String.Join(" ", values.Select(AddressOf Quote))
        End Function

    End Class

End Namespace
