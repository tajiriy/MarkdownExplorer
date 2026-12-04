Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>リンク・画像の URL の書き換え（04 §7、M2-16）。</summary>
<TestClass>
Public Class UrlRewriterTests

    Private Const Document As String = "C:\docs\guide\readme.md"
    Private Const ShareDocument As String = "\\nas\share\docs\readme.md"

    Private Shared Function Local(path As String, Optional fragment As String = Nothing) As String
        Return LocalFileUrl.FromPath(path, fragment)
    End Function

    ''' <summary>相対パス（./・../・%20 の符号化・/ の区切り・末尾の / のフォルダ）を、文書のフォルダを基準に絶対パスにして仮想 URL にする。</summary>
    <TestMethod>
    Public Sub ResolvesRelativePaths()
        Dim expected As New Dictionary(Of String, String) From {
            {"img/a.png", "C:\docs\guide\img\a.png"}, {"./img/a.png", "C:\docs\guide\img\a.png"}, {"../a.png", "C:\docs\a.png"},
            {"../../../../a.png", "C:\a.png"}, {"my%20file.png", "C:\docs\guide\my file.png"}, {"my file.png", "C:\docs\guide\my file.png"},
            {"画像/図 1.png", "C:\docs\guide\画像\図 1.png"}, {"sub/", "C:\docs\guide\sub\"}, {"img\a.png", "C:\docs\guide\img\a.png"},
            {"%zz.png", "C:\docs\guide\%zz.png"}}
        For Each pair As KeyValuePair(Of String, String) In expected
            Assert.AreEqual(Local(pair.Value), UrlRewriter.RewriteUrl(pair.Key, Document, isImage:=True), pair.Key)
        Next
    End Sub

    ''' <summary>「?」の後は捨てる。「#」の後は、リンクなら見出しとして残し、画像なら捨てる。</summary>
    <TestMethod>
    Public Sub DropsQueriesAndImageFragments()
        Assert.AreEqual(Local("C:\docs\guide\a.svg"), UrlRewriter.RewriteUrl("a.svg#gh-dark-mode-only", Document, isImage:=True))
        Assert.AreEqual(Local("C:\docs\guide\a.png"), UrlRewriter.RewriteUrl("a.png?v=2", Document, isImage:=True))
        Assert.AreEqual(Local("C:\docs\guide\other.md", "見出し 1"), UrlRewriter.RewriteUrl("other.md#%E8%A6%8B%E5%87%BA%E3%81%97%201", Document, isImage:=False))
        Assert.AreEqual(Local("C:\docs\guide\other.md", "sec"), UrlRewriter.RewriteUrl("other.md?x=1#sec", Document, isImage:=False))
        Assert.AreEqual(Local("C:\docs\guide\other.md"), UrlRewriter.RewriteUrl("other.md#", Document, isImage:=False))
    End Sub

    ''' <summary>
    ''' ルートからのパスは文書のドライブ・共有の直下、ドライブ相対は同じドライブなら文書のフォルダ・違うならその直下を基準にする（カレントディレクトリは使わない）。
    ''' 絶対パス・UNC はそのまま（区切りをそろえ、.. を解決する）。
    ''' </summary>
    <TestMethod>
    Public Sub ResolvesRootedAndAbsolutePaths()
        Assert.AreEqual(Local("C:\img.png"), UrlRewriter.RewriteUrl("/img.png", Document, isImage:=True))
        Assert.AreEqual(Local("\\nas\share\img.png"), UrlRewriter.RewriteUrl("/img.png", ShareDocument, isImage:=True))
        Assert.AreEqual(Local("\\nas\share\docs\img\a.png"), UrlRewriter.RewriteUrl("img/a.png", ShareDocument, isImage:=True))
        Assert.AreEqual(Local("C:\docs\guide\img.png"), UrlRewriter.RewriteUrl("C:img.png", Document, isImage:=True))
        Assert.AreEqual(Local("D:\img.png"), UrlRewriter.RewriteUrl("D:img.png", Document, isImage:=True))
        Assert.AreEqual(Local("D:\abs\a.png"), UrlRewriter.RewriteUrl("D:\abs\a.png", Document, isImage:=True))
        Assert.AreEqual(Local("D:\abs\a.png"), UrlRewriter.RewriteUrl("D:/abs/sub/../a.png", Document, isImage:=True))
        Assert.AreEqual(Local("\\other\share\x.png"), UrlRewriter.RewriteUrl("\\other\share\x.png", Document, isImage:=True))
        Assert.AreEqual(Local("C:\docs\a.png"), UrlRewriter.RewriteUrl("file:///C:/docs/a.png", Document, isImage:=True))
        Assert.AreEqual(Local("C:\docs\a b.png"), UrlRewriter.RewriteUrl("file:///C:/docs/a%20b.png", Document, isImage:=True))
        ' 絶対パスは、文書のパスがなくても書き換える
        Assert.AreEqual(Local("D:\abs\a.png"), UrlRewriter.RewriteUrl("D:\abs\a.png", Nothing, isImage:=True))
    End Sub

    ''' <summary>スキームのある URL、「#」だけのリンク、空、ホスト付きの file: はそのまま。</summary>
    <TestMethod>
    Public Sub KeepsUrlsWithSchemesAndAnchors()
        For Each url As String In {"https://example.com/a.png?x=1#y", "http://example.com/", "mailto:a@example.com", "data:image/png;base64,AAAA",
                                   "#見出し", "", "   ", "file://nas/share/a.png", "javascript:alert(1)", "ms-settings:", "img:x.png"}
            Assert.AreEqual(url, UrlRewriter.RewriteUrl(url, Document, isImage:=False), url)
        Next
        Assert.IsNull(UrlRewriter.RewriteUrl(Nothing, Document, isImage:=False))
    End Sub

    ''' <summary>
    ''' 書き換えられないもの（使えない文字・途中の「:」・文書のパスがないときの相対パス・プロトコル相対）は、そのリンクだけを無効にする（例外にしない）。
    ''' </summary>
    <TestMethod>
    Public Sub InvalidatesUnresolvableUrls()
        For Each url As String In {"a<b.png", "dir/a:b.png", "a|b.png", "//example.com/a.png", "//nas/share/a.png"}
            Assert.AreEqual(UrlRewriter.InvalidUrl, UrlRewriter.RewriteUrl(url, Document, isImage:=True), url)
        Next
        Assert.AreEqual(UrlRewriter.InvalidUrl, UrlRewriter.RewriteUrl("a.png", Nothing, isImage:=True))
        Assert.AreEqual(UrlRewriter.InvalidUrl, UrlRewriter.RewriteUrl("/a.png", Nothing, isImage:=True))
    End Sub

    ''' <summary>
    ''' file: の URL: ドライブのないもの（file:/dir/a.png）はルートからのパスと同じく文書のドライブ・共有の直下、.. と %2e は解決する。
    ''' ホスト付き（UNC の形の file://///server/share を含む）はそのまま。文書のパスが相対・ないときの相対パスは無効（カレントディレクトリは使わない）。
    ''' </summary>
    <TestMethod>
    Public Sub ResolvesFileUrlsWithoutTheCurrentDirectory()
        Assert.AreEqual(Local("C:\dir\a.png"), UrlRewriter.RewriteUrl("file:///dir/a.png", Document, isImage:=True))
        Assert.AreEqual(Local("\\nas\share\dir\a.png"), UrlRewriter.RewriteUrl("file:///dir/a.png", ShareDocument, isImage:=True))
        ' URL として読めないもの（file:/dir、スラッシュ 1 つ）は無効
        Assert.AreEqual(UrlRewriter.InvalidUrl, UrlRewriter.RewriteUrl("file:/dir/a.png", Document, isImage:=True))
        Assert.AreEqual(Local("C:\b.png"), UrlRewriter.RewriteUrl("file:///C:/a/../b.png", Document, isImage:=True))
        Assert.AreEqual(Local("C:\b.png"), UrlRewriter.RewriteUrl("file:///C:/a/%2e%2e/b.png", Document, isImage:=True))
        Assert.AreEqual(Local("D:\img.png"), UrlRewriter.RewriteUrl("/img.png", "D:\docs\a.md", isImage:=True))
        For Each url As String In {"file://nas/share/x.png", "file://///nas/share/x.png"}
            Dim result As String = UrlRewriter.RewriteUrl(url, Document, isImage:=True)
            Assert.IsTrue(result = url OrElse result = UrlRewriter.InvalidUrl, url & " → " & result)
        Next
        For Each relativeDocument As String In {"docs\readme.md", "readme.md", "\docs\readme.md"}
            Assert.AreEqual(UrlRewriter.InvalidUrl, UrlRewriter.RewriteUrl("a.png", relativeDocument, isImage:=True), relativeDocument)
            Assert.AreEqual(UrlRewriter.InvalidUrl, UrlRewriter.RewriteUrl("file:///a.png", relativeDocument, isImage:=True), relativeDocument)
        Next
        Assert.AreEqual(UrlRewriter.InvalidUrl, UrlRewriter.RewriteUrl("file:///a.png", Nothing, isImage:=True))
    End Sub

    ''' <summary>
    ''' 書き換えと許可規則（M2-06）を合わせて、かいくぐりがない: 危険な書き方は、無効になるか、戻したパスを ContentPolicy が受け付けない。
    ''' UNC の文書から .. で共有の外へは出られない。
    ''' </summary>
    <TestMethod>
    Public Sub DoesNotOpenWaysAroundTheContentPolicy()
        For Each url As String In {"%5C%5C%3F%5CGLOBALROOT%5CDevice%5CMup%5Cevil%5Cs%5Ca.png", "\\?\C:\a\..\..\x.png", "\\.\C:\x.png", "\\.\pipe\x",
                                   "nul.png", "img/con.png", "img/COM1", "\\nas", "a%0Ab.png", "a%00b.png", "java%09script:alert(1)", "a.png%3Astream",
                                   "img/a.png:stream"}
            For Each baseDocument As String In {Document, ShareDocument}
                Dim result As String = UrlRewriter.RewriteUrl(url, baseDocument, isImage:=True)
                If result = UrlRewriter.InvalidUrl Then Continue For
                Dim path As String = Nothing
                Dim fragment As String = Nothing
                Assert.IsTrue(LocalFileUrl.TryGetPath(result, path, fragment), url & " → " & result)
                Assert.IsFalse(ContentPolicy.IsAcceptedPath(path), url & " → " & path)
            Next
        Next
        ' UNC の文書から .. をいくつ重ねても、共有の中（共有の判定を通る）
        Dim escaped As String = UrlRewriter.RewriteUrl("../../../../../x.png", ShareDocument, isImage:=True)
        Dim resolved As String = Nothing
        Dim ignored As String = Nothing
        Assert.IsTrue(LocalFileUrl.TryGetPath(escaped, resolved, ignored))
        Assert.AreEqual("\\nas\share\x.png", resolved)
        Assert.IsTrue(ContentPolicy.CheckLocalFile(resolved, ShareDocument).IsAllowed)
        ' 書き換えた %2e%2e は、ローカルの文書のドライブの中で解決する（ローカルの画像は読み込んでよい）
        Assert.AreEqual(Local("C:\a.png"), UrlRewriter.RewriteUrl("%2e%2e/%2e%2e/%2e%2e/a.png", Document, isImage:=True))
    End Sub

    ''' <summary>長いパス（260 文字を超える）も書き換える（01 §7.3）。</summary>
    <TestMethod>
    Public Sub HandlesLongPaths()
        Dim folder As String = "C:\" & String.Join("\", Enumerable.Repeat(New String("a"c, 50), 6))
        Dim longDocument As String = folder & "\readme.md"
        Dim result As String = UrlRewriter.RewriteUrl("img/" & New String("b"c, 60) & ".png", longDocument, isImage:=True)
        Dim path As String = Nothing
        Dim fragment As String = Nothing
        Assert.IsTrue(LocalFileUrl.TryGetPath(result, path, fragment))
        Assert.AreEqual(folder & "\img\" & New String("b"c, 60) & ".png", path)
        Assert.IsTrue(path.Length > 300)
    End Sub

    ''' <summary>文書の構文木の、リンク・画像（参照形式を含む）の URL を書き換える。生の HTML の中は書き換えない（サニタイズの段階で行う。M2-17）。</summary>
    <TestMethod>
    Public Sub RewritesLinksAndImagesInDocuments()
        Dim source As String = "![図](img/a.png) [他の文書](other.md#sec) [外](https://example.com/) [参照][r]" & vbLf & vbLf &
                               "[r]: sub/c.md" & vbLf & vbLf & "<img src=""raw.png"">"
        Dim html As String = MarkdownConverter.ToHtml(source, Document)
        StringAssert.Contains(html, "<img src=""" & Local("C:\docs\guide\img\a.png") & """ alt=""図"" />")
        StringAssert.Contains(html, "<a href=""" & Local("C:\docs\guide\other.md", "sec") & """>他の文書</a>")
        StringAssert.Contains(html, "<a href=""https://example.com/"">外</a>")
        StringAssert.Contains(html, "<a href=""" & Local("C:\docs\guide\sub\c.md") & """>参照</a>")
        StringAssert.Contains(html, "<img src=""raw.png"">")
        ' 文書のパスを渡さない変換は、書き換えない
        StringAssert.Contains(MarkdownConverter.ToHtml(source), "<img src=""img/a.png"" alt=""図"" />")
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() UrlRewriter.Rewrite(Nothing, Document))
    End Sub

End Class
