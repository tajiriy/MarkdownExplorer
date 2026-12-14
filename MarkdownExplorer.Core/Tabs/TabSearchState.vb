Imports MarkdownExplorer.Core.Search

Namespace Tabs

    ''' <summary>
    ''' 後ろにあるタブ・アクティブでないペインの検索の条件（今のタブのアクティブなペインでは、検索バーのコントロールが持つ。02 §5.1）。
    ''' エクスプローラのフォームから移した（M4-201）。
    ''' </summary>
    Public NotInheritable Class TabSearchState

        Public Sub New(query As String, mode As SearchMode, scope As SearchScope, regex As Boolean, fullPath As Boolean)
            Me.Query = query
            Me.Mode = mode
            Me.Scope = scope
            Me.Regex = regex
            Me.FullPath = fullPath
        End Sub

        Public ReadOnly Property Query As String
        Public ReadOnly Property Mode As SearchMode
        Public ReadOnly Property Scope As SearchScope
        Public ReadOnly Property Regex As Boolean
        Public ReadOnly Property FullPath As Boolean

        ''' <summary>
        ''' この条件（離れたときに残した条件）が、履歴の表示 view を作ったときの条件と違うか（検索結果を出した後で条件を替え、新しい結果を出す前に離れた。
        ''' 候補表示なら、入力があれば違う〔入力して、結果を出す前に離れた〕。範囲を持たない表示〔ScopeIndex が負〕は範囲を比べない。M4-179）。
        ''' </summary>
        Public Function DiffersFrom(view As SearchView) As Boolean
            If view Is Nothing Then Throw New ArgumentNullException(NameOf(view))
            If view.Candidates Then Return Not String.IsNullOrWhiteSpace(Query)
            Return Not String.Equals(Query, view.Query, StringComparison.Ordinal) OrElse Mode <> view.Mode OrElse
                   (view.ScopeIndex >= 0 AndAlso CInt(Scope) <> view.ScopeIndex) OrElse Me.Regex <> view.Regex OrElse FullPath <> view.FullPath
        End Function

    End Class

End Namespace
