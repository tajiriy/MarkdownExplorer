Imports System.Threading
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>本文検索の結果の並びと上位の選び方（02 §3.9、04 §6。M3-07）。</summary>
<TestClass>
Public Class FullTextRankerTests

    ''' <summary>
    ''' D:\docs（ルート）の文書。used はよく使う（スコア 3）、pinned はピン留め（スコア 0）、low は使ったが下限より低い（0.2）。関連度は bm25（小さいほど高い）、
    ''' 1〜2 文字の語だけのときは 0。
    ''' </summary>
    Private Shared Function Hits() As List(Of FullTextHit)
        Return New List(Of FullTextHit) From {
            New FullTextHit(1, "D:\docs\a.md", 10, 500, -5),
            New FullTextHit(2, "D:\docs\sub\b.md", 20, 400, -10),
            New FullTextHit(3, "D:\docs\c10.md", 30, 300, 0),
            New FullTextHit(4, "D:\docs\c2.md", 40, 300, 0),
            New FullTextHit(5, "D:\docs\deep\x\e.md", 50, 100, 0),
            New FullTextHit(6, "D:\docs\pinned.md", 60, 200, 0),
            New FullTextHit(7, "D:\docs\used.md", 70, 600, -1),
            New FullTextHit(8, "D:\docs\low.md", 80, 700, -2),
            New FullTextHit(9, "E:\gone\z.md", 90, 800, -3)}
    End Function

    Private Shared Function Snapshot() As QuickAccessSnapshot
        Dim entries As New Dictionary(Of String, QuickAccessEntry)(StringComparer.Ordinal)
        For Each entry As QuickAccessEntry In {New QuickAccessEntry("D:\DOCS\USED.MD", "d:\DOCS\USED.md", 3.0, False, Nothing),
                                               New QuickAccessEntry("D:\DOCS\PINNED.MD", "D:\docs\pinned.md", 0, True, Nothing),
                                               New QuickAccessEntry("D:\DOCS\LOW.MD", "D:\docs\low.md", 0.2, False, Nothing)}
            entries(entry.PathKey) = entry
        Next
        Return New QuickAccessSnapshot(1, entries)
    End Function

    Private Shared Function Names(hits As IEnumerable(Of FullTextHit)) As String()
        Return hits.Select(Function(hit) hit.Path.Substring(hit.Path.LastIndexOf("\"c) + 1)).ToArray()
    End Function

    ''' <summary>
    ''' 関連度の順: グループ 1（ピン・下限以上の利用実績。パスは大文字小文字を区別しない）がスコアの順で先。グループ 2 は bm25 の順、同じならパスの浅い順・
    ''' 名前順（数を数として比べる）・取り込んだ順。上位は、すべての一致から選ぶ。
    ''' </summary>
    <TestMethod>
    Public Sub RanksByGroupsThenRelevance()
        Dim ranker As New FullTextRanker(Snapshot(), {"D:\docs"})
        CollectionAssert.AreEqual({"used.md", "pinned.md", "b.md", "a.md", "z.md", "low.md", "c2.md", "c10.md", "e.md"},
                                  Names(ranker.SelectTop(Hits(), 100, CancellationToken.None)))
        CollectionAssert.AreEqual({"used.md", "pinned.md", "b.md"}, Names(ranker.SelectTop(Hits(), 3, CancellationToken.None)), "上位 3 件")
        Dim plain As New FullTextRanker(Nothing, {"D:\docs"})
        CollectionAssert.AreEqual({"b.md", "a.md", "z.md", "low.md", "used.md", "c2.md", "c10.md", "pinned.md", "e.md"},
                                  Names(plain.SelectTop(Hits(), 100, CancellationToken.None)), "利用実績がなければ関連度の順")
        Dim same As New List(Of FullTextHit) From {New FullTextHit(12, "D:\docs\p\same.md", 0, 0, 0), New FullTextHit(11, "D:\docs\q\same.md", 0, 0, 0)}
        CollectionAssert.AreEqual({11L, 12L}, plain.SelectTop(same, 10, CancellationToken.None).Select(Function(hit) hit.Id).ToArray(), "最後は取り込んだ順")
    End Sub

    ''' <summary>パスの深さは、いちばん外側のルートから数える（ルートの直下は 1）。ルートの中になければ、ドライブ・共有の直下から。</summary>
    <TestMethod>
    Public Sub CountsDepthFromOutermostRoot()
        Assert.AreEqual(1, New FullTextRanker(Nothing, {"D:\docs"}).DepthOf("D:\docs\a.md"))
        Assert.AreEqual(2, New FullTextRanker(Nothing, {"D:\docs", "D:\"}).DepthOf("D:\docs\a.md"), "外側のルート（D:\）から")
        Assert.AreEqual(2, New FullTextRanker(Nothing, Nothing).DepthOf("D:\docs\a.md"), "ルートがなければドライブの直下から")
        Assert.AreEqual(2, New FullTextRanker(Nothing, Nothing).DepthOf("\\srv\share\x\a.md"), "共有の直下から")
        Assert.AreEqual(1, New FullTextRanker(Nothing, {"\\srv\share\x"}).DepthOf("\\srv\share\x\a.md"))
        Assert.AreEqual(2, New FullTextRanker(Nothing, {"D:\doc"}).DepthOf("D:\docs\a.md"), "D:\doc は D:\docs の外側ではない")
    End Sub

    ''' <summary>
    ''' 列の順: 名前（数を数として比べる）・更新日時・大きさ。同じ値なら名前の昇順、それでも同じなら取り込んだ順。場所は、親フォルダを名前索引で引いた木の順で、
    ''' 引けないものは昇順でも降順でも最後。
    ''' </summary>
    <TestMethod>
    Public Sub SortsByColumns()
        Dim ranker As New FullTextRanker(Snapshot(), {"D:\docs"})
        CollectionAssert.AreEqual({"a.md", "b.md", "c2.md", "c10.md", "e.md", "low.md", "pinned.md", "used.md", "z.md"},
                                  Names(ranker.SelectTop(Hits(), 100, SearchSortColumn.Name, False, Nothing, CancellationToken.None)), "利用実績は効かない")
        CollectionAssert.AreEqual({"z.md", "low.md", "used.md", "a.md"},
                                  Names(ranker.SelectTop(Hits(), 4, SearchSortColumn.Modified, True, Nothing, CancellationToken.None)), "新しい順の上位 4 件")
        CollectionAssert.AreEqual({"e.md", "pinned.md", "c2.md", "c10.md"},
                                  Names(ranker.SelectTop(Hits(), 4, SearchSortColumn.Modified, False, Nothing, CancellationToken.None)), "同じ日時は名前の昇順")
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim docs As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, 0US, 0, 0)
        index.Add(docs, "sub", EntryFlags.Directory, 0US, 0, 0)
        Dim deep As Integer = index.Add(docs, "deep", EntryFlags.Directory, 0US, 0, 0)
        index.Add(deep, "x", EntryFlags.Directory, 0US, 0, 0)
        CollectionAssert.AreEqual({"a.md", "c2.md", "c10.md", "low.md", "pinned.md", "used.md", "e.md", "b.md", "z.md"},
                                  Names(ranker.SelectTop(Hits(), 100, SearchSortColumn.Location, False, index, CancellationToken.None)),
                                  "木の順（D:\docs → deep\x → sub）。名前索引にない E:\gone は最後")
        CollectionAssert.AreEqual({"b.md", "e.md", "a.md", "c2.md", "c10.md", "low.md", "pinned.md", "used.md", "z.md"},
                                  Names(ranker.SelectTop(Hits(), 100, SearchSortColumn.Location, True, index, CancellationToken.None)),
                                  "降順でも、引けないものは最後。同じ場所は名前の昇順")
    End Sub

    ''' <summary>場所の順: ドライブの直下の文書の親（D:\）・共有の中の文書の親も、名前索引で引く。</summary>
    <TestMethod>
    Public Sub SortsByLocationAtDriveRootAndShare()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim drive As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        index.Add(drive, "docs", EntryFlags.Directory, 0US, 0, 0)
        index.Add(-1, "\\srv\share", EntryFlags.Directory, 1US, 0, 0)
        Dim hits As New List(Of FullTextHit) From {
            New FullTextHit(1, "D:\docs\a.md", 0, 0, 0),
            New FullTextHit(2, "\\srv\share\s.md", 0, 0, 0),
            New FullTextHit(3, "D:\top.md", 0, 0, 0),
            New FullTextHit(4, "Z:\none.md", 0, 0, 0)}
        Dim ranker As New FullTextRanker(Nothing, {"D:\", "\\srv\share"})
        CollectionAssert.AreEqual({"top.md", "a.md", "s.md", "none.md"},
                                  Names(ranker.SelectTop(hits, 10, SearchSortColumn.Location, False, index, CancellationToken.None)),
                                  "D:\ → D:\docs → \\srv\share の木の順。名前索引にないものは最後")
    End Sub

    ''' <summary>取り消したら OperationCanceledException。</summary>
    <TestMethod>
    Public Sub ThrowsWhenCanceled()
        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Function() New FullTextRanker(Nothing, Nothing).SelectTop(Hits(), 10, source.Token))
        End Using
    End Sub

End Class
