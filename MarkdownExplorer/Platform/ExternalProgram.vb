Imports System.Diagnostics

Namespace Platform

    ''' <summary>
    ''' 外部のプログラム（外部エディタ・ターミナル・VS Code）を、シェルを通さずに起こす（M4-360b）。3 か所にあった起動の写しを 1 つにした。
    ''' 何を起こしてよいか（絶対のパスだけ・シェルのときの引数の確かめ）は呼び出し側が <c>ExternalEditor</c>・<c>TerminalCommand</c>（Core）で決め、
    ''' 起こせなかったときの知らせ・失敗の扱いも呼び出し側が持つ（ここは起こすだけ。失敗は例外のまま返す）。
    ''' </summary>
    Friend NotInheritable Class ExternalProgram

        Private Sub New()
        End Sub

        ''' <summary>
        ''' fileName を arguments で起こす（<c>UseShellExecute = False</c>。起こしたプロセスの終了は待たない）。実行ファイルがネットワークの場所にあっても
        ''' 画面を止めないよう、起動は UI スレッドの外で行う。実行ファイルがない・起動できないときは、<c>Win32Exception</c> などをそのまま投げる。
        ''' workingDirectory は、起こす側が決めたもの（実行ファイルのフォルダなど。今のフォルダに置かれたファイルを読み込ませない）。
        ''' </summary>
        Friend Shared Function StartAsync(fileName As String, arguments As String, workingDirectory As String) As Task
            Return Task.Run(
                Sub()
                    Dim info As New ProcessStartInfo(fileName, arguments) With {.UseShellExecute = False, .WorkingDirectory = workingDirectory}
                    Using process As Process = Process.Start(info)
                    End Using
                End Sub)
        End Function

    End Class

End Namespace
