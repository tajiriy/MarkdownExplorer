Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Newtonsoft.Json.Linq

''' <summary>
''' 見張りのテスト（M4-337。09 の T-04〔設定の分〕・T-11）。リポジトリのファイルを読むだけで、決めたことが崩れていないかを見る
''' （<see cref="EnvironmentTests"/>・<see cref="AsyncFilterTests"/> と同じ考え方）。
''' </summary>
<TestClass>
Public Class RepositoryGuardTests

    ''' <summary>本体と更新用の exe は、64bit で動く（Prefer32Bit を true にしない。CLAUDE.md。release.ps1 も exe を確かめる）。</summary>
    <TestMethod>
    Public Sub ExecutablesAreNot32BitPreferred()
        Dim root As String = RepositoryLocator.Root()
        Dim main As String = File.ReadAllText(Path.Combine(root, "MarkdownExplorer", "MarkdownExplorer.vbproj"))
        Dim updater As String = File.ReadAllText(Path.Combine(root, "MarkdownExplorer.Updater", "MarkdownExplorer.Updater.vbproj"))
        For Each entry As KeyValuePair(Of String, String) In New Dictionary(Of String, String) From {{"本体", main}, {"更新用の exe", updater}}
            Assert.IsFalse(Regex.IsMatch(entry.Value, "<Prefer32Bit>\s*true\s*</Prefer32Bit>", RegexOptions.IgnoreCase), entry.Key & " の Prefer32Bit が true")
            Assert.IsFalse(Regex.IsMatch(entry.Value, "<PlatformTarget>\s*x86\s*</PlatformTarget>", RegexOptions.IgnoreCase), entry.Key & " が x86")
            Assert.IsTrue(entry.Value.Contains("<Prefer32Bit>false</Prefer32Bit>"), entry.Key & " に Prefer32Bit の false がない")
        Next
        ' 本体の vbproj は、構成ごと（Debug|AnyCPU・Release|AnyCPU）の PropertyGroup の中に書く（CLAUDE.md）
        For Each configuration As String In {"Debug", "Release"}
            Dim group As Match = Regex.Match(main, "<PropertyGroup\s[^>]*Condition=""[^""]*" & configuration & "\|AnyCPU[^""]*""[^>]*>(.*?)</PropertyGroup>", RegexOptions.Singleline)
            Assert.IsTrue(group.Success, "本体の vbproj に " & configuration & "|AnyCPU の PropertyGroup がない")
            Assert.IsTrue(group.Groups(1).Value.Contains("<Prefer32Bit>false</Prefer32Bit>"), "本体の " & configuration & "|AnyCPU の PropertyGroup に Prefer32Bit の false がない")
        Next
    End Sub

    ''' <summary>
    ''' DPI の対応は PerMonitorV2（App.config の <c>DpiAwareness</c>。04 §1）。モニターごとの拡大率には、アプリの側で合わせる（2026-12-23 にユーザーが決めた。
    ''' 07 §1 の 490）。「システム」にすると OS が窓を拡大・縮小するが、拡大率の違うモニターで Office のプレビュー（OS のプレビューハンドラ）の中身が
    ''' 切れる（入れ物の窓が PerMonitorV2 でないと、Office が大きさを読み違える。直す手がなかった）。確かめの道具（tools\appcheck）も、この値を読んで
    ''' 同じ段階で動く。PerMonitorV2 で WinForms の DPI の変化の処理が働くには、下の <see cref="VisualStylesAreEnabledBeforeFramework"/> の用意が要る。
    ''' </summary>
    <TestMethod>
    Public Sub DpiAwarenessIsPerMonitorV2()
        Dim config As String = File.ReadAllText(Path.Combine(RepositoryLocator.Root(), "MarkdownExplorer", "App.config"))
        Dim setting As Match = Regex.Match(config, "<add\s+key=""DpiAwareness""\s+value=""([^""]+)""")
        Assert.IsTrue(setting.Success, "App.config に DpiAwareness がない")
        Assert.AreEqual("PerMonitorV2", setting.Groups(1).Value)
    End Sub

    ''' <summary>
    ''' 視覚スタイルは、VB のアプリケーションフレームワークが最初のコントロールを作る前（<c>MyApplication</c> の共有コンストラクタ）に有効にする。
    ''' しないと、WinForms が DPI の変化の知らせを処理せず、拡大率の違うモニターの窓の中身が元の拡大率のまま出る（M4-369。07 §1 の 490）。
    ''' </summary>
    <TestMethod>
    Public Sub VisualStylesAreEnabledBeforeFramework()
        Dim text As String = File.ReadAllText(Path.Combine(RepositoryLocator.Root(), "MarkdownExplorer", "ApplicationEvents.vb"))
        Assert.IsTrue(Regex.IsMatch(text, "Shared\s+Sub\s+New\(\)\s*\r?\n\s*System\.Windows\.Forms\.Application\.EnableVisualStyles\(\)"),
                      "ApplicationEvents.vb の MyApplication に、Shared Sub New で Application.EnableVisualStyles() を呼ぶ処理がない")
    End Sub

    ''' <summary>
    ''' 画面に出すフォームの <c>AutoScaleMode</c> は Dpi（Font だと、拡大率 150% で起動したときに配置が広がらない。CLAUDE.md）。常に非表示の HostForm だけは別。
    ''' フォーム（<c>Inherits System.Windows.Forms.Form</c>）は、<c>AutoScaleMode</c> の行を必ず持つ（書き忘れた新しいフォームを見逃さない）。ユーザーコントロールは、行があれば Dpi。
    ''' </summary>
    <TestMethod>
    Public Sub FormsScaleByDpi()
        Dim root As String = RepositoryLocator.Root()
        Dim count As Integer = 0
        For Each path1 As String In SourceFiles(Path.Combine(root, "MarkdownExplorer"), "*.Designer.vb")
            Dim text As String = File.ReadAllText(path1)
            Dim isForm As Boolean = Regex.IsMatch(text, "Inherits\s+System\.Windows\.Forms\.Form\b")
            If Not isForm AndAlso Not text.Contains("Me.AutoScaleMode") Then Continue For
            If Path.GetFileName(path1) = "HostForm.Designer.vb" Then Continue For
            count += 1
            StringAssert.Contains(text, "Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi", path1)
        Next
        Assert.IsTrue(count > 10, "フォームが見つからない（探し方が壊れている）: " & count)
    End Sub

    ''' <summary>
    ''' 環境変数を読む処理（<c>GetEnvironmentVariable</c>。名前を定数で渡す読み方も含む）と <c>MDEXPLORER_DEBUG_</c> の名前を持つ定数は、<c>#If DEBUG</c> の中だけにある
    ''' （動作確認用。Release の exe は環境変数を読まず、名前も持たない。CLAUDE.md）。<c>#Else</c>・<c>#ElseIf</c>・DEBUG 以外の条件の側は、外とみなす（安全な側）。
    ''' 外にあってよい読み取りは <see cref="AllowedEnvironmentReads"/> に書く。
    ''' </summary>
    <TestMethod>
    Public Sub DebugEnvironmentVariablesAreReadOnlyInDebugBlocks()
        Dim root As String = RepositoryLocator.Root()
        Dim problems As New List(Of String)
        Dim debugReads As Integer = 0
        For Each folder As String In {"MarkdownExplorer", "MarkdownExplorer.Core", "MarkdownExplorer.Updater"}
            For Each path1 As String In SourceFiles(Path.Combine(root, folder), "*.vb")
                Dim relative As String = path1.Substring(root.Length).TrimStart("\"c, "/"c).Replace("\"c, "/"c)
                ' 各行が、#If DEBUG Then の「真」の側にあるか。入れ子は、外側もすべて真のときだけ真とみなす
                Dim stack As New Stack(Of Boolean)
                Dim lineNumber As Integer = 0
                For Each line As String In File.ReadAllLines(path1)
                    lineNumber += 1
                    Dim trimmed As String = line.Trim()
                    Dim inDebug As Boolean = stack.Count > 0 AndAlso stack.Peek()
                    If trimmed.StartsWith("#If ", StringComparison.OrdinalIgnoreCase) Then
                        Dim parent As Boolean = stack.Count = 0 OrElse stack.Peek()
                        Dim isDebug As Boolean = Regex.IsMatch(trimmed, "^#If\s+DEBUG\s+Then\s*('.*)?$", RegexOptions.IgnoreCase)
                        stack.Push(parent AndAlso isDebug)
                    ElseIf trimmed.StartsWith("#ElseIf", StringComparison.OrdinalIgnoreCase) OrElse trimmed.StartsWith("#Else", StringComparison.OrdinalIgnoreCase) Then
                        If stack.Count > 0 Then stack.Pop() : stack.Push(False)
                    ElseIf trimmed.StartsWith("#End If", StringComparison.OrdinalIgnoreCase) Then
                        If stack.Count > 0 Then stack.Pop()
                    ElseIf Not trimmed.StartsWith("'", StringComparison.Ordinal) Then
                        Dim read As Match = Regex.Match(trimmed, "GetEnvironmentVariable(\(\s*[^()]*\))?")
                        Dim names As Boolean = trimmed.Contains("MDEXPLORER_DEBUG_") AndAlso Regex.IsMatch(trimmed, "\bConst\b")
                        If read.Success AndAlso inDebug Then debugReads += 1
                        If inDebug Then Continue For
                        If names Then problems.Add(relative & ":" & lineNumber & "（名前の定数）")
                        If read.Success AndAlso Not AllowedEnvironmentReads.Contains(relative & ":" & read.Value) Then problems.Add(relative & ":" & lineNumber)
                    End If
                Next
            Next
        Next
        Assert.IsTrue(debugReads > 0, "#If DEBUG の中に、環境変数を読む所が見つからない（探し方が壊れている）")
        Assert.AreEqual(0, problems.Count, "#If DEBUG の外で、環境変数を読む・MDEXPLORER_DEBUG_ の名前を持つ所がある（正当な読み取りなら AllowedEnvironmentReads に書く）: " & String.Join(", ", problems))
    End Sub

    ''' <summary>
    ''' <c>#If DEBUG</c> の外にあってよい環境変数の読み取り（「パス:GetEnvironmentVariable(引数)」。関数の参照〔AddressOf〕渡しは引数なし）。
    ''' どれも、Core が決めた名前（PATH・LOCALAPPDATA など）を引くための関数を渡すもので、<c>MDEXPLORER_DEBUG_</c> の名前は渡さない。
    ''' </summary>
    Private Shared ReadOnly AllowedEnvironmentReads As New HashSet(Of String)(StringComparer.Ordinal) From {
        "MarkdownExplorer/App/AppServices.vb:GetEnvironmentVariable(name)",
        "MarkdownExplorer/Platform/RootKinds.vb:GetEnvironmentVariable(name)",
        "MarkdownExplorer/UI/Explorer/ExplorerForm.FileOperations.vb:GetEnvironmentVariable"}

    ''' <summary>ソースの <c>.vb</c> は BOM 付きの UTF-8 で、改行が CRLF と LF で混ざらない（CLAUDE.md。Git は CRLF に統一する）。</summary>
    <TestMethod>
    Public Sub VbFilesHaveBomAndConsistentLineEndings()
        Dim root As String = RepositoryLocator.Root()
        Dim noBom As New List(Of String)
        Dim mixed As New List(Of String)
        Dim count As Integer = 0
        For Each folder As String In {"MarkdownExplorer", "MarkdownExplorer.Core", "MarkdownExplorer.Updater", "MarkdownExplorer.Tests"}
            For Each path1 As String In SourceFiles(Path.Combine(root, folder), "*.vb")
                count += 1
                Dim bytes As Byte() = File.ReadAllBytes(path1)
                If bytes.Length < 3 OrElse bytes(0) <> &HEF OrElse bytes(1) <> &HBB OrElse bytes(2) <> &HBF Then noBom.Add(path1.Substring(root.Length))
                Dim text As String = Encoding.UTF8.GetString(bytes)
                Dim crlf As Integer = Regex.Matches(text, "\r\n").Count
                Dim lf As Integer = Regex.Matches(text, "(?<!\r)\n").Count
                If crlf > 0 AndAlso lf > 0 Then mixed.Add(path1.Substring(root.Length))
            Next
        Next
        Assert.IsTrue(count > 100, "ソースが見つからない: " & count)
        Assert.AreEqual(0, noBom.Count, "BOM がない: " & String.Join(", ", noBom))
        Assert.AreEqual(0, mixed.Count, "改行が混ざっている: " & String.Join(", ", mixed))
    End Sub

    ''' <summary>4 つの vbproj（本体・Core・更新用の exe・テスト）は、Option Strict On・Option Explicit On・Option Infer Off（CLAUDE.md）。</summary>
    <TestMethod>
    Public Sub ProjectsUseStrictOptions()
        Dim root As String = RepositoryLocator.Root()
        For Each project As String In {"MarkdownExplorer\MarkdownExplorer.vbproj", "MarkdownExplorer.Core\MarkdownExplorer.Core.vbproj",
                                       "MarkdownExplorer.Updater\MarkdownExplorer.Updater.vbproj", "MarkdownExplorer.Tests\MarkdownExplorer.Tests.vbproj"}
            Dim text As String = File.ReadAllText(Path.Combine(root, project))
            Assert.IsTrue(Regex.IsMatch(text, "<OptionStrict>\s*On\s*</OptionStrict>"), project & " に OptionStrict の On がない")
            Assert.IsTrue(Regex.IsMatch(text, "<OptionExplicit>\s*On\s*</OptionExplicit>"), project & " に OptionExplicit の On がない")
            Assert.IsTrue(Regex.IsMatch(text, "<OptionInfer>\s*Off\s*</OptionInfer>"), project & " に OptionInfer の Off がない")
            Assert.IsFalse(Regex.IsMatch(text, "<Option(Strict|Explicit)>\s*Off\s*</Option(Strict|Explicit)>|<OptionInfer>\s*On\s*</OptionInfer>"), project & " に決まりと逆の Option の設定がある")
        Next
    End Sub

    ''' <summary>リポジトリの <c>.ps1</c>（ルート・<c>tools</c>・<c>spikes</c> の下。bin・obj・.claude は見ない）は、BOM 付きの UTF-8 で、改行が CRLF と LF で混ざらない（CLAUDE.md。BOM がないと Windows PowerShell 5.1 が日本語を Shift-JIS で読む）。</summary>
    <TestMethod>
    Public Sub ScriptsHaveBomAndConsistentLineEndings()
        Dim root As String = RepositoryLocator.Root()
        Dim files As New List(Of String)(Directory.GetFiles(root, "*.ps1", SearchOption.TopDirectoryOnly))
        For Each folder As String In {"tools", "spikes"}
            files.AddRange(SourceFiles(Path.Combine(root, folder), "*.ps1"))
        Next
        Dim noBom As New List(Of String)
        Dim mixed As New List(Of String)
        For Each path1 As String In files
            Dim bytes As Byte() = File.ReadAllBytes(path1)
            If bytes.Length < 3 OrElse bytes(0) <> &HEF OrElse bytes(1) <> &HBB OrElse bytes(2) <> &HBF Then noBom.Add(path1.Substring(root.Length))
            Dim text As String = Encoding.UTF8.GetString(bytes)
            If Regex.Matches(text, "\r\n").Count > 0 AndAlso Regex.Matches(text, "(?<!\r)\n").Count > 0 Then mixed.Add(path1.Substring(root.Length))
        Next
        Assert.IsTrue(files.Count > 10, "スクリプトが見つからない: " & files.Count)
        Assert.AreEqual(0, noBom.Count, "BOM がない: " & String.Join(", ", noBom))
        Assert.AreEqual(0, mixed.Count, "改行が混ざっている: " & String.Join(", ", mixed))
    End Sub

    ''' <summary>配る第三者の部品（NuGet のロックファイルにあるものと、同梱の JS・CSS）は、すべて <c>THIRDPARTY-NOTICES.txt</c> に載っている（release.ps1 が zip に入れる）。</summary>
    <TestMethod>
    Public Sub ThirdPartyNoticesListEveryBundledComponent()
        Dim root As String = RepositoryLocator.Root()
        Dim notices As String = File.ReadAllText(Path.Combine(root, "THIRDPARTY-NOTICES.txt"))
        Dim noticeLines As String() = File.ReadAllLines(Path.Combine(root, "THIRDPARTY-NOTICES.txt"))
        Dim missing As New SortedSet(Of String)
        For Each project As String In {"MarkdownExplorer", "MarkdownExplorer.Core", "MarkdownExplorer.Updater"}
            Dim lockFile As String = Path.Combine(root, project, "packages.lock.json")
            Assert.IsTrue(File.Exists(lockFile), "ロックファイルがない: " & lockFile)
            Dim dependencies As JObject = CType(JObject.Parse(File.ReadAllText(lockFile))("dependencies"), JObject)
            For Each framework As JProperty In dependencies.Properties()
                For Each package As JProperty In CType(framework.Value, JObject).Properties()
                    Dim kind As String = CStr(package.Value("type"))
                    If kind = "Project" Then Continue For
                    ' ビルドの道具（参照アセンブリ）は配らない
                    If package.Name.StartsWith("Microsoft.NETFramework.ReferenceAssemblies", StringComparison.OrdinalIgnoreCase) OrElse package.Name = "NETStandard.Library" Then Continue For
                    ' 実行時の部品を持たないメタパッケージは載せない
                    If package.Name = "Microsoft.NETCore.Platforms" Then Continue For
                    ' SQLitePCLRaw の部品は、まとめて「SQLitePCLRaw」の名前で載せている
                    Dim listed As String = If(package.Name.StartsWith("SQLitePCLRaw.", StringComparison.Ordinal), "SQLitePCLRaw", package.Name)
                    If Not notices.IndexOf(listed, StringComparison.OrdinalIgnoreCase) >= 0 Then
                        missing.Add(package.Name)
                    ElseIf Not VersionIsListed(noticeLines, listed, CStr(package.Value("resolved"))) Then
                        missing.Add(package.Name & " " & CStr(package.Value("resolved")) & "（版が載っていない）")
                    End If
                Next
            Next
        Next
        For Each name As String In {"highlight.js", "KaTeX", "Mermaid", "github-markdown", "Markdig", "HtmlSanitizer", "WebView2", "SQLite"}
            If Not notices.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 Then missing.Add(name)
        Next
        Assert.AreEqual(0, missing.Count, "THIRDPARTY-NOTICES.txt に載っていない: " & String.Join(", ", missing))
    End Sub

    ''' <summary>ページ（app.js と js\*.js）の上限と、ホスト側（VB）の上限が同じ。片方だけ変えると、ページが送ったものをホストが黙って捨てる（04 §7）。</summary>
    <TestMethod>
    Public Sub PageLimitsMatchHostLimits()
        Dim js As String = PageScriptFiles.ReadAll(Path.Combine(RepositoryLocator.Root(), "MarkdownExplorer", "Assets", "web"))
        Assert.AreEqual(Core.Editing.EditSession.MaxRunText, ConstantOf(js, "MaxEditRunText"))
        Assert.AreEqual(PageEditMessages.MaxInsertText, ConstantOf(js, "MaxInsertText"))
        Assert.AreEqual(PageEditMessages.MaxInsertInputs, ConstantOf(js, "MaxInsertInputs"))
        Assert.AreEqual(PageEditMessages.MaxInsertTotal, ConstantOf(js, "MaxInsertTotal"))
    End Sub

    ''' <summary>ランの上限（<c>EditSession.MaxRunText</c>）に達したとき、ページが「editrunlimit」を送り、ホストがそれを受けて表示する（M4-367）。片方だけ消えると、打った文字が黙って止まる。</summary>
    <TestMethod>
    Public Sub RunLimitNoticeIsWiredBothWays()
        Dim root As String = RepositoryLocator.Root()
        Dim js As String = PageScriptFiles.ReadAll(Path.Combine(root, "MarkdownExplorer", "Assets", "web"))
        StringAssert.Contains(js, "type: 'editrunlimit'")
        Dim page As String = File.ReadAllText(Path.Combine(root, "MarkdownExplorer", "UI", "Controls", "MarkdownPage.vb"))
        StringAssert.Contains(page, "Case ""editrunlimit""")
        Dim form As String = File.ReadAllText(Path.Combine(root, "MarkdownExplorer", "UI", "Viewer", "ViewerForm.Editing.vb"))
        StringAssert.Contains(form, "_page.EditRunLimited = AddressOf OnEditRunLimited")
    End Sub

    ''' <summary>ページ側の守りの設定が緩んでいない: CSP の script-src に unsafe-* がない、Mermaid は strict、KaTeX は trust: false（04 §7）。</summary>
    <TestMethod>
    Public Sub PageSecuritySettingsStayStrict()
        Dim web As String = Path.Combine(RepositoryLocator.Root(), "MarkdownExplorer", "Assets", "web")
        For Each name As String In {"template.html", "template-external.html"}
            Dim html As String = File.ReadAllText(Path.Combine(web, name))
            Dim csp As Match = Regex.Match(html, "http-equiv=""Content-Security-Policy"" content=""([^""]*)""")
            Assert.IsTrue(csp.Success, name)
            Dim scriptSrc As String = csp.Groups(1).Value.Split(";"c).Select(Function(d) d.Trim()).FirstOrDefault(Function(d) d.StartsWith("script-src ", StringComparison.Ordinal))
            Assert.IsNotNull(scriptSrc, name & " に script-src がない")
            Assert.IsFalse(scriptSrc.Contains("unsafe-") OrElse scriptSrc.Contains("*") OrElse scriptSrc.Contains("data:") OrElse scriptSrc.Contains("http:"), name & ": " & scriptSrc)
            StringAssert.Contains(csp.Groups(1).Value, "default-src 'none'", name)
        Next
        Dim js As String = PageScriptFiles.ReadAll(web)
        StringAssert.Contains(js, "securityLevel: 'strict'")
        Assert.IsFalse(Regex.IsMatch(js, "securityLevel:\s*'(loose|antiscript|sandbox)'"), "Mermaid の securityLevel を緩めない")
        StringAssert.Contains(js, "trust: false")
        Assert.IsFalse(Regex.IsMatch(js, "trust:\s*true"), "KaTeX の trust を true にしない")
    End Sub

    ''' <summary>部品の名前が出ている行とその次の 2 行のどれかに、ロックファイルで解決された版の文字がある（まとめ書きでもよい。ゆるい照合）。</summary>
    Private Shared Function VersionIsListed(lines As String(), name As String, version As String) As Boolean
        For i As Integer = 0 To lines.Length - 1
            If lines(i).IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
            For j As Integer = i To Math.Min(i + 2, lines.Length - 1)
                If lines(j).IndexOf(version, StringComparison.Ordinal) >= 0 Then Return True
            Next
        Next
        Return False
    End Function

    Private Shared Function ConstantOf(js As String, name As String) As Integer
        Dim match As Match = Regex.Match(js, "const\s+" & name & "\s*=\s*([0-9 *]+);")
        Assert.IsTrue(match.Success, "ページのスクリプトに " & name & " がない")
        Dim product As Integer = 1
        For Each part As String In match.Groups(1).Value.Split("*"c)
            product *= Integer.Parse(part.Trim())
        Next
        Return product
    End Function

    ''' <summary>フォルダの下のソース（bin・obj を除く）。</summary>
    Private Shared Function SourceFiles(folder As String, pattern As String) As IEnumerable(Of String)
        Dim separator As Char = Path.DirectorySeparatorChar
        Return Directory.GetFiles(folder, pattern, SearchOption.AllDirectories).Where(Function(f)
                                                                                         Dim relative As String = f.Substring(folder.Length)
                                                                                         Return Not relative.Contains(separator & "bin" & separator) AndAlso Not relative.Contains(separator & "obj" & separator)
                                                                                     End Function)
    End Function

End Class
