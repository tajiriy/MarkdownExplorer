Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem

Namespace Viewer

    ''' <summary>
    ''' ビューワの zip の中の文書（02 §5.6。04 §15。M4-108a）。文書は zip の中のパスで持ち、読むのは置き場（<see cref="ZipCache"/>）に取り出したファイル。
    ''' 閲覧だけにする（編集モード・外部エディタ・自動リロードを使わない）。
    ''' </summary>
    Public NotInheritable Class ArchiveDocument

        Private Sub New()
        End Sub

        ''' <summary>編集できないことの知らせ（ボタンのヒント・キーで押したときのステータスバー）。</summary>
        Public Const ReadOnlyText As String = "zip の中の文書は編集できません"

        ''' <summary>ステータスバーの自動リロードの欄（zip の中の文書は見張らない。F5 で zip から取り出し直す）。</summary>
        Public Const AutoReloadText As String = "自動リロード: 無効（zip の中）"

        ''' <summary>クイックオープンの先頭の ./ を使えないときの知らせ（根の zip は索引に入っていない。02 §5.6）。</summary>
        Public Const ScopeUnavailableText As String = "zip の中では ./ は使えません"

        ''' <summary>ファイルパネルで、zip がクラウドのみなので目録を読まなかったときの行（読むとダウンロードされる。04 §9）。</summary>
        Public Const PanelCloudOnlyText As String = "（zip がクラウドにだけあるので、読みません）"

        ''' <summary>
        ''' path が zip の中の文書でありうるか（途中の要素の名前が <c>.zip</c> で終わる）。ファイルに触れないので、UI スレッドで呼んでよい（その要素がファイルか
        ''' 〔名前が <c>.zip</c> のフォルダでないか〕は、読むときに確かめる）。
        ''' </summary>
        Public Shared Function MayBeInZip(path As String) As Boolean
            Return ArchivePath.ZipCandidates(path).Count > 0
        End Function

        ''' <summary>
        ''' zip の中の文書 location を取り出して読む（maxBytes まで）。zip がクラウドのみなら、allowCloudOnly のときだけ読む（読まなければ
        ''' <see cref="DocumentReadKind.CloudOnly"/>）。展開後の大きさが maxBytes を超えれば、取り出さずに <see cref="DocumentReadKind.TooLarge"/>。取り出さない
        ''' 項目（パスワード付きなど）は <see cref="ZipExtractException"/>。ファイルに触れるので、UI スレッドから呼ばない。zip の書き直しとの待ち合わせ
        ''' （<see cref="ZipLocks"/>）は呼び出し側が取る。
        ''' </summary>
        ''' <exception cref="FileNotFoundException">zip がない・zip の中に文書がない（フォルダを指す）。</exception>
        ''' <exception cref="InvalidDataException">zip として読めない・中身が壊れている。</exception>
        Public Shared Function Read(fetcher As ZipItemFetcher, location As ArchivePath, entries As IFileEntryReader, maxBytes As Long, allowCloudOnly As Boolean,
                                    cancellation As CancellationToken) As DocumentRead
            If fetcher Is Nothing Then Throw New ArgumentNullException(NameOf(fetcher))
            If location Is Nothing Then Throw New ArgumentNullException(NameOf(location))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim fetched As ZipFetchResult = fetcher.Fetch(location, maxBytes, allowCloudOnly, cancellation)
            Select Case fetched.Kind
                Case ZipFetchKind.CloudOnly
                    Return New DocumentRead(DocumentReadKind.CloudOnly, 0)
                Case ZipFetchKind.TooLarge
                    Return New DocumentRead(DocumentReadKind.TooLarge, fetched.Entry.UncompressedSize)
                Case ZipFetchKind.Refused
                    Throw New ZipExtractException(fetched.Problem, location.InnerPath)
            End Select
            ' 置き場のファイルはクラウドのみにならない（一時フォルダ）。大きさは取り出す前に確かめている
            Return DocumentReader.Read(fetched.Path, entries, maxBytes, allowCloudDownload:=True)
        End Function

    End Class

End Namespace
