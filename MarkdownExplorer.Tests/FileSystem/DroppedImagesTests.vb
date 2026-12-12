Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ドロップ・貼り付けで受け取った画像のバイト列（02 §5.4。M4-155）。</summary>
<TestClass>
Public Class DroppedImagesTests

    ''' <summary>1×1 の PNG（IHDR・IDAT・IEND）。</summary>
    Private Shared ReadOnly OnePixelPng As Byte() = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==")

    ''' <summary>PNG の長さは IEND の終わりまで（後ろの余りは数えない）。</summary>
    <TestMethod>
    Public Sub MeasuresPngUpToEnd()
        Assert.AreEqual(OnePixelPng.Length, DroppedImages.PngLength(OnePixelPng))
        Dim padded As Byte() = OnePixelPng.Concat(New Byte(99) {}).ToArray()
        Assert.AreEqual(OnePixelPng.Length, DroppedImages.PngLength(padded))
    End Sub

    ''' <summary>PNG でない・切れている・長さがおかしいものは -1。</summary>
    <TestMethod>
    Public Sub RejectsBrokenPng()
        Assert.AreEqual(-1, DroppedImages.PngLength(Nothing))
        Assert.AreEqual(-1, DroppedImages.PngLength(New Byte(40) {}))
        Assert.AreEqual(-1, DroppedImages.PngLength(OnePixelPng.Take(OnePixelPng.Length - 3).ToArray()), "IEND が切れている")
        Dim huge As Byte() = CType(OnePixelPng.Clone(), Byte())
        huge(8) = &HFF
        Assert.AreEqual(-1, DroppedImages.PngLength(huge), "チャンクの長さが大きすぎる")
    End Sub

    ''' <summary>BITMAPINFOHEADER の 24 ビットは、頭の直後から画素。</summary>
    <TestMethod>
    Public Sub WrapsInfoHeaderDib()
        Dim dib As Byte() = InfoHeader(40, bitCount:=24, compression:=0, used:=0, pixelBytes:=4)
        Dim file As Byte() = DroppedImages.DibToBmpFile(dib)
        Assert.AreEqual(CByte(AscW("B"c)), file(0))
        Assert.AreEqual(CByte(AscW("M"c)), file(1))
        Assert.AreEqual(file.Length, BitConverter.ToInt32(file, 2))
        Assert.AreEqual(14 + 40, BitConverter.ToInt32(file, 10))
        CollectionAssert.AreEqual(dib, file.Skip(14).ToArray())
    End Sub

    ''' <summary>色の表（8 ビットは 256 色か使う数）・色の境目（BI_BITFIELDS）の分だけ、画素の位置を後ろへずらす。V5 の境目は頭の中。</summary>
    <TestMethod>
    Public Sub SkipsColorTableAndMasks()
        Assert.AreEqual(14 + 40 + 256 * 4, BitConverter.ToInt32(DroppedImages.DibToBmpFile(InfoHeader(40, 8, 0, 0, 1024 + 4)), 10))
        Assert.AreEqual(14 + 40 + 16 * 4, BitConverter.ToInt32(DroppedImages.DibToBmpFile(InfoHeader(40, 8, 0, 16, 64 + 4)), 10))
        Assert.AreEqual(14 + 40 + 12, BitConverter.ToInt32(DroppedImages.DibToBmpFile(InfoHeader(40, 32, 3, 0, 12 + 4)), 10))
        Assert.AreEqual(14 + 124, BitConverter.ToInt32(DroppedImages.DibToBmpFile(InfoHeader(124, 32, 3, 0, 4)), 10))
    End Sub

    ''' <summary>BITMAPCOREHEADER（12 バイト）の色の表は 3 バイトずつ。</summary>
    <TestMethod>
    Public Sub WrapsCoreHeaderDib()
        Dim dib(12 + 16 * 3 + 4 - 1) As Byte
        BitConverter.GetBytes(12).CopyTo(dib, 0)
        BitConverter.GetBytes(CShort(4)).CopyTo(dib, 10)
        Assert.AreEqual(14 + 12 + 16 * 3, BitConverter.ToInt32(DroppedImages.DibToBmpFile(dib), 10))
    End Sub

    ''' <summary>頭の大きさが知らないもの・色の表が入りきらないものは Nothing。</summary>
    <TestMethod>
    Public Sub RejectsBrokenDib()
        Assert.IsNull(DroppedImages.DibToBmpFile(Nothing))
        Assert.IsNull(DroppedImages.DibToBmpFile(New Byte(5) {}))
        Assert.IsNull(DroppedImages.DibToBmpFile(InfoHeader(41, 24, 0, 0, 4)))
        Assert.IsNull(DroppedImages.DibToBmpFile(InfoHeader(40, 8, 0, 0, 10)), "色の表が足りない")
        Assert.IsNull(DroppedImages.DibToBmpFile(InfoHeader(40, 8, 0, 100000, 4)), "色の数が多すぎる")
    End Sub

    ''' <summary>頭（headerSize の大きさ）と後ろの pixelBytes のバイト。</summary>
    Private Shared Function InfoHeader(headerSize As Integer, bitCount As Integer, compression As Integer, used As Integer, pixelBytes As Integer) As Byte()
        Dim bytes(headerSize + pixelBytes - 1) As Byte
        BitConverter.GetBytes(headerSize).CopyTo(bytes, 0)
        If headerSize >= 40 Then
            BitConverter.GetBytes(1).CopyTo(bytes, 4)
            BitConverter.GetBytes(1).CopyTo(bytes, 8)
            BitConverter.GetBytes(CShort(1)).CopyTo(bytes, 12)
            BitConverter.GetBytes(CShort(bitCount)).CopyTo(bytes, 14)
            BitConverter.GetBytes(compression).CopyTo(bytes, 16)
            BitConverter.GetBytes(used).CopyTo(bytes, 32)
        End If
        Return bytes
    End Function

End Class
