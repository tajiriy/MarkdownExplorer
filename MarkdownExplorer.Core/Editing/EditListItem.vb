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

    ''' <summary>リストの項目の、印の位置と、属するリストの情報（<see cref="EditBlock.ListItem"/>。項目を足すときに使う。M4）。</summary>
    Public NotInheritable Class EditListItem

        Friend Sub New(ordered As Boolean, bullet As Char, delimiter As Char, loose As Boolean, task As Boolean, markerStart As Integer)
            Me.Ordered = ordered
            Me.Bullet = bullet
            Me.Delimiter = delimiter
            Me.Loose = loose
            Me.Task = task
            Me.MarkerStart = markerStart
        End Sub

        ''' <summary>番号付きのリストか。</summary>
        Public ReadOnly Property Ordered As Boolean

        ''' <summary>箇条書きの印の文字（<c>-</c>・<c>*</c>・<c>+</c>。番号付きのリストでは使わない）。</summary>
        Public ReadOnly Property Bullet As Char

        ''' <summary>番号の後の区切り（<c>.</c>・<c>)</c>。箇条書きでは使わない）。</summary>
        Public ReadOnly Property Delimiter As Char

        ''' <summary>項目の間を空けたリスト（項目の間に空行がある）か。</summary>
        Public ReadOnly Property Loose As Boolean

        ''' <summary>チェックボックスの項目（<c>[ ]</c>・<c>[x]</c> で始まる）か。</summary>
        Public ReadOnly Property Task As Boolean

        ''' <summary>項目の印のソースの位置。</summary>
        Public ReadOnly Property MarkerStart As Integer

    End Class

End Namespace
