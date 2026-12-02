Imports System.Diagnostics
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 名前索引のメモリの性能テスト（M1-83b。01 §7.1 の 100 万件あたり 200MB）。ほかのテストのメモリが混ざらないよう、本体の診断用のコマンド
''' （<c>--diag-memory</c>。<see cref="MemoryDiagnostics"/>）を別のプロセスで起動し、結果のファイルを読む。C:\ に近い構成とフォルダの多い構成の両方で、
''' 初回スキャン・変化のない再スキャン・大きな変化のある再スキャン・スナップショットの保存と、保存したスナップショットを別のプロセスで読み込んだ後
''' （01 §7.1 の「索引の読み込み前と後」）の、最大と GC 後のプライベートバイトの増分を見る。
'''
''' 合成データを実際のドライブ（T2）に合わせると、目標を満たすのは C:\ に近い構成の定常時だけで、再スキャン中とフォルダの多い構成は超える
''' （07 §4 の 3 でユーザーに相談している）。そこで、目標で確かめるのは満たしている所だけにし、ほかは今の値に余裕を持たせた上限で、
''' 大きく増えていないか（作りを変えて悪くしていないか）を見る。ユーザーの判断が出たら、上限を決め直す。
''' アプリが起動中なら、診断のプロセスの引数が起動中のアプリに渡ってしまう（ウィンドウが前に出る）ので、起動せずに結論を出さない。
''' </summary>
<TestClass>
Public Class IndexMemoryTests

    ''' <summary>目標（100 万件あたりの MB。01 §7.1）。</summary>
    Private Const TargetMegabytes As Double = 200

    ''' <summary>目標を満たしていない所の、悪くしていないかを見る上限（100 万件あたりの MB。2026-12-03 の測定値の最大 287MB に余裕を持たせた）。</summary>
    Private Const RegressionMegabytes As Double = 320

    Public Property TestContext As TestContext

    Private Shared ReadOnly ResultLine As New Regex("^(?<name>.+?): 最大 -?[\d.,]+ MB（100 万件あたり (?<peak>-?[\d.,]+) MB）、GC 後 -?[\d.,]+ MB（100 万件あたり (?<steady>-?[\d.,]+) MB）")
    Private Shared ReadOnly PathLine As New Regex("フォルダのパスの平均 (?<length>[\d.,]+) 文字")
    Private Shared ReadOnly NameLine As New Regex("名前の平均 (?<length>[\d.,]+) 文字")

    ''' <summary>診断のコマンドを引数 arguments で別のプロセスで動かし、結果の行を返す。</summary>
    Private Function Run(arguments As String) As String()
        If Process.GetProcessesByName("MarkdownExplorer").Length > 0 Then
            Assert.Inconclusive("MarkdownExplorer が起動中なので測らない（診断の引数が起動中のアプリに渡るため）")
        End If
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
            Assert.IsTrue(IO.File.Exists(output), "結果のファイルがない（診断の引数が、ほかの MarkdownExplorer に渡ったかもしれない）")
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

    ''' <summary>5 つの結果（初回スキャン、2 回の再スキャン、保存、読み込み）がそろい、どれも悪くしていない上限以内。</summary>
    Private Shared Sub AssertNoRegression(layout As String, results As Dictionary(Of String, Tuple(Of Double, Double)))
        Assert.AreEqual(5, results.Count, layout & " の結果の行の数（初回スキャン、2 回の再スキャン、スナップショットの保存と読み込み）")
        For Each result As KeyValuePair(Of String, Tuple(Of Double, Double)) In results
            Assert.IsTrue(result.Value.Item1 <= RegressionMegabytes AndAlso result.Value.Item2 <= RegressionMegabytes,
                          String.Format(Globalization.CultureInfo.InvariantCulture, "{0} の {1} が 100 万件あたり最大 {2:N1} MB・GC 後 {3:N1} MB（悪くしていないかの上限 {4} MB）",
                                        layout, result.Key, result.Value.Item1, result.Value.Item2, RegressionMegabytes))
        Next
    End Sub

    ''' <summary>names の結果の GC 後が、どれも目標以内か。外れたものの説明を返す（なければ Nothing）。</summary>
    Private Shared Function SteadyOverTarget(layout As String, results As Dictionary(Of String, Tuple(Of Double, Double)), ParamArray names As String()) As String
        For Each name As String In names
            Dim steady As Double = results.Single(Function(result) result.Key.StartsWith(name, StringComparison.Ordinal)).Value.Item2
            If steady > TargetMegabytes Then
                Return String.Format(Globalization.CultureInfo.InvariantCulture, "{0} の {1} の GC 後が 100 万件あたり {2:N1} MB（目標 {3} MB）", layout, name, steady, TargetMegabytes)
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>C:\ に近い構成（フォルダ 12.5%、名前の平均約 24.5 文字、フォルダのパスの平均約 113 文字。技術検証 T2 の C:\）。定常時は目標以内。</summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub DriveLikeIndex()
        Dim lines As String() = RunWithLoad("c")
        Assert.AreEqual(24.5, Average(lines, NameLine), 1.0, "名前の平均が T2 の C:\ に近い")
        Assert.AreEqual(113, Average(lines, PathLine), 10, "フォルダのパスの平均が T2 の C:\ に近い")
        Dim found As Dictionary(Of String, Tuple(Of Double, Double)) = Results(lines)
        AssertNoRegression("c", found)
        Dim over As String = SteadyOverTarget("c", found, "初回スキャン", "スナップショットの読み込み")
        If over IsNot Nothing Then
            ' GC が持っている領域の違いで、プライベートバイトは回によって揺れる。外れたら 1 回だけ測り直す
            TestContext.WriteLine("測り直す: " & over)
            over = SteadyOverTarget("c", Results(RunWithLoad("c")), "初回スキャン", "スナップショットの読み込み")
        End If
        Assert.IsNull(over, over)
    End Sub

    ''' <summary>フォルダの多い構成（フォルダ 29%、名前の平均約 21 文字、フォルダのパスの平均約 116 文字。技術検証 T2 の D:\）。目標を超えている（07 §4 の 3）。</summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub FolderHeavyIndex()
        Dim lines As String() = RunWithLoad("folders")
        Assert.AreEqual(21.0, Average(lines, NameLine), 1.0, "名前の平均が T2 の D:\ に近い")
        Assert.AreEqual(116, Average(lines, PathLine), 10, "フォルダのパスの平均が T2 の D:\ に近い")
        AssertNoRegression("folders", Results(lines))
    End Sub

End Class
