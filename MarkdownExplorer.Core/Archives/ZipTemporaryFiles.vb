Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Archives

    ''' <summary>
    ''' zip を作る・書き直す処理（<see cref="ZipCreator"/>・<see cref="ZipRewriter"/>）が使う、一時ファイルの片付け（RF-14）。
    ''' 消せなくても記録するだけで、呼び出し元の流れを止めない。
    ''' </summary>
    Friend NotInheritable Class ZipTemporaryFiles

        Private Sub New()
        End Sub

        ''' <summary>
        ''' path のファイルを消す（消せなければ記録するだけ）。属性は、消すのを妨げる読み取り専用だけを外す（隠し属性は消すのに外さなくてよい。開いたままの
        ''' ファイルは消せずに残るが、属性は変えられてしまうので、ほかは触らない）。
        ''' </summary>
        Friend Shared Sub DeleteQuietly(log As ILog, path As String, what As String)
            Try
                Dim extended As String = LongPath.ToExtended(path)
                If Not File.Exists(extended) Then Return
                Dim attributes As FileAttributes = File.GetAttributes(extended)
                If (attributes And FileAttributes.ReadOnly) <> 0 Then File.SetAttributes(extended, attributes And Not FileAttributes.ReadOnly)
                File.Delete(extended)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Warning, what & "を消せなかった: " & path, ex)
            End Try
        End Sub

        ''' <summary>
        ''' 同じ zip の名前の古い一時ファイル（隠しの <c>.&lt;名前の先頭 40 文字&gt;.&lt;8 文字&gt;.tmp</c>。<paramref name="includeBackups"/> のときは退避先の
        ''' <c>.bak</c> も。落ちたときなどに残ったもの）を消す（書いている途中のものは開いたままなので、消せずに残る）。1 つを確かめられなくても、残りの候補は見る。
        ''' </summary>
        Friend Shared Sub DeleteStale(log As ILog, folder As String, zipName As String, includeBackups As Boolean, backupExtension As String, what As String)
            Dim prefix As String = "." & ZipCreator.NameHead(zipName) & "."
            Try
                For Each candidate As String In Directory.EnumerateFiles(LongPath.ToExtended(folder), prefix & "*")
                    Dim name As String = Path.GetFileName(candidate)
                    If Not ZipCreator.IsTemporaryName(name, prefix) AndAlso
                       Not (includeBackups AndAlso ZipCreator.IsTemporaryName(name, prefix, backupExtension)) Then Continue For
                    Try
                        If (File.GetAttributes(candidate) And FileAttributes.Hidden) = 0 Then Continue For
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        log.Write(LogLevel.Warning, "前に残った " & what & "を確かめられなかった: " & LongPath.ToNormal(candidate), ex)
                        Continue For
                    End Try
                    log.Write(LogLevel.Info, "前に残った " & what & "を消す: " & LongPath.ToNormal(candidate))
                    DeleteQuietly(log, LongPath.ToNormal(candidate), "前に残った " & what)
                Next
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Warning, "前に残った " & what & "を確かめられなかった: " & folder, ex)
            End Try
        End Sub

    End Class

End Namespace
