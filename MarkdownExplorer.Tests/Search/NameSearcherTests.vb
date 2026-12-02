Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class NameSearcherTests

    ''' <summary>D:\ の下に、docs フォルダと、名前の決まったファイルを置いた索引。</summary>
    Private Shared Function CreateIndex(Optional unifyKana As Boolean = True) As NameIndex
        Dim index As New NameIndex(New TextNormalizer(unifyKana))
        Dim root As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "docs", EntryFlags.Directory, 0US, 0, 0)
        For Each name As String In {"spec.md", "spec-old.md", "aspec.txt", "仕様書.md", "readme.md", "カタログ.pdf"}
            index.Add(docs, name, EntryFlags.None, 0US, 1, 1)
        Next
        Return index
    End Function

    ''' <summary>一致した項目の「名前:質」（番号の小さい順）。</summary>
    Private Shared Function Found(index As NameIndex, query As String) As String()
        Return NameSearcher.Search(index, SearchQuery.Parse(query)).Select(Function(hit) index.GetName(hit.EntryIndex) & ":" & hit.Quality.ToString()).ToArray()
    End Function

    ''' <summary>名前の部分一致と一致の質（M1-65）。番号の小さい順に返す。</summary>
    <TestMethod>
    Public Sub FindsNamesWithQuality()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"spec.md:Exact", "spec-old.md:Prefix", "aspec.txt:Substring"}, Found(index, "spec"), "拡張子を除いた名前で完全一致")
        CollectionAssert.AreEqual({"spec.md:Exact"}, Found(index, "SPEC.MD"))
        CollectionAssert.AreEqual({"docs:Exact"}, Found(index, "docs"))
        CollectionAssert.AreEqual({"仕様書.md:Prefix"}, Found(index, "仕様"))
        CollectionAssert.AreEqual({"カタログ.pdf:Exact"}, Found(index, "かたろぐ"), "かなの同一視")
        Assert.AreEqual(0, Found(CreateIndex(unifyKana:=False), "かたろぐ").Length, "同一視しない設定では別の文字")
        Assert.AreEqual(0, Found(index, "xyzzy").Length)
        Assert.AreEqual(0, Found(index, "").Length, "空のクエリ")
    End Sub

    ''' <summary>
    ''' AND はすべての語を含むもの。一致の質は、満たした語の質のうち最も良いもの（語の順に依らない。07 §1 #47）。OR は、満たした語のうち最も良い質。
    ''' </summary>
    <TestMethod>
    Public Sub CombinesTermsWithBestQuality()
        Dim index As NameIndex = CreateIndex()
        CollectionAssert.AreEqual({"spec.md:Exact", "spec-old.md:Prefix"}, Found(index, "spec md"))
        CollectionAssert.AreEqual({"spec.md:Exact", "spec-old.md:Prefix"}, Found(index, "md spec"))
        CollectionAssert.AreEqual({"spec-old.md:WordStart"}, Found(index, "old md"))
        CollectionAssert.AreEqual({"spec.md:Exact", "readme.md:Prefix"}, Found(index, "read|spec.md"))
        CollectionAssert.AreEqual({"spec.md:Exact", "readme.md:Prefix"}, Found(index, "spec.md|read"))
        CollectionAssert.AreEqual({"spec.md:WordStart", "spec-old.md:WordStart", "仕様書.md:WordStart", "readme.md:WordStart"}, Found(index, "zz|md"))
        CollectionAssert.AreEqual({"aspec.txt:WordStart"}, Found(index, "pec txt|pdf"), "pec は部分一致、txt は単語の先頭")
        CollectionAssert.AreEqual({"spec.md:Substring", "spec-old.md:Substring", "aspec.txt:Substring"}, Found(index, "pec"))
    End Sub

    ''' <summary>削除済みの項目（詰め直すまで残る）は飛ばす。</summary>
    <TestMethod>
    Public Sub SkipsDeletedEntries()
        Dim index As NameIndex = CreateIndex()
        index.Delete(index.FindPath("D:\docs\spec.md"))
        CollectionAssert.AreEqual({"spec-old.md:Prefix", "aspec.txt:Substring"}, Found(index, "spec"))
        index.Delete(index.FindPath("D:\docs"))
        Assert.AreEqual(0, Found(index, "md").Length, "フォルダを消すと配下も削除済み")
    End Sub

    ''' <summary>塊の切れ目をまたいで走査する（エントリの列の塊を直接読む）。</summary>
    <TestMethod>
    Public Sub ScansAcrossChunks()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "E:\", EntryFlags.Directory, 0US, 0, 0)
        Dim count As Integer = ChunkedArray(Of Integer).ChunkSize + 500
        For i As Integer = 1 To count
            index.Add(root, "file_" & i.ToString("D5", Globalization.CultureInfo.InvariantCulture) & ".txt", EntryFlags.None, 0US, 0, 0)
        Next
        Dim hits As List(Of SearchHit) = NameSearcher.Search(index, SearchQuery.Parse("txt"))
        Assert.AreEqual(count, hits.Count)
        Assert.IsTrue(hits.Select(Function(hit) hit.EntryIndex).SequenceEqual(Enumerable.Range(1, count)))
        Dim last As SearchHit = NameSearcher.Search(index, SearchQuery.Parse("file_" & count.ToString("D5", Globalization.CultureInfo.InvariantCulture))).Single()
        Assert.AreEqual(count, last.EntryIndex)
        Assert.AreEqual(MatchQuality.Exact, last.Quality)
    End Sub

    ''' <summary>まだ扱えない種類の語（パスを含む語・ワイルドカード・ext:・re:・除外。M1-66〜M1-69）は例外。取り消し。</summary>
    <TestMethod>
    Public Sub RejectsUnsupportedTermsAndHonorsCancellation()
        Dim index As NameIndex = CreateIndex()
        For Each query As String In {"docs\spec", "*.md", "ext:md", "re:^spec", "spec !old"}
            Assert.ThrowsExactly(Of NotSupportedException)(Function() NameSearcher.Search(index, SearchQuery.Parse(query)), query)
        Next
        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Function() NameSearcher.Search(index, SearchQuery.Parse("spec"), source.Token))
        End Using
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() NameSearcher.Search(Nothing, SearchQuery.Parse("a")))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() NameSearcher.Search(index, Nothing))
    End Sub

End Class
