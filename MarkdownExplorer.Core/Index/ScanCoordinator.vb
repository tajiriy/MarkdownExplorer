Imports System.Threading
Imports MarkdownExplorer.Core.Logging

Namespace Index

    ''' <summary>スキャンする仕事 1 つ（M1-47）。</summary>
    Public NotInheritable Class ScanJob

        ''' <param name="rootFolder">ルートのパス（<see cref="RootLayout.PathOf"/> の形）。</param>
        ''' <param name="rescan">True なら再スキャン（<see cref="RootScanner.Rescan"/>）、False なら初回スキャン。</param>
        Public Sub New(root As IndexRoot, rootFolder As String, rootId As UShort, rescan As Boolean)
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            Me.Root = root
            Me.RootFolder = rootFolder
            Me.RootId = rootId
            Me.Rescan = rescan
        End Sub

        Public ReadOnly Property Root As IndexRoot
        Public ReadOnly Property RootFolder As String
        Public ReadOnly Property RootId As UShort
        Public ReadOnly Property Rescan As Boolean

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
            If cancellationToken.IsCancellationRequested Then Return New ScanJobResult(job, Nothing, Nothing, True)
            Try
                Dim result As RootScanResult = If(job.Rescan,
                    _scanner.Rescan(_store, job.Root, job.RootFolder, job.RootId, cancellationToken),
                    _scanner.Scan(_store, job.Root, job.RootFolder, job.RootId, cancellationToken))
                Return New ScanJobResult(job, result, Nothing, False)
            Catch ex As OperationCanceledException
                Return New ScanJobResult(job, Nothing, Nothing, True)
            Catch ex As Exception
                ' 想定外も含めて記録し、結果に入れる（このスレッドで投げると、ほかのルートのスキャンも止まるため）
                _log.Write(LogLevel.Error, "ルートのスキャンが失敗した: " & job.RootFolder, ex)
                Return New ScanJobResult(job, Nothing, ex, False)
            End Try
        End Function

    End Class

End Namespace
