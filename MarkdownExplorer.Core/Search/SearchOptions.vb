Imports MarkdownExplorer.Core.Settings

Namespace Search

    ''' <summary>
    ''' 検索の範囲（02 §3.3）。数はエクスプローラウィンドウの範囲の選択肢の順（全体・このフォルダ以下・このフォルダ直下。M4-03）。
    ''' 設定（前回の範囲）には名前で書く。
    ''' </summary>
    Public Enum SearchScope
        ''' <summary>全体（全ルート）。</summary>
        All = 0
        ''' <summary>このフォルダ以下（表示中のフォルダの配下）。</summary>
        Subtree = 1
        ''' <summary>このフォルダ直下（表示中のフォルダの直下の項目だけ。M4-02）。</summary>
        Children = 2
    End Enum

    ''' <summary>
    ''' 検索のモード（02 §3.2、M1-70）。<see cref="Body"/>（Markdown の本文の全文検索。M3-08）は名前索引ではなく本文索引で探す（名前検索には渡さない）。
    ''' </summary>
    Public Enum SearchMode
        ''' <summary>フォルダとファイル。</summary>
        All
        ''' <summary>フォルダだけ。</summary>
        Folders
        ''' <summary>ファイルだけ。</summary>
        Files
        ''' <summary>Markdown の拡張子（02 §1）のファイルだけ。</summary>
        Markdown
        ''' <summary>本文（Markdown の本文の全文検索。本文索引で探す。02 §3.9、M3-08）。</summary>
        Body
    End Enum

    ''' <summary>検索結果の並べ方（02 §3.7、M1-85a）。</summary>
    Public Enum SearchSortColumn
        ''' <summary>関連度順（02 §3.7 のグループと一致の質。<see cref="HitRanker"/>）。</summary>
        Relevance
        Name
        ''' <summary>場所（親のフォルダ）。</summary>
        Location
        ''' <summary>更新日時。</summary>
        Modified
        Size
    End Enum

    ''' <summary>名前検索の条件（クエリのほか。02 §3.2・§3.3、M1-70）。</summary>
    Public NotInheritable Class SearchOptions

        ''' <summary>モード。</summary>
        Public Property Mode As SearchMode = SearchMode.All

        ''' <summary>
        ''' Markdown の拡張子（<c>.md</c> の形。<see cref="GeneralSettings.MarkdownExtensions"/>）。モードが <see cref="SearchMode.Markdown"/> のときに使う。
        ''' 既定は設定の既定値。
        ''' </summary>
        Public Property MarkdownExtensions As IReadOnlyList(Of String) = New GeneralSettings().MarkdownExtensions

        ''' <summary>
        ''' 範囲（「このフォルダ以下」。02 §3.3）。このフォルダの配下（フォルダ自身は含めない）だけを探す。Nothing なら全体（全ルート）。
        ''' 索引にないフォルダなら <see cref="NameSearchResult.ScopeNotIndexed"/> が True で、その中にある別のルートの木だけを探す（なければ結果は空。M1-88）。
        ''' 中身を索引しないフォルダ（中身を除外・階層制限の末端・再解析ポイント）かどうかは、除外ルールが要るので <see cref="Index.IndexService.GetScopeCoverage"/> で求める。
        ''' </summary>
        Public Property ScopePath As String

        ''' <summary>
        ''' 範囲を「このフォルダ直下」にする（02 §3.3、M4-02）。True なら <see cref="ScopePath"/> の直下の項目だけを探す（直下にあるサブルートは、
        ''' フォルダ自身だけを出し、中身は出さない）。<see cref="ScopePath"/> が Nothing なら効かない。
        ''' </summary>
        Public Property ScopeChildrenOnly As Boolean

        ''' <summary>
        ''' 利用実績・ピン（<see cref="QuickAccess.QuickAccessRanking.GetSnapshot"/>）。あれば、利用実績のあるものとピン留めしたものを先に並べる
        ''' （02 §3.7 のグループ 1）。Nothing ならグループ 1 はない。
        ''' </summary>
        Public Property QuickAccess As QuickAccess.QuickAccessSnapshot

        ''' <summary>
        ''' 並べ方（02 §3.7）。関連度順のほかは、すべての一致からその列の順で上位を選ぶ（<see cref="ColumnRanker"/>。M1-85a）。
        ''' 絞り込みの結果は変わらない（インクリメンタル最適化の条件にも入らない）。
        ''' </summary>
        Public Property SortColumn As SearchSortColumn = SearchSortColumn.Relevance

        ''' <summary>列の順を逆（降順）にする（関連度順では使わない）。</summary>
        Public Property SortDescending As Boolean

        ''' <summary>
        ''' あいまい検索を使う（02 §3.6。名前の語が 3 文字以上のとき、部分一致しない項目にもあいまい一致を試し、並びのグループ 3 に入れる。M3-30）。
        ''' 既定は使わない（画面は設定の値を渡す）。インクリメンタル最適化の条件に入る（<see cref="PreviousSearch.CanRefine"/>）。
        ''' </summary>
        Public Property Fuzzy As Boolean

        ''' <summary>
        ''' フルパス照合（02 §3.4 の「フルパス」ボタン。M3-32a）: すべての語を、ワイルドカード・正規表現も含めてフルパスに当てる（<see cref="QueryMatcher"/>）。
        ''' ピンの別名とあいまい一致は使わない。インクリメンタル最適化の条件に入る（<see cref="PreviousSearch.CanRefine"/>）。
        ''' </summary>
        Public Property FullPath As Boolean

        ''' <summary>並べて返す件数の上限（<see cref="NameSearchResult.Top"/>。02 §3.1 の表示の上限 1,000 件）。0 以上。</summary>
        Public Property Limit As Integer = 1000

        ''' <summary>
        ''' 正規表現の語がある検索の、全体の時間の上限（既定 3 秒。<see cref="Search.RegexPattern.MatchTimeout"/> は照合 1 回ごとの上限で、100 万件では足し合わせて
        ''' 大きくなるため。B-FT-05・B-FT-14）。超えたら <see cref="System.Text.RegularExpressions.RegexMatchTimeoutException"/>（照合の時間切れと同じ扱い）。
        ''' </summary>
        Public Property RegexBudget As TimeSpan = TimeSpan.FromSeconds(3)

        ''' <summary>
        ''' 走査に使うスレッドの数の上限（<see cref="System.Threading.Tasks.ParallelOptions.MaxDegreeOfParallelism"/>）。-1（制限しない）か 1 以上。
        ''' </summary>
        Public Property MaxDegreeOfParallelism As Integer = -1

    End Class

    ''' <summary>名前検索の結果（M1-70・M1-72）。項目の番号は、検索したのと同じ読み取りのロックの中で使う。</summary>
    Public NotInheritable Class NameSearchResult

        Friend Sub New(hits As List(Of SearchHit), top As List(Of SearchHit), scopeNotIndexed As Boolean)
            ' 前回のヒットとして次の検索でも使うので（インクリメンタル最適化）、読み取り専用で渡す
            Me.Hits = hits.AsReadOnly()
            Me.Top = top
            Me.ScopeNotIndexed = scopeNotIndexed
        End Sub

        ''' <summary>一致したすべての項目（番号の小さい順。表示の上限で切らない。インクリメンタル最適化〔04 §5〕で、前回のヒットとして使う）。</summary>
        Public ReadOnly Property Hits As IReadOnlyList(Of SearchHit)

        ''' <summary>一致した項目のうち、並びの先頭から <see cref="SearchOptions.Limit"/> 件（02 §3.7 の順に並べたもの。<see cref="HitRanker"/>）。</summary>
        Public ReadOnly Property Top As List(Of SearchHit)

        ''' <summary>一致した項目の総数（02 §3.1 で、表示の上限とあわせて出す）。</summary>
        Public ReadOnly Property TotalCount As Integer
            Get
                Return Hits.Count
            End Get
        End Property

        ''' <summary>
        ''' 範囲のフォルダが索引にない（ルートの外、除外・階層制限の範囲。02 §3.3）。このとき <see cref="Hits"/> は、範囲の中にある別のルートの木の項目だけ
        ''' （なければ空。M1-88）。表示する状況（対象外・一部だけが対象）は <see cref="Index.IndexService.GetScopeCoverage"/> で求める。
        ''' </summary>
        Public ReadOnly Property ScopeNotIndexed As Boolean

    End Class

End Namespace
