Imports System.Globalization

''' <summary>
''' T2・T3 のスパイク（名前索引）のエントリポイント。
''' 使い方:
'''   T2-NameIndex.exe enum &lt;フォルダ&gt; [スレッド数]     列挙だけを行い、件数と所要時間を出す（M0-09）
'''   T2-NameIndex.exe index &lt;フォルダ&gt; [スレッド数]    名前索引に載せ、メモリの増分などを出す（M0-10）
''' </summary>
Friend Module Program

    Friend Function Main(args As String()) As Integer
        Console.WriteLine("T2-NameIndex / {0} / CLR {1}", If(Environment.Is64BitProcess, "64bit", "32bit"), Environment.Version)

        If args.Length >= 1 AndAlso args(0) = "synth" Then Return RunSynth(args)
        If args.Length >= 1 AndAlso args(0) = "search" Then Return RunSearch(args)
        If args.Length >= 1 AndAlso args(0) = "search-ex" Then Return RunSearchEx(args)

        If args.Length < 2 OrElse (args(0) <> "enum" AndAlso args(0) <> "index" AndAlso args(0) <> "rescan") Then
            Console.WriteLine("使い方: T2-NameIndex.exe enum|index|rescan <フォルダ> [スレッド数（既定 1）]")
            Console.WriteLine("        T2-NameIndex.exe synth [件数] [名前の平均の長さ] [日本語の割合] [階層の深さ] [フォルダの割合]")
            Return 2
        End If

        Dim root As String = args(1)
        Dim threads As Integer = 1
        If args.Length >= 3 Then threads = Integer.Parse(args(2), CultureInfo.InvariantCulture)
        If threads < 1 Then
            Console.WriteLine("スレッド数は 1 以上にしてください。")
            Return 2
        End If

        If args(0) = "index" Then Return RunIndex(root, threads)
        If args(0) = "rescan" Then Return RunRescan(root, threads)
        Return RunEnum(root, threads)
    End Function

    ''' <summary>
    ''' 定常時と再スキャン中のメモリを測る（M0-11）。索引は M0-10 の構造（引き当てのハッシュ + フォルダのパス 案 2）にする。
    ''' 再スキャン中は 20 ms ごとにプライベートバイトとマネージドのメモリを測り、最大値を出す。
    ''' </summary>
    Private Function RunRescan(root As String, threads As Integer) As Integer
        ' 比べるための仕掛け: 環境変数 T2_GROWTH_DIVISOR（既定 1 = 2 倍に伸ばす。8 なら 1/8 ずつ）
        Dim divisor As Integer = 1
        If Integer.TryParse(Environment.GetEnvironmentVariable("T2_GROWTH_DIVISOR"), divisor) AndAlso divisor >= 1 Then NameIndex.GrowthDivisor = divisor
        Console.WriteLine("配列の伸ばし方:           1/{0} ずつ（1 は 2 倍）", NameIndex.GrowthDivisor)
        Dim before As MemorySample = MeasureAfterGc()

        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim builder As New IndexBuilder()
        Dim index As NameIndex = builder.Build(root, threads)
        Dim buildMs As Long = watch.ElapsedMilliseconds
        index.TrimExcess()
        index.BuildLookup()
        index.BuildFolderNormPathPool()
        Dim steady As MemorySample = MeasureAfterGc()
        Dim count As Integer = index.Count
        Dim folderCount As Integer = index.FolderCount()
        Dim averageFolderPath As Double = index.AverageFolderNormPathLength()

        ' 再スキャン中の最大値を測る
        Dim peak As New MemorySample()
        Dim sampling As Boolean = True
        Dim sampler As New Threading.Thread(
            Sub()
                Using current As Process = Process.GetCurrentProcess()
                    While Threading.Volatile.Read(sampling)
                        current.Refresh()
                        peak.PrivateBytes = Math.Max(peak.PrivateBytes, current.PrivateMemorySize64)
                        peak.ManagedBytes = Math.Max(peak.ManagedBytes, GC.GetTotalMemory(False))
                        Threading.Thread.Sleep(20)
                    End While
                End Using
            End Sub) With {.IsBackground = True}
        sampler.Start()

        watch.Restart()
        Dim rescanner As New IndexBuilder()
        Dim result As IndexBuilder.RescanResult = rescanner.Rescan(index, root, threads)
        Dim rescanMs As Long = watch.ElapsedMilliseconds
        Threading.Volatile.Write(sampling, False)
        sampler.Join()
        Dim afterRescan As MemorySample = MeasureAfterGc()

        Console.WriteLine("対象:                     {0}", root)
        Console.WriteLine("件数:                     {0:N0}（フォルダ {1:N0}、列挙できなかったフォルダ {2:N0}）", count, folderCount, builder.ErrorCount)
        Console.WriteLine("名前の平均:               {0:F1} 文字、フォルダのパスの平均 {1:F1} 文字", index.NamePoolLength / CDbl(count), averageFolderPath)
        Console.WriteLine("列挙して索引に載せる時間: {0:N0} ms（{1} スレッド）", buildMs, threads)
        Console.WriteLine("再スキャンの時間:         {0:N0} ms（追加 {1:N0}、更新 {2:N0}、削除 {3:N0}）", rescanMs, result.Added, result.Updated, result.Deleted)
        Console.WriteLine("増分（左: プライベートバイト、右: マネージド）:")
        WriteDelta("  定常時（GC 後）", steady, before, count)
        WriteDelta("  再スキャン中の最大", peak, before, count)
        WriteDelta("  再スキャンの後（GC 後）", afterRescan, before, count)
        GC.KeepAlive(index)
        Return 0
    End Function

    ''' <summary>合成データの指定。コマンドラインの引数から読む（省略したものは既定値）。</summary>
    Friend NotInheritable Class SynthOptions
        Public Count As Integer = 1000000
        ' 既定値は C:\ の実測（M0-11: 名前の平均 24.5 文字、フォルダ 12.5%）に近づける
        Public AverageNameLength As Integer = 24
        Public JapaneseRatio As Double = 0.3
        Public MaxDepth As Integer = 12
        Public FolderRatio As Double = 0.125
        Public Seed As Integer = 12345

        ''' <summary>args(start) から順に、件数・名前の平均の長さ・日本語の割合・階層の深さ・フォルダの割合を読む。</summary>
        Friend Shared Function Parse(args As String(), start As Integer) As SynthOptions
            Dim o As New SynthOptions()
            Dim inv As CultureInfo = CultureInfo.InvariantCulture
            If args.Length > start Then o.Count = Integer.Parse(args(start), inv)
            If args.Length > start + 1 Then o.AverageNameLength = Integer.Parse(args(start + 1), inv)
            If args.Length > start + 2 Then o.JapaneseRatio = Double.Parse(args(start + 2), inv)
            If args.Length > start + 3 Then o.MaxDepth = Integer.Parse(args(start + 3), inv)
            If args.Length > start + 4 Then o.FolderRatio = Double.Parse(args(start + 4), inv)
            Return o
        End Function

        Friend Function Create() As NameIndex
            Return SyntheticIndex.Create(Count, AverageNameLength, JapaneseRatio, MaxDepth, FolderRatio, Seed)
        End Function
    End Class

    ''' <summary>合成データを作り、指定どおりになっているかの統計を出す（M0-12）。</summary>
    Private Function RunSynth(args As String()) As Integer
        Dim options As SynthOptions = SynthOptions.Parse(args, 1)
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim index As NameIndex = options.Create()
        Dim createMs As Long = watch.ElapsedMilliseconds

        Dim folders As Integer = 0
        Dim japanese As Integer = 0
        Dim totalLength As Long = 0
        Dim maxDepth As Integer = 0
        Dim depth As Integer() = New Integer(index.Count - 1) {}
        For i As Integer = 1 To index.Count - 1
            Dim name As String = index.GetName(i)
            totalLength += name.Length
            If index.IsDirectory(i) Then folders += 1
            If name.Any(Function(c) AscW(c) > &H7F) Then japanese += 1
            depth(i) = depth(index.GetParent(i)) + 1
            maxDepth = Math.Max(maxDepth, depth(i))
        Next
        Dim n As Integer = index.Count - 1
        Console.WriteLine("指定: 件数 {0:N0}、名前の平均 {1} 文字、日本語の割合 {2:P0}、階層の深さ {3}、フォルダの割合 {4:P0}、乱数の種 {5}",
                          options.Count, options.AverageNameLength, options.JapaneseRatio, options.MaxDepth, options.FolderRatio, options.Seed)
        Console.WriteLine("結果: 件数 {0:N0}、名前の平均 {1:F1} 文字（重複を避ける番号を含む）、日本語を含む名前 {2:P1}、最大の深さ {3}、フォルダ {4:P1}",
                          index.Count, totalLength / CDbl(n), japanese / CDbl(n), maxDepth, folders / CDbl(n))
        Console.WriteLine("作る時間: {0:N0} ms", createMs)
        Return 0
    End Function

    ''' <summary>
    ''' 合成データで検索の速さを測る（M0-13）。各クエリを 1 回空打ちしてから 5 回測り、最小と中央値を出す。
    ''' 01 §7.1 の「名前検索の応答」のうち、走査の部分（並列）だけを測る（一覧の描画は含まない）。
    ''' </summary>
    Private Function RunSearch(args As String()) As Integer
        Dim options As SynthOptions = SynthOptions.Parse(args, 1)
        Dim index As NameIndex = options.Create()
        index.BuildFolderNormPathPool()
        Dim bench As New SearchBench(index)
        Console.WriteLine("合成データ: {0:N0} 件、名前の平均 {1} 文字、日本語 {2:P0}、深さ {3}、フォルダ {4:P1}。並列度 {5}",
                          index.Count, options.AverageNameLength, options.JapaneseRatio, options.MaxDepth, options.FolderRatio, Environment.ProcessorCount)

        Dim queries As New List(Of Tuple(Of String, String, Func(Of Integer)))()
        For Each text As String In {"s", "sp", "spe", "spec", "markdown", "仕", "仕様", "仕様書", "xyzzy"}
            Dim term As String = NameNormalizer.Normalize(text)
            queries.Add(New Tuple(Of String, String, Func(Of Integer))("部分一致", text, Function() bench.CountSubstring({term})))
        Next
        Dim andTerms As String() = {NameNormalizer.Normalize("project"), NameNormalizer.Normalize("spec")}
        queries.Add(New Tuple(Of String, String, Func(Of Integer))("部分一致（AND）", "project spec", Function() bench.CountSubstring(andTerms)))
        ' 合成データの名前は「語 + _番号」なので、フォルダの境目をまたいで一致させるには番号の末尾や \ を使う
        For Each text As String In {"docs\spec", "project\", "仕様書\議事録", "\spec", "_1\", "_12\仕様"}
            Dim term As String = NameNormalizer.Normalize(text)
            queries.Add(New Tuple(Of String, String, Func(Of Integer))("パスを含む語", text, Function() bench.CountPath(term)))
            queries.Add(New Tuple(Of String, String, Func(Of Integer))("パス（速い版）", text, Function() bench.CountPathFast(term)))
        Next
        For Each text As String In {"*.md", "spec*", "*仕様*.xlsx", "*_12345*", "*-*-*.pdf"}
            Dim pattern As String = NameNormalizer.Normalize(text)
            queries.Add(New Tuple(Of String, String, Func(Of Integer))("ワイルドカード", text, Function() bench.CountWildcard(pattern)))
        Next

        For Each query As Tuple(Of String, String, Func(Of Integer)) In queries
            Measure(query.Item1, query.Item2, query.Item3)
        Next

        ' パスを含む語の速い版が、素朴版と同じ件数になるかを確かめる（M1-66 の根拠のため）
        Dim pathMismatches As Integer = 0
        For Each text As String In {"docs\spec", "project\", "仕様書\議事録", "\spec", "_1\", "_12\仕様", "_1\spec", "c:\", "_3\_"}
            Dim term As String = NameNormalizer.Normalize(text)
            Dim naive As Integer = bench.CountPath(term)
            Dim fast As Integer = bench.CountPathFast(term)
            If naive <> fast Then
                pathMismatches += 1
                Console.WriteLine("不一致: {0}（素朴版 {1:N0}、速い版 {2:N0}）", text, naive, fast)
            End If
        Next
        Console.WriteLine("パスを含む語の速い版と素朴版の比較: 9 クエリ中、不一致 {0}", pathMismatches)
        Return 0
    End Function

    ''' <summary>
    ''' 合成データで、正規表現とあいまい検索の速さを測る（M0-14）。正規表現は、解釈実行と RegexOptions.Compiled の両方で測る。
    ''' </summary>
    Private Function RunSearchEx(args As String()) As Integer
        Dim options As SynthOptions = SynthOptions.Parse(args, 1)
        Dim index As NameIndex = options.Create()
        Dim bench As New SearchBench(index)
        Console.WriteLine("合成データ: {0:N0} 件、名前の平均 {1} 文字、日本語 {2:P0}、深さ {3}、フォルダ {4:P1}。並列度 {5}",
                          index.Count, options.AverageNameLength, options.JapaneseRatio, options.MaxDepth, options.FolderRatio, Environment.ProcessorCount)

        Dim patterns As String() = {"^spec.*\.md$", "\d{5,}", "(仕様|設計).*\.xlsx$", "report[-_]final", "^[a-z]+-[a-z]+_\d+\.pdf$"}
        For Each compiled As Boolean In {False, True}
            For Each pattern As String In patterns
                ' 04 §5: 表示用の名前に IgnoreCase で照合し、タイムアウトを付ける
                Dim regexOptions As Text.RegularExpressions.RegexOptions =
                    Text.RegularExpressions.RegexOptions.IgnoreCase Or Text.RegularExpressions.RegexOptions.CultureInvariant Or
                    If(compiled, Text.RegularExpressions.RegexOptions.Compiled, Text.RegularExpressions.RegexOptions.None)
                Dim regex As New Text.RegularExpressions.Regex(pattern, regexOptions, TimeSpan.FromSeconds(1))
                Measure(If(compiled, "正規表現（Compiled）", "正規表現"), pattern, Function() bench.CountRegex(regex))
            Next
        Next

        ' 正規表現の時間のうち、名前の文字列を作る分
        Measure("比較", "文字列を作るだけ", Function() bench.CountNameStringsOnly())
        ' 必ず含まれる文字列で候補を絞ってから正規表現をかける版（文字列はパターンから手で取り出した）
        Dim prefiltered As New List(Of Tuple(Of String, String()))() From {
            Tuple.Create("^spec.*\.md$", New String() {"spec", ".md"}),
            Tuple.Create("report[-_]final", New String() {"report", "final"}),
            Tuple.Create("^[a-z]+-[a-z]+_\d+\.pdf$", New String() {".pdf"})}
        For Each item As Tuple(Of String, String()) In prefiltered
            Dim regex As New Text.RegularExpressions.Regex(item.Item1,
                Text.RegularExpressions.RegexOptions.IgnoreCase Or Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))
            Dim literals As String() = item.Item2
            Measure("正規表現（絞り込み）", item.Item1, Function() bench.CountRegexWithPrefilter(regex, literals))
        Next

        For Each text As String In {"mdexp", "spcmd", "prjdoc", "rptfin", "仕様議", "xyzqv"}
            Dim term As String = NameNormalizer.Normalize(text)
            Dim best As Integer = 0
            Measure("あいまい", text, Function() bench.CountFuzzy(term, best))
            Console.WriteLine("    （部分一致しなかったものだけが対象。最高点 {0}）", best)
        Next
        Return 0
    End Function

    ''' <summary>1 回空打ちしてから 5 回測り、件数・最小・中央値を出す。</summary>
    Friend Sub Measure(kind As String, text As String, run As Func(Of Integer))
        Dim hits As Integer = run()
        Dim times As New List(Of Double)()
        For i As Integer = 1 To 5
            Dim watch As Stopwatch = Stopwatch.StartNew()
            hits = run()
            times.Add(watch.Elapsed.TotalMilliseconds)
        Next
        times.Sort()
        Console.WriteLine("{0,-14} {1,-16} 一致 {2,9:N0} 件  最小 {3,7:F1} ms  中央値 {4,7:F1} ms", kind, text, hits, times(0), times(2))
    End Sub

    Private Function RunEnum(root As String, threads As Integer) As Integer
        Dim enumerator As New TreeEnumerator()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        enumerator.Run(root, threads)
        watch.Stop()

        Console.WriteLine("対象:         {0}", root)
        Console.WriteLine("スレッド数:   {0}", threads)
        Console.WriteLine("所要時間:     {0:N0} ms", watch.ElapsedMilliseconds)
        Console.WriteLine("ファイル:     {0:N0}", enumerator.Files)
        Console.WriteLine("フォルダ:     {0:N0}（うち再解析ポイントで降りなかったもの {1:N0}）", enumerator.Directories, enumerator.ReparsePoints)
        Console.WriteLine("合計:         {0:N0}", enumerator.Files + enumerator.Directories)
        Console.WriteLine("長いパス:     {0:N0}（{1} 文字以上。最長 {2} 文字）", enumerator.LongPaths, 260, enumerator.MaxPathLength)
        For Each pair As KeyValuePair(Of Integer, Integer) In enumerator.Errors
            Console.WriteLine("列挙できなかったフォルダ: エラー {0} が {1:N0} 件", pair.Key, pair.Value)
        Next
        Return 0
    End Function

    ''' <summary>
    ''' 名前索引に載せて、メモリの増分を測る（M0-10）。01 §7.1 の測り方: プロセスのプライベートバイトを、
    ''' 索引を作る前と後（GC 後）で比べた増分。
    ''' </summary>
    Private Function RunIndex(root As String, threads As Integer) As Integer
        Dim before As MemorySample = MeasureAfterGc()

        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim builder As New IndexBuilder()
        Dim index As NameIndex = builder.Build(root, threads)
        Dim buildMs As Long = watch.ElapsedMilliseconds
        Dim afterBuild As MemorySample = MeasureAfterGc()

        index.TrimExcess()
        Dim afterTrim As MemorySample = MeasureAfterGc()

        watch.Restart()
        index.BuildLookup()
        Dim lookupMs As Long = watch.ElapsedMilliseconds
        Dim afterLookup As MemorySample = MeasureAfterGc()

        ' フォルダのパスのキャッシュ（04 §4.1）は 2 つの持ち方を比べる。
        ' 案 2（検索用のパスだけを 1 本の文字の配列に持つ）を先に作って測り、その上に案 1（表示用・検索用の文字列）を足して測る
        watch.Restart()
        index.BuildFolderNormPathPool()
        Dim folderPoolMs As Long = watch.ElapsedMilliseconds
        Dim afterFolderPool As MemorySample = MeasureAfterGc()

        watch.Restart()
        index.BuildFolderPathCache()
        Dim folderCacheMs As Long = watch.ElapsedMilliseconds
        Dim afterFolderCache As MemorySample = MeasureAfterGc()

        ' 案 2 の内容が案 1 の検索用のパスと一致するかを確かめる
        Dim poolMismatches As Integer = 0
        For i As Integer = 0 To index.Count - 1
            If index.IsDirectory(i) AndAlso index.GetFolderNormPath(i) <> index.GetFolderNormPathString(i) Then poolMismatches += 1
        Next

        watch.Restart()
        index.RebuildNormalizedPool(AddressOf NameNormalizer.Normalize)
        Dim rebuildMs As Long = watch.ElapsedMilliseconds
        Dim afterRebuild As MemorySample = MeasureAfterGc()

        ' 引き当てが正しいかを、一部のエントリで確かめる
        Dim mismatches As Integer = 0
        Dim checkedCount As Integer = 0
        For i As Integer = 1 To index.Count - 1 Step 97
            checkedCount += 1
            If index.Find(index.GetParent(i), index.GetName(i)) <> i Then mismatches += 1
        Next

        Dim count As Integer = index.Count
        Console.WriteLine("対象:                     {0}", root)
        Console.WriteLine("件数:                     {0:N0}（列挙できなかったフォルダ {1:N0}）", count, builder.ErrorCount)
        Console.WriteLine("列挙して索引に載せる時間: {0:N0} ms（{1} スレッド）", buildMs, threads)
        Console.WriteLine("名前プール:               {0:N0} 文字（1 件あたり {1:F1} 文字）", index.NamePoolLength, index.NamePoolLength / count)
        Console.WriteLine("フォルダのパスの平均:     {0:F1} 文字（フォルダ {1:N0} 件）", index.AverageFolderPathLength(), index.FolderCount())
        Console.WriteLine("増分（GC と LOH の圧縮の後。左: プライベートバイト〔01 §7.1 の指標〕、右: 生きているマネージドのメモリ）:")
        WriteDelta("  載せた直後（配列の余りあり）", afterBuild, before, count)
        WriteDelta("  余りを切り詰めた後", afterTrim, before, count)
        WriteDelta("  + 引き当てのハッシュ", afterLookup, before, count)
        WriteDelta("  + フォルダのパス 案 2（検索用だけを 1 本の配列に）", afterFolderPool, before, count)
        WriteDelta("  + フォルダのパス 案 1（表示用・検索用の文字列）", afterFolderCache, before, count)
        WriteDelta("  + 検索用の名前プールを作り直した後", afterRebuild, before, count)
        Console.WriteLine("案 1 だけの増分: {0:F1} MB（プライベートバイト）／ {1:F1} MB（マネージド）",
                          (afterFolderCache.PrivateBytes - afterFolderPool.PrivateBytes) / 1048576.0,
                          (afterFolderCache.ManagedBytes - afterFolderPool.ManagedBytes) / 1048576.0)
        Console.WriteLine("引き当てのハッシュを作る時間:       {0:N0} ms（容量 {1:N0}）", lookupMs, index.LookupCapacity)
        Console.WriteLine("フォルダのパス 案 2 を作る時間:     {0:N0} ms（案 1 との不一致 {1}）", folderPoolMs, poolMismatches)
        Console.WriteLine("フォルダのパス 案 1 を作る時間:     {0:N0} ms", folderCacheMs)
        Console.WriteLine("検索用の名前プールを作り直す時間:   {0:N0} ms", rebuildMs)
        Console.WriteLine("引き当ての確認:           {0:N0} 件中、不一致 {1}", checkedCount, mismatches)
        GC.KeepAlive(index)
        Return 0
    End Function

    Private Structure MemorySample
        Public PrivateBytes As Long
        Public ManagedBytes As Long
    End Structure

    ''' <summary>
    ''' GC の後（大きなオブジェクトのヒープも圧縮する）に、プライベートバイトと生きているマネージドのメモリを測る。
    ''' 配列を作り直した後の古い配列（LOH）がプライベートバイトに残り続けないようにするため。
    ''' </summary>
    Private Function MeasureAfterGc() As MemorySample
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce
        GC.Collect()
        GC.WaitForPendingFinalizers()
        GC.Collect()
        Using current As Process = Process.GetCurrentProcess()
            Return New MemorySample With {.PrivateBytes = current.PrivateMemorySize64, .ManagedBytes = GC.GetTotalMemory(False)}
        End Using
    End Function

    Private Sub WriteDelta(label As String, sample As MemorySample, baseline As MemorySample, count As Integer)
        Dim privateDelta As Long = sample.PrivateBytes - baseline.PrivateBytes
        Dim managedDelta As Long = sample.ManagedBytes - baseline.ManagedBytes
        Console.WriteLine("{0}: {1:F1} MB（100 万件に換算 {2:F0} MB）／ {3:F1} MB（1 件あたり {4:F1} バイト、100 万件に換算 {5:F0} MB）",
                          label, privateDelta / 1048576.0, privateDelta / CDbl(count) * 1000000.0 / 1048576.0,
                          managedDelta / 1048576.0, managedDelta / CDbl(count), managedDelta / CDbl(count) * 1000000.0 / 1048576.0)
    End Sub

End Module
