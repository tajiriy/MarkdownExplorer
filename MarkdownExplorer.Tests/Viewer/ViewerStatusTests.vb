Imports System.Globalization
Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ビューワのステータスバーに出す文字（03 §2 の (5)。M2-39a）。</summary>
<TestClass>
Public Class ViewerStatusTests

    ''' <summary>文字コード・大きさ・更新日時（地方時）。わからない値は空。</summary>
    <TestMethod>
    Public Sub DescribesDocument()
        Dim modified As New DateTime(2026, 12, 2, 1, 20, 0, DateTimeKind.Utc)
        Dim status As ViewerStatus = ViewerStatus.For("UTF-8", 12345, modified)
        Assert.AreEqual("UTF-8", status.EncodingText)
        Assert.AreEqual("12.0 KB", status.SizeText)
        Assert.AreEqual("更新 " & modified.ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture), status.ModifiedText)
        Dim unknown As ViewerStatus = ViewerStatus.For(Nothing, -1, DateTime.MinValue)
        Assert.AreEqual("", unknown.EncodingText)
        Assert.AreEqual("0 バイト", unknown.SizeText)
        Assert.AreEqual("", unknown.ModifiedText)
        Assert.AreEqual("", ViewerStatus.Empty.SizeText)
    End Sub

End Class
