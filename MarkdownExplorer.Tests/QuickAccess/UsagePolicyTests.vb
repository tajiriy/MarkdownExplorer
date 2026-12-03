Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>利用として数える操作と時機、記録するパスの表記（02 §4.3、07 §1 #71・#81、M1-91）。</summary>
<TestClass>
Public Class UsagePolicyTests

    ''' <summary>検索結果・ピン・よく使う・最近使った・アドレスバーからはすぐ数え、一覧とドライブからは 3 秒表示してから、ほかは数えない。</summary>
    <TestMethod>
    Public Sub DecidesWhenToCount()
        For Each source As NavigationSource In {NavigationSource.SearchResult, NavigationSource.Pin, NavigationSource.Frequent, NavigationSource.Recent, NavigationSource.AddressBar}
            Assert.AreEqual(UsageTiming.Immediately, UsagePolicy.TimingOf(source), source.ToString())
        Next
        For Each source As NavigationSource In {NavigationSource.List, NavigationSource.Drive}
            Assert.AreEqual(UsageTiming.AfterDwell, UsagePolicy.TimingOf(source), source.ToString())
        Next
        Assert.AreEqual(UsageTiming.Never, UsagePolicy.TimingOf(NavigationSource.None))
        Assert.AreEqual(TimeSpan.FromSeconds(3), UsagePolicy.DwellTime)
    End Sub

    ''' <summary>
    ''' 割り当てたドライブと共有の表記: ルートの中にある表記にそろえる。どれもルートの中になければ、そのまま。ルートの中なら、ほかの表記は引かない。
    ''' </summary>
    <TestMethod>
    Public Sub ResolvesNotationToIndexedRoot()
        Dim roots As String() = {"\\nas\share\docs", "C:\work"}
        Dim isInside As Func(Of String, Boolean) =
            Function(path) roots.Any(Function(root) path.Equals(root, StringComparison.OrdinalIgnoreCase) OrElse path.StartsWith(root & "\", StringComparison.OrdinalIgnoreCase))
        Dim asked As New List(Of String)()
        Dim alternatives As Func(Of String, IEnumerable(Of String)) =
            Function(path)
                asked.Add(path)
                If path.StartsWith("Z:\", StringComparison.OrdinalIgnoreCase) Then Return {"\\nas\share" & path.Substring(2)}
                If path.StartsWith("\\nas\share", StringComparison.OrdinalIgnoreCase) Then Return {"Z:" & path.Substring("\\nas\share".Length)}
                Return Array.Empty(Of String)()
            End Function

        Assert.AreEqual("\\nas\share\docs\a.md", UsagePolicy.ResolvePath("Z:\docs\a.md", alternatives, isInside), "ルートの表記（UNC）にそろえる")
        Assert.AreEqual("\\nas\share\docs", UsagePolicy.ResolvePath("\\nas\share\docs", alternatives, isInside))
        Assert.AreEqual("\\nas\share\other", UsagePolicy.ResolvePath("Z:\other", alternatives, isInside), "どちらの表記もルートの外なら、共有の表記にそろえる")
        Assert.AreEqual("\\nas\share\other", UsagePolicy.ResolvePath("\\nas\share\other", alternatives, isInside), "共有の表記はそのまま")
        Assert.AreEqual("D:\x", UsagePolicy.ResolvePath("D:\x", alternatives, isInside), "ほかの表記がなければ、そのまま")
        asked.Clear()
        Assert.AreEqual("C:\work\b.md", UsagePolicy.ResolvePath("C:\work\b.md", alternatives, isInside))
        Assert.AreEqual(0, asked.Count, "ルートの中なら、ほかの表記を引かない（ネットワークを引かない）")
        Assert.AreEqual("Z:\docs", UsagePolicy.ResolvePath("Z:\docs", Nothing, isInside), "読み替えなし")
        Assert.AreEqual("Z:\docs", UsagePolicy.ResolvePath("Z:\docs", alternatives, Nothing), "ルートが分からない")
        Assert.ThrowsExactly(Of ArgumentException)(Sub() UsagePolicy.ResolvePath("", alternatives, isInside))
    End Sub

End Class
