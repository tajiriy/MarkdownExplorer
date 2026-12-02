Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' クエリを、索引の項目に当てる形にしたもの（04 §5、M1-65）。語には、索引と同じ正規化（<see cref="NameIndex.Normalizer"/>）をかけて比べる。
    ''' 読み取りのロックの中で作り、同じロックの中で使う（正規化の設定の作り直しで、索引の正規化が変わるため。<see cref="IndexStore.Read"/>）。
    '''
    ''' 項目の一致の質は、満たした語の質のうち最も良いもの（07 §1 #47）。AND の語は入れ替えても結果が同じになるように、語の順には依らない。
    ''' 名前の一致の質で判定できない一致は、部分一致と同じ質にする（02 §3.7）。
    '''
    ''' 今扱える語は、名前に当てる部分一致の語（除外でないもの）だけ。ほかの種類は、後のタスク（M1-66〜M1-69）で足す。
    ''' </summary>
    Friend NotInheritable Class QueryMatcher

        ''' <summary>まとまり（AND）ごとの、語（OR）の照合。</summary>
        Private ReadOnly _groups As TermMatcher()()

        ''' <exception cref="NotSupportedException">まだ扱えない種類の語がある。</exception>
        Public Sub New(query As SearchQuery, normalizer As TextNormalizer)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            _groups = query.Groups.Select(Function(group) group.Alternatives.Select(Function(term) Compile(term, normalizer)).ToArray()).ToArray()
        End Sub

        Private Shared Function Compile(term As QueryTerm, normalizer As TextNormalizer) As TermMatcher
            If term.Kind = TermKind.Name AndAlso Not term.Negated Then Return New NameTermMatcher(New SubstringMatcher(normalizer.Normalize(term.Argument)))
            Throw New NotSupportedException("まだ扱えない語です: " & term.ToString())
        End Function

        ''' <summary>カーソルの項目がクエリを満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。</summary>
        Public Function Match(entry As EntryCursor) As MatchQuality
            Dim best As MatchQuality = MatchQuality.Substring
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
                If groupQuality = MatchQuality.None Then Return MatchQuality.None
                If groupQuality > best Then best = groupQuality
            Next
            Return best
        End Function

    End Class

    ''' <summary>語 1 つの照合（04 §5）。状態を持たず、複数のスレッドから同時に使ってよい。</summary>
    Friend MustInherit Class TermMatcher

        ''' <summary>カーソルの項目が語を満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。</summary>
        Public MustOverride Function Match(entry As EntryCursor) As MatchQuality

    End Class

    ''' <summary>名前に当てる部分一致の語（M1-65）。</summary>
    Friend NotInheritable Class NameTermMatcher
        Inherits TermMatcher

        Private ReadOnly _matcher As SubstringMatcher

        Public Sub New(matcher As SubstringMatcher)
            _matcher = matcher
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            Return _matcher.Match(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength,
                                  entry.DisplayChars, entry.DisplayStart, entry.DisplayLength, (entry.Flags And EntryFlags.Directory) = 0)
        End Function

    End Class

    ''' <summary>
    ''' 走査中の項目（検索のスレッドごとに 1 つ。複数のスレッドで共有しない）。<see cref="NameIndex.GetEntryChunk"/> の塊と、その中の位置を持ち、
    ''' 名前プールの中の名前の場所を引いておく。
    ''' </summary>
    Friend NotInheritable Class EntryCursor

        Private ReadOnly _index As NameIndex
        Private _entries As EntryChunk
        Private _position As Integer

        Public Sub New(index As NameIndex)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            _index = index
        End Sub

        ''' <summary>走査する塊を替える。</summary>
        Public Sub SetChunk(entries As EntryChunk)
            _entries = entries
        End Sub

        ''' <summary>塊の中の position 番目の項目へ移る。</summary>
        Public Sub MoveTo(position As Integer)
            _position = position
            Parent = _entries.Parents(position)
            Flags = _entries.Flags(position)
            Dim offset As Integer = _entries.NormalizedOffsets(position)
            NormalizedChars = _index.NormalizedNames.GetChunk(offset >> NamePool.ChunkShift)
            NormalizedStart = offset And (NamePool.ChunkSize - 1)
            NormalizedLength = _entries.NormalizedLengths(position)
            Dim nameOffset As Integer = _entries.NameOffsets(position)
            DisplayChars = _index.Names.GetChunk(nameOffset >> NamePool.ChunkShift)
            DisplayStart = nameOffset And (NamePool.ChunkSize - 1)
            DisplayLength = _entries.NameLengths(position)
        End Sub

        ''' <summary>項目の番号。</summary>
        Public ReadOnly Property EntryIndex As Integer
            Get
                Return _entries.Start + _position
            End Get
        End Property

        ''' <summary>親の番号（ルートは -1）。</summary>
        Public Parent As Integer

        ''' <summary>属性。</summary>
        Public Flags As EntryFlags

        ''' <summary>検索用の名前がある名前プールの塊と、その中の位置・長さ。</summary>
        Public NormalizedChars As Char()
        Public NormalizedStart As Integer
        Public NormalizedLength As Integer

        ''' <summary>表示用の名前がある名前プールの塊と、その中の位置・長さ。</summary>
        Public DisplayChars As Char()
        Public DisplayStart As Integer
        Public DisplayLength As Integer

    End Class

End Namespace
