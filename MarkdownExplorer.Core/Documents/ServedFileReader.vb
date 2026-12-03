Imports System.IO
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
        ''' <summary>ファイルではない（フォルダ）。</summary>
        NotFile
    End Enum

    ''' <summary>配信するファイルの読み込みの結果。</summary>
    Public NotInheritable Class ServedFile

        Friend Sub New(kind As ServedFileKind, Optional bytes As Byte() = Nothing)
            Me.Kind = kind
            Me.Bytes = bytes
        End Sub

        Public ReadOnly Property Kind As ServedFileKind

        ''' <summary>読んだ中身（<see cref="ServedFileKind.Read"/> のときだけ）。</summary>
        Public ReadOnly Property Bytes As Byte()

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

        ''' <summary>
        ''' path を読む。maxBytes は大きさの上限、allowCloudDownload が False なら、クラウドのみのファイルは開かない。読めない（見つからない・アクセス拒否・
        ''' 切断など）ときは、その例外を投げる。
        ''' </summary>
        Public Shared Function Read(path As String, entries As IFileEntryReader, maxBytes As Long, allowCloudDownload As Boolean) As ServedFile
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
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

    End Class

End Namespace
