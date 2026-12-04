Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 本文検索の性能（01 §7.1、06 の M3-10）。合成の Markdown 1 万件（平均 8KB。技術検証 T4 と同じ作り方）を一時フォルダの fulltext.db に取り込み、Core の
''' 本文検索（<see cref="FullTextSearch.Run"/>: 本文索引を読み、名前索引のロックの中で並べて上位 1,000 件を行にする）の時間を測る。目標の 7 割（3 文字以上の語を
''' 含む検索 140 ms、1〜2 文字の語だけ 700 ms）で確かめる（画面を含めた確認は M3-08）。かなの同一視は ON（既定）、利用実績・ピンの写しあり。
''' 目標で確かめるのは Release のとき（<c>.\build.ps1 Release</c>）。Debug では目標の 5 倍までしか見ない（04 §13）。-Detailed で値が出る。
''' </summary>
<TestClass>
Public Class FullTextSearchPerformanceTests

    Public Property TestContext As TestContext

    Private Const DocumentCount As Integer = 10000
    Private Const AverageBytes As Integer = 8192
    Private Const RootId As UShort = 1US
    Private Const RootPath As String = "D:\perf"

    ''' <summary>3 文字以上の語を含む検索の上限（目標 200 ms の 7 割）と、1〜2 文字の語だけの検索の上限（目標 1 秒の 7 割）。</summary>
    Private Const MatchLimit As Double = 140
    Private Const ShortLimit As Double = 700

    Private Shared ReadOnly JapaneseWords As String() = {
        "仕様書", "設計", "議事録", "報告書", "見積", "請求書", "契約", "資料", "企画", "提案", "打ち合わせ", "スケジュール",
        "テスト", "リリース", "マニュアル", "手順", "一覧", "まとめ", "メモ", "下書き", "ファイル", "フォルダ", "画像", "写真",
        "バックアップ", "検索", "索引", "プレビュー", "ビューワ", "確認", "対応", "修正", "追加", "削除", "変更", "問題",
        "課題", "方針", "目的", "背景", "結果", "考察", "次回", "担当", "期限", "予定", "実績", "品質", "性能", "安全"}
    Private Shared ReadOnly Particles As String() = {"の", "を", "に", "は", "が", "で", "と", "も", "から", "まで"}
    Private Shared ReadOnly Endings As String() = {"する。", "した。", "します。", "しました。", "である。", "を確認する。", "を検討する。", "が必要。"}
    Private Shared ReadOnly EnglishWords As String() = {
        "the", "index", "search", "markdown", "preview", "viewer", "file", "folder", "design", "spec", "report", "meeting",
        "review", "release", "build", "test", "data", "user", "query", "result", "performance", "memory", "network", "update"}
    Private Const Hiragana As String = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわん"
    Private Const Katakana As String = "アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワン"

    Private Shared Function IsOptimized() As Boolean
        Return Not GetType(FullTextSearch).Assembly.GetCustomAttributes(GetType(DebuggableAttribute), False).
            OfType(Of DebuggableAttribute)().Any(Function(attribute) attribute.IsJITOptimizerDisabled)
    End Function

    ''' <summary>合成の Markdown を 1 つ作る（乱数の種を固定するので、同じ番号なら同じ文書）。</summary>
    Private Shared Function NewDocument(random As Random, number As Integer) As String
        Dim target As Integer = Math.Max(200, AverageBytes + random.Next(-AverageBytes \ 2, AverageBytes \ 2 + 1))
        Dim builder As New StringBuilder()
        builder.Append("# ").Append(JapaneseWords(random.Next(JapaneseWords.Length))).Append(" "c).Append(number).Append(vbLf).Append(vbLf)
        Dim bytes As Integer = Encoding.UTF8.GetByteCount(builder.ToString())
        While bytes < target
            Dim start As Integer = builder.Length
            Dim kind As Integer = random.Next(10)
            If kind < 6 Then
                For sentence As Integer = 1 To 4
                    For word As Integer = 1 To 4
                        If random.Next(4) = 0 Then
                            Dim letters As String = If(random.Next(2) = 0, Hiragana, Katakana)
                            For c As Integer = 1 To 2 + random.Next(3)
                                builder.Append(letters(random.Next(letters.Length)))
                            Next
                        Else
                            builder.Append(JapaneseWords(random.Next(JapaneseWords.Length)))
                        End If
                        builder.Append(Particles(random.Next(Particles.Length)))
                    Next
                    builder.Append(Endings(random.Next(Endings.Length)))
                Next
                builder.Append(vbLf).Append(vbLf)
            ElseIf kind < 8 Then
                For word As Integer = 1 To 20
                    If random.Next(3) = 0 Then
                        For c As Integer = 1 To 3 + random.Next(5)
                            builder.Append(ChrW(AscW("a"c) + random.Next(26)))
                        Next
                    Else
                        builder.Append(EnglishWords(random.Next(EnglishWords.Length)))
                    End If
                    builder.Append(" "c)
                Next
                builder.Append(vbLf).Append(vbLf)
            ElseIf kind = 8 Then
                builder.Append("## ").Append(JapaneseWords(random.Next(JapaneseWords.Length))).Append(vbLf).Append(vbLf)
            Else
                For item As Integer = 1 To 3
                    builder.Append("- ").Append(JapaneseWords(random.Next(JapaneseWords.Length))).Append(Particles(random.Next(Particles.Length))).
                        Append(JapaneseWords(random.Next(JapaneseWords.Length))).Append(vbLf)
                Next
                builder.Append(vbLf)
            End If
            bytes += Encoding.UTF8.GetByteCount(builder.ToString(start, builder.Length - start))
        End While
        Return builder.ToString()
    End Function

    Private Shared Function PathOf(number As Integer) As String
        Return String.Format(Globalization.CultureInfo.InvariantCulture, "{0}\d{1:D2}\doc{2:D5}.md", RootPath, number Mod 100, number)
    End Function

    ''' <summary>1 万件を本文索引に取り込み（500 件ずつ 1 トランザクション）、同じ文書の名前索引を作る。</summary>
    Private Shared Function Prepare(database As FullTextDatabase) As NameIndex
        Dim random As New Random(17)
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, RootPath, EntryFlags.Directory, RootId, 0, 0)
        Dim folders As New List(Of Integer)()
        For folder As Integer = 0 To 99
            folders.Add(index.Add(root, "d" & folder.ToString("D2", Globalization.CultureInfo.InvariantCulture), EntryFlags.Directory, RootId, 0, 0))
        Next
        Dim batch As New List(Of FullTextContent)()
        Using connection As SqliteConnection = database.OpenConnection()
            For number As Integer = 1 To DocumentCount
                Dim body As String = NewDocument(random, number)
                Dim path As String = PathOf(number)
                Dim name As String = IO.Path.GetFileName(path)
                Dim heading As String = body.Substring(2, body.IndexOf(vbLf, StringComparison.Ordinal) - 2)
                batch.Add(New FullTextContent(path, body.Length, number, "UTF-8", name & " " & heading, body))
                index.Add(folders(number Mod 100), name, EntryFlags.None, RootId, body.Length, number)
                If batch.Count = 500 Then
                    FullTextIngester.Write(connection, batch, Nothing, 0)
                    batch.Clear()
                End If
            Next
            If batch.Count > 0 Then FullTextIngester.Write(connection, batch, Nothing, 0)
        End Using
        Return index
    End Function

    ''' <summary>利用実績・ピンの写し（300 件。グループ 1 の判定と並べ替えの分も測る）。</summary>
    Private Shared Function Snapshot() As QuickAccessSnapshot
        Dim entries As New Dictionary(Of String, QuickAccessEntry)(StringComparer.Ordinal)
        For i As Integer = 1 To 300
            Dim path As String = PathOf(i * 31)
            Dim entry As New QuickAccessEntry(AppDatabase.PathKey(path), path, 0.3 + (i Mod 10) * 0.5, i Mod 7 = 0, Nothing)
            entries(entry.PathKey) = entry
        Next
        Return New QuickAccessSnapshot(1, entries)
    End Function

    <TestMethod>
    <TestCategory("Performance")>
    Public Sub FullTextSearchMeetsTarget()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Dim database As New FullTextDatabase(IO.Path.Combine(folder, "fulltext.db"))
        Try
            database.OpenOrRecreate()
            Dim preparing As Stopwatch = Stopwatch.StartNew()
            Dim index As NameIndex = Prepare(database)
            TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "prepared {0:N0} documents in {1:N0} ms", DocumentCount, preparing.ElapsedMilliseconds))
            Dim optimized As Boolean = IsOptimized()
            Dim factor As Double = If(optimized, 1, 5)
            Dim quickAccess As QuickAccessSnapshot = Snapshot()
            Dim failures As New List(Of String)()
            Dim totals As New Dictionary(Of String, Integer)()
            Using store As New IndexStore(index)
                ' 読む接続を手放した直後（起動して最初の検索・接続を作り直した後）の時間も出す（接続を開き、メモリマップを作る分が入る。目標の判定には使わない）
                database.ReleaseReadConnections()
                Dim cold As Stopwatch = Stopwatch.StartNew()
                FullTextSearch.Run(database, store, New FullTextSearchRequest(FullTextQuery.Parse("仕様", True)) With {.QuickAccess = quickAccess}, CancellationToken.None)
                TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "first search after releasing read connections（仕様） {0:N1} ms", cold.Elapsed.TotalMilliseconds))
                Dim cases As New List(Of Tuple(Of String, SearchSortColumn, Double)) From {
                    Tuple.Create("仕様書", SearchSortColumn.Relevance, MatchLimit),
                    Tuple.Create("スケジュール", SearchSortColumn.Relevance, MatchLimit),
                    Tuple.Create("markdown performance", SearchSortColumn.Relevance, MatchLimit),
                    Tuple.Create("仕様書 !議事録", SearchSortColumn.Relevance, MatchLimit),
                    Tuple.Create("仕様 スケジュール", SearchSortColumn.Relevance, MatchLimit),
                    Tuple.Create("かきく 仕様", SearchSortColumn.Relevance, MatchLimit),
                    Tuple.Create("仕様書", SearchSortColumn.Location, MatchLimit),
                    Tuple.Create("仕様書", SearchSortColumn.Modified, MatchLimit),
                    Tuple.Create("仕様", SearchSortColumn.Relevance, ShortLimit),
                    Tuple.Create("ぬね", SearchSortColumn.Relevance, ShortLimit),
                    Tuple.Create("仕様 メモ", SearchSortColumn.Relevance, ShortLimit)}
                For Each item As Tuple(Of String, SearchSortColumn, Double) In cases
                    Dim request As New FullTextSearchRequest(FullTextQuery.Parse(item.Item1, True)) With {
                        .SortColumn = item.Item2, .QuickAccess = quickAccess, .UnavailableRoots = New HashSet(Of UShort)()}
                    Dim first As Stopwatch = Stopwatch.StartNew()
                    Dim result As FullTextSearchResult = FullTextSearch.Run(database, store, request, CancellationToken.None)
                    Dim firstMilliseconds As Double = first.Elapsed.TotalMilliseconds
                    Dim times As New List(Of Double)()
                    For run As Integer = 1 To 5
                        Dim watch As Stopwatch = Stopwatch.StartNew()
                        result = FullTextSearch.Run(database, store, request, CancellationToken.None)
                        times.Add(watch.Elapsed.TotalMilliseconds)
                    Next
                    times.Sort()
                    Dim median As Double = times(2)
                    Dim limit As Double = item.Item3 * factor
                    Dim label As String = item.Item1 & If(item.Item2 = SearchSortColumn.Relevance, "", "（" & item.Item2.ToString() & " の順）")
                    TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "{0,-28} hits {1,7:N0}  rows {2,5:N0}  first {3,7:N1} ms  median {4,7:N1} ms  max {5,7:N1} ms  limit {6} ms",
                                                        label, result.TotalCount, result.Rows.Count, firstMilliseconds, median, times(4), limit))
                    ' 速くても結果が違えば意味がないので、件数も確かめる（合成データは乱数の種を固定しているので、どの語も一致がある）
                    Assert.IsTrue(result.TotalCount > 0, "一致がない: " & label)
                    Assert.AreEqual(Math.Min(result.TotalCount, 1000), result.Rows.Count, "すべての文書が名前索引にあるので、行は上位 1,000 件まで: " & label)
                    totals(label) = result.TotalCount
                    If median > limit Then failures.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "{0}: {1:N1} ms（上限 {2} ms）", label, median, limit))
                Next
            End Using
            Assert.IsTrue(totals("仕様書 !議事録") < totals("仕様書"), "除外が効く")
            Assert.IsTrue(totals("かきく 仕様") < totals("仕様"), "3 文字以上の語で絞る")
            Assert.AreEqual(0, failures.Count, "目標を超えた: " & String.Join("、", failures))
        Finally
            database.ReleaseReadConnections()
            If IO.Directory.Exists(folder) Then IO.Directory.Delete(folder, True)
        End Try
    End Sub

End Class
