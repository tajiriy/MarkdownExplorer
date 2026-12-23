Imports System.Text

Namespace Search

    ''' <summary>語の種類（02 §3.4、M1-64）。</summary>
    Public Enum TermKind
        ''' <summary>区切り文字を含まない語。名前に部分一致（除外の語はフルパスに部分一致）。</summary>
        Name
        ''' <summary><c>\</c> か <c>/</c>（全角の <c>＼</c>・<c>／</c> も）を含む語。フルパスに部分一致。</summary>
        Path
        ''' <summary>
        ''' <c>*</c> か <c>?</c> を含む語。名前全体に照合（区切り文字も含むなら、フルパスの末尾の部分。<see cref="QueryTerm.AgainstPath"/>・
        ''' <see cref="WildcardMatcher"/>）。
        ''' </summary>
        Wildcard
        ''' <summary><c>ext:</c> で始まる語。拡張子（<c>;</c> 区切りで複数）。</summary>
        Extension
        ''' <summary><c>re:</c> で始まる語。正規表現（名前に。元の表記に大文字小文字を区別せずに）。</summary>
        Regex
    End Enum

    ''' <summary>クエリの語 1 つ（02 §3.4、M1-62・M1-63・M1-64）。</summary>
    Public NotInheritable Class QueryTerm

        ''' <param name="regexMode">正規表現ボタン（02 §3.4。M3-33）が ON。<c>ext:</c> 以外の語を、<c>re:</c> を付けたのと同じに正規表現の語にする。</param>
        Public Sub New(text As String, quoted As Boolean, Optional negated As Boolean = False, Optional regexMode As Boolean = False, Optional plain As Boolean = False)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Me.Text = text
            Me.Quoted = quoted
            Me.Negated = negated
            Classify(regexMode, plain)
        End Sub

        ''' <summary>
        ''' 種類を決める。優先順位は <c>re:</c> → <c>ext:</c> → ワイルドカード → パスを含む語 → 名前（<c>re:</c>・<c>ext:</c> は大文字小文字を区別しない。
        ''' 引用した語も同じ。07 §1 #46）。
        ''' </summary>
        Private Sub Classify(regexMode As Boolean, plain As Boolean)
            Dim hasSeparator As Boolean = Text.IndexOfAny(SeparatorChars) >= 0
            If Not plain AndAlso Text.StartsWith(RegexPrefix, StringComparison.OrdinalIgnoreCase) Then
                Kind = TermKind.Regex
                Argument = Text.Substring(RegexPrefix.Length)
            ElseIf regexMode AndAlso Not Text.StartsWith(ExtensionPrefix, StringComparison.OrdinalIgnoreCase) Then
                ' 正規表現ボタンが ON（ext: 以外は正規表現。M3-33）
                Kind = TermKind.Regex
                Argument = Text
            ElseIf Not plain AndAlso Text.StartsWith(ExtensionPrefix, StringComparison.OrdinalIgnoreCase) Then
                Kind = TermKind.Extension
                Argument = Text.Substring(ExtensionPrefix.Length)
                ' 区切りは ; と全角の ；（07 §1 #50）
                Extensions = Argument.Split({";"c, ChrW(&HFF1B)}).Select(Function(part) part.Trim().TrimStart(DotChars)).Where(Function(part) part.Length > 0).
                    Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            ElseIf Text.IndexOf("*"c) >= 0 OrElse Text.IndexOf("?"c) >= 0 Then
                Kind = TermKind.Wildcard
                Argument = Text
                AgainstPath = hasSeparator
            ElseIf hasSeparator Then
                Kind = TermKind.Path
                Argument = Text
                AgainstPath = True
            Else
                Kind = TermKind.Name
                Argument = Text
            End If
            If Extensions Is Nothing Then Extensions = New List(Of String)()
        End Sub

        ''' <summary>
        ''' 区切り文字とみなす文字。検索用の正規化（04 §4.2）で <c>\</c> になる文字（<c>\</c>・<c>/</c> と、全角の <c>＼</c>・<c>／</c>、小さい <c>﹨</c>）。
        ''' 全角と半角を区別しない（02 §3.5）ので、全角で打った区切り文字もパスを含む語にする（07 §1 #48）。
        ''' </summary>
        Friend Shared ReadOnly SeparatorChars As Char() = {"\"c, "/"c, ChrW(&HFF3C), ChrW(&HFF0F), ChrW(&HFE68)}

        ''' <summary>
        ''' 拡張子の頭から外す点。検索用の正規化（04 §4.2）で <c>.</c> になる文字（<c>.</c> と、全角の <c>．</c>、小さい <c>﹒</c>、<c>․</c>。07 §1 #50）。
        ''' </summary>
        Friend Shared ReadOnly DotChars As Char() = {"."c, ChrW(&HFF0E), ChrW(&HFE52), ChrW(&H2024)}

        ''' <summary>正規表現の語の頭（大文字小文字は区別しない）。</summary>
        Friend Const RegexPrefix As String = "re:"

        ''' <summary>拡張子の語の頭（大文字小文字は区別しない）。</summary>
        Friend Const ExtensionPrefix As String = "ext:"

        ''' <summary>種類。</summary>
        Public Property Kind As TermKind
            Get
                Return _kind
            End Get
            Private Set(value As TermKind)
                _kind = value
            End Set
        End Property

        Private _kind As TermKind

        ''' <summary>照合に使う部分（<c>re:</c>・<c>ext:</c> の後ろ。ほかの種類では <see cref="Text"/>）。</summary>
        Public Property Argument As String
            Get
                Return _argument
            End Get
            Private Set(value As String)
                _argument = value
            End Set
        End Property

        Private _argument As String

        ''' <summary>拡張子の語の拡張子（先頭の <c>.</c> を外し、空と重複を除いたもの。ほかの種類では空）。</summary>
        Public Property Extensions As IReadOnlyList(Of String)
            Get
                Return _extensions
            End Get
            Private Set(value As IReadOnlyList(Of String))
                _extensions = value
            End Set
        End Property

        Private _extensions As IReadOnlyList(Of String)

        ''' <summary>
        ''' 語の書き方がフルパスを指す（パスを含む語、区切り文字を含むワイルドカード）。区切り文字を含むワイルドカード（<c>docs\*.md</c>）は、
        ''' フルパスのうち区切り文字の直後（パターンが区切り文字で始まるなら区切り文字）から末尾までの部分か、フルパス全体に当てる
        ''' （<c>D:\proj\docs\a.md</c> は <c>docs\a.md</c> の部分で一致する）。<c>*</c>・<c>?</c> は区切り文字に一致しない（07 §1 #49）。
        ''' 照合する側は <see cref="MatchesFullPath"/> を見る。
        ''' </summary>
        Public Property AgainstPath As Boolean
            Get
                Return _againstPath
            End Get
            Private Set(value As Boolean)
                _againstPath = value
            End Set
        End Property

        Private _againstPath As Boolean

        ''' <summary>
        ''' フルパスに照合する（02 §3.4）。<see cref="AgainstPath"/> の語と、除外の名前の語（<c>!node_modules</c> は、そのフォルダの中のものも除く）。
        ''' 除外のワイルドカード・<c>ext:</c>・<c>re:</c> は、除外でないときと同じ対象に当てる。「フルパス」ボタン（すべての語をフルパスに）は、
        ''' 照合する側で重ねる。
        ''' </summary>
        Public ReadOnly Property MatchesFullPath As Boolean
            Get
                Return AgainstPath OrElse (Negated AndAlso Kind = TermKind.Name)
            End Get
        End Property

        ''' <summary>
        ''' 照合に使う部分が空（<c>ext:</c>・<c>re:</c> だけを打った途中など）。<see cref="SearchQuery.Parse"/> はこの語を捨てる（除外の語でも
        ''' OR の中でも、その語だけを無いものとして扱う。打っている途中で結果が空にならないように。07 §1 #46）。
        ''' </summary>
        Public ReadOnly Property IsVacuous As Boolean
            Get
                If Kind = TermKind.Extension Then Return Extensions.Count = 0
                Return Argument.Length = 0
            End Get
        End Property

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
    ''' 検索のクエリ（02 §3.4、M1-62・M1-63・M1-64）。まとまり（<see cref="Groups"/>）をすべて満たすもの（AND）。まとまりは、<c>|</c> でつないだ語のどれかを
    ''' 満たすもの（OR）。OR は AND より強く結び付く（<c>a b|c</c> は「a、かつ（b または c）」）。
    '''
    ''' - 語を区切るのは、引用符の外の空白（全角の空白を含む）と <c>|</c>。<c>"…"</c> の中の空白と <c>|</c> は語の一部（閉じる引用符がなければ最後まで）。
    '''   隣り合った断片はつないで 1 つの語にする（<c>ab"c d"e</c> は <c>abc de</c>。シェルと同じ。07 §1 #44）。
    ''' - <c>|</c> は前後に空白があってもよい（<c>a | b</c>）。先頭・末尾・続けた <c>|</c> は無視する。
    ''' - 語の頭（引用符の外）の <c>!</c> は除外（<c>!"a b"</c> も）。語の途中の <c>!</c> は文字として扱う（ファイル名に使えるため）。
    '''   <c>!</c> だけの語は捨てる。
    ''' - <c>re:</c> で始まる語（<c>!</c> の後も）は、<c>|</c> で切らない（正規表現の選択に使うため。空白では切るので、空白を含む正規表現は引用する）。
    ''' - 全角の <c>｜</c>・<c>！</c> は演算子にしない（日本語のファイル名に全角の <c>！</c> がよく使われるため）。
    ''' - 空の語と、中身のない <c>ext:</c>・<c>re:</c>（<see cref="QueryTerm.IsVacuous"/>）は捨てる。OR の中にあれば、その語だけを除く
    '''   （<c>a|ext:</c> は <c>a</c>）。除外の語だけのクエリは、除くもの以外のすべてを表す（07 §1 #45）。
    ''' </summary>
    Public NotInheritable Class SearchQuery

        Private Sub New(groups As List(Of QueryGroup), Optional dropped As Integer = 0)
            Me.DroppedTermCount = dropped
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

        ''' <summary>
        ''' text を解析する（Nothing は空のクエリ）。regexMode（正規表現ボタンが ON。02 §3.4。M3-33）なら、<c>ext:</c> 以外の語をすべて正規表現の語にする
        ''' （<c>re:</c> を付けたのと同じ。<c>|</c> は語を切らずに正規表現の選択になる。<c>ext:</c> の語の後ろの <c>|</c> は OR のまま。空白は語の区切り、
        ''' 語の頭の <c>!</c> は除外のまま）。
        ''' </summary>
        Public Shared Function Parse(text As String, Optional regexMode As Boolean = False, Optional plain As Boolean = False) As SearchQuery
            Dim groups As New List(Of QueryGroup)()
            If text Is Nothing Then Return New SearchQuery(groups)
            Dim builder As New Builder(groups, regexMode, plain)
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
                ElseIf c = "|"c AndAlso (builder.InRegex OrElse (regexMode AndAlso Not builder.InExtension)) Then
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
            Dim dropped As Integer = 0
            Return New SearchQuery(Compact(groups, dropped), dropped)
        End Function

        ''' <summary>語の数の上限（同じ語をまとめた後の数。超えた分は捨てる。語ごとに、索引の件数ぶんの表を作ることがあるため。B-FT-10）。</summary>
        Public Const MaxTerms As Integer = 64

        ''' <summary>
        ''' 同じ語（書き方まで同じ）をまとめ（まとまりの中の OR の語と、同じまとまりどうし）、語の数が <see cref="MaxTerms"/> を超える分を捨てる。
        ''' dropped には、捨てた語の数を足す。
        ''' </summary>
        Private Shared Function Compact(groups As List(Of QueryGroup), ByRef dropped As Integer) As List(Of QueryGroup)
            Dim result As New List(Of QueryGroup)()
            Dim seenGroups As New HashSet(Of String)(StringComparer.Ordinal)
            Dim total As Integer = 0
            For Each group As QueryGroup In groups
                Dim seenTerms As New HashSet(Of String)(StringComparer.Ordinal)
                Dim terms As New List(Of QueryTerm)()
                For Each term As QueryTerm In group.Alternatives
                    If seenTerms.Add(term.ToString()) Then terms.Add(term)
                Next
                Dim key As String = String.Join("|", terms.Select(Function(term) term.ToString()))
                If Not seenGroups.Add(key) Then Continue For
                Dim room As Integer = MaxTerms - total
                If terms.Count > room Then
                    dropped += terms.Count - Math.Max(room, 0)
                    If room <= 0 Then Continue For
                    terms = terms.Take(room).ToList()
                End If
                total += terms.Count
                result.Add(If(terms.Count = group.Alternatives.Count, group, New QueryGroup(terms)))
            Next
            Return result
        End Function

        ''' <summary>上限（<see cref="MaxTerms"/>）を超えたので捨てた語の数（0 なら、捨てていない）。</summary>
        Public ReadOnly Property DroppedTermCount As Integer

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
            Private ReadOnly _regexMode As Boolean
            Private ReadOnly _plain As Boolean

            Public Sub New(groups As List(Of QueryGroup), regexMode As Boolean, plain As Boolean)
                _groups = groups
                _regexMode = regexMode
                _plain = plain
            End Sub

            ''' <summary>語をまだ書き始めていない（文字も引用も <c>!</c> もない）。</summary>
            Public ReadOnly Property AtTermStart As Boolean
                Get
                    Return _text.Length = 0 AndAlso Not _quoted AndAlso Not _negated
                End Get
            End Property

            ''' <summary>書いている語が <c>ext:</c> で始まる（正規表現のボタンが ON でも、<c>|</c> は OR のまま。M3-33）。</summary>
            Public ReadOnly Property InExtension As Boolean
                Get
                    Return _text.Length >= QueryTerm.ExtensionPrefix.Length AndAlso
                           String.Equals(_text.ToString(0, QueryTerm.ExtensionPrefix.Length), QueryTerm.ExtensionPrefix, StringComparison.OrdinalIgnoreCase)
                End Get
            End Property

            ''' <summary>書いている語が正規表現（<c>re:</c> で始まる）。</summary>
            Public ReadOnly Property InRegex As Boolean
                Get
                    Return Not _plain AndAlso _text.Length >= QueryTerm.RegexPrefix.Length AndAlso String.Equals(_text.ToString(0, QueryTerm.RegexPrefix.Length), QueryTerm.RegexPrefix, StringComparison.OrdinalIgnoreCase)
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

            ''' <summary>
            ''' 書いていた語を終える。空なら捨てる。中身のない語（<see cref="QueryTerm.IsVacuous"/>）は、まとまりの区切りには数えて、語だけを捨てる
            ''' （<c>a ext:|b</c> は <c>a</c> と <c>b</c>。語だけのまとまりは閉じるときに捨てる）。
            ''' </summary>
            Public Sub EndTerm()
                If _text.Length > 0 Then
                    Dim term As New QueryTerm(_text.ToString(), _quoted, _negated, _regexMode, _plain)
                    If _current Is Nothing OrElse Not _joinNext Then
                        Finish()
                        _current = New List(Of QueryTerm)()
                    End If
                    If Not term.IsVacuous Then _current.Add(term)
                    _joinNext = False
                End If
                _text.Clear()
                _quoted = False
                _negated = False
            End Sub

            ''' <summary>今のまとまりを閉じる（語がなければ捨てる）。</summary>
            Public Sub Finish()
                If _current IsNot Nothing AndAlso _current.Count > 0 Then _groups.Add(New QueryGroup(_current))
                _current = Nothing
            End Sub

        End Class

    End Class

End Namespace
