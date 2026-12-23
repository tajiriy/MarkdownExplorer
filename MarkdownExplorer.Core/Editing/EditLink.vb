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

End Namespace
