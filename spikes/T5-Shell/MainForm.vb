Imports System.IO
Imports System.Text

''' <summary>
''' T5 のスパイク（シェル連携）の画面。コマンドラインで動作を選ぶ。
'''   T5-Shell.exe verbs &lt;パス...&gt;          右クリックメニューの項目を一覧にし、QueryContextMenu の時間を出す（M0-21）
'''   T5-Shell.exe menu &lt;パス...&gt;           右クリックメニューを表示し、選ばれたコマンドを実行する（M0-21）
'''   T5-Shell.exe invoke &lt;動詞&gt; &lt;パス...&gt;  メニューを表示せずに動詞（copy など）を実行する（M0-21）
'''   T5-Shell.exe verbs-sub &lt;パス...&gt;      サブメニューに WM_INITMENUPOPUP を転送してから一覧にする（M0-22）
'''   T5-Shell.exe invoke-text &lt;表示の文字列&gt; &lt;パス...&gt;  サブメニューの中の項目も含めて、表示の文字列で探して実行する（M0-22）
'''   T5-Shell.exe fileop-copy &lt;コピー先&gt; &lt;パス...&gt;     IFileOperation でまとめてコピーする（M0-23）
'''   T5-Shell.exe fileop-delete recycle|permanent &lt;パス...&gt;  IFileOperation でまとめて削除する（M0-23）
'''   T5-Shell.exe longpath &lt;長いパスのファイル&gt; &lt;一時フォルダ&gt;  シェル API が 260 文字を超えるパスを扱えるか（M0-24）
'''   T5-Shell.exe cloudprobe &lt;API&gt; &lt;ファイル&gt; [...]  API がクラウドのみのファイルのダウンロードを起こすか（M0-25。CloudProbe を参照）
''' 右クリックメニューの動作では、パスはすべて同じフォルダの中の項目にする（fileop-* は別々のフォルダでよい）。記録は閉じるときに %LOCALAPPDATA%\MarkdownExplorer.Spikes\T5-Shell\t5.log に書き出す。
''' </summary>
Public Class MainForm

    Private Shared ReadOnly DataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownExplorer.Spikes", "T5-Shell")

    Private ReadOnly _lines As New List(Of String)()

    ''' <summary>表示中の右クリックメニュー。表示中に届くメッセージをシェル拡張へ転送するため（M0-22）。</summary>
    Private _activeMenu As ShellContextMenu

    ''' <summary>メニューの表示中、サブメニューの中身と描画のメッセージをシェル拡張へ転送する（M0-22）。</summary>
    Protected Overrides Sub WndProc(ByRef m As Message)
        If _activeMenu IsNot Nothing AndAlso _activeMenu.HandleMenuMessage(m) Then Return
        MyBase.WndProc(m)
    End Sub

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
                        _activeMenu = menu
                        Dim command As Integer
                        Try
                            command = menu.Show(Handle, location.X, location.Y)
                        Finally
                            _activeMenu = Nothing
                        End Try
                        Log(If(command = 0, "取り消された", "選ばれたコマンドを実行した: " & command.ToString(Globalization.CultureInfo.InvariantCulture)))
                    End Using
                Case "verbs-sub"
                    Using menu As New ShellContextMenu(Handle, args.Skip(2).ToArray())
                        menu.PopulateSubmenus = True
                        For Each line As String In menu.ListItems()
                            Log(line)
                        Next
                    End Using
                Case "invoke-text"
                    ' サブメニューの中の項目も、表示の文字列で探して実行する（M0-22）
                    Using menu As New ShellContextMenu(Handle, args.Skip(3).ToArray())
                        ' 「送る」の中身は、WM_INITMENUPOPUP の後に少しずつ入る（メッセージを処理しながら待つ必要がある）
                        menu.PopulateSubmenus = True
                        menu.ListItems()
                        Await Task.Delay(1500)
                        Log(If(menu.InvokeByText(Handle, args(2), AddressOf Log), "項目を実行した: ", "項目が見つからない: ") & args(2))
                        ' シェルが別のスレッドで処理を続けることがあるので、少し待ってから閉じられるようにする
                        Await Task.Delay(3000)
                    End Using
                Case "fileop-copy"
                    ' 親フォルダの異なる複数の項目を、1 回の PerformOperations でコピーする（M0-23）
                    ' コピー先は一時フォルダの中だけにする（ユーザーのファイルを上書きしないため。M0 のレビュー）
                    If Not IsUnderTemp(args(2)) Then
                        Log("中止: コピー先は一時フォルダ（" & IO.Path.GetTempPath() & "）の中にする")
                        Return
                    End If
                    Using operation As New FileOperation(Handle, FileOperation.FOF_ALLOWUNDO Or FileOperation.FOF_NOCONFIRMMKDIR)
                        For Each source As String In args.Skip(3)
                            operation.QueueCopy(source, args(2))
                        Next
                        Dim watch As Stopwatch = Stopwatch.StartNew()
                        Dim aborted As Boolean = operation.Perform()
                        Log(String.Format("コピー: {0} 件、{1:F1} ms、取り消し {2}", args.Length - 3, watch.Elapsed.TotalMilliseconds, aborted))
                    End Using
                Case "fileop-delete"
                    ' recycle ならごみ箱へ（FOF_ALLOWUNDO）、permanent なら完全に削除する（M0-23。Q16）
                    ' 打ち間違いで完全に削除しないように、recycle と permanent だけを受け付ける
                    If args(2) <> "recycle" AndAlso args(2) <> "permanent" Then
                        Log("使い方: T5-Shell.exe fileop-delete recycle|permanent <パス...>")
                        Return
                    End If
                    ' 削除するのは一時フォルダの中の項目だけにする（打ち間違いでユーザーのファイルを消さないため。M0 のレビュー）
                    ' UNC で一時フォルダを指す確認（M0-23 の \\localhost\C$\…）は、ここでは受け付けない
                    If Not args.Skip(3).All(Function(target) IsUnderTemp(target)) Then
                        Log("中止: 削除するのは一時フォルダ（" & IO.Path.GetTempPath() & "）の中の項目だけにする")
                        Return
                    End If
                    Log(String.Format("OS の設定: ごみ箱へ移動するときに確認しない = {0}", FileOperation.NoConfirmRecycle()))
                    Dim flags As UInteger = If(args(2) = "recycle", FileOperation.FOF_ALLOWUNDO, 0UI)
                    Using operation As New FileOperation(Handle, flags)
                        For Each path As String In args.Skip(3)
                            operation.QueueDelete(path)
                        Next
                        Log("PerformOperations を呼ぶ（確認のダイアログが出ると、ここで止まる）")
                        Dim watch As Stopwatch = Stopwatch.StartNew()
                        Dim aborted As Boolean = operation.Perform()
                        Log(String.Format("削除（{0}）: {1} 件、{2:F1} ms、取り消し {3}", args(2), args.Length - 3, watch.Elapsed.TotalMilliseconds, aborted))
                    End Using
                Case "longpath"
                    ' シェル API が 260 文字を超えるパスを扱えるか（M0-24）。args(2) は長いパスのファイル、args(3) はコピー先の一時フォルダ
                    If args.Length < 4 Then
                        Log("使い方: T5-Shell.exe longpath <長いパスのファイル> <一時フォルダ>")
                        Return
                    End If
                    LongPathProbe.Run(Handle, args(2), args(3), AddressOf Log)
                Case "cloudprobe"
                    ' SHGetFileInfo・IShellLink がクラウドのみのファイルのダウンロードを起こすか（M0-25）。
                    ' 「API ファイル」の組を並べて渡し、順に試す（実機での確認を 1 回の起動で済ませるため。07 §3）
                    If args.Length < 4 OrElse args.Length Mod 2 <> 0 Then
                        Log("使い方: T5-Shell.exe cloudprobe <API> <ファイル> [<API> <ファイル> ...]（API は attr|icon|icon-attr|lnk|lnk-resolve）")
                        Return
                    End If
                    For i As Integer = 2 To args.Length - 2 Step 2
                        Await CloudProbe.RunAsync(Handle, args(i), args(i + 1), AddressOf Log)
                    Next
                    Log("終わった")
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

    ''' <summary>パスが一時フォルダの中か（ファイルを変える動作の安全のため）。</summary>
    Private Shared Function IsUnderTemp(target As String) As Boolean
        Dim tempRoot As String = IO.Path.GetFullPath(IO.Path.GetTempPath())
        Return IO.Path.GetFullPath(target).StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)
    End Function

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
