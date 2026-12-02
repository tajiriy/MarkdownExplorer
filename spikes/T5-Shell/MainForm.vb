Imports System.IO
Imports System.Text

''' <summary>
''' T5 のスパイク（シェル連携）の画面。コマンドラインで動作を選ぶ。
'''   T5-Shell.exe verbs &lt;パス...&gt;          右クリックメニューの項目を一覧にし、QueryContextMenu の時間を出す（M0-21）
'''   T5-Shell.exe menu &lt;パス...&gt;           右クリックメニューを表示し、選ばれたコマンドを実行する（M0-21）
'''   T5-Shell.exe invoke &lt;動詞&gt; &lt;パス...&gt;  メニューを表示せずに動詞（copy など）を実行する（M0-21）
''' パスはすべて同じフォルダの中の項目にする。記録は閉じるときに %LOCALAPPDATA%\MarkdownExplorer.Spikes\T5-Shell\t5.log に書き出す。
''' </summary>
Public Class MainForm

    Private Shared ReadOnly DataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownExplorer.Spikes", "T5-Shell")

    Private ReadOnly _lines As New List(Of String)()

    Private Async Sub MainForm_Shown(sender As Object, e As EventArgs) Handles MyBase.Shown
        Dim args As String() = Environment.GetCommandLineArgs()
        Log(String.Format("T5-Shell / {0}", If(Environment.Is64BitProcess, "64bit", "32bit")))
        If args.Length < 3 Then
            Log("使い方: T5-Shell.exe verbs|menu <パス...> または invoke <動詞> <パス...>")
            Return
        End If
        Try
            Select Case args(1)
                Case "verbs"
                    ' 同じプロセスで 3 回作り、2 回目以降（シェル拡張の読み込みの後）の時間も出す
                    For round As Integer = 1 To 3
                        Dim watch As Stopwatch = Stopwatch.StartNew()
                        Using menu As New ShellContextMenu(Handle, args.Skip(2).ToArray())
                            Log(String.Format("{0} 回目: QueryContextMenu {1:F1} ms（IContextMenu を作るところから {2:F1} ms）",
                                              round, menu.QueryMilliseconds, watch.Elapsed.TotalMilliseconds))
                            If round = 3 Then
                                For Each line As String In menu.ListItems()
                                    Log(line)
                                Next
                            End If
                        End Using
                    Next
                Case "menu"
                    ' 検証のとき、外から前面に出す（spikes/tools/sendinput.ps1）時間をとる
                    Await Task.Delay(2000)
                    Using menu As New ShellContextMenu(Handle, args.Skip(2).ToArray())
                        Log(String.Format("QueryContextMenu: {0:F1} ms", menu.QueryMilliseconds))
                        Dim location As Point = PointToScreen(New Point(ClientSize.Width \ 3, ClientSize.Height \ 3))
                        Dim command As Integer = menu.Show(Handle, location.X, location.Y)
                        Log(If(command = 0, "取り消された", "選ばれたコマンドを実行した: " & command.ToString(Globalization.CultureInfo.InvariantCulture)))
                    End Using
                Case "invoke"
                    Using menu As New ShellContextMenu(Handle, args.Skip(3).ToArray())
                        menu.InvokeVerb(Handle, args(2))
                        Log("動詞を実行した: " & args(2))
                    End Using
                Case Else
                    Log("不明な動作: " & args(1))
            End Select
        Catch ex As Exception
            ' スパイクなので、原因を記録に残して確かめられるようにする
            Log("失敗: " & ex.ToString())
        End Try
    End Sub

    Private Sub Log(text As String)
        _lines.Add(text)
        LogBox.AppendText(text & Environment.NewLine)
    End Sub

    ''' <summary>閉じるときに記録を書き出す（検証のときに外から読むため。スパイクなので、小さな書き込みは UI スレッドで行う）。</summary>
    Private Sub MainForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        Directory.CreateDirectory(DataFolder)
        File.WriteAllLines(Path.Combine(DataFolder, "t5.log"), _lines, Encoding.UTF8)
    End Sub

End Class
