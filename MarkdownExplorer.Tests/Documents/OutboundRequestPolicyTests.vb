Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>外への要求をホストでも既定で拒む判定（04 §7。M4-289。S-12）。</summary>
<TestClass>
Public Class OutboundRequestPolicyTests

    Private Shared Function Decide(uri As String, Optional isImage As Boolean = False, Optional allowExternal As Boolean = False) As OutboundRequestPolicy.Decision
        Return OutboundRequestPolicy.Decide(uri, isImage, allowExternal)
    End Function

    ''' <summary>アプリの仮想ホスト（資産・ローカルの画像・表示中のファイル）は、どの種類でも設定でも通す。</summary>
    <TestMethod>
    Public Sub AllowsVirtualHosts()
        For Each uri As String In {"https://app.mdexplorer.example/template.html", "https://app.mdexplorer.example/lib/mermaid/mermaid.min.js",
                                   "https://file.mdexplorer.example/C%3A%5Ca.png", "https://view.mdexplorer.example/tok/a.pdf",
                                   "HTTPS://APP.MDEXPLORER.EXAMPLE/x", "https://app.mdexplorer.example:443/x", "https://app.mdexplorer.example./x",
                                   "https://app.mdexplorer.example?x=1"}
            Assert.AreEqual(OutboundRequestPolicy.Decision.Allow, Decide(uri), uri)
        Next
    End Sub

    ''' <summary>data:・blob:・about:・ブラウザの内部のスキーム（PDF のビューアなど）は通す。</summary>
    <TestMethod>
    Public Sub AllowsInternalSchemes()
        For Each uri As String In {"data:image/png;base64,AAAA", "blob:https://app.mdexplorer.example/1-2", "about:blank", "edge://pdf/x", "chrome://resources/x",
                                   "chrome-extension://mhjfbmdgcfjbbpaeojofohoefgiehjai/index.html", "chrome-untrusted://x/y", "DATA:text/plain,x"}
            Assert.AreEqual(OutboundRequestPolicy.Decision.Allow, Decide(uri), uri)
        Next
    End Sub

    ''' <summary>外へ出る要求は、設定が OFF なら画像でも拒む。</summary>
    <TestMethod>
    Public Sub DeniesExternalWhenOff()
        For Each uri As String In {"https://example.com/a.png", "http://example.com/a.png", "ws://example.com/", "wss://example.com/", "ftp://example.com/a",
                                   "file:///C:/a.png", "file://server/share/a.png", "gopher://x/", "https://app.mdexplorer.example.evil.com/x",
                                   "https://evilmdexplorer.example/x", "https://app.mdexplorer.example@evil.com/x", "https://evil.com\@app.mdexplorer.example/x",
                                   "https://evil.com/?https://app.mdexplorer.example/"}
            Assert.AreEqual(OutboundRequestPolicy.Decision.Deny, Decide(uri, isImage:=True, allowExternal:=False), uri)
            Assert.AreEqual(OutboundRequestPolicy.Decision.Deny, Decide(uri, isImage:=False, allowExternal:=False), uri)
        Next
    End Sub

    ''' <summary>外部の画像が ON のときは、https の画像だけを通す（画像以外の https・http・そのほかは拒む）。</summary>
    <TestMethod>
    Public Sub AllowsOnlyHttpsImagesWhenOn()
        Assert.AreEqual(OutboundRequestPolicy.Decision.Allow, Decide("https://example.com/a.png", isImage:=True, allowExternal:=True))
        Assert.AreEqual(OutboundRequestPolicy.Decision.Deny, Decide("https://example.com/a.png", isImage:=False, allowExternal:=True))
        Assert.AreEqual(OutboundRequestPolicy.Decision.Deny, Decide("https://example.com/x.js", isImage:=False, allowExternal:=True))
        For Each uri As String In {"http://example.com/a.png", "ws://example.com/", "ftp://example.com/a.png", "file://server/a.png"}
            Assert.AreEqual(OutboundRequestPolicy.Decision.Deny, Decide(uri, isImage:=True, allowExternal:=True), uri)
        Next
    End Sub

    ''' <summary>空・スキームのない URI は、読めない形なので拒む。</summary>
    <TestMethod>
    Public Sub DeniesEmptyAndSchemeless()
        For Each uri As String In {Nothing, "", "x.png", "//evil.example/x", ":x", "/a/b"}
            Assert.AreEqual(OutboundRequestPolicy.Decision.Deny, Decide(uri, isImage:=True, allowExternal:=True), If(uri, "(Nothing)"))
        Next
    End Sub

    ''' <summary>外部の画像のテンプレートだけが、外部の画像を読み込む表示とみなされる。</summary>
    <TestMethod>
    Public Sub RecognizesExternalImagesTemplate()
        Assert.IsTrue(PageTemplates.IsExternalImagesTemplateUri(PageTemplates.UriFor(True)))
        Assert.IsTrue(PageTemplates.IsExternalImagesTemplateUri(PageTemplates.UriFor(True, compact:=True)))
        Assert.IsFalse(PageTemplates.IsExternalImagesTemplateUri(PageTemplates.UriFor(False)))
        Assert.IsFalse(PageTemplates.IsExternalImagesTemplateUri("about:blank"))
        Assert.IsFalse(PageTemplates.IsExternalImagesTemplateUri(Nothing))
    End Sub

End Class
