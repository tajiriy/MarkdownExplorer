Imports System.IO
Imports System.Text.RegularExpressions
Imports Markdig.Syntax
Imports Markdig.Syntax.Inlines

Namespace Documents

    ''' <summary>
    ''' リンク・画像の URL の書き換え（04 §7、M2-16）。サニタイズの前に、ローカルのパス（相対パス・ドライブの絶対パス・ルートからのパス・ドライブ相対・
    ''' UNC・ホストなしの <c>file:</c>）を、Markdown ファイルの場所を基準に絶対パスにしてから、ローカルファイルの仮想 URL（<see cref="LocalFileUrl"/>）に
    ''' 変える。読み込む・開くかの判定（04 §7.1）は、配信するとき・クリックされたときに行う（<see cref="ContentPolicy"/>）。
    '''
    ''' - スキームのある URL（<c>https:</c>・<c>mailto:</c>・<c>data:</c>・ホスト付きの <c>file:</c> など）と、<c>#</c> だけのリンクはそのまま。
    ''' - 相対 URL の <c>?</c> の後は捨てる。<c>#</c> の後は、リンクなら見出しとして残し、画像なら捨てる（<c>a.svg#gh-dark-mode-only</c> など）。
    ''' - <c>%</c> の符号化を戻し、<c>/</c> を <c>\</c> にする。<c>.</c>・<c>..</c> は文字の上で解決する（ファイルシステムには触れない）。
    ''' - ルートからのパス（<c>/img.png</c>）は文書のドライブ・共有の直下を、ドライブ相対（<c>C:img.png</c>）は同じドライブなら文書のフォルダを、
    '''   違うドライブならその直下を基準にする（プロセスのカレントディレクトリは使わない。技術検証 T1）。
    ''' - プロトコル相対（<c>//host/…</c>）は UNC と取り違えないように書き換えない（<see cref="InvalidUrl"/>）。UNC は <c>\\server\share</c> で書く。
    ''' - 書き換えられないもの（使えない文字、途中の <c>:</c>、文書のパスがないときの相対パスなど）は、そのリンク・画像だけを <see cref="InvalidUrl"/>
    '''   にする（例外で文書全体の表示を失敗させない。サニタイズで除かれる）。
    ''' </summary>
    Public NotInheritable Class UrlRewriter

        Private Sub New()
        End Sub

        ''' <summary>書き換えられない URL の代わり（どこも指さない。サニタイズの許可リストにないので除かれる）。</summary>
        Public Const InvalidUrl As String = "about:invalid"

        ''' <summary>URL のスキーム（2 文字以上。1 文字のもの〔ドライブ文字の <c>C:</c>〕は含めない）。</summary>
        Private Shared ReadOnly SchemePattern As New Regex("^[A-Za-z][A-Za-z0-9+.\-]+:", RegexOptions.CultureInvariant)

        ''' <summary>
        ''' 構文木のリンク・画像の URL を書き換える（Markdig の <see cref="LinkInline"/>。参照形式のリンクも含む）。documentPath は表示する Markdown の
        ''' パス（なければ Nothing。相対パスは書き換えられない）。
        ''' </summary>
        Public Shared Sub Rewrite(document As MarkdownDocument, documentPath As String)
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            ' インラインも含めてたどる（ContainerBlock.Descendants はブロックだけが対象のため、MarkdownObject 用の拡張を呼ぶ）
            For Each link As LinkInline In MarkdownObjectExtensions.Descendants(Of LinkInline)(document)
                If link.Url IsNot Nothing Then link.Url = RewriteUrl(link.Url, documentPath, link.IsImage)
            Next
        End Sub

        ''' <summary>
        ''' URL を 1 つ書き換える（生の HTML の <c>img</c>・<c>a</c> にも使う。M2-17）。isImage なら <c>#</c> の後も捨てる。書き換えないものはそのまま返す。
        ''' </summary>
        Public Shared Function RewriteUrl(url As String, documentPath As String, isImage As Boolean) As String
            If url Is Nothing Then Return Nothing
            Dim trimmed As String = url.Trim()
            If trimmed.Length = 0 OrElse trimmed.StartsWith("#", StringComparison.Ordinal) Then Return url
            Try
                Dim fragment As String = Nothing
                Dim path As String
                If trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase) Then
                    Dim parsed As Uri = Nothing
                    If Not Uri.TryCreate(SplitFragment(trimmed, fragment), UriKind.Absolute, parsed) OrElse Not parsed.IsFile Then Return InvalidUrl
                    ' ホスト付きの file: は書き換えない（読み込まない・開かない。04 §7.1）
                    If Not String.IsNullOrEmpty(parsed.Host) Then Return url
                    ' LocalPath は符号化を戻してある。ドライブのない file:/dir/a.png は、ルートからのパスと同じく文書のドライブ・共有の直下
                    path = ResolveLocal(parsed.LocalPath, documentPath)
                ElseIf SchemePattern.IsMatch(trimmed) Then
                    Return url
                ElseIf trimmed.StartsWith("//", StringComparison.Ordinal) Then
                    ' プロトコル相対（//host/…。GitHub では https）を、UNC と取り違えない（UNC は \\server\share で書く）
                    Return InvalidUrl
                Else
                    path = ResolveLocal(Uri.UnescapeDataString(SplitFragment(trimmed, fragment)), documentPath)
                End If
                If path Is Nothing Then Return InvalidUrl
                Return LocalFileUrl.FromPath(path, If(isImage, Nothing, fragment))
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException OrElse
                                       TypeOf ex Is UriFormatException
                ' 使えない文字・途中の「:」・長すぎるパスなど。このリンク・画像だけを無効にする
                Return InvalidUrl
            End Try
        End Function

        ''' <summary>「?」の後を捨て、「#」の後を fragment に入れて（符号化を戻す）、パスの部分を返す。</summary>
        Private Shared Function SplitFragment(url As String, ByRef fragment As String) As String
            Dim body As String = url
            Dim hash As Integer = body.IndexOf("#"c)
            If hash >= 0 Then
                fragment = Uri.UnescapeDataString(body.Substring(hash + 1))
                If fragment.Length = 0 Then fragment = Nothing
                body = body.Substring(0, hash)
            End If
            Dim query As Integer = body.IndexOf("?"c)
            If query >= 0 Then body = body.Substring(0, query)
            Return body
        End Function

        ''' <summary>ドライブの絶対パス（<c>X:\</c>）か UNC（<c>\\</c>）で始まるか（カレントディレクトリを使わずに絶対パスにできるか）。</summary>
        Private Shared Function IsAbsoluteLocal(path As String) As Boolean
            Return path.StartsWith("\\", StringComparison.Ordinal) OrElse
                (path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso path(2) = "\"c)
        End Function

        ''' <summary>
        ''' ローカルのパス（符号化を戻したもの。相対・絶対・ルートから・ドライブ相対・UNC）を、文書の場所を基準に絶対パスにする。基準がない
        ''' （文書のパスがない、絶対パスでない）ときの相対パスは Nothing（カレントディレクトリは使わない）。
        ''' </summary>
        Private Shared Function ResolveLocal(reference As String, documentPath As String) As String
            Dim local As String = reference.Replace("/"c, "\"c)
            Dim hasBase As Boolean = Not String.IsNullOrEmpty(documentPath) AndAlso IsAbsoluteLocal(documentPath)
            If local.Length = 0 Then Return If(hasBase, documentPath, Nothing)
            Dim combined As String
            If IsAbsoluteLocal(local) Then
                ' ドライブの絶対パスと UNC（デバイスの形も。受け付けるかは配信・クリックのときに判定する）
                combined = local
            Else
                If Not hasBase Then Return Nothing
                Dim folder As String = Path.GetDirectoryName(documentPath)
                If String.IsNullOrEmpty(folder) Then Return Nothing
                If local.StartsWith("\", StringComparison.Ordinal) Then
                    ' ルートからのパス: 文書のドライブ・共有の直下
                    combined = Path.GetPathRoot(documentPath).TrimEnd("\"c) & local
                ElseIf local.Length >= 2 AndAlso Char.IsLetter(local(0)) AndAlso local(1) = ":"c Then
                    ' ドライブ相対（C:img.png）: 文書と同じドライブなら文書のフォルダ、違うならそのドライブの直下
                    Dim sameDrive As Boolean = documentPath.Length >= 2 AndAlso documentPath(1) = ":"c AndAlso Char.ToUpperInvariant(documentPath(0)) = Char.ToUpperInvariant(local(0))
                    combined = If(sameDrive, Path.Combine(folder, local.Substring(2)), local.Substring(0, 2) & "\" & local.Substring(2))
                Else
                    combined = Path.Combine(folder, local)
                End If
            End If
            ' 文字の上だけで解く（Path.GetFullPath は、~ を含む UNC へ問い合わせて接続を出す。S-01）。根より上へ出る .. は根で止める（ブラウザの URL と同じ）
            Return FileSystem.FolderPath.Canonicalize(combined, clampAtRoot:=True)
        End Function

    End Class

End Namespace
