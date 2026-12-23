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

    ''' <summary>簡易編集の対象になるブロック（04 §7.4。ページの <c>data-block</c> の番号が <see cref="Index"/>）。</summary>
    Public NotInheritable Class EditBlock

        Friend Sub New(index As Integer, kind As EditBlockKind, startLine As Integer, endLine As Integer)
            Me.Index = index
            Me.Kind = kind
            Me.StartLine = startLine
            Me.EndLine = endLine
            OuterEndLine = endLine
            Parent = -1
            Top = index
            DeleteTarget = index
        End Sub

        Public ReadOnly Property Index As Integer
        Public ReadOnly Property Kind As EditBlockKind

        ''' <summary>ソースの始めの行（0 から）。</summary>
        Public ReadOnly Property StartLine As Integer

        ''' <summary>ソースの終わりの行（0 から。この行を含む。後ろの空行は含めない）。</summary>
        Public ReadOnly Property EndLine As Integer

        ''' <summary>
        ''' ブロックが持つ最後の行（0 から。<see cref="EndLine"/> と違い、後ろの引用の <c>&gt;</c> だけの行を含める。空白だけの行は含めない）。下に段落を
        ''' 足す所（M4。<c>&gt;</c> だけの行を、足した段落の後ろの空の引用にしないため）。
        ''' </summary>
        Public Property OuterEndLine As Integer
            Get
                Return _outerEndLine
            End Get
            Friend Set(value As Integer)
                _outerEndLine = value
            End Set
        End Property
        Private _outerEndLine As Integer

        ''' <summary>閉じの印のないフェンス（コード・図・数式。外側の入れ物がなければ、文書の最後まで続く。M4）か。</summary>
        Public Property OpenEnded As Boolean
            Get
                Return _openEnded
            End Get
            Friend Set(value As Boolean)
                _openEnded = value
            End Set
        End Property
        Private _openEnded As Boolean

        ''' <summary>外側（<see cref="Parent"/>）をたどった、いちばん外側の対象のブロック（文書の直下のブロック。外側がなければ自身。M4）。</summary>
        Public Property Top As Integer
            Get
                Return _top
            End Get
            Friend Set(value As Integer)
                _top = value
            End Set
        End Property
        Private _top As Integer

        ''' <summary>いちばん近い外側の対象のブロック（なければ -1）。</summary>
        Public Property Parent As Integer
            Get
                Return _parent
            End Get
            Friend Set(value As Integer)
                _parent = value
            End Set
        End Property
        Private _parent As Integer

        ''' <summary>削除するときに消すブロック（リストの項目の最初の段落・ただ 1 つの中身なら外側。04 §7.4）。</summary>
        Public Property DeleteTarget As Integer
            Get
                Return _deleteTarget
            End Get
            Friend Set(value As Integer)
                _deleteTarget = value
            End Set
        End Property
        Private _deleteTarget As Integer

        ''' <summary>表の行（表のときだけ。区切りの行が読めない表は Nothing）。</summary>
        Public Property Table As EditTable
            Get
                Return _table
            End Get
            Friend Set(value As EditTable)
                _table = value
            End Set
        End Property
        Private _table As EditTable

        ''' <summary>リストの項目の印とリストの情報（リストの項目のときだけ。M4）。</summary>
        Public Property ListItem As EditListItem
            Get
                Return _listItem
            End Get
            Friend Set(value As EditListItem)
                _listItem = value
            End Set
        End Property
        Private _listItem As EditListItem

        ''' <summary>段落の中の行（段落のときだけ。M4-120）。</summary>
        Public Property Paragraph As EditParagraph
            Get
                Return _paragraph
            End Get
            Friend Set(value As EditParagraph)
                _paragraph = value
            End Set
        End Property
        Private _paragraph As EditParagraph

        ''' <summary>図のフェンス（図のときだけ。中身の行が開きの行から続いていない図は Nothing。M4-122）。</summary>
        Public Property Fence As EditFence
            Get
                Return _fence
            End Get
            Friend Set(value As EditFence)
                _fence = value
            End Set
        End Property
        Private _fence As EditFence

        ''' <summary>種類の名前（「段落」など。メニューの「&lt;種類&gt;を削除」）。</summary>
        Public ReadOnly Property Name As String
            Get
                Return KindName(Kind)
            End Get
        End Property

        ''' <summary>種類の名前。</summary>
        Public Shared Function KindName(kind As EditBlockKind) As String
            Select Case kind
                Case EditBlockKind.Paragraph : Return "段落"
                Case EditBlockKind.Heading : Return "見出し"
                Case EditBlockKind.ListItem : Return "リストの項目"
                Case EditBlockKind.List : Return "リスト"
                Case EditBlockKind.Quote : Return "引用"
                Case EditBlockKind.Alert : Return "アラート"
                Case EditBlockKind.CodeBlock : Return "コードブロック"
                Case EditBlockKind.Diagram : Return "図"
                Case EditBlockKind.Math : Return "数式"
                Case EditBlockKind.Table : Return "表"
                Case EditBlockKind.ThematicBreak : Return "区切り線"
                Case EditBlockKind.Footnote : Return "脚注"
                Case EditBlockKind.FrontMatter : Return "メタ情報"
                Case Else : Return "ブロック"
            End Select
        End Function

    End Class

End Namespace
