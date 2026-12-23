Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ''' <summary>本文索引の変更を当て終えた知らせ（<see cref="FullTextService.Applied"/>）。</summary>
    Public NotInheritable Class FullTextAppliedEventArgs
        Inherits EventArgs

        Public Sub New(plan As FullTextPlan)
            Me.Plan = plan
        End Sub

        ''' <summary>当てた当て方（取り込みは、キューに入れたもの）。</summary>
        Public ReadOnly Property Plan As FullTextPlan

    End Class

End Namespace
