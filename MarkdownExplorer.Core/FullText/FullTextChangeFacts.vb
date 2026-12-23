Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>変わったパスの、名前索引での今の状態（<see cref="FullTextChangePlanner.Gather"/>）。</summary>
    Public NotInheritable Class FullTextChangeFacts

        Private Sub New(path As String, item As FullTextIndexItem, files As List(Of FullTextIndexItem), Optional everything As Boolean = False,
                        Optional keepUnder As IEnumerable(Of String) = Nothing)
            Me.Path = path
            Me.Item = item
            Me.Files = files
            Me.IsEverything = everything
            Me.KeepUnder = If(keepUnder Is Nothing, New List(Of String)(), keepUnder.ToList())
        End Sub

        ''' <summary>
        ''' 名前索引がそろっていないルート（スキャンし終えていない）のパス。全体の写しで、写しにない文書のうち、この配下のものは消さない
        ''' （まだ項目が入っていないだけかもしれない。B-FT-01。M4-303）。
        ''' </summary>
        Public ReadOnly Property KeepUnder As List(Of String)

        ''' <summary>索引にない（消された・移された）。</summary>
        Public Shared Function Missing(path As String) As FullTextChangeFacts
            Return New FullTextChangeFacts(path, Nothing, Nothing)
        End Function

        ''' <summary>ファイル。</summary>
        Public Shared Function File(item As FullTextIndexItem) As FullTextChangeFacts
            Return New FullTextChangeFacts(item.Path, item, Nothing)
        End Function

        ''' <summary>フォルダ（files は配下の、Markdown の拡張子のファイル）。</summary>
        Public Shared Function Folder(path As String, files As List(Of FullTextIndexItem)) As FullTextChangeFacts
            Return New FullTextChangeFacts(path, Nothing, files)
        End Function

        ''' <summary>
        ''' 名前索引の全体（突き合わせ。M3-03a。files は、本文索引が ON のルートの、Markdown の拡張子のすべてのファイル）。すべての取り込み済みの文書と比べ、
        ''' files にない文書は消す。
        ''' </summary>
        Public Shared Function Everything(files As List(Of FullTextIndexItem), Optional keepUnder As IEnumerable(Of String) = Nothing) As FullTextChangeFacts
            Return New FullTextChangeFacts(Nothing, Nothing, files, everything:=True, keepUnder:=keepUnder)
        End Function

        ''' <summary>名前索引の全体の写しか（<see cref="Everything"/>）。</summary>
        Public ReadOnly Property IsEverything As Boolean

        ''' <summary>パス（索引にあれば索引の表記、なければ知らされた表記。全体の写しでは Nothing）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>ファイルなら、その項目（ほかは Nothing）。</summary>
        Public ReadOnly Property Item As FullTextIndexItem

        ''' <summary>フォルダなら、配下の Markdown の拡張子のファイル（ほかは Nothing）。</summary>
        Public ReadOnly Property Files As List(Of FullTextIndexItem)

        Public ReadOnly Property IsMissing As Boolean
            Get
                Return Item Is Nothing AndAlso Files Is Nothing
            End Get
        End Property

    End Class

End Namespace
