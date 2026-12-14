Namespace Tabs

    ''' <summary>
    ''' エクスプローラの戻る／進むの履歴の 1 項目。フォルダと、そこを離れたときにフォーカスのあった項目の名前。検索結果・候補の表示の項目（M1-89）は、
    ''' その表示（searchView）と、その表示を出していたときの表示中のフォルダ（path）。エクスプローラのフォームから移した（M4-201）。
    ''' </summary>
    Public NotInheritable Class HistoryEntry

        Public Sub New(path As String, focusedName As String, Optional searchView As SearchView = Nothing)
            Me.Path = path
            Me.FocusedName = focusedName
            Me.SearchView = searchView
        End Sub

        Public ReadOnly Property Path As String
        Public ReadOnly Property FocusedName As String

        ''' <summary>検索結果・候補の表示（フォルダの項目なら Nothing）。</summary>
        Public ReadOnly Property SearchView As SearchView

    End Class

End Namespace
