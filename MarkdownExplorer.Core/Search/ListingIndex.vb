Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 読み込み済みのフォルダの一覧から、そのフォルダを根にした一時の名前索引を作る（範囲「このフォルダ直下」で、表示中のフォルダが索引の対象外のとき。
    ''' 02 §3.3、04 §5、M4-04）。名前検索（<see cref="NameSearcher"/>）にそのままかけるので、照合・並び・あいまい一致が索引からの検索とそろう。
    ''' ディスクには触れない（一覧はもう読んである）。
    ''' </summary>
    Public NotInheritable Class ListingIndex

        Private Sub New()
        End Sub

        ''' <summary>
        ''' contents のフォルダを根（ルートの番号 0）にし、その直下に一覧の項目を足した名前索引。フォルダのパスがルートの形にできなければ Nothing。
        ''' normalizer は、索引と同じ正規化（かなの同一視の設定）にするため、名前索引のものを渡す。
        ''' </summary>
        Public Shared Function Create(contents As FolderContents, normalizer As TextNormalizer) As NameIndex
            If contents Is Nothing Then Throw New ArgumentNullException(NameOf(contents))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            Dim folder As String = RootPath.Normalize(contents.Path)
            If folder Is Nothing Then Return Nothing
            Dim index As New NameIndex(normalizer)
            Dim root As Integer = index.Add(-1, folder, EntryFlags.Directory, 0US, 0, 0)
            For Each entry As FileEntry In contents.Entries
                If entry Is Nothing Then Continue For
                ' スキャンと同じ形（フラグ・更新日時の FILETIME）で足す
                index.Add(root, entry.Name, RootScanner.FlagsOf(entry), 0US, entry.Size, RootScanner.FileTimeOf(entry.LastWriteTimeUtc))
            Next
            Return index
        End Function

    End Class

End Namespace
