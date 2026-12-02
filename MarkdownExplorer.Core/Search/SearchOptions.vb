Imports MarkdownExplorer.Core.Settings

Namespace Search

    ''' <summary>
    ''' 名前検索のモード（02 §3.2、M1-70）。本文検索（Markdown の本文の全文検索）は名前索引ではなく本文索引で行うので、ここには含めない。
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
        ''' 索引にないフォルダなら、結果は空で <see cref="NameSearchResult.ScopeNotIndexed"/> が True。
        ''' </summary>
        Public Property ScopePath As String

        ''' <summary>
        ''' 走査に使うスレッドの数の上限（<see cref="System.Threading.Tasks.ParallelOptions.MaxDegreeOfParallelism"/>）。-1（制限しない）か 1 以上。
        ''' </summary>
        Public Property MaxDegreeOfParallelism As Integer = -1

    End Class

    ''' <summary>名前検索の結果（M1-70）。</summary>
    Public NotInheritable Class NameSearchResult

        Friend Sub New(hits As List(Of SearchHit), scopeNotIndexed As Boolean)
            Me.Hits = hits
            Me.ScopeNotIndexed = scopeNotIndexed
        End Sub

        ''' <summary>一致した項目（番号の小さい順）。番号は、検索したのと同じ読み取りのロックの中で使う。</summary>
        Public ReadOnly Property Hits As List(Of SearchHit)

        ''' <summary>
        ''' 範囲のフォルダが索引にない（ルートの外、除外・階層制限の範囲。02 §3.3）。「該当なし」と区別して表示するため。このとき <see cref="Hits"/> は空。
        ''' </summary>
        Public ReadOnly Property ScopeNotIndexed As Boolean

    End Class

End Namespace
