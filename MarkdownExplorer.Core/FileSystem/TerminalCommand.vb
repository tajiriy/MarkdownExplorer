Imports System.IO

Namespace FileSystem

    ''' <summary>ターミナルの起動のしかた（実行ファイル・引数・作業フォルダ）。</summary>
    Public NotInheritable Class TerminalLaunch

        Public Sub New(fileName As String, arguments As String, Optional workingDirectory As String = Nothing)
            Me.FileName = fileName
            Me.Arguments = arguments
            Me.WorkingDirectory = workingDirectory
        End Sub

        Public ReadOnly Property FileName As String
        Public ReadOnly Property Arguments As String

        ''' <summary>作業フォルダ（開くフォルダ。既定の候補では Nothing）。</summary>
        Public ReadOnly Property WorkingDirectory As String

    End Class

    ''' <summary>ターミナルで開けないわけ（<see cref="TerminalCommand.Prepare"/>）。</summary>
    Public Enum TerminalProblem
        ''' <summary>開ける。</summary>
        None
        ''' <summary>フォルダのパスが長すぎて、作業フォルダにできない（<see cref="TerminalCommand.MaxWorkingDirectoryLength"/> 文字以上）。</summary>
        TooLong
        ''' <summary><c>.exe</c>・<c>.com</c> でない実行ファイルに、cmd.exe が解釈する文字を含むパスを渡すことになる。</summary>
        UnsafePath
    End Enum

    ''' <summary>
    ''' ターミナルで開く（02 §5.4 の「ターミナルで開く」。07 §1 の 183。M3-21）。設定の実行ファイルと引数のテンプレート（<c>{path}</c> を開くフォルダの
    ''' パスに置き換える。省略できる）から、起動のしかたを作る。いつも開くフォルダを作業フォルダにし、シェルを通さずに実行ファイルを直接起こす前提。
    ''' 設定が空なら、Windows Terminal（<c>-d .</c>）→ PowerShell 7 → Windows PowerShell（<c>-NoExit</c>）を、決まった場所の絶対パスで探す（パスを
    ''' 引数に入れず、作業フォルダで渡す）。
    ''' </summary>
    Public NotInheritable Class TerminalCommand

        Private Sub New()
        End Sub

        ''' <summary>Windows Terminal の既定の引数（今のフォルダ〔作業フォルダ〕で開く）。</summary>
        Public Const WindowsTerminalArguments As String = "-d ."

        ''' <summary>PowerShell の既定の引数（開いたままにする）。</summary>
        Public Const PowerShellArguments As String = "-NoExit"

        ''' <summary>作業フォルダにできるパスの長さの上限（これ以上は作業フォルダにできない。MAX_PATH から、末尾の区切りと終端の分を引いたもの）。</summary>
        Public Const MaxWorkingDirectoryLength As Integer = 258

        ''' <summary>
        ''' 起動のしかたを作る。fileName は実行ファイル（前後の空白・引用符は外す）、template は引数のテンプレート、folder は開くフォルダ（ふだんの形にする）。
        ''' 作業フォルダにできない長さ・<c>.exe</c>・<c>.com</c> でない実行ファイルに危ない文字を含むパス（<c>{path}</c> を使わないテンプレートでも、作業フォルダの
        ''' パスに同じ規則を当てる）なら、problem にわけを入れて Nothing を返す。
        ''' </summary>
        Public Shared Function Prepare(fileName As String, template As String, folder As String, ByRef problem As TerminalProblem) As TerminalLaunch
            problem = TerminalProblem.None
            Dim exe As String = CleanFileName(fileName)
            If exe.Length = 0 Then Throw New ArgumentException("ターミナルの実行ファイルが空です。", NameOf(fileName))
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            Dim normal As String = LongPath.ToNormal(folder)
            If normal.Length >= MaxWorkingDirectoryLength Then
                problem = TerminalProblem.TooLong
                Return Nothing
            End If
            If ExternalEditor.NeedsSafePath(exe) AndAlso ExternalEditor.HasUnsafeCharacters(normal) Then
                problem = TerminalProblem.UnsafePath
                Return Nothing
            End If
            ' {path} を引数に入れて、実行ファイルがシェル（powershell.exe・cmd.exe など。.exe でも引数をコマンドとして解釈する）なら、危ない文字のあるパスは渡さない
            ' （wt.exe など、ふつうの exe には、括弧などを含むパスも渡せる。S-23）
            If Not String.IsNullOrEmpty(template) AndAlso template.Contains("{path}") AndAlso ExternalEditor.IsShellExecutable(exe) AndAlso ExternalEditor.HasShellMetaCharacters(normal) Then
                problem = TerminalProblem.UnsafePath
                Return Nothing
            End If
            Return New TerminalLaunch(exe, ExpandArguments(template, normal), normal)
        End Function

        ''' <summary>
        ''' 設定の実行ファイルから、前後の空白と引用符を外したもの（Nothing は空）。空なら、設定していないものとして既定の候補を使う（引用符だけの値も）。
        ''' </summary>
        Public Shared Function CleanFileName(fileName As String) As String
            Return If(fileName, "").Trim().Trim(""""c).Trim()
        End Function

        ''' <summary>
        ''' テンプレートの <c>{path}</c> を folder に置き換える。末尾が <c>\</c>（ドライブの直下）なら <c>\\</c> にして入れる（引用符の直前の <c>\</c> を、引数の
        ''' 決まりどおりに 2 つにする。<c>"{path}"</c> が <c>"C:\"</c> になって、閉じの引用符がエスケープされないように）。テンプレートが空なら空。
        ''' </summary>
        Public Shared Function ExpandArguments(template As String, folder As String) As String
            If folder Is Nothing Then Throw New ArgumentNullException(NameOf(folder))
            If String.IsNullOrWhiteSpace(template) Then Return ""
            Dim value As String = If(folder.EndsWith("\", StringComparison.Ordinal), folder & "\", folder)
            Return template.Replace("{path}", value)
        End Function

        ''' <summary>
        ''' 既定の候補（見つかったものを順に。起動に失敗したら次を使う）。名前では起こさず、決まった場所の絶対パスで探す（名前だけで起こすと、このアプリの
        ''' 今のフォルダなどにある同じ名前の exe が動きうるため）: <c>%LOCALAPPDATA%\Microsoft\WindowsApps\wt.exe</c> → <c>%ProgramFiles%\PowerShell\7\pwsh.exe</c>
        ''' → PATH の中の絶対パスのフォルダにある <c>pwsh.exe</c>（今のフォルダは見ない）→ <c>%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe</c>。
        ''' fileExists はファイルがあるか、variable は環境変数（LOCALAPPDATA・ProgramFiles・PATH・SystemRoot）、expand は PATH の要素の環境変数の展開を返す
        ''' （テストでは差し替える。ファイルに触れるので UI スレッドの外で呼ぶ）。
        ''' </summary>
        Public Shared Function DefaultCandidates(fileExists As Func(Of String, Boolean), variable As Func(Of String, String),
                                                 Optional expand As Func(Of String, String) = Nothing) As List(Of TerminalLaunch)
            If fileExists Is Nothing Then Throw New ArgumentNullException(NameOf(fileExists))
            If variable Is Nothing Then Throw New ArgumentNullException(NameOf(variable))
            Dim expandText As Func(Of String, String) = If(expand, Function(text As String) text)
            Dim candidates As New List(Of TerminalLaunch)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            ' folder の下の parts を候補にする（絶対パスでない・使えない文字を含む〔壊れた環境変数・PATH の要素〕場所は飛ばす）
            Dim add As Action(Of String, String(), String) =
                Sub(folder, parts, arguments)
                    If String.IsNullOrEmpty(folder) OrElse FolderPath.Normalize(folder) Is Nothing Then Return
                    Dim candidate As String
                    Try
                        candidate = Path.Combine({folder}.Concat(parts).ToArray())
                    Catch ex As ArgumentException
                        Return
                    End Try
                    If seen.Add(candidate) AndAlso fileExists(candidate) Then candidates.Add(New TerminalLaunch(candidate, arguments))
                End Sub
            add(variable("LOCALAPPDATA"), {"Microsoft", "WindowsApps", "wt.exe"}, WindowsTerminalArguments)
            add(variable("ProgramFiles"), {"PowerShell", "7", "pwsh.exe"}, PowerShellArguments)
            Dim pathVariable As String = variable("PATH")
            If Not String.IsNullOrEmpty(pathVariable) Then
                For Each element As String In pathVariable.Split(";"c)
                    ' 絶対パス（ドライブ名か、共有名まである UNC）でないもの（今のフォルダからの相対・ドライブの中の相対）は使わない
                    add(expandText(element.Trim().Trim(""""c)).Trim(), {"pwsh.exe"}, PowerShellArguments)
                Next
            End If
            add(variable("SystemRoot"), {"System32", "WindowsPowerShell", "v1.0", "powershell.exe"}, PowerShellArguments)
            Return candidates
        End Function

    End Class

End Namespace
