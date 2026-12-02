Imports Markdig
Imports Markdig.Extensions.EmphasisExtras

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

    ''' <summary>Markdown を HTML の本文に変換する。スタイルとスクリプトはテンプレート（web\template.html）が持つ。</summary>
    Friend Shared Function ToHtml(source As String) As String
        Return Markdig.Markdown.ToHtml(source, Pipeline)
    End Function

End Class
