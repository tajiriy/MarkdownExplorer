Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Preview

Namespace Viewer

    ''' <summary>ファイルパネルの 1 項目（M2-43）。</summary>
    Public NotInheritable Class FilePanelItem

        Public Sub New(name As String, isFolder As Boolean, Optional size As Long = 0, Optional isCloudOnly As Boolean = False)
            Me.Name = name
            Me.IsFolder = isFolder
            Me.Size = size
            Me.IsCloudOnly = isCloudOnly
        End Sub

        Public ReadOnly Property Name As String
        Public ReadOnly Property IsFolder As Boolean

        ''' <summary>ファイルの大きさ（バイト。フォルダの中身のもの）。ビューワで開く前の大きさの確かめに使う（02 §6.1。M3-00e）。フォルダは 0。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>
        ''' クラウドのみのファイルか（フォルダの中身の属性。中身を読むとダウンロードされる。04 §9）。キーで選んだだけでは開かないものの判定に使う（02 §7.2。M4-100）。
        ''' フォルダは False。
        ''' </summary>
        Public ReadOnly Property IsCloudOnly As Boolean

    End Class

    ''' <summary>
    ''' ビューワのファイルパネルに出すもの（02 §7.2。M2-43）。フォルダの中身（直下だけ）から、サブフォルダと Markdown のファイルを選ぶ。サブフォルダは、
    ''' 索引で絞り込めるとき（索引を読み込み済みで、フォルダが索引の対象）だけ、配下に Markdown があるものにする。
    ''' </summary>
    Public NotInheritable Class FilePanelListing

        Private Sub New()
        End Sub

        ''' <summary>
        ''' entries（フォルダの中身。一覧に出す順。フォルダが先）から選ぶ。markdownExtensions は「.md」の形の拡張子（設定）。markdownFolders が Nothing なら
        ''' サブフォルダをすべて出し、Nothing でなければ、その名前（大文字小文字は区別しない）のサブフォルダだけを出す。
        ''' </summary>
        Public Shared Function Build(entries As IEnumerable(Of FileEntry), markdownExtensions As IEnumerable(Of String), markdownFolders As ICollection(Of String)) As List(Of FilePanelItem)
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim extensions As String() = If(markdownExtensions, Enumerable.Empty(Of String)()).Where(Function(extension) Not String.IsNullOrEmpty(extension)).ToArray()
            Dim folders As HashSet(Of String) = If(markdownFolders Is Nothing, Nothing, New HashSet(Of String)(markdownFolders, StringComparer.OrdinalIgnoreCase))
            Dim items As New List(Of FilePanelItem)()
            For Each entry As FileEntry In entries
                If entry.IsDirectory Then
                    If folders Is Nothing OrElse folders.Contains(entry.Name) Then items.Add(New FilePanelItem(entry.Name, True))
                ElseIf extensions.Any(Function(extension) entry.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) Then
                    items.Add(New FilePanelItem(entry.Name, False, entry.Size, entry.IsCloudOnly))
                End If
            Next
            Return items
        End Function

        ''' <summary>
        ''' フォルダをビューワで開いたときに最初に出す文書（02 §7.3。M4-101）: items（<see cref="Build"/> の結果。パネルの並び）の中の README.md（大文字小文字は
        ''' 区別しない。プレビューと同じ名前。<see cref="FolderPreview.ReadmeName"/>）、なければ先頭のファイル。ファイルがなければ Nothing。
        ''' </summary>
        Public Shared Function InitialDocument(items As IEnumerable(Of FilePanelItem)) As FilePanelItem
            If items Is Nothing Then Throw New ArgumentNullException(NameOf(items))
            Dim files As List(Of FilePanelItem) = items.Where(Function(item) Not item.IsFolder).ToList()
            Dim readme As FilePanelItem = files.FirstOrDefault(Function(item) String.Equals(item.Name, FolderPreview.ReadmeName, StringComparison.OrdinalIgnoreCase))
            Return If(readme, files.FirstOrDefault())
        End Function

    End Class

End Namespace
