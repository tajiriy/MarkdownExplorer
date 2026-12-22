Imports System.Diagnostics
Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Updater
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>更新用の exe の流れ（04 §10.1。T-02）: 結果ごとに次に起動する引数と、元のプロセスの終了の待ち方。一時フォルダの中だけで確かめる。</summary>
<TestClass>
Public Class UpdaterProgramTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    ''' <summary>待ちの確かめに使う引数（ミューテックスの名前は、このテストだけのもの）。</summary>
    Private Function Options(processId As Integer, startedTicks As Long, dataMutex As String) As UpdaterArguments
        Dim values As New List(Of String) From {
            "--pid=" & processId.ToString(Globalization.CultureInfo.InvariantCulture), "--started=" & startedTicks.ToString(Globalization.CultureInfo.InvariantCulture),
            "--data-mutex=" & dataMutex, "--update-mutex=Local\MarkdownExplorer.Update.test", "--args-file=" & Path.Combine(_folder, "MarkdownExplorer.Update.0123456789abcdef.args"),
            "--source=" & Path.Combine(_folder, "source"), "--target=" & Path.Combine(_folder, "target"), "--data=" & _folder, "--from=0.9.0", "--to=0.9.1",
            "--open=C:\docs\a b.md"}
        Dim problem As String = Nothing
        Dim parsed As UpdaterArguments = UpdaterArguments.ParseFields(values, problem)
        Assert.IsNotNull(parsed, problem)
        Return parsed
    End Function

    ''' <summary>結果ごとの次の起動の引数: 成功は --updated-from、戻したら --update-failed。後ろに、残った起動の引数か --open。戻せなかったときは起動しない。</summary>
    <TestMethod>
    Public Sub ChoosesNextLaunchByResult()
        Dim opts As UpdaterArguments = Options(1, 1, "Local\MarkdownExplorer.Data.t1")
        Assert.AreEqual("--updated-from=0.9.0 ""C:\docs\a b.md""", Program.LaunchArgumentsAfter(InstallResult.Succeeded, opts, Nothing))
        Assert.AreEqual("--update-failed ""C:\docs\a b.md""", Program.LaunchArgumentsAfter(InstallResult.Restored, opts, Nothing))
        Assert.AreEqual("--updated-from=0.9.0 ""C:\other.md"" --new-window", Program.LaunchArgumentsAfter(InstallResult.Succeeded, opts, """C:\other.md"" --new-window"), "残した起動の引数が優先")
        Assert.AreEqual("--update-failed ""C:\other.md""", Program.LaunchArgumentsAfter(InstallResult.Restored, opts, """C:\other.md"""))
        Assert.IsNull(Program.LaunchArgumentsAfter(InstallResult.RestoreFailed, opts, Nothing), "戻せなかったときは何も起動しない")
    End Sub

    ''' <summary>元のプロセスの待ち方: 保存データの印が取れて、プロセスもなければ終わった。印が放されない・プロセスが終わらないときは、時間切れで False。ID の使い回しは待たない。</summary>
    <TestMethod>
    Public Sub WaitsForOriginalProcessToExit()
        Dim log As New UpdateLog(_folder)
        Dim timeout As TimeSpan = TimeSpan.FromMilliseconds(400)
        ' 印も取れ、プロセスもいない（終わった）
        Dim gone As Integer
        Using finished As Process = Process.Start(New ProcessStartInfo("cmd.exe", "/c exit 0") With {.UseShellExecute = False, .CreateNoWindow = True})
            gone = finished.Id
            finished.WaitForExit()
        End Using
        Assert.IsTrue(Program.WaitForExit(Options(gone, DateTime.UtcNow.Ticks, "Local\MarkdownExplorer.Data.t2" & Guid.NewGuid().ToString("N")), log, timeout))
        ' 保存データの印が放されない（元のプロセスが印を持ったまま）
        Dim name As String = "Local\MarkdownExplorer.Data.t3" & Guid.NewGuid().ToString("N")
        Dim ready As New ManualResetEventSlim(False)
        Dim release As New ManualResetEventSlim(False)
        Dim holder As New Thread(Sub()
                                     Using held As New Mutex(True, name)
                                         ready.Set()
                                         release.Wait()
                                         held.ReleaseMutex()
                                     End Using
                                 End Sub)
        holder.Start()
        ready.Wait()
        Try
            Assert.IsFalse(Program.WaitForExit(Options(gone, 1, name), log, timeout))
        Finally
            release.Set()
            holder.Join()
        End Try
        ' 同じ ID で開始時刻が違うプロセスは、別のプロセス（ID の使い回し）なので待たない。同じ開始時刻で動き続けるプロセスは、時間切れまで待つ
        Dim running As Process = Process.Start(New ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True})
        Try
            Dim started As Long = running.StartTime.ToUniversalTime().Ticks
            Dim free As String = "Local\MarkdownExplorer.Data.t4" & Guid.NewGuid().ToString("N")
            Assert.IsTrue(Program.WaitForExit(Options(running.Id, started + 12345, free), log, timeout), "開始時刻が違う（別のプロセス）")
            Assert.IsFalse(Program.WaitForExit(Options(running.Id, started, free), log, timeout), "元のプロセスが終わらない")
        Finally
            running.Kill()
            running.WaitForExit()
            running.Dispose()
        End Try
    End Sub

    ''' <summary>引数を読めなかったときの終了待ち: 引数から ID と開始時刻を読み、プロセスがいない・開始時刻が違えば待たず、動き続けていれば時間切れで False。</summary>
    <TestMethod>
    Public Sub WaitsBrieflyForProcessWhenArgumentsAreUnreadable()
        Dim processId As Integer
        Dim started As Long
        Assert.IsFalse(UpdaterArguments.TryFindProcess({"--pid=abc", "--started=1"}, processId, started))
        Assert.IsFalse(UpdaterArguments.TryFindProcess({"--pid=12"}, processId, started))
        Assert.IsTrue(UpdaterArguments.TryFindProcess({"--pid=12", "--started=34"}, processId, started))
        Assert.AreEqual(12, processId)
        Assert.AreEqual(34L, started)
        Dim running As Process = Process.Start(New ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True})
        Try
            Dim ticks As Long = running.StartTime.ToUniversalTime().Ticks
            Assert.IsTrue(Program.WaitForProcessExit(running.Id, ticks + 999, TimeSpan.FromMilliseconds(300)), "開始時刻が違う（別のプロセス）")
            Assert.IsFalse(Program.WaitForProcessExit(running.Id, ticks, TimeSpan.FromMilliseconds(300)), "動き続けている")
            running.Kill()
            running.WaitForExit()
            Assert.IsTrue(Program.WaitForProcessExit(running.Id, ticks, TimeSpan.FromMilliseconds(300)), "終わった")
        Finally
            If Not running.HasExited Then running.Kill()
            running.Dispose()
        End Try
    End Sub

End Class
