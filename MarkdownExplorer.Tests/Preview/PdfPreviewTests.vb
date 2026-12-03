Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>PDF のプレビュー（02 §6.2。M2-34）。</summary>
<TestClass>
Public Class PdfPreviewTests

    ''' <summary>上限（256MB）を超えたときの文に、大きさと上限を出す。</summary>
    <TestMethod>
    Public Sub DescribesTooLargePdfs()
        Assert.AreEqual("大きいので、プレビューしません（300 MB。PDF は 256 MB まで）。", PdfPreview.TooLargeNote(300L * 1024 * 1024))
        Assert.AreEqual("大きいので、プレビューしません（0 バイト。PDF は 256 MB まで）。", PdfPreview.TooLargeNote(-1))
    End Sub

End Class
