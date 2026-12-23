Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>変わったパスから決めた、本文索引への当て方（<see cref="FullTextChangePlanner.Plan"/>）。</summary>
    Public NotInheritable Class FullTextPlan

        ''' <summary>消す文書（索引にない・取り込む対象でなくなった）。</summary>
        Public ReadOnly Property Deletions As New List(Of FullTextDocument)()

        ''' <summary>パスを書き換える文書と、新しいパス（フォルダの名前の変更・移動。ファイルの名前・大きさ・更新日時が同じ）。</summary>
        Public ReadOnly Property Renames As New List(Of Tuple(Of FullTextDocument, String))()

        ''' <summary>取り込む（取り込み直す）文書。</summary>
        Public ReadOnly Property Ingests As New List(Of FullTextIngestRequest)()

        ''' <summary>
        ''' 取り込む対象から外れたファイルのパス（索引にない・対象でなくなった。まだ取り込んでいない文書も含む。取り込みの待ち行列から外すのに使う）。
        ''' </summary>
        Public ReadOnly Property Excluded As New List(Of String)()

        ''' <summary>索引にない（消された・移された）フォルダのパス（配下を、取り込みの待ち行列から外すのに使う）。</summary>
        Public ReadOnly Property ExcludedFolders As New List(Of String)()

        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return Deletions.Count = 0 AndAlso Renames.Count = 0 AndAlso Ingests.Count = 0
            End Get
        End Property

    End Class

End Namespace
