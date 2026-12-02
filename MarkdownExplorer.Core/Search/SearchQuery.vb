Imports System.Text

Namespace Search

    ''' <summary>クエリの語 1 つ（02 §3.4、M1-62）。</summary>
    Public NotInheritable Class QueryTerm

        Public Sub New(text As String, quoted As Boolean)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Me.Text = text
            Me.Quoted = quoted
        End Sub

        ''' <summary>語（引用符は外したもの。正規化はしていない）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>引用符（<c>"…"</c>）で囲んだ部分を含む語（空白を含められる）。</summary>
        Public ReadOnly Property Quoted As Boolean

        Public Overrides Function ToString() As String
            Return If(Quoted, """" & Text & """", Text)
        End Function

    End Class

    ''' <summary>
    ''' 検索のクエリ（02 §3.4、M1-62）。空白（全角の空白を含む）で区切った語をすべて満たすもの（AND）。区切るのは引用符の外の空白だけで、
    ''' <c>"…"</c> の中の空白は語の一部（閉じる引用符がなければ、最後まで）。隣り合った断片はつないで 1 つの語にする（<c>ab"c d"e</c> は
    ''' <c>abc de</c>。シェルと同じ。07 §1 #44）。空の語は捨てる。
    ''' </summary>
    Public NotInheritable Class SearchQuery

        Private Sub New(terms As List(Of QueryTerm))
            Me.Terms = terms
        End Sub

        ''' <summary>すべてを満たす語（書いた順）。</summary>
        Public ReadOnly Property Terms As IReadOnlyList(Of QueryTerm)

        ''' <summary>語がない（空のクエリ。候補表示にする。02 §3.1）。</summary>
        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return Terms.Count = 0
            End Get
        End Property

        ''' <summary>text を解析する（Nothing は空のクエリ）。</summary>
        Public Shared Function Parse(text As String) As SearchQuery
            Dim terms As New List(Of QueryTerm)()
            If text Is Nothing Then Return New SearchQuery(terms)
            Dim current As New StringBuilder()
            Dim i As Integer = 0
            While i < text.Length
                If Char.IsWhiteSpace(text(i)) Then
                    i += 1
                    Continue While
                End If
                ' 引用符の外の空白までを 1 つの語にする（引用符そのものは語に入れない）
                current.Clear()
                Dim quoted As Boolean = False
                Dim inQuote As Boolean = False
                While i < text.Length AndAlso (inQuote OrElse Not Char.IsWhiteSpace(text(i)))
                    Dim c As Char = text(i)
                    If c = """"c Then
                        inQuote = Not inQuote
                        quoted = True
                    Else
                        current.Append(c)
                    End If
                    i += 1
                End While
                If current.Length > 0 Then terms.Add(New QueryTerm(current.ToString(), quoted))
            End While
            Return New SearchQuery(terms)
        End Function

        Public Overrides Function ToString() As String
            Return String.Join(" ", Terms.Select(Function(term) term.ToString()))
        End Function

    End Class

End Namespace
