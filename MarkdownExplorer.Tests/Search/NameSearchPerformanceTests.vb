Imports System.Diagnostics
Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 名前検索の性能テスト（M1-82。01 §7.1 の「名前検索の応答 100ms」から描画の分を引いた 70ms を、検索処理〔Core〕に当てる）。合成データ 100 万件
''' （フォルダ 12.5%）で、並べる分（利用実績・ピンの写しあり）を含めた <see cref="NameSearcher.Search"/> の時間の中央値を測る。
''' 目標で確かめるのは Release のとき（<c>.\build.ps1 Release</c>）。Debug（最適化なし。Release の約 4 倍かかる）では、大きく遅くなっていないかだけを
''' 見る（目標の 5 倍）。走査と下ごしらえの並列化に頼って目標を満たしているので、論理コアが 8 つ未満の PC では値を出すだけにする
''' （コードに問題がなくても超えうるため）。論理コアの少ない PC の参考として、走査に使うスレッドを 4 つにした値も出す（目標では確かめない）。
''' 測った値は TestContext に出す（<c>vstest.console.exe … /Tests:NameSearchPerformanceTests /logger:"console;verbosity=detailed"</c>）。
''' </summary>
<TestClass>
Public Class NameSearchPerformanceTests

    ''' <summary>検索処理の目標（ms）。</summary>
    Private Const TargetMilliseconds As Double = 70

    ''' <summary>測る回数（最初の 1 回は温めとして捨て、残りの中央値を取る）。</summary>
    Private Const Runs As Integer = 7

    Private Shared _index As NameIndex
    Private Shared _scope As String
    Private Shared _folder As String
    Private Shared _snapshot As QuickAccessSnapshot

    Public Property TestContext As TestContext

    <ClassInitialize>
    Public Shared Sub BuildIndex(context As TestContext)
        Dim data As SyntheticIndex = SyntheticIndex.Build(1000000)
        _index = data.Index
        Dim folders As List(Of Integer) = data.Folders
        Dim files As List(Of Integer) = data.Files
        Dim random As New Random(7)
        ' 範囲: 早く足したフォルダ（ランダムに親を選ぶ木では、配下が多い）
        _scope = _index.GetFullPath(folders(1))
        ' 利用実績 500 件、ピン 50 件（うち 20 件に別名）
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        Dim database As New AppDatabase(IO.Path.Combine(_folder, "app.db"))
        database.Initialize()
        Dim now As New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        Dim usage As New UsageStore(database, clock:=Function() now)
        Dim pins As New PinStore(database, Function() now)
        For i As Integer = 1 To 500
            Dim entry As Integer = files(random.Next(files.Count))
            usage.RecordUse(_index.GetFullPath(entry), False)
        Next
        For i As Integer = 1 To 50
            Dim entry As Integer = folders(random.Next(folders.Count))
            Dim added As Pin = pins.AddPin(_index.GetFullPath(entry), True)
            If i <= 20 Then pins.SetAlias(added.Id, "案件" & i.ToString(Globalization.CultureInfo.InvariantCulture) & " spec")
        Next
        _snapshot = New QuickAccessRanking(usage, pins, Function() now).GetSnapshot()
    End Sub

    <ClassCleanup>
    Public Shared Sub ReleaseIndex()
        _index = Nothing
        _snapshot = Nothing
        If _folder IsNot Nothing AndAlso IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    ''' <summary>Core が最適化してビルドされているか（Release）。</summary>
    Private Shared Function IsOptimized() As Boolean
        Return Not GetType(NameIndex).Assembly.GetCustomAttributes(GetType(DebuggableAttribute), False).
            OfType(Of DebuggableAttribute)().Any(Function(attribute) attribute.IsJITOptimizerDisabled)
    End Function

    ''' <summary>目標で確かめる最少の論理コアの数（これより少なければ、値を出すだけにする）。</summary>
    Private Const MinimumProcessors As Integer = 8

    ''' <summary>
    ''' query を Runs 回検索し、最初の 1 回を除いた中央値（ms）を返す。parallelism は走査に使うスレッドの数の上限（-1 は制限しない）。
    ''' ヒットが minimumHits 件より少なければ失敗にする（合成データとクエリが、06 の完了条件の形〔数十万件ヒットなど〕になっているか）。ヒットの数も返す。
    ''' </summary>
    Private Function Measure(query As String, scope As String, mode As SearchMode, parallelism As Integer, minimumHits As Integer, ByRef hits As Integer,
                             Optional sort As SearchSortColumn = SearchSortColumn.Relevance) As Double
        Dim parsed As SearchQuery = SearchQuery.Parse(query)
        Dim options As New SearchOptions With {.QuickAccess = _snapshot, .ScopePath = scope, .Mode = mode, .MaxDegreeOfParallelism = parallelism, .SortColumn = sort}
        Dim times As New List(Of Double)()
        hits = 0
        GC.Collect()
        GC.WaitForPendingFinalizers()
        For run As Integer = 1 To Runs
            Dim watch As Stopwatch = Stopwatch.StartNew()
            Dim result As NameSearchResult = NameSearcher.Search(_index, parsed, options, CancellationToken.None)
            watch.Stop()
            hits = result.TotalCount
            If run > 1 Then times.Add(watch.Elapsed.TotalMilliseconds)
        Next
        times.Sort()
        Dim median As Double = times(times.Count \ 2)
        TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "{0,-24} {1,-6} {2,-9} {3,-9} hits {4,9:N0}  median {5,6:N1} ms  max {6,6:N1} ms",
                                            query, If(scope Is Nothing, "", "scope"), If(mode = SearchMode.All, "", mode.ToString()),
                                            If(sort = SearchSortColumn.Relevance, "", sort.ToString()), hits, median, times(times.Count - 1)))
        Assert.IsTrue(hits >= minimumHits, query & " のヒットが " & hits.ToString(Globalization.CultureInfo.InvariantCulture) & " 件で、" &
                      minimumHits.ToString(Globalization.CultureInfo.InvariantCulture) & " 件に足りない（合成データとクエリが合っていない）")
        Return median
    End Function

    <TestMethod>
    <TestCategory("Performance")>
    Public Sub NameSearchMeetsTarget()
        Dim optimized As Boolean = IsOptimized()
        Dim limit As Double = If(optimized, TargetMilliseconds, TargetMilliseconds * 5)
        Dim enforced As Boolean = Environment.ProcessorCount >= MinimumProcessors
        TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "entries {0:N0}, logical processors {1}, optimized {2}, limit {3} ms{4}",
                                            _index.Count, Environment.ProcessorCount, optimized, limit, If(enforced, "", "（論理コアが少ないので、値を出すだけ）")))
        Dim results As New List(Of String)()
        Dim hits As Integer
        Dim unscoped As New Dictionary(Of String, Integer)()
        ' 語、範囲、モード、最少のヒット数（06 の完了条件: 数十万件ヒットする名前の語、パスを含む語 2 つ以上、パスのワイルドカード、範囲あり）
        For Each item As Tuple(Of String, String, SearchMode, Integer) In {
            Tuple.Create("s", CType(Nothing, String), SearchMode.All, 200000),
            Tuple.Create("spec", CType(Nothing, String), SearchMode.All, 100000),
            Tuple.Create("spec 1 md", CType(Nothing, String), SearchMode.All, 1),
            Tuple.Create("\spec \data", CType(Nothing, String), SearchMode.All, 100000),
            Tuple.Create("\spec \data \notes", CType(Nothing, String), SearchMode.All, 100000),
            Tuple.Create("\spec*\*.md", CType(Nothing, String), SearchMode.All, 1000),
            Tuple.Create("*.md", CType(Nothing, String), SearchMode.All, 100000),
            Tuple.Create("report ext:md;txt", CType(Nothing, String), SearchMode.All, 1),
            Tuple.Create("notes !test", CType(Nothing, String), SearchMode.All, 1),
            Tuple.Create("案件", CType(Nothing, String), SearchMode.All, 1),
            Tuple.Create("s", _scope, SearchMode.All, 100000),
            Tuple.Create("\spec \data", _scope, SearchMode.All, 100000),
            Tuple.Create("spec", CType(Nothing, String), SearchMode.Markdown, 1)}
            Dim median As Double = Measure(item.Item1, item.Item2, item.Item3, -1, item.Item4, hits)
            If item.Item2 Is Nothing AndAlso item.Item3 = SearchMode.All Then
                unscoped(item.Item1) = hits
            ElseIf item.Item2 IsNot Nothing Then
                Assert.IsTrue(hits < unscoped(item.Item1), item.Item1 & " で、範囲ありのヒットが範囲なしより少ない（範囲で絞っている）")
            End If
            If median > limit Then results.Add(item.Item1 & If(item.Item2 Is Nothing, "", "（範囲あり）") & ": " & median.ToString("N1", Globalization.CultureInfo.InvariantCulture) & " ms")
        Next
        ' 列の順の並べ替え（M1-85a）。すべての一致から、その列の順で上位を選ぶ
        For Each item As Tuple(Of String, SearchSortColumn) In {
            Tuple.Create("s", SearchSortColumn.Name),
            Tuple.Create("s", SearchSortColumn.Modified),
            Tuple.Create("spec", SearchSortColumn.Location),
            Tuple.Create("\spec \data", SearchSortColumn.Location),
            Tuple.Create("\spec \data", SearchSortColumn.Size)}
            Dim median As Double = Measure(item.Item1, Nothing, SearchMode.All, -1, 1, hits, item.Item2)
            If median > limit Then results.Add(item.Item1 & "（" & item.Item2.ToString() & " の順）: " & median.ToString("N1", Globalization.CultureInfo.InvariantCulture) & " ms")
        Next
        ' 参考: 数十万件ヒットする語を場所の順に並べると重い（長いパスどうしを比べる。07 §1 #74）。目標では確かめない
        TestContext.WriteLine("--- 場所の順（参考）")
        Measure("s", Nothing, SearchMode.All, -1, 1, hits, SearchSortColumn.Location)
        ' 参考: 走査に使うスレッドを 4 つにしたとき（論理コアの少ない PC の目安。目標では確かめない）
        TestContext.WriteLine("--- MaxDegreeOfParallelism 4（参考）")
        For Each query As String In {"s", "\spec \data", "\spec \data \notes", "\spec*\*.md", "notes !test"}
            Measure(query, Nothing, SearchMode.All, 4, 1, hits)
        Next
        If Not enforced Then Return
        Assert.AreEqual(0, results.Count, "目標（" & limit.ToString(Globalization.CultureInfo.InvariantCulture) & " ms）を超えた: " & String.Join("、", results))
    End Sub

End Class
