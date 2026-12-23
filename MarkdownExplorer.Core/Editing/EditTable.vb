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

    ''' <summary>表のソースの行（0 から数える。<see cref="EditBlock.Table"/>）。</summary>
    Public NotInheritable Class EditTable

        Friend Sub New(headerLine As Integer, bodyLines As IReadOnlyList(Of Integer), noWrapMarks As IReadOnlyList(Of IReadOnlyList(Of SourceSpan)),
                       headerCells As IReadOnlyList(Of SourceSpan))
            Me.HeaderLine = headerLine
            Me.BodyLines = bodyLines
            Me.NoWrapMarks = noWrapMarks
            Me.HeaderCells = headerCells
        End Sub

        ''' <summary>見出しの行のセル（構文木の <c>TableCell</c>。行の中の位置の順）のソースの範囲（両端を含む。M4-293）。</summary>
        Friend ReadOnly Property HeaderCells As IReadOnlyList(Of SourceSpan)

        ''' <summary>
        ''' 見出しの行のセル（行の中の位置の順）ごとの、列を折り返さない印（<c>&lt;!-- nowrap --&gt;</c>）のソースの範囲（<see cref="MarkdownConverter.NoWrapMarks"/>。
        ''' 変換が class を付けるのと同じ判定。02 §7.7 の「列を折り返さない」。M4-227）。
        ''' </summary>
        Friend ReadOnly Property NoWrapMarks As IReadOnlyList(Of IReadOnlyList(Of SourceSpan))

        ''' <summary>見出しの行。</summary>
        Public ReadOnly Property HeaderLine As Integer

        ''' <summary>区切りの行（見出しの行の次）。</summary>
        Public ReadOnly Property DelimiterLine As Integer
            Get
                Return HeaderLine + 1
            End Get
        End Property

        ''' <summary>見出しを除く行（表の中の順）。</summary>
        Public ReadOnly Property BodyLines As IReadOnlyList(Of Integer)

    End Class

End Namespace
