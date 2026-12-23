Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ''' <summary>本文を 1 まとまり取り込んだ知らせ（<see cref="FullTextService.Ingested"/>）。</summary>
    Public NotInheritable Class FullTextIngestedEventArgs
        Inherits EventArgs

        Public Sub New(ingested As Integer, removed As Integer, failed As Integer, remaining As Integer)
            Me.Ingested = ingested
            Me.Removed = removed
            Me.Failed = failed
            Me.Remaining = remaining
        End Sub

        ''' <summary>取り込んだ（取り込み直した）文書の数。</summary>
        Public ReadOnly Property Ingested As Integer
        ''' <summary>取り込む対象でない・なかったので消した（消そうとした）文書の数。</summary>
        Public ReadOnly Property Removed As Integer
        ''' <summary>読めなかった（使用中・時間切れなど）文書の数。</summary>
        Public ReadOnly Property Failed As Integer
        ''' <summary>まだ待っている文書の数。</summary>
        Public ReadOnly Property Remaining As Integer

    End Class

End Namespace
