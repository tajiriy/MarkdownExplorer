Imports System.Diagnostics
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms
Imports MarkdownExplorer.Updater.Update

''' <summary>
''' 更新用の exe の流れ（02 §11.3 の 9〜11。04 §10.1）: 更新中の印を取る → 残った起動の引数のファイルを消す → 元のプロセスの終了を待つ（60 秒）→
''' 置き換える → 残った起動の引数を読む → 印を放す → 次の版（新しい版か、失敗したら元の版）を起動する。
''' </summary>
Public Module Program

    ''' <summary>元のプロセスの終了を待つ時間。</summary>
    Private ReadOnly ExitTimeout As TimeSpan = TimeSpan.FromSeconds(60)

    <STAThread>
    Public Function Main(args As String()) As Integer
        Dim problem As String = Nothing
        Dim options As UpdaterArguments = UpdaterArguments.Parse(args, Application.ExecutablePath, problem)
        ' 引数がない・形が違う（利用者がダブルクリックしたなど）なら、何もしない。本体が渡した形なら、知らせて元の版を起動する
        If options Is Nothing Then Return RefuseStart(args, problem)
        Dim log As New UpdateLog(options.DataFolder)
        log.Write(String.Format("始める: {0} → {1}、置き換える先 {2}", options.FromVersion, options.ToVersion, options.Target))
        Dim updateMark As Mutex
        Try
            updateMark = New Mutex(False, options.UpdateMutex)
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is WaitHandleCannotBeOpenedException
            ' 同じ名前の別の種類のオブジェクトを先に作られたなど。元のプロセスはもう閉じているので、黙って終わらず、知らせて元の版を起動する（S-22）
            log.Write("更新中の印を作れないので、更新しない: " & ex.Message)
            MessageBox.Show("更新を始められませんでした（更新中の印を作れません）。元の版を起動します。" & vbCrLf & ex.Message, "MarkdownExplorer の更新",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Launch(options.Target, "--update-failed " & If(options.OpenPath Is Nothing, "", CommandLineText.Quote(options.OpenPath)), log)
            Return 2
        End Try
        Using updateMark
            If Not Acquire(updateMark, TimeSpan.Zero) Then
                log.Write("ほかの更新用の exe が動いているので、何もしない")
                Return 3
            End If
            ' 印は 1 回だけ放す（放してから次の版を起動する。起動した版が印を見て、何も開かずに終わらないように）
            Dim held As Boolean = True
            Dim release As Action = Sub()
                                        If held Then
                                            held = False
                                            updateMark.ReleaseMutex()
                                        End If
                                    End Sub
            Dim journal As String = Path.Combine(options.DataFolder, "update", "journal.txt")
            Dim result As InstallResult
            Dim pending As String = Nothing
            Try
                TryDelete(options.ArgsFile, log)
                If Not WaitForExit(options, log, ExitTimeout) Then
                    pending = ReadPendingArguments(options.ArgsFile, log)
                    release()
                    ' 元のプロセスがまだ動いている。残った起動の引数があれば、元の版で起動して渡す（動いている元のプロセスへ渡る）
                    If pending IsNot Nothing Then Launch(options.Target, pending, log)
                    MessageBox.Show("MarkdownExplorer が終わらなかったので、更新しませんでした。" & vbCrLf & "MarkdownExplorer を終了してから、もう一度更新してください。",
                                    "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return 4
                End If
                Dim installer As New UpdateInstaller(options.Source, options.Target, journal, AddressOf log.Write)
                result = installer.Install()
                pending = ReadPendingArguments(options.ArgsFile, log)
            Catch ex As Exception
                ' 想定外（置き換えの中の例外は UpdateInstaller が戻しに回すので、ここに来るのは置き換えの前後）。記録して知らせる
                log.Write("想定外のエラー: " & ex.ToString())
                release()
                If Not File.Exists(journal) Then
                    ' 置き換えていない（元の版のまま）。元の版を起動する
                    Launch(options.Target, "--update-failed " & If(pending, If(options.OpenPath Is Nothing, "", CommandLineText.Quote(options.OpenPath))), log)
                Else
                    MessageBox.Show("MarkdownExplorer の更新の途中で、想定外のエラーが起きました（" & ex.Message & "）。" & vbCrLf & vbCrLf &
                                    "記録: " & Path.Combine(options.DataFolder, "logs"), "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Error)
                End If
                Return 6
            End Try
            release()
            Select Case result
                Case InstallResult.Succeeded
                    log.Write("新しい版を起動する")
                    Launch(options.Target, LaunchArgumentsAfter(result, options, pending), log)
                    Return 0
                Case InstallResult.Restored
                    log.Write("元の版に戻したので、元の版を起動する")
                    Launch(options.Target, LaunchArgumentsAfter(result, options, pending), log)
                    Return 1
                Case Else
                    log.Write("戻せなかった")
                    MessageBox.Show("MarkdownExplorer の更新に失敗し、元に戻せませんでした。" & vbCrLf & vbCrLf & ManualInstallText(options) & vbCrLf & vbCrLf &
                                    "記録: " & Path.Combine(options.DataFolder, "logs"),
                                    "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Error)
                    Return 5
            End Select
        End Using
    End Function

    ''' <summary>
    ''' 引数を読めなかったとき（B-UP-01・S-22）。本体が渡した引数の形（<c>--pid</c> と、本体の exe のある <c>--target</c>）なら、元のプロセスはもう閉じているので、
    ''' 黙って終わらず、記録して知らせ、元の版を起動する（<c>--update-failed</c>）。ほかは何もしない（利用者がダブルクリックしたなど）。
    ''' </summary>
    Private Function RefuseStart(args As String(), problem As String) As Integer
        Dim dataFolder As String = Nothing
        Dim target As String = UpdaterArguments.FindFallbackTarget(args, dataFolder)
        If target Is Nothing Then Return 2
        Dim log As UpdateLog = If(dataFolder Is Nothing, Nothing, New UpdateLog(dataFolder))
        If log IsNot Nothing Then log.Write("引数を確かめられないので、更新しない: " & problem)
        ' 終わりかけの元のプロセスが単一インスタンスとして引数を受け取ると、起動が消える。読めるときは、少し終了を待ってから起動する
        Dim processId As Integer
        Dim startedTicks As Long
        If UpdaterArguments.TryFindProcess(args, processId, startedTicks) Then WaitForProcessExit(processId, startedTicks, RefuseWait)
        MessageBox.Show("更新を始められませんでした（" & problem & "）。元の版を起動します。", "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Launch(target, "--update-failed", log)
        Return 2
    End Function

    ''' <summary>
    ''' 戻せなかったときの、zip を入れ直す案内（02 §11.3 の 11・§11.5）: 配布フォルダから更新したなら配布フォルダ、ほかはリリースのページ。
    ''' </summary>
    Friend Function ManualInstallText(options As UpdaterArguments) As String
        If options.PackageFrom IsNot Nothing Then
            Return "次の配布フォルダの zip を展開し直してください。" & vbCrLf & options.PackageFrom
        End If
        Return "次のページから zip をダウンロードして、展開し直してください。" & vbCrLf & "https://github.com/tajiriy/MarkdownExplorer/releases"
    End Function

    ''' <summary>
    ''' 置き換えの結果の次に起動する本体の引数（02 §11.3 の 10・11）: 成功なら <c>--updated-from=&lt;元の版&gt;</c>、元に戻したなら <c>--update-failed</c>、に続けて、
    ''' 更新中に残った起動の引数（あれば）か <c>--open</c>。戻せなかったときは何も起動しないので Nothing。
    ''' </summary>
    Friend Function LaunchArgumentsAfter(result As InstallResult, options As UpdaterArguments, pending As String) As String
        Dim target As String = If(pending, If(options.OpenPath Is Nothing, "", CommandLineText.Quote(options.OpenPath)))
        Select Case result
            Case InstallResult.Succeeded
                Return "--updated-from=" & options.FromVersion & " " & target
            Case InstallResult.Restored
                Return "--update-failed " & target
            Case Else
                Return Nothing
        End Select
    End Function

    ''' <summary>引数を読めなかったときに、元のプロセスの終了を待つ最大の時間。</summary>
    Private ReadOnly RefuseWait As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>ID と開始時刻が合うプロセスが残っていれば、timeout まで終わるのを待つ。終わった・いない・開始時刻が違う（ID の使い回し）なら True。</summary>
    Friend Function WaitForProcessExit(processId As Integer, startedTicks As Long, timeout As TimeSpan) As Boolean
        Dim original As Process = Nothing
        Try
            original = Process.GetProcessById(processId)
            If original.StartTime.ToUniversalTime().Ticks <> startedTicks Then Return True
            Return original.WaitForExit(CInt(timeout.TotalMilliseconds))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is System.ComponentModel.Win32Exception
            Return True
        Finally
            If original IsNot Nothing Then original.Dispose()
        End Try
    End Function

    ''' <summary>ミューテックスを取る（放棄されたもの〔持っていたプロセスが終わった〕も取れたとみなす）。</summary>
    Private Function Acquire(mark As Mutex, timeout As TimeSpan) As Boolean
        Try
            Return mark.WaitOne(timeout)
        Catch ex As AbandonedMutexException
            Return True
        End Try
    End Function

    ''' <summary>
    ''' 元のプロセスの終了を待つ（04 §10.1）: 保存データのミューテックスが取れるまで（取れたらすぐ放す）、続けて、ID と開始時刻が合うプロセスが残っていれば、
    ''' それが終わるまで。合わせて 60 秒で終わらなければ False。
    ''' </summary>
    Friend Function WaitForExit(options As UpdaterArguments, log As UpdateLog, exitTimeout As TimeSpan) As Boolean
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Using dataMark As New Mutex(False, options.DataMutex)
            If Not Acquire(dataMark, exitTimeout) Then
                log.Write("保存データの印が 60 秒で放されなかった")
                Return False
            End If
            dataMark.ReleaseMutex()
        End Using
        Dim original As Process = Nothing
        Try
            original = Process.GetProcessById(options.ProcessId)
            If original.StartTime.ToUniversalTime().Ticks <> options.ProcessStartedTicks Then Return True
            Dim remaining As TimeSpan = exitTimeout - watch.Elapsed
            If remaining < TimeSpan.Zero OrElse Not original.WaitForExit(CInt(remaining.TotalMilliseconds)) Then
                log.Write("元のプロセスが 60 秒で終わらなかった")
                Return False
            End If
            Return True
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is System.ComponentModel.Win32Exception
            ' もう終わっている（ID のプロセスがない・開始時刻を読めない）
            Return True
        Finally
            If original IsNot Nothing Then original.Dispose()
        End Try
    End Function

    ''' <summary>
    ''' 更新中に起動されたときに残った引数を読む（最後の 1 回分。ほかは記録だけ）。読む間に足されたものを取りこぼさないよう、名前を替えてから読んで消す。
    ''' なければ Nothing。
    ''' </summary>
    Friend Function ReadPendingArguments(argsFile As String, log As UpdateLog) As String
        If Not File.Exists(argsFile) Then Return Nothing
        Dim reading As String = argsFile & ".reading"
        Try
            If File.Exists(reading) Then File.Delete(reading)
            File.Move(argsFile, reading)
            Dim lines As List(Of String) = File.ReadAllLines(reading).Where(Function(line) Not String.IsNullOrWhiteSpace(line)).ToList()
            File.Delete(reading)
            For index As Integer = 0 To lines.Count - 2
                log.Write("更新中の起動の引数（使わない）: " & lines(index))
            Next
            Return If(lines.Count = 0, Nothing, lines(lines.Count - 1))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            log.Write("更新中の起動の引数を読めなかった: " & ex.Message)
            Return Nothing
        End Try
    End Function

    ''' <summary>exe のあるフォルダの本体を起動する（環境変数は引き継ぐ）。</summary>
    Private Sub Launch(targetFolder As String, arguments As String, log As UpdateLog)
        Dim exe As String = Path.Combine(targetFolder, UpdaterArguments.MainExeName)
        Try
            Dim info As New ProcessStartInfo(exe, arguments.Trim()) With {.UseShellExecute = False, .WorkingDirectory = targetFolder}
            Using started As Process = Process.Start(info)
            End Using
            If log IsNot Nothing Then log.Write("起動した: " & exe & " " & arguments.Trim())
        Catch ex As Exception When TypeOf ex Is System.ComponentModel.Win32Exception OrElse TypeOf ex Is IOException OrElse TypeOf ex Is InvalidOperationException
            If log IsNot Nothing Then log.Write("起動できなかった: " & exe & "（" & ex.Message & "）")
            MessageBox.Show("MarkdownExplorer を起動できませんでした（" & ex.Message & "）。" & vbCrLf & exe, "MarkdownExplorer の更新", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

    Private Sub TryDelete(path As String, log As UpdateLog)
        Try
            If File.Exists(path) Then File.Delete(path)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            log.Write("消せなかった: " & path & "（" & ex.Message & "）")
        End Try
    End Sub

End Module
