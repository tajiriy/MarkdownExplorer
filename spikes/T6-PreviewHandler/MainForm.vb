Imports System.IO
Imports System.Text

''' <summary>
''' T6 のスパイク（OS のプレビューハンドラ）の画面。コマンドラインで動作を選ぶ。
'''   T6-PreviewHandler.exe show &lt;ファイル&gt; [--init=auto|stream|item|file]
'''       ファイルを表示し、時間・子ウィンドウ・関係するプロセスを記録する（M0-27）。表示したまま待つ
'''   T6-PreviewHandler.exe reuse|spare &lt;回数&gt; &lt;ファイル...&gt; [--capture]
'''       Office のアプリを起動し直さずに表示する（27 回目の要望）。reuse は表示を終えたハンドラを初期化し直し、spare は控えを先に作る。
'''       --capture で、表示ごとにウィンドウを PNG にする
'''   T6-PreviewHandler.exe cycle &lt;回数&gt; &lt;ファイル...&gt; [--init=...]
'''       ファイルを順に切り替える（前のものは Unload して解放する）のを指定の回数くり返し、
'''       1 巡ごとのプロセスとメモリを記録する。最後に解放して、関係するプロセスが終わるかを見てから閉じる（M0-28）
''' 記録は閉じるときに %LOCALAPPDATA%\MarkdownExplorer.Spikes\T6-PreviewHandler\t6.log に書き出す。
''' </summary>
Public Class MainForm

    Private Shared ReadOnly DataFolder As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownExplorer.Spikes", "T6-PreviewHandler")

    ''' <summary>プレビューハンドラを動かすプロセスの名前（Office はアプリ自身、ほかは prevhost.exe）。</summary>
    Private Shared ReadOnly HandlerProcessNames As String() = {"EXCEL", "WINWORD", "POWERPNT", "prevhost"}

    Private ReadOnly _lines As New List(Of String)()
    Private _host As PreviewHost

    Private Async Sub MainForm_Shown(sender As Object, e As EventArgs) Handles MyBase.Shown
        Log(String.Format("T6-PreviewHandler / {0}", If(Environment.Is64BitProcess, "64bit", "32bit")))
        Dim init As String = "auto"
        Dim capture As Boolean = False
        Dim args As New List(Of String)()
        For Each arg As String In Environment.GetCommandLineArgs().Skip(1)
            If arg = "--capture" Then
                capture = True
            ElseIf arg.StartsWith("--init=", StringComparison.Ordinal) Then
                init = arg.Substring("--init=".Length)
            Else
                args.Add(arg)
            End If
        Next
        If args.Count < 2 Then
            Log("使い方: T6-PreviewHandler.exe show <ファイル> または cycle <回数> <ファイル...>（--init=auto|stream|item|file）")
            Return
        End If
        ' ユーザーの Office が動いているときは確かめない（ハンドラがそのプロセスを使うおそれがあるため）。Office を閉じたり止めたりはしない
        Dim running As List(Of String) = RunningOfficeNames()
        If running.Count > 0 Then
            Log("中止: Office が動いている（" & String.Join("、", running) & "）。閉じてから実行する")
            Return
        End If
        _host = New PreviewHost(PreviewPanel)
        Try
            Select Case args(0)
                Case "show"
                    Log("始める前: " & DescribeProcesses())
                    _host.Load(args(1), init, AddressOf Log)
                    ' 別のプロセスのハンドラが描き終わるのを待つ（メッセージは処理し続ける）
                    Await Task.Delay(3000)
                    Log(String.Format("表示領域 {0}×{1}（DPI {2}）。子ウィンドウ:", PreviewPanel.ClientSize.Width, PreviewPanel.ClientSize.Height, DeviceDpi))
                    For Each line As String In _host.DescribeChildWindows()
                        Log(line)
                    Next
                    Log("表示中: " & DescribeProcesses())
                Case "cycle"
                    Dim rounds As Integer = Integer.Parse(args(1), Globalization.CultureInfo.InvariantCulture)
                    Dim files As String() = args.Skip(2).ToArray()
                    Log("始める前: " & DescribeProcesses())
                    For round As Integer = 1 To rounds
                        For Each target As String In files
                            _host.Load(target, init, AddressOf Log)
                            Await Task.Delay(1500)
                        Next
                        ' 解放待ちのゴミ（RCW など）と、増え続けるものを区別するため、測る前に GC を回す
                        GC.Collect()
                        GC.WaitForPendingFinalizers()
                        GC.Collect()
                        Log(String.Format("{0} 巡目の後: {1}", round, DescribeProcesses()))
                    Next
                    _host.Unload()
                    Log("解放した直後: " & DescribeProcesses())
                    ' Office のプロセスは、最後の参照を解放してからしばらく残ることがあるので、間をおいて何度か見る
                    Dim elapsed As Integer = 0
                    For Each seconds As Integer In {5, 15, 30}
                        Await Task.Delay((seconds - elapsed) * 1000)
                        elapsed = seconds
                        Log(String.Format("解放から {0} 秒後: {1}", seconds, DescribeProcesses()))
                    Next
                    Close()
                Case "reuse", "spare"
                    ' Office のアプリを起動し直さずに表示する（27 回目の要望）。reuse は表示を終えたハンドラを初期化し直し、spare は控えを先に作る
                    Dim rounds As Integer = Integer.Parse(args(1), Globalization.CultureInfo.InvariantCulture)
                    Dim files As String() = args.Skip(2).ToArray()
                    Log("始める前: " & DescribeProcesses())
                    Using warm As New WarmHost(PreviewPanel, args(0))
                        For round As Integer = 1 To rounds
                            For Each target As String In files
                                warm.Load(target, AddressOf Log)
                                Await Task.Delay(1500)
                                ' 使い回したハンドラが、新しいファイルの中身を出しているかを画像で見る
                                If capture Then CaptureWindow(String.Format("{0}-{1:D2}-{2}.png", args(0), (round - 1) * files.Length + Array.IndexOf(files, target) + 1, Path.GetFileName(target)))
                            Next
                            Log(String.Format("{0} 巡目の後: {1}", round, DescribeProcesses()))
                        Next
                        warm.ReleaseAll()
                    End Using
                    Log("解放した直後: " & DescribeProcesses())
                    Dim waited As Integer = 0
                    For Each seconds As Integer In {5, 15}
                        Await Task.Delay((seconds - waited) * 1000)
                        waited = seconds
                        Log(String.Format("解放から {0} 秒後: {1}", seconds, DescribeProcesses()))
                    Next
                    Close()
                Case Else
                    Log("不明な動作: " & args(0))
            End Select
        Catch ex As Exception
            ' スパイクなので、原因を記録に残して確かめられるようにする
            Log("失敗: " & ex.ToString())
        End Try
    End Sub

    ''' <summary>動いている Office のアプリ（Excel・Word・PowerPoint）の名前。</summary>
    Private Shared Function RunningOfficeNames() As List(Of String)
        Dim names As New List(Of String)()
        For Each name As String In {"EXCEL", "WINWORD", "POWERPNT"}
            Dim processes As Process() = Process.GetProcessesByName(name)
            If processes.Length > 0 Then names.Add(name)
            For Each target As Process In processes
                target.Dispose()
            Next
        Next
        Return names
    End Function

    ''' <summary>ハンドラを動かすプロセスの数・メモリ・ハンドルと、このプロセスのメモリ・ハンドル・GDI/USER オブジェクトを文字列にする。</summary>
    Private Shared Function DescribeProcesses() As String
        Dim text As New StringBuilder()
        For Each name As String In HandlerProcessNames
            Dim processes As Process() = Process.GetProcessesByName(name)
            If processes.Length = 0 Then Continue For
            Dim privateBytes As Long = 0
            Dim handleCount As Integer = 0
            Dim ids As New List(Of String)()
            For Each target As Process In processes
                privateBytes += target.PrivateMemorySize64
                handleCount += target.HandleCount
                ids.Add(target.Id.ToString(Globalization.CultureInfo.InvariantCulture))
                target.Dispose()
            Next
            ' PID も出す（ハンドラのプロセスが使い回されているか、毎回作り直されているかを見るため）
            text.AppendFormat("{0} {1} 個（PID {2}、{3:F0} MB、ハンドル {4}）、", name, processes.Length, String.Join("/", ids), privateBytes / 1048576.0, handleCount)
        Next
        Using self As Process = Process.GetCurrentProcess()
            text.AppendFormat("自分 {0:F0} MB（マネージ {1:F1} MB、ハンドル {2}、GDI {3}、USER {4}）",
                              self.PrivateMemorySize64 / 1048576.0, GC.GetTotalMemory(False) / 1048576.0, self.HandleCount,
                              PreviewInterop.GetGuiResources(self.Handle, PreviewInterop.GR_GDIOBJECTS),
                              PreviewInterop.GetGuiResources(self.Handle, PreviewInterop.GR_USEROBJECTS))
        End Using
        Return text.ToString()
    End Function

    <Runtime.InteropServices.DllImport("user32.dll")>
    Private Shared Function PrintWindow(hwnd As IntPtr, hdc As IntPtr, flags As UInteger) As <Runtime.InteropServices.MarshalAs(Runtime.InteropServices.UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>このウィンドウ（ハンドラの子ウィンドウを含む）を PNG にする（PW_RENDERFULLCONTENT。画面のロック中でも撮れる。T6）。</summary>
    Private Sub CaptureWindow(name As String)
        Directory.CreateDirectory(DataFolder)
        Using image As New Drawing.Bitmap(Width, Height)
            Using graphics As Drawing.Graphics = Drawing.Graphics.FromImage(image)
                Dim hdc As IntPtr = graphics.GetHdc()
                Try
                    PrintWindow(Handle, hdc, 2UI)
                Finally
                    graphics.ReleaseHdc(hdc)
                End Try
            End Using
            image.Save(Path.Combine(DataFolder, name), Drawing.Imaging.ImageFormat.Png)
        End Using
    End Sub

    Private Sub PreviewPanel_Resize(sender As Object, e As EventArgs) Handles PreviewPanel.Resize
        If _host IsNot Nothing Then _host.UpdateBounds()
    End Sub

    Private Sub Log(text As String)
        _lines.Add(text)
        LogBox.AppendText(text & Environment.NewLine)
    End Sub

    ''' <summary>閉じるときにハンドラを解放し、記録を書き出す（スパイクなので、小さな書き込みは UI スレッドで行う）。</summary>
    Private Sub MainForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        If _host IsNot Nothing Then _host.Dispose()
        Directory.CreateDirectory(DataFolder)
        File.WriteAllLines(Path.Combine(DataFolder, "t6.log"), _lines, Encoding.UTF8)
    End Sub

End Class
