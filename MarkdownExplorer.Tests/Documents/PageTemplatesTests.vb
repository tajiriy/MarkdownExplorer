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

    ''' <summary>ページのスクリプトのリンクの横取りは、図（SVG）の a も、xlink:href も読む（a[href] だけでは当たらず、ページが遷移する。M4-284。S-05）。</summary>
    <TestMethod>
    Public Sub PageInterceptsSvgLinks()
        Dim folder As String = AssetsFolder()
        If folder Is Nothing Then Assert.Fail("リポジトリの MarkdownExplorer\Assets\web が見つからない")
        Dim script As String = PageScriptFiles.ReadAll(folder)
        Dim start As Integer = script.IndexOf("function onLinkClick(", StringComparison.Ordinal)
        Assert.IsTrue(start > 0)
        Dim body As String = script.Substring(start, script.IndexOf("addEventListener('click', onLinkClick", start, StringComparison.Ordinal) - start)
        StringAssert.Contains(body, "closest('a')")
        StringAssert.Contains(body, "http://www.w3.org/1999/xlink")
        Assert.IsFalse(body.Contains("closest('a[href]')"))
    End Sub

    ''' <summary>
    ''' 2 つのテンプレートは、同梱のライブラリ（lib\）を <c>defer</c> で読み込んだ後に、入口の app.js だけを ES モジュール（<c>type="module"</c>）として読み込む
    ''' （モジュールは defer と同じく、ふつうのスクリプトの後に動く）。app.js が import で js\ の各ファイルを <see cref="PageScriptFiles.Names"/> の順に読み込む。
    ''' js\ にあるのに import にないファイル・import にあるのにないファイルもない。各ファイルは page.js の入れ物を import する（04 §7.6。M4-361）。
    ''' </summary>
    <TestMethod>
    Public Sub TemplatesLoadPageModuleAfterLibrariesAndEntryImportsInOrder()
        Dim folder As String = AssetsFolder()
        If folder Is Nothing Then Assert.Fail("リポジトリの MarkdownExplorer\Assets\web が見つからない")
        For Each name As String In {PageTemplates.StrictName, PageTemplates.ExternalImagesName}
            Dim html As String = File.ReadAllText(Path.Combine(folder, name))
            Dim scripts As List(Of Match) = Regex.Matches(html, "<script\b[^>]*></script>").Cast(Of Match)().ToList()
            Assert.AreEqual(Regex.Matches(html, "<script\b").Count, scripts.Count, name & ": 閉じていない・src のない script がある")
            Dim libraries As List(Of Match) = scripts.Take(scripts.Count - 1).ToList()
            Assert.IsTrue(libraries.Count > 0, name)
            For Each library As Match In libraries
                Assert.IsTrue(Regex.IsMatch(library.Value, "^<script src=""lib/[^""]+"" defer></script>$"), name & ": 同梱のライブラリは defer で読む: " & library.Value)
            Next
            Assert.AreEqual("<script type=""module"" src=""app.js""></script>", scripts.Last().Value, name & ": 最後は app.js のモジュール")
        Next
        Dim entry As String = File.ReadAllText(Path.Combine(folder, "app.js"))
        Dim imported As List(Of String) = Regex.Matches(entry, "^import '\./(js/[\w-]+\.js)';", RegexOptions.Multiline).Cast(Of Match)().Select(Function(m) m.Groups(1).Value).ToList()
        CollectionAssert.AreEqual(PageScriptFiles.Names.Where(Function(f) f.StartsWith("js/", StringComparison.Ordinal)).ToList(), imported, "app.js の import の並び")
        Dim onDisk As List(Of String) = Directory.GetFiles(Path.Combine(folder, "js"), "*.js").Select(Function(f) "js/" & Path.GetFileName(f)).OrderBy(Function(f) f, StringComparer.Ordinal).ToList()
        CollectionAssert.AreEqual(imported.OrderBy(Function(f) f, StringComparer.Ordinal).ToList(), onDisk, "js\ のファイルと import が合わない")
        StringAssert.Contains(entry, "import { page } from './page.js';")
        For Each relative As String In onDisk
            StringAssert.Contains(File.ReadAllText(Path.Combine(folder, relative.Replace("/"c, "\"c))), "import { page } from '../page.js';", relative)
        Next
        StringAssert.Contains(File.ReadAllText(Path.Combine(folder, "page.js")), "export const page = {};")
    End Sub
    ''' <summary>
    ''' ページのスクリプトがファイルをまたいで使う名前（<c>page.名前</c>・<c>const { 名前 } = page</c>）は、どこかのファイルが <c>page.名前 = …</c> で渡している。
    ''' 渡し忘れや名前の変更の取りこぼしは、その操作をしたときに初めて例外になるので、ここで見張る（04 §7.6。M4-361）。
    ''' </summary>
    <TestMethod>
    Public Sub PageScriptsOnlyUseNamesThatSomeFileShares()
        Dim folder As String = AssetsFolder()
        If folder Is Nothing Then Assert.Fail("リポジトリの MarkdownExplorer\Assets\web が見つからない")
        Dim exported As New HashSet(Of String)({"state"})
        Dim used As New SortedSet(Of String)
        Dim tooEarly As New List(Of String)
        For Each script As String In PageScriptFiles.Names
            ' 行コメント・import の行（'./page.js'）の中の言及は数えない
            Dim code As String = String.Join(vbLf, File.ReadAllLines(Path.Combine(folder, script.Replace("/"c, "\"c))).Where(Function(l) Not l.TrimStart().StartsWith("//", StringComparison.Ordinal) AndAlso Not l.StartsWith("import ", StringComparison.Ordinal)))
            ' 先頭で受ける名前（const { … } = page）は、読み込んだ時点の値を写す。それより前に読み込むファイルが渡していないと、例外にならずに undefined のまま
            ' 受けて、使ったときに初めて落ちる（読み込む順の入れ替え・ファイルの追加で起きる）。このファイルが渡す名前を数える前に確かめる
            For Each m As Match In Regex.Matches(code, "^\s*const \{([^}]*)\} = page;", RegexOptions.Multiline)
                For Each part As String In m.Groups(1).Value.Split(","c)
                    Dim received As String = part.Trim()
                    used.Add(received)
                    If Not exported.Contains(received) Then tooEarly.Add(script & " の " & received)
                Next
            Next
            For Each m As Match In Regex.Matches(code, "^\s*page\.(\w+) = ", RegexOptions.Multiline)
                exported.Add(m.Groups(1).Value)
            Next
            For Each m As Match In Regex.Matches(code, "\bpage\.(\w+)")
                used.Add(m.Groups(1).Value)
            Next
        Next
        Dim missing As List(Of String) = used.Where(Function(n) Not exported.Contains(n)).ToList()
        Assert.AreEqual(0, missing.Count, "渡されていない名前: " & String.Join(", ", missing))
        Assert.AreEqual(0, tooEarly.Count, "先に読み込むファイルが渡していない名前を、先頭で受けている: " & String.Join(", ", tooEarly))
        Assert.IsTrue(used.Count > 20, "page.* の参照が少なすぎる（照合が効いていない）: " & used.Count)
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
