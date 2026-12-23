Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

''' <summary>
''' 診断用のコマンド（隠しのコマンドラインオプション。04 §13、M1-83b）: 合成データの名前索引のメモリを、定常時と再スキャン中で測る。
''' <c>MarkdownExplorer.exe --diag-memory c|folders [--count &lt;件数&gt;] [--max-depth &lt;深さ&gt;] [--snapshot-out &lt;ファイル&gt;] [--out &lt;結果のファイル。新規作成だけ&gt;]</c>
''' <c>MarkdownExplorer.exe --diag-memory load --snapshot &lt;ファイル&gt; [--out &lt;結果のファイル&gt;]</c>
''' - c は C:\ に近い構成（フォルダ 12.5%、名前の平均約 24.5 文字、フォルダのパスの平均約 113 文字）、folders はフォルダの多い構成（フォルダ 29%、
'''   名前の平均約 21 文字、フォルダのパスの平均約 116 文字）。どちらも技術検証 T2 の実際のドライブ（C:\・D:\）に合わせる。
''' - load は、--snapshot-out で保存したスナップショットを読み込んだ前後の増分を測る（01 §7.1 の「索引の読み込み前と後」。ふだんの起動の経路）。
'''   スキャンしたプロセスとは別のプロセスで測る。
''' - 本体と同じスキャンの流れ（<see cref="ScanCoordinator"/>・<see cref="RootScanner"/>・<see cref="IndexStore"/>）で、合成の木（<see cref="SyntheticTree"/>）を
'''   初回スキャンし、変化のない再スキャンと、大きな変化（3 万件の削除と 3 万件の追加。件数が少なければ件数の 1/30）のある再スキャンを続けて行い、
'''   最後にスナップショットを保存する（本体はスキャンの後に保存する。04 §4.5）。並列度は本体の SSD と同じ 3（ルートは 1 つなので、スキャンは 1 スレッド）。
'''   変更監視・利用実績・ピンの写しは含めない（索引の件数によらず小さい）。
''' - 測るのはプロセスのプライベートバイト（01 §7.1）。始める前（合成の木を作った後、GC 後）からの増分を、定常時（GC 後）と、スキャン中の最大
'''   （10 ms ごとに見る）で出す。本体と同じく、各スキャンの後と読み込みの後に LOH を 1 回圧縮してから定常時を測り、圧縮で止めた時間も出す
'''   （<see cref="HeapCompaction"/>。保存の後は圧縮しない。04 §4.1、07 §4 の 3、M4-188）。
''' - スナップショットは一時フォルダに書いて消す。ほかには結果のファイルだけを書く。別のプロセスで測るので、ほかの処理のメモリが混ざらない
'''   （単体テストから起動する）。合成の木を作ったときの一時的な配列の分は、GC 後も確保済みの領域として始める前の値に入り、増分は数 MB 少なめに出うる。
''' </summary>
Friend NotInheritable Class MemoryDiagnostics

    ''' <summary>このコマンドを表す引数。</summary>
    Friend Const MemoryArgument As String = "--diag-memory"

    ''' <summary>--count の上限（際限のない大きさで、メモリを使い切らないように。S-20）。性能目標の 100 万件の 5 倍。</summary>
    Friend Const MaxCount As Integer = 5000000

    ''' <summary>大きな変化の再スキャンで、消す・足すファイルの数。</summary>
    Friend Const ChangedFiles As Integer = 30000

    Private Sub New()
    End Sub

    ''' <summary>引数に <see cref="MemoryArgument"/> があれば測って True を返す（呼び出し側は起動をやめる）。なければ何もせず False。</summary>
    Public Shared Function TryRun(args As IReadOnlyList(Of String)) As Boolean
        ' 先頭の引数のときだけ受ける（S-20）
        If args.Count = 0 OrElse Not String.Equals(args(0), MemoryArgument, StringComparison.OrdinalIgnoreCase) Then Return False
        Dim position As Integer = 0
        Dim output As String = ValueOf(args, "--out")
        Dim fallback As String = Path.Combine(Path.GetTempPath(), "mdexplorer-diag-memory.txt")
        If output Is Nothing Then output = fallback
        Dim lines As New List(Of String)()
        Try
            Dim layout As String = If(position + 1 < args.Count, args(position + 1), "")
            Dim countText As String = ValueOf(args, "--count")
            Dim count As Integer = 1000000
            If output <> fallback AndAlso File.Exists(Path.GetFullPath(output)) Then
                ' 結果は新規作成だけ（S-20）。測る前に断る
                lines.Add("エラー: 結果のファイルがすでにあります（上書きしません）: " & output)
                output = fallback
            ElseIf ValueOf(args, "--snapshot-out") IsNot Nothing AndAlso File.Exists(Path.GetFullPath(ValueOf(args, "--snapshot-out"))) Then
                lines.Add("エラー: スナップショットのファイルがすでにあります（上書きしません）: " & ValueOf(args, "--snapshot-out"))
            ElseIf countText IsNot Nothing AndAlso Not Integer.TryParse(countText, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, count) Then
                lines.Add("エラー: 件数が数ではありません: " & countText)
            ElseIf count > MaxCount Then
                lines.Add("エラー: 件数が大きすぎます（上限 " & MaxCount.ToString(Globalization.CultureInfo.InvariantCulture) & "）: " & countText)
            ElseIf layout = "load" Then
                Dim snapshot As String = ValueOf(args, "--snapshot")
                If snapshot Is Nothing Then
                    lines.Add("エラー: 読み込むスナップショットを指定してください（--snapshot <ファイル>）")
                Else
                    MeasureLoad(snapshot, lines)
                End If
            ElseIf layout <> "c" AndAlso layout <> "folders" Then
                lines.Add("エラー: 構成を指定してください（" & MemoryArgument & " c|folders|load）")
            Else
                Dim depthText As String = ValueOf(args, "--max-depth")
                Dim depth As Double = 0
                If depthText IsNot Nothing AndAlso Not Double.TryParse(depthText, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, depth) Then
                    lines.Add("エラー: 深さが数ではありません: " & depthText)
                Else
                    Measure(layout, Math.Max(1000, count), If(depthText Is Nothing, Nothing, CType(depth, Double?)), ValueOf(args, "--snapshot-out"), lines)
                End If
            End If
        Catch ex As Exception
            ' 診断用なので、どんな失敗も結果のファイルに書いて終わる（測り終えた行は残す）
            lines.Add("エラー: " & ex.ToString())
        End Try
        Try
            ScanDiagnostics.WriteNew(output, lines)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            ' 指定の場所に書けなければ（すでにあるときを含む）、既定の場所に書く
            lines.Add("エラー: 結果を " & output & " に書けなかった（すでにファイルがある場合を含む）: " & ex.Message)
            File.WriteAllLines(fallback, lines, New Text.UTF8Encoding(False))
        End Try
        Return True
    End Function

    Private Shared Function IndexOfArgument(args As IReadOnlyList(Of String), name As String) As Integer
        For i As Integer = 0 To args.Count - 1
            If String.Equals(args(i), name, StringComparison.OrdinalIgnoreCase) Then Return i
        Next
        Return -1
    End Function

    Private Shared Function ValueOf(args As IReadOnlyList(Of String), name As String) As String
        Dim position As Integer = IndexOfArgument(args, name)
        Return If(position >= 0 AndAlso position + 1 < args.Count, args(position + 1), Nothing)
    End Function

    ''' <summary>
    ''' 構成ごとのフォルダの深さの上限（フォルダのパスの平均を、T2 の C:\ の 113.0 文字・D:\ の 116.3 文字に合わせる。spikes/T2-NameIndex/RESULTS.md）。
    ''' 端数は、その割合の項目で上限を 1 つ深くする（<see cref="SyntheticTree"/>）。
    ''' </summary>
    Friend Const DriveMaxDepth As Double = 5.75
    Friend Const FolderHeavyMaxDepth As Double = 6.75

    Private Shared Sub Measure(layout As String, count As Integer, maxDepth As Double?, snapshotOut As String, lines As List(Of String))
        Dim folders As Boolean = layout = "folders"
        Dim depth As Double = If(maxDepth, If(folders, FolderHeavyMaxDepth, DriveMaxDepth))
        Dim tree As New SyntheticTree(count, If(folders, 0.29, 0.125), shortNames:=folders, maxDepth:=depth)
        Dim baseline As Long = CollectAndRead()
        Dim managedBaseline As Long = GC.GetTotalMemory(True)
        lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "構成: {0}（{1:N0} 件、フォルダ {2:N0}、深さの上限 {3:N2}）、始める前のプライベートバイト {4:N1} MB",
                                layout, count, tree.FolderCount, depth, baseline / 1048576.0))
        Using store As New IndexStore(New NameIndex(New TextNormalizer(True)))
            Dim coordinator As New ScanCoordinator(New RootScanner(tree, RuleSet.Compile(New ExclusionRule() {})), store, parallelismOf:=Function(volume) 3)
            Dim root As IndexRoot = IndexRoot.Create(SyntheticTree.RootFolder, RootKind.Drive)
            Dim entries As Integer = 0
            Dim perMillion As Func(Of Long, Double) = Function(bytes) bytes / 1048576.0 * 1000000.0 / Math.Max(1, entries)
            Dim report As Action(Of String, Long, Long, Double?) =
                Sub(label, highest, settled, paused)
                    lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture,
                                            "{0}: 最大 {1:N1} MB（100 万件あたり {2:N1} MB）、GC 後 {3:N1} MB（100 万件あたり {4:N1} MB）、マネージド {5:N1} MB{6}",
                                            label, (highest - baseline) / 1048576.0, perMillion(highest - baseline), (settled - baseline) / 1048576.0, perMillion(settled - baseline),
                                            (GC.GetTotalMemory(True) - managedBaseline) / 1048576.0, PauseText(paused)))
                End Sub
            ' 初回スキャン（本体と同じく、終えたら LOH を 1 回圧縮する）
            Dim peak As Long = RunWithSampling(Sub() Check(coordinator.Run({New ScanJob(root, SyntheticTree.RootFolder, 0US, rescan:=False)}, CancellationToken.None)))
            entries = store.Read(Function(index As NameIndex) index.Count)
            Dim pause As Double = Compact()
            Dim steady As Long = CollectAndRead()
            Dim averagePath As Double = store.Read(Function(index As NameIndex) AverageFolderPathLength(index))
            lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "索引: {0:N0} 件、フォルダのパスの平均 {1:N1} 文字", entries, averagePath))
            report("初回スキャン（定常は GC 後）", peak, steady, pause)
            ' 変化のない再スキャン
            peak = RunWithSampling(Sub() Check(coordinator.Run({New ScanJob(root, SyntheticTree.RootFolder, 0US, rescan:=True)}, CancellationToken.None)))
            pause = Compact()
            report("再スキャン（変化なし）", peak, CollectAndRead(), pause)
            ' 大きな変化のある再スキャン
            Dim changed As Integer = Math.Min(ChangedFiles, count \ 30)
            tree.RemoveFiles(changed)
            tree.AddFiles(changed)
            peak = RunWithSampling(Sub() Check(coordinator.Run({New ScanJob(root, SyntheticTree.RootFolder, 0US, rescan:=True)}, CancellationToken.None)))
            entries = store.Read(Function(index As NameIndex) index.Count - index.DeletedCount)
            pause = Compact()
            report(String.Format(Globalization.CultureInfo.InvariantCulture, "再スキャン（{0:N0} 件の削除と {0:N0} 件の追加）", changed), peak, CollectAndRead(), pause)
            ' スナップショットの保存（--snapshot-out がなければ、一時フォルダに書いて消す）
            Dim work As String = Path.Combine(Path.GetTempPath(), "mdexplorer-diag-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(work)
            Try
                Dim snapshot As String = If(snapshotOut, Path.Combine(work, "index.bin"))
                Dim roots As SnapshotRoot() = {New SnapshotRoot(0US, SyntheticTree.RootFolder, "", DateTime.UtcNow, TimeSpan.Zero, entries)}
                peak = RunWithSampling(Sub() store.Read(Function(index As NameIndex) As Boolean
                                                            IndexSnapshot.Write(index, roots, snapshot)
                                                            Return True
                                                        End Function))
                ' 本体は保存の後には圧縮しない
                report("スナップショットの保存", peak, CollectAndRead(), Nothing)
                ' 名前の平均の長さ（測り終えてから数える。数えるときの文字列のゴミを、始める前の値に混ぜない）
                lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "合成の木: 名前の平均 {0:N1} 文字", tree.AverageNameLength()))
            Finally
                Try
                    Directory.Delete(work, True)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    lines.Add("警告: 一時フォルダを消せなかった: " & work & "（" & ex.Message & "）")
                End Try
            End Try
        End Using
        GC.KeepAlive(tree)
    End Sub

    ''' <summary>保存したスナップショットを読み込み（検索用の名前プールなどの作り直しを含む。04 §4.5）、その前後の増分を測る。</summary>
    Private Shared Sub MeasureLoad(snapshot As String, lines As List(Of String))
        Dim baseline As Long = CollectAndRead()
        Dim managedBaseline As Long = GC.GetTotalMemory(True)
        lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "構成: load（{0}）、始める前のプライベートバイト {1:N1} MB", snapshot, baseline / 1048576.0))
        Dim loaded As SnapshotLoadResult = Nothing
        Dim store As IndexStore = Nothing
        Try
            Dim peak As Long = RunWithSampling(
                Sub()
                    loaded = IndexSnapshot.Read(snapshot, New TextNormalizer(True))
                    If loaded.Status <> SnapshotLoadStatus.Loaded Then Throw New InvalidOperationException("スナップショットを読めなかった: " & loaded.Status.ToString() & " " & loaded.Reason, loaded.Exception)
                    store = New IndexStore(loaded.Index)
                End Sub)
            ' 本体と同じく、読み込んだら LOH を 1 回圧縮する
            Dim pause As Double = Compact()
            Dim steady As Long = CollectAndRead()
            Dim managed As Long = GC.GetTotalMemory(True) - managedBaseline
            Dim entries As Integer = loaded.Index.Count
            lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "索引: {0:N0} 件", entries))
            lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture,
                                    "スナップショットの読み込み: 最大 {0:N1} MB（100 万件あたり {1:N1} MB）、GC 後 {2:N1} MB（100 万件あたり {3:N1} MB）、マネージド {4:N1} MB{5}",
                                    (peak - baseline) / 1048576.0, (peak - baseline) / 1048576.0 * 1000000.0 / entries,
                                    (steady - baseline) / 1048576.0, (steady - baseline) / 1048576.0 * 1000000.0 / entries,
                                    managed / 1048576.0, PauseText(pause)))
        Finally
            If store IsNot Nothing Then store.Dispose()
        End Try
    End Sub

    Private Shared Sub Check(results As IReadOnlyList(Of ScanJobResult))
        For Each result As ScanJobResult In results
            If result.Failure IsNot Nothing Then Throw New InvalidOperationException("スキャンが失敗した", result.Failure)
            If result.Cancelled Then Throw New InvalidOperationException("スキャンが取り消された")
        Next
    End Sub

    ''' <summary>work を行い、その間のプライベートバイトの最大を返す（10 ms ごとに見る）。</summary>
    Private Shared Function RunWithSampling(work As Action) As Long
        Dim peak As Long = NativeMethods.PrivateBytes()
        Dim done As Integer = 0
        Dim failure As Exception = Nothing
        Dim sampler As New Thread(
            Sub()
                Try
                    While Volatile.Read(done) = 0
                        Dim current As Long = NativeMethods.PrivateBytes()
                        If current > Interlocked.Read(peak) Then Interlocked.Exchange(peak, current)
                        Thread.Sleep(10)
                    End While
                Catch ex As ComponentModel.Win32Exception
                    ' 測れなかったことは、測り終えてから呼び出し側に渡す（このスレッドで落とさない）
                    failure = ex
                End Try
            End Sub) With {.IsBackground = True, .Name = "MarkdownExplorer.MemorySampler"}
        sampler.Start()
        Try
            work()
        Finally
            Volatile.Write(done, 1)
            sampler.Join()
        End Try
        If failure IsNot Nothing Then Throw New InvalidOperationException("プライベートバイトを読めなかった", failure)
        Return Math.Max(Interlocked.Read(peak), NativeMethods.PrivateBytes())
    End Function

    ''' <summary>本体と同じく LOH を 1 回圧縮し（<see cref="HeapCompaction.CompactOnce"/>）、止めた時間（ms）を返す。</summary>
    Private Shared Function Compact() As Double
        Dim watch As Stopwatch = Stopwatch.StartNew()
        HeapCompaction.CompactOnce()
        Return watch.Elapsed.TotalMilliseconds
    End Function

    Private Shared Function PauseText(pause As Double?) As String
        Return If(pause.HasValue, String.Format(Globalization.CultureInfo.InvariantCulture, "、LOH の圧縮 {0:N0} ms", pause.Value), "")
    End Function

    Private Shared Function CollectAndRead() As Long
        GC.Collect()
        GC.WaitForPendingFinalizers()
        GC.Collect()
        Return NativeMethods.PrivateBytes()
    End Function

    Private Shared Function AverageFolderPathLength(index As NameIndex) As Double
        Dim chars As Char() = Nothing
        Dim start As Integer
        Dim length As Integer
        Dim total As Long = 0
        Dim folders As Integer = 0
        For slot As Integer = 0 To index.FolderCount - 1
            Dim entry As Integer = index.GetFolderPath(slot, chars, start, length)
            If index.IsDeleted(entry) Then Continue For
            total += length
            folders += 1
        Next
        Return If(folders = 0, 0, total / folders)
    End Function

End Class
