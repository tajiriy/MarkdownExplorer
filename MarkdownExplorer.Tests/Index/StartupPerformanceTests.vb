Imports System.Diagnostics
Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 起動 → 検索可能の性能テスト（M1-83。01 §7.1 の 2 秒）。Core の分として、合成データ 100 万件のスナップショットを読み込み（検索用の名前プール・
''' 引き当てのハッシュ・フォルダのパスのキャッシュの作り直しを含む。04 §4.5）、索引の置き場所を作って最初の検索を終えるまでを測る。
''' プロセスの起動・設定の読み込み・画面の表示の分を残すため、Core の分の目標は 1.5 秒にする（07 §1 #66）。アプリ全体の値は、ログの
''' 「起動から検索できるまで」で測る。目標で確かめるのは Release のとき。Debug では目標の 5 倍を超えないかだけを見る（M1-82 と同じ）。
''' </summary>
<TestClass>
Public Class StartupPerformanceTests

    ''' <summary>Core の分の目標（ms）。</summary>
    Private Const TargetMilliseconds As Double = 1500

    ''' <summary>測る回数（中央値を取る）。</summary>
    Private Const Runs As Integer = 3

    Public Property TestContext As TestContext

    Private Shared Function IsOptimized() As Boolean
        Return Not GetType(NameIndex).Assembly.GetCustomAttributes(GetType(DebuggableAttribute), False).
            OfType(Of DebuggableAttribute)().Any(Function(attribute) attribute.IsJITOptimizerDisabled)
    End Function

    <TestMethod>
    <TestCategory("Performance")>
    Public Sub SnapshotLoadMeetsTarget()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim path As String = IO.Path.Combine(folder, "index.bin")
            Dim buildWatch As Stopwatch = Stopwatch.StartNew()
            Dim data As SyntheticIndex = SyntheticIndex.Build(1000000)
            Dim entries As Integer = data.Index.Count
            Dim buildMilliseconds As Double = buildWatch.Elapsed.TotalMilliseconds
            Dim writeWatch As Stopwatch = Stopwatch.StartNew()
            IndexSnapshot.Write(data.Index, {New SnapshotRoot(0US, "E:\", "", New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc), TimeSpan.Zero, entries)}, path)
            Dim writeMilliseconds As Double = writeWatch.Elapsed.TotalMilliseconds
            data = Nothing
            GC.Collect()
            GC.WaitForPendingFinalizers()
            Dim optimized As Boolean = IsOptimized()
            Dim limit As Double = If(optimized, TargetMilliseconds, TargetMilliseconds * 5)
            TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture,
                                                "entries {0:N0}, file {1:N1} MB, build {2:N0} ms, write {3:N0} ms, logical processors {4}, optimized {5}, limit {6} ms",
                                                entries, New IO.FileInfo(path).Length / 1048576.0, buildMilliseconds, writeMilliseconds, Environment.ProcessorCount, optimized, limit))
            Dim times As New List(Of Double)()
            For run As Integer = 1 To Runs
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Dim loaded As SnapshotLoadResult = IndexSnapshot.Read(path, New TextNormalizer(True))
                Dim readMilliseconds As Double = watch.Elapsed.TotalMilliseconds
                Assert.AreEqual(SnapshotLoadStatus.Loaded, loaded.Status, loaded.Reason)
                Dim hits As Integer
                Using store As New IndexStore(loaded.Index)
                    hits = store.Read(Function(index As NameIndex) NameSearcher.Search(index, SearchQuery.Parse("spec"), Nothing, CancellationToken.None).TotalCount)
                End Using
                watch.Stop()
                Assert.IsTrue(hits > 0)
                times.Add(watch.Elapsed.TotalMilliseconds)
                TestContext.WriteLine(String.Format(Globalization.CultureInfo.InvariantCulture, "run {0}: read {1:N0} ms, read + first search {2:N0} ms",
                                                    run, readMilliseconds, watch.Elapsed.TotalMilliseconds))
                loaded = Nothing
                GC.Collect()
                GC.WaitForPendingFinalizers()
            Next
            times.Sort()
            Dim median As Double = times(times.Count \ 2)
            Assert.IsTrue(median <= limit, "スナップショットの読み込みから最初の検索まで " & median.ToString("N0", Globalization.CultureInfo.InvariantCulture) &
                          " ms（目標 " & limit.ToString(Globalization.CultureInfo.InvariantCulture) & " ms）")
        Finally
            If IO.Directory.Exists(folder) Then IO.Directory.Delete(folder, True)
        End Try
    End Sub

End Class
