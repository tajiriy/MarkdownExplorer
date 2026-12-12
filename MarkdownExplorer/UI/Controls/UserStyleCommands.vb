Imports System.IO
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

''' <summary>
''' 独自スタイルの操作（02 §7.8 の「追加」「修正」「スタイルのフォルダを開く」。M4-75。スタイルエディタで開くのは <see cref="StyleEditorForm.OpenAsync"/>）。
''' 設定のビューワのページと、ビューワのツールバーの [Style] から使う。
''' UI スレッドで呼ぶ（ファイルの I/O は、場所ごとの関所を通して UI スレッドの外で行う）。
''' </summary>
Friend NotInheritable Class UserStyleCommands

    Private Sub New()
    End Sub

    ''' <summary>
    ''' 「独自スタイルを追加」のダイアログを出し（owner が持ち主）、作ったら独自スタイルを読み直させ（既定のフォルダを作ったときは、見張りも張り直す）、
    ''' スタイルエディタで開く（02 §7.8。M4-142。開けなければ、スタイルエディタがわけをメッセージで知らせる）。folder は作る先、createFolder は既定の
    ''' フォルダか（なければ作る）、existing は今ある名前。作った名前を返す（やめた・作れなかったら Nothing）。
    ''' </summary>
    Friend Shared Async Function AddAsync(owner As Form, folder As String, createFolder As Boolean, existing As IReadOnlyCollection(Of String)) As Task(Of String)
        Dim name As String
        Using dialog As New NewUserStyleForm(folder, createFolder, existing)
            dialog.ShowDialog(owner)
            ' 作れたかは、閉じ方ではなく作った名前で決める（作った後に閉じられた〔アプリの終了など〕ときも、読み直す）
            name = dialog.CreatedName
        End Using
        If name Is Nothing Then Return Nothing
        ' 先に読み直す（スタイルエディタで開けなくても、作ったものは一覧に出す）
        Await AppServices.UserStyles.RefreshAsync(rewatch:=True)
        Try
            Await StyleEditorForm.OpenAsync(owner, folder, name)
        Catch ex As Exception
            ' 想定外（記録する。作ったものは返して、呼んだ側が選べるようにする）
            AppServices.Log.Write(LogLevel.Error, "独自スタイルを作った後に、スタイルエディタで開けなかった: " & name, ex)
        End Try
        Return name
    End Function

    ''' <summary>
    ''' 「CSS をエディタで開く」: 独自スタイルのファイルを外部エディタで開く（1 行目。02 §7.8。M4-142）。開けなかったら、ステータスバー・メッセージに出す文を
    ''' 返す（開けたら Nothing）。
    ''' </summary>
    Friend Shared Function OpenCssAsync(folder As String, name As String) As Task(Of String)
        Return EditorLauncher.OpenAsync(UserStyleCatalog.PathFor(folder, name), 1)
    End Function

    ''' <summary>
    ''' スタイルのフォルダを、エクスプローラウィンドウで開く。createFolder（既定のフォルダ）なら、なければ作って独自スタイルを読み直させる（見張りも張り直す）。
    ''' 設定したフォルダがない・確かめられないときは開かずに、知らせる文を返す（開いたら Nothing）。
    ''' </summary>
    Friend Shared Async Function OpenFolderAsync(folder As String, createFolder As Boolean) As Task(Of String)
        Dim created As Boolean = False
        Try
            Dim result As GateResult(Of Boolean) = Await AppServices.PreviewReads.RunAsync(folder,
                Function()
                    Dim extended As String = LongPath.ToExtended(folder)
                    If Directory.Exists(extended) Then Return False
                    If Not createFolder Then Throw New DirectoryNotFoundException("スタイルのフォルダがない: " & folder)
                    Directory.CreateDirectory(extended)
                    Return True
                End Function)
            If result.Outcome <> GateOutcome.Completed Then Return "スタイルのフォルダを時間内に確かめられませんでした: " & folder
            created = result.Value
        Catch ex As DirectoryNotFoundException
            Return "スタイルのフォルダがありません（設定のフォルダを確かめてください）: " & folder
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダを開けなかった: " & folder, ex)
            Return "スタイルのフォルダを開けませんでした（" & DocumentReader.FailureText(ex, folder).TrimEnd("。"c) & "）"
        End Try
        If created Then AppServices.Log.Write(LogLevel.Info, "スタイルのフォルダを作った: " & folder)
        Dim host As HostForm = My.Application.Host
        If host IsNot Nothing Then host.ShowInExplorer(folder)
        If created Then Await AppServices.UserStyles.RefreshAsync(rewatch:=True)
        Return Nothing
    End Function

End Class
