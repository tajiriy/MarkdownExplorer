Imports MarkdownExplorer.Core.Search

Namespace Tabs

    ''' <summary>
    ''' 履歴に残す、検索結果・候補の表示（「戻る」で出し直す。02 §3.8、M1-89）。行は表示していたもの（上限 1,000 件まで）をそのまま持つ
    ''' （検索し直さない。見ていた表示に戻る）。エクスプローラのフォームから移した（M4-201）。
    ''' </summary>
    Public NotInheritable Class SearchView

        Public Sub New(query As String, mode As SearchMode, scopeIndex As Integer, regex As Boolean, fullPath As Boolean, sortColumn As SearchSortColumn,
                       sortDescending As Boolean, candidates As Boolean, rows As List(Of SearchResultRow), focusedIndex As Integer, countText As String,
                       totalCount As Integer)
            Me.TotalCount = totalCount
            Me.Query = query
            Me.Mode = mode
            Me.ScopeIndex = scopeIndex
            Me.Regex = regex
            Me.FullPath = fullPath
            Me.SortColumn = sortColumn
            Me.SortDescending = sortDescending
            Me.Candidates = candidates
            _rows = rows
            Me.FocusedIndex = focusedIndex
            Me.CountText = countText
        End Sub

        Public ReadOnly Property Query As String
        Public ReadOnly Property Mode As SearchMode
        Public ReadOnly Property ScopeIndex As Integer

        ''' <summary>正規表現のボタンが ON だったか（M4-179）。</summary>
        Public ReadOnly Property Regex As Boolean

        ''' <summary>フルパスのボタンが ON だったか（M4-179）。</summary>
        Public ReadOnly Property FullPath As Boolean

        Public ReadOnly Property SortColumn As SearchSortColumn
        Public ReadOnly Property SortDescending As Boolean

        ''' <summary>候補表示か（検索結果なら False）。</summary>
        Public ReadOnly Property Candidates As Boolean

        Private _rows As List(Of SearchResultRow)

        ''' <summary>表示していた行（手放した後は Nothing。出し直すときに作り直す）。</summary>
        Public ReadOnly Property Rows As List(Of SearchResultRow)
            Get
                Return _rows
            End Get
        End Property

        ''' <summary>写し（行の一覧は同じものを持つ。出し直すときに写して使うので、行は書き換えない。タブの複製。M4-21）。</summary>
        Public Function Copy() As SearchView
            Return New SearchView(Query, Mode, ScopeIndex, Regex, FullPath, SortColumn, SortDescending, Candidates, _rows, FocusedIndex, CountText, TotalCount)
        End Function

        ''' <summary>行を手放す（履歴の古い表示。エクスプローラの TrimSearchViews）。写しの行は手放さない。</summary>
        Public Sub DropRows()
            _rows = Nothing
        End Sub

        ''' <summary>フォーカスのあった行（なければ -1）。</summary>
        Public ReadOnly Property FocusedIndex As Integer

        ''' <summary>ステータスバーの件数の表示。</summary>
        Public ReadOnly Property CountText As String

        ''' <summary>一致した項目の総数（候補表示では 0）。</summary>
        Public ReadOnly Property TotalCount As Integer

    End Class

End Namespace
