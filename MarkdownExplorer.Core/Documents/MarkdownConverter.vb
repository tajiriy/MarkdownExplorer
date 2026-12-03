Imports System.Globalization
Imports System.IO
Imports Markdig
Imports Markdig.Extensions.EmphasisExtras
Imports Markdig.Renderers
Imports Markdig.Syntax

Namespace Documents

    ''' <summary>
    ''' Markdown を HTML の本文にする（02 §7.5、04 §7、M2-09〜）。CommonMark + GFM（表・タスクリスト・取り消し線・自動リンク・脚注）と、
    ''' 絵文字のショートコード（<c>:smile:</c>。顔文字〔<c>:)</c>〕は変換しない。GitHub と同じ。M2-10）。
    ''' 出力は本文だけ（スタイルとスクリプトはテンプレートが持つ）。生の HTML はそのまま出すので、表示の前に必ずサニタイズする（04 §7.1。M2-17）。
    ''' アラート・数式・図・フロントマター・見出し ID・行番号・URL の書き換えは、M2-10a〜M2-16 で足す。どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class MarkdownConverter

        Private Sub New()
        End Sub

        ''' <summary>変換の設定（作るのに時間がかかるので 1 つを使い回す。Markdig の MarkdownPipeline は、作った後は並べて使える）。</summary>
        Private Shared ReadOnly Pipeline As MarkdownPipeline =
            New MarkdownPipelineBuilder() _
                .UsePipeTables() _
                .UseTaskLists() _
                .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough) _
                .UseAutoLinks() _
                .UseFootnotes() _
                .UseEmojiAndSmiley(enableSmileys:=False) _
                .Build()

        ''' <summary>Markdown を構文木にする（URL の書き換えなどで、HTML にする前に手を入れるため）。</summary>
        Public Shared Function Parse(source As String) As MarkdownDocument
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            Return Markdig.Markdown.Parse(source, Pipeline)
        End Function

        ''' <summary>構文木を HTML の本文にする。</summary>
        Public Shared Function Render(document As MarkdownDocument) As String
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            Using writer As New StringWriter(CultureInfo.InvariantCulture)
                Dim renderer As New HtmlRenderer(writer)
                Pipeline.Setup(renderer)
                renderer.Render(document)
                writer.Flush()
                Return writer.ToString()
            End Using
        End Function

        ''' <summary>Markdown を HTML の本文にする（<see cref="Parse"/> と <see cref="Render"/> を続けて行う）。</summary>
        Public Shared Function ToHtml(source As String) As String
            Return Render(Parse(source))
        End Function

    End Class

End Namespace
