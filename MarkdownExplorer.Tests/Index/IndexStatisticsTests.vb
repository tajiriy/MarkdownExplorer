Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>索引の統計（02 §2.6。M3-43）。</summary>
<TestClass>
Public Class IndexStatisticsTests

    ''' <summary>ルートの番号ごとにフォルダとファイルを数える。ルートの項目自体と、消した項目は数えない。</summary>
    <TestMethod>
    Public Sub CountsFoldersAndFilesByRoot()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim c As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 1US, 0, 0)
        Dim docs As Integer = index.Add(c, "docs", EntryFlags.Directory, 1US, 0, 0)
        index.Add(docs, "a.md", EntryFlags.None, 1US, 1, 0)
        index.Add(docs, "b.md", EntryFlags.None, 1US, 1, 0)
        Dim gone As Integer = index.Add(c, "gone", EntryFlags.Directory, 1US, 0, 0)
        index.Delete(gone)
        Dim nas As Integer = index.Add(-1, "\\nas\share", EntryFlags.Directory, 2US, 0, 0)
        index.Add(nas, "c.txt", EntryFlags.None, 2US, 1, 0)
        Dim counts As Dictionary(Of UShort, Integer()) = IndexStatistics.CountByRoot(index)
        CollectionAssert.AreEqual({1, 2}, counts(1US))
        CollectionAssert.AreEqual({0, 1}, counts(2US))
        Assert.AreEqual(0, IndexStatistics.CountByRoot(New NameIndex(New TextNormalizer(True))).Count)
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() IndexStatistics.CountByRoot(Nothing))
    End Sub

    ''' <summary>
    ''' 件数の多いフォルダ（M3-44）: 配下（孫以下も）の数の多い順（同じなら索引の並び）に上位を選び、多い順・同じならパスの順に返す。ルートの項目と
    ''' 入れ子のルートの一番上は除き、入れ子の
    ''' ルートの項目は外側のフォルダの数に入れない。配下のないフォルダ・消した項目は数えない。
    ''' </summary>
    <TestMethod>
    Public Sub RanksFoldersByDescendants()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim c As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 1US, 0, 0)
        Dim a As Integer = index.Add(c, "a", EntryFlags.Directory, 1US, 0, 0)
        Dim a1 As Integer = index.Add(a, "a1", EntryFlags.Directory, 1US, 0, 0)
        For i As Integer = 1 To 5
            index.Add(a1, "f" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md", EntryFlags.None, 1US, 1, 0)
        Next
        index.Add(a, "x.md", EntryFlags.None, 1US, 1, 0)
        Dim d As Integer = index.Add(c, "d", EntryFlags.Directory, 1US, 0, 0)
        index.Add(d, "1.txt", EntryFlags.None, 1US, 1, 0)
        index.Add(d, "2.txt", EntryFlags.None, 1US, 1, 0)
        Dim b As Integer = index.Add(c, "b", EntryFlags.Directory, 1US, 0, 0)
        index.Add(b, "1.txt", EntryFlags.None, 1US, 1, 0)
        Dim gone As Integer = index.Add(b, "gone.txt", EntryFlags.None, 1US, 1, 0)
        index.Delete(gone)
        index.Add(b, "2.txt", EntryFlags.None, 1US, 1, 0)
        index.Add(c, "empty", EntryFlags.Directory, 1US, 0, 0)
        ' 入れ子のルート（C:\inner。番号 2）
        Dim inner As Integer = index.Add(c, "inner", EntryFlags.Directory, 2US, 0, 0)
        Dim deep As Integer = index.Add(inner, "deep", EntryFlags.Directory, 2US, 0, 0)
        For i As Integer = 1 To 3
            index.Add(deep, "g" & i.ToString(Globalization.CultureInfo.InvariantCulture) & ".md", EntryFlags.None, 2US, 1, 0)
        Next
        Dim top As List(Of FolderWeight) = IndexStatistics.TopFolders(index, 10)
        CollectionAssert.AreEqual({"C:\a", "C:\a\a1", "C:\inner\deep", "C:\b", "C:\d"}, top.Select(Function(item) item.Path).ToArray())
        CollectionAssert.AreEqual({7, 5, 3, 2, 2}, top.Select(Function(item) item.DescendantCount).ToArray())
        CollectionAssert.AreEqual({2, 5, 3, 2, 2}, top.Select(Function(item) item.ChildCount).ToArray())
        CollectionAssert.AreEqual({"C:\a", "C:\a\a1", "C:\inner\deep", "C:\d"}, IndexStatistics.TopFolders(index, 4).Select(Function(item) item.Path).ToArray(), "同じ数なら索引の並び（d が先）で選ぶ")
        Assert.AreEqual(0, IndexStatistics.TopFolders(index, 0).Count)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() IndexStatistics.TopFolders(index, -1))
    End Sub

    ''' <summary>
    ''' 100 万件の索引で、件数の多いフォルダ TOP 20 を選ぶのは目安（Release で 1 秒。統計のタブを開いたときに待たせない程度。07 §1 #240）以内（Debug は 5 倍まで）。
    ''' </summary>
    <TestMethod>
    <TestCategory("Performance")>
    Public Sub RanksFoldersQuicklyInLargeIndex()
        Dim index As NameIndex = SyntheticIndex.Build(1000000).Index
        IndexStatistics.TopFolders(index, 20)
        Dim top As List(Of FolderWeight) = Nothing
        Dim counts As Dictionary(Of UShort, Integer()) = Nothing
        ' 5 回測った中央値で判定する（1 回の揺れで落ちも通りもしない。T-08）
        Dim elapsed As Double = PerformanceSupport.MedianMilliseconds(Sub()
                                                                          top = IndexStatistics.TopFolders(index, 20)
                                                                          counts = IndexStatistics.CountByRoot(index)
                                                                      End Sub)
        Assert.AreEqual(20, top.Count)
        Assert.IsTrue(top(0).DescendantCount >= top(19).DescendantCount)
        Dim optimized As Boolean = PerformanceSupport.IsOptimized()
        Dim limit As Double = If(optimized, 1000, 5000)
        Console.WriteLine("件数の多いフォルダ TOP 20 とルートごとの数（100 万件）: {0:F0} ms（目安 {1:F0} ms）。1 位 {2}（{3:N0} 件）",
                          elapsed, limit, top(0).Path, top(0).DescendantCount)
        Assert.IsTrue(elapsed <= limit, String.Format("{0:F0} ms", elapsed))
    End Sub

    ''' <summary>所要時間の文: 1 分未満は秒（小数 1 桁。切り捨て）、1 時間未満は分と秒、それ以上は時間と分。</summary>
    <TestMethod>
    Public Sub DescribesDuration()
        Assert.AreEqual("0.0 秒", IndexStatistics.DurationText(TimeSpan.Zero))
        Assert.AreEqual("0.0 秒", IndexStatistics.DurationText(TimeSpan.FromSeconds(-3)))
        Assert.AreEqual("12.3 秒", IndexStatistics.DurationText(TimeSpan.FromMilliseconds(12399)))
        Assert.AreEqual("1 分 0 秒", IndexStatistics.DurationText(TimeSpan.FromSeconds(60)))
        Assert.AreEqual("3 分 5 秒", IndexStatistics.DurationText(TimeSpan.FromSeconds(185.9)))
        Assert.AreEqual("1 時間 2 分", IndexStatistics.DurationText(TimeSpan.FromMinutes(62.5)))
    End Sub

End Class
