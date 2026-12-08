Imports System.IO
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Documents

    ''' <summary>独自スタイルの名前に使えないわけ（<see cref="UserStyleCatalog.CheckName"/>・<see cref="UserStyleCatalog.CheckNewName"/>）。</summary>
    Public Enum UserStyleNameProblem
        ''' <summary>使える。</summary>
        None
        ''' <summary>空。</summary>
        Empty
        ''' <summary>長すぎる（<see cref="UserStyleCatalog.MaxNameLength"/> 文字を超える）。</summary>
        TooLong
        ''' <summary>ファイルの名前に使えない文字（<c>\ / : * ? " &lt; &gt; |</c> と制御文字）がある。</summary>
        InvalidCharacters
        ''' <summary>先頭・末尾が空白か、末尾が「.」。</summary>
        BadEnd
        ''' <summary>Windows が使う名前（CON・NUL・COM1 など）。</summary>
        Reserved
        ''' <summary>同じ名前（大文字小文字を区別しない）の独自スタイルがある。</summary>
        Exists
    End Enum

    ''' <summary>新しい独自スタイルのもとにするもの（02 §7.8 の「追加」。M4-85）。</summary>
    Public Enum UserStyleBase
        ''' <summary>ひな形（使い方の説明と、コメントにした例。作っただけでは見た目を変えない）。</summary>
        Template
        ''' <summary>見本「くっきり」（GitHub のスタイルとの違いとして書いた、そのまま使えるスタイル）。</summary>
        Crisp
    End Enum

    ''' <summary>スタイルのフォルダの独自スタイルの一覧（02 §7.8。名前の順）。</summary>
    Public NotInheritable Class UserStyleList

        Public Sub New(names As IReadOnlyList(Of String), omitted As Integer)
            If names Is Nothing Then Throw New ArgumentNullException(NameOf(names))
            If omitted < 0 Then Throw New ArgumentOutOfRangeException(NameOf(omitted))
            Me.Names = names
            Me.Omitted = omitted
        End Sub

        ''' <summary>空の一覧。</summary>
        Public Shared ReadOnly Property Empty As New UserStyleList(Array.Empty(Of String)(), 0)

        ''' <summary>独自スタイルの名前（名前の順。<see cref="UserStyleCatalog.MaxStyles"/> 個まで）。</summary>
        Public ReadOnly Property Names As IReadOnlyList(Of String)

        ''' <summary>上限を超えたので出さなかった数。</summary>
        Public ReadOnly Property Omitted As Integer

        ''' <summary>name の独自スタイルがあるか（大文字小文字を区別しない）。</summary>
        Public Function Contains(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return False
            For Each candidate As String In Names
                If String.Equals(candidate, name, StringComparison.OrdinalIgnoreCase) Then Return True
            Next
            Return False
        End Function

        ''' <summary>同じ名前が同じ順に並んでいるか（大文字小文字も比べる）。</summary>
        Public Function SameAs(other As UserStyleList) As Boolean
            If other Is Nothing OrElse other.Omitted <> Omitted OrElse other.Names.Count <> Names.Count Then Return False
            For index As Integer = 0 To Names.Count - 1
                If Not String.Equals(Names(index), other.Names(index), StringComparison.Ordinal) Then Return False
            Next
            Return True
        End Function

    End Class

    ''' <summary>独自スタイルのファイルの場所（スタイルのフォルダと名前）。</summary>
    Public NotInheritable Class UserStyleLocation

        Public Sub New(folder As String, name As String)
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            Me.Folder = folder
            Me.Name = name
        End Sub

        ''' <summary>スタイルのフォルダ。</summary>
        Public ReadOnly Property Folder As String

        ''' <summary>独自スタイルの名前（ファイルの名前から <c>.css</c> を除いたもの）。</summary>
        Public ReadOnly Property Name As String

    End Class

    ''' <summary>
    ''' 独自スタイル（02 §7.8。M4-73）の一覧と名前の決まり。独自スタイルは、スタイルのフォルダの直下にある <c>.css</c> のファイル 1 つずつで、名前はファイルの
    ''' 名前から <c>.css</c> を除いたもの。ファイルシステムには、渡された列挙を通してだけ触れる（UI スレッドからは呼ばない）。
    ''' </summary>
    Public NotInheritable Class UserStyleCatalog

        Private Sub New()
        End Sub

        ''' <summary>独自スタイルのファイルの拡張子（大文字小文字は区別しない）。</summary>
        Public Const Extension As String = ".css"

        ''' <summary>一覧に出す数の上限。</summary>
        Public Const MaxStyles As Integer = 200

        ''' <summary>名前の長さの上限。</summary>
        Public Const MaxNameLength As Integer = 64

        ''' <summary>使うスタイルのフォルダ（設定が空なら既定。設定が使えない形でも既定）。</summary>
        Public Shared Function ResolveFolder(setting As String, defaultFolder As String) As String
            If String.IsNullOrEmpty(defaultFolder) Then Throw New ArgumentException("既定のフォルダが空です。", NameOf(defaultFolder))
            Dim folder As String = NormalizeFolderSetting(setting)
            Return If(String.IsNullOrEmpty(folder), defaultFolder, folder)
        End Function

        ''' <summary>
        ''' 設定の画面に入力したスタイルのフォルダをそろえる（02 §7.8。07 §1 の 235 の独自 CSS の欄と同じ決まり）。前後の空白と引用符（"）を除き、
        ''' 区切りを「\」にして末尾の区切りを除く。空なら空の文字列（既定のフォルダを使う）。ドライブか UNC の絶対パスでない・<c>\\?\</c>・<c>\\.\</c> の形・
        ''' パスに使えない文字があるなら Nothing。環境変数は展開しない。フォルダがあるかは確かめない。
        ''' </summary>
        Public Shared Function NormalizeFolderSetting(text As String) As String
            Dim path As String = If(text, "").Trim().Trim(""""c).Trim()
            If path.Length = 0 Then Return ""
            If IsDevicePath(path) OrElse HasInvalidPathCharacters(path) Then Return Nothing
            Return FolderPath.Normalize(path)
        End Function

        ''' <summary>folder の name の独自スタイルのファイルのパス。</summary>
        Public Shared Function PathFor(folder As String, name As String) As String
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            Return folder.TrimEnd("\"c) & "\" & name & Extension
        End Function

        ''' <summary>ファイルの名前（パスを含まない）から独自スタイルの名前。<c>.css</c> で終わらない・名前に使えないなら Nothing。</summary>
        Public Shared Function StyleNameFromFile(fileName As String) As String
            If fileName Is Nothing OrElse Not fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) Then Return Nothing
            Dim name As String = fileName.Substring(0, fileName.Length - Extension.Length)
            Return If(CheckName(name) = UserStyleNameProblem.None, name, Nothing)
        End Function

        ''' <summary>
        ''' フォルダの直下の項目から、独自スタイルの一覧を作る。フォルダ・隠しファイル・システムファイル・独自スタイルの名前にならないものは除く。名前の順
        ''' （大文字小文字を区別しない）に <see cref="MaxStyles"/> 個まで。大文字小文字だけが違う名前は、最初のものだけを残す。
        ''' </summary>
        Public Shared Function SelectStyles(entries As IEnumerable(Of FileEntry)) As UserStyleList
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim names As New List(Of String)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each entry As FileEntry In entries
                If entry.IsDirectory OrElse entry.IsHidden OrElse entry.IsSystem Then Continue For
                Dim name As String = StyleNameFromFile(entry.Name)
                If name IsNot Nothing AndAlso seen.Add(name) Then names.Add(name)
            Next
            names.Sort(StringComparer.OrdinalIgnoreCase)
            Dim omitted As Integer = Math.Max(0, names.Count - MaxStyles)
            If omitted > 0 Then names.RemoveRange(MaxStyles, omitted)
            Return New UserStyleList(names.AsReadOnly(), omitted)
        End Function

        ''' <summary>
        ''' folder の直下を列挙して、独自スタイルの一覧を作る（UI スレッドから呼ばない）。フォルダがなければ空の一覧。アクセス拒否・切断などは、その例外を投げる。
        ''' </summary>
        Public Shared Function List(folder As String, enumerator As IDirectoryEnumerator, cancellationToken As CancellationToken) As UserStyleList
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
            Try
                Return SelectStyles(enumerator.Enumerate(folder, cancellationToken))
            Catch ex As DirectoryNotFoundException
                Return UserStyleList.Empty
            End Try
        End Function

        ''' <summary>name を独自スタイルの名前に使えるか（すでにあるかは見ない。前後の空白も整えずに見る）。</summary>
        Public Shared Function CheckName(name As String) As UserStyleNameProblem
            If String.IsNullOrEmpty(name) Then Return UserStyleNameProblem.Empty
            If name.Length > MaxNameLength Then Return UserStyleNameProblem.TooLong
            For Each c As Char In name
                If Char.IsControl(c) Then Return UserStyleNameProblem.InvalidCharacters
            Next
            Select Case FileNameRules.Check(name & Extension)
                Case FileNameProblem.InvalidCharacters
                    Return UserStyleNameProblem.InvalidCharacters
                Case FileNameProblem.Reserved
                    Return UserStyleNameProblem.Reserved
            End Select
            If Char.IsWhiteSpace(name(0)) OrElse Char.IsWhiteSpace(name(name.Length - 1)) OrElse name.EndsWith(".", StringComparison.Ordinal) Then
                Return UserStyleNameProblem.BadEnd
            End If
            Return UserStyleNameProblem.None
        End Function

        ''' <summary>新しく作る独自スタイルの名前（前後の空白を除いて見る）が使えるか。existing は今ある名前（大文字小文字を区別しない）。</summary>
        Public Shared Function CheckNewName(name As String, existing As IEnumerable(Of String)) As UserStyleNameProblem
            Dim trimmed As String = If(name, "").Trim()
            Dim problem As UserStyleNameProblem = CheckName(trimmed)
            If problem <> UserStyleNameProblem.None Then Return problem
            If existing IsNot Nothing AndAlso existing.Any(Function(candidate) String.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase)) Then
                Return UserStyleNameProblem.Exists
            End If
            Return UserStyleNameProblem.None
        End Function

        ''' <summary>名前を使えないわけ（画面に出す文。使えるなら空）。</summary>
        Public Shared Function ProblemText(problem As UserStyleNameProblem) As String
            Select Case problem
                Case UserStyleNameProblem.Empty
                    Return "名前を入れてください。"
                Case UserStyleNameProblem.TooLong
                    Return "名前は " & MaxNameLength & " 文字までです。"
                Case UserStyleNameProblem.InvalidCharacters
                    Return "名前に次の文字は使えません: " & FileNameRules.InvalidCharactersText
                Case UserStyleNameProblem.BadEnd
                    Return "名前の末尾に「.」は使えません。"
                Case UserStyleNameProblem.Reserved
                    Return "Windows が使う名前（CON・NUL・COM1 など）は使えません。"
                Case UserStyleNameProblem.Exists
                    Return "同じ名前の独自スタイルがあります。"
                Case Else
                    Return ""
            End Select
        End Function

        ''' <summary>
        ''' M4 までの独自 CSS のパス（設定の <c>Viewer.CustomCss</c>）を、スタイルのフォルダと名前に分ける（02 §7.8。07 §1 の 318）。絶対パスでない・
        ''' <c>\\?\</c>・<c>\\.\</c> の形・パスに使えない文字がある・<c>.css</c> でない・名前に使えない・ドライブや共有そのものなら Nothing（例外は出さない）。
        ''' </summary>
        Public Shared Function SplitLegacyPath(path As String) As UserStyleLocation
            Dim trimmed As String = If(path, "").Trim().Trim(""""c).Trim()
            If trimmed.Length = 0 OrElse IsDevicePath(trimmed) OrElse HasInvalidPathCharacters(trimmed) Then Return Nothing
            Dim folder As String = FolderPath.GetParent(trimmed)
            Dim fileName As String = FolderPath.GetName(trimmed)
            If folder Is Nothing OrElse fileName Is Nothing Then Return Nothing
            Dim name As String = StyleNameFromFile(fileName)
            Return If(name Is Nothing, Nothing, New UserStyleLocation(folder, name))
        End Function

        ''' <summary>見本「くっきり」の名前（見本を選んだときに、名前の欄に入れる。02 §7.8）。</summary>
        Public Const CrispSampleName As String = "くっきり"

        ''' <summary>見本「くっきり」の規則（埋め込みのリソース。Core の vbproj の LogicalName と合わせる）。</summary>
        Private Const CrispResourceName As String = "MarkdownExplorer.Core.Documents.Samples.crisp.css"

        ''' <summary>
        ''' 新しい独自スタイルの中身（02 §7.8 の「追加」。M4-85）。base がひな形なら <see cref="Template"/>、見本なら <see cref="FromCrispSample"/>。name は
        ''' <see cref="CheckName"/> を通ったもの。
        ''' </summary>
        Public Shared Function Content(name As String, base As UserStyleBase) As String
            Select Case base
                Case UserStyleBase.Template
                    Return Template(name)
                Case UserStyleBase.Crisp
                    Return FromCrispSample(name)
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(base))
            End Select
        End Function

        ''' <summary>
        ''' 新しい独自スタイルのひな形（02 §7.8）。使い方の説明と、見出し・表・本文の幅・ダークの配色の例を、すべてコメントの中に書く（作っただけでは見た目を
        ''' 変えない）。name は <see cref="CheckName"/> を通ったもの（コメントを閉じる「*/」を含みえない）。
        ''' </summary>
        Public Shared Function Template(name As String) As String
            Dim lines As New List(Of String)(UsageLines(name))
            lines.AddRange({
                "",
                "  下の例は、例を囲んでいるコメントの記号（スラッシュとアスタリスク）を消すと効きます。",
                "*/",
                "",
                "/* 見出し 1: 下線と文字の色",
                ".markdown-body h1 {",
                "  border-bottom: 3px solid #1a73e8;",
                "  color: #1a237e;",
                "}",
                "*/",
                "",
                "/* 見出し 2: 左の線と薄い背景",
                ".markdown-body h2 {",
                "  border-left: 8px solid #1a73e8;",
                "  padding-left: 12px;",
                "  background: linear-gradient(90deg, #e8f0fe 0%, transparent 100%);",
                "}",
                "*/",
                "",
                "/* 表: 見出しの行の背景と罫線",
                ".markdown-body th {",
                "  background: #f0f4f8;",
                "}",
                ".markdown-body th,",
                ".markdown-body td {",
                "  border: 1px solid #cfd8dc;",
                "}",
                "*/",
                "",
                "/* 本文の幅: 読みやすさ重視のビューワの 1 行の長さの制限を外す",
                "html:not(.compact) .markdown-body {",
                "  max-width: none;",
                "}",
                "*/",
                "",
                "/* ダークの配色のときだけ効かせる",
                "@media (prefers-color-scheme: dark) {",
                "  .markdown-body h1 {",
                "    color: #8ab4f8;",
                "  }",
                "}",
                "*/",
                ""})
            Return String.Join(vbCrLf, lines)
        End Function

        ''' <summary>
        ''' 見本「くっきり」から作る独自スタイル（02 §7.8。M4-85）。ひな形と同じ使い方の説明に、見本から作ったこと・色の変数とダークの値の場所を書き足し、
        ''' その後に見本の規則（埋め込みのリソース）をコメントの外に置く（作るとすぐ見た目が変わる）。改行は CRLF。name は <see cref="CheckName"/> を通ったもの。
        ''' </summary>
        Public Shared Function FromCrispSample(name As String) As String
            Dim lines As New List(Of String)(UsageLines(name))
            lines.AddRange({
                "",
                "  見本「" & CrispSampleName & "」から作りました。GitHub のスタイルとの違いだけを書いています（見出し・引用・",
                "  コード・表）。色はすぐ下の変数（--style-…）にまとめてあり、ダークの配色のときは、その下の",
                "  @media (prefers-color-scheme: dark) の中の値に替わります（PDF はいつもライトの配色です）。",
                "  末尾のコメントの中の規則は、コメントの記号（スラッシュとアスタリスク）を消すと効きます。",
                "*/",
                "",
                ""})
            Return String.Join(vbCrLf, lines) & CrispRules.Value
        End Function

        ''' <summary>見本「くっきり」の規則（埋め込みのリソースを一度だけ読む。改行を CRLF にそろえ、末尾は改行で終える）。</summary>
        Private Shared ReadOnly CrispRules As New Lazy(Of String)(Function() ReadSample(CrispResourceName))

        ''' <summary>埋め込みの見本を読む（UTF-8。BOM があってもよい）。改行を CRLF にそろえ、末尾を改行 1 つで終える。</summary>
        Private Shared Function ReadSample(resourceName As String) As String
            Using stream As Stream = GetType(UserStyleCatalog).Assembly.GetManifestResourceStream(resourceName)
                If stream Is Nothing Then Throw New InvalidOperationException("独自スタイルの見本が埋め込まれていません: " & resourceName)
                Using reader As New StreamReader(stream, New UTF8Encoding(False), detectEncodingFromByteOrderMarks:=True)
                    Dim text As String = reader.ReadToEnd().Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).TrimEnd(vbLf.ToCharArray())
                    Return text.Replace(vbLf, vbCrLf) & vbCrLf
                End Using
            End Using
        End Function

        ''' <summary>
        ''' ひな形と見本から作るファイルの先頭の、使い方の説明（コメントを開いたまま。呼び出し側が続きを書いて閉じる）。name は <see cref="CheckName"/> を
        ''' 通ったもの（コメントを閉じる「*/」を含みえない）。
        ''' </summary>
        Private Shared Function UsageLines(name As String) As String()
            If CheckName(name) <> UserStyleNameProblem.None Then Throw New ArgumentException("独自スタイルの名前に使えません。", NameOf(name))
            Return {
                "/*",
                "  独自スタイル「" & name & "」（MarkdownExplorer）",
                "",
                "  プレビューとビューワの本文に重ねる CSS です。選んでいるスタイル（読みやすさ重視・GitHub）と",
                "  ビューワのフォントの上に重なり、それらより強く効きます。",
                "  - 本文は .markdown-body の中にあります（例: .markdown-body h1）。",
                "  - プレビューだけに当てるときは html.compact .markdown-body、ビューワだけに当てるときは",
                "    html:not(.compact) .markdown-body と書きます。",
                "  - スタイルが「読みやすさ重視」のときだけに当てるときは html.look-readable .markdown-body と書きます。",
                "  - このファイルを保存すると、開いているプレビューとビューワにすぐ反映されます。",
                "  - @import と外部のフォントは使えません。https の画像（url()）は、外部の画像を読み込む設定のときだけ",
                "    読み込みます。このファイルの隣の画像など、相対の url() は使えません。",
                "  - PDF に出力するときは、文字の大きさ・本文の幅・コードの折り返しは PDF の設定が強く効きます。",
                "  - 使うには、ビューワのツールバーの「スタイル」か、設定の「ビューワ」のページで選びます。"}
        End Function

        ''' <summary>
        ''' パスに使えない文字（制御文字・<c>" &lt; &gt; | * ?</c>・2 文字目より後の <c>:</c>）があるか（ファイルの I/O が ArgumentException で失敗するので、
        ''' 設定の値としては受け付けない）。
        ''' </summary>
        Private Shared Function HasInvalidPathCharacters(path As String) As Boolean
            For index As Integer = 0 To path.Length - 1
                Dim c As Char = path(index)
                If Char.IsControl(c) OrElse "<>|*?""".IndexOf(c) >= 0 OrElse (c = ":"c AndAlso index <> 1) Then Return True
            Next
            Return False
        End Function

        ''' <summary>デバイスの形（<c>\\?\</c>・<c>\\.\</c>）のパスか（設定には、ふつうの形で入れてもらう）。</summary>
        Private Shared Function IsDevicePath(path As String) As Boolean
            Return path.StartsWith("\\?\", StringComparison.Ordinal) OrElse path.StartsWith("\\.\", StringComparison.Ordinal)
        End Function

    End Class

End Namespace
