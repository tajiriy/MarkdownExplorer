Imports System.Text
Imports MarkdownExplorer.Core.Logging

Namespace FileSystem

    ''' <summary>
    ''' エクスポート／インポートのファイル（設定・ピン。02 §4.2・§10。M3-45・M3-46）と、PDF 出力のファイル（02 §7.6。M4-46）を読み書きする。長いパスでも使えるように <c>\\?\</c> を付けて開く。
    ''' ファイルの I/O なので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class TransferFile

        Private Sub New()
        End Sub

        ''' <summary>読むファイルの大きさの上限の既定（設定・ピンの書き出しは数十 KB。大きすぎるものは、書き出したファイルではない）。</summary>
        Public Const DefaultMaxBytes As Long = 4L * 1024 * 1024

        ''' <summary>UTF-8 で読む（BOM があれば、それに従う）。maxBytes を超えるときは Nothing（読まない）。</summary>
        ''' <exception cref="IO.IOException">読めない（ない、使用中など）。</exception>
        ''' <exception cref="UnauthorizedAccessException">読む権限がない。</exception>
        Public Shared Function ReadText(path As String, maxBytes As Long) As String
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim target As String = LongPath.ToExtended(path)
            If New IO.FileInfo(target).Length > maxBytes Then Return Nothing
            Return IO.File.ReadAllText(target, Encoding.UTF8)
        End Function

        ''' <summary>
        ''' UTF-8（BOM なし）で書く。同じフォルダの一時ファイル（<c>名前.ランダムな 8 文字.tmp</c>。利用者のファイルと重ならないように。M3-55）に書いてから
        ''' 置き換える（途中で失敗しても、前のファイルを壊さない。設定のファイルの保存と同じ）。失敗したら、一時ファイルを消してから例外を投げ直す（利用者の
        ''' 選んだフォルダに残さない）。
        ''' </summary>
        ''' <exception cref="IO.IOException">書けない。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない。</exception>
        ''' <param name="log">一時ファイルを消せなかったときに記録する（既定は記録しない）。</param>
        Public Shared Sub WriteText(path As String, text As String, Optional log As ILog = Nothing)
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            WriteBytes(path, New UTF8Encoding(False).GetBytes(text), log)
        End Sub

        ''' <summary>
        ''' バイト列を書く（PDF 出力。M4-46）。<see cref="WriteText"/> と同じく、同じフォルダの一時ファイルに書いてから置き換え、失敗したら一時ファイルを消して
        ''' 例外を投げ直す。
        ''' </summary>
        ''' <exception cref="IO.IOException">書けない。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない。</exception>
        ''' <param name="log">一時ファイルを消せなかったときに記録する（既定は記録しない）。</param>
        Public Shared Sub WriteBytes(path As String, bytes As Byte(), Optional log As ILog = Nothing)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
            Dim target As String = LongPath.ToExtended(path)
            Dim temporary As String = target & "." & Guid.NewGuid().ToString("N").Substring(0, 8) & ".tmp"
            Try
                IO.File.WriteAllBytes(temporary, bytes)
                If IO.File.Exists(target) Then
                    IO.File.Replace(temporary, target, Nothing)
                Else
                    IO.File.Move(temporary, target)
                End If
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                DeleteTemporary(temporary, If(log, CType(NullLog.Instance, ILog)))
                Throw
            End Try
        End Sub

        ''' <summary>書けなかったときの一時ファイルを消す。消せなければ記録する（元の例外〔書けなかったわけ〕は呼び出し側へ投げ直す）。</summary>
        Private Shared Sub DeleteTemporary(temporary As String, log As ILog)
            Try
                If IO.File.Exists(temporary) Then IO.File.Delete(temporary)
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Warning, "書き出しの一時ファイルを消せなかった: " & temporary, ex)
            End Try
        End Sub

    End Class

End Namespace
