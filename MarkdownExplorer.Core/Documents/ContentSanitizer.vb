Imports AngleSharp.Dom
Imports Ganss.Xss

Namespace Documents

    ''' <summary>
    ''' 表示する HTML のサニタイズ（04 §7.1 の「埋め込み HTML」、M2-17）。Markdig の出力全体（生の HTML を含む）を、許可リストにあるタグ・属性・URL だけに
    ''' する。HtmlSanitizer（Ganss.Xss）を使う。
    '''
    ''' - タグ: 04 §7.1 の表のもの。ほかのタグは除き、中の文字は残す（GitHub と同じ）。ただし、スクリプト・スタイル・埋め込み・フォームの入力など
    '''   （<see cref="DropContentTags"/>）は中身ごと除く。コメントも除く。
    ''' - 属性: 全タグで <c>id</c>・<c>class</c>・<c>title</c>・<c>data-line</c>・<c>style</c>（<c>text-align</c> だけ）・<c>data-block</c>・<c>data-run</c>・<c>data-break</c>
    '''   （簡易編集の目印。目印の値はページとホストが確かめる。04 §7.4）、タグごとに表の属性。
    '''   <c>on</c> で始まるイベント属性・<c>name</c>・<c>target</c> などは除く。
    ''' - URL: <c>img</c> の <c>src</c> と <c>a</c> の <c>href</c> だけ。生の HTML のローカルのパスも <see cref="UrlRewriter"/> で仮想 URL に書き換えてから、
    '''   <see cref="ContentPolicy"/> で判定し、許さないものは属性ごと除く（画像は読み込まず、リンクは何もしない）。
    ''' - <c>id</c>: 接頭辞 <see cref="MarkdownConverter.IdPrefix"/> のないもの（脚注・生の HTML）に付ける（見出しは変換で付けてある。M2-14）。
    ''' - <c>input</c>: チェックボックス（タスクリスト）だけを、押せない状態で残す。
    ''' </summary>
    Public NotInheritable Class ContentSanitizer

        Private Sub New()
        End Sub

        ''' <summary>許可するタグ（04 §7.1）。</summary>
        Private Shared ReadOnly AllowedTags As String() = {
            "a", "abbr", "b", "blockquote", "br", "code", "dd", "del", "details", "div", "dl", "dt", "em", "h1", "h2", "h3", "h4", "h5", "h6", "hr",
            "i", "img", "input", "ins", "kbd", "li", "mark", "ol", "p", "pre", "s", "section", "span", "strong", "sub", "summary", "sup",
            "table", "tbody", "td", "tfoot", "th", "thead", "tr", "ul"}

        ''' <summary>全タグで許可する属性（04 §7.1）。<c>style</c> は <c>text-align</c> だけを残す。</summary>
        Private Shared ReadOnly GlobalAttributes As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "id", "class", "title", MarkdownConverter.SourceLineAttribute, "style", MarkdownConverter.BlockAttribute, MarkdownConverter.RunAttribute,
            MarkdownConverter.BreakAttribute}

        ''' <summary>タグごとに許可する属性（04 §7.1）。</summary>
        Private Shared ReadOnly TagAttributes As New Dictionary(Of String, HashSet(Of String))(StringComparer.OrdinalIgnoreCase) From {
            {"a", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"href"}},
            {"img", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"src", "alt", "width", "height"}},
            {"td", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"colspan", "rowspan"}},
            {"th", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"colspan", "rowspan"}},
            {"details", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"open"}},
            {"ol", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"start"}},
            {"input", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"type", "checked", "disabled"}}}

        ''' <summary>除くときに中身（文字）も除くタグ（スクリプト・スタイル・埋め込み・フォームの入力など。中身を文字として見せる意味がない）。</summary>
        Private Shared ReadOnly DropContentTags As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "script", "style", "template", "noscript", "iframe", "frame", "frameset", "noframes", "object", "embed", "applet", "svg", "math",
            "textarea", "select", "title", "head", "xmp", "noembed", "plaintext"}

        ''' <summary>
        ''' HTML の本文をサニタイズする。documentPath は表示する Markdown のパス（生の HTML のローカルのパスの書き換えと、UNC の共有の判定に使う。
        ''' なければ Nothing）。allowExternalImages は外部の画像（<c>https:</c>）を読み込むか（設定。05 §3 の Q8）。どのスレッドから使ってもよい。
        ''' </summary>
        Public Shared Function Sanitize(html As String, documentPath As String, allowExternalImages As Boolean) As String
            If html Is Nothing Then Throw New ArgumentNullException(NameOf(html))
            Dim options As HtmlSanitizerOptions = HtmlSanitizerOptions.Empty()
            For Each tag As String In AllowedTags
                options.AllowedTags.Add(tag)
            Next
            For Each attribute As String In GlobalAttributes
                options.AllowedAttributes.Add(attribute)
            Next
            For Each attributes As HashSet(Of String) In TagAttributes.Values
                For Each attribute As String In attributes
                    options.AllowedAttributes.Add(attribute)
                Next
            Next
            options.AllowedCssProperties.Add("text-align")
            options.UriAttributes.Add("href")
            options.UriAttributes.Add("src")
            For Each scheme As String In {"http", "https", "mailto", "data"}
                options.AllowedSchemes.Add(scheme)
            Next
            ' 呼び出しごとに作る（文書のパスなど、呼び出しごとの値をハンドラーに渡すため。作る手間は、HTML の解析に比べて小さい。時間の大半は
            ' AngleSharp の解析と、要素・属性ごとの処理。M2-31 で測る）
            Dim sanitizer As New HtmlSanitizer(options) With {.KeepChildNodes = True}
            AddHandler sanitizer.FilterUrl, Sub(sender, e) e.SanitizedUrl = FilterUrl(e.Tag, e.OriginalUrl, documentPath, allowExternalImages)
            AddHandler sanitizer.RemovingTag,
                Sub(sender, e)
                    ' 中身ごと除くタグは、先に中身を空にする（KeepChildNodes で、中身が文字として残らないように）
                    If DropContentTags.Contains(e.Tag.LocalName) Then e.Tag.TextContent = ""
                End Sub
            AddHandler sanitizer.PostProcessNode, Sub(sender, e) PostProcess(e)
            Return sanitizer.Sanitize(html)
        End Function

        ''' <summary>
        ''' URL を判定する（許さなければ Nothing で属性ごと除く）。生の HTML のローカルのパスも、ここで仮想 URL に書き換える。開かないリンク（04 §7.1 の
        ''' 「上記以外のスキーム」など）は、属性を除かずに <see cref="UrlRewriter.InvalidUrl"/> にする（押したときにページがホストへ送り、ホストが
        ''' 開かなかったことをステータスバーに出せるように。M2-26。この URL へは遷移もしない）。
        ''' </summary>
        Private Shared Function FilterUrl(element As IElement, originalUrl As String, documentPath As String, allowExternalImages As Boolean) As String
            If originalUrl Is Nothing Then Return Nothing
            Select Case element.LocalName.ToLowerInvariant()
                Case "img"
                    Dim source As String = UrlRewriter.RewriteUrl(originalUrl, documentPath, isImage:=True)
                    Return If(ContentPolicy.CheckImageSource(source, documentPath, allowExternalImages).IsAllowed, source, Nothing)
                Case "a"
                    Dim href As String = UrlRewriter.RewriteUrl(originalUrl, documentPath, isImage:=False)
                    Return If(ContentPolicy.ClassifyLink(href, documentPath).Kind = LinkKind.Ignored, UrlRewriter.InvalidUrl, href)
                Case Else
                    Return Nothing
            End Select
        End Function

        ''' <summary>タグごとの属性、input の種類、id の接頭辞を整える（サニタイズの後に、要素ごとに呼ばれる）。</summary>
        Private Shared Sub PostProcess(e As PostProcessNodeEventArgs)
            Dim element As IElement = TryCast(e.Node, IElement)
            If element Is Nothing Then Return
            Dim tag As String = element.LocalName.ToLowerInvariant()
            Dim allowed As HashSet(Of String) = Nothing
            TagAttributes.TryGetValue(tag, allowed)
            For Each attribute As IAttr In element.Attributes.ToList()
                If GlobalAttributes.Contains(attribute.Name) Then Continue For
                If allowed IsNot Nothing AndAlso allowed.Contains(attribute.Name) Then Continue For
                element.RemoveAttribute(attribute.Name)
            Next
            If tag = "input" Then
                ' チェックボックス（タスクリスト）だけを、押せない状態で残す。ほかの input は除く
                If Not String.Equals(element.GetAttribute("type"), "checkbox", StringComparison.OrdinalIgnoreCase) Then
                    e.ReplacementNodes.Add(e.Document.CreateTextNode(""))
                    Return
                End If
                element.SetAttribute("disabled", "disabled")
            End If
            Dim id As String = element.GetAttribute("id")
            If id IsNot Nothing AndAlso Not id.StartsWith(MarkdownConverter.IdPrefix, StringComparison.Ordinal) Then
                element.SetAttribute("id", MarkdownConverter.IdPrefix & id)
            End If
        End Sub

    End Class

End Namespace
