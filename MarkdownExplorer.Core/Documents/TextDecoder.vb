Imports System.Text

Namespace Documents

    ''' <summary>判定した文字コード（04 §7.2）。</summary>
    Public Enum TextEncodingKind
        ''' <summary>UTF-8（BOM なし。ASCII だけのものも含む）。</summary>
        Utf8
        ''' <summary>UTF-8（BOM あり）。</summary>
        Utf8Bom
        ''' <summary>UTF-16 リトルエンディアン（BOM あり）。</summary>
        Utf16LittleEndian
        ''' <summary>UTF-16 ビッグエンディアン（BOM あり）。</summary>
        Utf16BigEndian
        ''' <summary>Shift_JIS（CP932）。</summary>
        ShiftJis
        ''' <summary>どれでもないので UTF-8 として読み、読めない部分を置換文字にした。</summary>
        Utf8WithReplacement
        ''' <summary>テキストではない（先頭の 64KB に NUL がある）。</summary>
        Binary
    End Enum

    ''' <summary>読んだバイト列を文字列にした結果。</summary>
    Public NotInheritable Class DecodedText

        Public Sub New(kind As TextEncodingKind, text As String)
            Me.Kind = kind
            Me.Text = text
        End Sub

        Public ReadOnly Property Kind As TextEncodingKind

        ''' <summary>文字列（テキストでなければ Nothing）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>ステータスバーに出す文字コードの名前（03 §2）。</summary>
        Public ReadOnly Property EncodingName As String
            Get
                Select Case Kind
                    Case TextEncodingKind.Utf8
                        Return "UTF-8"
                    Case TextEncodingKind.Utf8Bom
                        Return "UTF-8 (BOM)"
                    Case TextEncodingKind.Utf16LittleEndian
                        Return "UTF-16 LE"
                    Case TextEncodingKind.Utf16BigEndian
                        Return "UTF-16 BE"
                    Case TextEncodingKind.ShiftJis
                        Return "Shift_JIS"
                    Case TextEncodingKind.Utf8WithReplacement
                        Return "UTF-8（読めない文字あり）"
                    Case Else
                        Return ""
                End Select
            End Get
        End Property

    End Class

    ''' <summary>
    ''' 文字コードを判定して文字列にする（04 §7.2、M2-08。Markdown・テキストのプレビュー、ビューワ、本文索引で共通）。判定の順:
    ''' 1. BOM（UTF-8・UTF-16 LE・UTF-16 BE）、2. 先頭の 64KB に NUL があればテキストでない、3. UTF-8 として正しければ UTF-8（ASCII だけも）、
    ''' 4. Shift_JIS として正しければ Shift_JIS、5. どれでもなければ UTF-8 として読み、読めない部分は置換文字（U+FFFD）。
    ''' ファイルの一部（先頭の 1MB など）だけを読んだとき（isComplete が False）は、末尾で多バイト文字が途中で切れていても正しいとみなし、切れた
    ''' 部分は捨てる（大きな UTF-8 のファイルを Shift_JIS と誤らないように）。
    ''' </summary>
    Public NotInheritable Class TextDecoder

        ''' <summary>NUL を探す範囲（先頭から）。</summary>
        Public Const BinaryProbeLength As Integer = 64 * 1024

        Private Shared ReadOnly StrictUtf8 As New UTF8Encoding(False, True)
        Private Shared ReadOnly LenientUtf8 As New UTF8Encoding(False, False)
        Private Shared ReadOnly LittleEndian As New UnicodeEncoding(False, False)
        Private Shared ReadOnly BigEndian As New UnicodeEncoding(True, False)

        Private Sub New()
        End Sub

        ''' <param name="bytes">読んだバイト列（先頭の count バイトを使う）。</param>
        ''' <param name="isComplete">ファイルの全体を読んだか（一部だけなら False）。</param>
        Public Shared Function Decode(bytes As Byte(), count As Integer, isComplete As Boolean) As DecodedText
            If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
            If count < 0 OrElse count > bytes.Length Then Throw New ArgumentOutOfRangeException(NameOf(count))
            ' 1. BOM
            If count >= 3 AndAlso bytes(0) = &HEF AndAlso bytes(1) = &HBB AndAlso bytes(2) = &HBF Then
                Return New DecodedText(TextEncodingKind.Utf8Bom, Utf8Lenient(bytes, 3, TrimUtf8Tail(bytes, 3, count - 3, isComplete)))
            End If
            If count >= 2 AndAlso bytes(0) = &HFF AndAlso bytes(1) = &HFE Then
                Return New DecodedText(TextEncodingKind.Utf16LittleEndian, Utf16(LittleEndian, bigEndian:=False, bytes, count, isComplete))
            End If
            If count >= 2 AndAlso bytes(0) = &HFE AndAlso bytes(1) = &HFF Then
                Return New DecodedText(TextEncodingKind.Utf16BigEndian, Utf16(BigEndian, bigEndian:=True, bytes, count, isComplete))
            End If
            ' 2. NUL があればテキストでない（BOM のない UTF-16 は扱わない）
            If Array.IndexOf(bytes, CByte(0), 0, Math.Min(count, BinaryProbeLength)) >= 0 Then Return New DecodedText(TextEncodingKind.Binary, Nothing)
            ' 3. UTF-8
            Dim utf8Length As Integer = TrimUtf8Tail(bytes, 0, count, isComplete)
            Try
                Return New DecodedText(TextEncodingKind.Utf8, StrictUtf8.GetString(bytes, 0, utf8Length))
            Catch ex As DecoderFallbackException
                ' UTF-8 ではない
            End Try
            ' 4. Shift_JIS
            Dim shiftJis As String = TryShiftJis(bytes, count, isComplete)
            If shiftJis IsNot Nothing Then Return New DecodedText(TextEncodingKind.ShiftJis, shiftJis)
            ' 5. UTF-8 として、読めない部分は置換文字で
            Return New DecodedText(TextEncodingKind.Utf8WithReplacement, Utf8Lenient(bytes, 0, utf8Length))
        End Function

        ''' <summary>
        ''' UTF-8 の末尾で途中で切れた多バイト文字を除いた長さ（全体を読んだときは除かない。切れていれば、その後の判定で正しくないと分かる）。
        ''' </summary>
        Private Shared Function TrimUtf8Tail(bytes As Byte(), offset As Integer, length As Integer, isComplete As Boolean) As Integer
            If isComplete OrElse length = 0 Then Return length
            ' 末尾から最大 3 バイト戻って、先頭のバイト（11xxxxxx）を探す
            For back As Integer = 1 To Math.Min(3, length)
                Dim value As Byte = bytes(offset + length - back)
                If (value And &HC0) = &H80 Then Continue For   ' 続きのバイト
                If (value And &H80) = 0 Then Return length       ' ASCII（切れていない）
                Dim needed As Integer = If((value And &HE0) = &HC0, 2, If((value And &HF0) = &HE0, 3, If((value And &HF8) = &HF0, 4, 1)))
                Return If(back < needed, length - back, length)
            Next
            Return length
        End Function

        Private Shared Function Utf8Lenient(bytes As Byte(), offset As Integer, length As Integer) As String
            Return LenientUtf8.GetString(bytes, offset, length)
        End Function

        Private Shared Function Utf16(encoding As Encoding, bigEndian As Boolean, bytes As Byte(), count As Integer, isComplete As Boolean) As String
            Dim length As Integer = count - 2
            If Not isComplete Then
                ' 一部だけを読んだときは、奇数の末尾（文字の途中）と、末尾で切れたサロゲートペアの前半（絵文字など）を捨てる
                If length Mod 2 = 1 Then length -= 1
                If length >= 2 Then
                    Dim high As Byte = If(bigEndian, bytes(2 + length - 2), bytes(2 + length - 1))
                    If high >= &HD8 AndAlso high <= &HDB Then length -= 2
                End If
            End If
            Return encoding.GetString(bytes, 2, length)
        End Function

        ''' <summary>Shift_JIS として正しければ文字列（一部だけを読んだときは、末尾で切れた 2 バイト文字の先頭を捨てて試す）。正しくなければ Nothing。</summary>
        Private Shared Function TryShiftJis(bytes As Byte(), count As Integer, isComplete As Boolean) As String
            Dim encoding As Encoding
            Try
                encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
                ' この環境では Shift_JIS を使えない（.NET Framework では使える）
                Return Nothing
            End Try
            Dim lengths As New List(Of Integer) From {count}
            If Not isComplete AndAlso count > 0 Then lengths.Add(count - 1)
            For Each length As Integer In lengths
                Try
                    Return encoding.GetString(bytes, 0, length)
                Catch ex As DecoderFallbackException
                    ' 次の長さで試す
                End Try
            Next
            Return Nothing
        End Function

    End Class

End Namespace
