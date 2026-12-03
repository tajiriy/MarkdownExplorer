Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ビューワの本文のフォント・文字サイズ（M2-46a）。</summary>
<TestClass>
Public Class ViewerFontTests

    ''' <summary>設定がなければ空。フォントは引用して sans-serif を後ろに付け、文字サイズは px で範囲に収める。</summary>
    <TestMethod>
    Public Sub BuildsCss()
        Assert.AreEqual("", ViewerFont.ToCss(Nothing, Nothing))
        Assert.AreEqual("", ViewerFont.ToCss("  ", Nothing))
        Assert.AreEqual(".markdown-body { font-family: ""BIZ UDPゴシック"", sans-serif; }", ViewerFont.ToCss(" BIZ UDPゴシック ", Nothing))
        Assert.AreEqual(".markdown-body { font-size: 18px; }", ViewerFont.ToCss(Nothing, 18))
        Assert.AreEqual(".markdown-body { font-family: ""Meiryo"", sans-serif; font-size: 20px; }", ViewerFont.ToCss("Meiryo", 20))
        Assert.AreEqual(".markdown-body { font-size: 8px; }", ViewerFont.ToCss(Nothing, 1))
        Assert.AreEqual(".markdown-body { font-size: 72px; }", ViewerFont.ToCss(Nothing, 1000))
    End Sub

    ''' <summary>名前の中の " と \ はエスケープし、制御文字は除く（CSS の外へ出ない）。長すぎる名前は使わない。</summary>
    <TestMethod>
    Public Sub EscapesFamilyNames()
        Assert.AreEqual(".markdown-body { font-family: ""a\""; } body { color: red; \\"", sans-serif; }", ViewerFont.ToCss("a""; } body { color: red; \", Nothing))
        Assert.AreEqual(".markdown-body { font-family: ""ab"", sans-serif; }", ViewerFont.ToCss("a" & vbLf & "b" & ChrW(0), Nothing))
        Assert.AreEqual("", ViewerFont.ToCss(New String("x"c, ViewerFont.MaxFamilyLength + 1), Nothing))
    End Sub

End Class
