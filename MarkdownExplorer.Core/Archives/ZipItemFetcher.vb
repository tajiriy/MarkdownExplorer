Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Archives

    ''' <summary><see cref="ZipItemFetcher.Fetch"/> の結果の種類。</summary>
    Public Enum ZipFetchKind
        ''' <summary>取り出した（<see cref="ZipFetchResult.Path"/>）。</summary>
        Extracted
        ''' <summary>zip がクラウドのみなので、読まなかった（読むとダウンロードされる。04 §9）。</summary>
        CloudOnly
        ''' <summary>展開後の大きさが上限を超えるので、取り出さなかった。</summary>
        TooLarge
        ''' <summary>取り出さない項目（パスワード付き・対応していない圧縮方式など。<see cref="ZipFetchResult.Problem"/>）。</summary>
        Refused
    End Enum

    ''' <summary><see cref="ZipItemFetcher.Fetch"/> の結果。</summary>
    Public NotInheritable Class ZipFetchResult

        Friend Sub New(kind As ZipFetchKind, entry As ZipEntryInfo, path As String, problem As ZipExtractProblem)
            Me.Kind = kind
            Me.Entry = entry
            Me.Path = path
            Me.Problem = problem
        End Sub

        Public ReadOnly Property Kind As ZipFetchKind

        ''' <summary>目録の項目（<see cref="ZipFetchKind.CloudOnly"/> では Nothing。目録を読んでいないため）。</summary>
        Public ReadOnly Property Entry As ZipEntryInfo

        ''' <summary>取り出したファイルのパス（<see cref="ZipFetchKind.Extracted"/> のときだけ）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>取り出さないわけ（<see cref="ZipFetchKind.Refused"/> のときだけ）。</summary>
        Public ReadOnly Property Problem As ZipExtractProblem

    End Class

    ''' <summary>
    ''' zip の中のファイルを、使うときに置き場（<see cref="ZipCache"/>）へ取り出す（02 §5.6。04 §15。M4-108）。zip の属性を読み（クラウドのみなら、許された
    ''' ときだけ読む）、目録（大きさ・更新日時が同じなら覚えたもの）から項目を探し、取り出せる項目か・上限以下かを確かめてから取り出す（置き場のファイルが
    ''' 取り出したときのままなら、取り出さずに返す）。ファイルに触れるので、UI スレッドから呼ばない（本体のプレビュー・配信は場所ごとの関所を通す）。
    ''' zip の書き直しとの待ち合わせ（<see cref="ZipLocks"/>）は呼び出し側が取る。
    ''' </summary>
    Public NotInheritable Class ZipItemFetcher

        Private ReadOnly _catalogs As ZipCatalogCache
        Private ReadOnly _reader As IFileEntryReader
        Private ReadOnly _cache As ZipCache

        Public Sub New(catalogs As ZipCatalogCache, reader As IFileEntryReader, cache As ZipCache)
            If catalogs Is Nothing Then Throw New ArgumentNullException(NameOf(catalogs))
            If reader Is Nothing Then Throw New ArgumentNullException(NameOf(reader))
            If cache Is Nothing Then Throw New ArgumentNullException(NameOf(cache))
            _catalogs = catalogs
            _reader = reader
            _cache = cache
        End Sub

        ''' <summary>
        ''' location（zip の中のファイル）を取り出す。zip がクラウドのみで allowCloudOnly が False なら、読まずに <see cref="ZipFetchKind.CloudOnly"/>。取り出さない
        ''' 項目は <see cref="ZipFetchKind.Refused"/>、展開後の大きさが maxBytes を超えるなら <see cref="ZipFetchKind.TooLarge"/>（わけは大きさより先に見る）。
        ''' written は、取り出すときに書いたバイト数を受ける（進み具合）。markReadOnly は、取り出したファイルを読み取り専用にする（既定のアプリへ渡す写し）。
        ''' </summary>
        ''' <exception cref="FileNotFoundException">zip がない・フォルダ、zip の中にそのファイルがない（フォルダを指す）。</exception>
        ''' <exception cref="InvalidDataException">zip として読めない・項目の中身が壊れている。</exception>
        ''' <exception cref="IOException">読めない・書けない（切断・空きがないなど）。</exception>
        ''' <exception cref="UnauthorizedAccessException">アクセスが拒否された。</exception>
        ''' <exception cref="OperationCanceledException">token で取り消した。</exception>
        Public Function Fetch(location As ArchivePath, maxBytes As Long, allowCloudOnly As Boolean, token As CancellationToken,
                              Optional written As Action(Of Long) = Nothing, Optional markReadOnly As Boolean = False) As ZipFetchResult
            If location Is Nothing Then Throw New ArgumentNullException(NameOf(location))
            If location.IsRoot Then Throw New ArgumentException("zip の中のファイルではありません: " & location.ZipPath, NameOf(location))
            Dim zip As FileEntry = _reader.GetEntry(location.ZipPath)
            If zip.IsDirectory Then Throw New FileNotFoundException("zip が見つかりません（フォルダです）: " & location.ZipPath, location.ZipPath)
            If zip.IsCloudOnly AndAlso Not allowCloudOnly Then Return New ZipFetchResult(ZipFetchKind.CloudOnly, Nothing, Nothing, ZipExtractProblem.None)
            token.ThrowIfCancellationRequested()
            Dim catalog As ZipCatalog = _catalogs.GetOrRead(location.ZipPath, zip.Size, zip.LastWriteTimeUtc)
            Dim entry As ZipEntryInfo = catalog.FindFile(location.InnerPath)
            If entry Is Nothing Then Throw New FileNotFoundException("zip の中に見つかりません: " & location.FullPath, location.FullPath)
            Dim problem As ZipExtractProblem = ZipExtractor.CheckEntry(entry)
            If problem <> ZipExtractProblem.None Then Return New ZipFetchResult(ZipFetchKind.Refused, entry, Nothing, problem)
            If entry.UncompressedSize > maxBytes Then Return New ZipFetchResult(ZipFetchKind.TooLarge, entry, Nothing, ZipExtractProblem.None)
            Dim path As String = _cache.GetFile(location.ZipPath, zip.Size, zip.LastWriteTimeUtc, entry, token, written, markReadOnly)
            Return New ZipFetchResult(ZipFetchKind.Extracted, entry, path, ZipExtractProblem.None)
        End Function

    End Class

End Namespace
