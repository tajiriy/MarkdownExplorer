Namespace Index

    ''' <summary>
    ''' 走っているスキャンの最新の進捗と、最後に終わったスキャンを覚える（<see cref="IndexService"/> の状態の写し用。M4-356a）。
    ''' 守るロックは、呼び出し側（<see cref="IndexService"/>）の台帳のロックと同じオブジェクトを渡す（<c>_gate</c>。状態の写しで、ルートの並びと
    ''' 同じロックの中で読むため）。このクラスの中では、そのロックを短く取るだけで、索引のロックは取らない。
    ''' </summary>
    Friend NotInheritable Class ScanProgressTracker

        Private ReadOnly _gate As Object
        ' 走っているスキャンの最新の進捗（ルートのパス → 進捗）と、最後に終わったスキャン
        Private ReadOnly _progress As New Dictionary(Of String, ScanProgressEventArgs)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _progressOrder As New List(Of String)()
        Private _lastScan As ScanProgressEventArgs

        Public Sub New(gate As Object)
            If gate Is Nothing Then Throw New ArgumentNullException(NameOf(gate))
            _gate = gate
        End Sub

        ''' <summary>進捗を 1 つ受ける。終わったものは走っている一覧から外し、最後に終わったスキャンにする。</summary>
        Public Sub Record(e As ScanProgressEventArgs)
            Dim key As String = e.Job.RootFolder
            SyncLock _gate
                If e.IsCompleted Then
                    _progress.Remove(key)
                    _progressOrder.Remove(key)
                    _lastScan = e
                Else
                    If Not _progress.ContainsKey(key) Then _progressOrder.Add(key)
                    _progress(key) = e
                End If
            End SyncLock
        End Sub

        ''' <summary>走っているスキャンの進捗の写し（始めた順）。</summary>
        Public Function Running() As List(Of ScanProgressEventArgs)
            SyncLock _gate
                Return _progressOrder.Select(Function(key) _progress(key)).ToList()
            End SyncLock
        End Function

        ''' <summary>最後に終わったスキャン（なければ Nothing）。</summary>
        Public Function LastCompleted() As ScanProgressEventArgs
            SyncLock _gate
                Return _lastScan
            End SyncLock
        End Function

    End Class

End Namespace
