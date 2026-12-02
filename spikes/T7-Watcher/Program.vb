Imports System.IO
Imports System.Threading

''' <summary>
''' T7 のスパイク（FileSystemWatcher の負荷と取りこぼし）のエントリポイント。
''' 使い方:
'''   T7-Watcher.exe watch &lt;秒&gt; &lt;ルート...&gt; [--no-attributes]
'''       ルートを 04 §4.4 の設定で監視し、1 分ごとと最後に、イベントの数・CPU 負荷・メモリを出す（M0-30）
'''   T7-Watcher.exe overflow &lt;一時フォルダ&gt; &lt;件数&gt; [バッファの KB] [作るスレッドの数] [イベントごとの遅れ ms]
'''       一時フォルダの中に作業用のフォルダを作って監視し、ファイルを一気に作ってバッファをあふれさせ、
'''       Error イベントと、再スキャンでの回復を確かめる。終わったら作業用のフォルダを消す（M0-31）
''' </summary>
Friend Module Program

    Private ReadOnly Inv As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

    Friend Function Main(args As String()) As Integer
        Console.WriteLine("T7-Watcher / {0} / CLR {1} / 論理プロセッサ {2}", If(Environment.Is64BitProcess, "64bit", "32bit"), Environment.Version, Environment.ProcessorCount)
        If args.Length >= 3 AndAlso args(0) = "watch" Then Return RunWatch(args)
        If args.Length >= 3 AndAlso args(0) = "overflow" Then Return RunOverflow(args)
        Console.WriteLine("使い方: T7-Watcher.exe watch <秒> <ルート...> [--no-attributes]")
        Console.WriteLine("        T7-Watcher.exe overflow <一時フォルダ> <件数> [バッファの KB（既定 64）] [作るスレッドの数（既定 1）] [イベントごとの遅れ ms（既定 0）]")
        Return 2
    End Function

    ''' <summary>平常時の負荷を測る（M0-30）。CPU 負荷は、このプロセスの CPU 時間 ÷（経過時間 × 論理プロセッサ数）。</summary>
    Private Function RunWatch(args As String()) As Integer
        Dim seconds As Integer = Integer.Parse(args(1), Inv)
        Dim includeAttributes As Boolean = Not args.Contains("--no-attributes")
        Dim roots As String() = args.Skip(2).Where(Function(arg) Not arg.StartsWith("--", StringComparison.Ordinal)).ToArray()
        Console.WriteLine("ルート: {0}、Attributes {1}、{2} 秒", String.Join(", ", roots), If(includeAttributes, "あり", "なし"), seconds)
        Using self As Process = Process.GetCurrentProcess()
            Dim startCpu As TimeSpan = self.TotalProcessorTime
            Dim wall As Stopwatch = Stopwatch.StartNew()
            Using session As New WatchSession(roots, includeAttributes, 64 * 1024, New ExclusionRules(), False)
                Console.WriteLine("監視を始めるまで: {0:F0} ms", wall.Elapsed.TotalMilliseconds)
                Dim lastCpu As TimeSpan = self.TotalProcessorTime
                Dim lastWall As TimeSpan = wall.Elapsed
                While wall.Elapsed.TotalSeconds < seconds
                    Thread.Sleep(CInt(Math.Min(60000, Math.Max(1000, (seconds - wall.Elapsed.TotalSeconds) * 1000))))
                    self.Refresh()
                    Dim cpu As TimeSpan = self.TotalProcessorTime
                    Dim now As TimeSpan = wall.Elapsed
                    Console.WriteLine("{0,5:F0} 秒: CPU {1:F3}%（この区間）、{2}、プライベート {3:F0} MB",
                                      now.TotalSeconds, CpuPercent(cpu - lastCpu, now - lastWall), session.Describe(), self.PrivateMemorySize64 / 1048576.0)
                    lastCpu = cpu
                    lastWall = now
                End While
                session.Drain()
                self.Refresh()
                Console.WriteLine("合計: CPU {0:F3}%（{1:F1} 秒中 {2:F2} 秒）、{3}",
                                  CpuPercent(self.TotalProcessorTime - startCpu, wall.Elapsed), wall.Elapsed.TotalSeconds,
                                  (self.TotalProcessorTime - startCpu).TotalSeconds, session.Describe())
                Dim request As String = Nothing
                While session.RescanRequests.TryDequeue(request)
                    Console.WriteLine("再スキャンの予約: {0}", request)
                End While
                Console.WriteLine("除外の後に残ったイベントの多いフォルダ（上位 15）:")
                For Each pair As KeyValuePair(Of String, Integer) In session.TopFolders(15)
                    Console.WriteLine("  {0,7:N0}  {1}", pair.Value, pair.Key)
                Next
            End Using
        End Using
        Return 0
    End Function

    Private Function CpuPercent(cpu As TimeSpan, wall As TimeSpan) As Double
        If wall.TotalMilliseconds <= 0 Then Return 0
        Return cpu.TotalMilliseconds / (wall.TotalMilliseconds * Environment.ProcessorCount) * 100
    End Function

    ''' <summary>
    ''' バッファあふれを起こし、Error イベントと回復を確かめる（M0-31）。
    ''' 回復は 04 §4.4 のとおり、Error を受けたら再スキャン（ここでは作業用のフォルダの列挙）で、監視で知った項目を作り直す。
    ''' </summary>
    Private Function RunOverflow(args As String()) As Integer
        Dim tempRoot As String = Path.GetFullPath(Path.GetTempPath())
        Dim baseFolder As String = Path.GetFullPath(args(1))
        If Not baseFolder.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase) Then
            Console.WriteLine("中止: 一時フォルダ（{0}）の中を指定する", tempRoot)
            Return 2
        End If
        Dim count As Integer = Integer.Parse(args(2), Inv)
        Dim bufferKb As Integer = If(args.Length > 3, Integer.Parse(args(3), Inv), 64)
        Dim writers As Integer = If(args.Length > 4, Integer.Parse(args(4), Inv), 1)
        Dim delayMs As Integer = If(args.Length > 5, Integer.Parse(args(5), Inv), 0)
        Dim work As String = Path.Combine(baseFolder, "t7-overflow-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(work)
        Try
            Using session As New WatchSession({work}, True, bufferKb * 1024, Nothing, True) With {.HandlerDelayMilliseconds = delayMs}
                ' 1. ファイルを一気に作る（名前は長めにして、通知 1 件あたりのバッファの消費を実際に近づける）。writers 個のスレッドで並行して作れる
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Parallel.For(1, count + 1, New ParallelOptions With {.MaxDegreeOfParallelism = writers},
                             Sub(i) File.WriteAllBytes(Path.Combine(work, String.Format(Inv, "議事録_2026-12-02_プロジェクトの定例_{0:D6}.md", i)), New Byte() {&H23}))
                Dim createMs As Double = watch.Elapsed.TotalMilliseconds
                session.Drain()
                Dim actual As New HashSet(Of String)(Directory.EnumerateFiles(work), StringComparer.OrdinalIgnoreCase)
                Dim missed As Integer = actual.Where(Function(item) Not session.SeenPaths.ContainsKey(item)).Count()
                Console.WriteLine("作成: {0:N0} 件（{1:F0} ms、{2} スレッド）、バッファ {3} KB、イベントごとの遅れ {4} ms", count, createMs, writers, bufferKb, delayMs)
                Console.WriteLine("監視: {0}", session.Describe())
                Console.WriteLine("取りこぼし: 実在 {0:N0} 件のうち、監視で知らない {1:N0} 件", actual.Count, missed)
                Dim request As String = Nothing
                Dim errors As Integer = 0
                While session.RescanRequests.TryDequeue(request)
                    errors += 1
                    If errors <= 3 Then Console.WriteLine("Error → 再スキャンの予約: {0}", request)
                End While

                ' 2. Error を受けていたら、再スキャンで作り直す（04 §4.4）
                If errors > 0 Then
                    watch.Restart()
                    session.SeenPaths.Clear()
                    For Each item As String In Directory.EnumerateFiles(work)
                        session.SeenPaths(item) = 0
                    Next
                    missed = actual.Where(Function(item) Not session.SeenPaths.ContainsKey(item)).Count()
                    Console.WriteLine("再スキャン: {0:F0} ms、監視で知らない項目 {1:N0} 件", watch.Elapsed.TotalMilliseconds, missed)
                End If

                ' 3. あふれた後も、監視が続いているか（新しいイベントが届くか）
                Dim before As Long = session.TotalEvents
                Dim probe As String = Path.Combine(work, "after-overflow.md")
                File.WriteAllBytes(probe, New Byte() {&H23})
                session.Drain()
                Console.WriteLine("あふれた後の作成: イベント +{0}、反映 {1}", session.TotalEvents - before, session.SeenPaths.ContainsKey(probe))
            End Using
        Finally
            ' 消せなくても、元の例外を隠さないように、記録だけして続ける
            Try
                Directory.Delete(work, True)
            Catch ex As IOException
                Console.WriteLine("作業用のフォルダを消せなかった（手で消す）: {0}（{1}）", work, ex.Message)
            Catch ex As UnauthorizedAccessException
                Console.WriteLine("作業用のフォルダを消せなかった（手で消す）: {0}（{1}）", work, ex.Message)
            End Try
        End Try
        Return 0
    End Function

End Module
