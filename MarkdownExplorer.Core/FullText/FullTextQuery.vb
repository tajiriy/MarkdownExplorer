Imports System.Text
Imports MarkdownExplorer.Core.Search

Namespace FullText

    ''' <summary>
    ''' 本文検索のクエリ（02 §3.4・§3.9。M3-04）。名前検索と同じ解析（<see cref="SearchQuery"/>。AND・OR・除外・<c>"語句"</c>）を、本文索引の検索の形にする。
    '''
    ''' - 語はすべて文字として扱う（ワイルドカード・正規表現は非対応なので、<c>*</c>・<c>?</c>・<c>ext:</c>・<c>re:</c> も文字）。NFKC 正規化だけをかける
    '''   （本文と同じ。英字の大文字小文字は trigram が区別しない）。
    ''' - 3 文字以上の語は FTS5 の <c>MATCH</c>（語は引用し、<c>"</c> は 2 つにする）。1〜2 文字の語を含むまとまりは、まとまりの語をすべて <c>LIKE</c> にする
    '''   （<see cref="LikeGroups"/>。FTS5 の <c>MATCH</c> は、OR の中で <c>LIKE</c> と混ぜられないため。M3-05）。1〜2 文字の除外の語も <c>NOT LIKE</c>
    '''   （<see cref="LikeExclusions"/>）。
    ''' - 除外の語は本文に当てる（<c>NOT</c>）。区切り文字を含む除外の語だけは、パスに当てる（<see cref="ExcludedPaths"/>。04 §6）。OR の中の除外は扱わない
    '''   （本文検索では使い道が少なく、FTS5 の式にしにくいため。<see cref="DroppedTerms"/> に入れる）。
    ''' - 区切り文字だけの除外の語（<c>!\</c>・<c>!/</c>）は扱わない（すべての文書を除いてしまい、入力の途中で結果が消えるため。<see cref="DroppedTerms"/>）。
    ''' - 語の長さは Unicode の文字（コードポイント）で数える（trigram と同じ。サロゲートペアの絵文字は 1 文字）。
    ''' - ひらがな／カタカナの同一視（02 §3.5。設定 Search.UnifyKana）が ON なら、検索・除外に使う語を、そのままの表記・すべてひらがな・すべてカタカナの
    '''   OR に展開する（<see cref="Forms"/>。本文はかなをそろえずに格納しているため。04 §6。M3-06）。語の中でひらがなとカタカナが混ざった本文は、語を
    '''   同じ混ざり方で打ったときだけ見つかる（02 §3.9 の制約）。
    ''' - 除外でない語が 1 つもなければ（除外の語だけ・語が空）、語が残らないとき（02 §3.1）と同じに扱う（<see cref="IsVacuous"/>）。
    ''' </summary>
    Public NotInheritable Class FullTextQuery

        ''' <summary>trigram の索引で探せる語の長さの下限。</summary>
        Public Const MinMatchLength As Integer = 3

        Private Sub New(unifyKana As Boolean)
            Me.UnifyKana = unifyKana
        End Sub

        ''' <summary>ひらがな／カタカナを同一視する（語を両方の表記に展開する）。</summary>
        Public ReadOnly Property UnifyKana As Boolean

        ''' <summary>
        ''' AND でつなぐまとまり（それぞれ、OR でつなぐ語。除外でない語だけ）。
        ''' </summary>
        Public ReadOnly Property Groups As New List(Of List(Of String))()

        ''' <summary>本文に当てる除外の語（NFKC 済み）。</summary>
        Public ReadOnly Property ExcludedTerms As New List(Of String)()

        ''' <summary>パスに当てる除外の語（区切り文字を含む。NFKC 済み）。</summary>
        Public ReadOnly Property ExcludedPaths As New List(Of String)()

        ''' <summary>扱わなかった語（OR の中の除外など）。</summary>
        Public ReadOnly Property DroppedTerms As New List(Of String)()

        ''' <summary>除外でない語がない（検索しない）。</summary>
        Public ReadOnly Property IsVacuous As Boolean
            Get
                Return Groups.Count = 0
            End Get
        End Property

        ''' <summary>MATCH で探すまとまり（語がすべて 3 文字以上。かなを展開した後）。</summary>
        Public ReadOnly Property MatchGroups As IEnumerable(Of List(Of String))
            Get
                Return Groups.Where(Function(group) group.All(Function(term) CharCount(term) >= MinMatchLength)).Select(AddressOf Expand)
            End Get
        End Property

        ''' <summary>LIKE で探すまとまり（1〜2 文字の語を含む。まとまりの語はすべて LIKE にする。かなを展開した後。M3-05）。</summary>
        Public ReadOnly Property LikeGroups As IEnumerable(Of List(Of String))
            Get
                Return Groups.Where(Function(group) group.Any(Function(term) CharCount(term) < MinMatchLength)).Select(AddressOf Expand)
            End Get
        End Property

        ''' <summary>MATCH の式に入れる除外の語（3 文字以上。かなを展開した後）。</summary>
        Public ReadOnly Property MatchExclusions As IEnumerable(Of String)
            Get
                Return Expand(ExcludedTerms.Where(Function(term) CharCount(term) >= MinMatchLength))
            End Get
        End Property

        ''' <summary>NOT LIKE で外す除外の語（1〜2 文字。かなを展開した後。M3-05）。</summary>
        Public ReadOnly Property LikeExclusions As IEnumerable(Of String)
            Get
                Return Expand(ExcludedTerms.Where(Function(term) CharCount(term) < MinMatchLength))
            End Get
        End Property

        ''' <summary>パスに当てる除外の語（かなを展開した後）。</summary>
        Public ReadOnly Property PathExclusions As IEnumerable(Of String)
            Get
                Return Expand(ExcludedPaths)
            End Get
        End Property

        ''' <summary>強調する語（除外でない語。かなを展開する前の形。開いたときの強調・抜粋の強調に使う。02 §3.9・04 §6）。</summary>
        Public ReadOnly Property HighlightTerms As IEnumerable(Of String)
            Get
                Return Groups.SelectMany(Function(group) group).Distinct(StringComparer.OrdinalIgnoreCase)
            End Get
        End Property

        ''' <summary>text を本文検索のクエリにする。unifyKana は、ひらがな／カタカナを同一視するか（設定 Search.UnifyKana）。</summary>
        Public Shared Function Parse(text As String, unifyKana As Boolean) As FullTextQuery
            Dim result As New FullTextQuery(unifyKana)
            Dim query As SearchQuery = SearchQuery.Parse(text, False, plain:=True)
            For Each group As QueryGroup In query.Groups
                Dim alternatives As New List(Of String)()
                For Each term As QueryTerm In group.Alternatives
                    Dim normalized As String = TextNormalizer.NormalizeNfkc(term.Text)
                    If normalized.Length = 0 Then Continue For
                    If term.Negated Then
                        If group.Alternatives.Count > 1 Then
                            result.DroppedTerms.Add(normalized)
                        ElseIf term.Kind = TermKind.Path OrElse (term.Kind = TermKind.Wildcard AndAlso term.AgainstPath) Then
                            If normalized.Trim("\"c, "/"c).Length = 0 Then
                                result.DroppedTerms.Add(normalized)
                            Else
                                result.ExcludedPaths.Add(normalized)
                            End If
                        Else
                            result.ExcludedTerms.Add(normalized)
                        End If
                    Else
                        alternatives.Add(normalized)
                    End If
                Next
                If alternatives.Count > 0 Then result.Groups.Add(alternatives)
            Next
            Return result
        End Function

        ''' <summary>
        ''' FTS5 の MATCH の式（<see cref="MatchGroups"/> と <see cref="MatchExclusions"/>。MATCH で探すまとまりがなければ Nothing）。
        ''' </summary>
        Public Function MatchExpression() As String
            Dim parts As New List(Of String)()
            For Each group As List(Of String) In MatchGroups
                If group.Count = 1 Then
                    parts.Add(Phrase(group(0)))
                Else
                    parts.Add("(" & String.Join(" OR ", group.Select(AddressOf Phrase)) & ")")
                End If
            Next
            If parts.Count = 0 Then Return Nothing
            Dim expression As String = String.Join(" AND ", parts)
            For Each term As String In MatchExclusions
                expression = "(" & expression & ") NOT " & Phrase(term)
            Next
            Return expression
        End Function

        ''' <summary>
        ''' MATCH で探すまとまりがないとき（LIKE だけで探すとき）に、3 文字以上の除外の語で外す文書を探す MATCH の式（<c>"a" OR "b"</c>。除外の語が
        ''' なければ Nothing）。FTS5 の NOT は 2 項なので、外す側を別に探す（<c>rowid NOT IN (… MATCH …)</c>）。
        ''' </summary>
        Public Function ExclusionExpression() As String
            Dim terms As List(Of String) = MatchExclusions.ToList()
            If terms.Count = 0 Then Return Nothing
            Return String.Join(" OR ", terms.Select(AddressOf Phrase))
        End Function

        ''' <summary>
        ''' term の表記（そのまま・すべてひらがな・すべてカタカナ。重なりは除く）。かなを同一視しないとき・かなを含まない語は、そのままの 1 つ。
        ''' </summary>
        Public Function Forms(term As String) As IEnumerable(Of String)
            If term Is Nothing Then Throw New ArgumentNullException(NameOf(term))
            If Not UnifyKana Then Return {term}
            Return {term, TextNormalizer.ToHiragana(term), TextNormalizer.ToKatakana(term)}.Distinct(StringComparer.Ordinal)
        End Function

        Private Function Expand(terms As IEnumerable(Of String)) As List(Of String)
            Return terms.SelectMany(AddressOf Forms).Distinct(StringComparer.Ordinal).ToList()
        End Function

        ''' <summary>語を、<c>LIKE '%語%' ESCAPE '\'</c> の型にする（<c>\</c>・<c>%</c>・<c>_</c> は <c>\</c> でエスケープする）。</summary>
        Public Shared Function LikePattern(term As String) As String
            If term Is Nothing Then Throw New ArgumentNullException(NameOf(term))
            Dim builder As New StringBuilder("%", term.Length + 4)
            For Each c As Char In term
                If c = "\"c OrElse c = "%"c OrElse c = "_"c Then builder.Append("\"c)
                builder.Append(c)
            Next
            Return builder.Append("%"c).ToString()
        End Function

        ''' <summary>文字の数（コードポイント。サロゲートペアは 1 文字。trigram の数え方に合わせる）。</summary>
        Friend Shared Function CharCount(term As String) As Integer
            Dim count As Integer = term.Length
            For i As Integer = 0 To term.Length - 2
                If Char.IsSurrogatePair(term(i), term(i + 1)) Then count -= 1
            Next
            Return count
        End Function

        ''' <summary>語を FTS5 の語句にする（引用し、<c>"</c> は 2 つにする。対象の列は title と body）。</summary>
        Private Shared Function Phrase(term As String) As String
            Return """" & term.Replace("""", """""") & """"
        End Function

    End Class

End Namespace
