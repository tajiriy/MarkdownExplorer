Namespace FileSystem

    ''' <summary>
    ''' ショートカット（.lnk）を作るときの名前と、OS の「ショートカットの作成」ウィザードの引数（02 §5.4。07 §1 の 359。M4-113〜M4-115）。名前は、標準エクスプローラの
    ''' 「ショートカットの作成」（<c>link</c> の動詞）が作るものに合わせる: 「<c>a.txt - ショートカット.lnk</c>」（ファイルの拡張子を残す）、ショートカットの種類（.lnk・.url など）は
    ''' 複製。日本語の既定の設定の名前で、OS の名前の設定（<c>ShortcutNameTemplate</c>）と表示言語は見ない（07 §1 の 360）。重なったときの番号は
    ''' <see cref="FileNameRules.UniqueFileName"/>（.lnk の前に「 (2)」…）。
    ''' </summary>
    Public NotInheritable Class ShortcutNames

        Private Sub New()
        End Sub

        ''' <summary>ショートカットの拡張子。</summary>
        Public Const Extension As String = ".lnk"

        ''' <summary>項目の名前の後ろに付ける文字（Windows の日本語の標準エクスプローラと同じ）。</summary>
        Public Const Suffix As String = " - ショートカット"

        ''' <summary>「新規作成 ▸ ショートカット」で、ウィザードを出す前に置く空のファイルの名前（標準エクスプローラの古い版と同じ。M4-114）。</summary>
        Public Const NewShortcutName As String = "新しいショートカット.lnk"

        ''' <summary>
        ''' OS がショートカットとして扱う種類（<c>HKCR</c> の ProgID に <c>IsShortcut</c> がある既定の種類）の拡張子。選ぶと、ショートカットを作らずに複製する
        ''' （標準エクスプローラと同じ。一時フォルダで .url に link の動詞を当てて確かめた。07 §1 の 360）。
        ''' </summary>
        Private Shared ReadOnly ShortcutExtensions As String() = {".lnk", ".url", ".pif", ".appref-ms", ".website"}

        ''' <summary>名前に使えない文字（制御文字は別に見る。<see cref="FileNameRules.Check"/> と同じ）。</summary>
        Private Shared ReadOnly InvalidCharacters As Char() = {"\"c, "/"c, ":"c, "*"c, "?"c, """"c, "<"c, ">"c, "|"c}

        ''' <summary>
        ''' 項目（名前 itemName）を、ショートカットを作る代わりに複製するか（ショートカットの種類〔.lnk・.url・.pif・.appref-ms・.website〕のファイル。
        ''' 大文字小文字によらない。標準エクスプローラと同じ）。フォルダは、名前がその拡張子で終わっても複製しない。拡張子だけの名前（<c>.lnk</c>）も複製しない。
        ''' </summary>
        Public Shared Function IsShortcutFile(itemName As String, isFolder As Boolean) As Boolean
            If isFolder OrElse String.IsNullOrEmpty(itemName) Then Return False
            For Each shortcutExtension As String In ShortcutExtensions
                If itemName.Length > shortcutExtension.Length AndAlso itemName.EndsWith(shortcutExtension, StringComparison.OrdinalIgnoreCase) Then Return True
            Next
            Return False
        End Function

        ''' <summary>
        ''' 項目（名前 itemName）のショートカットの初めの名前（同じ名前があれば、呼び出し側が <see cref="FileNameRules.UniqueFileName"/> で番号を付ける）。
        ''' ショートカットの種類（.lnk など）はそのままの名前（複製するので、番号が付く）、ほかは「<c>&lt;名前&gt; - ショートカット.lnk</c>」。itemName が空なら例外。
        ''' </summary>
        Public Shared Function BaseNameFor(itemName As String, isFolder As Boolean) As String
            If String.IsNullOrEmpty(itemName) Then Throw New ArgumentException("名前が空です。", NameOf(itemName))
            If IsShortcutFile(itemName, isFolder) Then Return itemName
            Return itemName & Suffix & Extension
        End Function

        ''' <summary>
        ''' 根元（ドライブの直下 <c>C:\</c>・共有 <c>\\server\share</c>）のショートカットに使う名前（M4-115。パンくずの根元の階層）。OS の表示名 displayName
        ''' （「ローカル ディスク (C:)」など）から名前に使えない文字を除いたもの（「ローカル ディスク (C)」。標準エクスプローラと同じ）。表示名がない・使えない文字
        ''' だけのときは、ドライブなら文字（「C」）、共有なら「share (server)」。どちらでもない形なら、root から使えない文字を除いたもの（それも空なら「ショートカット」）。
        ''' </summary>
        Public Shared Function RootItemName(root As String, displayName As String) As String
            Dim fromDisplay As String = RemoveInvalidCharacters(displayName)
            If fromDisplay.Length > 0 Then Return fromDisplay
            Dim normal As String = LongPath.ToNormal(If(root, "")).Replace("/"c, "\"c)
            If normal.Length >= 2 AndAlso Char.IsLetter(normal(0)) AndAlso normal(1) = ":"c Then Return normal.Substring(0, 1).ToUpperInvariant()
            If normal.StartsWith("\\", StringComparison.Ordinal) Then
                Dim parts As String() = normal.Substring(2).Split(New Char() {"\"c}, StringSplitOptions.RemoveEmptyEntries)
                If parts.Length >= 2 Then
                    Dim share As String = RemoveInvalidCharacters(parts(1) & " (" & parts(0) & ")")
                    If share.Length > 0 Then Return share
                End If
            End If
            Dim cleaned As String = RemoveInvalidCharacters(normal)
            Return If(cleaned.Length > 0, cleaned, "ショートカット")
        End Function

        ''' <summary>
        ''' 名前に使えない文字（<c>\ / : * ? " &lt; &gt; |</c> と制御文字）を除き、<see cref="FileNameRules.Clean"/> で前後を整える（Nothing は空）。
        ''' </summary>
        Public Shared Function RemoveInvalidCharacters(name As String) As String
            If String.IsNullOrEmpty(name) Then Return ""
            Dim builder As New Text.StringBuilder(name.Length)
            For Each c As Char In name
                If c < " "c OrElse Array.IndexOf(InvalidCharacters, c) >= 0 Then Continue For
                builder.Append(c)
            Next
            Return FileNameRules.Clean(builder.ToString())
        End Function

        ''' <summary>
        ''' OS の「ショートカットの作成」ウィザードを出す rundll32 の引数（M4-114。04 §9）: 「<c>&lt;appwiz.cpl の絶対パス&gt;,NewLinkHere &lt;置いたファイル&gt;</c>」。
        ''' 置いたファイルのパスは引用符で囲まない（rundll32 は残りの文字をそのまま渡し、ウィザードは囲まれたパスを扱えない。空白を含むパスもそのまま渡せる。
        ''' 07 §1 の 359）。パスはふだんの形（<c>\\?\</c> を付けない）。
        ''' </summary>
        Public Shared Function WizardArguments(appletPath As String, placeholderPath As String) As String
            If String.IsNullOrEmpty(appletPath) Then Throw New ArgumentException("パスが空です。", NameOf(appletPath))
            If String.IsNullOrEmpty(placeholderPath) Then Throw New ArgumentException("パスが空です。", NameOf(placeholderPath))
            Return appletPath & ",NewLinkHere " & LongPath.ToNormal(placeholderPath)
        End Function

        ''' <summary>
        ''' 置いたファイルのパス placeholderPath を、ウィザードに渡せるか（M4-114）: 260 文字（<see cref="ShellPathLimit.MaxPath"/>）未満で、制御文字（改行など。
        ''' 引数の区切りになる）と引用符を含まない。渡せなければ、ウィザードを出さずに知らせる。
        ''' </summary>
        Public Shared Function CanUseWizard(placeholderPath As String) As Boolean
            If String.IsNullOrEmpty(placeholderPath) Then Return False
            Dim normal As String = LongPath.ToNormal(placeholderPath)
            If normal.Length >= ShellPathLimit.MaxPath Then Return False
            For Each c As Char In normal
                If c < " "c OrElse c = """"c Then Return False
            Next
            Return True
        End Function

    End Class

End Namespace
