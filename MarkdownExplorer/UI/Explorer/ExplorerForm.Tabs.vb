Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Search

' エクスプローラウィンドウのタブ（02 §5.1。04 §3。07 §1 #252。M4-18〜）。一覧・検索バー・プレビューなどのコントロールはウィンドウに 1 組だけ持ち、
' タブ（ExplorerTab）は状態だけを持つ（戻る／進むの履歴と、後ろにある間の検索の条件・最後にフォーカスがあった場所）。今の表示は、今のタブの履歴の
' 今の項目（HistoryEntry。検索結果・候補表示は SearchView）として持つ。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>このウィンドウのタブ（左から順）。</summary>
    Private ReadOnly _tabs As New List(Of ExplorerTab)()

    ''' <summary>今のタブ（初めて使うときに 1 つ目のタブを作る）。</summary>
    Private _currentTab As ExplorerTab

    ''' <summary>今のタブ。</summary>
    Private ReadOnly Property CurrentTab As ExplorerTab
        Get
            If _currentTab Is Nothing Then
                _currentTab = New ExplorerTab()
                _tabs.Add(_currentTab)
            End If
            Return _currentTab
        End Get
    End Property

    ''' <summary>履歴の中で、行を持っておく検索結果・候補の表示の数（新しいものから。古いものは行を手放し、出し直すときに作り直す）。</summary>
    Private Const MaxSearchViewsWithRows As Integer = 10

    ''' <summary>
    ''' 履歴の古い検索結果・候補の表示の行を手放す（1 つで最大 1,000 行。07 §1 #83）。ウィンドウのすべてのタブの履歴を合わせて数え（今のタブから、
    ''' 新しいものから順に）、各タブの今の表示は数えない（後ろのタブへ切り替えたときに、検索し直さないように。02 §5.1）。
    ''' </summary>
    Private Sub TrimSearchViews()
        Dim kept As Integer = 0
        Dim ordered As New List(Of ExplorerTab) From {CurrentTab}
        ordered.AddRange(_tabs.Where(Function(tab) tab IsNot _currentTab))
        For Each tab As ExplorerTab In ordered
            Dim history As NavigationHistory(Of HistoryEntry) = tab.History
            For i As Integer = history.Count - 1 To 0 Step -1
                If i = history.Index Then Continue For
                Dim view As SearchView = history(i).SearchView
                If view Is Nothing OrElse view.Rows Is Nothing Then Continue For
                kept += 1
                If kept > MaxSearchViewsWithRows Then view.DropRows()
            Next
        Next
    End Sub

    ''' <summary>タブで最後にフォーカスがあった場所（切り替えたら、そこへ戻す。初めて表示するタブは一覧）。</summary>
    Private Enum TabFocus
        List
        SearchBox
        Sidebar
        Preview
        AddressBar
    End Enum

    ''' <summary>後ろにあるタブの検索の条件（今のタブでは、検索バーのコントロールが持つ）。</summary>
    Private NotInheritable Class TabSearchState

        Friend Sub New(query As String, mode As SearchMode, scope As SearchScope, regex As Boolean, fullPath As Boolean)
            Me.Query = query
            Me.Mode = mode
            Me.Scope = scope
            Me.Regex = regex
            Me.FullPath = fullPath
        End Sub

        Friend ReadOnly Property Query As String
        Friend ReadOnly Property Mode As SearchMode
        Friend ReadOnly Property Scope As SearchScope
        Friend ReadOnly Property Regex As Boolean
        Friend ReadOnly Property FullPath As Boolean

    End Class

    ''' <summary>
    ''' エクスプローラのタブ 1 つの状態（02 §5.1）。戻る／進むの履歴（今の項目が今の表示）と、後ろにある間の検索の条件・最後にフォーカスがあった場所。
    ''' </summary>
    Private NotInheritable Class ExplorerTab

        ''' <summary>戻る／進むの履歴（M1-16）。履歴は移動に成功したときだけ進める。</summary>
        Friend ReadOnly Property History As New NavigationHistory(Of HistoryEntry)()

        ''' <summary>後ろにある間の検索の条件（今のタブなら Nothing）。</summary>
        Friend Property SavedSearch As TabSearchState

        ''' <summary>最後にフォーカスがあった場所。</summary>
        Friend Property LastFocus As TabFocus = TabFocus.List

    End Class

End Class
