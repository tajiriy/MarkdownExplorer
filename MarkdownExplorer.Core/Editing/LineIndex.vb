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
