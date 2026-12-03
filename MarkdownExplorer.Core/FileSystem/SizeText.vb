Imports System.Globalization

Namespace FileSystem

    ''' <summary>大きさの表し方（ステータスバーの選択の合計。M1-26）。</summary>
    Public NotInheritable Class SizeText

        Private Sub New()
        End Sub

        Private Shared ReadOnly Units As String() = {"KB", "MB", "GB", "TB", "PB"}

        ''' <summary>
        ''' 標準エクスプローラのステータスバーと同じく、1 KB 未満は「345 バイト」、それ以上は 1024 で割って有効数字 3 桁にする
        ''' （「12.3 KB」「1.17 MB」「245 MB」）。小数は切り捨て（大きく見せない）。
        ''' </summary>
        Public Shared Function FormatTotal(bytes As Long) As String
            If bytes < 0 Then Throw New ArgumentOutOfRangeException(NameOf(bytes))
            If bytes < 1024 Then Return bytes.ToString("#,0", CultureInfo.InvariantCulture) & " バイト"
            Dim value As Double = bytes / 1024.0
            Dim unit As Integer = 0
            While value >= 1000 AndAlso unit < Units.Length - 1
                value /= 1024.0
                unit += 1
            End While
            Dim decimals As Integer = If(value >= 100, 0, If(value >= 10, 1, 2))
            Dim scale As Double = Math.Pow(10, decimals)
            Dim truncated As Double = Math.Floor(value * scale) / scale
            Return truncated.ToString("F" & decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) & " " & Units(unit)
        End Function

    End Class

End Namespace
