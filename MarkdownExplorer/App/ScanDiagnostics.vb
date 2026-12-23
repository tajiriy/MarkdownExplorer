Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

''' <summary>
''' 診断用のコマンド（隠しのコマンドラインオプション。04 §13、M1-83a）: 実在するルートを初回フルスキャンして、時間・件数・メモリを測る。
''' <c>MarkdownExplorer.exe --diag-scan &lt;ルート&gt; [--no-presets] [--include-hidden] [--out &lt;結果のファイル&gt;]</c>
''' - 本体と同じ列挙・スキャンの流れ（<see cref="IndexService"/>。既定の除外ルール、ボリュームごとの並列度）を通す。--no-presets なら推奨の除外ルール
'''   （プリセット）をすべて OFF にし、--include-hidden なら隠し・システムの項目も含める（技術検証 T2 と同じく、除外なしの件数で比べるため）。
''' - 読むだけで、ルートの中は変更しない。スナップショットとログは一時フォルダに書いて、終わったら消す（アプリの保存先は使わない）。
''' - 結果は --out のファイル（UTF-8。新規作成だけで、すでにあれば測らずに断る。省略すると一時フォルダの <c>mdexplorer-diag-scan.txt</c>）に書く。画面は出さない。
''' - アプリが起動中だと、引数が起動中のアプリに渡るだけで測らない（単一インスタンス）。閉じてから使う。測っている間にアプリを起動すると、
'''   その起動は測っているプロセスに渡るだけで、何も開かない。
''' </summary>
Friend NotInheritable Class ScanDiagnostics

    ''' <summary>このコマンドを表す引数。</summary>
    Friend Const ScanArgument As String = "--diag-scan"

    ''' <summary>スキャンを待つ上限。</summary>
    Private Shared ReadOnly Timeout As TimeSpan = TimeSpan.FromMinutes(30)

    Private Sub New()
    End Sub

    ''' <summary>引数に <see cref="ScanArgument"/> があれば測って True を返す（呼び出し側は起動をやめる）。なければ何もせず False。</summary>
    Public Shared Function TryRun(args As IReadOnlyList(Of String)) As Boolean
        ' 先頭の引数のときだけ受ける（ほかの位置に紛れた引数で、診断が動かないように。S-20）
        If args.Count = 0 OrElse Not String.Equals(args(0), ScanArgument, StringComparison.OrdinalIgnoreCase) Then Return False
        Dim position As Integer = 0
        Dim fallback As String = Path.Combine(Path.GetTempPath(), "mdexplorer-diag-scan.txt")
        Dim outPosition As Integer = IndexOfArgument(args, "--out")
        Dim output As String = fallback
        Dim lines As New List(Of String)()
        Try
            If outPosition >= 0 AndAlso (outPosition + 1 >= args.Count OrElse args(outPosition + 1).StartsWith("--", StringComparison.Ordinal)) Then
                lines.Add("エラー: 結果のファイルを指定してください（--out <ファイル>）")
            ElseIf outPosition >= 0 AndAlso Not Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(args(outPosition + 1)))) Then
                lines.Add("エラー: 結果のファイルのフォルダがありません: " & args(outPosition + 1))
            ElseIf outPosition >= 0 AndAlso File.Exists(Path.GetFullPath(args(outPosition + 1))) Then
                ' 結果は新規作成だけ（既存のファイルを上書きしない。S-20）。測る前に断る
                lines.Add("エラー: 結果のファイルがすでにあります（上書きしません）: " & args(outPosition + 1))
            ElseIf position + 1 >= args.Count OrElse args(position + 1).StartsWith("--", StringComparison.Ordinal) Then
                If outPosition >= 0 Then output = args(outPosition + 1)
                lines.Add("エラー: ルートを指定してください（" & ScanArgument & " <ルート>）")
            Else
                If outPosition >= 0 Then output = args(outPosition + 1)
                Measure(args(position + 1), IndexOfArgument(args, "--no-presets") >= 0, IndexOfArgument(args, "--include-hidden") >= 0, lines)
            End If
        Catch ex As Exception
            ' 診断用なので、どんな失敗も結果のファイルに書いて終わる（測り終えた行は残す）
            lines.Add("エラー: " & ex.ToString())
        End Try
        Try
            WriteNew(output, lines)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            ' 指定の場所に書けなければ、既定の場所に書く
            lines.Add("エラー: 結果を " & output & " に書けなかった（すでにファイルがある場合を含む）: " & ex.Message)
            File.WriteAllLines(fallback, lines, New Text.UTF8Encoding(False))
        End Try
        Return True
    End Function

    ''' <summary>結果のファイルを新規に作って書く（すでにあれば IOException。既存のファイルを上書きしない。S-20）。</summary>
    Friend Shared Sub WriteNew(path As String, lines As IEnumerable(Of String))
        Using stream As New FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None),
              writer As New StreamWriter(stream, New Text.UTF8Encoding(False))
            For Each line As String In lines
                writer.WriteLine(line)
            Next
        End Using
    End Sub

    Private Shared Function IndexOfArgument(args As IReadOnlyList(Of String), name As String) As Integer
        For i As Integer = 0 To args.Count - 1
            If String.Equals(args(i), name, StringComparison.OrdinalIgnoreCase) Then Return i
        Next
        Return -1
    End Function

    ''' <summary>root を初回フルスキャンして、結果の行を lines に足す（途中で失敗しても、それまでの行は残る）。</summary>
    Private Shared Sub Measure(root As String, noPresets As Boolean, includeHidden As Boolean, lines As List(Of String))
        Dim normalized As String = RootPath.Normalize(root)
        Dim work As String = Path.Combine(Path.GetTempPath(), "mdexplorer-diag-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(work)
        Try
            Using log As New FileLog(Path.Combine(work, "logs"), LogLevel.Info)
                Dim volumes As New StorageVolumes(log)
                Dim reader As New FileAttributesReader()
                Dim completed As New ManualResetEventSlim(False)
                Dim final As ScanProgressEventArgs = Nothing
                Dim options As New IndexServiceOptions With {
                    .Enumerator = New Win32DirectoryEnumerator(),
                    .EntryReader = reader,
                    .AttributesReader = reader,
                    .WatcherFactory = New FileWatcherFactory(),
                    .SnapshotPath = Path.Combine(work, "index.bin"),
                    .VolumeOf = AddressOf volumes.VolumeOf,
                    .ParallelismOf = AddressOf volumes.ParallelismOf,
                    .Log = log}
                Dim settings As New AppSettings()
                Dim kind As RootKind = If(normalized.Length = 3 AndAlso normalized.EndsWith(":\", StringComparison.Ordinal), RootKind.Drive, RootKind.Folder)
                settings.Indexing.Roots.Add(New IndexRoot With {.Path = normalized, .Kind = kind, .IncludeHidden = includeHidden})
                If noPresets Then
                    For Each category As PresetCategory In RulePresets.Categories
                        settings.Indexing.SetPresetCategoryEnabled(category.Id, False)
                    Next
                End If
                Using service As New IndexService(options)
                    AddHandler service.Progress,
                        Sub(sender, e)
                            If e.IsCompleted Then
                                Volatile.Write(final, e)
                                completed.Set()
                            End If
                        End Sub
                    Dim before As Long = PrivateBytes()
                    Dim watch As Stopwatch = Stopwatch.StartNew()
                    service.Start(settings)
                    Dim finished As Boolean = completed.Wait(Timeout)
                    watch.Stop()
                    Dim result As ScanProgressEventArgs = Volatile.Read(final)
                    Dim entries As Integer = If(service.Store Is Nothing, 0, service.Store.Read(Function(index As NameIndex) index.Count))
                    Dim after As Long = PrivateBytes()
                    lines.Add("ルート: " & normalized & "（" & kind.ToString() & "）、推奨の除外ルール: " & If(noPresets, "OFF", "ON") & "、隠し・システムの項目: " & If(includeHidden, "含める", "含めない"))
                    lines.Add("並列度: " & volumes.ParallelismOf(volumes.VolumeOf(normalized)).ToString(Globalization.CultureInfo.InvariantCulture) &
                              "、論理コア: " & Environment.ProcessorCount.ToString(Globalization.CultureInfo.InvariantCulture))
                    lines.Add("結果: " & If(Not finished, "時間切れ（" & Timeout.TotalMinutes.ToString(Globalization.CultureInfo.InvariantCulture) & " 分）",
                                           If(result.Succeeded, "成功", If(result.Cancelled, "取り消し", "失敗"))))
                    lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "時間: {0:F1} 秒（IndexService の開始 → スキャンの完了）", watch.Elapsed.TotalSeconds))
                    lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "件数: 索引 {0:N0}、列挙したフォルダ {1:N0}、列挙した項目 {2:N0}",
                                            entries, If(result Is Nothing, 0, result.FoldersListed), If(result Is Nothing, 0, result.EntriesListed)))
                    lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "プライベートバイト（GC 後）: 開始前 {0:N0} MB、完了後 {1:N0} MB、増分 {2:N0} MB",
                                            before / 1048576.0, after / 1048576.0, (after - before) / 1048576.0))
                End Using
            End Using
            Dim logs As String = Path.Combine(work, "logs")
            If Directory.Exists(logs) Then
                For Each logFile As String In Directory.GetFiles(logs)
                    lines.Add("--- ログ: " & Path.GetFileName(logFile))
                    lines.AddRange(File.ReadAllLines(logFile, Text.Encoding.UTF8).Where(Function(line) line.Contains("[WARN") OrElse line.Contains("[ERROR") OrElse line.Contains("スキャン")))
                Next
            End If
        Finally
            Try
                Directory.Delete(work, True)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 測った値は残す（ウイルス対策ソフトが一時的に開いているなど）
                lines.Add("警告: 一時フォルダを消せなかった: " & work & "（" & ex.Message & "）")
            End Try
        End Try
    End Sub

    Private Shared Function PrivateBytes() As Long
        GC.Collect()
        GC.WaitForPendingFinalizers()
        GC.Collect()
        Using current As Process = Process.GetCurrentProcess()
            Return current.PrivateMemorySize64
        End Using
    End Function

End Class
