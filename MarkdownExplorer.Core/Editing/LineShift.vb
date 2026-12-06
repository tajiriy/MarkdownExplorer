Namespace Editing

    ''' <summary>
    ''' 置き換えで行がずれる分（04 §7.4 の「描き直しの位置」。M4-50a）。行は 1 から数える。置き換える前の行のうち、始まりが置き換えた範囲の中にある行
    ''' （<see cref="First"/>〜<see cref="Last"/>）は <see cref="Target"/>（置き換えた範囲の始めを含む行）に、始まりが範囲の後ろにある行（<see cref="Last"/> より
    ''' 後）は <see cref="Delta"/> だけずらし、範囲の前の行はそのままにする。
    ''' </summary>
    Public NotInheritable Class LineShift

        Private Sub New(first As Integer, last As Integer, target As Integer, delta As Integer)
            Me.First = first
            Me.Last = last
            Me.Target = target
            Me.Delta = delta
        End Sub

        ''' <summary>始まりが置き換えた範囲の中にある、最初の行（置き換える前の行。1 から）。</summary>
        Public ReadOnly Property First As Integer

        ''' <summary>始まりが置き換えた範囲の中にある、最後の行（置き換える前の行。そういう行がなければ <see cref="First"/> − 1）。</summary>
        Public ReadOnly Property Last As Integer

        ''' <summary>範囲の中の行を移す先（置き換えた範囲の始めを含む行。1 から）。</summary>
        Public ReadOnly Property Target As Integer

        ''' <summary><see cref="Last"/> より後の行のずれ（足した改行の数 − 消した改行の数）。</summary>
        Public ReadOnly Property Delta As Integer

        ''' <summary>text（置き換える前のソース）に edit を当てたときの、行のずれ。</summary>
        Public Shared Function [For](text As String, edit As TextEdit) As LineShift
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If edit Is Nothing Then Throw New ArgumentNullException(NameOf(edit))
            Dim start As Integer = Math.Min(edit.Start, text.Length)
            Dim [end] As Integer = Math.Min(start + edit.Removed.Length, text.Length)
            Dim startLine As Integer = CountBreaks(text, 0, start)
            Dim endLine As Integer = CountBreaks(text, 0, [end])
            Dim first As Integer = If(AtLineStart(text, start), startLine, startLine + 1)
            Dim last As Integer = If(AtLineStart(text, [end]), endLine - 1, endLine)
            Dim delta As Integer = CountBreaks(edit.Inserted, 0, edit.Inserted.Length) - CountBreaks(edit.Removed, 0, edit.Removed.Length)
            Return New LineShift(first + 1, Math.Max(first, last + 1), startLine + 1, delta)
        End Function

        ''' <summary>置き換える前の行（1 から）を、置き換えた後の行にする。</summary>
        Public Function Apply(line As Integer) As Integer
            If line > Last Then Return line + Delta
            If line >= First Then Return Target
            Return line
        End Function

        ''' <summary>text（置き換える前のソース）に edit を当てたときに、行 line（1 から）がどの行になるか。</summary>
        Public Shared Function Map(text As String, edit As TextEdit, line As Integer) As Integer
            Return [For](text, edit).Apply(line)
        End Function

        ''' <summary>position が行の始めか（文書の始め・改行の直後。CRLF の間は行の始めではない）。</summary>
        Private Shared Function AtLineStart(text As String, position As Integer) As Boolean
            If position = 0 Then Return True
            Dim before As Char = text(position - 1)
            If before = vbLf Then Return True
            Return before = vbCr AndAlso (position >= text.Length OrElse text(position) <> vbLf)
        End Function

        ''' <summary>text の start から count 文字の中の改行の数（CRLF は 1 つ。CR だけ・LF だけも 1 つ）。</summary>
        Private Shared Function CountBreaks(text As String, start As Integer, count As Integer) As Integer
            Dim breaks As Integer = 0
            Dim i As Integer = start
            Dim last As Integer = start + count
            While i < last
                Dim c As Char = text(i)
                If c = vbCr Then
                    breaks += 1
                    If i + 1 < last AndAlso text(i + 1) = vbLf Then i += 1
                ElseIf c = vbLf Then
                    breaks += 1
                End If
                i += 1
            End While
            Return breaks
        End Function

    End Class

End Namespace
