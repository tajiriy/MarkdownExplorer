Namespace Archives

    ''' <summary>
    ''' zip の CRC-32（多項式 0xEDB88320。04 §15）。netstandard2.0 にないので自前で持つ。取り出した中身の確かめ（<c>ZipExtractor</c>）と、
    ''' zip の中へ足すファイル（<c>ZipRewriter</c>）に使う。
    ''' </summary>
    Public NotInheritable Class Crc32

        Private Shared ReadOnly Table As UInteger() = MakeTable()

        Private _value As UInteger = &HFFFFFFFFUI

        ''' <summary>これまでに足したバイト列の CRC-32。</summary>
        Public ReadOnly Property Value As UInteger
            Get
                Return _value Xor &HFFFFFFFFUI
            End Get
        End Property

        ''' <summary>buffer の offset から count バイトを足す。</summary>
        Public Sub Append(buffer As Byte(), offset As Integer, count As Integer)
            If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
            If offset < 0 OrElse count < 0 OrElse offset > buffer.Length - count Then Throw New ArgumentOutOfRangeException(NameOf(count))
            Dim crc As UInteger = _value
            For index As Integer = offset To offset + count - 1
                crc = Table(CInt((crc Xor buffer(index)) And &HFFUI)) Xor (crc >> 8)
            Next
            _value = crc
        End Sub

        ''' <summary>バイト列全体の CRC-32。</summary>
        Public Shared Function Compute(buffer As Byte()) As UInteger
            If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
            Dim crc As New Crc32()
            crc.Append(buffer, 0, buffer.Length)
            Return crc.Value
        End Function

        Private Shared Function MakeTable() As UInteger()
            Dim result(255) As UInteger
            For n As Integer = 0 To 255
                Dim c As UInteger = CUInt(n)
                For bit As Integer = 0 To 7
                    If (c And 1UI) <> 0 Then
                        c = &HEDB88320UI Xor (c >> 1)
                    Else
                        c >>= 1
                    End If
                Next
                result(n) = c
            Next
            Return result
        End Function

    End Class

End Namespace
