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

    ''' <summary>段落の中の行と次の行の境目の種類（<see cref="EditParagraph.Joints"/>。M4-120）。</summary>
    Public Enum LineJoint
        ''' <summary>段落の直下の改行（行末の 2 つの空白・<c>\</c> の改行を含む）で分かれる。行を消す・足すことができる。</summary>
        Break
        ''' <summary>強調・リンクなどの入れ子の中の改行（つながった境目。行を分けない）。</summary>
        Nested
        ''' <summary>改行の要素がない（行の中のコード・生の HTML・リンクの書き方が行をまたぐ。つながった境目。行を分けない）。</summary>
        Joined
    End Enum

End Namespace
