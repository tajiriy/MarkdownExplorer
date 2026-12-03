Namespace Documents

    ''' <summary>本文のリンクの行き先の種類（04 §7.1）。</summary>
    Public Enum LinkKind
        ''' <summary>本文の中の見出し（<c>#…</c>）。本文の中をスクロールする。</summary>
        Anchor
        ''' <summary>ローカルのファイル・フォルダ（ローカルファイルの仮想 URL）。何をするかは <see cref="ContentPolicy.DecideLocalLink"/> で決める。</summary>
        Local
        ''' <summary><c>http:</c>・<c>https:</c>・<c>mailto:</c>。既定のアプリ（ブラウザ・メール）で開く。</summary>
        External
        ''' <summary>それ以外（<c>javascript:</c>、<c>file:</c>、<c>ms-</c> で始まるもの、受け付けない形のパスなど）。何もしない。</summary>
        Ignored
    End Enum

    ''' <summary>ローカルのリンクで行うこと（04 §7.1）。ローカルのファイルは、実行も関連付けアプリでの起動もしない。</summary>
    Public Enum LocalLinkAction
        ''' <summary>Markdown ファイル。ビューワで開く（ビューワ内なら遷移して履歴に積む）。</summary>
        OpenMarkdown
        ''' <summary>フォルダ。エクスプローラウィンドウで開く。</summary>
        OpenFolder
        ''' <summary>その他のファイル。エクスプローラウィンドウで、そのファイルを選んだ状態で開く。</summary>
        RevealFile
    End Enum

    ''' <summary>本文のリンクを判定した結果。</summary>
    Public NotInheritable Class LinkTarget

        Private Sub New(kind As LinkKind)
            Me.Kind = kind
        End Sub

        Public ReadOnly Property Kind As LinkKind

        ''' <summary><see cref="LinkKind.Local"/> のパス（受け付ける形のもの）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>
        ''' <see cref="LinkKind.Anchor"/> の見出しの名前、<see cref="LinkKind.Local"/> の「#」の後（どちらも「#」を除き、符号化を戻した形）。なければ Nothing。
        ''' </summary>
        Public ReadOnly Property Fragment As String

        ''' <summary><see cref="LinkKind.External"/> の URI（判定した形〔<see cref="System.Uri.AbsoluteUri"/>〕。シェルへはこれを渡す）。</summary>
        Public ReadOnly Property Uri As String

        ''' <summary>
        ''' <see cref="LinkKind.Local"/> で、開く前に確かめる（UNC パスで、表示中の文書と異なる共有を指す。ローカルの文書から UNC を指すときも含む）。
        ''' </summary>
        Public ReadOnly Property RequiresConfirmation As Boolean

        ''' <summary><see cref="LinkKind.Ignored"/> の理由（ステータスバー・ログに出す）。</summary>
        Public ReadOnly Property Reason As String

        Friend Shared Function ForAnchor(fragment As String) As LinkTarget
            Return New LinkTarget(LinkKind.Anchor) With {._Fragment = fragment}
        End Function

        Friend Shared Function ForLocal(path As String, fragment As String, requiresConfirmation As Boolean) As LinkTarget
            Return New LinkTarget(LinkKind.Local) With {._Path = path, ._Fragment = fragment, ._RequiresConfirmation = requiresConfirmation}
        End Function

        Friend Shared Function ForExternal(uri As String) As LinkTarget
            Return New LinkTarget(LinkKind.External) With {._Uri = uri}
        End Function

        Friend Shared Function ForIgnored(reason As String) As LinkTarget
            Return New LinkTarget(LinkKind.Ignored) With {._Reason = reason}
        End Function

    End Class

    ''' <summary>資源（画像）を読み込んでよいかを判定した結果。</summary>
    Public NotInheritable Class ResourceCheck

        Private Sub New(allowed As Boolean)
            IsAllowed = allowed
        End Sub

        Public ReadOnly Property IsAllowed As Boolean

        ''' <summary>読み込まない理由（ログに出す）。読み込むなら Nothing。</summary>
        Public ReadOnly Property Reason As String

        ''' <summary>ローカルファイルの仮想 URL・パスを判定したときの、読み込むファイルのパス。</summary>
        Public ReadOnly Property LocalPath As String

        ''' <summary>ローカルファイルを判定したときの、拡張子から決めた MIME 型。</summary>
        Public ReadOnly Property MimeType As String

        Friend Shared Function Allow() As ResourceCheck
            Return New ResourceCheck(True)
        End Function

        Friend Shared Function AllowLocal(path As String, mimeType As String) As ResourceCheck
            Return New ResourceCheck(True) With {._LocalPath = path, ._MimeType = mimeType}
        End Function

        Friend Shared Function Deny(reason As String) As ResourceCheck
            Return New ResourceCheck(False) With {._Reason = reason}
        End Function

    End Class

    ''' <summary>
    ''' リンク・資源の許可規則（04 §7.1、M2-06）。他人が書いた Markdown を開く前提で、リンクのクリックや画像の読み込みをきっかけに、意図しないプログラムの
    ''' 実行や外部への接続が起きないようにする。プレビューとビューワで同じ規則を使う。判定は文字列だけで行い、ファイルシステムには触れない。
    ''' </summary>
    Public NotInheritable Class ContentPolicy

        Private Sub New()
        End Sub

        ''' <summary>ローカルファイル配信で返す画像の MIME 型（04 §7.1）。キーは拡張子（「.」を含む、小文字）。</summary>
        Private Shared ReadOnly ImageTypes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {".png", "image/png"}, {".jpg", "image/jpeg"}, {".jpeg", "image/jpeg"}, {".gif", "image/gif"}, {".bmp", "image/bmp"},
            {".webp", "image/webp"}, {".svg", "image/svg+xml"}, {".ico", "image/x-icon"}}

        ''' <summary>パスに使えない文字（区切り・ドライブの「:」は別に判定する）。</summary>
        Private Shared ReadOnly InvalidPathChars As Char() = {"<"c, ">"c, """"c, "|"c, "?"c, "*"c, "/"c}

        ''' <summary>予約されたデバイス名（拡張子が付いていても、Win32 はデバイスとして開く。上付きの数字〔¹²³〕のものを含む）。</summary>
        Private Shared ReadOnly DeviceNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
            "COM" & ChrW(&HB9), "COM" & ChrW(&HB2), "COM" & ChrW(&HB3), "LPT" & ChrW(&HB9), "LPT" & ChrW(&HB2), "LPT" & ChrW(&HB3)}

        ''' <summary>
        ''' 受け付けるパスの形か。ドライブの絶対パス（<c>X:\…</c>）と UNC（<c>\\server\share\…</c>）だけ。次は受け付けない（技術検証 T1）:
        ''' デバイスの形（<c>\\?\…</c>・<c>\\.\…</c>。<c>\\?\GLOBALROOT\Device\Mup\…</c> は共有の判定をすり抜けて外部へ接続できる）、
        ''' 「.」「..」と末尾が「.」・空白の区間（Win32 が整えると上の階層を指し、UNC では共有の外へ出られる）、空の区間（末尾の区切りは除く）、
        ''' ドライブの後の「:」（代替データストリーム）、使えない文字・制御文字（C0・DEL・C1）、予約されたデバイス名。仮想 URL は通常のパスからしか作らないので、
        ''' 正しい参照はこれらにかからない。
        ''' </summary>
        Public Shared Function IsAcceptedPath(path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Return False
            For Each c As Char In path
                If IsControl(c) OrElse Array.IndexOf(InvalidPathChars, c) >= 0 Then Return False
            Next
            Dim segments As String()
            If IsDrivePath(path) Then
                segments = path.Substring(3).Split("\"c)
                ' ドライブの直下（X:\）
                If segments.Length = 1 AndAlso segments(0).Length = 0 Then Return True
            ElseIf path.StartsWith("\\", StringComparison.Ordinal) Then
                segments = path.Substring(2).Split("\"c)
                ' サーバー名と共有名が要る。\\.\（デバイス）は受け付けない（\\?\ は「?」で先に落ちる）
                If segments.Length < 2 OrElse segments(0) = "." OrElse segments(1).Length = 0 Then Return False
            Else
                Return False
            End If
            For index As Integer = 0 To segments.Length - 1
                Dim segment As String = segments(index)
                If segment.Length = 0 Then
                    ' 末尾の区切り（フォルダへのリンク）だけは許す
                    If index = segments.Length - 1 AndAlso index > 0 Then Continue For
                    Return False
                End If
                If segment.IndexOf(":"c) >= 0 Then Return False
                If segment.EndsWith(".", StringComparison.Ordinal) OrElse segment.EndsWith(" ", StringComparison.Ordinal) Then Return False
                If IsDeviceName(segment) Then Return False
            Next
            Return True
        End Function

        ''' <summary>UNC パスの共有（<c>\\server\share</c>）。UNC でなければ Nothing。受け付ける形かは見ない。</summary>
        Public Shared Function ShareOf(path As String) As String
            If path Is Nothing OrElse Not path.StartsWith("\\", StringComparison.Ordinal) Then Return Nothing
            Dim parts As String() = path.Substring(2).Split("\"c)
            If parts.Length < 2 OrElse parts(0).Length = 0 OrElse parts(1).Length = 0 Then Return Nothing
            Return "\\" & parts(0) & "\" & parts(1)
        End Function

        ''' <summary>
        ''' 本文のリンク（ページのスクリプトが横取りした <c>href</c>。URL の書き換え〔M2-16〕とサニタイズの後のもの）を判定する（04 §7.1 のリンクの表）。
        ''' documentPath は表示中の文書のパス（UNC の共有の比較に使う。なければ Nothing）。
        ''' </summary>
        Public Shared Function ClassifyLink(href As String, documentPath As String) As LinkTarget
            If String.IsNullOrWhiteSpace(href) Then Return LinkTarget.ForIgnored("リンク先が空")
            Dim link As String = href.Trim()
            If link.StartsWith("#", StringComparison.Ordinal) Then Return LinkTarget.ForAnchor(Uri.UnescapeDataString(link.Substring(1)))
            ' 途中の空白・制御文字（改行など）は、ページが作る URL には現れない。System.Uri は寛容に受け付けるので、判定の前に落とす
            If link.Any(Function(c) c = " "c OrElse IsControl(c)) Then Return LinkTarget.ForIgnored("空白・制御文字を含む URL")
            Dim path As String = Nothing
            Dim fragment As String = Nothing
            If LocalFileUrl.TryGetPath(link, path, fragment) Then
                If Not IsAcceptedPath(path) Then Return LinkTarget.ForIgnored("受け付けない形のパス")
                Dim share As String = ShareOf(path)
                Dim confirm As Boolean = share IsNot Nothing AndAlso Not String.Equals(share, ShareOf(documentPath), StringComparison.OrdinalIgnoreCase)
                Return LinkTarget.ForLocal(path, If(String.IsNullOrEmpty(fragment), Nothing, fragment), confirm)
            End If
            Dim parsed As Uri = Nothing
            If Not System.Uri.TryCreate(link, UriKind.Absolute, parsed) Then Return LinkTarget.ForIgnored("URL として読めない")
            Select Case parsed.Scheme
                Case System.Uri.UriSchemeHttp, System.Uri.UriSchemeHttps
                    ' アプリの仮想ホスト（資産・表示中のファイル）へのリンクは、外部のページではないので開かない
                    If VirtualHosts.IsVirtualHost(parsed.Host) Then Return LinkTarget.ForIgnored("アプリの内部の URL")
                    Return LinkTarget.ForExternal(parsed.AbsoluteUri)
                Case System.Uri.UriSchemeMailto
                    ' 添付の指定（attach・attachment）は、メールのアプリによってはローカルのファイルを添付するので開かない（M2-26 のレビュー）
                    If HasMailAttachment(parsed.Query) Then Return LinkTarget.ForIgnored("添付を指定した mailto")
                    Return LinkTarget.ForExternal(parsed.AbsoluteUri)
                Case Else
                    Return LinkTarget.ForIgnored("対応しないスキーム（" & parsed.Scheme & ":）")
            End Select
        End Function

        ''' <summary>mailto のクエリ（「?」から）に、添付の指定（attach・attachment。符号化・大文字小文字は問わない）があるか。</summary>
        Private Shared Function HasMailAttachment(query As String) As Boolean
            If String.IsNullOrEmpty(query) Then Return False
            For Each part As String In query.TrimStart("?"c).Split({"&"c, ";"c})
                Dim separator As Integer = part.IndexOf("="c)
                Dim name As String = Uri.UnescapeDataString(If(separator >= 0, part.Substring(0, separator), part)).Trim()
                If String.Equals(name, "attach", StringComparison.OrdinalIgnoreCase) OrElse String.Equals(name, "attachment", StringComparison.OrdinalIgnoreCase) Then Return True
            Next
            Return False
        End Function

        ''' <summary>
        ''' ローカルのリンクで行うこと（04 §7.1）。isDirectory は呼び出し側が確かめたもの（UI スレッドの外で）。markdownExtensions は
        ''' 「.md」の形の拡張子（設定の <c>MarkdownExtensions</c>）。
        ''' </summary>
        Public Shared Function DecideLocalLink(path As String, isDirectory As Boolean, markdownExtensions As IEnumerable(Of String)) As LocalLinkAction
            If isDirectory Then Return LocalLinkAction.OpenFolder
            Dim extension As String = ExtensionOf(path)
            If extension IsNot Nothing AndAlso markdownExtensions IsNot Nothing AndAlso
                markdownExtensions.Any(Function(candidate) String.Equals(candidate, extension, StringComparison.OrdinalIgnoreCase)) Then
                Return LocalLinkAction.OpenMarkdown
            End If
            Return LocalLinkAction.RevealFile
        End Function

        ''' <summary>
        ''' 画像の <c>src</c>（URL の書き換えの後）を読み込んでよいか（04 §7.1 の資源の表）。<c>data:image/</c>、アプリの資産、ローカルファイルの仮想 URL
        ''' （<see cref="CheckLocalFile"/> の規則）を許す。それ以外の <c>https:</c> は allowExternalImages（外部画像の設定）に従う。<c>http:</c>、
        ''' <c>file:</c>、表示中のファイルの URL、そのほかのスキームは許さない。
        ''' </summary>
        Public Shared Function CheckImageSource(src As String, documentPath As String, allowExternalImages As Boolean) As ResourceCheck
            If String.IsNullOrWhiteSpace(src) Then Return ResourceCheck.Deny("URL が空")
            Dim url As String = src.Trim()
            If url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) Then Return ResourceCheck.Allow()
            If url.Any(Function(c) c = " "c OrElse IsControl(c)) Then Return ResourceCheck.Deny("空白・制御文字を含む URL")
            If url.StartsWith(VirtualHosts.AppOrigin, StringComparison.OrdinalIgnoreCase) Then Return ResourceCheck.Allow()
            Dim path As String = Nothing
            Dim fragment As String = Nothing
            If LocalFileUrl.TryGetPath(url, path, fragment) Then Return CheckLocalFile(path, documentPath)
            Dim parsed As Uri = Nothing
            If Not System.Uri.TryCreate(url, UriKind.Absolute, parsed) Then Return ResourceCheck.Deny("URL として読めない")
            Select Case parsed.Scheme
                Case System.Uri.UriSchemeHttps
                    If VirtualHosts.IsVirtualHost(parsed.Host) Then Return ResourceCheck.Deny("アプリの内部の URL")
                    If Not allowExternalImages Then Return ResourceCheck.Deny("外部の画像（設定で読み込まない）")
                    Return ResourceCheck.Allow()
                Case System.Uri.UriSchemeHttp
                    ' ページが https の仮想ホストなので、混在コンテンツになる
                    Return ResourceCheck.Deny("http の画像")
                Case System.Uri.UriSchemeFile
                    ' ホストなしの file: は書き換え（M2-16）で仮想 URL になる。残っているもの（ホスト付き・プロトコル相対の //host/… を含む）は読み込まない
                    Return ResourceCheck.Deny("file: の URL")
                Case Else
                    Return ResourceCheck.Deny("対応しないスキーム（" & parsed.Scheme & ":）")
            End Select
        End Function

        ''' <summary>
        ''' ローカルファイル配信（<c>file.mdexplorer.example</c>）で返してよいか（04 §7.1）。受け付ける形のパスで（<see cref="IsAcceptedPath"/>）、画像の MIME 型の
        ''' 拡張子で、UNC なら表示中の文書と同じ共有の中のものだけ（外部へ SMB で接続し、認証情報を送る経路になるため）。
        ''' </summary>
        Public Shared Function CheckLocalFile(path As String, documentPath As String) As ResourceCheck
            If Not IsAcceptedPath(path) Then Return ResourceCheck.Deny("受け付けない形のパス")
            Dim mimeType As String = Nothing
            Dim extension As String = ExtensionOf(path)
            If extension Is Nothing OrElse Not ImageTypes.TryGetValue(extension, mimeType) Then Return ResourceCheck.Deny("画像以外")
            Dim share As String = ShareOf(path)
            If share IsNot Nothing AndAlso Not String.Equals(share, ShareOf(documentPath), StringComparison.OrdinalIgnoreCase) Then
                Return ResourceCheck.Deny("文書と別の共有")
            End If
            Return ResourceCheck.AllowLocal(path, mimeType)
        End Function

        ''' <summary>PDF の MIME 型。</summary>
        Public Const PdfMimeType As String = "application/pdf"

        ''' <summary>
        ''' 表示中のファイル自体（<see cref="ViewTarget"/> の URL）の要求に応えるか（04 §7。M2-07a・M2-33）。mimeType は <see cref="ViewMimeType"/> の値、
        ''' isImageRequest は画像としての読み込み（<c>&lt;img&gt;</c>）か。画像は画像としての読み込みにだけ応える（SVG を文書として開くと、中のスクリプトが
        ''' 動きうるため）。PDF は、内蔵のビューアが文書として・ほかの形で読む要求にも応える。返さない種類（Nothing）には応えない。
        ''' </summary>
        Public Shared Function AllowsViewRequest(mimeType As String, isImageRequest As Boolean) As Boolean
            If mimeType Is Nothing Then Return False
            Return isImageRequest OrElse mimeType = PdfMimeType
        End Function

        ''' <summary>表示中のファイル自体の URL への遷移を許すか（PDF だけ。画像〔SVG を含む〕は文書として開かせない。M2-07a・M2-33）。</summary>
        Public Shared Function AllowsViewNavigation(mimeType As String) As Boolean
            Return mimeType = PdfMimeType
        End Function

        ''' <summary>表示中のファイル自体として返す MIME 型（04 §7。画像と PDF。拡張子から）。返さない種類は Nothing。</summary>
        Public Shared Function ViewMimeType(path As String) As String
            Dim image As String = ImageMimeType(path)
            If image IsNot Nothing Then Return image
            Return If(String.Equals(ExtensionOf(path), ".pdf", StringComparison.OrdinalIgnoreCase), PdfMimeType, Nothing)
        End Function

        ''' <summary>画像の MIME 型（拡張子から）。画像でなければ Nothing。</summary>
        Public Shared Function ImageMimeType(path As String) As String
            Dim extension As String = ExtensionOf(path)
            Dim mimeType As String = Nothing
            If extension IsNot Nothing AndAlso ImageTypes.TryGetValue(extension, mimeType) Then Return mimeType
            Return Nothing
        End Function

        Private Shared Function IsDrivePath(path As String) As Boolean
            Return path.Length >= 3 AndAlso IsAsciiLetter(path(0)) AndAlso path(1) = ":"c AndAlso path(2) = "\"c
        End Function

        ''' <summary>制御文字（C0・DEL・C1）か。</summary>
        Private Shared Function IsControl(c As Char) As Boolean
            Return c < " "c OrElse (c >= ChrW(&H7F) AndAlso c <= ChrW(&H9F))
        End Function

        Private Shared Function IsAsciiLetter(c As Char) As Boolean
            Return (c >= "A"c AndAlso c <= "Z"c) OrElse (c >= "a"c AndAlso c <= "z"c)
        End Function

        ''' <summary>デバイス名か（拡張子・末尾の空白を除いた名前で比べる。<c>nul.png</c> もデバイス）。</summary>
        Private Shared Function IsDeviceName(segment As String) As Boolean
            Dim dot As Integer = segment.IndexOf("."c)
            Dim baseName As String = If(dot >= 0, segment.Substring(0, dot), segment).TrimEnd(" "c)
            Return DeviceNames.Contains(baseName)
        End Function

        ''' <summary>
        ''' 最後の区間の拡張子（「.」を含む）。なければ Nothing。<see cref="System.IO.Path.GetExtension"/> は使えない文字で例外になるので使わない。
        ''' </summary>
        Private Shared Function ExtensionOf(path As String) As String
            If String.IsNullOrEmpty(path) Then Return Nothing
            Dim name As String = path.Substring(path.LastIndexOf("\"c) + 1)
            Dim dot As Integer = name.LastIndexOf("."c)
            If dot < 0 OrElse dot = name.Length - 1 Then Return Nothing
            Return name.Substring(dot)
        End Function

    End Class

End Namespace
