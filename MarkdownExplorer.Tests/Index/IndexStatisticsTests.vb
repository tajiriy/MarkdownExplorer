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
