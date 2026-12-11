Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

Namespace Archives

    ''' <summary>zip の中のフォルダの一覧（<see cref="ZipBrowser.List"/> の結果）。</summary>
    Public NotInheritable Class ZipFolderListing

        Friend Sub New(location As ArchivePath, catalog As ZipCatalog, contents As FolderContents)
            Me.Location = location
            Me.Catalog = catalog
            Me.Contents = contents
        End Sub

        ''' <summary>一覧のフォルダ（zip の中の場所）。</summary>
        Public ReadOnly Property Location As ArchivePath

        ''' <summary>zip の目録。</summary>
        Public ReadOnly Property Catalog As ZipCatalog

        ''' <summary>一覧（フォルダが先で名前の順。パスは <see cref="ArchivePath.FullPath"/>）。</summary>
        Public ReadOnly Property Contents As FolderContents

    End Class

    ''' <summary>
    ''' エクスプローラが zip の中を見るときの読み込み（02 §5.6。04 §15。M4-106）: パスを zip のパスと中のパスに分け、目録（大きさ・更新日時が同じなら
    ''' 覚えたもの）から中のフォルダの一覧を作る。ファイルに触れるので、UI スレッドから呼ばない（本体は場所ごとの関所の長い順番を通す）。
    ''' </summary>
    Public NotInheritable Class ZipBrowser

        Private ReadOnly _cache As ZipCatalogCache
        Private ReadOnly _reader As IFileEntryReader

        Public Sub New(cache As ZipCatalogCache, reader As IFileEntryReader)
            If cache Is Nothing Then Throw New ArgumentNullException(NameOf(cache))
            If reader Is Nothing Then Throw New ArgumentNullException(NameOf(reader))
            _cache = cache
            _reader = reader
        End Sub

        ''' <summary>
        ''' path が zip の中（zip 自身を含む）なら、zip のパスと中のパスに分ける（そうでなければ Nothing）。途中の要素のうち、名前が <c>.zip</c> で終わり
        ''' ファイルであるものを zip とみなす（<see cref="ArchivePath.TrySplit"/>。属性を読めない要素は zip とみなさない）。
        ''' </summary>
        Public Function Split(path As String) As ArchivePath
            Return ArchivePath.TrySplit(path, AddressOf IsFile)
        End Function

        ''' <summary>path がファイルか（ない・読めないなら False）。</summary>
        Private Function IsFile(path As String) As Boolean
            Try
                Return Not _reader.GetEntry(path).IsDirectory
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
                Return False
            End Try
        End Function

        ''' <summary>
        ''' location の中のフォルダの一覧を作る。目録は、覚えたときと zip の大きさ・更新日時が同じなら覚えたものを使い、違う・覚えていなければ読む（読む前に、
        ''' zip がクラウドのみなら beforeDownload を呼ぶ。読むとダウンロードされるため。04 §9）。
        ''' </summary>
        ''' <exception cref="DirectoryNotFoundException">zip がない（フォルダになった）・中のフォルダがない（ファイルを指す）。</exception>
        ''' <exception cref="InvalidDataException">zip として読めない（壊れている・zip でない・分割されている）。</exception>
        ''' <exception cref="IOException">読めない（切断など）。</exception>
        ''' <exception cref="UnauthorizedAccessException">アクセスが拒否された。</exception>
        Public Function List(location As ArchivePath, Optional beforeDownload As Action = Nothing) As ZipFolderListing
            If location Is Nothing Then Throw New ArgumentNullException(NameOf(location))
            Dim catalog As ZipCatalog = CatalogOf(location.ZipPath, beforeDownload)
            Dim contents As FolderContents = catalog.ListFolder(location)
            If contents Is Nothing Then Throw New DirectoryNotFoundException("zip の中にフォルダが見つかりません: " & location.FullPath)
            Return New ZipFolderListing(location, catalog, contents)
        End Function

        ''' <summary>
        ''' path の項目（本文のリンク先の振り分け。04 §7.1。M4-108）: zip の中（zip 自身は除く）なら目録から（フォルダは大きさ 0、ファイルは展開後の大きさと
        ''' zip の中の更新日時）、そうでなければ属性を読む。zip の目録は、利用者がリンクを開いたので、クラウドのみの zip でも読む（ダウンロードされる）。
        ''' location には、zip の中ならその場所を、そうでなければ（zip 自身も）Nothing を入れる。
        ''' </summary>
        ''' <exception cref="FileNotFoundException">ない（zip の中にもない）。</exception>
        ''' <exception cref="InvalidDataException">zip として読めない。</exception>
        Public Function GetItem(path As String, ByRef location As ArchivePath) As FileEntry
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            location = Split(path)
            If location IsNot Nothing AndAlso location.IsRoot Then location = Nothing
            If location Is Nothing Then Return _reader.GetEntry(path)
            Dim catalog As ZipCatalog
            Try
                catalog = CatalogOf(location.ZipPath, Nothing)
            Catch ex As DirectoryNotFoundException
                Throw New FileNotFoundException(ex.Message, path, ex)
            End Try
            If catalog.FolderExists(location.InnerPath) Then Return New FileEntry(location.Name, FileAttributes.Directory, 0, DateTime.MinValue)
            Dim entry As ZipEntryInfo = catalog.FindFile(location.InnerPath)
            If entry Is Nothing Then Throw New FileNotFoundException("zip の中に見つかりません: " & location.FullPath, path)
            Return New FileEntry(location.Name, FileAttributes.Normal, entry.UncompressedSize, entry.LastWriteTime.ToUniversalTime())
        End Function

        ''' <summary>
        ''' location の上（location は含まない）のフォルダのうち、zip の中に今もあるいちばん近いもの（<see cref="ArchivePath.FullPath"/>）。表示中の zip の中の
        ''' フォルダが消えたときに移る先（02 §5.6）。zip の根も上へたどる先に入れる（根は location が根でなければいつもある）。zip がない・読めない・location が
        ''' 根なら Nothing（呼び出し側が zip のあるフォルダから上をたどる）。利用者の操作ではないので、クラウドのみの zip は、目録を覚えていなければ読まずに
        ''' Nothing を返す（読むとダウンロードされるため。04 §9）。
        ''' </summary>
        Public Function FindExistingFolder(location As ArchivePath) As String
            If location Is Nothing Then Throw New ArgumentNullException(NameOf(location))
            If location.IsRoot Then Return Nothing
            Dim catalog As ZipCatalog
            Try
                catalog = CatalogOf(location.ZipPath, Nothing, readCloudOnly:=False)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is InvalidDataException
                Return Nothing
            End Try
            If catalog Is Nothing Then Return Nothing
            Dim current As ArchivePath = location.Parent
            While current IsNot Nothing
                If catalog.FolderExists(current.InnerPath) Then Return current.FullPath
                current = current.Parent
            End While
            Return Nothing
        End Function

        ''' <summary>
        ''' zipPath の目録（覚えたもの・読んだもの）。zip がない・フォルダなら <see cref="DirectoryNotFoundException"/>。readCloudOnly が False なら、クラウドのみの
        ''' zip は、覚えていなければ読まずに Nothing を返す。
        ''' </summary>
        Private Function CatalogOf(zipPath As String, beforeDownload As Action, Optional readCloudOnly As Boolean = True) As ZipCatalog
            Dim zip As FileEntry
            Try
                zip = _reader.GetEntry(zipPath)
            Catch ex As FileNotFoundException
                ' 表示中のフォルダが消えたときと同じに扱う（02 §5.6）
                Throw New DirectoryNotFoundException("zip が見つかりません: " & zipPath, ex)
            End Try
            If zip.IsDirectory Then Throw New DirectoryNotFoundException("zip が見つかりません（フォルダです）: " & zipPath)
            Dim catalog As ZipCatalog = _cache.TryGet(zipPath, zip.Size, zip.LastWriteTimeUtc)
            If catalog IsNot Nothing Then Return catalog
            If zip.IsCloudOnly Then
                If Not readCloudOnly Then Return Nothing
                If beforeDownload IsNot Nothing Then beforeDownload()
            End If
            Return _cache.GetOrRead(zipPath, zip.Size, zip.LastWriteTimeUtc)
        End Function

    End Class

End Namespace
