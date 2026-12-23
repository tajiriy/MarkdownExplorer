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

        ''' <summary>履歴の中で、行を持っておく検索結果・候補の表示の数（新しいものから。古いものは行を手放し、出し直すときに作り直す）。</summary>
        Public Const MaxSearchViewsWithRows As Integer = 10

        ''' <summary>
        ''' 履歴の古い検索結果・候補の表示の行を手放す（1 つで最大 1,000 行。07 §1 #83）。tabs（ウィンドウのすべてのタブを、今のタブから順に）のすべての
        ''' ペインの履歴を合わせて、新しいものから keep 個の表示の行を残す。各ペインの今の表示は数えない（後ろのタブへ切り替えたときに、検索し直さない
        ''' ように。02 §5.1）。M4-203 でエクスプローラのフォームから移した。
        ''' </summary>
        Public Shared Sub TrimSearchViews(tabs As IEnumerable(Of ExplorerTab), keep As Integer)
            Dim kept As Integer = 0
            For Each tab As ExplorerTab In tabs
                For Each pane As PaneTab In tab.Panes
                    Dim history As NavigationHistory(Of HistoryEntry) = pane.History
                    For i As Integer = history.Count - 1 To 0 Step -1
                        If i = history.Index Then Continue For
                        Dim view As SearchView = history(i).SearchView
                        If view Is Nothing OrElse view.Rows Is Nothing Then Continue For
                        kept += 1
                        If kept > keep Then view.DropRows()
                    Next
                Next
            Next
        End Sub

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

        ''' <summary>
        ''' 最初のフォルダ（履歴にまだ足していない間の、出し直す場所。起動・新しいウィンドウの最初の読み込みが終わる前にほかのタブへ切り替えても、戻ったときに
        ''' 最初のフォルダを読み直せるように。B-EX-02。M4-325）。履歴に足したら使わない。
        ''' </summary>
        Public Property StartFolder As String

        ''' <summary>最初の読み込みの指定（起動の引数の「選ぶ項目」・利用の記録の種類・zip の中へ入るか）。<see cref="StartFolder"/> と一緒に覚え、出し直すときに渡す。</summary>
        Public Property StartSelectName As String
        Public Property StartUsage As NavigationSource = NavigationSource.None
        Public Property StartAllowArchive As Boolean = True

        ''' <summary>
        ''' 出し直す項目（切り替えて戻ったときの表示）。履歴の今の項目、履歴が空なら <see cref="StartFolder"/> の項目（フォーカスの項目・検索結果の表示はなし）。
        ''' どちらもなければ Nothing。履歴が空のときは、新しい移動として読む（履歴の位置は -1）。
        ''' </summary>
        Public Function CurrentEntry() As HistoryEntry
            If History.Index >= 0 Then Return History.Current
            If String.IsNullOrEmpty(StartFolder) Then Return Nothing
            Return New HistoryEntry(StartFolder, StartSelectName)
        End Function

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
        ''' 移動に成功したら履歴を進める（M4-203 でエクスプローラのフォームから移した）。離れるフォルダの項目には、フォーカスのあった項目の名前 leavingName を
        ''' 覚えておく（戻ったときに選ぶ）。同じフォルダ path を開き直したときは、履歴に足さない。historyIndex が 0 以上なら、履歴の中のその位置へ移った
        ''' （戻る・進む）。
        ''' 検索結果・候補から移ったとき（leavingView）は、その表示の項目を履歴に挟む（「戻る」で出し直す。02 §3.8、M1-89。今の項目が履歴から出し直した
        ''' 表示なら、その項目を離れるときの表示に置き換える）。このときは、同じフォルダへ移っても履歴に足す。
        ''' 出し直した表示を閉じて（Esc など）フォルダ表示から移ったときは、その項目をフォルダの項目にする（閉じた表示を「戻る」で出さない）。
        ''' keepResults（一覧は検索結果のまま、表示中のフォルダだけを替えた）のときは、今の項目の表示はそのまま。
        ''' 表示を挟んだら True（呼ぶ側が <see cref="ExplorerTab.TrimSearchViews"/> で数え直す。挟んだ表示は、今の項目を移した後で数える）。
        ''' </summary>
        Public Function RecordNavigation(path As String, historyIndex As Integer, leavingName As String, leavingView As SearchView, keepResults As Boolean) As Boolean
            Dim insertView As Boolean = False
            If History.Index >= 0 Then
                Dim current As HistoryEntry = History.Current
                If leavingView Is Nothing Then
                    History.ReplaceCurrent(New HistoryEntry(current.Path, leavingName, If(keepResults, current.SearchView, Nothing)))
                ElseIf current.SearchView IsNot Nothing Then
                    History.ReplaceCurrent(New HistoryEntry(current.Path, current.FocusedName, leavingView))
                Else
                    ' フォルダの項目の上に検索結果を出していた（フォルダの項目は、フォーカスのあった項目を含めてそのまま）
                    insertView = historyIndex < 0
                End If
            End If
            If historyIndex >= 0 Then
                History.MoveTo(historyIndex)
                Return False
            End If
            If insertView Then History.Visit(New HistoryEntry(History.Current.Path, Nothing, leavingView))
            If leavingView IsNot Nothing OrElse History.Index < 0 OrElse Not String.Equals(History.Current.Path, path, StringComparison.OrdinalIgnoreCase) Then
                History.Visit(New HistoryEntry(path, Nothing))
            End If
            Return insertView
        End Function

        ''' <summary>
        ''' ペインの今の表示を、履歴の今の項目に残す（タブを替える前。M4-203 でエクスプローラのフォームから移した）。view は今の検索結果・候補の表示
        ''' （フォルダ表示なら Nothing）、showingResults は一覧が検索結果・候補か、focusedName はフォルダ表示でフォーカスのある項目の名前。履歴が空なら何もしない。
        ''' フォルダの項目の上に検索結果を出していたなら、フォルダの項目はそのまま、表示をすぐ後ろに入れる（「戻る」でフォルダへ戻れ、進む履歴も残る）。
        ''' </summary>
        Public Sub SaveView(view As SearchView, showingResults As Boolean, focusedName As String)
            If History.Index < 0 Then Return
            Dim current As HistoryEntry = History.Current
            If view Is Nothing Then
                History.ReplaceCurrent(New HistoryEntry(current.Path, If(showingResults, current.FocusedName, focusedName), Nothing))
            ElseIf current.SearchView IsNot Nothing Then
                History.ReplaceCurrent(New HistoryEntry(current.Path, current.FocusedName, view))
            Else
                History.InsertAfterCurrent(New HistoryEntry(current.Path, Nothing, view))
            End If
        End Sub

        ''' <summary>
        ''' 検索結果・候補の表示 view を閉じて、下のフォルダ（今の項目）へ戻るとき（07 §1 #78・#83）: 表示を今の項目のすぐ後ろの履歴にする（「進む」で
        ''' 出し直せる。それより先の履歴は、新しい移動と同じく切り捨てる）。今の項目は下のフォルダのまま。履歴が空でないときに呼ぶ。
        ''' </summary>
        Public Sub KeepViewForForward(view As SearchView)
            History.Visit(New HistoryEntry(History.Current.Path, Nothing, view))
            History.MoveTo(History.Index - 1)
        End Sub

        ''' <summary>
        ''' ペインを出し直すときに、残した検索の条件 saved で検索し直すか（M4-179）: 検索の入力があり、検索し直しの印があるか、今の項目に表示を残していない
        ''' （結果を待っていた・索引の読み込み中の知らせ）か、表示の後で条件を替えて結果を出す前に離れた。入力があれば、履歴が空でないときに呼ぶ
        ''' （今の項目を見る）。
        ''' </summary>
        Public Function NeedsSearchAgain(saved As TabSearchState) As Boolean
            If saved Is Nothing Then Throw New ArgumentNullException(NameOf(saved))
            If String.IsNullOrWhiteSpace(saved.Query) Then Return False
            Dim view As SearchView = If(History.Index >= 0, History.Current.SearchView, Nothing)
            Return SearchAgain OrElse view Is Nothing OrElse saved.DiffersFrom(view)
        End Function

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
