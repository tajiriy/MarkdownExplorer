Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>表示中のファイル自体の URL（04 §7、M2-07a）。</summary>
<TestClass>
Public Class ViewTargetTests

    Private Shared Function Resolve(target As ViewTarget, url As String) As String
        Dim path As String = Nothing
        Dim allowCloudDownload As Boolean
        Return If(target.TryResolve(url, path, allowCloudDownload), path, Nothing)
    End Function

    ''' <summary>発行した URL は、そのパスに戻る（名前の後・「?」「#」の後は見ない）。URL の最後に、符号化した名前を付ける。</summary>
    <TestMethod>
    Public Sub ResolvesIssuedUrls()
        Dim target As New ViewTarget()
        Dim url As String = target.Issue("C:\docs\報告 #1.pdf")
        StringAssert.StartsWith(url, VirtualHosts.ViewOrigin)
        StringAssert.EndsWith(url, "/" & Uri.EscapeDataString("報告 #1.pdf"))
        Assert.AreEqual("C:\docs\報告 #1.pdf", Resolve(target, url))
        Assert.AreEqual("C:\docs\報告 #1.pdf", Resolve(target, url & "#page=2"))
        Dim token As String = url.Substring(VirtualHosts.ViewOrigin.Length).Split("/"c)(0)
        Assert.AreEqual(32, token.Length)
        Assert.AreEqual("C:\docs\報告 #1.pdf", Resolve(target, VirtualHosts.ViewOrigin & token))
        Assert.AreEqual("C:\docs\報告 #1.pdf", Resolve(target, VirtualHosts.ViewOrigin.ToUpperInvariant() & token & "?x=1"))
        Assert.AreEqual("C:\docs\報告 #1.pdf", Resolve(target, VirtualHosts.ViewOrigin & token & "/other-name.pdf"), "名前は見ない")
    End Sub

    ''' <summary>表示対象が変わると（発行し直す・取り消す）、古い URL は使えない。トークンは毎回違い、別の WebView2 の URL も使えない。</summary>
    <TestMethod>
    Public Sub InvalidatesOldUrlsWhenTheTargetChanges()
        Dim target As New ViewTarget()
        Dim first As String = target.Issue("C:\docs\a.pdf")
        Dim second As String = target.Issue("C:\docs\b.png")
        Assert.AreNotEqual(first.Split("/"c)(3), second.Split("/"c)(3), "トークンは毎回違う")
        Assert.IsNull(Resolve(target, first))
        Assert.AreEqual("C:\docs\b.png", Resolve(target, second))
        target.Revoke()
        Assert.IsNull(Resolve(target, second))
        Dim other As New ViewTarget()
        Dim otherUrl As String = other.Issue("C:\docs\c.pdf")
        Assert.IsNull(Resolve(target, otherUrl))
        target.Issue("C:\docs\a.pdf")
        Assert.IsNull(Resolve(target, first), "同じパスを発行し直しても、前の URL は使えない")
    End Sub

    ''' <summary>ほかの URL・空のトークン・大文字小文字の違うトークンは使えない。何も発行していなければ使えない。</summary>
    <TestMethod>
    Public Sub RejectsOtherUrls()
        Dim target As New ViewTarget()
        Assert.IsNull(Resolve(target, VirtualHosts.ViewOrigin & "0123456789abcdef0123456789abcdef"))
        Dim url As String = target.Issue("C:\docs\a.pdf")
        Dim token As String = url.Substring(VirtualHosts.ViewOrigin.Length).Split("/"c)(0)
        For Each candidate As String In {Nothing, "", VirtualHosts.ViewOrigin, VirtualHosts.ViewOrigin & "/" & token, VirtualHosts.ViewOrigin & "favicon.ico",
                                         VirtualHosts.ViewOrigin & token.ToUpperInvariant(), VirtualHosts.FileOrigin & token, "https://view.mdexplorer.example.evil.com/" & token,
                                         "http://view.mdexplorer.example/" & token}
            Assert.IsNull(Resolve(target, candidate), If(candidate, "(Nothing)"))
        Next
    End Sub

    ''' <summary>クラウドのみのファイルを読んでよいかを、発行した URL ごとに持つ。</summary>
    <TestMethod>
    Public Sub KeepsCloudDownloadPermission()
        Dim target As New ViewTarget()
        Dim path As String = Nothing
        Dim allow As Boolean
        Assert.IsTrue(target.TryResolve(target.Issue("C:\a.pdf"), path, allow))
        Assert.IsFalse(allow)
        Assert.IsTrue(target.TryResolve(target.Issue("C:\a.pdf", allowCloudDownload:=True), path, allow))
        Assert.IsTrue(allow)
    End Sub

    ''' <summary>表示中のファイル自体として返す種類は、画像と PDF（拡張子で決める）。</summary>
    <TestMethod>
    Public Sub ChoosesViewMimeTypes()
        Assert.AreEqual("application/pdf", ContentPolicy.ViewMimeType("C:\a.PDF"))
        Assert.AreEqual("image/svg+xml", ContentPolicy.ViewMimeType("C:\a.svg"))
        Assert.AreEqual("image/png", ContentPolicy.ViewMimeType("\\nas\share\a.png"))
        For Each name As String In {"C:\a.html", "C:\a.md", "C:\a.exe", "C:\a", "C:\a.pdf.lnk"}
            Assert.IsNull(ContentPolicy.ViewMimeType(name), name)
        Next
    End Sub

    ''' <summary>
    ''' 表示中のファイル自体の要求に応えるか（M2-07a・M2-33）。画像（SVG を含む）は画像としての読み込みにだけ応え、文書として開く要求・遷移は断る。
    ''' PDF は内蔵のビューアのどの要求にも応え、遷移も許す。返さない種類には応えない。
    ''' </summary>
    <TestMethod>
    Public Sub AllowsViewRequestsByKind()
        Dim svg As String = ContentPolicy.ViewMimeType("C:\a.svg")
        Assert.IsTrue(ContentPolicy.AllowsViewRequest(svg, isImageRequest:=True))
        Assert.IsFalse(ContentPolicy.AllowsViewRequest(svg, isImageRequest:=False), "SVG を文書として開く要求は断る")
        Assert.IsFalse(ContentPolicy.AllowsViewNavigation(svg), "SVG への遷移は断る")
        Dim png As String = ContentPolicy.ViewMimeType("C:\a.png")
        Assert.IsTrue(ContentPolicy.AllowsViewRequest(png, isImageRequest:=True))
        Assert.IsFalse(ContentPolicy.AllowsViewRequest(png, isImageRequest:=False))
        Assert.IsFalse(ContentPolicy.AllowsViewNavigation(png))
        Dim pdf As String = ContentPolicy.ViewMimeType("C:\a.pdf")
        Assert.IsTrue(ContentPolicy.AllowsViewRequest(pdf, isImageRequest:=False))
        Assert.IsTrue(ContentPolicy.AllowsViewNavigation(pdf))
        Assert.IsFalse(ContentPolicy.AllowsViewRequest(ContentPolicy.ViewMimeType("C:\a.html"), isImageRequest:=True))
        Assert.IsFalse(ContentPolicy.AllowsViewNavigation(Nothing))
    End Sub

End Class
