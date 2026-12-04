Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

''' <summary>
''' 独自 CSS（02 §7.4。M2-46）を読む。設定（<c>Viewer.CustomCss</c>）のファイルを、場所ごとの関所を通して UI スレッドの外で読む。プレビューとビューワで
''' 共通に使う（ページへの差し込みは <see cref="MarkdownPage.SetStyle"/>）。
''' </summary>
Friend NotInheritable Class UserStyles

    Private Sub New()
    End Sub

    ''' <summary>
    ''' 設定の独自 CSS を読む。設定がなければ Nothing。読めなかったら、記録して理由を返す（name は記録に書く名前）。UI スレッドで呼び、結果も UI スレッドで受ける。
    ''' </summary>
    Friend Shared Async Function LoadAsync(name As String) As Task(Of UserStyleRead)
        Dim path As String = AppServices.Settings.Viewer.CustomCss
        If String.IsNullOrWhiteSpace(path) Then Return Nothing
        path = path.Trim()
        Try
            Dim reader As New FileAttributesReader()
            Dim result As GateResult(Of UserStyleRead) = Await AppServices.PreviewReads.RunAsync(path, Function() UserStyleSheet.Read(path, reader))
            Dim style As UserStyleRead
            If result.Outcome = GateOutcome.Completed Then
                style = result.Value
            Else
                style = UserStyleRead.Failed("時間内に読めませんでした")
            End If
            If style.Problem IsNot Nothing Then
                AppServices.Log.Write(LogLevel.Warning, name & ": 独自 CSS を読まなかった（" & style.Problem & "）: " & path)
            Else
                AppServices.Log.Write(LogLevel.Info, name & ": 独自 CSS を読んだ（" & style.Css.Length & " 文字）: " & path)
            End If
            Return style
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Warning, name & ": 独自 CSS を読めなかった: " & path & "（" & ex.GetType().Name & "）")
            Return UserStyleRead.Failed(DocumentReader.FailureText(ex, path).TrimEnd("。"c))
        End Try
    End Function

End Class
