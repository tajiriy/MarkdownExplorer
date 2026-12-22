Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class SizeTextTests

    ''' <summary>標準エクスプローラのステータスバーと同じく、有効数字 3 桁で切り捨てる。</summary>
    <TestMethod>
    Public Sub FormatsWithThreeSignificantDigits()
        Assert.AreEqual("0 バイト", SizeText.FormatTotal(0))
        Assert.AreEqual("345 バイト", SizeText.FormatTotal(345))
        Assert.AreEqual("1,023 バイト", SizeText.FormatTotal(1023))
        Assert.AreEqual("1.00 KB", SizeText.FormatTotal(1024))
        Assert.AreEqual("12.3 KB", SizeText.FormatTotal(12_650))
        Assert.AreEqual("999 KB", SizeText.FormatTotal(1_023_000))
        Assert.AreEqual("1.17 MB", SizeText.FormatTotal(1_234_567))
        Assert.AreEqual("245 MB", SizeText.FormatTotal(257_000_000))
        Assert.AreEqual("2.00 GB", SizeText.FormatTotal(2L * 1024 * 1024 * 1024))
    End Sub

    <TestMethod>
    Public Sub RejectsNegative()
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(
            Sub()
                SizeText.FormatTotal(-1)
            End Sub)
    End Sub

    <TestMethod>
    Public Sub FormatsHugeSizesAndSumsWithoutOverflow()
        Assert.AreEqual("9,007,199,254,740,992 KB", FolderContents.FormatSize(Long.MaxValue, False))
        Assert.AreEqual("1 KB", FolderContents.FormatSize(1, False))
        Assert.AreEqual("1 KB", FolderContents.FormatSize(1024, False))
        Assert.AreEqual("2 KB", FolderContents.FormatSize(1025, False))
        Assert.AreEqual(Long.MaxValue, SizeText.AddSaturating(Long.MaxValue - 5, Long.MaxValue))
        Assert.AreEqual(10L, SizeText.AddSaturating(4, 6))
        Assert.AreEqual(4L, SizeText.AddSaturating(4, -6))
    End Sub

End Class
