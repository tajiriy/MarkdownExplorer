Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>リンク・資源の許可規則（04 §7.1、M2-06）と、ローカルファイルの仮想 URL。</summary>
<TestClass>
Public Class ContentPolicyTests

    Private Const LocalDocument As String = "C:\docs\readme.md"
    Private Const ShareDocument As String = "\\nas\share\docs\readme.md"
    Private Shared ReadOnly MarkdownExtensions As String() = {".md", ".markdown"}

    ''' <summary>受け付けるのは、ドライブの絶対パスと UNC（共有名まで）だけ。ドライブの直下・共有の直下・末尾の区切りも受け付ける。</summary>
    <TestMethod>
    Public Sub AcceptsDriveAndUncPaths()
        For Each path As String In {"C:\docs\a.png", "c:\", "D:\docs\", "C:\日本語 フォルダ\図 1.png", "\\nas\share\a.png", "\\nas\share", "\\nas\share\dir\",
                                    "\\192.168.1.10\share$\a.png", "C:\a\.gitignore"}
            Assert.IsTrue(ContentPolicy.IsAcceptedPath(path), path)
        Next
    End Sub

    ''' <summary>
    ''' デバイスの形（共有の判定をすり抜けて外部へ接続できる）、相対・ドライブ相対、上の階層へ出る区間（Win32 が整えると「..」になるものを含む）、
    ''' 空の区間、代替データストリーム、使えない文字、デバイス名は受け付けない（技術検証 T1）。
    ''' </summary>
    <TestMethod>
    Public Sub RejectsDeviceRelativeAndEscapingPaths()
        For Each path As String In {Nothing, "", "\\?\C:\a.png", "\\?\UNC\nas\share\a.png", "\\?\GLOBALROOT\Device\Mup\evil\share\a.png", "\\.\C:\a.png",
                                    "\\.\pipe\x", "\\nas", "\\nas\", "\\\share\a.png", "C:a.png", "a.png", "\a.png", "/a.png", "C:/a.png", "C:\a/b.png",
                                    "C:\a\..\b.png", "C:\a\.\b.png", "\\nas\share\..\other\a.png", "\\nas\share\.. \other\a.png", "\\nas\share\...\a.png",
                                    "\\nas\..\a.png", "C:\a\b.png.", "C:\a\b.png ", "C:\a\\b.png", "C:\a\b.png:stream", "C:\a\b.png::$DATA", "\\nas:445\share\a.png",
                                    "C:\a\b<1>.png", "C:\a\b|.png", "C:\a\b*.png", "C:\a\b?.png", "C:\a\b"".png", "C:\a\b" & ChrW(1) & ".png", "C:\a\b" & vbTab & ".png",
                                    "C:\a\nul.png", "C:\a\CON", "C:\a\com1.txt", "C:\a\LPT9", "C:\a\conout$", "\\nas\share\aux .png", "C:\a\COM" & ChrW(&HB9) & ".png",
                                    "C:\a\lpt" & ChrW(&HB3), "C:\a\b" & ChrW(&H7F) & ".png", "C:\a\b" & ChrW(&H85) & ".png"}
            Assert.IsFalse(ContentPolicy.IsAcceptedPath(path), If(path, "(Nothing)"))
        Next
    End Sub

    ''' <summary>
    ''' UNC のサーバー名の書き方（WebDAV の @SSL・ポート、管理共有）は形としては受け付け、共有の判定で別の共有として扱う（リンクは確かめ、画像は読み込まない）。
    ''' </summary>
    <TestMethod>
    Public Sub TreatsUncServerFormsAsOtherShares()
        For Each path As String In {"\\nas@SSL\share\a.png", "\\nas@8080\share\a.png", "\\nas@SSL@443\DavWWWRoot\a.png", "\\localhost\C$\a.png"}
            Assert.IsTrue(ContentPolicy.IsAcceptedPath(path), path)
            Assert.IsTrue(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath(path), ShareDocument).RequiresConfirmation, path)
            Assert.IsFalse(ContentPolicy.CheckLocalFile(path, ShareDocument).IsAllowed, path)
            Assert.IsFalse(ContentPolicy.CheckLocalFile(path, LocalDocument).IsAllowed, path)
        Next
    End Sub

    ''' <summary>仮想ホストの判定（大文字・小文字と、末尾の「.」を区別しない。似た名前の外部のホストは仮想ホストではない）。</summary>
    <TestMethod>
    Public Sub RecognizesVirtualHosts()
        For Each host As String In {"app.mdexplorer.example", "FILE.MDEXPLORER.EXAMPLE", "view.mdexplorer.example.", "mdexplorer.example", "x.y.mdexplorer.example"}
            Assert.IsTrue(VirtualHosts.IsVirtualHost(host), host)
        Next
        For Each host As String In {Nothing, "", "example", "mdexplorer.example.evil.com", "evilmdexplorer.example", "file.mdexplorer.example.evil.com"}
            Assert.IsFalse(VirtualHosts.IsVirtualHost(host), If(host, "(Nothing)"))
        Next
    End Sub

    ''' <summary>UNC の共有（\\server\share）。UNC でなければ Nothing。</summary>
    <TestMethod>
    Public Sub FindsShareOfUncPaths()
        Assert.AreEqual("\\nas\share", ContentPolicy.ShareOf("\\nas\share\docs\a.md"))
        Assert.AreEqual("\\nas\share", ContentPolicy.ShareOf("\\nas\share"))
        Assert.IsNull(ContentPolicy.ShareOf("C:\docs\a.md"))
        Assert.IsNull(ContentPolicy.ShareOf("\\nas"))
        Assert.IsNull(ContentPolicy.ShareOf(Nothing))
    End Sub

    ''' <summary>仮想 URL は、パス全体を 1 つの区間として符号化し、「?」の後を捨て、「#」の後を fragment として戻す。仮想 URL でなければ False。</summary>
    <TestMethod>
    Public Sub RoundTripsLocalFileUrls()
        For Each path As String In {"C:\docs\a b#1%20?.md", "\\nas\share\図\a.png", "D:\"}
            Dim url As String = LocalFileUrl.FromPath(path)
            StringAssert.StartsWith(url, VirtualHosts.FileOrigin)
            Assert.AreEqual(-1, url.IndexOf("\"c), url)
            Dim back As String = Nothing
            Dim fragment As String = Nothing
            Assert.IsTrue(LocalFileUrl.TryGetPath(url, back, fragment))
            Assert.AreEqual(path, back)
            Assert.IsNull(fragment)
        Next
        Dim path2 As String = Nothing
        Dim fragment2 As String = Nothing
        Assert.IsTrue(LocalFileUrl.TryGetPath(LocalFileUrl.FromPath("C:\docs\b.md", "見出し 1"), path2, fragment2))
        Assert.AreEqual("C:\docs\b.md", path2)
        Assert.AreEqual("見出し 1", fragment2)
        Assert.IsTrue(LocalFileUrl.TryGetPath("HTTPS://FILE.MDEXPLORER.EXAMPLE/C%3A%5Ca.png?v=2#x", path2, fragment2))
        Assert.AreEqual("C:\a.png", path2)
        Assert.AreEqual("x", fragment2)
        Assert.IsFalse(LocalFileUrl.TryGetPath("https://file.mdexplorer.example.evil.com/C%3A%5Ca.png", path2, fragment2))
        Assert.IsFalse(LocalFileUrl.TryGetPath("https://app.mdexplorer.example/a.png", path2, fragment2))
        Assert.IsFalse(LocalFileUrl.TryGetPath(Nothing, path2, fragment2))
        Assert.IsNull(path2)
    End Sub

    ''' <summary>リンクの表: 「#見出し」は本文の中、ローカルのファイル・フォルダは Local（Markdown・フォルダ・その他は呼び出し側が決める）。</summary>
    <TestMethod>
    Public Sub ClassifiesAnchorsAndLocalLinks()
        Dim anchor As LinkTarget = ContentPolicy.ClassifyLink("#user-content-%E8%A6%8B%E5%87%BA%E3%81%97", LocalDocument)
        Assert.AreEqual(LinkKind.Anchor, anchor.Kind)
        Assert.AreEqual("user-content-見出し", anchor.Fragment)
        Dim local As LinkTarget = ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("C:\docs\other.md", "sec"), LocalDocument)
        Assert.AreEqual(LinkKind.Local, local.Kind)
        Assert.AreEqual("C:\docs\other.md", local.Path)
        Assert.AreEqual("sec", local.Fragment)
        Assert.IsFalse(local.RequiresConfirmation)
        Assert.IsNull(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("C:\docs\"), LocalDocument).Fragment)
        ' 受け付けない形のパスは何もしない
        Dim device As LinkTarget = ContentPolicy.ClassifyLink(VirtualHosts.FileOrigin & Uri.EscapeDataString("\\?\GLOBALROOT\Device\Mup\evil\s\a.md"), LocalDocument)
        Assert.AreEqual(LinkKind.Ignored, device.Kind)
        Assert.IsNotNull(device.Reason)
    End Sub

    ''' <summary>UNC パスで、表示中の文書と異なる共有を指すものは、開く前に確かめる（ローカルの文書から UNC を指すときも）。</summary>
    <TestMethod>
    Public Sub RequiresConfirmationForOtherShares()
        Assert.IsFalse(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("\\nas\share\docs\b.md"), ShareDocument).RequiresConfirmation)
        Assert.IsFalse(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("\\NAS\SHARE\b.md"), ShareDocument).RequiresConfirmation, "大文字・小文字は区別しない")
        Assert.IsTrue(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("\\nas\other\b.md"), ShareDocument).RequiresConfirmation)
        Assert.IsTrue(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("\\evil\share\b.md"), ShareDocument).RequiresConfirmation)
        Assert.IsTrue(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("\\nas\share\b.md"), LocalDocument).RequiresConfirmation)
        Assert.IsTrue(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("\\nas\share\b.md"), Nothing).RequiresConfirmation)
        Assert.IsFalse(ContentPolicy.ClassifyLink(LocalFileUrl.FromPath("C:\a.md"), ShareDocument).RequiresConfirmation, "ローカルのパスは確かめない")
    End Sub

    ''' <summary>http・https・mailto は既定のアプリで開く。アプリの仮想ホストと、それ以外のスキーム、添付を指定した mailto（M2-26）は何もしない。</summary>
    <TestMethod>
    Public Sub ClassifiesExternalAndIgnoredLinks()
        Dim expected As New Dictionary(Of String, String) From {
            {"https://example.com/a?b=1#c", "https://example.com/a?b=1#c"}, {"http://example.com/", "http://example.com/"},
            {"HTTPS://EXAMPLE.COM/", "https://example.com/"}, {" mailto:someone@example.com ", "mailto:someone@example.com"},
            {"https://example.com/%E6%97%A5%E6%9C%AC", "https://example.com/%E6%97%A5%E6%9C%AC"},
            {"mailto:a@example.com?subject=hi&body=x", "mailto:a@example.com?subject=hi&body=x"}}
        For Each pair As KeyValuePair(Of String, String) In expected
            Dim target As LinkTarget = ContentPolicy.ClassifyLink(pair.Key, LocalDocument)
            Assert.AreEqual(LinkKind.External, target.Kind, pair.Key)
            Assert.AreEqual(pair.Value, target.Uri, pair.Key)
        Next
        For Each href As String In {Nothing, "", "   ", "javascript:alert(1)", "JavaScript:alert(1)", "vbscript:msgbox(1)", "file://nas/share/a.md", "file:///C:/a.md",
                                    "ms-settings:", "ms-msdt:/id", "search-ms:query=x", "data:text/html,<p>x</p>", "\\nas\share\a.md", "C:\a.md", "//nas/share/a.md",
                                    "a.md", "https://app.mdexplorer.example/template.html", "https://view.mdexplorer.example/token", "https://MDEXPLORER.EXAMPLE/",
                                    "http://file.mdexplorer.example/C%3A%5Ca.md", "https://file.mdexplorer.example:444/C%3A%5Ca.md", "https://app.mdexplorer.example./x",
                                    "https://example.com/a b", "https://example.com/a" & vbLf & "b", "mailto:a@example.com" & vbCrLf & "Bcc: x@example.com",
                                    "https://example.com/" & vbTab & "a", "https://example.com/" & ChrW(&H85) & "a",
                                    "mailto:a@example.com?attach=C:\secret.txt", "mailto:a@example.com?subject=x&Attachment=%2Fetc%2Fpasswd",
                                    "mailto:a@example.com?%61ttach=x", "mailto:a@example.com?body=x;attach=y"}
            Dim target As LinkTarget = ContentPolicy.ClassifyLink(href, LocalDocument)
            Assert.AreEqual(LinkKind.Ignored, target.Kind, If(href, "(Nothing)"))
            Assert.IsFalse(String.IsNullOrEmpty(target.Reason), If(href, "(Nothing)"))
        Next
    End Sub

    ''' <summary>ローカルのリンク: フォルダはエクスプローラで開き、Markdown はビューワで開き、その他のファイルは選んだ状態で開く（実行しない）。</summary>
    <TestMethod>
    Public Sub DecidesLocalLinkActions()
        Assert.AreEqual(LocalLinkAction.OpenFolder, ContentPolicy.DecideLocalLink("C:\docs", True, MarkdownExtensions))
        Assert.AreEqual(LocalLinkAction.OpenFolder, ContentPolicy.DecideLocalLink("C:\docs\notes.md", True, MarkdownExtensions), "名前が .md のフォルダ")
        Assert.AreEqual(LocalLinkAction.OpenMarkdown, ContentPolicy.DecideLocalLink("C:\docs\a.MD", False, MarkdownExtensions))
        Assert.AreEqual(LocalLinkAction.OpenMarkdown, ContentPolicy.DecideLocalLink("\\nas\share\a.markdown", False, MarkdownExtensions))
        Assert.AreEqual(LocalLinkAction.RevealFile, ContentPolicy.DecideLocalLink("C:\docs\setup.exe", False, MarkdownExtensions))
        Assert.AreEqual(LocalLinkAction.RevealFile, ContentPolicy.DecideLocalLink("C:\docs\a.mdx", False, MarkdownExtensions))
        Assert.AreEqual(LocalLinkAction.RevealFile, ContentPolicy.DecideLocalLink("C:\docs\Makefile", False, MarkdownExtensions))
        Assert.AreEqual(LocalLinkAction.RevealFile, ContentPolicy.DecideLocalLink("C:\docs\a.md", False, Nothing))
    End Sub

    ''' <summary>資源の表: data: の画像・アプリの資産・ローカルの画像は読み込む。https: は設定に従い、http:・file:・そのほかは読み込まない。</summary>
    <TestMethod>
    Public Sub ChecksImageSources()
        Assert.IsTrue(ContentPolicy.CheckImageSource("data:image/png;base64,iVBORw0KGgo=", LocalDocument, False).IsAllowed)
        Assert.IsTrue(ContentPolicy.CheckImageSource("DATA:image/svg+xml,<svg/>", LocalDocument, False).IsAllowed)
        Assert.IsTrue(ContentPolicy.CheckImageSource("https://app.mdexplorer.example/icons/a.svg", LocalDocument, False).IsAllowed)
        Dim local As ResourceCheck = ContentPolicy.CheckImageSource(LocalFileUrl.FromPath("C:\docs\img\a.png"), LocalDocument, False)
        Assert.IsTrue(local.IsAllowed)
        Assert.AreEqual("C:\docs\img\a.png", local.LocalPath)
        Assert.AreEqual("image/png", local.MimeType)
        Assert.IsFalse(ContentPolicy.CheckImageSource("https://example.com/a.png", LocalDocument, False).IsAllowed)
        Assert.IsTrue(ContentPolicy.CheckImageSource("https://example.com/a.png", LocalDocument, True).IsAllowed)
        ' 仮想ホストに似た外部のホストは、外部の画像として扱う
        Assert.IsFalse(ContentPolicy.CheckImageSource("https://file.mdexplorer.example.evil.com/C%3A%5Ca.png", LocalDocument, False).IsAllowed)
        For Each src As String In {Nothing, "", "http://example.com/a.png", "file:///C:/docs/a.png", "file://nas/share/a.png", "https://view.mdexplorer.example/token",
                                   "data:text/html,<script>x</script>", "javascript:alert(1)", "C:\docs\a.png", "\\evil\share\a.png", "a.png", "//evil.com/a.png",
                                   "http://file.mdexplorer.example/C%3A%5Ca.png", "https://file.mdexplorer.example:444/C%3A%5Ca.png", "https://file.mdexplorer.example./C%3A%5Ca.png",
                                   "https://example.com/a b.png", "https://example.com/a" & vbLf & ".png"}
            Dim check As ResourceCheck = ContentPolicy.CheckImageSource(src, LocalDocument, True)
            Assert.IsFalse(check.IsAllowed, If(src, "(Nothing)"))
            Assert.IsFalse(String.IsNullOrEmpty(check.Reason), If(src, "(Nothing)"))
        Next
    End Sub

    ''' <summary>ローカルファイル配信: 画像の MIME 型のファイルだけを返す。UNC は表示中の文書と同じ共有の中だけ。</summary>
    <TestMethod>
    Public Sub ChecksLocalFiles()
        Dim expected As New Dictionary(Of String, String) From {
            {"a.png", "image/png"}, {"a.JPG", "image/jpeg"}, {"a.jpeg", "image/jpeg"}, {"a.gif", "image/gif"}, {"a.bmp", "image/bmp"},
            {"a.webp", "image/webp"}, {"a.svg", "image/svg+xml"}, {"a.ico", "image/x-icon"}}
        For Each pair As KeyValuePair(Of String, String) In expected
            Dim check As ResourceCheck = ContentPolicy.CheckLocalFile("C:\docs\" & pair.Key, LocalDocument)
            Assert.IsTrue(check.IsAllowed, pair.Key)
            Assert.AreEqual(pair.Value, check.MimeType, pair.Key)
            Assert.AreEqual(pair.Value, ContentPolicy.ImageMimeType("C:\docs\" & pair.Key), pair.Key)
        Next
        For Each name As String In {"a.md", "a.html", "a.exe", "a.svgz", "a", ".png.txt", "a.png.lnk"}
            Assert.IsFalse(ContentPolicy.CheckLocalFile("C:\docs\" & name, LocalDocument).IsAllowed, name)
            Assert.IsNull(ContentPolicy.ImageMimeType("C:\docs\" & name), name)
        Next
        ' UNC の共有
        Assert.IsTrue(ContentPolicy.CheckLocalFile("\\nas\share\img\a.png", ShareDocument).IsAllowed)
        Assert.IsTrue(ContentPolicy.CheckLocalFile("\\NAS\Share\img\a.png", ShareDocument).IsAllowed, "大文字・小文字は区別しない")
        Assert.IsFalse(ContentPolicy.CheckLocalFile("\\nas\other\a.png", ShareDocument).IsAllowed)
        Assert.IsFalse(ContentPolicy.CheckLocalFile("\\evil\share\a.png", ShareDocument).IsAllowed)
        Assert.IsFalse(ContentPolicy.CheckLocalFile("\\nas\share\a.png", LocalDocument).IsAllowed, "ローカルの文書から UNC")
        Assert.IsFalse(ContentPolicy.CheckLocalFile("\\nas\share\a.png", Nothing).IsAllowed)
        Assert.IsTrue(ContentPolicy.CheckLocalFile("C:\img\a.png", ShareDocument).IsAllowed, "UNC の文書からローカルの画像")
        ' 受け付けない形
        Assert.IsFalse(ContentPolicy.CheckLocalFile("\\nas\share\..\other\a.png", ShareDocument).IsAllowed)
        Assert.IsFalse(ContentPolicy.CheckLocalFile("\\?\GLOBALROOT\Device\Mup\nas\share\a.png", ShareDocument).IsAllowed)
    End Sub

End Class
