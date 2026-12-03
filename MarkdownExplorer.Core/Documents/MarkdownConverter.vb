Imports System.Globalization
Imports System.IO
Imports Markdig
Imports Markdig.Extensions.Alerts
Imports Markdig.Extensions.EmphasisExtras
Imports Markdig.Extensions.Yaml
Imports Markdig.Helpers
Imports Markdig.Renderers
Imports Markdig.Renderers.Html
Imports Markdig.Syntax
Imports Markdig.Syntax.Inlines

Namespace Documents

    ''' <summary>
    ''' Markdown を HTML の本文にする（02 §7.5、04 §7、M2-09〜）。CommonMark + GFM（表・タスクリスト・取り消し線・自動リンク・脚注）と、
    ''' 絵文字のショートコード（<c>:smile:</c>。顔文字〔<c>:)</c>〕は変換しない。GitHub と同じ。M2-10）、GitHub 形式のアラート（M2-10a）、
    ''' 数式（<c>$...$</c>・<c>$$...$$</c> を、テンプレートの KaTeX が描く <c>class="math"</c> の要素にする。インラインは <c>span</c>、別行は <c>div</c> で、
    ''' 中身は <c>\(…\)</c>・<c>\[…\]</c>。M2-11）、<c>```mermaid</c> の図（テンプレートの Mermaid が描く <c>&lt;pre class="mermaid"&gt;</c>。M2-12）、
    ''' 先頭の YAML フロントマター（本文から分け、折りたためるメタ情報〔<c>&lt;details class="front-matter"&gt;</c>〕として出す。M2-13）。
    ''' 出力は本文だけ（スタイルとスクリプトはテンプレートが持つ）。生の HTML はそのまま出すので、表示の前に必ずサニタイズする（04 §7.1。M2-17）。
    ''' 見出し ID・行番号・URL の書き換えは、M2-14〜M2-16 で足す。どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class MarkdownConverter

        Private Sub New()
        End Sub

        ''' <summary>
        ''' GitHub のアラートの種類と題名（大文字・小文字は区別しない。題名は GitHub と同じ英語）。ほかの種類（<c>[!CUSTOM]</c> など）は、GitHub と同じく
        ''' 普通の引用のままにする。
        ''' </summary>
        Private Shared ReadOnly AlertTitles As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"NOTE", "Note"}, {"TIP", "Tip"}, {"IMPORTANT", "Important"}, {"WARNING", "Warning"}, {"CAUTION", "Caution"}}

        ''' <summary>変換の設定（作るのに時間がかかるので 1 つを使い回す。Markdig の MarkdownPipeline は、作った後は並べて使える）。</summary>
        Private Shared ReadOnly Pipeline As MarkdownPipeline =
            New MarkdownPipelineBuilder() _
                .UsePipeTables() _
                .UseTaskLists() _
                .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough) _
                .UseAutoLinks() _
                .UseFootnotes() _
                .UseEmojiAndSmiley(enableSmileys:=False) _
                .UseAlertBlocks(AddressOf RenderAlertTitle) _
                .UseMathematics() _
                .UseDiagrams() _
                .UseYamlFrontMatter() _
                .Build()

        ''' <summary>Markdown を構文木にする（URL の書き換えなどで、HTML にする前に手を入れるため）。</summary>
        Public Shared Function Parse(source As String) As MarkdownDocument
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            Dim document As MarkdownDocument = Markdig.Markdown.Parse(source, Pipeline)
            RestoreUnknownAlerts(document)
            RemoveEmptyFrontMatter(document, source)
            Return document
        End Function

        ''' <summary>構文木を HTML の本文にする。</summary>
        Public Shared Function Render(document As MarkdownDocument) As String
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            Using writer As New StringWriter(CultureInfo.InvariantCulture)
                Dim renderer As New HtmlRenderer(writer)
                Pipeline.Setup(renderer)
                ' 図は Mermaid だけ（02 §7.5）。Markdig の図の拡張が図にする nomnoml は、普通のコードとして出す（描く仕組みを同梱しないため）
                Dim codeRenderer As CodeBlockRenderer = renderer.ObjectRenderers.FindExact(Of CodeBlockRenderer)()
                If codeRenderer IsNot Nothing Then codeRenderer.BlocksAsDiv.Remove("nomnoml")
                ' フロントマターは、Markdig の既定では何も出さないので、折りたためるメタ情報として出す（02 §7.5）
                renderer.ObjectRenderers.ReplaceOrAdd(Of YamlFrontMatterHtmlRenderer)(New FrontMatterRenderer())
                renderer.Render(document)
                writer.Flush()
                Return writer.ToString()
            End Using
        End Function

        ''' <summary>Markdown を HTML の本文にする（<see cref="Parse"/> と <see cref="Render"/> を続けて行う）。</summary>
        Public Shared Function ToHtml(source As String) As String
            Return Render(Parse(source))
        End Function

        ''' <summary>
        ''' 先頭の YAML フロントマターを、折りたためるメタ情報として出す（02 §7.5、M2-13）。中身は YAML のコードとして、エスケープして出す
        ''' （区切りの <c>---</c> は含めない）。閉じた状態で出す。中身が空なら何も出さない。
        ''' </summary>
        Private NotInheritable Class FrontMatterRenderer
            Inherits HtmlObjectRenderer(Of YamlFrontMatterBlock)

            Protected Overrides Sub Write(renderer As HtmlRenderer, obj As YamlFrontMatterBlock)
                ' 中身が空なら何も出さない（GitHub と同じ）
                If obj.Lines.Count = 0 OrElse obj.Lines.ToString().Trim().Length = 0 Then Return
                renderer.EnsureLine()
                renderer.WriteLine("<details class=""front-matter"">")
                renderer.WriteLine("<summary>メタ情報</summary>")
                renderer.Write("<pre><code class=""language-yaml"">")
                renderer.WriteLeafRawLines(obj, True, True)
                renderer.WriteLine("</code></pre>")
                renderer.WriteLine("</details>")
            End Sub

        End Class

        ''' <summary>
        ''' 中身が空のフロントマター（先頭の 2 行がちょうど <c>---</c> と <c>---</c>。Jekyll などで使う）を除く（M2-13）。Markdig はフロントマターに
        ''' せず区切り線 2 本にするが、GitHub と同じく何も出さない。
        ''' </summary>
        Private Shared Sub RemoveEmptyFrontMatter(document As MarkdownDocument, source As String)
            If document.Count < 2 Then Return
            Dim first As ThematicBreakBlock = TryCast(document(0), ThematicBreakBlock)
            Dim second As ThematicBreakBlock = TryCast(document(1), ThematicBreakBlock)
            If first Is Nothing OrElse second Is Nothing OrElse first.Line <> 0 OrElse second.Line <> 1 Then Return
            Dim lines As String() = source.Split({vbLf}, 3, StringSplitOptions.None)
            If lines.Length < 2 OrElse lines(0).TrimEnd() <> "---" OrElse lines(1).TrimEnd() <> "---" Then Return
            document.RemoveAt(1)
            document.RemoveAt(0)
        End Sub

        ''' <summary>
        ''' アラートの題名を、文字だけで出す（Markdig の既定は SVG のアイコンを付けるが、サニタイズの許可リストに <c>svg</c> はないので、アイコンは
        ''' テンプレートの CSS で付ける）。
        ''' </summary>
        Private Shared Sub RenderAlertTitle(renderer As HtmlRenderer, kind As StringSlice)
            Dim title As String = Nothing
            If Not AlertTitles.TryGetValue(kind.ToString(), title) Then Return
            renderer.Write("<p class=""markdown-alert-title"">").Write(title).WriteLine("</p>")
        End Sub

        ''' <summary>
        ''' 知らない種類のアラート（Markdig はどの種類もアラートにする）を、GitHub と同じく普通の引用に戻す（<c>[!CUSTOM]</c> の文字も戻す。
        ''' 利用者の書いた種類の名前を、要素の class にしないため）。
        ''' </summary>
        Private Shared Sub RestoreUnknownAlerts(document As MarkdownDocument)
            For Each alert As AlertBlock In document.Descendants(Of AlertBlock)().ToList()
                Dim kind As String = alert.Kind.ToString()
                If AlertTitles.ContainsKey(kind) Then Continue For
                Dim quote As New QuoteBlock(Nothing) With {.Line = alert.Line, .Column = alert.Column, .Span = alert.Span}
                While alert.Count > 0
                    Dim child As Block = alert(0)
                    alert.RemoveAt(0)
                    quote.Add(child)
                End While
                ' 「[!種類]」の文字を戻す。種類の行から始まる段落（Markdig は種類の文字を除いて残す。種類の行だけなら中身は空）に戻し、
                ' 同じ段落に本文が続くときは改行を挟む。そういう段落がなければ、種類の行の位置に段落を作る
                Dim marker As New LiteralInline("[!" & kind & "]")
                Dim first As ParagraphBlock = If(quote.Count > 0, TryCast(quote(0), ParagraphBlock), Nothing)
                If first IsNot Nothing AndAlso first.Line = alert.Line AndAlso first.Inline IsNot Nothing Then
                    If first.Inline.FirstChild Is Nothing Then
                        first.Inline.AppendChild(marker)
                    Else
                        first.Inline.FirstChild.InsertBefore(marker)
                        marker.InsertAfter(New LineBreakInline())
                    End If
                Else
                    Dim paragraph As New ParagraphBlock() With {.Inline = New ContainerInline(), .Line = alert.Line, .Column = alert.Column}
                    paragraph.Inline.AppendChild(marker)
                    quote.Insert(0, paragraph)
                End If
                Dim parent As ContainerBlock = alert.Parent
                Dim index As Integer = parent.IndexOf(alert)
                parent.RemoveAt(index)
                parent.Insert(index, quote)
            Next
        End Sub

    End Class

End Namespace
