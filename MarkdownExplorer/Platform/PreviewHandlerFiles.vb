Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Preview

Namespace Platform

    ''' <summary>OS のプレビューハンドラに渡す前に読み直したファイルの状態（M4-134）。</summary>
    Friend NotInheritable Class HandlerFileCheck

        Friend Sub New(entry As FileEntry, isFromInternet As Boolean)
            Me.Entry = entry
            Me.IsFromInternet = isFromInternet
        End Sub

        ''' <summary>読み直した属性（クラウドのみのままなら、印は読んでいない）。</summary>
        Friend ReadOnly Property Entry As FileEntry

        ''' <summary>「インターネットから来た」印のゾーンが、ハンドラに渡さないもの（<see cref="HandlerPreview.IsBlockedZone"/>）。</summary>
        Friend ReadOnly Property IsFromInternet As Boolean

    End Class

    ''' <summary>
    ''' OS のプレビューハンドラに渡す前の、ファイルの読み直し（02 §6.2・04 §8。M4-134）。プレビューの関所の中で、UI スレッドの外で呼ぶ。
    ''' </summary>
    Friend NotInheritable Class PreviewHandlerFiles

        Private Sub New()
        End Sub

        Private Const ReadBufferSize As Integer = 1024 * 1024

        ''' <summary>
        ''' path の属性を読み直し、ファイルでクラウドのみでなければ「インターネットから来た」印を読む。クラウドのみのとき、download（利用者が「表示する」を
        ''' 押した）なら、ファイルを読み切ってダウンロードを終えさせてから読み直す（ハンドラの時間切れにダウンロードの時間を入れないため。07 §1 の 390）。
        ''' 読めない（見つからない・アクセス拒否・切断・印を読めないなど）ときは例外（印を読めないファイルは渡さない。07 §1 の 388）。
        ''' </summary>
        Friend Shared Function Check(path As String, download As Boolean) As HandlerFileCheck
            Dim reader As New FileAttributesReader()
            Dim entry As FileEntry = reader.GetEntry(path)
            If entry.IsDirectory Then Return New HandlerFileCheck(entry, False)
            If entry.IsCloudOnly Then
                If Not download Then Return New HandlerFileCheck(entry, False)
                ReadThrough(path)
                entry = reader.GetEntry(path)
                If entry.IsCloudOnly Then Return New HandlerFileCheck(entry, False)
            End If
            Return New HandlerFileCheck(entry, HandlerPreview.IsBlockedZone(ZoneIdentifier.ReadMark(path)))
        End Function

        ''' <summary>ファイルを終わりまで読む（中身は使わない。ほかのアプリの書き込み・名前の変更・削除を妨げない）。</summary>
        Private Shared Sub ReadThrough(path As String)
            Using stream As New FileStream(LongPath.ToExtended(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, ReadBufferSize,
                                           FileOptions.SequentialScan)
                Dim buffer(ReadBufferSize - 1) As Byte
                While stream.Read(buffer, 0, buffer.Length) > 0
                End While
            End Using
        End Sub

    End Class

End Namespace
