Imports System.Net
Imports Markdig
Imports Markdig.Extensions.EmphasisExtras

''' <summary>Markdig で Markdown を HTML の文書にする（02 §7.5、04 §7）。</summary>
Friend NotInheritable Class MarkdownRenderer

    Private Sub New()
    End Sub

    ''' <summary>CommonMark + GFM（表・タスクリスト・取り消し線・自動リンク・脚注）。</summary>
    Private Shared ReadOnly Pipeline As MarkdownPipeline =
        New MarkdownPipelineBuilder() _
            .UsePipeTables() _
            .UseTaskLists() _
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough) _
            .UseAutoLinks() _
            .UseFootnotes() _
            .Build()

    Private Const Css As String =
        "body{font-family:'Segoe UI','Yu Gothic UI',sans-serif;line-height:1.6;margin:2em;max-width:60em}" &
        "table{border-collapse:collapse}th,td{border:1px solid #ccc;padding:.3em .6em}th{background:#f3f3f3}" &
        ".task-list-item{list-style:none}.task-list-item input{margin-right:.4em}" &
        "code{font-family:Consolas,'BIZ UDGothic',monospace;background:#f3f3f3;padding:.1em .3em}" &
        "pre code{display:block;padding:.8em;overflow:auto}"

    ''' <summary>Markdown を HTML の本文に変換し、文書の形にして返す。</summary>
    Friend Shared Function ToHtmlDocument(source As String, title As String) As String
        Dim body As String = Markdig.Markdown.ToHtml(source, Pipeline)
        Return "<!DOCTYPE html><html lang=""ja""><head><meta charset=""utf-8""><title>" &
               WebUtility.HtmlEncode(title) & "</title><style>" & Css & "</style></head><body>" &
               body & "</body></html>"
    End Function

End Class
