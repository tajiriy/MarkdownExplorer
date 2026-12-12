Namespace FileSystem

    ''' <summary>
    ''' アプリへのドロップ・貼り付けで受け取った画像のバイト列（02 §5.4。M4-155）。クリップボード・ドラッグの <c>PNG</c> の中身は、メモリの区切りの分だけ
    ''' 後ろに余りが付くことがあるので、PNG の終わり（<c>IEND</c>）までにする。ビットマップ（<c>CF_DIB</c>・<c>CF_DIBV5</c>。ファイルの頭のない BMP）は、
    ''' 頭（<c>BITMAPFILEHEADER</c>）を付けて BMP のファイルの形にする（それを PNG にするのは本体の <c>System.Drawing</c>）。
    ''' </summary>
    Public NotInheritable Class DroppedImages

        Private Sub New()
        End Sub

        Private Shared ReadOnly PngSignature As Byte() = {&H89, &H50, &H4E, &H47, &HD, &HA, &H1A, &HA}

        ''' <summary>bytes の頭からの PNG の長さ（<c>IEND</c> の終わりまで）。PNG でない・途中で切れていれば -1。</summary>
        Public Shared Function PngLength(bytes As Byte()) As Integer
            If bytes Is Nothing OrElse bytes.Length < PngSignature.Length + 12 Then Return -1
            For index As Integer = 0 To PngSignature.Length - 1
                If bytes(index) <> PngSignature(index) Then Return -1
            Next
            Dim offset As Long = PngSignature.Length
            While offset + 12 <= bytes.Length
                Dim length As Long = (CLng(bytes(CInt(offset))) << 24) Or (CLng(bytes(CInt(offset) + 1)) << 16) Or (CLng(bytes(CInt(offset) + 2)) << 8) Or bytes(CInt(offset) + 3)
                Dim isEnd As Boolean = bytes(CInt(offset) + 4) = AscW("I"c) AndAlso bytes(CInt(offset) + 5) = AscW("E"c) AndAlso
                                       bytes(CInt(offset) + 6) = AscW("N"c) AndAlso bytes(CInt(offset) + 7) = AscW("D"c)
                Dim [next] As Long = offset + 12 + length
                If [next] > bytes.Length Then Return -1
                If isEnd Then Return CInt([next])
                offset = [next]
            End While
            Return -1
        End Function

        Private Const BI_BITFIELDS As Integer = 3
        Private Const BI_ALPHABITFIELDS As Integer = 6

        ''' <summary>
        ''' ビットマップ（<c>CF_DIB</c>・<c>CF_DIBV5</c> の中身。<c>BITMAPINFOHEADER</c> などで始まる）に、BMP のファイルの頭を付ける。頭の大きさ・色の表の
        ''' 大きさが合わなければ Nothing。
        ''' </summary>
        Public Shared Function DibToBmpFile(dib As Byte()) As Byte()
            If dib Is Nothing OrElse dib.Length < 12 Then Return Nothing
            Dim headerSize As Integer = BitConverter.ToInt32(dib, 0)
            Dim bitCount As Integer
            Dim colors As Long
            Dim entrySize As Integer
            Dim masks As Integer = 0
            If headerSize = 12 Then
                ' BITMAPCOREHEADER
                bitCount = BitConverter.ToUInt16(dib, 10)
                colors = If(bitCount <= 8, 1L << bitCount, 0L)
                entrySize = 3
            ElseIf headerSize = 40 OrElse headerSize = 52 OrElse headerSize = 56 OrElse headerSize = 64 OrElse headerSize = 108 OrElse headerSize = 124 Then
                If dib.Length < 40 Then Return Nothing
                bitCount = BitConverter.ToUInt16(dib, 14)
                Dim compression As Integer = BitConverter.ToInt32(dib, 16)
                Dim used As Long = BitConverter.ToUInt32(dib, 32)
                colors = If(used <> 0, used, If(bitCount <= 8, 1L << bitCount, 0L))
                entrySize = 4
                ' BITMAPINFOHEADER の後ろの色の境目（V4・V5 は頭の中にある）
                If headerSize = 40 Then
                    If compression = BI_BITFIELDS Then masks = 12
                    If compression = BI_ALPHABITFIELDS Then masks = 16
                End If
            Else
                Return Nothing
            End If
            If bitCount = 0 OrElse bitCount > 32 OrElse colors > 256 Then Return Nothing
            Dim bitsOffset As Long = 14L + headerSize + masks + colors * entrySize
            If bitsOffset > 14L + dib.Length Then Return Nothing
            Dim file(14 + dib.Length - 1) As Byte
            file(0) = CByte(AscW("B"c))
            file(1) = CByte(AscW("M"c))
            BitConverter.GetBytes(file.Length).CopyTo(file, 2)
            BitConverter.GetBytes(CInt(bitsOffset)).CopyTo(file, 10)
            dib.CopyTo(file, 14)
            Return file
        End Function

    End Class

End Namespace
