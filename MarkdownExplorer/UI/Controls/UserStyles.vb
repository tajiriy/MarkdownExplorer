Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

''' <summary>
''' 独自スタイル（02 §7.8。M4 までは独自 CSS。M2-46）を読む。設定（<c>Viewer.UserStyle</c>・<c>Viewer.StylesFolder</c>）のファイルを、場所ごとの関所を
''' 通して UI スレッドの外で読む。プレビューとビューワで共通に使う（ページへの差し込みは <see cref="MarkdownPage.SetStyle"/>）。
''' </summary>
Friend NotInheritable Class UserStyles

    Private Sub New()
    End Sub

    ''' <summary>選んでいる独自スタイルのファイルのパス（選んでいない・名前に使えない〔設定のファイルを手で直した〕なら Nothing）。</summary>
    Friend Shared Function SelectedPath() As String
        Dim viewer As ViewerSettings = AppServices.Settings.Viewer
        Dim name As String = If(viewer.UserStyle, "").Trim()
        If UserStyleCatalog.CheckName(name) <> UserStyleNameProblem.None Then Return Nothing
        Return UserStyleCatalog.PathFor(UserStyleCatalog.ResolveFolder(viewer.StylesFolder, AppServices.Paths.StylesFolder), name)
    End Function

    ''' <summary>
    ''' 選んでいる独自スタイルを読む。選んでいなければ Nothing。読めなかったら、記録して理由を返す（name は記録に書く名前）。UI スレッドで呼び、結果も UI スレッドで受ける。
    ''' </summary>
    Friend Shared Async Function LoadAsync(name As String) As Task(Of UserStyleRead)
        Dim path As String = SelectedPath()
        If path Is Nothing Then Return Nothing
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
