Imports System.Diagnostics
Imports System.Text.RegularExpressions
Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>検索の上限（M4-306。B-FT-05・B-FT-10・B-FT-14・RF-19）。</summary>
<TestClass>
Public Class SearchLimitsTests

    ''' <summary>同じ語はまとめ、語の数に上限（64）を付ける。捨てた数は DroppedTermCount で分かる。</summary>
    <TestMethod>
    Public Sub ParseMergesSameTermsAndCapsTermCount()
        Dim same As SearchQuery = SearchQuery.Parse("abc abc|abc|def abc|abc|def")
        Assert.AreEqual(2, same.Groups.Count, "同じまとまりと、まとまりの中の同じ語はまとめる")
        Assert.AreEqual(0, same.DroppedTermCount)

        Dim many As String = String.Join(" ", Enumerable.Range(1, SearchQuery.MaxTerms + 10).Select(Function(n) "t" & n.ToString(Globalization.CultureInfo.InvariantCulture)))
        Dim capped As SearchQuery = SearchQuery.Parse(many)
        Assert.AreEqual(SearchQuery.MaxTerms, capped.Terms.Count)
        Assert.AreEqual(10, capped.DroppedTermCount)
    End Sub

    ''' <summary>正規表現の検索には、全体の時間の上限がある（1 回ごとの上限だけでは、件数が多いと足し合わさって長くなる）。</summary>
    <TestMethod>
    Public Sub RegexSearchStopsAtOverallBudget()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, 1US, 0, 0)
        ' 1 件ごとに数十〜数百 ms かかる（打ち切りの 1 秒には届かない）名前を、たくさん
        For n As Integer = 0 To 399
            index.Add(root, New String("a"c, 24) & "!" & n.ToString(Globalization.CultureInfo.InvariantCulture), EntryFlags.None, 1US, 1, 1)
        Next
        Dim options As New SearchOptions With {.RegexBudget = TimeSpan.FromMilliseconds(300), .MaxDegreeOfParallelism = 2}
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Assert.ThrowsExactly(Of RegexMatchTimeoutException)(Sub() NameSearcher.Search(index, SearchQuery.Parse("re:^(a+)+$"), options))
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(4), "時間の上限で止まる（かかった時間: " & watch.Elapsed.TotalSeconds.ToString("F1", Globalization.CultureInfo.InvariantCulture) & " 秒）")
    End Sub

    ''' <summary>ふつうの取り消しは、そのまま取り消しになる（時間切れにしない）。</summary>
    <TestMethod>
    Public Sub RegexSearchStillCancels()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, 1US, 0, 0)
        index.Add(root, "a.md", EntryFlags.None, 1US, 1, 1)
        Using cancel As New CancellationTokenSource()
            cancel.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Sub() NameSearcher.Search(index, SearchQuery.Parse("re:a"), Nothing, cancel.Token))
        End Using
    End Sub

    ''' <summary>深さの表は、木の形が変わっていなければ使い回し、変われば求め直す（RF-19）。</summary>
    <TestMethod>
    Public Sub FolderDepthsAreCachedUntilTreeChanges()
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "D:\docs", EntryFlags.Directory, 1US, 0, 0)
        Dim sub1 As Integer = index.Add(root, "sub", EntryFlags.Directory, 1US, 0, 0)
        Dim first As Byte() = HitRanker.FolderDepthsOf(index, CancellationToken.None)
        Assert.AreSame(first, HitRanker.FolderDepthsOf(index, CancellationToken.None))
        Assert.AreEqual(CByte(1), first(sub1))
        Dim deeper As Integer = index.Add(sub1, "deeper", EntryFlags.Directory, 1US, 0, 0)
        Dim second As Byte() = HitRanker.FolderDepthsOf(index, CancellationToken.None)
        Assert.AreNotSame(first, second)
        Assert.AreEqual(CByte(2), second(deeper))
    End Sub

End Class
