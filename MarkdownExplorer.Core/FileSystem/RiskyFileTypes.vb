Namespace FileSystem

    ''' <summary>
    ''' 開くと何かを実行しかねないファイルの種類（実行できる種類）の判定と、確かめの文（02 §5.6。S-06。M4-316）。zip の中から取り出して既定のアプリで開く前に、
    ''' 印（インターネットから来た）のない zip でも、本当の拡張子を示して確かめる。判定は文字列だけで行い、ファイルシステムには触れない。
    ''' </summary>
    Public NotInheritable Class RiskyFileTypes

        Private Sub New()
        End Sub

        ''' <summary>実行できる種類の拡張子（小文字。「.」を含む）。</summary>
        Private Shared ReadOnly ExecutableExtensions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            ".exe", ".com", ".scr", ".msi", ".bat", ".cmd", ".ps1", ".lnk", ".url", ".js", ".jse", ".vbs", ".vbe", ".wsf", ".hta", ".cpl", ".reg", ".jar",
            ".pif", ".msc", ".ws", ".wsc", ".wsh", ".sct", ".scf", ".inf", ".msp", ".mst", ".application", ".appref-ms", ".gadget", ".psm1", ".ps1xml", ".psc1",
            ".chm", ".library-ms", ".search-ms", ".settingcontent-ms", ".website"}

        ''' <summary>
        ''' name（ファイルの名前。パスでもよい）が、実行できる種類（<c>.exe .com .scr .msi .bat .cmd .ps1 .lnk .url .js .jse .vbs .vbe .wsf .hta .cpl .reg .jar</c> と、<c>.pif .msc .ws .wsc .wsh .sct .scf .inf .msp .mst .application .appref-ms .gadget .psm1 .ps1xml .psc1 .chm .library-ms .search-ms .settingcontent-ms .website</c>。
        ''' マクロつきの Office 文書と <c>.dll</c>・<c>.ocx</c> は含めない）か。
        ''' 大文字小文字は区別しない。名前の末尾のピリオド・空白は Windows が無視するので除いて見る（<c>a.exe.</c> も実行できる種類）。
        ''' 名前の中の双方向の制御文字は、表示の並びを偽るだけで、拡張子は名前の最後のピリオドから数える（安全側に、拡張子の中の制御文字は除いて見る）。
        ''' </summary>
        Public Shared Function IsExecutableType(name As String) As Boolean
            Dim extension As String = ExtensionOf(name)
            Return extension.Length > 0 AndAlso ExecutableExtensions.Contains(extension)
        End Function

        ''' <summary>名前に双方向の制御文字（U+202A〜U+202E・U+2066〜U+2069）があるか（表示の順を入れ替えて、拡張子を偽れる）。</summary>
        Public Shared Function HasBidiControl(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return False
            For Each c As Char In name
                If IsBidiControl(c) Then Return True
            Next
            Return False
        End Function

        ''' <summary>
        ''' 確かめの画面に出す名前: 双方向の制御文字を「[U+202E]」のように見える形にして、並びの入れ替えが起きないようにする（本当の並びで見せる）。
        ''' </summary>
        Public Shared Function VisibleName(name As String) As String
            If name Is Nothing Then Return ""
            If Not HasBidiControl(name) Then Return name
            Dim builder As New Text.StringBuilder(name.Length + 16)
            For Each c As Char In name
                If IsBidiControl(c) Then
                    builder.Append("[U+").Append(AscW(c).ToString("X4", Globalization.CultureInfo.InvariantCulture)).Append("]"c)
                Else
                    builder.Append(c)
                End If
            Next
            Return builder.ToString()
        End Function

        ''' <summary>
        ''' 本当の拡張子（「.」から。末尾のピリオド・空白と、見えない制御文字を除いた名前の最後の拡張子。なければ空）。確かめの文に出す。
        ''' </summary>
        Public Shared Function ExtensionOf(name As String) As String
            If String.IsNullOrEmpty(name) Then Return ""
            Dim text As String = name.Replace("/"c, "\"c)
            Dim slash As Integer = text.LastIndexOf("\"c)
            If slash >= 0 Then text = text.Substring(slash + 1)
            text = text.TrimEnd("."c, " "c)
            Dim dot As Integer = text.LastIndexOf("."c)
            If dot < 0 Then Return ""
            Dim extension As String = text.Substring(dot)
            If HasBidiControl(extension) Then
                Dim builder As New Text.StringBuilder(extension.Length)
                For Each c As Char In extension
                    If Not IsBidiControl(c) Then builder.Append(c)
                Next
                extension = builder.ToString()
            End If
            Return extension
        End Function

        ''' <summary>
        ''' zip の中の実行できる種類のファイルを開く前の確かめの文（既定のボタンは「いいえ」にして出す）。本当の拡張子を示し、名前に双方向の制御文字があれば
        ''' それも知らせる。
        ''' </summary>
        Public Shared Function ConfirmOpenText(name As String) As String
            Dim builder As New Text.StringBuilder()
            builder.Append("「").Append(VisibleName(name)).Append("」は、プログラムとして実行されうる種類のファイル（拡張子 ").Append(ExtensionOf(name)).Append("）です。")
            builder.AppendLine()
            builder.AppendLine("zip から取り出して、すぐに開きます。")
            If HasBidiControl(name) Then
                builder.AppendLine()
                builder.AppendLine("この名前には、文字の並びを入れ替える制御文字が含まれています（上では [U+…] で示しています）。本当の拡張子は " & ExtensionOf(name) & " です。")
            End If
            builder.AppendLine()
            builder.Append("信頼できる zip のときだけ開いてください。開きますか？")
            Return builder.ToString()
        End Function

        Private Shared Function IsBidiControl(c As Char) As Boolean
            Return (c >= ChrW(&H202A) AndAlso c <= ChrW(&H202E)) OrElse (c >= ChrW(&H2066) AndAlso c <= ChrW(&H2069))
        End Function

    End Class

End Namespace
