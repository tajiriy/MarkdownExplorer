Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' クエリを、索引の項目に当てる形にしたもの（04 §5、M1-65）。語には、索引と同じ正規化（<see cref="NameIndex.Normalizer"/>）をかけて比べる。
    ''' 読み取りのロックの中で作り、<see cref="GetPreparations"/> の下ごしらえをすべて済ませてから、同じロックの中で使う（正規化の設定の作り直しで索引の正規化が変わり、
    ''' 詰め直しで番号が変わるため。<see cref="IndexStore.Read"/>）。
    '''
    ''' 項目の一致の質は、満たした語の質のうち最も良いもの（07 §1 #47）。AND の語は入れ替えても結果が同じになるように、語の順には依らない。
    ''' 名前の一致の質で判定できない一致は、部分一致と同じ質にする（02 §3.7）。
    '''
    ''' 除外の語（02 §3.4、M1-69）は、除外でない語と同じ照合の結果を否定する。照合の対象は <see cref="QueryTerm.MatchesFullPath"/> で決める
    ''' （除外の名前の語はフルパスへの部分一致。除外のワイルドカード・<c>ext:</c>・<c>re:</c> は、除外でないときと同じ対象）。
    '''
    ''' ピンの別名（02 §4.2、M1-80）は、除外でない名前の語（区切り文字・ワイルドカードを含まない語）だけが、名前と同じく部分一致で当てる。
    ''' 名前に一致しなくても別名に一致すれば、部分一致の質で満たす（02 §3.7）。除外の語・パスを含む語・ワイルドカード・<c>ext:</c> は、別名を見ない
    ''' （07 §1 #63）。
    '''
    ''' あいまい一致（02 §3.6、M3-30）は、あいまい検索を使うとき、除外でない名前の語（区切り文字・ワイルドカードを含まない語）で、正規化した後の長さが
    ''' <see cref="FuzzyMatcher.MinimumLength"/> 以上のものだけが、名前（別名は見ない）に当てる。まとまり（AND）ごとに、ふつうの照合で満たさなければ、
    ''' あいまい一致を試す。どれかのまとまりをあいまい一致で満たした項目は、あいまい一致（<see cref="MatchQuality.Fuzzy"/>）とし、あいまい一致で満たした
    ''' まとまりのスコア（OR なら最も良いもの）の和をスコアにする。
    '''
    ''' フルパス照合（02 §3.4 の「フルパス」ボタン。M3-32a）では、すべての語をフルパスに当てる: 名前の語はフルパスへの部分一致（パスを含む語と同じ）、区切り文字を
    ''' 含まないワイルドカードは区切り文字の直後から末尾までの部分のどれか（またはフルパス全体）に <c>*</c>・<c>?</c> が区切り文字にも一致する形で
    ''' （07 §1 #49）、正規表現は表示用のフルパスに当てる。区切り文字を含むワイルドカード・<c>ext:</c>・除外の語は、ふだんと同じ。ピンの別名とあいまい一致は
    ''' 使わない（どちらも名前に当てるもの。07 §1 #63）。
    ''' </summary>
    Friend NotInheritable Class QueryMatcher

        ''' <summary>まとまり（AND）ごとの、語（OR）の照合。</summary>
        Private ReadOnly _groups As TermMatcher()()

        ''' <summary>あいまい一致を試す語があるか（なければ、ふつうの照合だけ）。</summary>
        Private ReadOnly _fuzzy As Boolean

        ''' <param name="aliases">ピンの別名（<see cref="PinAliases.Resolve"/>。同じ索引の項目の番号で引いたもの）。Nothing なら別名は見ない。</param>
        ''' <param name="fuzzy">あいまい検索を使うか（02 §3.6。設定で無効にできる）。</param>
        ''' <param name="fullPath">フルパス照合（すべての語をフルパスに当てる。02 §3.4。M3-32a）。</param>
        ''' <exception cref="SearchPatternException">正規表現の語のパターンが正しくない。</exception>
        Public Sub New(query As SearchQuery, normalizer As TextNormalizer, Optional aliases As IReadOnlyList(Of PinAlias) = Nothing, Optional fuzzy As Boolean = False,
                       Optional fullPath As Boolean = False)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            ' フルパス照合では、別名とあいまい一致を使わない（どちらも名前に当てるもの）
            If fullPath Then
                aliases = Nothing
                fuzzy = False
            End If
            _groups = query.Groups.Select(Function(group) group.Alternatives.Select(Function(term) Compile(term, normalizer, aliases, fuzzy, fullPath)).ToArray()).ToArray()
            _fuzzy = _groups.Any(Function(group) group.Any(Function(alternative) alternative.CanMatchFuzzy))
            HasRegex = query.Terms.Any(Function(term) term.Kind = TermKind.Regex)
        End Sub

        ''' <summary>正規表現の語があるか（あれば、走査の途中でも取り消しと時間の上限を見る。B-FT-05）。</summary>
        Public ReadOnly Property HasRegex As Boolean

        Private Shared Function Compile(term As QueryTerm, normalizer As TextNormalizer, aliases As IReadOnlyList(Of PinAlias), fuzzy As Boolean,
                                        fullPath As Boolean) As TermMatcher
            ' 除外の語は別名を見ない（除外の名前の語はフルパスに当てるので、そもそも別名の照合にならないが、念のため渡さない）。あいまい一致も試さない
            Dim matcher As TermMatcher = CompileTarget(term, normalizer, If(term.Negated, Nothing, aliases), fuzzy AndAlso Not term.Negated, fullPath)
            If term.Negated Then Return New NegatedTermMatcher(matcher)
            Return matcher
        End Function

        ''' <summary>語の照合（除外なら、否定する前のもの）。fuzzy なら、名前の語にあいまい一致も試させる（3 文字以上のとき）。</summary>
        Private Shared Function CompileTarget(term As QueryTerm, normalizer As TextNormalizer, aliases As IReadOnlyList(Of PinAlias), fuzzy As Boolean,
                                              fullPath As Boolean) As TermMatcher
            Select Case term.Kind
                Case TermKind.Name, TermKind.Path
                    Dim normalized As String = normalizer.Normalize(term.Argument)
                    ' フルパスに当てる語（パスを含む語と、除外の名前の語。フルパス照合ではすべて）。正規化した語に \ が残らなくても、フルパスへの部分一致として扱える
                    If term.MatchesFullPath OrElse fullPath Then Return New PathTermMatcher(New SubstringMatcher(normalized))
                    Dim fuzzyMatcher As FuzzyMatcher = If(fuzzy AndAlso normalized.Length >= FuzzyMatcher.MinimumLength, New FuzzyMatcher(normalized), Nothing)
                    Return New NameTermMatcher(New SubstringMatcher(normalized), aliases, fuzzyMatcher)
                Case TermKind.Wildcard
                    ' 区切り文字を含むか（フルパスに当てるか）は、正規化した後のパターンで決める（区切り文字の判定と正規化がずれても、例外にしない）
                    Return New WildcardTermMatcher(New WildcardMatcher(normalizer.Normalize(term.Argument)), fullPath)
                Case TermKind.Extension
                    ' 頭の点は正規化の前に外してあるが、正規化で点になる文字が残っていれば、ここでも外す（拡張子が空になれば、その拡張子は使わない）
                    Return New ExtensionTermMatcher(term.Extensions.Select(Function(extension) normalizer.Normalize(extension).TrimStart("."c)))
                Case TermKind.Regex
                    ' 正規化せず、表示用の名前に大文字小文字を区別せずに当てる（02 §3.4。M3-32）。別名は見ない
                    Return New RegexTermMatcher(term.Argument, fullPath)
            End Select
            Throw New NotSupportedException("まだ扱えない語です: " & term.ToString())
        End Function

        ''' <summary>
        ''' 走査の前の、語ごとの下ごしらえ（フォルダごとに 1 回だけ調べることなど）。語どうしは独立なので、呼び出し側が並列に呼んでよい
        ''' （パスを含む語・パスのワイルドカードが複数あると、1 つずつでは語の数だけ時間がかかる。M1-82）。cancellationToken は途中でも見る。
        ''' </summary>
        Public Function GetPreparations(index As NameIndex, cancellationToken As CancellationToken) As List(Of Action)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            Dim preparations As New List(Of Action)()
            For Each group As TermMatcher() In _groups
                For Each alternative As TermMatcher In group
                    Dim matcher As TermMatcher = alternative
                    preparations.Add(Sub() matcher.Prepare(index, cancellationToken))
                Next
            Next
            Return preparations
        End Function

        ''' <summary>カーソルの項目がクエリを満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。</summary>
        Public Function Match(entry As EntryCursor) As MatchQuality
            Dim fuzzyScore As Integer
            Return Match(entry, fuzzyScore)
        End Function

        ''' <summary>
        ''' カーソルの項目がクエリを満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。あいまい一致（<see cref="MatchQuality.Fuzzy"/>）なら、
        ''' fuzzyScore にスコアを入れる（ほかは 0）。
        ''' </summary>
        Public Function Match(entry As EntryCursor, ByRef fuzzyScore As Integer) As MatchQuality
            fuzzyScore = 0
            Dim best As MatchQuality = MatchQuality.Substring
            Dim fuzzy As Boolean = False
            Dim fuzzyTotal As Integer = 0
            For Each group As TermMatcher() In _groups
                Dim groupQuality As MatchQuality = MatchQuality.None
                ' OR のまとまりは、満たした語のうち最も良い質を取るので、すべての語を見る（完全一致なら打ち切る）
                For Each alternative As TermMatcher In group
                    Dim quality As MatchQuality = alternative.Match(entry)
                    If quality > groupQuality Then
                        groupQuality = quality
                        If quality = MatchQuality.Exact Then Exit For
                    End If
                Next
                If groupQuality = MatchQuality.None Then
                    ' ふつうの照合で満たさなければ、あいまい一致を試す（OR なら、最も良いスコア）
                    If Not _fuzzy Then Return MatchQuality.None
                    Dim found As Boolean = False
                    Dim groupScore As Integer = 0
                    For Each alternative As TermMatcher In group
                        Dim score As Integer
                        If alternative.CanMatchFuzzy AndAlso alternative.MatchFuzzy(entry, score) AndAlso (Not found OrElse score > groupScore) Then
                            found = True
                            groupScore = score
                        End If
                    Next
                    If Not found Then Return MatchQuality.None
                    fuzzy = True
                    fuzzyTotal += groupScore
                ElseIf groupQuality > best Then
                    best = groupQuality
                End If
            Next
            If fuzzy Then
                fuzzyScore = fuzzyTotal
                Return MatchQuality.Fuzzy
            End If
            Return best
        End Function

    End Class

End Namespace
