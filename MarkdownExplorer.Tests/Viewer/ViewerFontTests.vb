Imports MarkdownExplorer.Core.Settings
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

    ''' <summary>設定の画面のフォントの名前（M3-39）: 空は既定、前後の空白は除く。長すぎる・「,」で並べた・制御文字は理由を返す。</summary>
    <TestMethod>
    Public Sub ValidatesFamily()
        Dim problem As String = Nothing
        Assert.AreEqual("", ViewerFont.ValidateFamily("  ", problem))
        Assert.IsNull(problem)
        Assert.AreEqual("", ViewerFont.ValidateFamily(Nothing, problem))
        Assert.AreEqual("Meiryo UI", ViewerFont.ValidateFamily(" Meiryo UI ", problem))
        Assert.IsNull(problem)
        Assert.IsNull(ViewerFont.ValidateFamily("Meiryo, Arial", problem))
        StringAssert.Contains(problem, "1 つだけ")
        Assert.IsNull(ViewerFont.ValidateFamily(New String("a"c, ViewerFont.MaxFamilyLength + 1), problem))
        StringAssert.Contains(problem, "長すぎ")
        Assert.IsNull(ViewerFont.ValidateFamily("a" & ChrW(7) & "b", problem))
        Assert.IsNotNull(problem)
    End Sub

    ''' <summary>スタイルの既定のフォント（設定の画面の見本に使う。M4-14）。読みやすさ重視は BIZ UDPゴシックから、GitHub は Segoe UI。</summary>
    <TestMethod>
    Public Sub DefaultFamiliesFollowStyle()
        CollectionAssert.AreEqual(New String() {"BIZ UDPGothic", "Meiryo", "Yu Gothic UI"}, ViewerFont.DefaultFamilies(MarkdownStyle.Readable).ToArray())
        CollectionAssert.AreEqual(New String() {"Segoe UI"}, ViewerFont.DefaultFamilies(MarkdownStyle.GitHub).ToArray())
    End Sub

End Class
