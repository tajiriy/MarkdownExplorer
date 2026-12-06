Imports System.Drawing
Imports System.Text
Imports MarkdownExplorer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>WinRT の Windows.Data.Pdf での PDF の描画（04 §7.3。07 §1 #275。M4-43）。PDF はテストの中で作り、本番と同じくメモリから読む。</summary>
<TestClass>
Public Class PdfDocumentRendererTests

    ''' <summary>
    ''' 2 ページ（どちらも 200×100 pt）の PDF を作る。1 ページ目は左半分（0〜100 pt）を青く塗り、2 ページ目は空。相互参照の表の位置は、書いたバイトの数から求める。
    ''' </summary>
    Private Shared Function TwoPagePdf() As Byte()
        Dim content As String = "0 0 1 rg 0 0 100 100 re f" & vbLf
        Dim objects As String() = {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> /Contents 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> >>",
            "<< /Length " & content.Length.ToString() & " >>" & vbLf & "stream" & vbLf & content & "endstream"}
        Dim pdf As New StringBuilder("%PDF-1.4" & vbLf)
        Dim offsets As New List(Of Integer)()
        For i As Integer = 0 To objects.Length - 1
            offsets.Add(pdf.Length)
            pdf.Append((i + 1).ToString()).Append(" 0 obj").Append(vbLf).Append(objects(i)).Append(vbLf).Append("endobj").Append(vbLf)
        Next
        Dim xref As Integer = pdf.Length
        pdf.Append("xref").Append(vbLf).Append("0 ").Append((objects.Length + 1).ToString()).Append(vbLf)
        pdf.Append("0000000000 65535 f ").Append(vbLf)
        For Each offset As Integer In offsets
            pdf.Append(offset.ToString("0000000000")).Append(" 00000 n ").Append(vbLf)
        Next
        pdf.Append("trailer").Append(vbLf).Append("<< /Size ").Append((objects.Length + 1).ToString()).Append(" /Root 1 0 R >>").Append(vbLf)
        pdf.Append("startxref").Append(vbLf).Append(xref.ToString()).Append(vbLf).Append("%%EOF").Append(vbLf)
        Return Encoding.ASCII.GetBytes(pdf.ToString())
    End Function

    ''' <summary>ページの数と、描いた絵（幅は指定どおりの物理ピクセル、高さはページの縦横比。中身が描かれ、背景は白）。</summary>
    <TestMethod>
    Public Async Function LoadsAndRendersPages() As Task
        Using renderer As PdfDocumentRenderer = Await PdfDocumentRenderer.LoadAsync(TwoPagePdf())
            Assert.AreEqual(2, renderer.PageCount)
            Using page As Bitmap = Await renderer.RenderAsync(0, 200)
                ' 幅は頼んだ物理ピクセル（WinRT は DIP で頼むので、OS の拡大率で割って頼む。丸めで 1 ずれることがある）
                Assert.AreEqual(200.0, page.Width, 1.0)
                Assert.AreEqual(100.0, page.Height, 1.0, "200×100 pt の縦横比")
                Dim left As Color = page.GetPixel(40, 50)
                Dim right As Color = page.GetPixel(160, 50)
                Assert.IsTrue(left.B > 200 AndAlso left.R < 60 AndAlso left.G < 60, "左半分は青: " & left.ToString())
                Assert.IsTrue(right.R > 240 AndAlso right.G > 240 AndAlso right.B > 240, "右半分は白: " & right.ToString())
            End Using
            Using blank As Bitmap = Await renderer.RenderAsync(1, 50)
                Assert.AreEqual(50.0, blank.Width, 1.0)
                Assert.AreEqual(25.0, blank.Height, 1.0)
            End Using
        End Using
    End Function

    ''' <summary>範囲の外のページ・幅は例外。</summary>
    <TestMethod>
    Public Async Function RejectsOutOfRangeArguments() As Task
        Using renderer As PdfDocumentRenderer = Await PdfDocumentRenderer.LoadAsync(TwoPagePdf())
            Await Assert.ThrowsExactlyAsync(Of ArgumentOutOfRangeException)(Function() renderer.RenderAsync(2, 100))
            Await Assert.ThrowsExactlyAsync(Of ArgumentOutOfRangeException)(Function() renderer.RenderAsync(-1, 100))
            Await Assert.ThrowsExactlyAsync(Of ArgumentOutOfRangeException)(Function() renderer.RenderAsync(0, 0))
        End Using
    End Function

    ''' <summary>破棄した後は使えない（2 回破棄してもよい）。</summary>
    <TestMethod>
    Public Async Function CannotRenderAfterDispose() As Task
        Dim renderer As PdfDocumentRenderer = Await PdfDocumentRenderer.LoadAsync(TwoPagePdf())
        renderer.Dispose()
        renderer.Dispose()
        Await Assert.ThrowsExactlyAsync(Of ObjectDisposedException)(Function() renderer.RenderAsync(0, 100))
    End Function

    ''' <summary>PDF でないバイト列は読めない。Nothing は例外。</summary>
    <TestMethod>
    Public Async Function RejectsNonPdfBytes() As Task
        Dim failed As Boolean = False
        Try
            Using broken As PdfDocumentRenderer = Await PdfDocumentRenderer.LoadAsync(Encoding.ASCII.GetBytes("これは PDF ではない"))
            End Using
        Catch ex As Exception
            failed = True
        End Try
        Assert.IsTrue(failed, "PDF でないバイト列")
        Await Assert.ThrowsExactlyAsync(Of ArgumentNullException)(Function() PdfDocumentRenderer.LoadAsync(Nothing))
    End Function

End Class
