Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ターミナルで開く（M3-21。02 §5.4・07 §1 の 183）の起動のしかた。</summary>
<TestClass>
Public Class TerminalCommandTests

    ''' <summary>作業フォルダに開くフォルダを入れる。{path} はふだんの形で、ドライブの直下の末尾の \ は \\ にする。テンプレートが空なら引数なし。</summary>
    <TestMethod>
    Public Sub PreparesLaunch()
        Dim problem As TerminalProblem
        Dim launch As TerminalLaunch = TerminalCommand.Prepare(" ""C:\Tools\term.exe"" ", "--cwd ""{path}""", "\\?\C:\work\docs", problem)
        Assert.AreEqual(TerminalProblem.None, problem)
        Assert.AreEqual("C:\Tools\term.exe", launch.FileName)
        Assert.AreEqual("--cwd ""C:\work\docs""", launch.Arguments)
        Assert.AreEqual("C:\work\docs", launch.WorkingDirectory)
        Assert.AreEqual("--cwd ""C:\\""", TerminalCommand.Prepare("C:\Tools\term.exe", "--cwd ""{path}""", "C:\", problem).Arguments, "ドライブの直下")
        Assert.AreEqual("", TerminalCommand.Prepare("C:\Tools\term.exe", "", "C:\work", problem).Arguments)
        Assert.AreEqual(TerminalCommand.WindowsTerminalArguments, TerminalCommand.Prepare("C:\wt.exe", TerminalCommand.WindowsTerminalArguments, "\\server\share", problem).Arguments)
    End Sub

    ''' <summary>
    ''' 作業フォルダにできない長さ（258 文字以上）は開かない。.exe・.com でない実行ファイルには、cmd.exe が解釈する文字を含むパスを渡さない（{path} を使わない
    ''' テンプレートでも、作業フォルダのパスに同じ規則を当てる）。
    ''' </summary>
    <TestMethod>
    Public Sub RejectsLongOrUnsafePaths()
        Dim problem As TerminalProblem
        Dim longFolder As String = "C:\" & New String("a"c, 255)
        Assert.IsNull(TerminalCommand.Prepare("C:\wt.exe", "", longFolder, problem))
        Assert.AreEqual(TerminalProblem.TooLong, problem)
        Assert.IsNotNull(TerminalCommand.Prepare("C:\wt.exe", "", "C:\" & New String("a"c, 254), problem), "257 文字までは開ける")
        Assert.IsNull(TerminalCommand.Prepare("C:\Tools\term.cmd", "", "C:\100%\docs", problem))
        Assert.AreEqual(TerminalProblem.UnsafePath, problem)
        Assert.IsNull(TerminalCommand.Prepare("C:\Tools\term", "{path}", "C:\a&b", problem), "拡張子のない名前も確かめる")
        Assert.IsNotNull(TerminalCommand.Prepare("C:\Tools\term.exe", "", "C:\100%\docs", problem), ".exe には渡せる")
        Assert.AreEqual(TerminalProblem.None, problem)
        Assert.ThrowsExactly(Of ArgumentException)(Function() TerminalCommand.Prepare("  ", "", "C:\work", problem))
        Assert.ThrowsExactly(Of ArgumentException)(Function() TerminalCommand.Prepare(" """" ", "", "C:\work", problem))
    End Sub

    ''' <summary>設定の実行ファイルは、前後の空白・引用符を外して空なら、設定していないもの（引用符だけの値も。M3-21 の code-reviewer の指摘）。</summary>
    <TestMethod>
    Public Sub CleansConfiguredFileName()
        Assert.AreEqual("", TerminalCommand.CleanFileName(Nothing))
        Assert.AreEqual("", TerminalCommand.CleanFileName(" """" "))
        Assert.AreEqual("", TerminalCommand.CleanFileName(""" "" "))
        Assert.AreEqual("C:\Tools\term.exe", TerminalCommand.CleanFileName(" ""C:\Tools\term.exe"" "))
    End Sub

    ''' <summary>壊れた環境変数（使えない文字・相対パス）は飛ばす（例外にしない）。</summary>
    <TestMethod>
    Public Sub SkipsBrokenVariables()
        Dim variables As New Dictionary(Of String, String) From {{"LOCALAPPDATA", "C:\bad|dir"}, {"ProgramFiles", "relative"}, {"SystemRoot", "C:\Windows"}}
        Dim found As List(Of TerminalLaunch) = TerminalCommand.DefaultCandidates(Function(path) True, Function(name) If(variables.ContainsKey(name), variables(name), Nothing))
        CollectionAssert.AreEqual({"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"}, found.Select(Function(launch) launch.FileName).ToArray())
    End Sub

    ''' <summary>
    ''' 既定の候補は、Windows Terminal → PowerShell 7 → PATH の中の絶対パスのフォルダにある pwsh.exe（相対・ドライブの中の相対は見ない）→ Windows PowerShell の
    ''' 順に、見つかったものだけ。同じ場所は 1 回。
    ''' </summary>
    <TestMethod>
    Public Sub FindsDefaultCandidatesInFixedPlaces()
        Dim variables As New Dictionary(Of String, String) From {
            {"LOCALAPPDATA", "C:\Users\me\AppData\Local"}, {"ProgramFiles", "C:\Program Files"}, {"SystemRoot", "C:\Windows"},
            {"PATH", ".;tools;C:tools;%TOOLS%;C:\Program Files\PowerShell\7;""D:\pwsh"";bad|path"}}
        Dim existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "C:\Users\me\AppData\Local\Microsoft\WindowsApps\wt.exe", "C:\Program Files\PowerShell\7\pwsh.exe", "D:\pwsh\pwsh.exe", "E:\tools\pwsh.exe",
            "C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", "tools\pwsh.exe", ".\pwsh.exe"}
        Dim found As List(Of TerminalLaunch) = TerminalCommand.DefaultCandidates(Function(path) existing.Contains(path), Function(name) If(variables.ContainsKey(name), variables(name), Nothing),
                                                                                 Function(text) text.Replace("%TOOLS%", "E:\tools"))
        CollectionAssert.AreEqual({
            "C:\Users\me\AppData\Local\Microsoft\WindowsApps\wt.exe " & TerminalCommand.WindowsTerminalArguments,
            "C:\Program Files\PowerShell\7\pwsh.exe " & TerminalCommand.PowerShellArguments,
            "E:\tools\pwsh.exe " & TerminalCommand.PowerShellArguments,
            "D:\pwsh\pwsh.exe " & TerminalCommand.PowerShellArguments,
            "C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe " & TerminalCommand.PowerShellArguments},
            found.Select(Function(launch) launch.FileName & " " & launch.Arguments).ToArray())
        Assert.AreEqual(0, TerminalCommand.DefaultCandidates(Function(path) False, Function(name) Nothing).Count)
    End Sub

    ''' <summary>{path} を引数に入れるテンプレートは、実行ファイルが .exe（シェルの powershell.exe など）でも、シェルが解釈する文字を含むパスを渡さない（S-23）。</summary>
    <TestMethod>
    Public Sub RejectsShellMetaCharactersWhenPathIsInArguments()
        Dim problem As TerminalProblem
        Dim ps As String = "C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"
        Dim template As String = "-NoExit -Command ""Set-Location '{path}'"""
        For Each folder As String In {"C:\x'; calc; '", "C:\a`b", "C:\a$b", "C:\a(b)", "C:\a;b"}
            Assert.IsNull(TerminalCommand.Prepare(ps, template, folder, problem), folder)
            Assert.AreEqual(TerminalProblem.UnsafePath, problem, folder)
        Next
        Assert.IsNotNull(TerminalCommand.Prepare(ps, template, "C:\work\docs", problem), "ふつうのパスは渡す")
        Assert.IsNotNull(TerminalCommand.Prepare(ps, "-NoExit", "C:\x'; calc; '", problem), "{path} を使わないテンプレートは、作業フォルダで渡すので開ける")
        Assert.AreEqual(TerminalProblem.None, problem)
    End Sub

    ''' <summary>{path} の確かめは、実行ファイルがシェルのときだけ（wt.exe などには、括弧を含むパスも渡せる。cmd.exe は cmd の文字も断る）。</summary>
    <TestMethod>
    Public Sub ChecksShellCharactersOnlyForShells()
        Dim problem As TerminalProblem
        Assert.IsNotNull(TerminalCommand.Prepare("C:\Tools\wt.exe", "-d ""{path}""", "C:\Program Files (x86)\a", problem))
        Assert.IsNotNull(TerminalCommand.Prepare("C:\Tools\wt.exe", "-d ""{path}""", "C:\新しいフォルダー (2)", problem))
        Assert.IsNull(TerminalCommand.Prepare("C:\Windows\System32\WindowsPowerShell\v1.0\POWERSHELL.EXE", "-Command ""cd '{path}'""", "C:\x'; calc; '", problem))
        Assert.AreEqual(TerminalProblem.UnsafePath, problem)
        Assert.IsNull(TerminalCommand.Prepare("C:\Windows\System32\cmd.exe", "/k cd ""{path}""", "C:\a&calc", problem))
        Assert.AreEqual(TerminalProblem.UnsafePath, problem)
        Assert.IsTrue(ExternalEditor.IsShellExecutable("""C:\Program Files\PowerShell\7\pwsh.exe"""))
        Assert.IsFalse(ExternalEditor.IsShellExecutable("C:\Tools\wt.exe"))
    End Sub

End Class
