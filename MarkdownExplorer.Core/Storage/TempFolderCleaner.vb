Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Storage

    ''' <summary>片付けの結果（<see cref="TempFolderCleaner.CleanUp"/>）。</summary>
    Public NotInheritable Class TempCleanupResult

        Friend Sub New(deletedFolders As Integer, keptFolders As Integer, keptFiles As Integer)
            Me.DeletedFolders = deletedFolders
            Me.KeptFolders = keptFolders
            Me.KeptFiles = keptFiles
        End Sub

        ''' <summary>消し終えた前の起動のフォルダの数。</summary>
        Public ReadOnly Property DeletedFolders As Integer

        ''' <summary>中に消せないもの（使用中など）があって残した、前の起動のフォルダの数。</summary>
        Public ReadOnly Property KeptFolders As Integer

        ''' <summary>消せずに残したファイルの数。</summary>
        Public ReadOnly Property KeptFiles As Integer

    End Class

    ''' <summary>
    ''' 起動ごとの一時フォルダ（<c>temp\run-&lt;乱数&gt;</c>）の名前を決め、前の起動のものを消す（04 §11・§15。M4-107）。消すのは自分のもの以外の <c>run-*</c> だけ
    ''' （起動の直後に取り出したファイルを消さない）。使われているファイルは残して進み、残したものは次の起動で消す。ジャンクションなどのリパースポイントの中には
    ''' 降りない（リンクだけを消す）。ファイルに触れるので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class TempFolderCleaner

        Private Sub New()
        End Sub

        ''' <summary>起動ごとの一時フォルダの名前に使う乱数（英小文字と数字の 12 文字）。</summary>
        Public Shared Function NewRunId() As String
            Return Guid.NewGuid().ToString("N").Substring(0, 12)
        End Function

        ''' <summary>
        ''' tempFolder の直下の <c>run-*</c> のうち、currentRunFolder（今の起動のもの。大文字小文字は区別しない）以外を消す。tempFolder がなければ何もしない。
        ''' 読み取り専用の属性は外して消す（ほかの属性は変えない）。
        ''' </summary>
        Public Shared Function CleanUp(tempFolder As String, currentRunFolder As String, log As ILog, token As CancellationToken) As TempCleanupResult
            If String.IsNullOrEmpty(tempFolder) Then Throw New ArgumentException("一時フォルダが空です。", NameOf(tempFolder))
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            Dim current As String = If(currentRunFolder, "").TrimEnd("\"c)
            Dim deleted As Integer = 0
            Dim keptFolders As Integer = 0
            Dim keptFiles As Integer = 0
            Dim folders As List(Of String)
            Try
                If Not Directory.Exists(LongPath.ToExtended(tempFolder)) Then Return New TempCleanupResult(0, 0, 0)
                folders = Directory.GetDirectories(LongPath.ToExtended(tempFolder), AppDataPaths.RunFolderPrefix & "*").Select(Function(folder) LongPath.ToNormal(folder)).ToList()
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Warning, "一時フォルダを読めなかった（前の起動のものを片付けない）: " & tempFolder, ex)
                Return New TempCleanupResult(0, 0, 0)
            End Try
            For Each folder As String In folders
                token.ThrowIfCancellationRequested()
                If String.Equals(folder.TrimEnd("\"c), current, StringComparison.OrdinalIgnoreCase) Then Continue For
                ' 名前が run- で始まるファイルの検索は、短い名前（8.3）にも当たるので、名前を確かめ直す
                If Not Path.GetFileName(folder).StartsWith(AppDataPaths.RunFolderPrefix, StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim kept As Integer = DeleteTree(folder, log, token)
                If kept = 0 Then
                    deleted += 1
                Else
                    keptFolders += 1
                    keptFiles += kept
                End If
            Next
            If deleted > 0 OrElse keptFolders > 0 Then
                log.Write(LogLevel.Info, String.Format("前の起動の一時フォルダを片付けた（{0} 個を消した。{1} 個は、使われているファイルなど {2} 個を残した。次の起動で消す）", deleted, keptFolders, keptFiles))
            End If
            Return New TempCleanupResult(deleted, keptFolders, keptFiles)
        End Function

        ''' <summary>folder を中身ごと消す（リパースポイントには降りない）。消せずに残したファイル・フォルダの数を返す。</summary>
        Private Shared Function DeleteTree(folder As String, log As ILog, token As CancellationToken) As Integer
            Dim extended As String = LongPath.ToExtended(folder)
            Dim kept As Integer = 0
            Try
                If (File.GetAttributes(extended) And FileAttributes.ReparsePoint) = 0 Then
                    For Each filePath As String In Directory.GetFiles(extended)
                        token.ThrowIfCancellationRequested()
                        If Not DeleteFile(filePath, log) Then kept += 1
                    Next
                    For Each child As String In Directory.GetDirectories(extended)
                        kept += DeleteTree(LongPath.ToNormal(child), log, token)
                    Next
                End If
                If kept = 0 Then Directory.Delete(extended, False)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Debug, "一時フォルダを消せなかった（次の起動で消す）: " & folder & "（" & ex.Message & "）")
                kept += 1
            End Try
            Return kept
        End Function

        ''' <summary>ファイルを消す（読み取り専用なら外して）。消せなければ記録して False。</summary>
        Private Shared Function DeleteFile(path As String, log As ILog) As Boolean
            Try
                Dim attributes As FileAttributes = File.GetAttributes(path)
                If (attributes And FileAttributes.ReadOnly) <> 0 Then File.SetAttributes(path, attributes And Not FileAttributes.ReadOnly)
                File.Delete(path)
                Return True
            Catch ex As FileNotFoundException
                ' 先に消えた（消せたのと同じ）
                Return True
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                log.Write(LogLevel.Debug, "一時ファイルを消せなかった（使われているなど。次の起動で消す）: " & LongPath.ToNormal(path) & "（" & ex.Message & "）")
                Return False
            End Try
        End Function

    End Class

End Namespace
