Namespace Search

    ''' <summary>
    ''' 一致の質（02 §3.7、M1-65）。値が大きいほど良い。名前の一致の質で判定できない一致（パスを含む語、ワイルドカード、正規表現、<c>ext:</c>、
    ''' ピンの別名）は <see cref="Substring"/> と同じに扱う。
    ''' </summary>
    Public Enum MatchQuality As Byte
        ''' <summary>一致しない。</summary>
        None = 0
        ''' <summary>部分一致（単語の途中で一致）。</summary>
        Substring = 1
        ''' <summary>単語の先頭で一致（<see cref="SubstringMatcher.IsWordStart"/>）。</summary>
        WordStart = 2
        ''' <summary>前方一致（名前の先頭で一致）。</summary>
        Prefix = 3
        ''' <summary>完全一致（名前全体か、ファイルなら最後の拡張子を除いた名前が語と同じ）。</summary>
        Exact = 4
    End Enum

End Namespace
