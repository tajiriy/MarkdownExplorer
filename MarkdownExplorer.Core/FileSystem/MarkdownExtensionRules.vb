Namespace FileSystem

    ''' <summary>
    ''' 「Markdown の拡張子か」の判定（設定の <c>MarkdownExtensions</c>。「.md」の形。大文字小文字は区別しない。M4-349。RF-02）。判定の決まりは 2 通りあり、
    ''' 呼び出し元ごとに今までの決まりを保つために、どちらも名前を付けて 1 か所に置く。違いは、設定の一覧に「.」を 2 つ含む拡張子（<c>.md.txt</c>。画面からは
    ''' 入力できず、設定のファイルを手で書いたときだけ）が入っているときに出る: <see cref="EndsWithAny"/> は <c>a.md.txt</c> に当たり、
    ''' <see cref="HasLastExtension"/> は当たらない（最後の拡張子 <c>.txt</c> と比べるため）。
    ''' </summary>
    Public NotInheritable Class MarkdownExtensionRules

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 名前（パスでもよい）が、extensions のどれかで終わるか（末尾の一致。空の拡張子は無視する）。起動の引数・ビューワのファイルのパネル・クイックオープンの
        ''' 候補・フォルダの「中に Markdown がある」の判定が使う。
        ''' </summary>
        Public Shared Function EndsWithAny(name As String, extensions As IEnumerable(Of String)) As Boolean
            If name Is Nothing OrElse extensions Is Nothing Then Return False
            Return extensions.Any(Function(extension) Not String.IsNullOrEmpty(extension) AndAlso name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        End Function

        ''' <summary>
        ''' パス（名前でもよい）の最後の拡張子（最後の「\」より後ろの、最後の「.」から。名前が「.」で終わる・拡張子がなければなし）が、extensions のどれかと
        ''' 同じか。プレビューの種類・本文のリンクの行き先が使う。
        ''' </summary>
        Public Shared Function HasLastExtension(path As String, extensions As IEnumerable(Of String)) As Boolean
            If extensions Is Nothing OrElse String.IsNullOrEmpty(path) Then Return False
            Dim dot As Integer = path.LastIndexOf("."c)
            If dot < 0 OrElse dot < path.LastIndexOf("\"c) OrElse dot = path.Length - 1 Then Return False
            Dim extension As String = path.Substring(dot)
            Return extensions.Any(Function(candidate) String.Equals(candidate, extension, StringComparison.OrdinalIgnoreCase))
        End Function

    End Class

End Namespace
