Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ビューワの文書の履歴（02 §7.3。M2-39）と、開く前の大きさの確かめ。</summary>
<TestClass>
Public Class DocumentHistoryTests

    ''' <summary>開いた順に積み、戻る・進むで行き来する。</summary>
    <TestMethod>
    Public Sub GoesBackAndForward()
        Dim history As New DocumentHistory()
        Assert.IsNull(history.Current)
        Assert.IsFalse(history.CanGoBack)
        Assert.IsFalse(history.CanGoForward)
        Assert.IsNull(history.GoBack())
        Assert.IsTrue(history.Navigate("C:\docs\a.md"))
        Assert.IsTrue(history.Navigate("C:\docs\b.md"))
        Assert.IsTrue(history.Navigate("C:\docs\c.md"))
        Assert.AreEqual("C:\docs\c.md", history.Current)
        Assert.IsTrue(history.CanGoBack)
        Assert.AreEqual("C:\docs\b.md", history.GoBack())
        Assert.AreEqual("C:\docs\a.md", history.GoBack())
        Assert.IsFalse(history.CanGoBack)
        Assert.IsNull(history.GoBack())
        Assert.AreEqual("C:\docs\b.md", history.GoForward())
        Assert.AreEqual("C:\docs\b.md", history.Current)
        Assert.IsTrue(history.CanGoForward)
    End Sub

    ''' <summary>戻った後に別の文書を開くと、進む側は捨てる。今の文書と同じなら積まない（大文字小文字は区別しない）。</summary>
    <TestMethod>
    Public Sub DropsForwardEntriesAndIgnoresSameDocument()
        Dim history As New DocumentHistory()
        history.Navigate("C:\docs\a.md")
        history.Navigate("C:\docs\b.md")
        history.GoBack()
        Assert.IsFalse(history.Navigate("C:\DOCS\A.md"), "今の文書と同じ")
        Assert.IsTrue(history.CanGoForward)
        Assert.IsTrue(history.Navigate("C:\docs\c.md"))
        Assert.IsFalse(history.CanGoForward, "進む側を捨てた")
        Assert.AreEqual("C:\docs\a.md", history.GoBack())
        Assert.ThrowsExactly(Of ArgumentException)(Function() history.Navigate(""))
    End Sub

    ''' <summary>古いものから捨てて、上限までにする。</summary>
    <TestMethod>
    Public Sub KeepsAtMostMaxEntries()
        Dim history As New DocumentHistory()
        For i As Integer = 1 To DocumentHistory.MaxEntries + 5
            history.Navigate("C:\docs\" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md")
        Next
        Dim backs As Integer = 0
        While history.CanGoBack
            history.GoBack()
            backs += 1
        End While
        Assert.AreEqual(DocumentHistory.MaxEntries - 1, backs)
        Assert.AreEqual("C:\docs\6.md", history.Current)
    End Sub

    ''' <summary>10MB を超えたら開く前に確かめる。文には名前と大きさを入れる。</summary>
    <TestMethod>
    Public Sub ConfirmsLargeDocuments()
        Assert.IsFalse(ViewerDocument.NeedsConfirmation(ViewerDocument.ConfirmBytes))
        Assert.IsTrue(ViewerDocument.NeedsConfirmation(ViewerDocument.ConfirmBytes + 1))
        StringAssert.Contains(ViewerDocument.ConfirmText("big.md", 12L * 1024 * 1024), "big.md は大きいファイルです（12.0 MB）")
        Assert.AreEqual("大きすぎるので、表示しません（300 MB。ビューワは 256 MB まで）。", ViewerDocument.TooLargeText(300L * 1024 * 1024))
    End Sub

End Class
