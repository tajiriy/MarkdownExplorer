Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>画像のプレビュー（02 §6.2。M2-33）。</summary>
<TestClass>
Public Class ImagePreviewTests

    ''' <summary>見出しの文は、種類（拡張子を大文字で）とファイルの大きさ。拡張子がなければ大きさだけ。</summary>
    <TestMethod>
    Public Sub DescribesImages()
        Assert.AreEqual("PNG・12.0 KB", ImagePreview.Describe("C:\img\a.png", 12345))
        Assert.AreEqual("SVG・500 バイト", ImagePreview.Describe("\\nas\share\b.Svg", 500))
        Assert.AreEqual("JPEG・0 バイト", ImagePreview.Describe("C:\img\c.jpeg", 0))
        Assert.AreEqual("10 バイト", ImagePreview.Describe("C:\img.png\noext", 10), "フォルダの名前の拡張子は見ない")
        Assert.AreEqual("0 バイト", ImagePreview.Describe("C:\img\d.", -1))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ImagePreview.Describe("", 1))
    End Sub

    ''' <summary>幅と高さを出すのは、SVG 以外（SVG は大きさを書いていなくても、ブラウザが決まった大きさを返すため）。</summary>
    <TestMethod>
    Public Sub ShowsPixelSizeExceptForSvg()
        Assert.IsTrue(ImagePreview.HasPixelSize("C:\img\a.png"))
        Assert.IsTrue(ImagePreview.HasPixelSize("C:\img\a.JPG"))
        Assert.IsFalse(ImagePreview.HasPixelSize("C:\img\a.svg"))
        Assert.IsFalse(ImagePreview.HasPixelSize("C:\img\A.SVG"))
    End Sub

    ''' <summary>超えたときの文に、大きさと上限（64MB）を出す。</summary>
    <TestMethod>
    Public Sub DescribesTooLargeImages()
        Assert.AreEqual("大きいので、プレビューしません（70.0 MB。画像は 64 MB まで）。", ImagePreview.TooLargeNote(70L * 1024 * 1024))
    End Sub

End Class
