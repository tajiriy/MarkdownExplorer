Namespace FileSystem

    ''' <summary>一覧で文字を打ったときに、その文字で始まる項目を探す（02 §5.2、M1-20。標準エクスプローラと同じ）。</summary>
    Public NotInheritable Class TypeAhead

        Private Sub New()
        End Sub

        ''' <summary>
        ''' names の中から、prefix で始まる（大文字小文字を区別しない）最初の項目の番号を返す。start から後ろへ探し、末尾まで行ったら先頭から start の手前まで探す。
        ''' 見つからなければ -1。同じ文字を続けて打ったときに次の項目へ進めるのは、呼び出し側が start を 1 つ進めて渡す。
        ''' </summary>
        Public Shared Function FindIndex(names As IReadOnlyList(Of String), prefix As String, start As Integer) As Integer
            Return FindIndex(names, Function(name) name, prefix, start)
        End Function

        ''' <summary>
        ''' items の名前（getName で取り出す）から探す。名前の一覧を別に作らずに済む（打鍵ごとに 10 万件の一覧を作らないため）。
        ''' </summary>
        Public Shared Function FindIndex(Of T)(items As IReadOnlyList(Of T), getName As Func(Of T, String), prefix As String, start As Integer) As Integer
            If items Is Nothing Then Throw New ArgumentNullException(NameOf(items))
            If getName Is Nothing Then Throw New ArgumentNullException(NameOf(getName))
            If String.IsNullOrEmpty(prefix) OrElse items.Count = 0 Then Return -1
            Dim first As Integer = If(start < 0 OrElse start >= items.Count, 0, start)
            For offset As Integer = 0 To items.Count - 1
                Dim index As Integer = (first + offset) Mod items.Count
                If getName(items(index)).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Return index
            Next
            Return -1
        End Function

    End Class

End Namespace
