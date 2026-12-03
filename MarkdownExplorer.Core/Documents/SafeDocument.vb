Namespace Documents

    ''' <summary>目次の 1 項目（<see cref="MarkdownConverter.Outline"/>。M2-41）。</summary>
    Public NotInheritable Class OutlineItem

        Public Sub New(level As Integer, text As String, id As String, line As Integer)
            Me.Level = level
            Me.Text = If(text, "")
            Me.Id = id
            Me.Line = line
        End Sub

        ''' <summary>見出しの段（1〜6）。</summary>
        Public ReadOnly Property Level As Integer

        ''' <summary>見出しの文字（HTML のタグ・エスケープのない文字）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>本文の見出しの <c>id</c>（接頭辞 <see cref="MarkdownConverter.IdPrefix"/> 付き）。</summary>
        Public ReadOnly Property Id As String

        ''' <summary>ソースの行（1 から）。</summary>
        Public ReadOnly Property Line As Integer

    End Class

    ''' <summary>表示してよい HTML の本文と、目次（<see cref="MarkdownConverter.ToSafeDocument"/>。M2-41）。</summary>
    Public NotInheritable Class SafeDocument

        Public Sub New(html As String, outline As IReadOnlyList(Of OutlineItem))
            Me.Html = html
            Me.Outline = If(outline, New List(Of OutlineItem)())
        End Sub

        ''' <summary>サニタイズ済みの HTML の本文。</summary>
        Public ReadOnly Property Html As String

        ''' <summary>目次（H1〜H4。文書の順）。</summary>
        Public ReadOnly Property Outline As IReadOnlyList(Of OutlineItem)

    End Class

End Namespace
