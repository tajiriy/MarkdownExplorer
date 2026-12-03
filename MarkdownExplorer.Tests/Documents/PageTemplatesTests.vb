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
