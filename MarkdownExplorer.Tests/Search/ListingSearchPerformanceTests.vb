Imports System.Diagnostics
Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 範囲「このフォルダ直下」で、表示中のフォルダが索引の対象外のときの検索の性能（M4-28。01 §7.1 の名前検索 100ms から描画の分を引いた 70ms を当てる。
''' 名前検索の性能テストと同じ）。1 万項目の一覧から、最初の 1 打（一時の名前索引を作る〔本体の索引の読み取りのロックの中〕+ 検索 + 表示用の行）と、
''' 続けて打ったとき（作った索引を使い回す）の時間の中央値を測る。アプリでその前に行う、本体の索引での検索と範囲の判定（対象外かを調べる）の分は
''' 含まない（画面を含めた測定〔05 §1〕に入る）。目標で確かめるのは Release のとき。Debug では目標の 5 倍までを見る。
''' 測った値は TestContext に出す（<c>.\build.ps1 -Detailed</c>）。
''' </summary>
<TestClass>
Public Class ListingSearchPerformanceTests

    ''' <summary>検索処理の目標（ms）。</summary>
    Private Const TargetMilliseconds As Double = 70

    ''' <summary>測る回数（最初の 1 回は温めとして捨て、残りの中央値を取る）。</summary>
    Private Const Runs As Integer = 7

    ''' <summary>一覧の項目の数（01 §7.1 のフォルダ表示の目標と同じ 1 万項目）。</summary>
    Private Const ItemCount As Integer = 10000

    Private Shared ReadOnly Words As String() = {"project", "spec", "report", "markdown", "readme", "notes", "仕様書", "議事録", "見積", "design", "test", "data"}
    Private Shared ReadOnly Extensions As String() = {".md", ".txt", ".xlsx", ".pdf", ".docx", ".png"}

    Public Property TestContext As TestContext

    ''' <summary>1 万項目（フォルダ 12.5%）の一覧。名前は名前検索の性能テストの合成データと同じ作り。</summary>
    Private Shared Function Listing() As FolderContents
        Dim random As New Random(42)
        Dim modified As New DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc)
        Dim entries As New List(Of FileEntry)(ItemCount)
        For i As Integer = 1 To ItemCount
            Dim name As String = Words(random.Next(Words.Length)) & "_" & Words(random.Next(Words.Length)) & "_" & i.ToString(Globalization.CultureInfo.InvariantCulture)
            If random.Next(8) = 0 Then
                entries.Add(New FileEntry(name, FileAttributes.Directory, 0, modified))
            Else
                entries.Add(New FileEntry(name & Extensions(random.Next(Extensions.Length)), FileAttributes.Normal, 1000 + i, modified.AddMinutes(-i)))
            End If
        Next
        Return New FolderContents("F:\usb\big", entries)
    End Function

    ''' <summary>Core が最適化してビルドされているか（Release）。</summary>
    Private Shared Function IsOptimized() As Boolean
        Return Not GetType(NameIndex).Assembly.GetCustomAttributes(GetType(DebuggableAttribute), False).
            OfType(Of DebuggableAttribute)().Any(Function(attribute) attribute.IsJITOptimizerDisabled)
    End Function

    <TestMethod>
    <TestCategory("Performance")>
    Public Sub ListingSearchMeetsTarget()
        Dim optimized As Boolean = IsOptimized()
        Dim limit As Double = If(optimized, TargetMilliseconds, TargetMilliseconds * 5)
        Dim contents As FolderContents = Listing()
        Dim normalizer As New TextNormalizer(True)
        Dim options As New SearchOptions With {.ScopePath = contents.Path, .ScopeChildrenOnly = True, .Fuzzy = True}
        TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "items {0:N0}, optimized {1}, limit {2} ms", contents.Entries.Count, optimized, limit))
        Dim results As New List(Of String)()
        For Each text As String In {"s", "spec", "仕様書 md"}
            Dim query As SearchQuery = SearchQuery.Parse(text)
            Dim first As New List(Of Double)()
            Dim later As New List(Of Double)()
            Dim hits As Integer = 0
            Dim lastIndex As NameIndex = Nothing
            GC.Collect()
            GC.WaitForPendingFinalizers()
            For run As Integer = 1 To Runs
                ' 最初の 1 打: 一時の名前索引を作り、検索し、表示用の行にする
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Dim index As NameIndex = ListingIndex.Create(contents, normalizer)
                Dim result As NameSearchResult = NameSearcher.Search(index, query, options)
                Dim rows As List(Of SearchResultRow) = SearchResultRows.Create(index, result, query)
                watch.Stop()
                If run > 1 Then first.Add(watch.Elapsed.TotalMilliseconds)
                hits = result.TotalCount
                Assert.IsTrue(rows.Count > 0, text & " の行がない")
                lastIndex = index
                ' 続けて打ったとき: 作った索引を使い回す
                watch.Restart()
                Dim again As NameSearchResult = NameSearcher.Search(lastIndex, query, options)
                SearchResultRows.Create(lastIndex, again, query)
                watch.Stop()
                If run > 1 Then later.Add(watch.Elapsed.TotalMilliseconds)
            Next
            first.Sort()
            later.Sort()
            Dim firstMedian As Double = first(first.Count \ 2)
            Dim laterMedian As Double = later(later.Count \ 2)
            TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "{0,-12} hits {1,6:N0}  first median {2,6:N1} ms  max {3,6:N1} ms  later median {4,6:N1} ms",
                                                text, hits, firstMedian, first(first.Count - 1), laterMedian))
            Assert.IsTrue(hits > 0, text & " が 1 件も一致しない（一覧とクエリが合っていない）")
            If firstMedian > limit Then results.Add(text & "（最初の 1 打）: " & firstMedian.ToString("N1", Globalization.CultureInfo.InvariantCulture) & " ms")
            If laterMedian > limit Then results.Add(text & "（続けて打ったとき）: " & laterMedian.ToString("N1", Globalization.CultureInfo.InvariantCulture) & " ms")
        Next
        Assert.AreEqual(0, results.Count, "目標（" & limit.ToString(Globalization.CultureInfo.InvariantCulture) & " ms）を超えた: " & String.Join("、", results))
    End Sub

End Class
