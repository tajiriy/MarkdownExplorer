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
    ''' その場で直せる一続きの文字（ラン。04 §7.4。ページの <c>data-run</c> の番号が <see cref="Index"/>）。見えている文字と、そのソースの位置の対応を持つ。
    ''' 打った文字を書き戻すと、<c>EditSession</c> が位置と文字を替える。
    ''' </summary>
    Public NotInheritable Class EditRun

        Friend Sub New(index As Integer, kind As EditRunKind, block As Integer, start As Integer, length As Integer, text As String, offsets As Integer(),
                       inTable As Boolean, inHeading As Boolean, atContentStart As Boolean, atContentEnd As Boolean, atLineStart As Boolean, atLineEnd As Boolean,
                       atCellEnd As Boolean, removeBefore As Integer, removeAfter As Integer, link As EditLink)
            Me.Link = link
            Me.AtCellEnd = atCellEnd
            Me.Index = index
            Me.Kind = kind
            Me.Block = block
            _start = start
            _length = length
            _text = text
            _offsets = offsets
            Me.InTable = inTable
            Me.InHeading = inHeading
            Me.AtContentStart = atContentStart
            Me.AtContentEnd = atContentEnd
            Me.AtLineStart = atLineStart
            Me.AtLineEnd = atLineEnd
            Me.RemoveBefore = removeBefore
            Me.RemoveAfter = removeAfter
        End Sub

        Public ReadOnly Property Index As Integer
        Public ReadOnly Property Kind As EditRunKind

        ''' <summary>含むブロック（<see cref="EditMap.Blocks"/> の番号。表のセルの中なら表）。</summary>
        Public ReadOnly Property Block As Integer

        ''' <summary>ソースの始め（文字の位置）。</summary>
        Public ReadOnly Property Start As Integer
            Get
                Return _start
            End Get
        End Property
        Private _start As Integer

        ''' <summary>ソースの長さ（<c>\</c> を付けた文字は 2 文字）。</summary>
        Public ReadOnly Property Length As Integer
            Get
                Return _length
            End Get
        End Property
        Private _length As Integer

        ''' <summary>見えている文字。</summary>
        Public ReadOnly Property Text As String
            Get
                Return _text
            End Get
        End Property
        Private _text As String

        ''' <summary>見えている文字の位置（0〜<see cref="Text"/> の長さ）から、ソースの位置（<see cref="Start"/> からの差）への対応。</summary>
        Friend ReadOnly Property Offsets As Integer()
            Get
                Return _offsets
            End Get
        End Property
        Private _offsets As Integer()

        ''' <summary>見えている文字の位置 index（0〜長さ）の、ソースの位置。</summary>
        Public Function SourceIndex(index As Integer) As Integer
            Return _start + _offsets(index)
        End Function

        ''' <summary>表のセルの中か。</summary>
        Public ReadOnly Property InTable As Boolean

        ''' <summary>見出しの中か。</summary>
        Public ReadOnly Property InHeading As Boolean

        ''' <summary>
        ''' ブロックの中身の始めにあるか（ブロックの最初の葉か、改行の直後。強調の中の最初の葉も含む）。表のセル・見出しの中身の始めも含む。前の空白は
        ''' 表示されない（パーサが除く）ので、書くときに除く。
        ''' </summary>
        Public ReadOnly Property AtContentStart As Boolean

        ''' <summary>ブロックの中身の終わりにあるか（ブロックの最後の葉か、改行の直前）。後ろの空白は書くときに除く。</summary>
        Public ReadOnly Property AtContentEnd As Boolean

        ''' <summary>
        ''' 表のセルの、見えている中身の終わりにあるか（<see cref="AtContentEnd"/> か、後ろにセルの終わりまで見えない印〔HTML のコメント。列を折り返さない
        ''' <c>&lt;!-- nowrap --&gt;</c> など〕だけがある）。セルの終わりの改行（<c>&lt;br&gt;</c>）は表示されないので、書くときに除く（M4-232）。
        ''' </summary>
        Public ReadOnly Property AtCellEnd As Boolean

        ''' <summary>行の始めにあるか（ブロックの最初の葉か、改行の直後。強調の中の最初の葉も含む。表のセル・ATX の見出しの中は False）。</summary>
        Public ReadOnly Property AtLineStart As Boolean

        ''' <summary>行の終わりにあるか（ブロックの最後の葉か、改行の直前。表のセルの中は False）。</summary>
        Public ReadOnly Property AtLineEnd As Boolean

        ''' <summary>空になったときに一緒に消す、前の記号の文字数（ランだけを包む強調・リンク・コードの区切り）。</summary>
        Public ReadOnly Property RemoveBefore As Integer

        ''' <summary>空になったときに一緒に消す、後ろの記号の文字数。</summary>
        Public ReadOnly Property RemoveAfter As Integer

        ''' <summary>
        ''' ランを含むいちばん内側のリンク（画像・自動リンクを除く。なければ Nothing。M4-230）。ソースの位置は対応を作ったときのもの（ランを書き戻しても
        ''' ずらさない。リンクの操作は、確かめで対応を作り直してから行う）。
        ''' </summary>
        Public ReadOnly Property Link As EditLink

        ''' <summary>書き戻した後の位置・長さ・文字・対応にする（<c>EditSession</c>）。</summary>
        Friend Sub Update(start As Integer, length As Integer, text As String, offsets As Integer())
            _start = start
            _length = length
            _text = text
            _offsets = offsets
        End Sub

        ''' <summary>ソースの始めをずらす（前のランを書き戻したとき）。</summary>
        Friend Sub Shift(delta As Integer)
            _start += delta
        End Sub

    End Class

End Namespace
