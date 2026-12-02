Imports System.Globalization
Imports System.IO
Imports System.Text.RegularExpressions
Imports Markdig
Imports Markdig.Extensions.EmphasisExtras
Imports Markdig.Renderers
Imports Markdig.Syntax
Imports Markdig.Syntax.Inlines

''' <summary>Markdig で Markdown を HTML の本文にする（02 §7.5、04 §7）。</summary>
Friend NotInheritable Class MarkdownRenderer

    Private Sub New()
    End Sub

    ''' <summary>CommonMark + GFM（表・タスクリスト・取り消し線・自動リンク・脚注）+ 数式 + Mermaid。</summary>
    Private Shared ReadOnly Pipeline As MarkdownPipeline =
        New MarkdownPipelineBuilder() _
            .UsePipeTables() _
            .UseTaskLists() _
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough) _
            .UseAutoLinks() _
            .UseFootnotes() _
            .UseMathematics() _
            .UseDiagrams() _
            .Build()

    ''' <summary>URL のスキーム（http: など）。1 文字のもの（ドライブ文字の C: など）は含めない。</summary>
    Private Shared ReadOnly SchemePattern As New Regex("^[A-Za-z][A-Za-z0-9+.\-]+:", RegexOptions.CultureInvariant)

    ''' <summary>
    ''' Markdown を HTML の本文に変換する。スタイルとスクリプトはテンプレート（web\template.html）が持つ。
    ''' 画像の URL は、baseDirectory（Markdown ファイルの場所）を基準に、ローカルファイル用の仮想 URL に書き換える（04 §7）。
    ''' </summary>
    Friend Shared Function ToHtml(source As String, baseDirectory As String) As String
        Dim document As MarkdownDocument = Markdig.Markdown.Parse(source, Pipeline)
        ' インラインも含めてたどる（ContainerBlock.Descendants はブロックだけが対象のため、MarkdownObject 用の拡張を呼ぶ）
        For Each link As LinkInline In MarkdownObjectExtensions.Descendants(Of LinkInline)(document)
            If link.IsImage Then link.Url = RewriteImageUrl(link.Url, baseDirectory)
        Next

        Using writer As New StringWriter(CultureInfo.InvariantCulture)
            Dim renderer As New HtmlRenderer(writer)
            Pipeline.Setup(renderer)
            renderer.Render(document)
            writer.Flush()
            Return writer.ToString()
        End Using
    End Function

    ''' <summary>
    ''' 画像の URL をローカルファイル用の仮想 URL に書き換える（04 §7）。
    ''' 対象は、相対パス・ローカルの絶対パス・UNC パス・ホストなしの file: URL。
    ''' それ以外（https:、data:、ホスト付きの file: など）はそのまま返す（読み込むかは CSP と 04 §7.1 で決まる）。
    ''' </summary>
    Private Shared Function RewriteImageUrl(url As String, baseDirectory As String) As String
        If String.IsNullOrEmpty(url) Then Return url

        Dim localPath As String
        If url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) Then
            Dim fileUri As Uri = Nothing
            If Not Uri.TryCreate(url, UriKind.Absolute, fileUri) Then Return url
            ' ホスト付きの file: URL は書き換えない（読み込まない。04 §7.1）
            If Not String.IsNullOrEmpty(fileUri.Host) Then Return url
            localPath = fileUri.LocalPath
        ElseIf SchemePattern.IsMatch(url) Then
            Return url
        Else
            localPath = Uri.UnescapeDataString(url).Replace("/"c, "\"c)
            If Not Path.IsPathRooted(localPath) Then localPath = Path.Combine(baseDirectory, localPath)
        End If
        Return LocalFileServer.ToUrl(Path.GetFullPath(localPath))
    End Function

End Class
