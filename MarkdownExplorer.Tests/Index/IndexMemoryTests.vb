Imports System.Diagnostics
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 名前索引のメモリの性能テスト（M1-83b。01 §7.1 の 100 万件あたり、定常時 200MB・スキャン中 260MB）。ほかのテストのメモリが混ざらないよう、本体の診断用のコマンド
''' （<c>--diag-memory</c>。<see cref="MemoryDiagnostics"/>）を別のプロセスで起動し、結果のファイルを読む。C:\ に近い構成とフォルダの多い構成の両方で、
''' 初回スキャン・変化のない再スキャン・大きな変化のある再スキャン・スナップショットの保存と、保存したスナップショットを別のプロセスで読み込んだ後
''' （01 §7.1 の「索引の読み込み前と後」）の、最大と GC 後のプライベートバイトの増分を見る。
'''
''' 判定（04 §13。07 §4 の 3、M4-188）: どちらの構成も、5 つの GC 後（本体と同じ時点で LOH を圧縮した後）を定常の目標（200MB）で、
''' 初回スキャン・再スキャンの間の最大を 260MB で見る。保存と読み込みの間の最大は目標の対象外なので、悪くしていないかの上限（320MB）だけを見る。
''' プライベートバイトは GC が持つ領域の違いで回によって揺れるので、外れたら 1 回だけ（別のプロセスで）測り直す。
''' 診断のコマンドは単一インスタンスの判定を通さないので（04 §10。M4-378）、診断の exe と同じ見分け（単一インスタンスの GUID）のアプリ
''' （Release のテストなら、利用者のアプリ）が起動中でも、引数はそちらへ渡らず、測れる（動きの確かめ: <see cref="DiagnosticsBypassSingleInstance"/>）。
''' </summary>
<TestClass>
Public Class IndexMemoryTests

    ''' <summary>定常時の目標（GC 後。100 万件あたりの MB。01 §7.1）。</summary>
    Private Const TargetMegabytes As Double = 200

    ''' <summary>スキャン中（初回スキャン・再スキャン）の最大の目標（100 万件あたりの MB。01 §7.1）。</summary>
    Private Const ScanPeakMegabytes As Double = 260

    ''' <summary>保存と読み込みの間の最大の、悪くしていないかを見る上限（100 万件あたりの MB。目標の対象外。2026-12-03 の測定値の最大 287MB に余裕を持たせた）。</summary>
    Private Const RegressionMegabytes As Double = 320

    Public Property TestContext As TestContext

    Private Shared ReadOnly ResultLine As New Regex("^(?<name>.+?): 最大 -?[\d.,]+ MB（100 万件あたり (?<peak>-?[\d.,]+) MB）、GC 後 -?[\d.,]+ MB（100 万件あたり (?<steady>-?[\d.,]+) MB）")
    Private Shared ReadOnly PathLine As New Regex("フォルダのパスの平均 (?<length>[\d.,]+) 文字")
    Private Shared ReadOnly NameLine As New Regex("名前の平均 (?<length>[\d.,]+) 文字")

    ''' <summary>診断のコマンドを引数 arguments で別のプロセスで動かし、結果の行を返す。</summary>
    Private Function Run(arguments As String) As String()
        Dim exe As String = GetType(MemoryDiagnostics).Assembly.Location
        Dim output As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N") & ".txt")
        Try
            Dim start As New ProcessStartInfo(exe, MemoryDiagnostics.MemoryArgument & " " & arguments & " --out """ & output & """") With {.UseShellExecute = False, .CreateNoWindow = True}
            Using diagnostics As Process = Process.Start(start)
                If Not diagnostics.WaitForExit(CInt(TimeSpan.FromMinutes(5).TotalMilliseconds)) Then
                    ' 残すと、メモリと exe のロックを持ったままになる（次のビルドが MSB3027 で失敗する）
                    diagnostics.Kill()
                    diagnostics.WaitForExit()
                    Assert.Fail("診断のプロセスが 5 分で終わらなかったので終了させた")
                End If
            End Using
            Assert.IsTrue(IO.File.Exists(output), "結果のファイルがない")
            Dim lines As String() = IO.File.ReadAllLines(output, Text.Encoding.UTF8)
            For Each line As String In lines
                TestContext.WriteLine(line)
            Next
            Assert.IsFalse(lines.Any(Function(line) line.StartsWith("エラー", StringComparison.Ordinal)), String.Join(Environment.NewLine, lines))
            Return lines
        Finally
            If IO.File.Exists(output) Then IO.File.Delete(output)
        End Try
    End Function

    ''' <summary>layout の構成でスキャンして保存し、別のプロセスで読み込む。両方の結果の行を返す。</summary>
    Private Function RunWithLoad(layout As String) As String()
        Dim snapshot As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N") & ".bin")
        Try
            Dim scanned As String() = Run(layout & " --snapshot-out """ & snapshot & """")
            Return scanned.Concat(Run("load --snapshot """ & snapshot & """")).ToArray()
        Finally
            If IO.File.Exists(snapshot) Then IO.File.Delete(snapshot)
        End Try
    End Function

    ''' <summary>結果の行（名前 → 最大と GC 後の、100 万件あたりの MB）。</summary>
    Private Shared Function Results(lines As String()) As Dictionary(Of String, Tuple(Of Double, Double))
        Dim found As New Dictionary(Of String, Tuple(Of Double, Double))()
        For Each line As String In lines
            Dim match As Match = ResultLine.Match(line)
            If Not match.Success Then Continue For
            found(match.Groups("name").Value) = Tuple.Create(ParseNumber(match.Groups("peak").Value), ParseNumber(match.Groups("steady").Value))
        Next
        Return found
    End Function

    Private Shared Function ParseNumber(text As String) As Double
        Return Double.Parse(text, Globalization.NumberStyles.Number, Globalization.CultureInfo.InvariantCulture)
    End Function

    Private Shared Function Average(lines As String(), pattern As Regex) As Double
        Return ParseNumber(lines.Select(Function(line) pattern.Match(line)).First(Function(found) found.Success).Groups("length").Value)
    End Function

    ''' <summary>
    ''' 5 つの結果（初回スキャン、2 回の再スキャン、保存、読み込み）がそろっていることを確かめ、目標（GC 後は 200MB、初回スキャン・再スキャンの最大は 260MB、
    ''' 保存・読み込みの最大は上限 320MB）から外れたものの説明を返す（なければ Nothing）。
    ''' </summary>
    Private Shared Function Violation(layout As String, results As Dictionary(Of String, Tuple(Of Double, Double))) As String
        Assert.AreEqual(5, results.Count, layout & " の結果の行の数（初回スキャン、2 回の再スキャン、スナップショットの保存と読み込み）")
        For Each result As KeyValuePair(Of String, Tuple(Of Double, Double)) In results
            Dim scan As Boolean = result.Key.StartsWith("初回スキャン", StringComparison.Ordinal) OrElse result.Key.StartsWith("再スキャン", StringComparison.Ordinal)
            Dim peakLimit As Double = If(scan, ScanPeakMegabytes, RegressionMegabytes)
            If result.Value.Item2 > TargetMegabytes Then
                Return String.Format(Globalization.CultureInfo.InvariantCulture, "{0} の {1} の GC 後が 100 万件あたり {2:N1} MB（目標 {3} MB）", layout, result.Key, result.Value.Item2, TargetMegabytes)
            End If
            If result.Value.Item1 > peakLimit Then
                Return String.Format(Globalization.CultureInfo.InvariantCulture, "{0} の {1} の最大が 100 万件あたり {2:N1} MB（{3} {4} MB）",
                                     layout, result.Key, result.Value.Item1, If(scan, "目標", "悪くしていないかの上限"), peakLimit)
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>layout の構成で測り、目標から外れたら 1 回だけ測り直す（GC が持っている領域の違いで、プライベートバイトは回によって揺れる）。</summary>
    Private Sub AssertWithinTargets(layout As String, lines As String())
        Dim over As String = Violation(layout, Results(lines))
        If over IsNot Nothing Then
            TestContext.WriteLine("測り直す: " & over)
            over = Violation(layout, Results(RunWithLoad(layout)))
        End If
        Assert.IsNull(over, over)
    End Sub

    ''' <summary>C:\ に近い構成（フォルダ 12.5%、名前の平均約 24.5 文字、フォルダのパスの平均約 113 文字。技術検証 T2 の C:\）。</summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub DriveLikeIndex()
        Dim lines As String() = RunWithLoad("c")
        Assert.AreEqual(24.5, Average(lines, NameLine), 1.0, "名前の平均が T2 の C:\ に近い")
        Assert.AreEqual(113, Average(lines, PathLine), 10, "フォルダのパスの平均が T2 の C:\ に近い")
        AssertWithinTargets("c", lines)
    End Sub

    ''' <summary>フォルダの多い構成（フォルダ 29%、名前の平均約 21 文字、フォルダのパスの平均約 116 文字。技術検証 T2 の D:\）。</summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub FolderHeavyIndex()
        Dim lines As String() = RunWithLoad("folders")
        Assert.AreEqual(21.0, Average(lines, NameLine), 1.0, "名前の平均が T2 の D:\ に近い")
        Assert.AreEqual(116, Average(lines, PathLine), 10, "フォルダのパスの平均が T2 の D:\ に近い")
        AssertWithinTargets("folders", lines)
    End Sub

    ''' <summary>
    ''' 先に起動して動かし続ける診断のプロセス A の件数。後から起動する B（2 万件。起動から 0.5 秒ほどで終わる）が終わるまで、A が動いている大きさにする
    ''' （実測〔2026-12-23〕: テスト全体で Release 5 秒・Debug 10〜12 秒。B は A を起動して 2 秒後に起動するので、A は B の終わりの約 2 倍の間動く）。
    ''' </summary>
    Private Const LongRunningCount As Integer = 1500000

    ''' <summary>
    ''' 診断のコマンドは、単一インスタンスの判定を通さない（04 §10。M4-378）。診断のプロセス A が動いている間に、同じ見分けの診断のプロセス B を起動して、
    ''' B が引数を A へ渡さずに、自分で測って結果を出すことを確かめる（判定を通していたころは、A が単一インスタンスの持ち主になり、B は引数を渡して結果を出さずに終わっていた）。
    ''' 利用者のアプリに頼らない。A が先に終わっていたら失敗にする（スキップにしない。release.ps1 が止まるため）。Performance は付けない（タスクごとのビルドでも走らせる）。
    ''' </summary>
    <TestMethod>
    Public Sub DiagnosticsBypassSingleInstance()
        Dim exe As String = GetType(MemoryDiagnostics).Assembly.Location
        Dim token As String = Guid.NewGuid().ToString("N")
        Dim outputA As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & token & "-a.txt")
        Dim outputB As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & token & "-b.txt")
        Dim processA As Process = Nothing
        Dim processB As Process = Nothing
        Dim timer As Stopwatch = Stopwatch.StartNew()
        Try
            processA = StartDiagnostics(exe, "c --count " & LongRunningCount.ToString(Globalization.CultureInfo.InvariantCulture) & " --out """ & outputA & """")
            ' A がアプリの起動を終えて、単一インスタンスの持ち主になる時間を待つ
            Threading.Thread.Sleep(2000)
            Assert.IsFalse(processA.HasExited, "B を起動する時点で A が動いていない（A の件数を増やすこと）")
            processB = StartDiagnostics(exe, "folders --count 20000 --out """ & outputB & """")
            If Not processB.WaitForExit(CInt(TimeSpan.FromMinutes(2).TotalMilliseconds)) Then
                Assert.Fail("診断のプロセス B が 2 分で終わらなかったので終了させた")
            End If
            Assert.IsFalse(processA.HasExited, "B が終わった時点で A が動いていない（B が A の途中で結果を出したことを確かめられない。A の件数を増やすこと）")
            Assert.IsTrue(IO.File.Exists(outputB), "B の結果のファイルがない（B の引数が A へ渡ったかもしれない。診断のコマンドは単一インスタンスの判定を通さない）")
            Dim lines As String() = IO.File.ReadAllLines(outputB, Text.Encoding.UTF8)
            Assert.IsTrue(Results(lines).Count > 0, "B の結果の行がある: " & String.Join(Environment.NewLine, lines))
            If Not processA.WaitForExit(CInt(TimeSpan.FromMinutes(2).TotalMilliseconds)) Then
                Assert.Fail("診断のプロセス A が 2 分で終わらなかったので終了させた")
            End If
            TestContext.WriteLine("診断の 2 つを重ねて起動: 合計 " & timer.Elapsed.TotalSeconds.ToString("N1", Globalization.CultureInfo.InvariantCulture) & " 秒（A の件数 " & LongRunningCount & "）")
        Finally
            For Each running As Process In {processA, processB}
                If running Is Nothing Then Continue For
                Try
                    ' 途中で失敗したときだけ。残すと、exe のロックを持ったままになる
                    If Not running.HasExited Then
                        running.Kill()
                        running.WaitForExit()
                    End If
                Catch ex As InvalidOperationException
                    ' もう終わっている
                End Try
                running.Dispose()
            Next
            If IO.File.Exists(outputA) Then IO.File.Delete(outputA)
            If IO.File.Exists(outputB) Then IO.File.Delete(outputB)
        End Try
    End Sub

    ''' <summary>診断のコマンド（--diag-memory）を arguments で別のプロセスで起動する（窓は出ない）。</summary>
    Private Shared Function StartDiagnostics(exe As String, arguments As String) As Process
        Dim start As New ProcessStartInfo(exe, MemoryDiagnostics.MemoryArgument & " " & arguments) With {.UseShellExecute = False, .CreateNoWindow = True}
        Return Process.Start(start)
    End Function

End Class
