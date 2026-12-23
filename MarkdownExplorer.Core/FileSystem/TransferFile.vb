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
            WriteBytes(path, bytes, log, AddressOf IO.File.Replace)
        End Sub

        ''' <summary>
        ''' <see cref="WriteBytes(String, Byte(), ILog)"/> の本体（置き換えの呼び出しを差し替えられる。単体テストで、置き換えの失敗〔1176 など〕を再現する。M4-291）。
        ''' 一時ファイルは、ディスクへ書き出して（<c>Flush(True)</c>）から置き換える。置き換えは退避先（同じフォルダの <c>名前.8 文字.bak</c>）を付けて呼び、
        ''' 置き換えに失敗して置き換える先がなくなったとき（ERROR_UNABLE_TO_MOVE_REPLACEMENT〔1176〕・ERROR_UNABLE_TO_MOVE_REPLACEMENT_2〔1177〕など）は、一時
        ''' ファイル（書き出した新しい中身）を元の名前に移す（なければ退避先の元のファイルを戻す）。置き換える先が残っているときは、置き換えていないので
        ''' 一時ファイルを消す。置き換える先がない間は、一時ファイルも退避先も消さない。
        ''' </summary>
        Friend Shared Sub WriteBytes(path As String, bytes As Byte(), log As ILog, replacer As Action(Of String, String, String))
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
            Dim logger As ILog = If(log, CType(NullLog.Instance, ILog))
            Dim target As String = LongPath.ToExtended(path)
            Dim suffix As String = Guid.NewGuid().ToString("N").Substring(0, 8)
            Dim temporary As String = target & "." & suffix & ".tmp"
            Dim backup As String = target & "." & suffix & ".bak"
            Dim replacing As Boolean = False
            Try
                Using stream As New IO.FileStream(temporary, IO.FileMode.Create, IO.FileAccess.Write, IO.FileShare.None)
                    stream.Write(bytes, 0, bytes.Length)
                    stream.Flush(True)
                End Using
                If IO.File.Exists(target) Then
                    replacing = True
                    replacer(temporary, target, backup)
                    DeleteQuietly(backup, logger)
                Else
                    IO.File.Move(temporary, target)
                End If
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                If replacing Then
                    ' 新しい中身が元の名前に入ったときは、書き込みは成り立っているので、失敗として伝えない
                    If Recover(temporary, target, backup, logger, ex) Then Return
                Else
                    DeleteQuietly(temporary, logger)
                End If
                Throw
            End Try
        End Sub

        ''' <summary>
        ''' 置き換えに失敗した後の片付け（<see cref="WriteBytes(String, Byte(), ILog, Action(Of String, String, String))"/>）。置き換える先が残っていれば一時ファイルを
        ''' 消し、False（呼び出し側が元の例外を投げ直す。文書は元のまま）。なくなっていれば、一時ファイル（新しい中身）を元の名前へ移して True（書き込みは
        ''' 成り立っている。退避先の元の中身は消す）。一時ファイルがなければ、退避先（元の中身）を戻して False。戻せなかったとき（移す操作が失敗した・どれも
        ''' ない）は、新しい中身と元の中身の残っている場所を文に入れた <see cref="IO.IOException"/>（元の例外を内側に持つ）を投げる。
        ''' </summary>
        Private Shared Function Recover(temporary As String, target As String, backup As String, log As ILog, original As Exception) As Boolean
            If IO.File.Exists(target) Then
                DeleteQuietly(temporary, log)
                If IO.File.Exists(backup) Then log.Write(LogLevel.Warning, "置き換えに失敗した書き出しの退避先が残った: " & backup)
                Return False
            End If
            Dim shownTarget As String = Shown(target)
            Dim shownTemporary As String = Shown(temporary)
            Dim shownBackup As String = Shown(backup)
            Try
                If IO.File.Exists(temporary) Then
                    IO.File.Move(temporary, target)
                    log.Write(LogLevel.Warning, "置き換えに失敗し、置き換える先がないので、書き出した中身を元の名前に移した: " & shownTarget, original)
                    DeleteQuietly(backup, log)
                    Return True
                ElseIf IO.File.Exists(backup) Then
                    IO.File.Move(backup, target)
                    log.Write(LogLevel.Warning, "置き換えに失敗したので、元のファイルを戻した: " & shownTarget)
                    Return False
                End If
            Catch ex As Exception
                ' 想定外も含めて、元の例外を失わずに、残っている場所を知らせる
                log.Write(LogLevel.Error, "置き換えに失敗したファイルを戻せなかった（一時ファイル・退避先は残す）: " & shownTarget, ex)
                Throw New IO.IOException("文書が元の名前にありません。新しい中身は " & shownTemporary & "、元の中身は " & shownBackup & " に残っています。（" & original.Message & "）", original)
            End Try
            log.Write(LogLevel.Error, "置き換えに失敗し、戻せなかった（置き換える先も一時ファイルも退避先もない）: " & shownTarget)
            Throw New IO.IOException("文書が元の名前になく、戻せませんでした（" & shownTarget & "）。（" & original.Message & "）", original)
        End Function

        ''' <summary>利用者に見せるパス（長いパスの印を除く）。</summary>
        Private Shared Function Shown(path As String) As String
            If path.StartsWith("\\?\UNC\", StringComparison.Ordinal) Then Return "\\" & path.Substring(8)
            If path.StartsWith("\\?\", StringComparison.Ordinal) Then Return path.Substring(4)
            Return path
        End Function


        ''' <summary>ファイルを消す。消せなければ記録する（元の例外〔書けなかったわけ〕は呼び出し側へ投げ直す）。</summary>
        Private Shared Sub DeleteQuietly(file As String, log As ILog)
            Try
                If IO.File.Exists(file) Then IO.File.Delete(file)
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Warning, "書き出しの一時ファイルを消せなかった: " & file, ex)
            End Try
        End Sub

    End Class

End Namespace
