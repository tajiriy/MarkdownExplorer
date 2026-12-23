Imports System.Globalization
Imports System.Text
Imports Markdig.Extensions.Alerts
Imports Markdig.Extensions.Emoji
Imports Markdig.Extensions.Footnotes
Imports Markdig.Extensions.Mathematics
Imports Markdig.Extensions.Tables
Imports Markdig.Extensions.TaskLists
Imports Markdig.Extensions.Yaml
Imports Markdig.Helpers
Imports Markdig.Renderers.Html
Imports Markdig.Syntax
Imports Markdig.Syntax.Inlines
Imports MarkdownExplorer.Core.Documents

Namespace Editing

    ''' <summary>簡易編集のブロックの種類（02 §7.7 の「&lt;種類&gt;を削除」）。</summary>
    Public Enum EditBlockKind
        Paragraph
        Heading
        ListItem
        List
        Quote
        Alert
        CodeBlock
        Diagram
        Math
        Table
        ThematicBreak
        Footnote
        FrontMatter
        Other
    End Enum

End Namespace
