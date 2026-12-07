Namespace FileSystem

    ''' <summary>付けられない名前のわけ（<see cref="FileNameRules.Check"/>）。</summary>
    Public Enum FileNameProblem
        ''' <summary>付けられる。</summary>
        None
        ''' <summary>空（前後の空白と末尾のピリオドを除いた後）。</summary>
        Empty
        ''' <summary>使えない文字（<c>\ / : * ? " &lt; &gt; |</c> と制御文字）がある。</summary>
        InvalidCharacters
        ''' <summary>Windows が使う名前（CON・PRN・AUX・NUL・COM1〜9・LPT1〜9。拡張子が付いていても）。</summary>
        Reserved
        ''' <summary>長すぎる（255 文字を超える）。</summary>
        TooLong
    End Enum

    ''' <summary>
    ''' 名前の変更（02 §5.4。M3-16）で、打った名前を整えて確かめる。標準エクスプローラと同じく、前後の空白と末尾のピリオドは除き（Windows はそういう名前を
    ''' 作れない）、使えない文字・Windows が使う名前は付けない。初めに選ぶ範囲（拡張子の前まで）も決める。
    ''' </summary>
    Public NotInheritable Class FileNameRules

        Private Sub New()
        End Sub

        ''' <summary>名前に使えない文字（知らせに出す形）。</summary>
        Public Const InvalidCharactersText As String = "\ / : * ? "" < > |"

        ''' <summary>1 つの名前の長さの上限（NTFS の名前の部分）。</summary>
        Public Const MaxLength As Integer = 255

        Private Shared ReadOnly InvalidCharacters As Char() = {"\"c, "/"c, ":"c, "*"c, "?"c, """"c, "<"c, ">"c, "|"c}

        Private Shared ReadOnly ReservedNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"}

        ''' <summary>打った名前を整える（前後の半角の空白と、末尾のピリオド・空白を除く）。Nothing は空にする。</summary>
        Public Shared Function Clean(name As String) As String
            If name Is Nothing Then Return ""
            Return name.Trim(" "c).TrimEnd("."c, " "c)
        End Function

        ''' <summary>name（<see cref="Clean"/> した後）を名前に付けられるか。</summary>
        Public Shared Function Check(name As String) As FileNameProblem
            If String.IsNullOrEmpty(name) Then Return FileNameProblem.Empty
            For Each c As Char In name
                If c < " "c OrElse Array.IndexOf(InvalidCharacters, c) >= 0 Then Return FileNameProblem.InvalidCharacters
            Next
            If name.Length > MaxLength Then Return FileNameProblem.TooLong
            ' 最初のピリオドの前（「CON.txt」「nul .md」も使えない）
            Dim dot As Integer = name.IndexOf("."c)
            Dim stem As String = If(dot >= 0, name.Substring(0, dot), name).TrimEnd(" "c)
            If ReservedNames.Contains(stem) Then Return FileNameProblem.Reserved
            Return FileNameProblem.None
        End Function

        ''' <summary>
        ''' 名前の変更で、初めに選ぶ長さ（先頭から）。ファイルは拡張子の前まで、フォルダ・拡張子のないファイル・「.」で始まるだけのファイル（.gitignore）は全体。
        ''' </summary>
        Public Shared Function StemLength(name As String, isFolder As Boolean) As Integer
            If name Is Nothing Then Return 0
            If isFolder Then Return name.Length
            Dim dot As Integer = name.LastIndexOf("."c)
            Return If(dot <= 0, name.Length, dot)
        End Function

        ''' <summary>ファイルの名前を変えると、拡張子が替わるか（大文字小文字だけの違いは替わらない。フォルダは False）。</summary>
        Public Shared Function ExtensionChanges(oldName As String, newName As String, isFolder As Boolean) As Boolean
            If isFolder Then Return False
            Return Not String.Equals(ExtensionOf(oldName), ExtensionOf(newName), StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>
        ''' baseName と重ならない名前（新しいフォルダ。M3-17）。baseName があれば、標準エクスプローラと同じく「 (2)」「 (3)」…を付ける。exists は、その名前の
        ''' 項目があるか（ファイルに触れるなら UI スレッドの外で呼ぶ）。maxTries まで試してもなければ Nothing。
        ''' </summary>
        Public Shared Function UniqueName(baseName As String, exists As Func(Of String, Boolean), Optional maxTries As Integer = 1000) As String
            If String.IsNullOrEmpty(baseName) Then Throw New ArgumentException("名前が空です。", NameOf(baseName))
            If exists Is Nothing Then Throw New ArgumentNullException(NameOf(exists))
            If Not exists(baseName) Then Return baseName
            For number As Integer = 2 To maxTries
                Dim candidate As String = baseName & " (" & number.ToString(Globalization.CultureInfo.InvariantCulture) & ")"
                If Not exists(candidate) Then Return candidate
            Next
            Return Nothing
        End Function

        ''' <summary>
        ''' 新しいファイルの名前（右クリックの「新規作成」。02 §5.5。M4-71）: fileName がなければそのまま、あれば拡張子の前に「 (2)」「 (3)」…を付けて、
        ''' ない名前を返す（「新しいテキスト ドキュメント (2).txt」。標準エクスプローラと同じ。拡張子のない名前は末尾に付ける）。maxTries まで試して
        ''' 見つからなければ Nothing。exists は、その名前の項目（ファイル・フォルダ・隠しも）があるか。
        ''' </summary>
        Public Shared Function UniqueFileName(fileName As String, exists As Func(Of String, Boolean), Optional maxTries As Integer = 1000) As String
            If String.IsNullOrEmpty(fileName) Then Throw New ArgumentException("名前が空です。", NameOf(fileName))
            If exists Is Nothing Then Throw New ArgumentNullException(NameOf(exists))
            If Not exists(fileName) Then Return fileName
            Dim extension As String = ExtensionOf(fileName)
            Dim stem As String = fileName.Substring(0, fileName.Length - extension.Length)
            For number As Integer = 2 To maxTries
                Dim candidate As String = stem & " (" & number.ToString(Globalization.CultureInfo.InvariantCulture) & ")" & extension
                If Not exists(candidate) Then Return candidate
            Next
            Return Nothing
        End Function

        ''' <summary>拡張子（「.」から。「.」で始まるだけの名前・拡張子のない名前は空）。</summary>
        Private Shared Function ExtensionOf(name As String) As String
            If name Is Nothing Then Return ""
            Dim dot As Integer = name.LastIndexOf("."c)
            Return If(dot <= 0, "", name.Substring(dot))
        End Function

    End Class

End Namespace
