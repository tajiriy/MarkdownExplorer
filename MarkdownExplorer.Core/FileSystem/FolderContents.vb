Imports System.Globalization
Imports System.Threading

Namespace FileSystem

    ''' <summary>フォルダの中身（一覧に出す順に並べたもの）。</summary>
    Public NotInheritable Class FolderContents

        Public Sub New(path As String, entries As IReadOnlyList(Of FileEntry))
            Me.Path = path
            Me.Entries = entries
        End Sub

        ''' <summary>フォルダのパス。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>項目（一覧に出す順。<see cref="Load"/> の直後は、フォルダが先で、それぞれ名前の順）。</summary>
        Public ReadOnly Property Entries As IReadOnlyList(Of FileEntry)

        ''' <summary>名前の項目の位置（大文字と小文字を区別しない。同じ名前が 2 つあれば前のもの。なければ -1。一覧で項目を選ぶ。M4-204）。</summary>
        Public Function IndexOf(name As String) As Integer
            If name Is Nothing Then Return -1
            For index As Integer = 0 To Entries.Count - 1
                If String.Equals(Entries(index).Name, name, StringComparison.OrdinalIgnoreCase) Then Return index
            Next
            Return -1
        End Function

        ''' <summary>
        ''' 最初の、クラウドのみでないファイル（なければ Nothing）。右クリックメニューの空打ち（M3-24）の対象に使う（利用者の操作でないので、シェル拡張が
        ''' クラウドのみのファイルを読んでダウンロードさせないように。01 §7.2・04 §9。M3-54）。
        ''' </summary>
        Public Function FirstLocalFile() As FileEntry
            Return Entries.FirstOrDefault(Function(entry) Not entry.IsDirectory AndAlso Not entry.IsCloudOnly)
        End Function

        ''' <summary>
        ''' path の中身を読んで並べる（M1-11）。UI スレッドから呼ばない（列挙は止まることがある）。
        ''' includeHidden が False なら、隠し・システムの項目を除く（標準エクスプローラの既定と同じ。切り替えは M1-21）。
        ''' 並び順は、フォルダが先で、名前の順（数字は数として比べる。<see cref="FolderSort"/>）。
        ''' progress を渡すと、読むのに時間がかかるときに、途中の中身を知らせる（<see cref="ListingProgress"/>。M4-384）。
        ''' </summary>
        Public Shared Function Load(enumerator As IDirectoryEnumerator, path As String, includeHidden As Boolean, cancellationToken As CancellationToken,
                                    Optional progress As ListingProgress = Nothing) As FolderContents
            If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
            Dim entries As New List(Of FileEntry)()
            For Each entry As FileEntry In enumerator.Enumerate(path, cancellationToken)
                If Not includeHidden AndAlso (entry.IsHidden OrElse entry.IsSystem) Then Continue For
                entries.Add(entry)
                If progress IsNot Nothing Then progress.Offer(path, entries)
            Next
            cancellationToken.ThrowIfCancellationRequested()
            entries.Sort(FolderSort.CreateComparison(SortColumn.Name, False))
            Return New FolderContents(path, entries)
        End Function

        ''' <summary>並べ替えた中身を返す（M1-13。同じフォルダの、項目の順だけが違うもの）。typeName は <see cref="FolderSort.CreateComparison"/> と同じ。</summary>
        Public Function Sorted(column As SortColumn, descending As Boolean, Optional typeName As Func(Of FileEntry, String) = Nothing) As FolderContents
            Return New FolderContents(Path, FolderSort.Sort(Entries, column, descending, typeName))
        End Function

        ''' <summary>
        ''' 名前が oldName（大文字小文字を区別しない）の項目を、newName の項目に差し替えた中身を返す（位置・属性・大きさ・更新日時はそのまま。名前を変え終えた後、
        ''' 読み直すまでの一覧に使う。02 §5.4。M4-102）。oldName の項目がなければ Nothing。元の中身は変えない。
        ''' </summary>
        Public Function WithRenamed(oldName As String, newName As String) As FolderContents
            If String.IsNullOrEmpty(newName) Then Throw New ArgumentException("名前が空です。", NameOf(newName))
            For index As Integer = 0 To Entries.Count - 1
                Dim entry As FileEntry = Entries(index)
                If Not String.Equals(entry.Name, oldName, StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim renamed As New List(Of FileEntry)(Entries)
                renamed(index) = New FileEntry(newName, entry.Attributes, entry.Size, entry.LastWriteTimeUtc)
                Return New FolderContents(Path, renamed)
            Next
            Return Nothing
        End Function

        ''' <summary>ファイルの大きさを、標準エクスプローラと同じく KB 単位（切り上げ、桁区切り付き）で表す。フォルダは空にする。</summary>
        Public Shared Function FormatSize(entry As FileEntry) As String
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            Return FormatSize(entry.Size, entry.IsDirectory)
        End Function

        ''' <summary>大きさの表示（<see cref="FormatSize(FileEntry)"/> と同じ。検索結果の行など。M1-85）。</summary>
        Public Shared Function FormatSize(size As Long, isDirectory As Boolean) As String
            If isDirectory Then Return ""
            ' size + 1023 で Long があふれないように割ってから切り上げる（細工した zip64 の大きな値でも例外にしない。B-FS-02）
            Dim kilobytes As Long = size \ 1024 + If(size Mod 1024 > 0, 1, 0)
            Return kilobytes.ToString("#,0", CultureInfo.InvariantCulture) & " KB"
        End Function

    End Class

End Namespace
