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

    ''' <summary>
    ''' 図のフェンス（<see cref="EditBlock.Fence"/>。02 §7.7 の「図を編集する」、04 §7.4。M4-122）。段落の行と同じく、行の番号と列で持つ（ランに打っても、
    ''' ずれない）。
    ''' </summary>
    Public NotInheritable Class EditFence

        Friend Sub New(fenceChar As Char, fenceLength As Integer, fenceColumn As Integer, contentStarts As IReadOnlyList(Of Integer))
            Me.FenceChar = fenceChar
            Me.FenceLength = fenceLength
            Me.FenceColumn = fenceColumn
            Me.ContentStarts = contentStarts
        End Sub

        ''' <summary>フェンスの文字（<c>`</c> か <c>~</c>）。</summary>
        Public ReadOnly Property FenceChar As Char

        ''' <summary>開きのフェンスの文字の数。</summary>
        Public ReadOnly Property FenceLength As Integer

        ''' <summary>
        ''' 開きの行のフェンスの文字の列（行の始めからの文字数。入れ物の印と開きのフェンスの字下げの後ろ。中身の行の中身の始めの列は、ふつうこれと同じ）。
        ''' </summary>
        Public ReadOnly Property FenceColumn As Integer

        ''' <summary>
        ''' 中身の行（開きの行の次から閉じの行の前まで）ごとの、中身の始めの列（行の始めからの文字数。行頭の <c>&gt;</c>・項目の字下げ・開きのフェンスの字下げの
        ''' 後ろ。空の行は、行の長さを超えることがある）。
        ''' </summary>
        Public ReadOnly Property ContentStarts As IReadOnlyList(Of Integer)

    End Class

End Namespace
