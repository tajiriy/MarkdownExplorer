Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem

Namespace Documents

    ''' <summary><see cref="ServedFileReader.Read"/> の結果の種類。</summary>
    Public Enum ServedFileKind
        ''' <summary>読んだ（<see cref="ServedFile.Bytes"/>）。</summary>
        Read
        ''' <summary>クラウドのみのファイルなので読まなかった（ダウンロードさせない。04 §9）。</summary>
        CloudOnly
        ''' <summary>上限より大きいので読まなかった。</summary>
        TooLarge
        ''' <summary>ファイルではない（フォルダ。zip の中の取り出さない項目も）。</summary>
        NotFile
        ''' <summary>今は読まない（zip がクラウドのみ・zip を書き直している。M4-108）。<see cref="ServedFile.Placeholder"/> を代わりの画像にする。</summary>
        Unavailable
        ''' <summary>リンクを通ってほかのネットワークの共有へ出る（自動の読み込みでは読まない。04 §7.1。M4-288）。</summary>
        ToAnotherShare
    End Enum

    ''' <summary>配信するファイルの読み込みの結果。</summary>
    Public NotInheritable Class ServedFile

        Friend Sub New(kind As ServedFileKind, Optional bytes As Byte() = Nothing, Optional placeholder As String = Nothing)
            Me.Kind = kind
            Me.Bytes = bytes
            Me.Placeholder = placeholder
        End Sub

        Public ReadOnly Property Kind As ServedFileKind

        ''' <summary>読んだ中身（<see cref="ServedFileKind.Read"/> のときだけ）。</summary>
        Public ReadOnly Property Bytes As Byte()

        ''' <summary>代わりの画像（SVG。<see cref="ServedFileKind.Unavailable"/> のときだけ）。</summary>
        Public ReadOnly Property Placeholder As String

    End Class

    ''' <summary>
    ''' ページへ配信するファイル（Markdown が参照する画像・表示中のファイル自体。04 §7・§9。M2-07・M2-07a・M2-37a）を読む。読む前に属性・大きさを見て、
    ''' クラウドのみのファイルは、ダウンロードしてよいとき（ビューワ、利用者が「表示する」を押した表示対象）を除いて開かない。大きすぎるものも読まない。
    ''' 開いた後も大きさを見直し、上限までしか読まない。呼んだスレッドで読むので、UI スレッドからは呼ばず、場所ごとの関所（<see cref="ReadGate"/>）を通して呼ぶ。
    ''' </summary>
    Public NotInheritable Class ServedFileReader

        Private Sub New()
        End Sub

        ''' <summary>
        ''' クラウドのみの画像の代わりに返す画像（SVG。プレビューではダウンロードさせない。04 §9。文字だけで、スクリプト・外への参照はない）。
        ''' </summary>
        Public Const CloudOnlyPlaceholder As String =
            "<svg xmlns=""http://www.w3.org/2000/svg"" width=""360"" height=""40"" viewBox=""0 0 360 40"">" &
            "<rect x=""0.5"" y=""0.5"" width=""359"" height=""39"" rx=""4"" fill=""#f6f8fa"" stroke=""#d0d7de"" stroke-dasharray=""4 3""/>" &
            "<text x=""180"" y=""25"" font-family=""Segoe UI, Meiryo, sans-serif"" font-size=""13"" fill=""#57606a"" text-anchor=""middle"">" &
            "クラウドのみの画像（プレビューではダウンロードしません）</text></svg>"

        ''' <summary>zip がクラウドのみなので、zip の中の画像を取り出さなかったときに返す画像（04 §9・§15。M4-108）。</summary>
        Public Const ArchiveCloudOnlyPlaceholder As String =
            "<svg xmlns=""http://www.w3.org/2000/svg"" width=""400"" height=""40"" viewBox=""0 0 400 40"">" &
            "<rect x=""0.5"" y=""0.5"" width=""399"" height=""39"" rx=""4"" fill=""#f6f8fa"" stroke=""#d0d7de"" stroke-dasharray=""4 3""/>" &
            "<text x=""200"" y=""25"" font-family=""Segoe UI, Meiryo, sans-serif"" font-size=""13"" fill=""#57606a"" text-anchor=""middle"">" &
            "zip がクラウドにだけあるので、画像を取り出していません</text></svg>"

        ''' <summary>zip を書き直している間に、zip の中の画像を求められたときに返す画像（待たない。04 §15。M4-108）。</summary>
        Public Const ArchiveBusyPlaceholder As String =
            "<svg xmlns=""http://www.w3.org/2000/svg"" width=""440"" height=""40"" viewBox=""0 0 440 40"">" &
            "<rect x=""0.5"" y=""0.5"" width=""439"" height=""39"" rx=""4"" fill=""#f6f8fa"" stroke=""#d0d7de"" stroke-dasharray=""4 3""/>" &
            "<text x=""220"" y=""25"" font-family=""Segoe UI, Meiryo, sans-serif"" font-size=""13"" fill=""#57606a"" text-anchor=""middle"">" &
            "zip を書き直しているので、画像を出していません（F5 で読み直せます）</text></svg>"

        ''' <summary>
        ''' path を読む。maxBytes は大きさの上限、allowCloudDownload が False なら、クラウドのみのファイルは開かない。読めない（見つからない・アクセス拒否・
        ''' 切断など）ときは、その例外を投げる。linkCheck があれば、属性を読む前に呼び、True なら
        ''' <see cref="ServedFileKind.ToAnotherShare"/> にして読まない（M4-288）。
        ''' </summary>
        Public Shared Function Read(path As String, entries As IFileEntryReader, maxBytes As Long, allowCloudDownload As Boolean,
                                    Optional linkCheck As Func(Of String, Boolean) = Nothing) As ServedFile
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            ' 属性を読む（対象を開く）より前に確かめる（ほかの共有へのシンボリックリンクだと、属性を読むだけで接続が出るため。M4-288）
            If linkCheck IsNot Nothing AndAlso linkCheck(path) Then Return New ServedFile(ServedFileKind.ToAnotherShare)
            Dim entry As FileEntry = entries.GetEntry(path)
            If entry.IsDirectory Then Return New ServedFile(ServedFileKind.NotFile)
            If entry.IsCloudOnly AndAlso Not allowCloudDownload Then Return New ServedFile(ServedFileKind.CloudOnly)
            If entry.Size > maxBytes Then Return New ServedFile(ServedFileKind.TooLarge)
            Using stream As New FileStream(LongPath.ToExtended(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Dim length As Long = stream.Length
                If length > maxBytes Then Return New ServedFile(ServedFileKind.TooLarge)
                Dim bytes(CInt(length) - 1) As Byte
                Dim offset As Integer = 0
                While offset < bytes.Length
                    Dim count As Integer = stream.Read(bytes, offset, bytes.Length - offset)
                    If count = 0 Then Exit While
                    offset += count
                End While
                ' 読む間に短くなった
                If offset < bytes.Length Then Array.Resize(bytes, offset)
                Return New ServedFile(ServedFileKind.Read, bytes)
            End Using
        End Function

        ''' <summary>
        ''' zip の中の画像（location。zip の根は除く）を、置き場に取り出してから読む（04 §15。M4-108）。zip を書き直している間は待たずに、zip がクラウドのみなら
        ''' 取り出さずに（ビューワでも。04 §9）、<see cref="ServedFileKind.Unavailable"/>（代わりの画像）にする。取り出さない項目は
        ''' <see cref="ServedFileKind.NotFile"/>、展開後の大きさが maxBytes を超えるものは <see cref="ServedFileKind.TooLarge"/>。ない・読めないときは
        ''' その例外（壊れた zip は <see cref="InvalidDataException"/>）を投げる。
        ''' </summary>
        Public Shared Function ReadArchived(location As ArchivePath, fetcher As ZipItemFetcher, locks As ZipLocks, entries As IFileEntryReader, maxBytes As Long) As ServedFile
            If location Is Nothing Then Throw New ArgumentNullException(NameOf(location))
            If fetcher Is Nothing Then Throw New ArgumentNullException(NameOf(fetcher))
            If locks Is Nothing Then Throw New ArgumentNullException(NameOf(locks))
            Dim lease As IDisposable = locks.TryEnterRead(location.ZipPath)
            If lease Is Nothing Then Return New ServedFile(ServedFileKind.Unavailable, placeholder:=ArchiveBusyPlaceholder)
            Try
                Dim fetched As ZipFetchResult = fetcher.Fetch(location, maxBytes, allowCloudOnly:=False, CancellationToken.None)
                Select Case fetched.Kind
                    Case ZipFetchKind.CloudOnly
                        Return New ServedFile(ServedFileKind.Unavailable, placeholder:=ArchiveCloudOnlyPlaceholder)
                    Case ZipFetchKind.TooLarge
                        Return New ServedFile(ServedFileKind.TooLarge)
                    Case ZipFetchKind.Refused
                        Return New ServedFile(ServedFileKind.NotFile)
                End Select
                Return Read(fetched.Path, entries, maxBytes, allowCloudDownload:=False)
            Finally
                lease.Dispose()
            End Try
        End Function

    End Class

End Namespace
