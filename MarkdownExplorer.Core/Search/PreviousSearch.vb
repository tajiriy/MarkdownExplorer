Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' インクリメンタル最適化（04 §5、M1-81）のための、前回の検索。次の検索が 04 §5 の条件をすべて満たせば（<see cref="CanRefine"/>）、
    ''' 次の検索のヒットは前回のヒット（<see cref="Hits"/>）に含まれるので、前回のヒットだけを照合し直せばよい（<see cref="NameSearcher.Refine"/>）。
    ''' 作った後は変わらないので、複数のスレッドから読んでよい。
    '''
    ''' 条件（04 §5）:
    ''' - 前回も今回も、クエリが除外・OR・ワイルドカード・<c>ext:</c>・正規表現を含まない（名前の語とパスを含む語の AND だけ）。
    ''' - 前回の語のそれぞれを、今回の同じ種類の語のどれかが含む（正規化した後で、序数で比べる）。語を後ろに延長した、AND の語を足した、は
    '''   どちらもこれに当たる。名前の語は名前か別名への部分一致、パスを含む語はフルパスへの部分一致なので、今回の語を含む名前・パスは前回の語も含む。
    ''' - 同じ索引の置き場所（<see cref="IndexStore"/>）・同じ版・同じ正規化。
    ''' - モード・範囲・Markdown の拡張子（モードが Markdown のとき）が同じ。
    ''' - 利用実績・ピンの写しの有無が同じで、ピン・別名が変わった回数（<see cref="QuickAccess.QuickAccessSnapshot.PinsVersion"/>）が同じ
    '''   （別名も名前の語で探すため。M1-80。利用実績の変化は並びだけを変えるので、照合し直した後で並べ直せばよい）。
    ''' - 前回のヒットはすべて持っている（<see cref="NameSearchResult.Hits"/> は表示の上限で切らない）。範囲が索引の対象外だった検索は使わない。
    ''' - あいまい検索を使うかが同じで、使うなら、前回の名前の語が短く（<see cref="FuzzyMatcher.MinimumLength"/> 未満）あいまい一致が働かなかったのに、それを
    '''   含む今回の語では働く、ということがない（語が 2 文字から 3 文字になると、あいまい一致が新たに加わるため。M3-30）。前回の語があいまい一致したなら、
    '''   それを含む今回の語のあいまい一致の文字は、前回の語の文字も順番どおりに含むので、前回のヒットに入っている。
    ''' - フルパス照合（M3-32a）の ON／OFF が同じ（名前の語の照合の対象が、名前かフルパスかで変わるため）。
    ''' </summary>
    Friend NotInheritable Class PreviousSearch

        Private ReadOnly _store As IndexStore
        Private ReadOnly _version As Long
        Private ReadOnly _index As NameIndex
        Private ReadOnly _normalizer As TextNormalizer
        Private ReadOnly _terms As NormalizedTerm()
        Private ReadOnly _mode As SearchMode
        Private ReadOnly _scopePath As String
        Private ReadOnly _scopeChildrenOnly As Boolean
        Private ReadOnly _markdownExtensions As String()
        Private ReadOnly _hasQuickAccess As Boolean
        Private ReadOnly _pinsVersion As Long
        Private ReadOnly _fuzzy As Boolean
        Private ReadOnly _fullPath As Boolean

        Private Sub New(store As IndexStore, version As Long, index As NameIndex, terms As NormalizedTerm(), options As SearchOptions, hits As IReadOnlyList(Of SearchHit))
            _store = store
            _version = version
            _index = index
            _normalizer = index.Normalizer
            _terms = terms
            _mode = options.Mode
            _scopePath = options.ScopePath
            _scopeChildrenOnly = options.ScopeChildrenOnly
            _markdownExtensions = CopyExtensions(options)
            _hasQuickAccess = options.QuickAccess IsNot Nothing
            _pinsVersion = If(options.QuickAccess Is Nothing, 0L, options.QuickAccess.PinsVersion)
            ' あいまい一致が実際に働くか（フルパス照合では使わない）
            _fuzzy = options.Fuzzy AndAlso Not options.FullPath
            _fullPath = options.FullPath
            Me.Hits = hits
        End Sub

        ''' <summary>前回のヒット（番号の小さい順。表示の上限で切らない）。</summary>
        Public ReadOnly Property Hits As IReadOnlyList(Of SearchHit)

        ''' <summary>
        ''' 走査し終えた検索を、次の検索の前回として覚える。store の読み取りのロックの中で、検索したのと同じ索引・版で呼ぶ。
        ''' 次の検索を絞り込みに使えないもの（空のクエリ、除外・OR・ワイルドカード・<c>ext:</c>・正規表現を含むクエリ、範囲が索引の対象外）なら Nothing。
        ''' </summary>
        Public Shared Function Create(store As IndexStore, version As Long, index As NameIndex, query As SearchQuery, options As SearchOptions,
                                      result As NameSearchResult) As PreviousSearch
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If result Is Nothing Then Throw New ArgumentNullException(NameOf(result))
            If result.ScopeNotIndexed Then Return Nothing
            Dim terms As NormalizedTerm() = NormalizeTerms(query, index.Normalizer)
            If terms Is Nothing Then Return Nothing
            Return New PreviousSearch(store, version, index, terms, If(options, New SearchOptions()), result.Hits)
        End Function

        ''' <summary>
        ''' 今回の検索（store・版・索引・クエリ・条件）が、前回のヒットだけを照合し直せば済むか（04 §5 の条件をすべて満たすか）。
        ''' store の読み取りのロックの中で、検索するのと同じ索引・版で呼ぶ。
        ''' </summary>
        Public Function CanRefine(store As IndexStore, version As Long, index As NameIndex, query As SearchQuery, options As SearchOptions) As Boolean
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If options Is Nothing Then options = New SearchOptions()
            ' 同じ置き場所・同じ版・同じ正規化（版は置き場所ごとに 0 から数えるので、置き場所を取り替えると同じ値になりうる）
            If store IsNot _store OrElse version <> _version OrElse index IsNot _index OrElse index.Normalizer IsNot _normalizer Then Return False
            If options.Mode <> _mode Then Return False
            If Not String.Equals(options.ScopePath, _scopePath, StringComparison.OrdinalIgnoreCase) Then Return False
            If options.ScopePath IsNot Nothing AndAlso options.ScopeChildrenOnly <> _scopeChildrenOnly Then Return False
            If _mode = SearchMode.Markdown AndAlso Not CopyExtensions(options).SequenceEqual(_markdownExtensions, StringComparer.OrdinalIgnoreCase) Then Return False
            If (options.QuickAccess IsNot Nothing) <> _hasQuickAccess Then Return False
            If options.QuickAccess IsNot Nothing AndAlso options.QuickAccess.PinsVersion <> _pinsVersion Then Return False
            If (options.Fuzzy AndAlso Not options.FullPath) <> _fuzzy Then Return False
            ' フルパス照合の ON／OFF で、名前の語の照合の対象（名前かフルパスか）が変わる（M3-32a）
            If options.FullPath <> _fullPath Then Return False
            Dim terms As NormalizedTerm() = NormalizeTerms(query, index.Normalizer)
            If terms Is Nothing Then Return False
            ' 前回の語のそれぞれを、今回の同じ種類の語のどれかが含む（あいまい検索を使うなら、前回の名前の語であいまい一致が働かなかったのに、今回の語では
            ' 働くものは含むとみなさない）
            For Each previous As NormalizedTerm In _terms
                Dim covered As Boolean = False
                For Each current As NormalizedTerm In terms
                    If _fuzzy AndAlso current.Kind = TermKind.Name AndAlso previous.Text.Length < FuzzyMatcher.MinimumLength AndAlso
                       current.Text.Length >= FuzzyMatcher.MinimumLength Then Continue For
                    If current.Kind = previous.Kind AndAlso current.Text.IndexOf(previous.Text, StringComparison.Ordinal) >= 0 Then
                        covered = True
                        Exit For
                    End If
                Next
                If Not covered Then Return False
            Next
            Return True
        End Function

        ''' <summary>
        ''' クエリが名前の語とパスを含む語の AND だけなら、語ごとに種類と正規化した語を返す。空のクエリ、除外・OR・ワイルドカード・<c>ext:</c>・
        ''' 正規表現を含むクエリなら Nothing（文字を足すとヒットが増えることがある。<c>*.m</c> → <c>*.md</c>、<c>ext:md</c> → <c>ext:md;txt</c> など）。
        ''' </summary>
        Private Shared Function NormalizeTerms(query As SearchQuery, normalizer As TextNormalizer) As NormalizedTerm()
            If query.IsEmpty Then Return Nothing
            Dim terms As New List(Of NormalizedTerm)()
            For Each group As QueryGroup In query.Groups
                If group.Alternatives.Count <> 1 Then Return Nothing
                Dim term As QueryTerm = group.Alternatives(0)
                If term.Negated OrElse (term.Kind <> TermKind.Name AndAlso term.Kind <> TermKind.Path) Then Return Nothing
                terms.Add(New NormalizedTerm(term.Kind, normalizer.Normalize(term.Argument)))
            Next
            Return terms.ToArray()
        End Function

        ''' <summary>Markdown の拡張子の写し（モードが Markdown のときだけ使う。呼び出し側が後で書き換えても変わらないように写す）。</summary>
        Private Shared Function CopyExtensions(options As SearchOptions) As String()
            If options.MarkdownExtensions Is Nothing Then Return Array.Empty(Of String)()
            Return options.MarkdownExtensions.ToArray()
        End Function

        ''' <summary>語の種類と、正規化した語。</summary>
        Private Structure NormalizedTerm

            Public Sub New(kind As TermKind, text As String)
                Me.Kind = kind
                Me.Text = text
            End Sub

            Public ReadOnly Property Kind As TermKind
            Public ReadOnly Property Text As String

        End Structure

    End Class

End Namespace
