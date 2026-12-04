Namespace Search

    ''' <summary>
    ''' 一致の質（02 §3.7、M1-65）。値が大きいほど良い。名前の一致の質で判定できない一致（パスを含む語、ワイルドカード、正規表現、<c>ext:</c>、
    ''' ピンの別名）は <see cref="Substring"/> と同じに扱う。あいまい一致（02 §3.6。M3-30）は部分一致より下で、並びではグループ 3 に入る。
    ''' </summary>
    Public Enum MatchQuality As Byte
        ''' <summary>一致しない。</summary>
        None = 0
        ''' <summary>あいまい一致（語の文字が、飛び飛びに順番どおり名前に含まれる。<see cref="FuzzyMatcher"/>）。</summary>
        Fuzzy = 1
        ''' <summary>部分一致（単語の途中で一致）。</summary>
        Substring = 2
        ''' <summary>単語の先頭で一致（<see cref="SubstringMatcher.IsWordStart"/>）。</summary>
        WordStart = 3
        ''' <summary>前方一致（名前の先頭で一致）。</summary>
        Prefix = 4
        ''' <summary>完全一致（名前全体か、ファイルなら最後の拡張子を除いた名前が語と同じ）。</summary>
        Exact = 5
    End Enum

End Namespace
