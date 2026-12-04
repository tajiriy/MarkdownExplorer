Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 本文索引の突き合わせ（M3-03a）で、名前索引の読み取りのロックの中で全体をなめる時間（04 §6）。ロックの中にいる間は、名前索引の書き換え（変更監視・
''' スキャン）を待たせるので、100 万件でどれだけかかるかを測って記録する（-Detailed で値が出る）。
''' </summary>
<TestClass>
Public Class FullTextReconcilePerformanceTests

    Public Property TestContext As TestContext

    ''' <summary>上限（Release）。合成データ 100 万件・Markdown 約 14 万件で、ロックを持つ時間をこれより短くする。</summary>
    Private Const LimitMilliseconds As Double = 1000

    Private Shared Function IsOptimized() As Boolean
        Return Not GetType(NameIndex).Assembly.GetCustomAttributes(GetType(DebuggableAttribute), False).
            OfType(Of DebuggableAttribute)().Any(Function(attribute) attribute.IsJITOptimizerDisabled)
    End Function

    <TestMethod>
    <TestCategory("Performance")>
    Public Sub GatherMeetsLimit()
        Dim data As SyntheticIndex = SyntheticIndex.Build(1000000)
        Dim target As New FullTextTarget({".md"}, {0US})
        Dim times As New List(Of Double)()
        Dim files As Integer = 0
        For run As Integer = 1 To 3
            Dim watch As Stopwatch = Stopwatch.StartNew()
            Dim facts As List(Of FullTextChangeFacts) = FullTextReconciler.Gather(data.Index, target)
            times.Add(watch.Elapsed.TotalMilliseconds)
            files = facts(0).Files.Count
        Next
        times.Sort()
        Dim median As Double = times(times.Count \ 2)
        Dim limit As Double = If(IsOptimized(), LimitMilliseconds, LimitMilliseconds * 5)
        TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "entries {0:N0}, markdown {1:N0}, median {2:N1} ms, max {3:N1} ms, limit {4} ms",
                                            data.Index.Count, files, median, times(times.Count - 1), limit))
        Assert.IsTrue(files > 100000, "合成データの Markdown が少ない（" & files.ToString(Globalization.CultureInfo.InvariantCulture) & " 件）")
        Assert.IsTrue(median <= limit, "突き合わせで全体をなめる時間が " & median.ToString("N1", Globalization.CultureInfo.InvariantCulture) & " ms で、上限 " &
                      limit.ToString(Globalization.CultureInfo.InvariantCulture) & " ms を超えた")
    End Sub

End Class
