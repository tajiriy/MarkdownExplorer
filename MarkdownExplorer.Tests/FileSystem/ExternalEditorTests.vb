Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>外部エディタの起動のしかた（02 §8。M2-53）。</summary>
<TestClass>
Public Class ExternalEditorTests

    ''' <summary>テンプレートの {line}・{path} を置き換える。% & ^ 空白を含むパスも、exe にはそのまま入れる。パスの中の {line} は置き換えない。</summary>
    <TestMethod>
    Public Sub ExpandsTemplate()
        Assert.AreEqual("-g ""C:\docs\a b.md:12""", ExternalEditor.ExpandArguments(ExternalEditor.VsCodeArguments, "C:\docs\a b.md", 12))
        Assert.AreEqual("-g ""C:\100%\a&b^c.md:1""", ExternalEditor.ExpandArguments(ExternalEditor.VsCodeArguments, "C:\100%\a&b^c.md", 0), "行は 1 から")
        Assert.AreEqual("""C:\docs\a.md""", ExternalEditor.ExpandArguments("", "C:\docs\a.md", 5), "空なら引用符で囲んだパス")
        Assert.AreEqual("--line 3 --file C:\a.md C:\a.md", ExternalEditor.ExpandArguments("--line {line} --file {path} {path}", "C:\a.md", 3))
        Assert.AreEqual("-g ""C:\{line}\a.md:4""", ExternalEditor.ExpandArguments(ExternalEditor.VsCodeArguments, "C:\{line}\a.md", 4), "パスの中の {line} はそのまま")
        Dim launch As EditorLaunch = ExternalEditor.Prepare(" ""C:\Code\Code.exe"" ", ExternalEditor.VsCodeArguments, "C:\100%\a&b.md", 7)
        Assert.AreEqual("C:\Code\Code.exe", launch.FileName, "前後の空白・引用符を外す")
        Assert.AreEqual("-g ""C:\100%\a&b.md:7""", launch.Arguments)
        Assert.IsFalse(launch.IsFallback)
    End Sub

    ''' <summary>.exe・.com でなければ（.cmd・.bat・拡張子なし）、cmd.exe が解釈する文字・改行を含むパスを渡さない（Nothing）。ふつうのパスは渡す。</summary>
    <TestMethod>
    Public Sub RejectsUnsafePathsForNonExecutables()
        Assert.IsTrue(ExternalEditor.NeedsSafePath("C:\Code\bin\code.cmd"))
        Assert.IsTrue(ExternalEditor.NeedsSafePath("""C:\tools\edit.BAT"" "))
        Assert.IsTrue(ExternalEditor.NeedsSafePath("code"), "拡張子なし（code.cmd に当たりうる）")
        Assert.IsTrue(ExternalEditor.NeedsSafePath("C:\tools\edit.ps1"))
        Assert.IsFalse(ExternalEditor.NeedsSafePath("C:\Code\Code.EXE "))
        Assert.IsFalse(ExternalEditor.NeedsSafePath("""C:\tools\old.com"""))
        For Each editor As String In {"C:\Code\bin\code.cmd", "code"}
            For Each unsafePath As String In {"C:\100%\a.md", "C:\a&b.md", "C:\a^b.md", "C:\a|b.md", "C:\a<b.md", "C:\a>b.md", "C:\a" & vbLf & "b.md"}
                Assert.IsNull(ExternalEditor.Prepare(editor, ExternalEditor.VsCodeArguments, unsafePath, 1), editor & " " & unsafePath)
            Next
            Assert.IsNotNull(ExternalEditor.Prepare(editor, ExternalEditor.VsCodeArguments, "C:\docs\a b (1)!.md", 1), editor)
        Next
        Assert.ThrowsExactly(Of ArgumentException)(Function() ExternalEditor.Prepare(" ", "", "C:\a.md", 1))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ExternalEditor.Prepare("""""", "", "C:\a.md", 1))
    End Sub

    ''' <summary>
    ''' VS Code の Code.exe を探す（決まった場所を先に。PATH は絶対パスの bin フォルダの code.cmd の 2 つ上だけ。環境変数を展開する）。なければメモ帳（設定に残さない印）。
    ''' </summary>
    <TestMethod>
    Public Sub DetectsVsCodeOrNotepad()
        Dim variables As New Dictionary(Of String, String) From {
            {"LOCALAPPDATA", "C:\Users\u\AppData\Local"}, {"ProgramFiles", "C:\Program Files"},
            {"PATH", "C:\Windows;  ;bin;C:\tools;""%APPS%\VS Code\bin"";C:\bad|path\bin"}, {"SystemRoot", "C:\Windows"}}
        Dim lookup As Func(Of String, String) = Function(name) If(variables.ContainsKey(name), variables(name), Nothing)
        Dim expand As Func(Of String, String) = Function(text) text.Replace("%APPS%", "D:\Apps")
        Dim checkedPaths As New List(Of String)()
        Dim files As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "D:\Apps\VS Code\bin\code.cmd", "D:\Apps\VS Code\Code.exe", "C:\tools\code.cmd", "C:\Code.exe"}
        Dim exists As Func(Of String, Boolean) = Function(path)
                                                      checkedPaths.Add(path)
                                                      Return files.Contains(path)
                                                  End Function
        ' PATH の bin の code.cmd から（C:\tools\code.cmd は bin でないので使わない。相対の bin も使わない）
        Dim found As EditorLaunch = ExternalEditor.Detect(exists, lookup, expand)
        Assert.AreEqual("D:\Apps\VS Code\Code.exe", found.FileName)
        Assert.AreEqual(ExternalEditor.VsCodeArguments, found.Arguments)
        Assert.IsFalse(found.IsFallback)
        Assert.IsFalse(checkedPaths.Contains("C:\tools\code.cmd"), "bin でないフォルダは見ない")
        ' 決まった場所があれば、PATH は見ない
        files.Add("C:\Users\u\AppData\Local\Programs\Microsoft VS Code\Code.exe")
        checkedPaths.Clear()
        Assert.AreEqual("C:\Users\u\AppData\Local\Programs\Microsoft VS Code\Code.exe", ExternalEditor.Detect(exists, lookup, expand).FileName)
        Assert.AreEqual(1, checkedPaths.Count, "PATH を見ていない")
        ' なければメモ帳
        Dim notepad As EditorLaunch = ExternalEditor.Detect(Function(path) False, lookup)
        Assert.AreEqual("C:\Windows\System32\notepad.exe", notepad.FileName)
        Assert.AreEqual(ExternalEditor.PlainArguments, notepad.Arguments)
        Assert.IsTrue(notepad.IsFallback)
    End Sub

    ''' <summary>
    ''' 設定の画面の実行ファイル（M3-40）: 前後の空白と引用符を外す。空は既定。名前だけ・相対パス・\\?\ の形は使えない（名前だけで起こさない。02 §5.4）。
    ''' </summary>
    <TestMethod>
    Public Sub NormalizesExecutablePath()
        Assert.AreEqual("", ExternalEditor.NormalizeExecutablePath(Nothing))
        Assert.AreEqual("", ExternalEditor.NormalizeExecutablePath("  "))
        Assert.AreEqual("C:\Program Files\Editor\editor.exe", ExternalEditor.NormalizeExecutablePath(" ""C:\Program Files\Editor\editor.exe"" "))
        Assert.AreEqual("\\nas\tools\wt.exe", ExternalEditor.NormalizeExecutablePath("\\nas\tools\wt.exe"))
        Assert.IsNull(ExternalEditor.NormalizeExecutablePath("notepad.exe"), "名前だけ")
        Assert.IsNull(ExternalEditor.NormalizeExecutablePath("tools\editor.exe"))
        Assert.IsNull(ExternalEditor.NormalizeExecutablePath("\\?\C:\editor.exe"))
    End Sub

    ''' <summary>
    ''' フォルダを VS Code で開くときの VS Code（02 §5.4。M4-97）: Detect と同じ順で Code.exe を探し、見つからなければ Nothing（メモ帳にしない）。
    ''' </summary>
    <TestMethod>
    Public Sub FindsVsCodeOrNothing()
        Dim variables As New Dictionary(Of String, String) From {
            {"LOCALAPPDATA", "C:\Users\u\AppData\Local"}, {"ProgramFiles", "C:\Program Files"},
            {"PATH", "C:\Windows;%APPS%\VS Code\bin"}, {"SystemRoot", "C:\Windows"}}
        Dim lookup As Func(Of String, String) = Function(name) If(variables.ContainsKey(name), variables(name), Nothing)
        Dim expand As Func(Of String, String) = Function(text) text.Replace("%APPS%", "D:\Apps")
        Dim files As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim exists As Func(Of String, Boolean) = Function(path) files.Contains(path)
        Assert.IsNull(ExternalEditor.FindVsCode(exists, lookup, expand), "見つからなければ Nothing")
        Assert.IsTrue(ExternalEditor.Detect(exists, lookup, expand).IsFallback, "Detect はメモ帳のまま")
        ' PATH の bin の code.cmd の 2 つ上
        files.UnionWith({"D:\Apps\VS Code\bin\code.cmd", "D:\Apps\VS Code\Code.exe"})
        Assert.AreEqual("D:\Apps\VS Code\Code.exe", ExternalEditor.FindVsCode(exists, lookup, expand))
        ' すべての利用者の場所は PATH より先、利用者ごとの場所はそれより先
        files.Add("C:\Program Files\Microsoft VS Code\Code.exe")
        Assert.AreEqual("C:\Program Files\Microsoft VS Code\Code.exe", ExternalEditor.FindVsCode(exists, lookup, expand))
        files.Add("C:\Users\u\AppData\Local\Programs\Microsoft VS Code\Code.exe")
        Assert.AreEqual("C:\Users\u\AppData\Local\Programs\Microsoft VS Code\Code.exe", ExternalEditor.FindVsCode(exists, lookup, expand))
        Assert.AreEqual(ExternalEditor.FindVsCode(exists, lookup, expand), ExternalEditor.Detect(exists, lookup, expand).FileName, "Detect と同じものを選ぶ")
        ' 環境変数がなければ、その場所は見ない
        Assert.IsNull(ExternalEditor.FindVsCode(exists, Function(name) Nothing))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() ExternalEditor.FindVsCode(Nothing, lookup))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() ExternalEditor.FindVsCode(exists, Nothing))
    End Sub

    ''' <summary>外部エディタの設定が VS Code の Code.exe か（名前で見る。大文字小文字は区別しない。絶対パスでないもの・空・ほかの名前は違う。M4-97）。</summary>
    <TestMethod>
    Public Sub RecognizesVsCodeExecutable()
        Assert.IsTrue(ExternalEditor.IsVsCodeExecutable("C:\Program Files\Microsoft VS Code\Code.exe"))
        Assert.IsTrue(ExternalEditor.IsVsCodeExecutable(" ""D:\Apps\VSCode\code.EXE"" "), "前後の空白・引用符、大文字小文字")
        Assert.IsTrue(ExternalEditor.IsVsCodeExecutable("\\nas\tools\VS Code\Code.exe"))
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable("C:\Program Files\Microsoft VS Code Insiders\Code - Insiders.exe"))
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable("C:\Program Files\Microsoft VS Code\bin\code.cmd"))
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable("C:\Windows\System32\notepad.exe"))
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable("C:\tools\MyCode.exe"))
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable("Code.exe"), "名前だけ")
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable("VS Code\Code.exe"), "相対パス")
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable("\\?\C:\VS Code\Code.exe"))
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable(""))
        Assert.IsFalse(ExternalEditor.IsVsCodeExecutable(Nothing))
    End Sub

    ''' <summary>
    ''' VS Code でフォルダを開く起動のしかた（M4-97）: 引数はフォルダ 1 つ。空白があれば引用符で囲み、ドライブの直下の末尾の \ が閉じの引用符を逃がさない。
    ''' 実行ファイルの前後の空白・引用符は外す。
    ''' </summary>
    <TestMethod>
    Public Sub PreparesVsCodeFolder()
        Dim launch As EditorLaunch = ExternalEditor.PrepareVsCodeFolder(" ""C:\Program Files\Microsoft VS Code\Code.exe"" ", "C:\work\my project")
        Assert.AreEqual("C:\Program Files\Microsoft VS Code\Code.exe", launch.FileName)
        Assert.AreEqual("""C:\work\my project""", launch.Arguments)
        Assert.IsFalse(launch.IsFallback)
        Assert.AreEqual("C:\work\src", ExternalEditor.PrepareVsCodeFolder("C:\Code\Code.exe", "C:\work\src").Arguments, "空白がなければそのまま")
        Assert.AreEqual("C:\", ExternalEditor.PrepareVsCodeFolder("C:\Code\Code.exe", "C:\").Arguments, "ドライブの直下")
        Assert.AreEqual("""C:\my folder\\""", ExternalEditor.PrepareVsCodeFolder("C:\Code\Code.exe", "C:\my folder\").Arguments, "末尾の \ は閉じの引用符の前で二重")
        Assert.AreEqual("""\\nas\share\a b""", ExternalEditor.PrepareVsCodeFolder("C:\Code\Code.exe", "\\nas\share\a b").Arguments, "共有")
        Assert.AreEqual("C:\100%\a&b^c", ExternalEditor.PrepareVsCodeFolder("C:\Code\Code.exe", "C:\100%\a&b^c").Arguments, "exe には cmd.exe の文字もそのまま")
        Assert.ThrowsExactly(Of ArgumentException)(Function() ExternalEditor.PrepareVsCodeFolder(" ", "C:\work"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ExternalEditor.PrepareVsCodeFolder(Nothing, "C:\work"))
        Assert.ThrowsExactly(Of ArgumentException)(Function() ExternalEditor.PrepareVsCodeFolder("C:\Code\Code.exe", ""))
    End Sub

    ''' <summary>起こすときの作業フォルダは、絶対パスの実行ファイルのあるフォルダ（文書のフォルダにしない）。絶対パスでなければ Nothing（S-07）。</summary>
    <TestMethod>
    Public Sub UsesExecutableDirectoryAsWorkingDirectory()
        Assert.AreEqual("C:\Tools\Editor", ExternalEditor.Prepare(" ""C:\Tools\Editor\ed.exe"" ", ExternalEditor.PlainArguments, "D:\docs\a.md", 1).WorkingDirectory)
        Assert.IsNull(ExternalEditor.ExecutableDirectory("notepad.exe"), "名前だけ")
        Assert.IsNull(ExternalEditor.ExecutableDirectory("tools\ed.exe"), "相対パス")
        Assert.IsNull(ExternalEditor.ExecutableDirectory("\\?\C:\Tools\ed.exe"), "\\?\ の形")
        Assert.IsNull(ExternalEditor.ExecutableDirectory(Nothing))
        Assert.IsNull(ExternalEditor.ExecutableDirectory("C:\" & New String("a"c, 300) & "\ed.exe"), "長すぎる")
        Assert.AreEqual("\\server\share\bin", ExternalEditor.ExecutableDirectory("\\server\share\bin\ed.exe"))
    End Sub

    ''' <summary>シェルが解釈する文字（' ; ` $ ( ) と、cmd.exe の文字）の判定。</summary>
    <TestMethod>
    Public Sub DetectsShellMetaCharacters()
        For Each text As String In {"a'b", "a;b", "a`b", "a$b", "a(b", "a)b", "a%b", "a&b", "a""b"}
            Assert.IsTrue(ExternalEditor.HasShellMetaCharacters(text), text)
        Next
        Assert.IsFalse(ExternalEditor.HasShellMetaCharacters("C:\work\日本語 フォルダ-1_2.x"))
        Assert.IsFalse(ExternalEditor.HasShellMetaCharacters(Nothing))
    End Sub

End Class
