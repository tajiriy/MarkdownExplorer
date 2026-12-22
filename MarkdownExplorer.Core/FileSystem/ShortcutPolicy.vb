Imports MarkdownExplorer.Core.Documents

Namespace FileSystem

    ''' <summary>
    ''' ショートカット（.lnk）の扱いの決まり（S-09・S-10。M4-321）。.lnk は、リンク先（記録されたもの）と、アイコンの場所を持つ。記録を読むだけでは
    ''' リンク先へつながらないが、解決する・アイコンを取ると、別の共有（攻める側のサーバー）へつながりうる。印（Zone.Identifier）の判定は
    ''' <see cref="Preview.HandlerPreview.IsBlockedZone"/> を使う。ファイルには触れない（呼び出し側が、UI スレッドの外で読んだ値を渡す）。
    ''' </summary>
    Public NotInheritable Class ShortcutPolicy

        Private Sub New()
        End Sub

        ''' <summary>path が UNC（<c>\\server\share</c>・<c>\\?\UNC\…</c>・<c>//server/…</c>）か。ネットワークの場所への参照とみなす。</summary>
        Public Shared Function IsUncPath(path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Return False
            Dim text As String = NormalizeUnc(path)
            ' \\?\C:\…（ローカルの長いパスの形）・\\.\（デバイス）は、共有ではない
            Return text.StartsWith("\\", StringComparison.Ordinal) AndAlso Not text.StartsWith("\\?\", StringComparison.Ordinal) AndAlso Not text.StartsWith("\\.\", StringComparison.Ordinal)
        End Function

        ''' <summary>
        ''' 一覧のアイコンを、拡張子のアイコンにとどめるか（ショートカットのアイコンをファイルから取らない）。印がある（読めなかったときも。marked に True）・
        ''' アイコンの場所が UNC・リンク先が UNC のとき（取ると、その共有へつながりうる）。
        ''' </summary>
        Public Shared Function UseExtensionIcon(marked As Boolean, iconLocation As String, targetPath As String) As Boolean
            Return marked OrElse IsUncPath(iconLocation) OrElse IsUncPath(targetPath)
        End Function

        ''' <summary>
        ''' ショートカット linkPath を開くとき、リンク先 targetPath（記録されたもの）が、利用者に確かめるべき別の共有か。リンク先が UNC で、
        ''' ショートカット自身のある共有（なければローカル）と違う共有のときに True（Markdown のリンクの「別の共有は確かめる」と同じ。04 §7.1）。
        ''' </summary>
        Public Shared Function NeedsShareConfirmation(linkPath As String, targetPath As String) As Boolean
            Dim share As String = ContentPolicy.ShareOf(NormalizeUnc(targetPath))
            If share Is Nothing Then Return False
            Return Not String.Equals(share, ContentPolicy.ShareOf(NormalizeUnc(linkPath)), StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary><c>\\?\UNC\server\share</c> と <c>/</c> の区切りを、<c>\\server\share</c> の形にそろえる。</summary>
        Private Shared Function NormalizeUnc(path As String) As String
            If path Is Nothing Then Return Nothing
            Dim text As String = path.Replace("/"c, "\"c)
            If text.StartsWith("\\?\UNC\", StringComparison.OrdinalIgnoreCase) Then text = "\\" & text.Substring(8)
            Return text
        End Function

    End Class

End Namespace
