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
    ''' 段落の中の行（<see cref="EditBlock.Paragraph"/>。02 §7.7 の「段落の中の行」、04 §7.4。M4-120）。文字の位置ではなく、行の番号と中身の始めの列で
    ''' 持つ（ランに打つと後ろの文字の位置がずれるが、打った文字は改行を含まないので、行の番号と列はずれない）。中身の終わりと終わりの改行の印は、
    ''' 操作するときに今のソースの行の文字から求める。
    ''' </summary>
    Public NotInheritable Class EditParagraph

        Friend Sub New(firstLine As Integer, contentStarts As IReadOnlyList(Of Integer), joints As IReadOnlyList(Of LineJoint))
            Me.FirstLine = firstLine
            Me.ContentStarts = contentStarts
            Me.Joints = joints
        End Sub

        ''' <summary>段落の最初の行（ソースの行。0 から）。段落の行は続いている。</summary>
        Public ReadOnly Property FirstLine As Integer

        ''' <summary>
        ''' 行ごとの中身の始めの列（行の始めからの文字数。行頭の <c>&gt;</c> と空白の後ろ。1 行目は最初の行内の要素の位置で、チェックボックスがあれば、
        ''' その後ろの空白の後ろ）。
        ''' </summary>
        Public ReadOnly Property ContentStarts As IReadOnlyList(Of Integer)

        ''' <summary>行と次の行の境目の種類（行の数より 1 つ少ない）。</summary>
        Public ReadOnly Property Joints As IReadOnlyList(Of LineJoint)

        ''' <summary>行の数。</summary>
        Public ReadOnly Property LineCount As Integer
            Get
                Return ContentStarts.Count
            End Get
        End Property

    End Class

End Namespace
