Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>取り込む文書（M3-03 の取り込みのキューに入れる）。</summary>
    Public NotInheritable Class FullTextIngestRequest

        Public Sub New(path As String, size As Long, lastWriteTime As Long)
            Me.Path = path
            Me.Size = size
            Me.LastWriteTime = lastWriteTime
        End Sub

        ''' <summary>パス（名前索引の表記）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>名前索引での大きさ（取り込むときに、読んだ大きさと比べる）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>名前索引での更新日時（FILETIME）。</summary>
        Public ReadOnly Property LastWriteTime As Long

    End Class

End Namespace
