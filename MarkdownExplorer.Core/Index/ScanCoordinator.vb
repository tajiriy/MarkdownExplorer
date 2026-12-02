Imports System.Threading
Imports MarkdownExplorer.Core.Logging

Namespace Index

    ''' <summary>スキャンする仕事 1 つ（M1-47）。</summary>
    Public NotInheritable Class ScanJob

        ''' <param name="rootFolder">ルートのパス（<see cref="RootLayout.PathOf"/> の形）。</param>
        ''' <param name="rescan">True なら再スキャン（<see cref="RootScanner.Rescan"/>）、False なら初回スキャン。</param>
        ''' <param name="expectedEntries">見込みの件数（前回のスナップショットの件数から、ルート自身を引いたもの。進捗の割合に使う。分からなければ 0。負なら 0）。</param>
        Public Sub New(root As IndexRoot, rootFolder As String, rootId As UShort, rescan As Boolean, Optional expectedEntries As Integer = 0)
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            Me.Root = root
            Me.RootFolder = rootFolder
            Me.RootId = rootId
            Me.Rescan = rescan
            Me.ExpectedEntries = Math.Max(0, expectedEntries)
        End Sub

        Public ReadOnly Property Root As IndexRoot
        Public ReadOnly Property RootFolder As String
        Public ReadOnly Property RootId As UShort
        Public ReadOnly Property Rescan As Boolean
        Public ReadOnly Property ExpectedEntries As Integer

    End Class

    ''' <summary>ルート 1 つのスキャンの進捗（<see cref="ScanCoordinator.Progress"/>。M1-48）。</summary>
    Public NotInheritable Class ScanProgressEventArgs
        Inherits EventArgs

        Friend Sub New(job As ScanJob, foldersListed As Integer, entriesListed As Integer, completed As Boolean, succeeded As Boolean, Optional cancelled As Boolean = False)
            Me.Job = job
            Me.Cancelled = cancelled
            Me.FoldersListed = foldersListed
            Me.EntriesListed = entriesListed
            Me.IsCompleted = completed
            Me.Succeeded = succeeded
        End Sub

        Public ReadOnly Property Job As ScanJob

        ''' <summary>列挙したフォルダの数。</summary>
        Public ReadOnly Property FoldersListed As Integer

        ''' <summary>列挙して、索引に入れる（入れた）項目の数（ルート自身を除く）。</summary>
        Public ReadOnly Property EntriesListed As Integer

        ''' <summary>このルートのスキャンが終わった（成功・失敗・取り消しのどれでも）。</summary>
        Public ReadOnly Property IsCompleted As Boolean

        ''' <summary>終わったときに、成功したか（まとまりの失敗も含めて、失敗・取り消しなら False）。</summary>
        Public ReadOnly Property Succeeded As Boolean

        ''' <summary>取り消されて終わったか（失敗とは分けて表示するため）。</summary>
        Public ReadOnly Property Cancelled As Boolean

        ''' <summary>
        ''' 進捗の割合（0〜100）。見込みの件数（<see cref="ScanJob.ExpectedEntries"/>）があれば、それとの比で、終わるまでは 99 で止める
        ''' （見込みより多いことがあるため）。見込みがなければ、終わるまで Nothing（割合は出せない）。成功して終わったら 100。
        ''' </summary>
        Public ReadOnly Property Percent As Double?
            Get
                If IsCompleted Then Return If(Succeeded, 100.0, CType(Nothing, Double?))
                If Job.ExpectedEntries <= 0 Then Return Nothing
                Return Math.Min(99.0, EntriesListed * 100.0 / Job.ExpectedEntries)
            End Get
        End Property

    End Class

    ''' <summary>仕事 1 つの結果。</summary>
    Public NotInheritable Class ScanJobResult

        Friend Sub New(job As ScanJob, result As RootScanResult, failure As Exception, cancelled As Boolean)
            Me.Job = job
            Me.Result = result
            Me.Failure = failure
            Me.Cancelled = cancelled
        End Sub

        Public ReadOnly Property Job As ScanJob

        ''' <summary>スキャンの結果（失敗・取り消しなら Nothing）。</summary>
        Public ReadOnly Property Result As RootScanResult

        ''' <summary>スキャンが例外で終わったときの例外（記録してある）。</summary>
        Public ReadOnly Property Failure As Exception

        ''' <summary>取り消された（始める前に取り消されたものも含む）。</summary>
        Public ReadOnly Property Cancelled As Boolean

    End Class

    ''' <summary>
    ''' 複数のルートを並列にスキャンする（04 §4.3、M1-47）。ルートをボリューム（同じ物理ドライブ・同じサーバー）ごとにまとめ、
    ''' ボリュームごとに並列度の上限を守って、優先度を下げた専用のスレッドでスキャンする（UI の操作を妨げない）。
    '''
    ''' - ボリュームの見分け方と並列度は、呼び出し側（本体の Platform）が OS から調べて渡す（物理ドライブ・SSD かどうか）。
    '''   渡さなければ、ドライブの文字・UNC のサーバーで見分け、ネットワークのルートを含むボリュームは 1、ほかは <see cref="DefaultLocalParallelism"/>。
    ''' - 1 つのルートのスキャンの失敗は、ほかのルートに広げない（結果に入れて記録する）。
    ''' </summary>
    Public NotInheritable Class ScanCoordinator

        ''' <summary>ローカルのボリュームの既定の並列度（04 §4.3 の SSD 2〜4 の下限。HDD かどうかが分からないため控えめに）。</summary>
        Public Const DefaultLocalParallelism As Integer = 2

        Private ReadOnly _scanner As RootScanner
        Private ReadOnly _store As IndexStore
        Private ReadOnly _volumeOf As Func(Of String, String)
        Private ReadOnly _parallelismOf As Func(Of String, Integer)
        Private ReadOnly _log As ILog

        ''' <param name="volumeOf">ルートのパスから、ボリュームを表すキーを返す（既定は <see cref="DefaultVolumeOf"/>）。</param>
        ''' <param name="parallelismOf">ボリュームのキーから、並列度（1 以上）を返す（既定はルートの種類から決める）。</param>
        Public Sub New(scanner As RootScanner, store As IndexStore, Optional volumeOf As Func(Of String, String) = Nothing,
                       Optional parallelismOf As Func(Of String, Integer) = Nothing, Optional log As ILog = Nothing)
            If scanner Is Nothing Then Throw New ArgumentNullException(NameOf(scanner))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            _scanner = scanner
            _store = store
            _volumeOf = If(volumeOf, New Func(Of String, String)(AddressOf DefaultVolumeOf))
            _parallelismOf = parallelismOf
            _log = If(log, DirectCast(NullLog.Instance, ILog))
        End Sub

        ''' <summary>既定のボリュームの見分け方: ドライブは文字（<c>C:</c>）、UNC はサーバー（<c>\\nas</c>）。大文字にそろえる。</summary>
        Public Shared Function DefaultVolumeOf(path As String) As String
            If String.IsNullOrEmpty(path) Then Return String.Empty
            If path.StartsWith("\\", StringComparison.Ordinal) Then
                Dim serverEnd As Integer = path.IndexOf("\"c, 2)
                Return (If(serverEnd < 0, path, path.Substring(0, serverEnd))).ToUpperInvariant()
            End If
            Return If(path.Length >= 2 AndAlso path(1) = ":"c, path.Substring(0, 2).ToUpperInvariant(), path.ToUpperInvariant())
        End Function

        ''' <summary>
        ''' jobs をスキャンし、すべて終わるまで待つ（UI スレッドから呼ばない）。結果は jobs と同じ順。取り消されたら、始めていない仕事は
        ''' 取り消し扱いにし、走っている仕事も止める（それまでに入れた項目は索引に残る）。
        ''' </summary>
        Public Function Run(jobs As IEnumerable(Of ScanJob), cancellationToken As CancellationToken) As IReadOnlyList(Of ScanJobResult)
            If jobs Is Nothing Then Throw New ArgumentNullException(NameOf(jobs))
            Dim list As List(Of ScanJob) = jobs.ToList()
            Dim results As ScanJobResult() = New ScanJobResult(list.Count - 1) {}
            ' ボリュームごとのまとまりと並列度を、スレッドを 1 つも始める前に決める（外から渡した関数が失敗しても、走りっぱなしのスレッドを残さない）
            Dim groups As New List(Of Tuple(Of String, Integer(), Integer))()
            For Each group As IGrouping(Of String, Integer) In Enumerable.Range(0, list.Count).GroupBy(Function(i) _volumeOf(list(i).RootFolder), StringComparer.OrdinalIgnoreCase)
                Dim members As Integer() = group.ToArray()
                Dim parallelism As Integer = Math.Max(1, Math.Min(members.Length, ParallelismOf(group.Key, members.Select(Function(i) list(i)))))
                groups.Add(Tuple.Create(group.Key, members, parallelism))
            Next
            Dim threads As New List(Of Thread)()
            Try
                For Each group As Tuple(Of String, Integer(), Integer) In groups
                    Dim members As Integer() = group.Item2
                    Dim nextMember As Integer = -1
                    For workerNumber As Integer = 1 To group.Item3
                        Dim scanThread As New Thread(
                            Sub()
                                While True
                                    Dim position As Integer = Interlocked.Increment(nextMember)
                                    If position >= members.Length Then Exit While
                                    Dim i As Integer = members(position)
                                    results(i) = RunJob(list(i), cancellationToken)
                                End While
                            End Sub) With {.IsBackground = True, .Name = "MarkdownExplorer.Scan " & group.Item1, .Priority = ThreadPriority.BelowNormal}
                        scanThread.Start()
                        threads.Add(scanThread)
                    Next
                Next
            Finally
                ' 始めたスレッドは、例外で抜けるときも終わるまで待つ（戻った後に、裏でスキャンが索引を書き換えないように）
                For Each started As Thread In threads
                    started.Join()
                Next
            End Try
            Return results
        End Function

        Private Function ParallelismOf(volume As String, members As IEnumerable(Of ScanJob)) As Integer
            If _parallelismOf IsNot Nothing Then Return _parallelismOf(volume)
            ' ネットワークは 1（04 §4.3）。ほかは控えめに 2
            Return If(members.Any(Function(job) job.Root.Kind = RootKind.Network), 1, DefaultLocalParallelism)
        End Function

        ''' <summary>仕事 1 つを、このスレッドで行う。失敗は記録して結果に入れる（ほかの仕事に広げない）。</summary>
        Private Function RunJob(job As ScanJob, cancellationToken As CancellationToken) As ScanJobResult
            Dim listed As New ListedCounts()
            Dim outcome As ScanJobResult = RunScan(job, cancellationToken, listed)
            Dim succeeded As Boolean = outcome.Result IsNot Nothing AndAlso outcome.Result.RootAvailable AndAlso outcome.Result.BatchError Is Nothing AndAlso Not outcome.Result.TimedOut
            RaiseProgress(New ScanProgressEventArgs(job, listed.Folders, listed.Entries, completed:=True, succeeded:=succeeded, cancelled:=outcome.Cancelled))
            Return outcome
        End Function

        Private Function RunScan(job As ScanJob, cancellationToken As CancellationToken, listed As ListedCounts) As ScanJobResult
            If cancellationToken.IsCancellationRequested Then Return New ScanJobResult(job, Nothing, Nothing, True)
            ' 進捗は間引いて知らせる（最初の 1 回と、前に知らせてから ProgressInterval 以上たったとき）。数は毎回覚えておく（終わったときに知らせる）
            Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Dim lastReport As TimeSpan = TimeSpan.MinValue
            Dim progress As Action(Of Integer, Integer) =
                Sub(folders, entries)
                    listed.Folders = folders
                    listed.Entries = entries
                    Dim now As TimeSpan = watch.Elapsed
                    If lastReport <> TimeSpan.MinValue AndAlso now - lastReport < ProgressInterval Then Return
                    lastReport = now
                    RaiseProgress(New ScanProgressEventArgs(job, folders, entries, completed:=False, succeeded:=False))
                End Sub
            Try
                Dim result As RootScanResult = If(job.Rescan,
                    _scanner.Rescan(_store, job.Root, job.RootFolder, job.RootId, cancellationToken, progress),
                    _scanner.Scan(_store, job.Root, job.RootFolder, job.RootId, cancellationToken, progress))
                Return New ScanJobResult(job, result, Nothing, False)
            Catch ex As OperationCanceledException
                Return New ScanJobResult(job, Nothing, Nothing, True)
            Catch ex As Exception
                ' 想定外も含めて記録し、結果に入れる（このスレッドで投げると、ほかのルートのスキャンも止まるため）
                _log.Write(LogLevel.Error, "ルートのスキャンが失敗した: " & job.RootFolder, ex)
                Return New ScanJobResult(job, Nothing, ex, False)
            End Try
        End Function

        ''' <summary>
        ''' 進捗を知らせる（M1-48。画面への表示は M1-61）。スキャンのスレッドで呼ぶ（受け手は UI スレッドへ渡す）。ルートごとに、最初の 1 回、
        ''' 前に知らせてから <see cref="ProgressInterval"/> 以上たったとき、終わったとき（<see cref="ScanProgressEventArgs.IsCompleted"/>）に知らせる。
        ''' 受け手の例外は記録して、スキャンは続ける。ルートは並列にスキャンするので、受け手は複数のスレッドから同時に呼ばれる。
        ''' </summary>
        Public Event Progress As EventHandler(Of ScanProgressEventArgs)

        ''' <summary>進捗を知らせる間隔の下限（既定 250 ms）。</summary>
        Public Property ProgressInterval As TimeSpan = TimeSpan.FromMilliseconds(250)

        ''' <summary>ルート 1 つのスキャンで、ここまでに列挙した数（そのスキャンのスレッドだけが触る）。</summary>
        Private NotInheritable Class ListedCounts
            Public Folders As Integer
            Public Entries As Integer
        End Class

        Private Sub RaiseProgress(args As ScanProgressEventArgs)
            Dim handlers As EventHandler(Of ScanProgressEventArgs) = ProgressEvent
            If handlers Is Nothing Then Return
            For Each handler As EventHandler(Of ScanProgressEventArgs) In handlers.GetInvocationList()
                Try
                    handler(Me, args)
                Catch ex As Exception
                    _log.Write(LogLevel.Error, "スキャンの進捗を受けた側が失敗した", ex)
                End Try
            Next
        End Sub

    End Class

End Namespace
