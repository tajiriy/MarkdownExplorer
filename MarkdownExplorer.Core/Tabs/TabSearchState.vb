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

    End Class

End Namespace
