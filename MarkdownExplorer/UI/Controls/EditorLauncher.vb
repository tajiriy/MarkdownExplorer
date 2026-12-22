Imports System.ComponentModel
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

''' <summary>
''' 外部エディタで開く（02 §8。M2-54）。設定のエディタ（空なら既定を探す。<see cref="AppServices.GetEditorAsync"/>）に、ファイルと行を渡して起動する。
''' 起動はシェルを通さずに、実行ファイルを直接起こす（<c>UseShellExecute</c> は False。関連付け・動詞・PATHEXT の解釈を通さない）。ビューワ・エクスプローラで共通に使う。
''' </summary>
Friend NotInheritable Class EditorLauncher

    Private Sub New()
    End Sub

    ''' <summary>
    ''' path（通常のパス）を line 行目（1 から）で開く。開けなかったら、ステータスバーに出す文を返す（開けたら Nothing）。UI スレッドで呼ぶ（起動は UI スレッドの外で行う）。
    ''' </summary>
    Friend Shared Async Function OpenAsync(path As String, line As Integer) As Task(Of String)
        If String.IsNullOrEmpty(path) Then Return Nothing
        Dim editor As EditorLaunch
        Try
            editor = Await AppServices.GetEditorAsync()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "外部エディタを探せなかった", ex)
            Return "外部エディタを探せませんでした（ログを確認してください）"
        End Try
        If String.IsNullOrWhiteSpace(editor.FileName) Then Return "外部エディタが設定されていません"
        ' 名前だけの実行ファイルは起こさない（このアプリの今のフォルダなどにある同じ名前の exe が動きうる。02 §5.4。S-07）
        If Not editor.IsFallback AndAlso ExternalEditor.NormalizeExecutablePath(editor.FileName) Is Nothing Then
            AppServices.Log.Write(LogLevel.Info, "外部エディタの実行ファイルが絶対パスでないので起こさなかった: " & editor.FileName)
            Return "外部エディタの実行ファイルは、フォルダから始まるパス（C:\... など）で指定してください"
        End If
        Dim launch As EditorLaunch
        Try
            launch = ExternalEditor.Prepare(editor.FileName, editor.Arguments, path, line)
        Catch ex As ArgumentException
            Return "外部エディタが設定されていません"
        End Try
        If launch Is Nothing Then
            ' .cmd・.bat などには、cmd.exe が解釈する文字を含むパスを安全に渡せない（02 §8）
            AppServices.Log.Write(LogLevel.Info, "外部エディタに渡せないパスなので開かなかった: " & path)
            Return "このパスはエディタに渡せません（ファイルの場所を開いて、エディタから開いてください）"
        End If
        Try
            ' 実行ファイルがネットワークの場所にあっても画面を止めないよう、起動は UI スレッドの外で行う
            Await Task.Run(
                Sub()
                    Dim info As New ProcessStartInfo(launch.FileName, launch.Arguments) With {.UseShellExecute = False, .WorkingDirectory = launch.WorkingDirectory}
                    Using process As Process = Process.Start(info)
                    End Using
                End Sub)
            AppServices.Log.Write(LogLevel.Info, "外部エディタで開いた: " & path & "（" & line & " 行目）")
            Return Nothing
        Catch ex As Exception When TypeOf ex Is Win32Exception OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is InvalidOperationException
            ' 実行ファイルがない・起動できない（想定内）
            AppServices.Log.Write(LogLevel.Warning, "外部エディタを起動できなかった: " & launch.FileName, ex)
            Return "外部エディタを起動できませんでした（" & ex.Message & "。設定の実行ファイルを確かめてください）"
        End Try
    End Function

End Class
