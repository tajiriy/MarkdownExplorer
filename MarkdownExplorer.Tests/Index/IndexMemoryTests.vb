Imports System.Diagnostics
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 名前索引のメモリの性能テスト（M1-83b。01 §7.1 の 100 万件あたり 200MB）。ほかのテストのメモリが混ざらないよう、本体の診断用のコマンド
''' （<c>--diag-memory</c>。<see cref="MemoryDiagnostics"/>）を別のプロセスで起動し、結果のファイルを読む。C:\ に近い構成とフォルダの多い構成の両方で、
''' 初回スキャン・変化のない再スキャン・大きな変化のある再スキャンの、最大と GC 後のプライベートバイトの増分を確かめる。
''' アプリが起動中なら、診断のプロセスの引数が起動中のアプリに渡ってしまう（ウィンドウが前に出る）ので、起動せずに結論を出さない。
''' </summary>
<TestClass>
Public Class IndexMemoryTests

    ''' <summary>目標（100 万件あたりの MB。01 §7.1）。</summary>
    Private Const TargetMegabytes As Double = 200

    Public Property TestContext As TestContext

    Private Shared ReadOnly ResultLine As New Regex("^(?<name>.+?): 最大 -?[\d.,]+ MB（100 万件あたり (?<peak>-?[\d.,]+) MB）、GC 後 -?[\d.,]+ MB（100 万件あたり (?<steady>-?[\d.,]+) MB）$")
    Private Shared ReadOnly PathLine As New Regex("フォルダのパスの平均 (?<length>[\d.,]+) 文字")

    ''' <summary>layout の構成で測り、結果の行を返す。</summary>
    Private Function Run(layout As String) As String()
        If Process.GetProcessesByName("MarkdownExplorer").Length > 0 Then
            Assert.Inconclusive("MarkdownExplorer が起動中なので測らない（診断の引数が起動中のアプリに渡るため）")
        End If
        Dim exe As String = GetType(MemoryDiagnostics).Assembly.Location
        Dim output As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N") & ".txt")
        Try
            Dim start As New ProcessStartInfo(exe, MemoryDiagnostics.MemoryArgument & " " & layout & " --out """ & output & """") With {.UseShellExecute = False, .CreateNoWindow = True}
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

    ''' <summary>初回スキャン・2 回の再スキャン・スナップショットの保存の、最大と GC 後が目標以内。</summary>
    Private Shared Sub AssertWithinTarget(layout As String, lines As String())
        Dim results As Match() = lines.Select(Function(line) ResultLine.Match(line)).Where(Function(match) match.Success).ToArray()
        Assert.AreEqual(4, results.Length, layout & " の結果の行の数（初回スキャン、2 回の再スキャン、スナップショットの保存）")
        For Each result As Match In results
            For Each kind As String In {"peak", "steady"}
                Dim value As Double = Double.Parse(result.Groups(kind).Value, Globalization.NumberStyles.Number, Globalization.CultureInfo.InvariantCulture)
                Assert.IsTrue(value <= TargetMegabytes, String.Format(Globalization.CultureInfo.InvariantCulture, "{0} の {1} の{2}が 100 万件あたり {3:N1} MB（目標 {4} MB）",
                                                                     layout, result.Groups("name").Value, If(kind = "peak", "最大", "GC 後"), value, TargetMegabytes))
            Next
        Next
    End Sub

    Private Shared Function AverageFolderPath(lines As String()) As Double
        Dim match As Match = lines.Select(Function(line) PathLine.Match(line)).First(Function(found) found.Success)
        Return Double.Parse(match.Groups("length").Value, Globalization.NumberStyles.Number, Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>C:\ に近い構成（フォルダ 12.5%）。</summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub DriveLikeIndexFitsTarget()
        AssertWithinTarget("c", Run("c"))
    End Sub

    ''' <summary>フォルダの多い構成（フォルダ 29%、フォルダのパスの平均約 116 文字。技術検証 T2 の D:\）。</summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub FolderHeavyIndexFitsTarget()
        Dim lines As String() = Run("folders")
        Assert.IsTrue(AverageFolderPath(lines) >= 110, "フォルダのパスの平均が、技術検証 T2 の D:\（約 116 文字）に近い")
        AssertWithinTarget("folders", lines)
    End Sub

End Class
