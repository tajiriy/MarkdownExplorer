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

    ''' <summary>段落の中の行と次の行の境目の種類（<see cref="EditParagraph.Joints"/>。M4-120）。</summary>
    Public Enum LineJoint
        ''' <summary>段落の直下の改行（行末の 2 つの空白・<c>\</c> の改行を含む）で分かれる。行を消す・足すことができる。</summary>
        Break
        ''' <summary>強調・リンクなどの入れ子の中の改行（つながった境目。行を分けない）。</summary>
        Nested
        ''' <summary>改行の要素がない（行の中のコード・生の HTML・リンクの書き方が行をまたぐ。つながった境目。行を分けない）。</summary>
        Joined
    End Enum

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

    ''' <summary>ランの種類。</summary>
    Public Enum EditRunKind
        ''' <summary>ふつうの文字（強調・リンクの中を含む）。</summary>
        Text
        ''' <summary>行の中のコードの中身。</summary>
        Code
    End Enum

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

    ''' <summary>
    ''' ランを含むリンク（<c>LinkInline</c>。04 §7.4。M4-230）のソースの範囲と、リンク先。位置はソースの文字の位置で、範囲は始めと終わりの次。
    ''' </summary>
    Public NotInheritable Class EditLink

        Friend Sub New(start As Integer, [end] As Integer, labelStart As Integer, labelEnd As Integer, url As String, titleStart As Integer, titleEnd As Integer,
                       isReference As Boolean)
            Me.Start = start
            Me.End = [end]
            Me.LabelStart = labelStart
            Me.LabelEnd = labelEnd
            Me.Url = url
            Me.TitleStart = titleStart
            Me.TitleEnd = titleEnd
            Me.IsReference = isReference
        End Sub

        ''' <summary>リンクのソースの始め（<c>[</c> の位置。読めなければ -1）。</summary>
        Public ReadOnly Property Start As Integer

        ''' <summary>リンクのソースの終わりの次（<c>)</c> の次）。</summary>
        Public ReadOnly Property [End] As Integer

        ''' <summary>文字の範囲（<c>[</c> と <c>]</c> の間）の始め。参照のリンクなどで読めなければ -1。</summary>
        Public ReadOnly Property LabelStart As Integer

        ''' <summary>文字の範囲の終わりの次（<c>]</c> の位置）。</summary>
        Public ReadOnly Property LabelEnd As Integer

        ''' <summary>リンク先（エスケープを解いたもの。描くときの書き換え〔仮想 URL〕の前に写したもの）。</summary>
        Public ReadOnly Property Url As String

        ''' <summary>題のソース（引用符・括弧を含む）の始め。題がなければ -1。</summary>
        Public ReadOnly Property TitleStart As Integer

        ''' <summary>題のソースの終わりの次。</summary>
        Public ReadOnly Property TitleEnd As Integer

        ''' <summary>参照のリンク（<c>[文字][名前]</c>・<c>[名前]</c>。リンク先は文書の別の所）か。</summary>
        Public ReadOnly Property IsReference As Boolean

        ''' <summary>構文木のリンクから作る（範囲がソースの外なら -1 にする）。</summary>
        Friend Shared Function From(link As LinkInline, source As String) As EditLink
            Dim span As SourceSpan = link.Span
            Dim valid As Func(Of SourceSpan, Boolean) = Function(s) s.Start >= 0 AndAlso s.End >= s.Start AndAlso s.End < source.Length
            Dim start As Integer = If(valid(span), span.Start, -1)
            Dim [end] As Integer = If(valid(span), span.End + 1, -1)
            Dim label As SourceSpan = link.LabelSpan
            Dim labelStart As Integer = If(valid(label), label.Start, -1)
            Dim labelEnd As Integer = If(valid(label), label.End + 1, -1)
            Dim title As SourceSpan = link.TitleSpan
            Dim titleStart As Integer = If(valid(title), title.Start, -1)
            Dim titleEnd As Integer = If(valid(title), title.End + 1, -1)
            Return New EditLink(start, [end], labelStart, labelEnd, If(link.Url, ""), titleStart, titleEnd, link.Reference IsNot Nothing)
        End Function

    End Class

    ''' <summary>
    ''' 簡易編集のブロックとランの対応（04 §7.4。M4-49）。編集用の変換（<see cref="EditRendering"/>）で、構文木のブロックに <c>data-block</c> を付け、
    ''' ランの最初と最後の文字の要素に印を付けて作る。<see cref="Token"/> は描くたびに替える目印（ページからのメッセージは、目印が合うものだけを受ける）。
    ''' </summary>
    Public NotInheritable Class EditMap

        Private Sub New(token As String, blocks As List(Of EditBlock), runs As List(Of EditRun), outline As List(Of OutlineItem), endsOpen As Boolean)
            Me.Token = token
            Me.Blocks = blocks
            Me.Runs = runs
            Me.Outline = outline
            Me.EndsOpen = endsOpen
        End Sub

        Public ReadOnly Property Token As String
        Public ReadOnly Property Blocks As IReadOnlyList(Of EditBlock)
        Public ReadOnly Property Runs As IReadOnlyList(Of EditRun)

        ''' <summary>
        ''' 文書が閉じずに終わるか（文書の直下に、閉じの印のないフェンスか、終わりの印まで続く生の HTML のブロック〔Markdig の種類 1〜5〕で終わりの印の
        ''' ないものがある。どちらも文書の最後まで続く）。文書の最後に足すと、その中身になる（M4）。
        ''' </summary>
        Public ReadOnly Property EndsOpen As Boolean

        ''' <summary>目次（見出しの文字と id。描き直すかの比べに使う）。</summary>
        Public ReadOnly Property Outline As IReadOnlyList(Of OutlineItem)

        ''' <summary>ランの最初の要素に付ける印（値は <c>data-run</c> の値）と、最後の要素に付ける印。</summary>
        Friend Shared ReadOnly RunStartKey As New Object()
        Friend Shared ReadOnly RunEndKey As New Object()
        ''' <summary>表のセルの文字のランの最初の要素に付ける印（描くときに class <c>edit-run-cell</c> を付ける。ページが Shift+Enter で改行させる。M4-228）。</summary>
        Friend Shared ReadOnly RunCellKey As New Object()

        ''' <summary>
        ''' 構文木（<see cref="MarkdownConverter.Parse(String, Boolean)"/> で forEditing を True にしたもの）とソースから対応を作り、構文木に目印を付ける。
        ''' markBreaks なら、段落の各行の中身の始めと段落の中身の終わりに、行の目印（<c>data-break</c>）を差し込む（描くときだけ。ランを作った後に差し込む）。
        ''' </summary>
        Friend Shared Function Build(document As MarkdownDocument, source As String, token As String, Optional markBreaks As Boolean = False) As EditMap
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            Dim lines As New LineIndex(source)
            Dim blocks As New List(Of EditBlock)()
            Dim indexes As New Dictionary(Of Block, Integer)()
            Dim nodes As New List(Of Block)()
            For Each block As Block In document.Descendants(Of Block)()
                If Not IsTarget(block) Then Continue For
                Dim index As Integer = blocks.Count
                indexes(block) = index
                nodes.Add(block)
                ' 始めの行: Line・Span の始め・中身の最初の行のうち、いちばん前（Setext の見出しは Line が下線の行になるため）。終わりの行: Span の終わり・
                ' 中身の最後の行のうち、いちばん後ろ（閉じていないフェンスのコードは、Span が最初の行で止まることがあるため）
                Dim startLine As Integer = Math.Max(0, block.Line)
                If block.Span.Start >= 0 AndAlso block.Span.Start < source.Length Then startLine = Math.Min(startLine, lines.LineOf(block.Span.Start))
                Dim endLine As Integer = If(block.Span.End >= block.Span.Start AndAlso block.Span.End >= 0, lines.LineOf(block.Span.End), startLine)
                Dim leaf As LeafBlock = TryCast(block, LeafBlock)
                If leaf IsNot Nothing AndAlso leaf.Lines.Count > 0 Then
                    startLine = Math.Min(startLine, Math.Max(0, leaf.Lines.Lines(0).Line))
                    endLine = Math.Max(endLine, leaf.Lines.Lines(leaf.Lines.Count - 1).Line)
                End If
                ' 後ろの空行を除く（コードの中の > だけの行は、中身なので除かない）。持つ最後の行は、> だけの行を残す
                Dim rawEnd As Integer = Math.Max(startLine, endLine)
                endLine = lines.TrimBlankEnd(startLine, rawEnd, quoteMarksAreBlank:=Not TypeOf block Is CodeBlock)
                Dim item As New EditBlock(index, KindOf(block), startLine, endLine)
                item.OuterEndLine = Math.Max(endLine, lines.TrimBlankEnd(startLine, rawEnd, quoteMarksAreBlank:=False))
                Dim fenced As FencedCodeBlock = TryCast(block, FencedCodeBlock)
                item.OpenEnded = fenced IsNot Nothing AndAlso fenced.ClosingFencedCharCount = 0
                blocks.Add(item)
                block.GetAttributes().AddPropertyIfNotExist(MarkdownConverter.BlockAttribute, token & ":" & index.ToString(CultureInfo.InvariantCulture))
            Next
            For i As Integer = 0 To nodes.Count - 1
                blocks(i).Parent = NearestTarget(nodes(i).Parent, indexes)
                blocks(i).DeleteTarget = indexes(DeleteTargetOf(nodes(i), indexes))
                Dim table As Table = TryCast(nodes(i), Table)
                If table IsNot Nothing Then blocks(i).Table = TableLines(table, lines)
                Dim listItem As ListItemBlock = TryCast(nodes(i), ListItemBlock)
                Dim list As ListBlock = If(listItem IsNot Nothing, TryCast(listItem.Parent, ListBlock), Nothing)
                If list IsNot Nothing AndAlso listItem.Span.Start >= 0 AndAlso listItem.Span.Start < source.Length Then
                    blocks(i).ListItem = New EditListItem(list.IsOrdered, list.BulletType, list.OrderedDelimiter, list.IsLoose, IsTask(listItem), listItem.Span.Start)
                End If
                Dim paragraph As ParagraphBlock = TryCast(nodes(i), ParagraphBlock)
                If paragraph IsNot Nothing Then blocks(i).Paragraph = ParagraphLines(paragraph, blocks(i), lines)
                Dim diagram As FencedCodeBlock = TryCast(nodes(i), FencedCodeBlock)
                If diagram IsNot Nothing AndAlso blocks(i).Kind = EditBlockKind.Diagram Then blocks(i).Fence = FenceOf(diagram, blocks(i), lines)
            Next
            For Each item As EditBlock In blocks
                Dim top As Integer = item.Index
                While blocks(top).Parent >= 0
                    top = blocks(top).Parent
                End While
                item.Top = top
            Next
            Dim runs As New List(Of EditRun)()
            For Each leaf As LeafBlock In document.Descendants(Of LeafBlock)()
                If leaf.Inline Is Nothing Then Continue For
                If Not (TypeOf leaf Is ParagraphBlock OrElse TypeOf leaf Is HeadingBlock) Then Continue For
                Dim owner As Integer = If(indexes.ContainsKey(leaf), indexes(leaf), NearestTarget(leaf.Parent, indexes))
                AddRuns(leaf, owner, source, token, runs)
            Next
            If markBreaks Then
                For i As Integer = 0 To nodes.Count - 1
                    If blocks(i).Paragraph IsNot Nothing Then MarkBreakPoints(DirectCast(nodes(i), ParagraphBlock), blocks(i), token, lines)
                Next
            End If
            Return New EditMap(token, blocks, runs, MarkdownConverter.Outline(document), EndsOpenOf(document, source))
        End Function

        ''' <summary>図のフェンス（開きのフェンスが開きの行にない・中身の行が開きの行の次から 1 行ずつ続いていなければ Nothing）。</summary>
        Private Shared Function FenceOf(fenced As FencedCodeBlock, item As EditBlock, lines As LineIndex) As EditFence
            ' 開きのフェンスの位置（Span の始めがフェンスの文字）
            Dim openText As String = lines.LineText(item.StartLine)
            Dim column As Integer = fenced.Span.Start - lines.StartOf(item.StartLine)
            If column < 0 OrElse column >= openText.Length OrElse openText(column) <> fenced.FencedChar Then Return Nothing
            Dim starts As New List(Of Integer)()
            For i As Integer = 0 To fenced.Lines.Count - 1
                Dim line As StringLine = fenced.Lines.Lines(i)
                If line.Line <> item.StartLine + 1 + i OrElse line.Line >= lines.Count Then Return Nothing
                starts.Add(Math.Max(0, line.Slice.Start - lines.StartOf(line.Line)))
            Next
            Return New EditFence(fenced.FencedChar, fenced.OpeningFencedCharCount, column, starts)
        End Function

        ''' <summary>文書の直下に、文書の最後まで続くブロック（閉じていないフェンス・終わりの印のない生の HTML）があるか（<see cref="EndsOpen"/>）。</summary>
        Private Shared Function EndsOpenOf(document As MarkdownDocument, source As String) As Boolean
            For Each block As Block In document
                Dim fenced As FencedCodeBlock = TryCast(block, FencedCodeBlock)
                If fenced IsNot Nothing AndAlso fenced.ClosingFencedCharCount = 0 Then Return True
                Dim html As HtmlBlock = TryCast(block, HtmlBlock)
                If html IsNot Nothing AndAlso Not HtmlClosed(html, source) Then Return True
            Next
            Return False
        End Function

        ''' <summary>
        ''' 終わりの印まで続く生の HTML のブロック（種類 1〜5）に、開きの後ろの終わりの印があるか（種類 6・7 は空行で終わるので、いつも True）。
        ''' </summary>
        Private Shared Function HtmlClosed(html As HtmlBlock, source As String) As Boolean
            Dim span As SourceSpan = html.Span
            If span.Start < 0 OrElse span.End < span.Start OrElse span.End >= source.Length Then Return True
            Dim text As String = source.Substring(span.Start, span.End - span.Start + 1)
            Dim open As Integer = text.IndexOf("<"c)
            If open < 0 Then Return True
            Select Case html.Type
                Case HtmlBlockType.ScriptPreOrStyle
                    For Each closing As String In {"</script>", "</pre>", "</style>", "</textarea>"}
                        If text.IndexOf(closing, open + 1, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
                    Next
                    Return False
                Case HtmlBlockType.Comment
                    ' <!--> と <!---> も閉じたコメント（CommonMark）なので、<! の後ろから探す
                    Return text.IndexOf("-->", open + 2, StringComparison.Ordinal) >= 0
                Case HtmlBlockType.ProcessingInstruction
                    ' <?> も閉じた扱い（Markdig・CommonMark）なので、< の後ろから探す
                    Return text.IndexOf("?>", open + 1, StringComparison.Ordinal) >= 0
                Case HtmlBlockType.DocumentType
                    Return text.IndexOf(">"c, open + 2) >= 0
                Case HtmlBlockType.CData
                    Return text.IndexOf("]]>", open + 9, StringComparison.Ordinal) >= 0
                Case Else
                    Return True
            End Select
        End Function

        ''' <summary>
        ''' 段落の中の行（<see cref="EditParagraph"/>）。最初の行は最初の行内の要素の行（段落の始めのリンクの参照の定義は除かれるため）、最後の行はブロックの
        ''' 終わりの行。行内の要素がない段落は Nothing。
        ''' </summary>
        Private Shared Function ParagraphLines(paragraph As ParagraphBlock, block As EditBlock, lines As LineIndex) As EditParagraph
            If paragraph.Inline Is Nothing Then Return Nothing
            Dim first As Inline = FirstPlaced(paragraph.Inline)
            If first Is Nothing Then Return Nothing
            Dim firstLine As Integer = lines.LineOf(first.Span.Start)
            If firstLine > block.EndLine Then Return Nothing
            Dim count As Integer = block.EndLine - firstLine + 1
            Dim starts As New List(Of Integer)()
            ' 1 行目: 最初の行内の要素の位置（チェックボックスなら、その後ろの空白の後ろ）
            Dim start As Integer = first.Span.Start
            If TypeOf first Is TaskList Then
                Dim text As String = lines.LineText(firstLine)
                start = first.Span.End + 1 - lines.StartOf(firstLine)
                While start < text.Length AndAlso (text(start) = " "c OrElse text(start) = vbTab)
                    start += 1
                End While
                starts.Add(start)
            Else
                starts.Add(start - lines.StartOf(firstLine))
            End If
            ' 2 行目から: 行頭の引用の印と空白の後ろ（段落の続きの行は、Markdig が行頭の空白を除く。行頭の > はいつも引用の印）
            For k As Integer = 1 To count - 1
                starts.Add(LeadingMarks(lines.LineText(firstLine + k)))
            Next
            Dim joints As New List(Of LineJoint)()
            For k As Integer = 0 To count - 2
                joints.Add(LineJoint.Joined)
            Next
            For Each lineBreak As LineBreakInline In LineBreaks(paragraph.Inline)
                Dim k As Integer = lines.LineOf(lineBreak.Span.Start) - firstLine
                If k < 0 OrElse k >= count - 1 Then Continue For
                joints(k) = If(lineBreak.Parent Is paragraph.Inline, LineJoint.Break, LineJoint.Nested)
            Next
            Return New EditParagraph(firstLine, starts, joints)
        End Function

        ''' <summary>直下の行内の要素のうち、ソースの位置がある最初のもの（なければ Nothing）。</summary>
        Private Shared Function FirstPlaced(root As ContainerInline) As Inline
            Dim current As Inline = root.FirstChild
            While current IsNot Nothing AndAlso Not HasSpan(current)
                current = current.NextSibling
            End While
            Return current
        End Function

        ''' <summary>ソースの位置がある（あとから足された要素〔脚注の戻るリンク・行の目印〕でない）か。</summary>
        Private Shared Function HasSpan(inline As Inline) As Boolean
            Return inline.Span.Start >= 0 AndAlso inline.Span.End >= inline.Span.Start
        End Function

        ''' <summary>行の始めの、引用の印 <c>&gt;</c> と空白の数。</summary>
        Friend Shared Function LeadingMarks(text As String) As Integer
            Dim count As Integer = 0
            While count < text.Length AndAlso (text(count) = " "c OrElse text(count) = vbTab OrElse text(count) = ">"c)
                count += 1
            End While
            Return count
        End Function

        ''' <summary>入れ子の中を含む、ソースの位置がある改行の要素（ソースの順）。</summary>
        Private Shared Function LineBreaks(root As ContainerInline) As List(Of LineBreakInline)
            Dim result As New List(Of LineBreakInline)()
            ' 後ろの兄弟から積み、前から取り出す（深さ優先でソースの順になる）
            Dim stack As New Stack(Of Inline)()
            Dim child As Inline = root.LastChild
            While child IsNot Nothing
                stack.Push(child)
                child = child.PreviousSibling
            End While
            While stack.Count > 0
                Dim current As Inline = stack.Pop()
                Dim lineBreak As LineBreakInline = TryCast(current, LineBreakInline)
                If lineBreak IsNot Nothing AndAlso HasSpan(lineBreak) Then result.Add(lineBreak)
                Dim container As ContainerInline = TryCast(current, ContainerInline)
                If container IsNot Nothing Then
                    Dim inner As Inline = container.LastChild
                    While inner IsNot Nothing
                        stack.Push(inner)
                        inner = inner.PreviousSibling
                    End While
                End If
            End While
            Return result
        End Function

        ''' <summary>
        ''' 段落の各行の中身の始め（1 行目はチェックボックスの後ろ。入れ子の中の改行の後ろは入れ子の中。改行の要素のない行には付けない）と、段落の中身の
        ''' 終わり（脚注の戻るリンクなど、あとから足された要素の前）に、空の行の目印（<c>&lt;span class="edit-break" data-break="目印:段落:行"&gt;</c>）を
        ''' 生の HTML の行内の要素として差し込む。
        ''' </summary>
        Private Shared Sub MarkBreakPoints(paragraph As ParagraphBlock, block As EditBlock, token As String, lines As LineIndex)
            Dim root As ContainerInline = paragraph.Inline
            Dim info As EditParagraph = block.Paragraph
            Dim prefix As String = token & ":" & block.Index.ToString(CultureInfo.InvariantCulture) & ":"
            ' 差し込む前に、すべての置き場所を決める
            Dim first As Inline = FirstPlaced(root)
            Dim last As Inline = root.LastChild
            While last IsNot Nothing AndAlso Not HasSpan(last)
                last = last.PreviousSibling
            End While
            Dim breaks As New List(Of KeyValuePair(Of LineBreakInline, Integer))()
            For Each lineBreak As LineBreakInline In LineBreaks(root)
                ' 画像の alt の中は HTML を書かないので、目印を置かない（入れ子の中の改行なので、行を分ける操作の対象でもない）
                If InImage(lineBreak) Then Continue For
                Dim k As Integer = lines.LineOf(lineBreak.Span.Start) - info.FirstLine
                If k >= 0 AndAlso k < info.LineCount - 1 Then breaks.Add(New KeyValuePair(Of LineBreakInline, Integer)(lineBreak, k + 1))
            Next
            ' 終わりの目印を先に置く（チェックボックスだけの段落で、1 行目の目印がチェックボックスの直後〔終わりの目印の前〕に入るように）
            If last IsNot Nothing Then
                last.InsertAfter(BreakPoint(prefix, info.LineCount))
            Else
                root.AppendChild(BreakPoint(prefix, info.LineCount))
            End If
            If TypeOf first Is TaskList Then
                first.InsertAfter(BreakPoint(prefix, 0))
            ElseIf first IsNot Nothing Then
                first.InsertBefore(BreakPoint(prefix, 0))
            End If
            For Each pair As KeyValuePair(Of LineBreakInline, Integer) In breaks
                pair.Key.InsertAfter(BreakPoint(prefix, pair.Value))
            Next
        End Sub

        ''' <summary>画像（の alt）の中の要素か。</summary>
        Private Shared Function InImage(inline As Inline) As Boolean
            Dim current As ContainerInline = inline.Parent
            While current IsNot Nothing
                Dim link As LinkInline = TryCast(current, LinkInline)
                If link IsNot Nothing AndAlso link.IsImage Then Return True
                current = current.Parent
            End While
            Return False
        End Function

        ''' <summary>行の目印の要素（ソースの位置はない）。</summary>
        Private Shared Function BreakPoint(prefix As String, line As Integer) As HtmlInline
            Dim tag As String = "<span class=""" & EditRendering.BreakClass & """ " & MarkdownConverter.BreakAttribute & "=""" & prefix &
                                line.ToString(CultureInfo.InvariantCulture) & """></span>"
            Dim point As New HtmlInline(tag)
            point.Span = SourceSpan.Empty
            Return point
        End Function

        ''' <summary>チェックボックスの項目か（最初の中身が段落で、チェックボックスで始まる）。</summary>
        Private Shared Function IsTask(item As ListItemBlock) As Boolean
            If item.Count = 0 Then Return False
            Dim paragraph As ParagraphBlock = TryCast(item(0), ParagraphBlock)
            Return paragraph IsNot Nothing AndAlso paragraph.Inline IsNot Nothing AndAlso TypeOf paragraph.Inline.FirstChild Is TaskList
        End Function

        ''' <summary>番号を付けるブロック（表の行・セルとセルの中の段落、生の HTML、リンクの参照の定義、脚注のまとまり、空行は除く）。</summary>
        Private Shared Function IsTarget(block As Block) As Boolean
            If TypeOf block Is TableRow OrElse TypeOf block Is TableCell Then Return False
            If TypeOf block Is ParagraphBlock AndAlso TypeOf block.Parent Is TableCell Then Return False
            If TypeOf block Is HtmlBlock OrElse TypeOf block Is LinkReferenceDefinitionGroup OrElse TypeOf block Is LinkReferenceDefinition Then Return False
            If TypeOf block Is FootnoteGroup OrElse TypeOf block Is BlankLineBlock Then Return False
            Return block.Line >= 0
        End Function

        Private Shared Function KindOf(block As Block) As EditBlockKind
            ' フロントマターは CodeBlock を継承するので、コードより先に見る
            If TypeOf block Is YamlFrontMatterBlock Then Return EditBlockKind.FrontMatter
            If TypeOf block Is HeadingBlock Then Return EditBlockKind.Heading
            If TypeOf block Is ParagraphBlock Then Return EditBlockKind.Paragraph
            If TypeOf block Is ListItemBlock Then Return EditBlockKind.ListItem
            If TypeOf block Is ListBlock Then Return EditBlockKind.List
            If TypeOf block Is AlertBlock Then Return EditBlockKind.Alert
            If TypeOf block Is QuoteBlock Then Return EditBlockKind.Quote
            If TypeOf block Is MathBlock Then Return EditBlockKind.Math
            Dim fenced As FencedCodeBlock = TryCast(block, FencedCodeBlock)
            If fenced IsNot Nothing AndAlso String.Equals(fenced.Info, "mermaid", StringComparison.OrdinalIgnoreCase) Then Return EditBlockKind.Diagram
            If TypeOf block Is CodeBlock Then Return EditBlockKind.CodeBlock
            If TypeOf block Is Table Then Return EditBlockKind.Table
            If TypeOf block Is ThematicBreakBlock Then Return EditBlockKind.ThematicBreak
            If TypeOf block Is Footnote Then Return EditBlockKind.Footnote
            Return EditBlockKind.Other
        End Function

        ''' <summary>いちばん近い外側の番号のブロック（なければ -1）。</summary>
        Private Shared Function NearestTarget(parent As Block, indexes As Dictionary(Of Block, Integer)) As Integer
            Dim current As Block = parent
            While current IsNot Nothing
                Dim index As Integer
                If indexes.TryGetValue(current, index) Then Return index
                current = current.Parent
            End While
            Return -1
        End Function

        ''' <summary>
        ''' 削除するときに消すブロック（04 §7.4）。外側のリストの項目・脚注・アラートと同じ行から始まるもの（印の <c>-</c>・<c>[^1]:</c>・<c>[!NOTE]</c> の行を
        ''' 共有する。Markdig はアラートの最初の段落を <c>[!NOTE]</c> の行から始める）と、引用・アラート・リストの項目・脚注のただ 1 つの子は外側にし、リストの
        ''' ただ 1 つの項目はリストにする（外側も同じ規則でたどる）。
        ''' </summary>
        Private Shared Function DeleteTargetOf(block As Block, indexes As Dictionary(Of Block, Integer)) As Block
            Dim target As Block = block
            Do
                Dim parent As ContainerBlock = target.Parent
                If parent Is Nothing OrElse Not indexes.ContainsKey(parent) Then Return target
                Dim sole As Boolean = parent.Count = 1
                Dim marked As Boolean = TypeOf parent Is ListItemBlock OrElse TypeOf parent Is Footnote OrElse TypeOf parent Is AlertBlock
                If (marked AndAlso (sole OrElse target.Line = parent.Line)) OrElse
                    (TypeOf parent Is QuoteBlock AndAlso sole) OrElse (TypeOf parent Is ListBlock AndAlso sole) Then
                    target = parent
                    Continue Do
                End If
                Return target
            Loop
        End Function

        ''' <summary>表の見出しの行と本文の行（区切りの行が、見出しの行の次の行に読めないときは Nothing）。</summary>
        Private Shared Function TableLines(table As Table, lines As LineIndex) As EditTable
            Dim header As Integer = -1
            Dim body As New List(Of Integer)()
            For Each row As TableRow In table.OfType(Of TableRow)()
                If row.IsHeader Then
                    If header < 0 Then header = row.Line
                Else
                    body.Add(row.Line)
                End If
            Next
            If header < 0 OrElse Not TableAlignment.IsDelimiterRow(lines.LineText(header + 1)) Then Return Nothing
            Dim marks As New List(Of IReadOnlyList(Of SourceSpan))()
            For Each column As List(Of HtmlInline) In MarkdownConverter.NoWrapMarks(table)
                marks.Add(column.Select(Function(mark) mark.Span).ToList())
            Next
            Dim headerCells As New List(Of SourceSpan)()
            For Each row As TableRow In table.OfType(Of TableRow)()
                If row.IsHeader Then
                    For Each cell As TableCell In row.OfType(Of TableCell)()
                        headerCells.Add(cell.Span)
                    Next
                    Exit For
                End If
            Next
            Return New EditTable(header, body, marks, headerCells)
        End Function

        ' ---- ラン ----

        ''' <summary>ランを作るときの、1 つの文字の要素（<c>LiteralInline</c>）の、ソースでの始め・終わりと対応。</summary>
        Private NotInheritable Class Piece
            Public Inline As Inline
            Public Start As Integer
            Public [End] As Integer
            Public Text As String
            ''' <summary>見えている文字の位置（0〜長さ）から、<see cref="Start"/> からの差への対応。</summary>
            Public Offsets As Integer()
        End Class

        ''' <summary>葉の要素（入れ子をたどった順。画像・自動リンクはたどらず、1 つの葉として扱う）を集め、ランを作る。</summary>
        Private Shared Sub AddRuns(leaf As LeafBlock, owner As Integer, source As String, token As String, runs As List(Of EditRun))
            Dim atoms As New List(Of Inline)()
            CollectAtoms(leaf.Inline, atoms)
            Dim inTable As Boolean = TypeOf leaf.Parent Is TableCell
            Dim inHeading As Boolean = TypeOf leaf Is HeadingBlock
            ' 表のセルと ATX の見出し（# 〜）の中は、行の始めの記号（リスト・引用など）が働かないので、行の始めとして扱わない。表のセルの終わりも、
            ' 行の終わりとして扱わない（セルの前後の空白は表が除く）。Setext の見出しの行は、行の始め・終わりとして扱う
            Dim atxHeading As Boolean = inHeading AndAlso Not DirectCast(leaf, HeadingBlock).IsSetext
            Dim lineStarts As Boolean = Not inTable AndAlso Not atxHeading
            Dim lineEnds As Boolean = Not inTable
            Dim pieces As New List(Of Piece)()
            Dim firstAtom As Integer = -1
            Dim lastAtom As Integer = -1
            Dim flush As Action =
                Sub()
                    ' 改行（表のセルの <br>）だけのものは、ランにしない（M4-228）
                    If pieces.Count > 0 AndAlso Not pieces.All(Function(p) p.Text = vbLf) Then
                        runs.Add(TextRun(runs.Count, owner, pieces, atoms, firstAtom, lastAtom, inTable, inHeading, lineStarts, lineEnds, token, source))
                    End If
                    pieces.Clear()
                End Sub
            For i As Integer = 0 To atoms.Count - 1
                Dim atom As Inline = atoms(i)
                Dim literal As LiteralInline = TryCast(atom, LiteralInline)
                ' 表のセルの中の <br> は、ランの中の改行にする（04 §7.4。07 §1 の 440。M4-228）
                Dim lineBreak As HtmlInline = If(inTable, TryCast(atom, HtmlInline), Nothing)
                If (literal IsNot Nothing AndAlso Not TypeOf literal Is EmojiInline) OrElse (lineBreak IsNot Nothing AndAlso IsLineBreakTag(lineBreak.Tag)) Then
                    If literal IsNot Nothing AndAlso literal.Content.Length = 0 Then Continue For
                    Dim piece As Piece = If(literal IsNot Nothing, MapLiteral(literal, source), MapLineBreak(lineBreak, source))
                    If piece Is Nothing Then
                        flush()
                        Continue For
                    End If
                    If pieces.Count > 0 AndAlso (pieces(pieces.Count - 1).End <> piece.Start OrElse pieces(pieces.Count - 1).Inline.Parent IsNot piece.Inline.Parent) Then flush()
                    If pieces.Count = 0 Then firstAtom = i
                    pieces.Add(piece)
                    lastAtom = i
                    Continue For
                End If
                flush()
                Dim code As CodeInline = TryCast(atom, CodeInline)
                If code IsNot Nothing Then
                    Dim run As EditRun = CodeRun(runs.Count, owner, code, source, atoms, i, inTable, inHeading, lineStarts, lineEnds, token)
                    If run IsNot Nothing Then runs.Add(run)
                End If
            Next
            flush()
        End Sub

        Private Shared Sub CollectAtoms(container As ContainerInline, atoms As List(Of Inline))
            Dim child As Inline = container.FirstChild
            While child IsNot Nothing
                Dim nested As ContainerInline = TryCast(child, ContainerInline)
                Dim link As LinkInline = TryCast(child, LinkInline)
                If nested IsNot Nothing AndAlso Not (link IsNot Nothing AndAlso (link.IsImage OrElse link.IsAutoLink)) Then
                    CollectAtoms(nested, atoms)
                Else
                    atoms.Add(child)
                End If
                child = child.NextSibling
            End While
        End Sub

        ''' <summary>
        ''' 文字の要素のソースの位置を求める（04 §7.4）。<c>Span</c> の中のソースが、前後の空白（表のセル）を除いて中身と同じなら 1 文字ずつ対応させ、
        ''' <c>\</c> で始まるもの（<c>IsFirstCharacterEscaped</c>）は最初の 1 文字をソースの 2 文字に対応させる。合わなければ Nothing。
        ''' </summary>
        Private Shared Function MapLiteral(literal As LiteralInline, source As String) As Piece
            Dim span As SourceSpan = literal.Span
            If span.Start < 0 OrElse span.End < span.Start OrElse span.End >= source.Length Then Return Nothing
            Dim text As String = literal.Content.ToString()
            Dim raw As String = source.Substring(span.Start, span.End - span.Start + 1)
            Dim offsets(text.Length) As Integer
            If literal.IsFirstCharacterEscaped Then
                If raw.Length < text.Length + 1 OrElse raw(0) <> "\"c OrElse String.CompareOrdinal(raw, 1, text, 0, text.Length) <> 0 OrElse
                    Not IsBlank(raw, text.Length + 1) Then Return Nothing
                offsets(0) = 0
                For i As Integer = 1 To text.Length
                    offsets(i) = i + 1
                Next
                Return New Piece With {.Inline = literal, .Start = span.Start, .End = span.Start + text.Length + 1, .Text = text, .Offsets = offsets}
            End If
            For lead As Integer = 0 To raw.Length - text.Length
                If lead > 0 AndAlso Not Char.IsWhiteSpace(raw(lead - 1)) Then Exit For
                If String.CompareOrdinal(raw, lead, text, 0, text.Length) = 0 AndAlso IsBlank(raw, lead + text.Length) Then
                    For i As Integer = 0 To text.Length
                        offsets(i) = i
                    Next
                    Return New Piece With {.Inline = literal, .Start = span.Start + lead, .End = span.Start + lead + text.Length, .Text = text, .Offsets = offsets}
                End If
            Next
            Return Nothing
        End Function

        ''' <summary>表のセルの中の改行のタグ（<c>&lt;br&gt;</c>・<c>&lt;br/&gt;</c>・<c>&lt;br /&gt;</c>。大文字・小文字は問わない。M4-228）。</summary>
        Private Shared ReadOnly LineBreakTag As New RegularExpressions.Regex("^<br\s*/?>$", RegularExpressions.RegexOptions.IgnoreCase Or RegularExpressions.RegexOptions.CultureInvariant)

        Private Shared Function IsLineBreakTag(tag As String) As Boolean
            Return tag IsNot Nothing AndAlso LineBreakTag.IsMatch(tag)
        End Function

        ''' <summary>
        ''' 表のセルの中の <c>&lt;br&gt;</c> を、見えている改行 1 文字にする（ソースのタグの文字数に対応させる。M4-228）。ソースがタグと合わなければ Nothing。
        ''' </summary>
        Private Shared Function MapLineBreak(html As HtmlInline, source As String) As Piece
            Dim span As SourceSpan = html.Span
            If span.Start < 0 OrElse span.End < span.Start OrElse span.End >= source.Length Then Return Nothing
            Dim raw As String = source.Substring(span.Start, span.End - span.Start + 1)
            If Not IsLineBreakTag(raw) Then Return Nothing
            Return New Piece With {.Inline = html, .Start = span.Start, .End = span.End + 1, .Text = vbLf, .Offsets = {0, raw.Length}}
        End Function

        ''' <summary>text の from から後ろが空白だけか。</summary>
        Private Shared Function IsBlank(text As String, from As Integer) As Boolean
            For i As Integer = from To text.Length - 1
                If Not Char.IsWhiteSpace(text(i)) Then Return False
            Next
            Return True
        End Function

        Private Shared Function TextRun(index As Integer, owner As Integer, pieces As List(Of Piece), atoms As List(Of Inline), firstAtom As Integer, lastAtom As Integer,
                                        inTable As Boolean, inHeading As Boolean, lineStarts As Boolean, lineEnds As Boolean, token As String, source As String) As EditRun
            Dim start As Integer = pieces(0).Start
            Dim builder As New StringBuilder()
            Dim offsets As New List(Of Integer)()
            For Each piece As Piece In pieces
                For i As Integer = 0 To piece.Text.Length - 1
                    offsets.Add(piece.Start - start + piece.Offsets(i))
                Next
                builder.Append(piece.Text)
            Next
            Dim [end] As Integer = pieces(pieces.Count - 1).End
            offsets.Add([end] - start)
            Dim before As Integer = 0
            Dim after As Integer = 0
            Wrapping(pieces(0).Inline, pieces(pieces.Count - 1).Inline, start, [end], before, after)
            Dim contentStart As Boolean = firstAtom = 0 OrElse TypeOf atoms(firstAtom - 1) Is LineBreakInline
            Dim contentEnd As Boolean = lastAtom = atoms.Count - 1 OrElse TypeOf atoms(lastAtom + 1) Is LineBreakInline
            Dim mark As String = token & ":" & index.ToString(CultureInfo.InvariantCulture)
            pieces(0).Inline.SetData(RunStartKey, mark)
            pieces(pieces.Count - 1).Inline.SetData(RunEndKey, mark)
            If inTable Then pieces(0).Inline.SetData(RunCellKey, True)
            Return New EditRun(index, EditRunKind.Text, owner, start, [end] - start, builder.ToString(), offsets.ToArray(), inTable, inHeading,
                               contentStart, contentEnd, lineStarts AndAlso contentStart, lineEnds AndAlso contentEnd, CellEnd(inTable, contentEnd, atoms, lastAtom),
                               before, after, LinkAround(pieces(0).Inline, source))
        End Function

        ''' <summary>
        ''' 表のセルの見えている中身の終わりか（<see cref="EditRun.AtCellEnd"/>）: 中身の終わりか、atoms の last の後ろが、見えない印（HTML のコメント）と
        ''' 空白だけ（M4-232）。
        ''' </summary>
        Private Shared Function CellEnd(inTable As Boolean, contentEnd As Boolean, atoms As List(Of Inline), last As Integer) As Boolean
            If Not inTable Then Return False
            If contentEnd Then Return True
            For i As Integer = last + 1 To atoms.Count - 1
                Dim html As HtmlInline = TryCast(atoms(i), HtmlInline)
                If html IsNot Nothing AndAlso html.Tag IsNot Nothing AndAlso html.Tag.StartsWith("<!--", StringComparison.Ordinal) Then Continue For
                Dim literal As LiteralInline = TryCast(atoms(i), LiteralInline)
                If literal IsNot Nothing AndAlso Not TypeOf literal Is EmojiInline AndAlso IsBlank(literal.Content.ToString(), 0) Then Continue For
                Return False
            Next
            Return True
        End Function

        ''' <summary>inline を含むいちばん内側のリンク（画像・自動リンクの中ならリンクとして扱わない。なければ Nothing。M4-230）。</summary>
        Private Shared Function LinkAround(inline As Inline, source As String) As EditLink
            Dim parent As ContainerInline = inline.Parent
            While parent IsNot Nothing
                Dim link As LinkInline = TryCast(parent, LinkInline)
                If link IsNot Nothing Then Return If(link.IsImage OrElse link.IsAutoLink, Nothing, EditLink.From(link, source))
                parent = parent.Parent
            End While
            Return Nothing
        End Function

        ''' <summary>
        ''' 行の中のコードのラン（ソースが「区切り + 中身 + 区切り」か、中身の前後の空白を 1 つずつ除いたものなら。改行を含むものなどは Nothing）。
        ''' </summary>
        Private Shared Function CodeRun(index As Integer, owner As Integer, code As CodeInline, source As String, atoms As List(Of Inline), atom As Integer,
                                        inTable As Boolean, inHeading As Boolean, lineStarts As Boolean, lineEnds As Boolean, token As String) As EditRun
            Dim span As SourceSpan = code.Span
            If span.Start < 0 OrElse span.End < span.Start OrElse span.End >= source.Length Then Return Nothing
            Dim raw As String = source.Substring(span.Start, span.End - span.Start + 1)
            Dim content As String = If(code.Content, "")
            Dim count As Integer = code.DelimiterCount
            If count <= 0 OrElse content.Length = 0 OrElse raw.Length < count * 2 Then Return Nothing
            Dim lead As Integer
            If raw.Length = count * 2 + content.Length AndAlso String.CompareOrdinal(raw, count, content, 0, content.Length) = 0 Then
                lead = count
            ElseIf raw.Length = count * 2 + content.Length + 2 AndAlso raw(count) = " "c AndAlso raw(raw.Length - count - 1) = " "c AndAlso
                String.CompareOrdinal(raw, count + 1, content, 0, content.Length) = 0 Then
                lead = count + 1
            Else
                Return Nothing
            End If
            Dim offsets(content.Length) As Integer
            For i As Integer = 0 To content.Length
                offsets(i) = i
            Next
            Dim start As Integer = span.Start + lead
            Dim before As Integer = lead
            Dim after As Integer = raw.Length - lead - content.Length
            ' Wrapping には中身の範囲を渡す（区切りの分は before・after に入れてある）
            Wrapping(code, code, start, start + content.Length, before, after)
            Dim mark As String = token & ":" & index.ToString(CultureInfo.InvariantCulture)
            code.SetData(RunStartKey, mark)
            code.SetData(RunEndKey, mark)
            Dim contentStart As Boolean = atom = 0 OrElse TypeOf atoms(atom - 1) Is LineBreakInline
            Dim contentEnd As Boolean = atom = atoms.Count - 1 OrElse TypeOf atoms(atom + 1) Is LineBreakInline
            Return New EditRun(index, EditRunKind.Code, owner, start, content.Length, content, offsets, inTable, inHeading,
                               contentStart, contentEnd, lineStarts AndAlso contentStart, lineEnds AndAlso contentEnd, CellEnd(inTable, contentEnd, atoms, atom),
                               before, after, LinkAround(code, source))
        End Function

        ''' <summary>
        ''' ランだけを包む強調・取り消し線・リンク（画像を除く）をたどり、空になったときに一緒に消す前と後ろの文字数を足す。start・end は、今の範囲
        ''' （ソースの始めと、終わりの次）。
        ''' </summary>
        Private Shared Sub Wrapping(first As Inline, last As Inline, start As Integer, [end] As Integer, ByRef before As Integer, ByRef after As Integer)
            Dim innerStart As Integer = start - before
            Dim innerEnd As Integer = [end] + after
            Dim parent As ContainerInline = first.Parent
            While parent IsNot Nothing AndAlso parent.FirstChild Is first AndAlso parent.LastChild Is last
                Dim link As LinkInline = TryCast(parent, LinkInline)
                If Not (TypeOf parent Is EmphasisInline OrElse (link IsNot Nothing AndAlso Not link.IsImage)) Then Exit While
                Dim span As SourceSpan = parent.Span
                If span.Start < 0 OrElse span.Start > innerStart OrElse span.End + 1 < innerEnd Then Exit While
                before += innerStart - span.Start
                after += span.End + 1 - innerEnd
                innerStart = span.Start
                innerEnd = span.End + 1
                first = parent
                last = parent
                parent = parent.Parent
            End While
        End Sub

        ' ---- 比べる ----

        ''' <summary>
        ''' 描き直さずに済むか（文字の編集を終えたときの確かめ。04 §7.4）。ブロックの数・種類・行、ランの数・種類・ブロック・見えている文字・ソースの位置、
        ''' 目次（見出しの文字・id）が同じなら True。
        ''' </summary>
        Public Function SameShape(other As EditMap) As Boolean
            If Not SameRuns(other) OrElse Outline.Count <> other.Outline.Count Then Return False
            For i As Integer = 0 To Outline.Count - 1
                Dim a As OutlineItem = Outline(i)
                Dim b As OutlineItem = other.Outline(i)
                If a.Level <> b.Level OrElse Not String.Equals(a.Text, b.Text, StringComparison.Ordinal) OrElse
                    Not String.Equals(a.Id, b.Id, StringComparison.Ordinal) Then Return False
            Next
            Return True
        End Function

        ''' <summary>
        ''' ブロックとランが同じか（<see cref="SameShape"/> から目次を除いたもの）。違えば、打った文字で書式が変わった（自動リンクになったなど）。同じで目次だけが
        ''' 違えば、見出しの文字を変えただけ（描き直しの知らせを出し分ける。M4-54a）。
        ''' </summary>
        Public Function SameRuns(other As EditMap) As Boolean
            If other Is Nothing Then Return False
            If Blocks.Count <> other.Blocks.Count OrElse Runs.Count <> other.Runs.Count Then Return False
            For i As Integer = 0 To Blocks.Count - 1
                Dim a As EditBlock = Blocks(i)
                Dim b As EditBlock = other.Blocks(i)
                If a.Kind <> b.Kind OrElse a.StartLine <> b.StartLine OrElse a.EndLine <> b.EndLine Then Return False
            Next
            For i As Integer = 0 To Runs.Count - 1
                Dim a As EditRun = Runs(i)
                Dim b As EditRun = other.Runs(i)
                If a.Kind <> b.Kind OrElse a.Block <> b.Block OrElse a.Start <> b.Start OrElse a.Length <> b.Length OrElse
                    Not String.Equals(a.Text, b.Text, StringComparison.Ordinal) Then Return False
            Next
            Return True
        End Function

    End Class

    ''' <summary>ソースの行の始めの位置（行の番号は 0 から。改行は CRLF・LF・CR）。</summary>
    Friend NotInheritable Class LineIndex

        Private ReadOnly _source As String
        Private ReadOnly _starts As New List(Of Integer)()

        Public Sub New(source As String)
            _source = source
            _starts.Add(0)
            Dim i As Integer = 0
            While i < source.Length
                Dim c As Char = source(i)
                If c = vbCr Then
                    If i + 1 < source.Length AndAlso source(i + 1) = vbLf Then i += 1
                    _starts.Add(i + 1)
                ElseIf c = vbLf Then
                    _starts.Add(i + 1)
                End If
                i += 1
            End While
        End Sub

        ''' <summary>行の数（最後が改行で終わるときは、その後の空の行も数える）。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _starts.Count
            End Get
        End Property

        ''' <summary>文字の位置を含む行。</summary>
        Public Function LineOf(position As Integer) As Integer
            Dim index As Integer = _starts.BinarySearch(position)
            If index >= 0 Then Return index
            Return (Not index) - 1
        End Function

        ''' <summary>行の始めの位置。</summary>
        Public Function StartOf(line As Integer) As Integer
            Return _starts(line)
        End Function

        ''' <summary>行の終わり（改行の前）の位置。</summary>
        Public Function ContentEndOf(line As Integer) As Integer
            Dim [end] As Integer = If(line + 1 < _starts.Count, _starts(line + 1), _source.Length)
            While [end] > _starts(line) AndAlso (_source([end] - 1) = vbLf OrElse _source([end] - 1) = vbCr)
                [end] -= 1
            End While
            Return [end]
        End Function

        ''' <summary>行の文字（改行を除く。範囲の外は空）。</summary>
        Public Function LineText(line As Integer) As String
            If line < 0 OrElse line >= _starts.Count Then Return ""
            Return _source.Substring(_starts(line), ContentEndOf(line) - _starts(line))
        End Function

        ''' <summary>空行か（quoteMarksAreBlank なら、空白と、引用の印 <c>&gt;</c> だけの行も空行とみなす）。</summary>
        Public Function IsBlank(line As Integer, Optional quoteMarksAreBlank As Boolean = True) As Boolean
            For Each c As Char In LineText(line)
                If Not (Char.IsWhiteSpace(c) OrElse (quoteMarksAreBlank AndAlso c = ">"c)) Then Return False
            Next
            Return True
        End Function

        ''' <summary>終わりの行から、後ろの空行を除く（始めの行より前には戻らない）。</summary>
        Public Function TrimBlankEnd(startLine As Integer, endLine As Integer, Optional quoteMarksAreBlank As Boolean = True) As Integer
            Dim [end] As Integer = endLine
            While [end] > startLine AndAlso IsBlank([end], quoteMarksAreBlank)
                [end] -= 1
            End While
            Return [end]
        End Function

    End Class

End Namespace
