Imports System.Globalization
Imports System.IO

Namespace FileSystem

    ''' <summary>外部エディタで開くための起動のしかた（実行ファイルと引数）。</summary>
    Public NotInheritable Class EditorLaunch

        Public Sub New(fileName As String, arguments As String, Optional isFallback As Boolean = False, Optional workingDirectory As String = Nothing)
            Me.FileName = fileName
            Me.Arguments = arguments
            Me.IsFallback = isFallback
            Me.WorkingDirectory = workingDirectory
        End Sub

        ''' <summary>
        ''' 起こすときの作業フォルダ（実行ファイルのあるフォルダ。Nothing なら指定しない）。指定しないと、このアプリの今のフォルダ（文書のフォルダだったこともある）
        ''' が、名前だけで読まれる DLL の探し先になる（S-07）。
        ''' </summary>
        Public ReadOnly Property WorkingDirectory As String

        Public ReadOnly Property FileName As String
        Public ReadOnly Property Arguments As String

        ''' <summary>既定を探して見つからず、メモ帳にした（設定に残さない。後で VS Code を入れたら、次に探すときに見つかるように）。</summary>
        Public ReadOnly Property IsFallback As Boolean

    End Class

    ''' <summary>
    ''' 外部エディタ（02 §8。M2-53）。設定の実行ファイルと引数のテンプレート（<c>{path}</c>・<c>{line}</c> を置き換える）から、起動のしかたを作る。
    ''' 起動はシェルを通さずに（<c>UseShellExecute</c> を False にして）実行ファイルを直接起こす前提。実行ファイルが <c>.exe</c>・<c>.com</c> でなければ
    ''' （<c>.cmd</c>・<c>.bat</c> は cmd.exe が引数を解釈し、引用符の中でも <c>%名前%</c> を展開する。拡張子のない名前も、それらに当たりうる）、
    ''' 危ない文字を含むパスは渡さない。初回の既定は VS Code（見つからなければメモ帳）。VS Code は <c>bin\code.cmd</c> ではなく、その 2 つ上のフォルダの
    ''' <c>Code.exe</c> を使う。
    ''' </summary>
    Public NotInheritable Class ExternalEditor

        Private Sub New()
        End Sub

        ''' <summary>VS Code の引数のテンプレート（行を指定して開く）。</summary>
        Public Const VsCodeArguments As String = "-g ""{path}:{line}"""

        ''' <summary>メモ帳など、行を指定できないエディタの引数のテンプレート。</summary>
        Public Const PlainArguments As String = """{path}"""

        ''' <summary>cmd.exe に渡すと危ない文字（cmd.exe が解釈する文字・改行・NUL）。</summary>
        Private Shared ReadOnly UnsafeCharacters As Char() = {"%"c, "^"c, "&"c, "|"c, "<"c, ">"c, """"c, ChrW(13), ChrW(10), ChrW(0)}

        ''' <summary>
        ''' 起動のしかたを作る。editorPath は実行ファイル（前後の空白・引用符は外す）、template は引数のテンプレート、path は開くファイル（通常のパス）、
        ''' line は行（1 から。1 未満は 1）。実行ファイルが <c>.exe</c>・<c>.com</c> でなく、path に危ない文字があれば Nothing（安全に渡せない）。
        ''' </summary>
        Public Shared Function Prepare(editorPath As String, template As String, path As String, line As Integer) As EditorLaunch
            If String.IsNullOrWhiteSpace(editorPath) Then Throw New ArgumentException("エディタの実行ファイルが空です。", NameOf(editorPath))
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim fileName As String = CleanFileName(editorPath)
            If fileName.Length = 0 Then Throw New ArgumentException("エディタの実行ファイルが空です。", NameOf(editorPath))
            If NeedsSafePath(fileName) AndAlso path.IndexOfAny(UnsafeCharacters) >= 0 Then Return Nothing
            Return New EditorLaunch(fileName, ExpandArguments(template, path, line), workingDirectory:=ExecutableDirectory(fileName))
        End Function

        ''' <summary>作業フォルダの長さの上限（MAX_PATH から、末尾の区切りと終端の分を引いたもの。長いパスは作業フォルダにできない）。</summary>
        Private Const MaxWorkingDirectoryLength As Integer = 258

        ''' <summary>
        ''' 実行ファイル（絶対パス）のあるフォルダ。絶対パスでない・長すぎる・使えない文字を含むときは Nothing（作業フォルダを指定しない）。
        ''' </summary>
        Public Shared Function ExecutableDirectory(executablePath As String) As String
            If NormalizeExecutablePath(executablePath) Is Nothing OrElse String.IsNullOrEmpty(CleanFileName(executablePath)) Then Return Nothing
            Try
                Dim directory As String = Path.GetDirectoryName(CleanFileName(executablePath))
                If String.IsNullOrEmpty(directory) OrElse directory.Length >= MaxWorkingDirectoryLength Then Return Nothing
                Return directory
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is NotSupportedException
                ' 使えない文字・長すぎるパス（PathTooLongException）は、作業フォルダを指定しない
                Return Nothing
            End Try
        End Function

        ''' <summary>
        ''' テンプレートの <c>{line}</c> を行の番号に、<c>{path}</c> を path に置き換える（この順。path の中の <c>{line}</c> は置き換えない。ほかの文字はそのまま。
        ''' 引用符はテンプレートに書く）。テンプレートが空なら、path を引用符で囲んだものにする。
        ''' </summary>
        Public Shared Function ExpandArguments(template As String, path As String, line As Integer) As String
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            Dim text As String = If(String.IsNullOrWhiteSpace(template), PlainArguments, template)
            Return text.Replace("{line}", Math.Max(1, line).ToString(CultureInfo.InvariantCulture)).Replace("{path}", path)
        End Function

        ''' <summary>
        ''' 実行ファイルに渡すパスを確かめる必要があるか（<c>.exe</c>・<c>.com</c> でない。<c>.cmd</c>・<c>.bat</c> は cmd.exe が引数を解釈し、拡張子のない名前は
        ''' それらに当たりうる）。
        ''' </summary>
        Public Shared Function NeedsSafePath(editorPath As String) As Boolean
            Dim fileName As String = CleanFileName(editorPath)
            Return Not (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) OrElse fileName.EndsWith(".com", StringComparison.OrdinalIgnoreCase))
        End Function

        ''' <summary>text に、cmd.exe に渡すと危ない文字（cmd.exe が解釈する文字・改行・NUL）があるか（ターミナルでも同じ規則を当てる。M3-21）。</summary>
        Public Shared Function HasUnsafeCharacters(text As String) As Boolean
            Return text IsNot Nothing AndAlso text.IndexOfAny(UnsafeCharacters) >= 0
        End Function

        ''' <summary>
        ''' text に、シェル（<c>cmd.exe</c>・<c>powershell.exe</c>）が解釈する文字があるか（<see cref="HasUnsafeCharacters"/> の文字と、<c>'</c>・<c>;</c>・<c>`</c>・<c>$</c>・
        ''' <c>(</c>・<c>)</c>）。実行ファイルがシェルのとき、引数のテンプレートの <c>{path}</c> に入れるパスに当てる（実行ファイルが <c>.exe</c> でも、シェルは引数を
        ''' コマンドとして解釈する。<see cref="IsShellExecutable"/> のときだけ当てる。S-23）。
        ''' </summary>
        Public Shared Function HasShellMetaCharacters(text As String) As Boolean
            Return text IsNot Nothing AndAlso (text.IndexOfAny(UnsafeCharacters) >= 0 OrElse text.IndexOfAny(ShellOnlyCharacters) >= 0)
        End Function

        ''' <summary>
        ''' 実行ファイルがシェル（引数をコマンドとして解釈する <c>powershell.exe</c>・<c>pwsh.exe</c>・<c>cmd.exe</c>・<c>wsl.exe</c>・<c>bash.exe</c>・<c>sh.exe</c>。
        ''' 大文字小文字によらない）か。<see cref="HasShellMetaCharacters"/> を当てるのは、これのときだけ。
        ''' </summary>
        Public Shared Function IsShellExecutable(executablePath As String) As Boolean
            Dim name As String = Path.GetFileName(CleanFileName(executablePath).Replace("/"c, "\"c))
            Return ShellNames.Contains(name)
        End Function

        Private Shared ReadOnly ShellNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "powershell.exe", "pwsh.exe", "cmd.exe", "wsl.exe", "bash.exe", "sh.exe"}

        ''' <summary>cmd.exe に加えて、PowerShell などが解釈する文字。</summary>
        Private Shared ReadOnly ShellOnlyCharacters As Char() = {"'"c, ";"c, "`"c, "$"c, "("c, ")"c}

        ''' <summary>
        ''' 設定の画面に入力した実行ファイル（外部エディタ・ターミナル。M3-40）をそろえる。前後の空白と引用符を外す。空なら空の文字列（既定を使う）。
        ''' 絶対パスでない・<c>\\?\</c>・<c>\\.\</c> の形なら Nothing（名前だけで起こすと、今のフォルダなどにある同じ名前の exe が動きうるため。
        ''' 02 §5.4）。ファイルがあるかは確かめない（起こすときに確かめ、起こせなければ知らせる）。
        ''' </summary>
        Public Shared Function NormalizeExecutablePath(text As String) As String
            Dim path As String = CleanFileName(text)
            If path.Length = 0 Then Return ""
            If path.StartsWith("\\?\", StringComparison.Ordinal) OrElse path.StartsWith("\\.\", StringComparison.Ordinal) Then Return Nothing
            Return If(FolderPath.Normalize(path) Is Nothing, Nothing, path)
        End Function

        ''' <summary>前後の空白と引用符を外した実行ファイル。</summary>
        Private Shared Function CleanFileName(editorPath As String) As String
            If editorPath Is Nothing Then Return ""
            Return editorPath.Trim().Trim(""""c).Trim()
        End Function

        ''' <summary>
        ''' 既定のエディタを探す（初回だけ）。VS Code の <c>Code.exe</c>（利用者ごとの場所 → すべての利用者の場所。見つからなければ、PATH のうち絶対パスの
        ''' <c>bin</c> フォルダにある <c>code.cmd</c> の 2 つ上）、なければメモ帳（<see cref="EditorLaunch.IsFallback"/>）。決まった場所を先に見る（PATH の
        ''' 切断したネットワークの場所で待たないように）。fileExists はファイルがあるか、variable は環境変数（LOCALAPPDATA・ProgramFiles・SystemRoot・PATH）、
        ''' expand は PATH の要素の環境変数の展開を返す（テストでは差し替える）。
        ''' </summary>
        Public Shared Function Detect(fileExists As Func(Of String, Boolean), variable As Func(Of String, String), Optional expand As Func(Of String, String) = Nothing) As EditorLaunch
            Dim code As String = FindVsCode(fileExists, variable, expand)
            If code IsNot Nothing Then Return New EditorLaunch(code, VsCodeArguments)
            Dim systemRoot As String = variable("SystemRoot")
            Dim notepad As String = If(String.IsNullOrEmpty(systemRoot), "notepad.exe", Path.Combine(systemRoot, "System32", "notepad.exe"))
            Return New EditorLaunch(notepad, PlainArguments, isFallback:=True)
        End Function

        ''' <summary>
        ''' VS Code の <c>Code.exe</c> を探す（見つからなければ Nothing）。利用者ごとの場所 → すべての利用者の場所 → PATH のうち絶対パスの <c>bin</c> フォルダに
        ''' ある <c>code.cmd</c> の 2 つ上（<see cref="Detect"/> と同じ順。フォルダを VS Code で開くときにも使う。02 §5.4。M4-97）。引数は <see cref="Detect"/> と同じ。
        ''' </summary>
        Public Shared Function FindVsCode(fileExists As Func(Of String, Boolean), variable As Func(Of String, String), Optional expand As Func(Of String, String) = Nothing) As String
            If fileExists Is Nothing Then Throw New ArgumentNullException(NameOf(fileExists))
            If variable Is Nothing Then Throw New ArgumentNullException(NameOf(variable))
            Dim fixedCandidates As New List(Of String)()
            Dim localAppData As String = variable("LOCALAPPDATA")
            If Not String.IsNullOrEmpty(localAppData) Then fixedCandidates.Add(Path.Combine(localAppData, "Programs", "Microsoft VS Code", VsCodeFileName))
            Dim programFiles As String = variable("ProgramFiles")
            If Not String.IsNullOrEmpty(programFiles) Then fixedCandidates.Add(Path.Combine(programFiles, "Microsoft VS Code", VsCodeFileName))
            For Each candidate As String In fixedCandidates
                If fileExists(candidate) Then Return candidate
            Next
            Return FindInPath(variable("PATH"), fileExists, If(expand, Function(text As String) text))
        End Function

        ''' <summary>VS Code の実行ファイルの名前。</summary>
        Private Const VsCodeFileName As String = "Code.exe"

        ''' <summary>
        ''' 外部エディタの設定の実行ファイル（executablePath）が VS Code の <c>Code.exe</c> か（名前で見る。大文字小文字は区別しない。前後の空白・引用符は外す）。
        ''' 絶対パスでないもの・空は False（<see cref="NormalizeExecutablePath"/> と同じ決まり）。ファイルがあるかは確かめない。フォルダを VS Code で開くときに、
        ''' 設定の VS Code を使うかを決める（02 §5.4。M4-97）。
        ''' </summary>
        Public Shared Function IsVsCodeExecutable(executablePath As String) As Boolean
            Dim normalized As String = NormalizeExecutablePath(executablePath)
            If String.IsNullOrEmpty(normalized) Then Return False
            Return String.Equals(Path.GetFileName(normalized), VsCodeFileName, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>
        ''' VS Code（codePath の <c>Code.exe</c>。前後の空白・引用符は外す）でフォルダ（folder。ふだんのパス）を開く起動のしかた。引数はフォルダ 1 つで、
        ''' 空白があれば引用符で囲み、末尾の <c>\</c>（ドライブの直下）が閉じの引用符を逃がさないようにする（<see cref="Update.CommandLineText.Quote"/>。
        ''' 02 §5.4。M4-97）。シェルを通さずに起こす前提。
        ''' </summary>
        Public Shared Function PrepareVsCodeFolder(codePath As String, folder As String) As EditorLaunch
            Dim fileName As String = CleanFileName(codePath)
            If fileName.Length = 0 Then Throw New ArgumentException("VS Code の実行ファイルが空です。", NameOf(codePath))
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            Return New EditorLaunch(fileName, Update.CommandLineText.Quote(folder))
        End Function

        ''' <summary>PATH の絶対パスの <c>bin</c> フォルダにある <c>code.cmd</c> から、2 つ上の <c>Code.exe</c> を探す（なければ Nothing）。</summary>
        Private Shared Function FindInPath(pathVariable As String, fileExists As Func(Of String, Boolean), expand As Func(Of String, String)) As String
            If String.IsNullOrEmpty(pathVariable) Then Return Nothing
            For Each element As String In pathVariable.Split(";"c)
                Dim folder As String = expand(element.Trim().Trim(""""c)).Trim()
                If folder.Length = 0 Then Continue For
                Try
                    ' 相対パス（今のフォルダからの）は使わない。bin フォルダでなければ、2 つ上は VS Code の場所ではない
                    If Not Path.IsPathRooted(folder) OrElse Not String.Equals(Path.GetFileName(folder.TrimEnd("\"c)), "bin", StringComparison.OrdinalIgnoreCase) Then Continue For
                    Dim install As String = Path.GetDirectoryName(folder.TrimEnd("\"c))
                    If install Is Nothing Then Continue For
                    Dim exe As String = Path.Combine(install, "Code.exe")
                    If fileExists(Path.Combine(folder, "code.cmd")) AndAlso fileExists(exe) Then Return exe
                Catch ex As ArgumentException
                    ' PATH の壊れた要素（使えない文字）は飛ばす
                End Try
            Next
            Return Nothing
        End Function

    End Class

End Namespace
