Imports System.IO
Imports System.Text.RegularExpressions
Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>プレビュー・ビューワのページのテンプレート（04 §7、M2-28）。</summary>
<TestClass>
Public Class PageTemplatesTests

    ''' <summary>外部の画像を読み込むかで、テンプレートを選ぶ。</summary>
    <TestMethod>
    Public Sub ChoosesTemplateByExternalImages()
        Assert.AreEqual("https://app.mdexplorer.example/template.html", PageTemplates.UriFor(False))
        Assert.AreEqual("https://app.mdexplorer.example/template-external.html", PageTemplates.UriFor(True))
        ' コンパクト表示（プレビュー。M2-31）
        Assert.AreEqual("https://app.mdexplorer.example/template.html?compact", PageTemplates.UriFor(False, compact:=True))
        Assert.AreEqual("https://app.mdexplorer.example/template-external.html?compact", PageTemplates.UriFor(True, compact:=True))
    End Sub

    ''' <summary>
    ''' 2 つのテンプレート（リポジトリの <c>MarkdownExplorer\Assets\web</c>。読むだけ）は、CSP の img-src に https: があるかだけが違う（片方だけを変えて、
    ''' ずれないように）。外部の画像で許すのは https だけ（http・すべて〔*〕は許さない）。
    ''' </summary>
    <TestMethod>
    Public Sub TemplatesDifferOnlyInImageSources()
        Dim folder As String = AssetsFolder()
        ' 見つからないときは失敗にする（黙って飛ばすと、2 つのテンプレートの食い違いを見逃すため。build.ps1 はリポジトリの中で走らせる）
        If folder Is Nothing Then Assert.Fail("リポジトリの MarkdownExplorer\Assets\web が見つからない")
        Dim strict As String = File.ReadAllText(Path.Combine(folder, PageTemplates.StrictName)).Replace(vbCrLf, vbLf)
        Dim external As String = File.ReadAllText(Path.Combine(folder, PageTemplates.ExternalImagesName)).Replace(vbCrLf, vbLf)
        Dim strictPolicy As String = PolicyOf(strict)
        Dim externalPolicy As String = PolicyOf(external)
        Dim strictImages As String = DirectiveOf(strictPolicy, "img-src")
        Assert.AreEqual(strictImages & " " & PageTemplates.ExternalImageSource, DirectiveOf(externalPolicy, "img-src"))
        Assert.AreEqual(strictPolicy.Replace(strictImages, strictImages & " " & PageTemplates.ExternalImageSource), externalPolicy)
        Assert.AreEqual(strict.Replace(strictPolicy, externalPolicy), external, "CSP の外は同じ")
        For Each source As String In DirectiveOf(externalPolicy, "img-src").Split(" "c)
            Assert.IsFalse(source = "http:" OrElse source = "*" OrElse source.StartsWith("http://", StringComparison.Ordinal), source)
        Next
        StringAssert.Contains(strictPolicy, "default-src 'none'")
    End Sub

    ''' <summary>
    ''' 読みやすさ重視のスタイル（M4-14）。既定のスタイルなので、テンプレートの &lt;html&gt; に初めから look-readable を付けておく（look のメッセージが届く前の
    ''' 見た目を既定とそろえる）。css/readable.css は app.css の後に読み込む（同じ詳細度の規則で app.css の本文のフォント・余白を上書きするため。
    ''' readable.css は :where() で詳細度を上げないので、後から差し込むビューワのフォント・独自 CSS のほうが強い）。
    ''' </summary>
    <TestMethod>
    Public Sub TemplatesLoadReadableStyleAfterAppStyles()
        Dim folder As String = AssetsFolder()
        If folder Is Nothing Then Assert.Fail("リポジトリの MarkdownExplorer\Assets\web が見つからない")
        For Each name As String In {PageTemplates.StrictName, PageTemplates.ExternalImagesName}
            Dim html As String = File.ReadAllText(Path.Combine(folder, name))
            StringAssert.Contains(html, "<html lang=""ja"" class=""look-readable"">", name)
            Dim app As Integer = html.IndexOf("href=""app.css""", StringComparison.Ordinal)
            Dim readable As Integer = html.IndexOf("href=""css/readable.css""", StringComparison.Ordinal)
            Assert.IsTrue(app > 0 AndAlso readable > app, name)
        Next
        Dim css As String = File.ReadAllText(Path.Combine(folder, "css", "readable.css"))
        ' 規則は :where(html.look-readable…) で始める（look-readable の外では効かず、詳細度も上げない）
        For Each match As Match In Regex.Matches(css, "(?m)^[^\s/@}][^{]*\{")
            For Each selector As String In match.Value.TrimEnd("{"c).Split(","c)
                StringAssert.StartsWith(selector.Trim(), ":where(html.look-readable", selector)
            Next
        Next
    End Sub

    ''' <summary>遷移を許すテンプレートの URI は 4 通りだけ（アプリの資産の別の URL は、図のリンクが指しても許さない。M4-284。S-05）。</summary>
    <TestMethod>
    Public Sub RecognizesOnlyTheFourTemplateUris()
        For Each external As Boolean In {False, True}
            For Each compact As Boolean In {False, True}
                Assert.IsTrue(PageTemplates.IsTemplateUri(PageTemplates.UriFor(external, compact)))
            Next
        Next
        For Each uri As String In {Nothing, "", "https://app.mdexplorer.example/", "https://app.mdexplorer.example/spec.md", "https://app.mdexplorer.example/app.js",
                                   "https://app.mdexplorer.example/template.html#x", "https://app.mdexplorer.example/template.html?compact&x", "https://app.mdexplorer.example/template2.html",
                                   "https://app.mdexplorer.example/css/../template-external.html/", "https://file.mdexplorer.example/template.html", "about:blank"}
            Assert.IsFalse(PageTemplates.IsTemplateUri(uri), If(uri, "(Nothing)"))
        Next
    End Sub

    ''' <summary>app.js のリンクの横取りは、図（SVG）の a も、xlink:href も読む（a[href] だけでは当たらず、ページが遷移する。M4-284。S-05）。</summary>
    <TestMethod>
    Public Sub PageInterceptsSvgLinks()
        Dim folder As String = AssetsFolder()
        If folder Is Nothing Then Assert.Fail("リポジトリの MarkdownExplorer\Assets\web が見つからない")
        Dim script As String = File.ReadAllText(Path.Combine(folder, "app.js"))
        Dim start As Integer = script.IndexOf("function onLinkClick(", StringComparison.Ordinal)
        Assert.IsTrue(start > 0)
        Dim body As String = script.Substring(start, script.IndexOf("addEventListener('click', onLinkClick", start, StringComparison.Ordinal) - start)
        StringAssert.Contains(body, "closest('a')")
        StringAssert.Contains(body, "http://www.w3.org/1999/xlink")
        Assert.IsFalse(body.Contains("closest('a[href]')"))
    End Sub

    ''' <summary>2 つのテンプレートとも、Referer を付けない（外部の画像の要求に、アプリの資産の URL を知らせない。M4-287）。</summary>
    <TestMethod>
    Public Sub TemplatesSendNoReferrer()
        Dim folder As String = AssetsFolder()
        If folder Is Nothing Then Assert.Fail("リポジトリの MarkdownExplorer\Assets\web が見つからない")
        For Each name As String In {PageTemplates.StrictName, PageTemplates.ExternalImagesName}
            StringAssert.Contains(File.ReadAllText(Path.Combine(folder, name)), "<meta name=""referrer"" content=""no-referrer"">", name)
        Next
    End Sub

    Private Shared Function PolicyOf(html As String) As String
        Dim match As Match = Regex.Match(html, "<meta http-equiv=""Content-Security-Policy"" content=""([^""]*)"">")
        Assert.IsTrue(match.Success, "CSP の meta がない")
        Return match.Groups(1).Value
    End Function

    Private Shared Function DirectiveOf(policy As String, name As String) As String
        For Each directive As String In policy.Split(";"c)
            Dim trimmed As String = directive.Trim()
            If trimmed.StartsWith(name & " ", StringComparison.Ordinal) Then Return trimmed
        Next
        Assert.Fail(name & " がない")
        Return Nothing
    End Function

    ''' <summary>リポジトリの根（<c>MarkdownExplorer.slnx</c> のある所）を、テストの出力フォルダから上へたどって探す。見つからなければ Nothing。</summary>
    Private Shared Function AssetsFolder() As String
        Dim current As DirectoryInfo = New DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory)
        While current IsNot Nothing
            If File.Exists(Path.Combine(current.FullName, "MarkdownExplorer.slnx")) Then
                Dim folder As String = Path.Combine(current.FullName, "MarkdownExplorer", "Assets", "web")
                Return If(Directory.Exists(folder), folder, Nothing)
            End If
            current = current.Parent
        End While
        Return Nothing
    End Function

End Class
