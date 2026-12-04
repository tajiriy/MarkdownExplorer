Imports System.Globalization
Imports MarkdownExplorer.Core.FileSystem

Namespace Preview

    ''' <summary>
    ''' テキスト・コードのプレビュー（02 §6.1・§6.2。M2-32）。先頭の表示の上限〔設定。既定 1MB〕まで出し、強調表示は 256KB まで（超えたら色を付けない）。言語は拡張子で決める
    ''' （中身からの自動判定はしない。大きなファイルで描画が詰まり、次の選択の表示が遅れるため）。
    ''' </summary>
    Public NotInheritable Class TextPreview

        Private Sub New()
        End Sub

        ''' <summary>読んで出す大きさの上限の既定（先頭から。02 §6.1。設定の「表示の上限」。M3-38）。</summary>
        Public Const DefaultMaxBytes As Integer = 1024 * 1024

        ''' <summary>強調表示する大きさの上限（文字数。02 §6.1 の 256KB。超えたら色を付けない）。</summary>
        Public Const MaxHighlightLength As Integer = 256 * 1024

        ''' <summary>拡張子（小文字、「.」付き）→ 強調表示の言語（同梱の highlight.js の名前）。ここにない拡張子は色を付けない。</summary>
        Private Shared ReadOnly Languages As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {".vb", "vbnet"}, {".cs", "csharp"}, {".js", "javascript"}, {".mjs", "javascript"}, {".jsx", "javascript"}, {".ts", "typescript"},
            {".tsx", "typescript"}, {".py", "python"}, {".ps1", "powershell"}, {".psm1", "powershell"}, {".psd1", "powershell"}, {".bat", "dos"},
            {".cmd", "dos"}, {".sql", "sql"}, {".json", "json"}, {".xml", "xml"}, {".config", "xml"}, {".html", "xml"}, {".htm", "xml"},
            {".yaml", "yaml"}, {".yml", "yaml"}, {".ini", "ini"}, {".toml", "ini"}, {".css", "css"}, {".sh", "bash"}, {".java", "java"},
            {".c", "c"}, {".h", "c"}, {".cpp", "cpp"}, {".go", "go"}, {".rs", "rust"}, {".rb", "ruby"}, {".php", "php"}}

        ''' <summary>path の拡張子から、強調表示の言語を決める。色を付けない種類（.txt・.log・.csv など）・わからない拡張子は Nothing。</summary>
        Public Shared Function LanguageFor(path As String) As String
            If String.IsNullOrEmpty(path) Then Return Nothing
            Dim name As String = path.Substring(path.LastIndexOf("\"c) + 1)
            Dim dot As Integer = name.LastIndexOf("."c)
            If dot < 0 Then Return Nothing
            Dim language As String = Nothing
            Return If(Languages.TryGetValue(name.Substring(dot), language), language, Nothing)
        End Function

        ''' <summary>
        ''' 強調表示に使う言語（<see cref="LanguageFor"/>）。文字数が <see cref="MaxHighlightLength"/> を超えたら Nothing（色を付けない。ページの描画で
        ''' 次の選択の表示を遅らせないため）。
        ''' </summary>
        Public Shared Function HighlightLanguage(path As String, length As Integer) As String
            If length > MaxHighlightLength Then Return Nothing
            Return LanguageFor(path)
        End Function

        ''' <summary>改行を LF にそろえる（CRLF・CR。行番号と本文の行をそろえるため）。</summary>
        Public Shared Function NormalizeNewlines(text As String) As String
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If text.IndexOf(ChrW(13)) < 0 Then Return text
            Return text.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf)
        End Function

        ''' <summary>
        ''' 行の数（改行を LF にそろえた text。最後の改行の後は行に数えない〔ページの表示と同じ〕。空なら 0）。
        ''' </summary>
        Public Shared Function CountLines(text As String) As Integer
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If text.Length = 0 Then Return 0
            Dim count As Integer = 0
            Dim index As Integer = text.IndexOf(ChrW(10))
            While index >= 0
                count += 1
                index = text.IndexOf(ChrW(10), index + 1)
            End While
            Return If(text(text.Length - 1) = ChrW(10), count, count + 1)
        End Function

        ''' <summary>
        ''' 表示の上限（バイト）を文にする（KB で割り切れて 1 MB 未満なら「256 KB」、MB で割り切れれば「1 MB」、それ以外は「1.25 MB」のように MB で小数 2 桁まで。M3-38）。
        ''' </summary>
        Public Shared Function LimitText(bytes As Long) As String
            If bytes < 0 Then Throw New ArgumentOutOfRangeException(NameOf(bytes))
            If bytes Mod (1024L * 1024) = 0 AndAlso bytes > 0 Then Return (bytes \ (1024L * 1024)).ToString("#,0", CultureInfo.InvariantCulture) & " MB"
            If bytes < 1024L * 1024 AndAlso bytes Mod 1024 = 0 Then Return (bytes \ 1024).ToString("#,0", CultureInfo.InvariantCulture) & " KB"
            If bytes < 1024L * 1024 Then Return SizeText.FormatTotal(bytes)
            Return (bytes / (1024.0 * 1024)).ToString("0.##", CultureInfo.InvariantCulture) & " MB"
        End Function

        ''' <summary>見出しに出す文（文字コードと行の数。空のファイルはその旨）。</summary>
        Public Shared Function Describe(encodingName As String, lineCount As Integer) As String
            If lineCount = 0 Then Return "空のファイルです。"
            Dim lines As String = lineCount.ToString("N0", CultureInfo.InvariantCulture) & " 行"
            Return If(String.IsNullOrEmpty(encodingName), lines, encodingName & "・" & lines)
        End Function

        ''' <summary>
        ''' 添える文（先頭だけを出した〔totalSize はファイル全体の大きさ、limitBytes は表示の上限〕・大きいので色を付けなかった）。どちらでもなければ Nothing。
        ''' </summary>
        Public Shared Function NoteFor(truncated As Boolean, totalSize As Long, highlightSkipped As Boolean, Optional limitBytes As Long = DefaultMaxBytes) As String
            Dim notes As New List(Of String)
            ' 上限は「1.00 MB」にしないように、LimitText で書く
            If truncated Then notes.Add("先頭 " & LimitText(limitBytes) & " だけを表示しています（全体は " & SizeText.FormatTotal(totalSize) & "）。続きは開いて確認してください。")
            If highlightSkipped Then notes.Add("大きいので、色を付けていません（色を付けるのは 256 KB まで）。")
            Return If(notes.Count = 0, Nothing, String.Join(vbLf, notes))
        End Function

    End Class

End Namespace
