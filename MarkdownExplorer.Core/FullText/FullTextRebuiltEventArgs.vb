Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ''' <summary>本文索引を作り直した知らせ（<see cref="FullTextService.Rebuilt"/>。M3-11）。</summary>
    Public NotInheritable Class FullTextRebuiltEventArgs
        Inherits EventArgs

        Public Sub New(recreated As Boolean)
            Me.Recreated = recreated
        End Sub

        ''' <summary>ファイルを消して作り直せた（False なら、検索で使っていたので表を空にした）。</summary>
        Public ReadOnly Property Recreated As Boolean

    End Class

End Namespace
