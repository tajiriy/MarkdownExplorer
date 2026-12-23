Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports System.Text.RegularExpressions

Namespace Search

    ''' <summary>行の場所の状態（M1-86。候補表示では、索引にない場所の有無を UI スレッドの外で確かめる）。</summary>
    Public Enum SearchRowStatus
        ''' <summary>ある（索引にある、または確かめてあった）。</summary>
        Normal
        ''' <summary>索引になく、まだ確かめていない。</summary>
        NotIndexed
        ''' <summary>見つからない（移動・削除された。リンク切れ）。</summary>
        Missing
        ''' <summary>つながらない（ネットワークの切断・時間切れ・アクセス拒否など）。</summary>
        Unavailable
        ''' <summary>索引にあるが、そのルートが未接続（グレー表示する。大きさ・更新日時は索引のもの。02 §2.7、M1-90）。</summary>
        RootUnavailable
    End Enum

End Namespace
