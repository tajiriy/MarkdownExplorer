Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class HitRankerTests

    Private Shared Function TopPaths(index As NameIndex, query As String, Optional options As SearchOptions = Nothing) As String()
        Return NameSearcher.Search(index, SearchQuery.Parse(query), options).Top.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray()
    End Function

    ''' <summary>
    ''' 並び（02 §3.7 のグループ 2、M1-72）: 一致の質の順、同じ質の中ではパスが浅い順、次に名前順（数を数として比べる）。総数と上限。
    ''' </summary>
    <TestMethod>
    Public Sub RanksByQualityDepthAndName()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim d As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        Dim proj As Integer = index.Add(d, "proj", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(proj, "docs", EntryFlags.Directory, 0US, 0, 0)
        index.Add(proj, "docs2", EntryFlags.Directory, 0US, 0, 0)
        For Each name As String In {"file10.txt", "file2.txt", "File1.txt", "myfile.txt"}
            index.Add(docs, name, EntryFlags.None, 0US, 0, 0)
        Next
        index.Add(d, "file9.txt", EntryFlags.None, 0US, 0, 0)
        Dim nas As Integer = index.Add(-1, "\\nas\share", EntryFlags.Directory, 1US, 0, 0)
        index.Add(nas, "docs", EntryFlags.Directory, 1US, 0, 0)

        CollectionAssert.AreEqual({"\\nas\share\docs", "D:\proj\docs", "D:\proj\docs2"}, TopPaths(index, "docs"),
                                  "完全一致（浅い順）→ 前方一致")
        CollectionAssert.AreEqual({"D:\file9.txt", "D:\proj\docs\File1.txt", "D:\proj\docs\file2.txt", "D:\proj\docs\file10.txt", "D:\proj\docs\myfile.txt"},
                                  TopPaths(index, "file"), "前方一致は浅い順、同じ深さは名前順（file2 は file10 の前）、部分一致は後")

        Dim limited As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("file"), New SearchOptions With {.Limit = 2})
        Assert.AreEqual(5, limited.TotalCount)
        Assert.AreEqual(5, limited.Hits.Count)
        CollectionAssert.AreEqual({"D:\file9.txt", "D:\proj\docs\File1.txt"}, limited.Top.Select(Function(hit) index.GetFullPath(hit.EntryIndex)).ToArray())
        Dim none As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("file"), New SearchOptions With {.Limit = 0})
        Assert.AreEqual(0, none.Top.Count)
        Assert.AreEqual(5, none.TotalCount)
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Function() NameSearcher.Search(index, SearchQuery.Parse("file"), New SearchOptions With {.Limit = -1}))
        Assert.AreEqual(0, NameSearcher.Search(index, SearchQuery.Parse("")).TotalCount)
    End Sub

    ''' <summary>ルートのパスの深さ（ドライブの直下・共有の直下は 0）。サブルートの配下は、サブルートのパスの深さから数える。</summary>
    <TestMethod>
    Public Sub MeasuresDepthFromRootPath()
        Assert.AreEqual(0, HitRanker.RootDepth("D:\"))
        Assert.AreEqual(2, HitRanker.RootDepth("D:\proj\docs"))
        Assert.AreEqual(0, HitRanker.RootDepth("\\srv\share"))
        Assert.AreEqual(2, HitRanker.RootDepth("\\srv\share\x\y"))
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim subRoot As Integer = index.Add(-1, "D:\proj\docs", EntryFlags.Directory, 0US, 0, 0)
        Dim file As Integer = index.Add(subRoot, "a.md", EntryFlags.None, 0US, 0, 0)
        Dim drive As Integer = index.Add(-1, "D:\", EntryFlags.Directory, 1US, 0, 0)
        Dim shallow As Integer = index.Add(drive, "b.md", EntryFlags.None, 1US, 0, 0)
        ' ほかのルートの中にないルートは、登録した場所の深さに左右されず 0 から数える（07 §1 #52）
        Dim documents As Integer = index.Add(-1, "C:\Users\me\Documents", EntryFlags.Directory, 2US, 0, 0)
        Dim inDocuments As Integer = index.Add(documents, "c.md", EntryFlags.None, 2US, 0, 0)
        Dim ranker As New HitRanker(index, CancellationToken.None)
        Assert.AreEqual(3, ranker.DepthOf(file), "D:\ の中のサブルートは、D:\ からの深さ")
        Assert.AreEqual(1, ranker.DepthOf(shallow))
        Assert.AreEqual(2, ranker.DepthOf(subRoot))
        Assert.AreEqual(0, ranker.DepthOf(documents))
        Assert.AreEqual(1, ranker.DepthOf(inDocuments))
        CollectionAssert.AreEqual({"D:\b.md", "C:\Users\me\Documents\c.md", "D:\proj\docs\a.md"}, TopPaths(index, ".md"), "同じ深さは名前順")
        ' 外側のルートを削除済みにすると、内側のルートは 0 から数える
        index.Delete(drive)
        Dim afterDelete As New HitRanker(index, CancellationToken.None)
        Assert.AreEqual(0, afterDelete.DepthOf(subRoot))
        Assert.AreEqual(1, afterDelete.DepthOf(file))
    End Sub

    ''' <summary>ルートのフォルダの名前（07 §1 #47）: ドライブの直下と共有はパス全体、それより下のフォルダをルートにしたものは最後の部分。</summary>
    <TestMethod>
    Public Sub TakesLastComponentAsRootName()
        For Each pair As String() In {({"D:\", "D:\"}), ({"D:\Development", "Development"}), ({"\\nas\share", "\\nas\share"}), ({"\\nas\share\docs", "docs"}),
                                     ({"C:\Users\me\Documents", "Documents"}), ({"\\server", "\\server"}), ({"", ""}), ({"D:", "D:"}),
                                     ({"\\nas\share\", "\\nas\share\"})}
            Dim chars As Char() = ("##" & pair(0)).ToCharArray()
            Dim start As Integer = RootName.NameStart(chars, 2, pair(0).Length)
            Assert.AreEqual(pair(1), New String(chars, start, chars.Length - start), pair(0))
        Next
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim development As Integer = index.Add(-1, "D:\Development", EntryFlags.Directory, 0US, 0, 0)
        Dim nested As Integer = index.Add(development, "development", EntryFlags.Directory, 0US, 0, 0)
        index.Add(-1, "C:\Users\me\Documents", EntryFlags.Directory, 1US, 0, 0)
        Dim results As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("development"))
        CollectionAssert.AreEqual({"D:\Development:Exact", "D:\Development\development:Exact"},
                                  results.Top.Select(Function(hit) index.GetFullPath(hit.EntryIndex) & ":" & hit.Quality.ToString()).ToArray(), "ルートも完全一致")
        CollectionAssert.AreEqual({"D:\Development", "D:\Development\development"}, TopPaths(index, "Dev*"), "ワイルドカードも最後の部分に")
        Assert.AreEqual(0, TopPaths(index, "users").Length, "ルートのパスの途中は名前ではない")
        CollectionAssert.AreEqual({"C:\Users\me\Documents"}, TopPaths(index, "\users\"), "パスを含む語ではフルパスに当てる")
    End Sub

    ''' <summary>上限の件数をヒープで選んだ結果は、全件を並べた先頭と同じ（乱数の木。いろいろな上限）。</summary>
    <TestMethod>
    Public Sub SelectTopMatchesFullSort()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim random As New Random(20261207)
        Dim pieces As String() = {"a", "b", "ab", "x", "1", "10", "2", ".md"}
        Dim folders As New List(Of Integer) From {index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)}
        For i As Integer = 1 To 3000
            Dim name As String = pieces(random.Next(pieces.Length)) & pieces(random.Next(pieces.Length)) & pieces(random.Next(pieces.Length))
            Dim isFolder As Boolean = random.Next(5) = 0
            Dim added As Integer = index.Add(folders(random.Next(folders.Count)), name, If(isFolder, EntryFlags.Directory, EntryFlags.None), 0US, 0, 0)
            If isFolder Then folders.Add(added)
        Next
        Dim result As NameSearchResult = NameSearcher.Search(index, SearchQuery.Parse("a"))
        Assert.IsTrue(result.TotalCount > 1000)
        Dim ranker As New HitRanker(index, CancellationToken.None)
        Dim sorted As New List(Of SearchHit)(result.Hits)
        sorted.Sort(ranker)
        For Each limit As Integer In {1, 7, 100, 1000, result.TotalCount, result.TotalCount + 5}
            Dim top As List(Of SearchHit) = ranker.SelectTop(result.Hits, limit, CancellationToken.None)
            CollectionAssert.AreEqual(sorted.Take(limit).ToArray(), top.ToArray(), limit.ToString(Globalization.CultureInfo.InvariantCulture))
        Next
        CollectionAssert.AreEqual(sorted.Take(1000).ToArray(), result.Top.ToArray(), "検索の結果の上位も同じ")
        ' 並びは全順序（同じ項目でなければ 0 にならず、向きが逆なら符号も逆）
        For i As Integer = 0 To 200
            Dim x As SearchHit = result.Hits(random.Next(result.Hits.Count))
            Dim y As SearchHit = result.Hits(random.Next(result.Hits.Count))
            Assert.AreEqual(Math.Sign(ranker.Compare(x, y)), -Math.Sign(ranker.Compare(y, x)))
            If x.EntryIndex <> y.EntryIndex Then Assert.AreNotEqual(0, ranker.Compare(x, y))
        Next
    End Sub

    ''' <summary>文字の配列どうしの名前の比較は、文字列の比較と同じ並び（M1-72）。</summary>
    <TestMethod>
    Public Sub CharArrayComparisonMatchesStringComparison()
        ' 大文字小文字の表がずれうる文字（ß・ı・İ・ſ・ǅ など）、サロゲートの対、対になっていないサロゲートも入れる
        Dim pair As String = ChrW(&HD83D) & ChrW(&HDE00)
        Dim lone As String = ChrW(&HD800).ToString()
        Dim samples As New List(Of String) From {"", "a", "A", "b", "file2", "file10", "File1", "file02", "file2a", "ä", "Ä", "ab", "aB", "10", "9", "x1y2", "x1y10",
                                                "仕様", "仕様2", "仕様10", "001", "1", "ß", "SS", "ı", "I", "i", "İ", "ſ", "s", "S", "ǆ", "ǅ", "Ǆ", "µ", "Μ",
                                                pair, pair & "a", "a" & lone, lone, "ｱ", "ア"}
        Dim random As New Random(20261208)
        Dim alphabet As String = "aAbB0123９é仕ßıİſsǆǅǄ" & pair & lone
        For i As Integer = 0 To 300
            Dim builder As New Text.StringBuilder()
            For k As Integer = 0 To random.Next(0, 6)
                builder.Append(alphabet(random.Next(alphabet.Length)))
            Next
            samples.Add(builder.ToString())
        Next
        For Each x As String In samples
            For Each y As String In samples.Take(60)
                Dim expected As Integer = Math.Sign(NaturalStringComparer.Instance.Compare(x, y))
                Dim xChars As Char() = ("##" & x & "#").ToCharArray()
                Dim yChars As Char() = ("@" & y).ToCharArray()
                Dim actual As Integer = Math.Sign(NaturalStringComparer.Compare(xChars, 2, x.Length, yChars, 1, y.Length))
                Assert.AreEqual(expected, actual, x & " / " & y)
            Next
        Next
    End Sub

End Class
