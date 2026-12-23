Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>名前索引のファイルの項目（本文索引の判定に使う値だけを写したもの。索引のロックの外へ持ち出す）。</summary>
    Public NotInheritable Class FullTextIndexItem

        Public Sub New(path As String, name As String, flags As EntryFlags, size As Long, lastWriteTime As Long, rootId As UShort)
            Me.Path = path
            Me.Name = name
            Me.Flags = flags
            Me.Size = size
            Me.LastWriteTime = lastWriteTime
            Me.RootId = rootId
        End Sub

        ''' <summary>パス（名前索引の表記）。</summary>
        Public ReadOnly Property Path As String
        Public ReadOnly Property Name As String
        Public ReadOnly Property Flags As EntryFlags
        Public ReadOnly Property Size As Long
        ''' <summary>更新日時（FILETIME）。</summary>
        Public ReadOnly Property LastWriteTime As Long
        Public ReadOnly Property RootId As UShort

    End Class

End Namespace
