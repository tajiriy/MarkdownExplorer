Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>文字コードの判定（04 §7.2、M2-08）。</summary>
<TestClass>
Public Class TextDecoderTests

    Private Const Sample As String = "日本語の見出し # Title"

    Private Shared Function Decode(bytes As Byte(), Optional isComplete As Boolean = True) As DecodedText
        Return TextDecoder.Decode(bytes, bytes.Length, isComplete)
    End Function

    Private Shared Function WithPrefix(prefix As Byte(), body As Byte()) As Byte()
        Return prefix.Concat(body).ToArray()
    End Function

    ''' <summary>BOM の 3 種（UTF-8・UTF-16 LE・UTF-16 BE）は、BOM に従い、BOM は文字列に入れない。</summary>
    <TestMethod>
    Public Sub FollowsByteOrderMarks()
        Dim utf8 As DecodedText = Decode(WithPrefix({&HEF, &HBB, &HBF}, Encoding.UTF8.GetBytes(Sample)))
        Assert.AreEqual(TextEncodingKind.Utf8Bom, utf8.Kind)
        Assert.AreEqual(Sample, utf8.Text)
        Assert.AreEqual("UTF-8 (BOM)", utf8.EncodingName)
        Dim little As DecodedText = Decode(WithPrefix({&HFF, &HFE}, Encoding.Unicode.GetBytes(Sample)))
        Assert.AreEqual(TextEncodingKind.Utf16LittleEndian, little.Kind)
        Assert.AreEqual(Sample, little.Text)
        Dim big As DecodedText = Decode(WithPrefix({&HFE, &HFF}, Encoding.BigEndianUnicode.GetBytes(Sample)))
        Assert.AreEqual(TextEncodingKind.Utf16BigEndian, big.Kind)
        Assert.AreEqual(Sample, big.Text)
    End Sub

    ''' <summary>BOM のない UTF-8 と、ASCII だけのものは UTF-8。空も UTF-8。</summary>
    <TestMethod>
    Public Sub DetectsUtf8WithoutBom()
        Assert.AreEqual(TextEncodingKind.Utf8, Decode(Encoding.UTF8.GetBytes(Sample)).Kind)
        Assert.AreEqual(Sample, Decode(Encoding.UTF8.GetBytes(Sample)).Text)
        Assert.AreEqual(TextEncodingKind.Utf8, Decode(Encoding.ASCII.GetBytes("plain text")).Kind)
        Assert.AreEqual(TextEncodingKind.Utf8, Decode(New Byte() {}).Kind)
    End Sub

    ''' <summary>
    ''' 一部だけを読んだとき、末尾で多バイト文字が切れた UTF-8 も UTF-8（切れた部分は捨てる。Shift_JIS と誤らない）。全体を読んで末尾が切れていれば、
    ''' UTF-8 ではない。
    ''' </summary>
    <TestMethod>
    Public Sub AcceptsUtf8CutAtTheEndOfPartialReads()
        Dim bytes As Byte() = Encoding.UTF8.GetBytes(New String("あ"c, 100))
        For cut As Integer = 1 To 2
            Dim part As Byte() = bytes.Take(bytes.Length - cut).ToArray()
            Dim decoded As DecodedText = Decode(part, isComplete:=False)
            Assert.AreEqual(TextEncodingKind.Utf8, decoded.Kind, "cut " & cut.ToString())
            Assert.AreEqual(New String("あ"c, 99), decoded.Text)
        Next
        Assert.AreNotEqual(TextEncodingKind.Utf8, Decode(bytes.Take(bytes.Length - 1).ToArray(), isComplete:=True).Kind)
        ' 4 バイトの文字（絵文字）が 1〜3 バイトで切れたとき
        Dim emoji As Byte() = Encoding.UTF8.GetBytes("a" & Char.ConvertFromUtf32(&H1F600))
        For kept As Integer = 2 To 4
            Dim decoded As DecodedText = Decode(emoji.Take(kept).ToArray(), isComplete:=False)
            Assert.AreEqual(TextEncodingKind.Utf8, decoded.Kind, "kept " & kept.ToString())
            Assert.AreEqual("a", decoded.Text)
        Next
        ' BOM の後で切れたとき
        Dim withBom As Byte() = WithPrefix({&HEF, &HBB, &HBF}, Encoding.UTF8.GetBytes("あい"))
        Assert.AreEqual("あ", Decode(withBom.Take(withBom.Length - 1).ToArray(), isComplete:=False).Text)
        ' 先頭の count バイトだけを使う
        Dim padded As Byte() = Encoding.UTF8.GetBytes("abc").Concat(New Byte() {0, 0, 0}).ToArray()
        Assert.AreEqual("abc", TextDecoder.Decode(padded, 3, True).Text)
    End Sub

    ''' <summary>一部だけを読んだ UTF-16 の末尾で、文字の途中・サロゲートペアの前半で切れたら捨てる（置換文字を出さない）。</summary>
    <TestMethod>
    Public Sub TrimsUtf16CutAtTheEndOfPartialReads()
        Dim text As String = "a" & Char.ConvertFromUtf32(&H1F600)
        Dim little As Byte() = WithPrefix({&HFF, &HFE}, Encoding.Unicode.GetBytes(text))
        Assert.AreEqual("a", Decode(little.Take(little.Length - 2).ToArray(), isComplete:=False).Text, "LE の前半で切れた")
        Assert.AreEqual("a", Decode(little.Take(little.Length - 1).ToArray(), isComplete:=False).Text, "LE の後半の途中で切れた")
        Dim big As Byte() = WithPrefix({&HFE, &HFF}, Encoding.BigEndianUnicode.GetBytes(text))
        Assert.AreEqual("a", Decode(big.Take(big.Length - 2).ToArray(), isComplete:=False).Text, "BE の前半で切れた")
        Assert.AreEqual(text, Decode(little).Text)
    End Sub

    ''' <summary>範囲の外の count と、Nothing は使えない。</summary>
    <TestMethod>
    Public Sub RejectsInvalidArguments()
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() TextDecoder.Decode(Nothing, 0, True))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() TextDecoder.Decode(New Byte(2) {}, 4, True))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() TextDecoder.Decode(New Byte(2) {}, -1, True))
    End Sub

    ''' <summary>Shift_JIS（UTF-8 として正しくない日本語）。一部だけを読んで、末尾で 2 バイト文字が切れていても Shift_JIS。</summary>
    <TestMethod>
    Public Sub DetectsShiftJis()
        Dim shiftJis As Encoding = Encoding.GetEncoding(932)
        Dim bytes As Byte() = shiftJis.GetBytes(Sample)
        Dim decoded As DecodedText = Decode(bytes)
        Assert.AreEqual(TextEncodingKind.ShiftJis, decoded.Kind)
        Assert.AreEqual(Sample, decoded.Text)
        Dim cut As Byte() = shiftJis.GetBytes("日本語").Take(5).ToArray()
        Dim truncated As DecodedText = Decode(cut, isComplete:=False)
        Assert.AreEqual(TextEncodingKind.ShiftJis, truncated.Kind)
        Assert.AreEqual("日本", truncated.Text)
    End Sub

    ''' <summary>先頭の 64KB に NUL があればテキストではない（BOM のない UTF-16 を含む）。64KB より後の NUL は見ない。</summary>
    <TestMethod>
    Public Sub TreatsNulAsBinary()
        Assert.AreEqual(TextEncodingKind.Binary, Decode(New Byte() {&H50, &H4B, 3, 4, 0, 0}).Kind)
        Assert.IsNull(Decode(New Byte() {&H50, 0}).Text)
        Assert.AreEqual(TextEncodingKind.Binary, Decode(Encoding.Unicode.GetBytes("abc")).Kind, "BOM のない UTF-16")
        Dim late As Byte() = Enumerable.Repeat(CByte(&H41), TextDecoder.BinaryProbeLength).Concat({CByte(0)}).ToArray()
        Assert.AreEqual(TextEncodingKind.Utf8, Decode(late).Kind)
    End Sub

    ''' <summary>どれでもないものは、UTF-8 として読み、読めない部分を置換文字にする。</summary>
    <TestMethod>
    Public Sub FallsBackToUtf8WithReplacement()
        ' 0x81 の後に 0x20 は、UTF-8 でも Shift_JIS（2 バイト目は 0x40〜0xFC）でも正しくない（0xFF などの 1 バイトは、CP932 では私用領域の文字になる）
        Dim decoded As DecodedText = Decode(New Byte() {&H41, &H81, &H20, &H42})
        Assert.AreEqual(TextEncodingKind.Utf8WithReplacement, decoded.Kind)
        StringAssert.Contains(decoded.Text, ChrW(&HFFFD))
        StringAssert.StartsWith(decoded.Text, "A")
        StringAssert.EndsWith(decoded.Text, "B")
    End Sub

End Class
