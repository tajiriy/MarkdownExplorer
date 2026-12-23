Imports System.Globalization
Imports System.IO
Imports System.Text
Imports Markdig
Imports Markdig.Extensions.Alerts
Imports Markdig.Extensions.EmphasisExtras
Imports Markdig.Extensions.Tables
Imports Markdig.Extensions.Yaml
Imports Markdig.Helpers
Imports Markdig.Renderers
Imports Markdig.Renderers.Html
Imports Markdig.Renderers.Html.Inlines
Imports Markdig.Syntax
Imports Markdig.Syntax.Inlines

Namespace Documents

    ''' <summary>
    ''' Markdown を HTML の本文にする（02 §7.5、04 §7、M2-09〜）。CommonMark + GFM（表・タスクリスト・取り消し線・自動リンク・脚注）と、
    ''' 絵文字のショートコード（<c>:smile:</c>。顔文字〔<c>:)</c>〕は変換しない。GitHub と同じ。M2-10）、GitHub 形式のアラート（M2-10a）、
    ''' 数式（<c>$...$</c>・<c>$$...$$</c> を、テンプレートの KaTeX が描く <c>class="math"</c> の要素にする。インラインは <c>span</c>、別行は <c>div</c> で、
    ''' 中身は <c>\(…\)</c>・<c>\[…\]</c>。M2-11）、<c>```mermaid</c> の図（テンプレートの Mermaid が描く <c>&lt;pre class="mermaid"&gt;</c>。M2-12）、
    ''' 先頭の YAML フロントマター（本文から分け、折りたためるメタ情報〔<c>&lt;details class="front-matter"&gt;</c>〕として出す。M2-13）、
    ''' GitHub 互換の見出し ID（github-slugger と同じ規則。接頭辞 <see cref="IdPrefix"/> を付ける。M2-14）、ブロックのソースの行番号
    ''' （<c>data-line</c>。1 から数える。M2-15）。
    ''' 出力は本文だけ（スタイルとスクリプトはテンプレートが持つ）。生の HTML はそのまま出すので、表示の前に必ずサニタイズする（04 §7.1。M2-17）。
    ''' リンク・画像の URL の書き換え（M2-16）は、文書のパスを渡す <see cref="ToHtml(String, String, Boolean)"/> で行う。どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class MarkdownConverter

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 本文の <c>id</c> に付ける接頭辞（04 §7.1。GitHub と同じ）。テンプレートの要素の <c>id</c>（<c>toc</c>・<c>content</c> など）とぶつからないように、
        ''' また <c>window.名前</c> で要素を引くコードを本文の要素で差し替えられないようにする。<c>#見出し</c> へのリンクは、テンプレートのスクリプトが
        ''' 接頭辞付きの <c>id</c> に読み替える。見出しには変換で付け、ほかの <c>id</c>（脚注・生の HTML）にはサニタイズ（M2-17）で付ける。
        ''' </summary>
        Public Const IdPrefix As String = "user-content-"

        ''' <summary>
        ''' GitHub のアラートの種類と題名（大文字・小文字は区別しない。題名は GitHub と同じ英語）。ほかの種類（<c>[!CUSTOM]</c> など）は、GitHub と同じく
        ''' 普通の引用のままにする。
        ''' </summary>
        Private Shared ReadOnly AlertTitles As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"NOTE", "Note"}, {"TIP", "Tip"}, {"IMPORTANT", "Important"}, {"WARNING", "Warning"}, {"CAUTION", "Caution"}}

        ''' <summary>変換の設定（作るのに時間がかかるので 1 つを使い回す。Markdig の MarkdownPipeline は、作った後は並べて使える）。</summary>
        Private Shared ReadOnly Pipeline As MarkdownPipeline = NewBuilder().Build()

        ''' <summary>
        ''' 簡易編集の変換の設定（02 §7.7、04 §7.4。M4-49）。<see cref="Pipeline"/> と同じ拡張に、行の中の要素にもソースの位置（<c>Span</c>）を付ける
        ''' <c>UsePreciseSourceLocation</c> を足したもの（構文木の形は同じ）。
        ''' </summary>
        Private Shared ReadOnly EditPipeline As MarkdownPipeline = NewBuilder().UsePreciseSourceLocation().Build()

        ''' <summary>拡張の並び（ふつうの変換と簡易編集の変換で同じにするため、1 か所に書く）。</summary>
        Private Shared Function NewBuilder() As MarkdownPipelineBuilder
            Return New MarkdownPipelineBuilder() _
                .UsePipeTables() _
                .UseTaskLists() _
                .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough) _
                .UseAutoLinks() _
                .UseFootnotes() _
                .UseEmojiAndSmiley(enableSmileys:=False) _
                .UseAlertBlocks(AddressOf RenderAlertTitle) _
                .UseMathematics() _
                .UseDiagrams() _
                .UseYamlFrontMatter()
        End Function

        ''' <summary>Markdown を構文木にする（URL の書き換えなどで、HTML にする前に手を入れるため）。</summary>
        ''' <exception cref="DocumentTooComplexException">入れ子が深すぎる（Markdig の上限）。</exception>
        Public Shared Function Parse(source As String) As MarkdownDocument
            Return Parse(source, forEditing:=False)
        End Function

        ''' <summary>
        ''' Markdown を構文木にする。forEditing が True なら、行の中の要素にもソースの位置を付ける（簡易編集。<see cref="EditPipeline"/>。M4-49）。
        ''' </summary>
        ''' <exception cref="DocumentTooComplexException">入れ子が深すぎる（Markdig の上限）。</exception>
        Public Shared Function Parse(source As String, forEditing As Boolean) As MarkdownDocument
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            Try
                Dim document As MarkdownDocument
                Try
                    document = Markdig.Markdown.Parse(source, If(forEditing, EditPipeline, Pipeline))
                Catch ex As ArgumentException
                    ' Markdig は、入れ子が深すぎる入力を ArgumentException で拒む（引数の Nothing は上で除いている）
                    Throw New DocumentTooComplexException("Markdown の入れ子が深すぎるので、表示できません。", ex)
                End Try
                RestoreUnknownAlerts(document)
                RemoveEmptyFrontMatter(document, source)
                AssignHeadingIds(document)
                AddSourceLines(document)
                MarkNoWrapColumns(document)
                Return document
            Catch ex As Exception When IsConversionFailure(ex)
                Throw ClassifyFailure(ex)
            End Try
        End Function

        ''' <summary>
        ''' 変換の中の例外を、分類し直す対象か（<see cref="DocumentTooComplexException"/>・取り消し・メモリ不足・<see cref="DocumentConversionException"/> は、そのまま通す）。
        ''' </summary>
        Private Shared Function IsConversionFailure(ex As Exception) As Boolean
            Return Not (TypeOf ex Is DocumentTooComplexException OrElse TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is OutOfMemoryException OrElse
                        TypeOf ex Is DocumentConversionException)
        End Function

        ''' <summary>
        ''' 変換の中の想定外の例外を、変換の失敗として包む（B-MD-04）。深さの上限（スタックの余りが足りない）は <see cref="DocumentTooComplexException"/>。
        ''' ほかは <see cref="DocumentConversionException"/>（呼び出し側が、ファイルを読めなかった失敗〔<c>ArgumentException</c> など〕と取り違えず、スタックを記録できる）。
        ''' </summary>
        Private Shared Function ClassifyFailure(ex As Exception) As Exception
            If TypeOf ex Is InsufficientExecutionStackException Then Return New DocumentTooComplexException("入れ子が深すぎるので、表示できません。", ex)
            Return New DocumentConversionException("Markdown を変換できませんでした（" & ex.GetType().Name & "）。", ex)
        End Function

        ''' <summary>描いた HTML の開いたタグの入れ子の深さの上限（サニタイズ〔AngleSharp〕・ページの描画に、深すぎるものを渡さない。B-MD-03）。</summary>
        Public Const MaxHtmlDepth As Integer = 512

        ''' <summary>
        ''' 折り返さない列のセルに付ける class（02 §7.5。見出しのセルの <c>&lt;!-- nowrap --&gt;</c>。07 §1 の 439。M4-226）。<c>app.css</c> が
        ''' <c>white-space: nowrap</c> にする。
        ''' </summary>
        Public Const NoWrapCellClass As String = "cell-nowrap"

        ''' <summary>列を折り返さない印（<c>&lt;!--</c> と <c>--&gt;</c> の間が空白と <c>nowrap</c> だけ。大文字・小文字は問わない）。</summary>
        Private Shared ReadOnly NoWrapComment As New RegularExpressions.Regex("^<!--\s*nowrap\s*-->$",
            RegularExpressions.RegexOptions.IgnoreCase Or RegularExpressions.RegexOptions.CultureInvariant)

        ''' <summary>
        ''' 表の見出しの行のセル（行の中の位置の順。Markdig のパイプテーブルは <c>TableCell.ColumnIndex</c> を付けない）ごとに、セルの中の列を折り返さない
        ''' 印（行内の生の HTML のコメント）を返す（04 §7。M4-226）。見出しの行がなければ空。コードの中・<c>\&lt;</c> で書いたものは、生の HTML ではない
        ''' ので入らない。
        ''' </summary>
        Friend Shared Function NoWrapMarks(table As Table) As List(Of List(Of HtmlInline))
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            Dim result As New List(Of List(Of HtmlInline))()
            Dim header As TableRow = TryCast(table.FirstOrDefault(), TableRow)
            If header Is Nothing OrElse Not header.IsHeader Then Return result
            For Each cell As TableCell In header.OfType(Of TableCell)()
                Dim marks As New List(Of HtmlInline)()
                For Each leaf As LeafBlock In cell.Descendants(Of LeafBlock)()
                    If leaf.Inline Is Nothing Then Continue For
                    For Each html As HtmlInline In leaf.Inline.Descendants(Of HtmlInline)()
                        If html.Tag IsNot Nothing AndAlso NoWrapComment.IsMatch(html.Tag) Then marks.Add(html)
                    Next
                Next
                result.Add(marks)
            Next
            Return result
        End Function

        ''' <summary>
        ''' 見出しのセルに列を折り返さない印のある列の、すべての行のセルに <see cref="NoWrapCellClass"/> を付ける（02 §7.5。M4-226）。Markdig の表の
        ''' 描き手は、セルの属性をそのまま書く。
        ''' </summary>
        Private Shared Sub MarkNoWrapColumns(document As MarkdownDocument)
            For Each table As Table In document.Descendants(Of Table)()
                Dim marks As List(Of List(Of HtmlInline)) = NoWrapMarks(table)
                If Not marks.Any(Function(column) column.Count > 0) Then Continue For
                For Each row As TableRow In table.OfType(Of TableRow)()
                    Dim column As Integer = 0
                    For Each cell As TableCell In row.OfType(Of TableCell)()
                        If column < marks.Count AndAlso marks(column).Count > 0 Then cell.GetAttributes().AddClass(NoWrapCellClass)
                        column += 1
                    Next
                Next
            Next
        End Sub

        ''' <summary>
        ''' 構文木を HTML の本文にする。hardLineBreaks が True なら、ただの改行（ソフト改行）も改行（<c>&lt;br /&gt;</c>）にする（設定の「改行をそのまま
        ''' 改行」。02 §7.5、M2-18）。False なら CommonMark 準拠。
        ''' </summary>
        Public Shared Function Render(document As MarkdownDocument, Optional hardLineBreaks As Boolean = False) As String
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            Using writer As New StringWriter(CultureInfo.InvariantCulture)
                Dim renderer As HtmlRenderer = CreateRenderer(writer, hardLineBreaks, Nothing)
                renderer.Render(document)
                writer.Flush()
                Return writer.ToString()
            End Using
        End Function

        ''' <summary>HTML を書く部品を、この変換の設定で作る（<see cref="Render"/>・<see cref="RenderChunks"/> で共通）。</summary>
        Private Shared Function CreateRenderer(writer As TextWriter, hardLineBreaks As Boolean, customize As Action(Of HtmlRenderer)) As HtmlRenderer
            Dim renderer As New HtmlRenderer(writer)
            Pipeline.Setup(renderer)
            Dim lineBreaks As LineBreakInlineRenderer = renderer.ObjectRenderers.FindExact(Of LineBreakInlineRenderer)()
            If lineBreaks IsNot Nothing Then lineBreaks.RenderAsHardlineBreak = hardLineBreaks
            ' 図は Mermaid だけ（02 §7.5）。Markdig の図の拡張が図にする nomnoml は、普通のコードとして出す（描く仕組みを同梱しないため）
            Dim codeRenderer As CodeBlockRenderer = renderer.ObjectRenderers.FindExact(Of CodeBlockRenderer)()
            If codeRenderer IsNot Nothing Then codeRenderer.BlocksAsDiv.Remove("nomnoml")
            ' フロントマターは、Markdig の既定では何も出さないので、折りたためるメタ情報として出す（02 §7.5）
            renderer.ObjectRenderers.ReplaceOrAdd(Of YamlFrontMatterHtmlRenderer)(New FrontMatterRenderer())
            ' 簡易編集の描き方（ランを包む。M4-49a）
            If customize IsNot Nothing Then customize(renderer)
            Return renderer
        End Function

        ''' <summary>サニタイズをまとめて行うトップレベルのブロックの数（<see cref="RenderChunks"/> の既定）。</summary>
        Public Const BlocksPerChunk As Integer = 500

        ''' <summary>
        ''' 構文木を、トップレベルのブロックのまとまりごとの HTML にする（M2-39）。つなげると <see cref="Render"/> と同じになる。サニタイズ（AngleSharp）の時間は、
        ''' 兄弟の要素の数の 2 乗で増える（AngleSharp の NextSibling が兄弟の一覧を頭から探すため。2 万の見出しのある 2MB の文書で 8 秒かかった）ので、
        ''' まとまりごとにサニタイズしてつなぐために使う。区切るのは、blocksPerChunk 個を超えたところで、生の HTML のブロックで開いたタグが閉じきっている
        ''' 所だけ（<c>&lt;details&gt;</c> を開いて、後のブロックで閉じる文書などを、途中で分けない）。
        ''' </summary>
        Public Shared Function RenderChunks(document As MarkdownDocument, Optional hardLineBreaks As Boolean = False,
                                            Optional blocksPerChunk As Integer = BlocksPerChunk) As List(Of String)
            Return RenderChunks(document, hardLineBreaks, blocksPerChunk, Nothing)
        End Function

        ''' <summary><see cref="RenderChunks(MarkdownDocument, Boolean, Integer)"/> の、描き方を足せるもの（customize。簡易編集。M4-49a）。</summary>
        Friend Shared Function RenderChunks(document As MarkdownDocument, hardLineBreaks As Boolean, blocksPerChunk As Integer,
                                            customize As Action(Of HtmlRenderer)) As List(Of String)
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            If blocksPerChunk < 1 Then Throw New ArgumentOutOfRangeException(NameOf(blocksPerChunk))
            Dim chunks As New List(Of String)()
            Using writer As New StringWriter(CultureInfo.InvariantCulture)
                Dim renderer As HtmlRenderer = CreateRenderer(writer, hardLineBreaks, customize)
                Dim output As StringBuilder = writer.GetStringBuilder()
                Dim start As Integer = 0
                Dim blocks As Integer = 0
                Dim openTags As Integer = 0
                For Each block As Block In document
                    renderer.Write(block)
                    blocks += 1
                    Dim html As HtmlBlock = TryCast(block, HtmlBlock)
                    If html IsNot Nothing Then openTags = Math.Max(0, openTags + RawHtmlTags.Scan(html.Lines.ToString()).Balance)
                    If blocks >= blocksPerChunk AndAlso openTags = 0 Then
                        writer.Flush()
                        chunks.Add(output.ToString(start, output.Length - start))
                        start = output.Length
                        blocks = 0
                    End If
                Next
                writer.Flush()
                If output.Length > start OrElse chunks.Count = 0 Then chunks.Add(output.ToString(start, output.Length - start))
            End Using
            Return chunks
        End Function

        ''' <summary>Markdown を HTML の本文にする（<see cref="Parse"/> と <see cref="Render"/> を続けて行う。リンク・画像の URL は書き換えない）。</summary>
        Public Shared Function ToHtml(source As String) As String
            Return Render(Parse(source))
        End Function

        ''' <summary>
        ''' 表示する Markdown を HTML の本文にする。リンク・画像のローカルのパスを、documentPath（Markdown ファイルのパス）を基準にローカルファイルの
        ''' 仮想 URL に書き換えてから描く（<see cref="UrlRewriter"/>。M2-16）。
        ''' </summary>
        Public Shared Function ToHtml(source As String, documentPath As String, Optional hardLineBreaks As Boolean = False) As String
            Dim document As MarkdownDocument = Parse(source)
            UrlRewriter.Rewrite(document, documentPath)
            Return Render(document, hardLineBreaks)
        End Function

        ''' <summary>
        ''' 表示する Markdown を、表示してよい HTML の本文にする（変換 → URL の書き換え → サニタイズ。04 §7 の流れ）。allowExternalImages は外部の画像
        ''' （<c>https:</c>）を読み込むか、hardLineBreaks は改行をそのまま改行にするか（どちらも設定）。プレビュー・ビューワはこれを使う。
        ''' </summary>
        Public Shared Function ToSafeHtml(source As String, documentPath As String, allowExternalImages As Boolean, Optional hardLineBreaks As Boolean = False,
                                          Optional cancellation As Threading.CancellationToken = Nothing) As String
            Return ToSafeDocument(source, documentPath, allowExternalImages, hardLineBreaks, cancellation).Html
        End Function

        ''' <summary>
        ''' <see cref="ToSafeHtml"/> と同じく表示してよい HTML の本文にし、目次（<see cref="Outline"/>。H1〜H4）も一緒に返す（ビューワ。M2-41。構文木を 1 回だけ作る）。
        ''' </summary>
        Public Shared Function ToSafeDocument(source As String, documentPath As String, allowExternalImages As Boolean, Optional hardLineBreaks As Boolean = False,
                                              Optional cancellation As Threading.CancellationToken = Nothing) As SafeDocument
            Dim document As MarkdownDocument = Parse(source)
            Try
                Return New SafeDocument(SanitizeDocument(document, documentPath, allowExternalImages, hardLineBreaks, Nothing, cancellation), Outline(document))
            Catch ex As Exception When IsConversionFailure(ex)
                Throw ClassifyFailure(ex)
            End Try
        End Function

        ''' <summary>
        ''' 構文木の URL を書き換え、まとまりごとに描いてサニタイズする（<see cref="ToSafeHtml"/>・<see cref="ToSafeDocument"/>。簡易編集は customize で
        ''' 描き方を足す。M4-49a）。
        ''' </summary>
        Friend Shared Function SanitizeDocument(document As MarkdownDocument, documentPath As String, allowExternalImages As Boolean, hardLineBreaks As Boolean,
                                                customize As Action(Of HtmlRenderer), Optional cancellation As Threading.CancellationToken = Nothing,
                                                Optional editToken As String = Nothing) As String
            Try
                Return SanitizeChunks(document, documentPath, allowExternalImages, hardLineBreaks, customize, cancellation, editToken)
            Catch ex As Exception When IsConversionFailure(ex)
                Throw ClassifyFailure(ex)
            End Try
        End Function

        Private Shared Function SanitizeChunks(document As MarkdownDocument, documentPath As String, allowExternalImages As Boolean, hardLineBreaks As Boolean,
                                               customize As Action(Of HtmlRenderer), cancellation As Threading.CancellationToken, editToken As String) As String
            UrlRewriter.Rewrite(document, documentPath)
            Dim lineMark As String = MarkSourceLines(document)
            ' トップレベルのブロックのまとまりごとにサニタイズしてつなぐ（大きい文書で、サニタイズの時間が 2 乗で増えないように。M2-39）。サニタイズした
            ' 断片は、それぞれ閉じた HTML なので、つないでも、前の断片が後の断片の解釈を変えることはない
            Dim chunks As List(Of String) = RenderChunks(document, hardLineBreaks, BlocksPerChunk, customize)
            ' 開いたタグが深すぎるものは、サニタイズ（AngleSharp）に渡さない（10 万段の <div> など。B-MD-03）
            For Each chunk As String In chunks
                cancellation.ThrowIfCancellationRequested()
                If RawHtmlTags.Scan(chunk).MaxDepth > MaxHtmlDepth Then Throw New DocumentTooComplexException("HTML の入れ子が深すぎるので、表示できません。", Nothing)
            Next
            If chunks.Count = 1 Then Return ContentSanitizer.Sanitize(chunks(0), documentPath, allowExternalImages, lineMark, editToken)
            Dim builder As New StringBuilder()
            For Each chunk As String In chunks
                ' まとまりごとに取り消しを見る（大きい文書の変換を、表示対象が替わったときに止める。B-MD-02）
                cancellation.ThrowIfCancellationRequested()
                builder.Append(ContentSanitizer.Sanitize(chunk, documentPath, allowExternalImages, lineMark, editToken))
            Next
            Return builder.ToString()
        End Function

        ''' <summary>
        ''' 空打ちの見本（M2-19a）。変換・書き換え・サニタイズの主な経路（フロントマター・見出し・強調・リンク・絵文字・表・タスクリスト・アラート・数式・図・
        ''' コード・脚注・生の HTML）を通る小さな文書。
        ''' </summary>
        Public Shared ReadOnly WarmUpSample As String = String.Join(vbLf, {
            "---",
            "title: 見本",
            "---",
            "# 見出し",
            "",
            "本文の **強調** と *斜体* と ~~取り消し~~ と `code` と [リンク](other.md#見出し) と https://example.com/ と :smile: と脚注[^1]。",
            "",
            "| 名前 | 数 |",
            "|:--|--:|",
            "| りんご | 3 |",
            "",
            "- [x] 済み",
            "- [ ] まだ",
            "",
            "> [!NOTE]",
            "> メモ",
            "",
            "式 $a^2 + b^2 = c^2$",
            "",
            "$$",
            "x = \frac{1}{2}",
            "$$",
            "",
            "```mermaid",
            "flowchart LR",
            "  A --> B",
            "```",
            "",
            "```vb",
            "Dim a As Integer = 1",
            "```",
            "",
            "<details><summary>折りたたみ</summary><p style=""text-align: center"">中身</p></details>",
            "",
            "[^1]: 脚注の本文"})

        ''' <summary>
        ''' 見本の文書を変換して捨てる（M2-19a）。起動後の最初の変換は JIT のために遅い（技術検証 T1 の M0-08。100KB の初回で約 200ms。2 回目からは数 ms）ので、
        ''' 起動後のアイドルのときに、作業のスレッドで呼んでおく（UI スレッドからは呼ばない）。
        ''' </summary>
        Public Shared Sub WarmUp()
            ToSafeHtml(WarmUpSample, Nothing, allowExternalImages:=False)
        End Sub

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
                ' 簡易編集のブロックの目印（編集用の変換で付けたときだけ。M4-49a）
                Dim block As String = BlockMark(obj)
                If block Is Nothing Then
                    renderer.WriteLine("<details class=""front-matter"">")
                Else
                    renderer.Write("<details class=""front-matter"" " & BlockAttribute & "=""").WriteEscape(block).WriteLine(""">")
                End If
                renderer.WriteLine("<summary>メタ情報</summary>")
                renderer.Write("<pre><code class=""language-yaml"">")
                renderer.WriteLeafRawLines(obj, True, True)
                renderer.WriteLine("</code></pre>")
                renderer.WriteLine("</details>")
            End Sub

            ''' <summary>ブロックに付けた簡易編集の目印（<c>data-block</c>。なければ Nothing）。</summary>
            Private Shared Function BlockMark(obj As YamlFrontMatterBlock) As String
                Dim attributes As HtmlAttributes = obj.TryGetAttributes()
                If attributes Is Nothing OrElse attributes.Properties Is Nothing Then Return Nothing
                For Each pair As KeyValuePair(Of String, String) In attributes.Properties
                    If pair.Key = BlockAttribute Then Return pair.Value
                Next
                Return Nothing
            End Function

        End Class

        ''' <summary>構文木に、変換ごとの行の印を覚えておくキー（同じ構文木を 2 度通しても、印を二重に付けない）。</summary>
        Private Shared ReadOnly LineMarkKey As New Object()

        ''' <summary>
        ''' 構文木のブロックの <c>data-line</c> の値を「印:行」にする（M4-287。S-14）。印は変換ごとの乱数（16 バイトの 16 進）。文書の生の HTML の
        ''' <c>data-line</c> は印を知らないので、サニタイズが解析した DOM の上で、印のないものを除ける（<see cref="ContentSanitizer"/>。印のあるものは、
        ''' 印を外して行だけにする）。サニタイズしない道（<see cref="Render"/>・<see cref="ToHtml(String)"/>）の出力は変えない。印を返す。
        ''' </summary>
        Private Shared Function MarkSourceLines(document As MarkdownDocument) As String
            Dim mark As String = TryCast(document.GetData(LineMarkKey), String)
            If mark Is Nothing Then
                Dim bytes(15) As Byte
                Using generator As Security.Cryptography.RandomNumberGenerator = Security.Cryptography.RandomNumberGenerator.Create()
                    generator.GetBytes(bytes)
                End Using
                Dim text As New StringBuilder(32)
                For Each value As Byte In bytes
                    text.Append(value.ToString("x2", CultureInfo.InvariantCulture))
                Next
                mark = text.ToString()
                document.SetData(LineMarkKey, mark)
            End If
            Dim prefix As String = mark & ":"
            For Each block As Block In document.Descendants(Of Block)()
                Dim attributes As HtmlAttributes = block.TryGetAttributes()
                If attributes Is Nothing OrElse attributes.Properties Is Nothing Then Continue For
                For index As Integer = 0 To attributes.Properties.Count - 1
                    Dim pair As KeyValuePair(Of String, String) = attributes.Properties(index)
                    If pair.Key = SourceLineAttribute AndAlso Not pair.Value.StartsWith(prefix, StringComparison.Ordinal) Then
                        attributes.Properties(index) = New KeyValuePair(Of String, String)(pair.Key, prefix & pair.Value)
                    End If
                Next
            Next
            Return mark
        End Function

        ''' <summary>簡易編集のブロックの目印の属性の名前（04 §7.4。M4-49）。</summary>
        Public Const BlockAttribute As String = "data-block"

        ''' <summary>簡易編集のランの目印の属性の名前（04 §7.4。M4-49）。</summary>
        Public Const RunAttribute As String = "data-run"

        ''' <summary>簡易編集の段落の中の行の目印の属性の名前（04 §7.4。M4-120）。</summary>
        Public Const BreakAttribute As String = "data-break"

        ''' <summary>ソースの行番号の属性の名前（04 §7。§7.1 の許可リストにある）。</summary>
        Public Const SourceLineAttribute As String = "data-line"

        ''' <summary>
        ''' ブロック要素に、ソースの行番号（1 から数える。外部エディタの行と同じ）を付ける（04 §7、M2-15）。外部エディタを「表示中の位置の行」で開く
        ''' 機能と、本文検索の一致位置へのスクロールに使う。構文木のすべてのブロックに付ける（属性を出さないもの〔生の HTML、詰めたリストの中の段落など〕
        ''' では出ない。そのときは外側の要素〔リストの項目など〕の行番号を使う）。
        ''' </summary>
        Private Shared Sub AddSourceLines(document As MarkdownDocument)
            For Each block As Block In document.Descendants(Of Block)()
                block.GetAttributes().AddPropertyIfNotExist(SourceLineAttribute, (block.Line + 1).ToString(CultureInfo.InvariantCulture))
            Next
        End Sub

        ''' <summary>構文木の見出しに付ける、見出しの文字のキー（<see cref="AssignHeadingIds"/> が付け、<see cref="Outline"/> が読む。M2-41）。</summary>
        Private Shared ReadOnly HeadingTextKey As New Object()

        ''' <summary>
        ''' 文書の目次（02 §7.2 の目次パネル。M2-41）。maxLevel までの見出しを、文書の順に返す（引用・リストの中の見出しも含む）。見出しの文字は、HTML の
        ''' タグ・エスケープのない文字（前後の空白は除く）、ID は本文の見出しの <c>id</c>（接頭辞付き）、行はソースの行（1 から）。<see cref="Parse"/> の結果に使う。
        ''' </summary>
        Public Shared Function Outline(document As MarkdownDocument, Optional maxLevel As Integer = 4) As List(Of OutlineItem)
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            Dim items As New List(Of OutlineItem)()
            For Each heading As HeadingBlock In document.Descendants(Of HeadingBlock)()
                If heading.Level > maxLevel Then Continue For
                Dim text As String = If(TryCast(heading.GetData(HeadingTextKey), String), "").Trim()
                items.Add(New OutlineItem(heading.Level, text, heading.GetAttributes().Id, heading.Line + 1))
            Next
            Return items
        End Function

        ''' <summary>
        ''' 見出しに ID を付ける（M2-14）。GitHub（github-slugger）と同じく、見出しの文字から <see cref="Slugify"/> で作り、文書の中で重複したら
        ''' <c>-1</c>・<c>-2</c>…を付ける（作った結果が既にあれば、番号を進める）。接頭辞 <see cref="IdPrefix"/> を付けるので、<see cref="Parse"/> の後の
        ''' 構文木の見出しの id は接頭辞付き。Markdig の見出し ID の拡張は、結合文字（濁点の結合文字・タイ語の母音記号など）や一部の数字（Ⅻ・①）を
        ''' 落とし、記号だけの見出しを <c>section</c> にするなど GitHub と違うので使わない。
        ''' </summary>
        Private Shared Sub AssignHeadingIds(document As MarkdownDocument)
            Dim occurrences As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
            ' 見出しの文字（HTML のタグ・エスケープなし。絵文字・数式・コードは、その文字）を、文書ごとに 1 つの描き手で取り出す
            Using writer As New StringWriter(CultureInfo.InvariantCulture)
                Dim renderer As New HtmlRenderer(writer) With {.EnableHtmlForBlock = False, .EnableHtmlForInline = False, .EnableHtmlEscape = False}
                Pipeline.Setup(renderer)
                For Each heading As HeadingBlock In document.Descendants(Of HeadingBlock)()
                    writer.GetStringBuilder().Clear()
                    If heading.Inline IsNot Nothing Then renderer.WriteLeafInline(heading)
                    writer.Flush()
                    ' 見出しの文字は、目次にも使う（M2-41）
                    heading.SetData(HeadingTextKey, writer.ToString())
                    Dim original As String = Slugify(writer.ToString())
                    Dim slug As String = original
                    While occurrences.ContainsKey(slug)
                        occurrences(original) += 1
                        slug = original & "-" & occurrences(original).ToString(CultureInfo.InvariantCulture)
                    End While
                    occurrences(slug) = 0
                    heading.GetAttributes().Id = IdPrefix & slug
                Next
            End Using
        End Sub

        ''' <summary>
        ''' github-slugger と同じ規則で、見出しの文字を ID にする: 小文字にし、文字・数字・結合文字・連結の記号（<c>_</c>）・<c>-</c>・半角の空白のほかを除き、
        ''' 半角の空白を <c>-</c> にする（全角の空白・記号・絵文字は除く）。
        ''' </summary>
        Friend Shared Function Slugify(text As String) As String
            Dim lower As String = text.ToLowerInvariant()
            Dim builder As New StringBuilder(lower.Length)
            Dim index As Integer = 0
            While index < lower.Length
                Dim length As Integer = If(Char.IsSurrogatePair(lower, index), 2, 1)
                Dim c As Char = lower(index)
                If c = " "c Then
                    builder.Append("-"c)
                ElseIf c = "-"c OrElse IsSlugCategory(CharUnicodeInfo.GetUnicodeCategory(lower, index)) Then
                    builder.Append(lower, index, length)
                End If
                index += length
            End While
            Return builder.ToString()
        End Function

        Private Shared Function IsSlugCategory(category As UnicodeCategory) As Boolean
            Select Case category
                Case UnicodeCategory.UppercaseLetter, UnicodeCategory.LowercaseLetter, UnicodeCategory.TitlecaseLetter, UnicodeCategory.ModifierLetter,
                     UnicodeCategory.OtherLetter, UnicodeCategory.NonSpacingMark, UnicodeCategory.SpacingCombiningMark, UnicodeCategory.EnclosingMark,
                     UnicodeCategory.DecimalDigitNumber, UnicodeCategory.LetterNumber, UnicodeCategory.OtherNumber, UnicodeCategory.ConnectorPunctuation
                    Return True
                Case Else
                    Return False
            End Select
        End Function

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
