Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Settings

Namespace Tabs

    ''' <summary>タブで最後にフォーカスがあった場所（切り替えたら、そこへ戻す。初めて表示するタブは一覧）。</summary>
    Public Enum TabFocus
        List
        SearchBox
        Sidebar
        Preview
        AddressBar
    End Enum

    ''' <summary>
    ''' エクスプローラのタブ 1 つの状態（02 §5.1）。ペインの並べ方、ペインごとの状態（<see cref="PaneTab"/>）の並びと、アクティブなペインの位置
    ''' （M4-165・M4-174）。コントロールはウィンドウが 1 組だけ持ち、タブは状態だけを持つ（04 §3）。エクスプローラのフォームから移した（M4-202）。
    ''' </summary>
    Public NotInheritable Class ExplorerTab

        ''' <summary>first は最初のペインの状態（Nothing なら空の状態）。</summary>
        Public Sub New(Optional first As PaneTab = Nothing)
            Panes.Add(If(first, New PaneTab()))
        End Sub

        ''' <summary>ペインごとの状態（左〔上〕から順。1 つ以上）。</summary>
        Public ReadOnly Property Panes As New List(Of PaneTab)()

        ''' <summary>アクティブなペインの位置（<see cref="Panes"/> の添え字）。</summary>
        Public Property ActiveIndex As Integer

        ''' <summary>ペインの並べ方（ペインの数は <see cref="Panes"/> の数と同じ。M4-174）。</summary>
        Public Property Layout As PaneLayout = PaneLayout.One

        ''' <summary>アクティブなペインの状態。</summary>
        Public ReadOnly Property ActivePane As PaneTab
            Get
                Return Panes(ActiveIndex)
            End Get
        End Property

        ''' <summary>複製（並べ方・ペインごとの状態とアクティブなペインの位置を写す。M4-21）。</summary>
        Public Function Duplicate() As ExplorerTab
            Dim copy As New ExplorerTab(Panes(0).Duplicate())
            For i As Integer = 1 To Panes.Count - 1
                copy.Panes.Add(Panes(i).Duplicate())
            Next
            copy.Layout = Layout
            copy.ActiveIndex = ActiveIndex
            Return copy
        End Function

    End Class

    ''' <summary>
    ''' タブの中の、ペイン 1 つの状態（02 §5.1。M4-165）。戻る／進むの履歴（今の項目が今の表示）と、後ろにある間の検索の条件・最後にフォーカスがあった場所。
    ''' エクスプローラのフォームから移した（M4-202）。
    ''' </summary>
    Public NotInheritable Class PaneTab

        ''' <summary>戻る／進むの履歴（M1-16）。履歴は移動に成功したときだけ進める。</summary>
        Public ReadOnly Property History As New NavigationHistory(Of HistoryEntry)()

        ''' <summary>後ろにある間の検索の条件（今のタブのアクティブなペインなら Nothing）。</summary>
        Public Property SavedSearch As TabSearchState

        ''' <summary>最後にフォーカスがあった場所。</summary>
        Public Property LastFocus As TabFocus = TabFocus.List

        ''' <summary>後ろに開いたタブの、出したときに数える利用（開いた元の種類。3 秒の決まりのもの。なければ None。M4-20）。</summary>
        Public Property PendingUsage As NavigationSource = NavigationSource.None

        ''' <summary>
        ''' アクティブでない間に、検索し直しが要るようになった（範囲が「このフォルダ以下・直下」の結果で下のフォルダが替わった・結果を出す前に離れた）。
        ''' アクティブにしたときに、残した検索の条件で検索し直す（02 §5.1。M4-172）。
        ''' </summary>
        Public Property SearchAgain As Boolean

        ''' <summary>
        ''' 複製（履歴・検索の条件・最後のフォーカスの場所・検索し直しの印を写す。検索結果の表示は、行を手放しても互いに響かないよう別の入れ物にする。M4-21）。
        ''' 出したときに数える利用（<see cref="PendingUsage"/>）は写さない。
        ''' </summary>
        Public Function Duplicate() As PaneTab
            Dim copy As New PaneTab()
            For i As Integer = 0 To History.Count - 1
                Dim entry As HistoryEntry = History(i)
                copy.History.Visit(New HistoryEntry(entry.Path, entry.FocusedName, If(entry.SearchView Is Nothing, Nothing, entry.SearchView.Copy())))
            Next
            If History.Index >= 0 Then copy.History.MoveTo(History.Index)
            copy.SavedSearch = SavedSearch
            copy.LastFocus = LastFocus
            copy.SearchAgain = SearchAgain
            Return copy
        End Function

    End Class

End Namespace
