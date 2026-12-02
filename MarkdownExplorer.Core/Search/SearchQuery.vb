Imports System.Text

Namespace Search

    ''' <summary>クエリの語 1 つ（02 §3.4、M1-62・M1-63）。</summary>
    Public NotInheritable Class QueryTerm

        Public Sub New(text As String, quoted As Boolean, Optional negated As Boolean = False)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Me.Text = text
            Me.Quoted = quoted
            Me.Negated = negated
        End Sub

        ''' <summary>語（引用符と、除外の <c>!</c> は外したもの。正規化はしていない）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>引用符（<c>"…"</c>）で囲んだ部分を含む語（空白を含められる）。</summary>
        Public ReadOnly Property Quoted As Boolean

        ''' <summary>除外（<c>!a</c>。一致するものを除く）。</summary>
        Public ReadOnly Property Negated As Boolean

        Public Overrides Function ToString() As String
            Return If(Negated, "!", "") & If(Quoted, """" & Text & """", Text)
        End Function

    End Class

    ''' <summary>
    ''' OR（<c>|</c>）でつないだ語のまとまり（AND の 1 つ分）。語ごとに「一致する」（除外の語なら「一致しない」）かを見て、どれか 1 つを満たせばよい
    ''' （<c>a|!b</c> は「a に一致するか、b に一致しない」。07 §1 #45）。
    ''' </summary>
    Public NotInheritable Class QueryGroup

        Public Sub New(alternatives As IReadOnlyList(Of QueryTerm))
            If alternatives Is Nothing OrElse alternatives.Count = 0 Then Throw New ArgumentException("語がありません。", NameOf(alternatives))
            Me.Alternatives = alternatives
        End Sub

        ''' <summary>どれか 1 つを満たせばよい語（書いた順）。</summary>
        Public ReadOnly Property Alternatives As IReadOnlyList(Of QueryTerm)

        Public Overrides Function ToString() As String
            Return String.Join("|", Alternatives.Select(Function(term) term.ToString()))
        End Function

    End Class

    ''' <summary>
    ''' 検索のクエリ（02 §3.4、M1-62・M1-63）。まとまり（<see cref="Groups"/>）をすべて満たすもの（AND）。まとまりは、<c>|</c> でつないだ語のどれかを
    ''' 満たすもの（OR）。OR は AND より強く結び付く（<c>a b|c</c> は「a、かつ（b または c）」）。
    '''
    ''' - 語を区切るのは、引用符の外の空白（全角の空白を含む）と <c>|</c>。<c>"…"</c> の中の空白と <c>|</c> は語の一部（閉じる引用符がなければ最後まで）。
    '''   隣り合った断片はつないで 1 つの語にする（<c>ab"c d"e</c> は <c>abc de</c>。シェルと同じ。07 §1 #44）。
    ''' - <c>|</c> は前後に空白があってもよい（<c>a | b</c>）。先頭・末尾・続けた <c>|</c> は無視する。
    ''' - 語の頭（引用符の外）の <c>!</c> は除外（<c>!"a b"</c> も）。語の途中の <c>!</c> は文字として扱う（ファイル名に使えるため）。
    '''   <c>!</c> だけの語は捨てる。
    ''' - <c>re:</c> で始まる語（<c>!</c> の後も）は、<c>|</c> で切らない（正規表現の選択に使うため。空白では切るので、空白を含む正規表現は引用する）。
    ''' - 全角の <c>｜</c>・<c>！</c> は演算子にしない（日本語のファイル名に全角の <c>！</c> がよく使われるため）。
    ''' - 空の語は捨てる。除外の語だけのクエリは、除くもの以外のすべてを表す（07 §1 #45）。
    ''' </summary>
    Public NotInheritable Class SearchQuery

        ''' <summary>正規表現の語の頭（大文字小文字は区別しない）。</summary>
        Friend Const RegexPrefix As String = "re:"

        Private Sub New(groups As List(Of QueryGroup))
            Me.Groups = groups
            Me.Terms = groups.SelectMany(Function(group) group.Alternatives).ToList()
        End Sub

        ''' <summary>すべてを満たすまとまり（書いた順）。</summary>
        Public ReadOnly Property Groups As IReadOnlyList(Of QueryGroup)

        ''' <summary>すべての語（まとまりを並べたもの。書いた順）。</summary>
        Public ReadOnly Property Terms As IReadOnlyList(Of QueryTerm)

        ''' <summary>語がない（空のクエリ。候補表示にする。02 §3.1）。</summary>
        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return Groups.Count = 0
            End Get
        End Property

        ''' <summary>text を解析する（Nothing は空のクエリ）。</summary>
        Public Shared Function Parse(text As String) As SearchQuery
            Dim groups As New List(Of QueryGroup)()
            If text Is Nothing Then Return New SearchQuery(groups)
            Dim builder As New Builder(groups)
            Dim i As Integer = 0
            Dim inQuote As Boolean = False
            While i < text.Length
                Dim c As Char = text(i)
                If inQuote Then
                    If c = """"c Then
                        inQuote = False
                    Else
                        builder.Append(c)
                    End If
                ElseIf c = """"c Then
                    inQuote = True
                    builder.MarkQuoted()
                ElseIf Char.IsWhiteSpace(c) Then
                    builder.EndTerm()
                ElseIf c = "|"c AndAlso builder.InRegex Then
                    ' 正規表現の選択
                    builder.Append(c)
                ElseIf c = "|"c Then
                    builder.EndTerm()
                    builder.JoinNext()
                ElseIf c = "!"c AndAlso builder.AtTermStart Then
                    builder.MarkNegated()
                Else
                    builder.Append(c)
                End If
                i += 1
            End While
            builder.EndTerm()
            builder.Finish()
            Return New SearchQuery(groups)
        End Function

        Public Overrides Function ToString() As String
            Return String.Join(" ", Groups.Select(Function(group) group.ToString()))
        End Function

        ''' <summary>語とまとまりを組み立てる。</summary>
        Private NotInheritable Class Builder

            Private ReadOnly _groups As List(Of QueryGroup)
            Private ReadOnly _text As New StringBuilder()
            Private _quoted As Boolean
            Private _negated As Boolean
            Private _current As List(Of QueryTerm)
            Private _joinNext As Boolean

            Public Sub New(groups As List(Of QueryGroup))
                _groups = groups
            End Sub

            ''' <summary>語をまだ書き始めていない（文字も引用も <c>!</c> もない）。</summary>
            Public ReadOnly Property AtTermStart As Boolean
                Get
                    Return _text.Length = 0 AndAlso Not _quoted AndAlso Not _negated
                End Get
            End Property

            ''' <summary>書いている語が正規表現（<c>re:</c> で始まる）。</summary>
            Public ReadOnly Property InRegex As Boolean
                Get
                    Return _text.Length >= RegexPrefix.Length AndAlso String.Equals(_text.ToString(0, RegexPrefix.Length), RegexPrefix, StringComparison.OrdinalIgnoreCase)
                End Get
            End Property

            Public Sub Append(c As Char)
                _text.Append(c)
            End Sub

            Public Sub MarkQuoted()
                _quoted = True
            End Sub

            Public Sub MarkNegated()
                _negated = True
            End Sub

            ''' <summary>次の語を、今のまとまりに OR でつなぐ（まとまりがなければ無視する）。</summary>
            Public Sub JoinNext()
                If _current IsNot Nothing Then _joinNext = True
            End Sub

            ''' <summary>書いていた語を終える（空なら捨てる）。</summary>
            Public Sub EndTerm()
                If _text.Length > 0 Then
                    Dim term As New QueryTerm(_text.ToString(), _quoted, _negated)
                    If _current Is Nothing OrElse Not _joinNext Then
                        Finish()
                        _current = New List(Of QueryTerm)()
                    End If
                    _current.Add(term)
                    _joinNext = False
                End If
                _text.Clear()
                _quoted = False
                _negated = False
            End Sub

            ''' <summary>今のまとまりを閉じる。</summary>
            Public Sub Finish()
                If _current IsNot Nothing AndAlso _current.Count > 0 Then _groups.Add(New QueryGroup(_current))
                _current = Nothing
            End Sub

        End Class

    End Class

End Namespace
