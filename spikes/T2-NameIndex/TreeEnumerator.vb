Imports System.Collections.Concurrent
Imports System.Runtime.InteropServices
Imports System.Threading

''' <summary>
''' FindFirstFileExW（FindExInfoBasic + FIND_FIRST_EX_LARGE_FETCH）でフォルダの木を列挙する（04 §4.3）。
''' パスには \\?\（UNC は \\?\UNC\）を付けて呼ぶ。再解析ポイントのフォルダには降りない。
''' 複数のスレッドで、フォルダを 1 つずつ取り出して列挙する。
''' </summary>
Friend NotInheritable Class TreeEnumerator

    ''' <summary>MAX_PATH。これ以上の長さのパスを「長いパス」として数える。</summary>
    Private Const MaxPath As Integer = 260

    Private ReadOnly _queue As New BlockingCollection(Of String)()
    Private _pending As Integer

    ''' <summary>スレッドごとの集計。終わったら合算する（カウンタの取り合いを避けるため）。</summary>
    Private NotInheritable Class WorkerStats
        Public Files As Long
        Public Directories As Long
        Public ReparsePoints As Long
        Public LongPaths As Long
        Public MaxPathLength As Integer
        Public ReadOnly Errors As New Dictionary(Of Integer, Integer)()
    End Class

    Public Property Files As Long
    Public Property Directories As Long
    Public Property ReparsePoints As Long
    Public Property LongPaths As Long
    Public Property MaxPathLength As Integer
    ''' <summary>Win32 のエラーコードごとの件数（アクセス拒否など、列挙できなかったフォルダ）。</summary>
    Public ReadOnly Property Errors As New Dictionary(Of Integer, Integer)()

    Public Sub Run(rootPath As String, threadCount As Integer)
        _pending = 1
        _queue.Add(rootPath)

        Dim workers As New List(Of Thread)()
        Dim stats As New List(Of WorkerStats)()
        For i As Integer = 1 To threadCount
            Dim s As New WorkerStats()
            stats.Add(s)
            Dim t As New Thread(Sub() Work(s)) With {.IsBackground = True, .Priority = ThreadPriority.BelowNormal}
            workers.Add(t)
            t.Start()
        Next
        For Each t As Thread In workers
            t.Join()
        Next

        For Each s As WorkerStats In stats
            Files += s.Files
            Directories += s.Directories
            ReparsePoints += s.ReparsePoints
            LongPaths += s.LongPaths
            MaxPathLength = Math.Max(MaxPathLength, s.MaxPathLength)
            For Each pair As KeyValuePair(Of Integer, Integer) In s.Errors
                Dim count As Integer = 0
                Errors.TryGetValue(pair.Key, count)
                Errors(pair.Key) = count + pair.Value
            Next
        Next
    End Sub

    Private Sub Work(stats As WorkerStats)
        Dim buffer As IntPtr = Marshal.AllocHGlobal(NativeMethods.FindDataSize)
        Try
            For Each directory As String In _queue.GetConsumingEnumerable()
                EnumerateDirectory(directory, buffer, stats)
                If Interlocked.Decrement(_pending) = 0 Then
                    _queue.CompleteAdding()
                End If
            Next
        Finally
            Marshal.FreeHGlobal(buffer)
        End Try
    End Sub

    Private Sub EnumerateDirectory(directory As String, buffer As IntPtr, stats As WorkerStats)
        Dim pattern As String = ToExtendedPath(directory) & If(directory.EndsWith("\", StringComparison.Ordinal), "*", "\*")
        Using handle As SafeFindHandle = NativeMethods.FindFirstFileExW(
            pattern, NativeMethods.FINDEX_INFO_LEVELS.FindExInfoBasic, buffer,
            NativeMethods.FINDEX_SEARCH_OPS.FindExSearchNameMatch, IntPtr.Zero, NativeMethods.FIND_FIRST_EX_LARGE_FETCH)

            If handle.IsInvalid Then
                AddError(stats, Marshal.GetLastWin32Error())
                Return
            End If

            Do
                Dim name As String = Marshal.PtrToStringUni(IntPtr.Add(buffer, NativeMethods.OffsetFileName))
                If name <> "." AndAlso name <> ".." Then
                    Dim attributes As Integer = Marshal.ReadInt32(buffer, NativeMethods.OffsetAttributes)
                    Dim fullPath As String = CombinePath(directory, name)
                    If fullPath.Length >= MaxPath Then stats.LongPaths += 1
                    If fullPath.Length > stats.MaxPathLength Then stats.MaxPathLength = fullPath.Length

                    If (attributes And NativeMethods.FILE_ATTRIBUTE_DIRECTORY) <> 0 Then
                        stats.Directories += 1
                        If (attributes And NativeMethods.FILE_ATTRIBUTE_REPARSE_POINT) <> 0 Then
                            ' ジャンクション・シンボリックリンクには降りない（04 §4.3。循環を避ける）
                            stats.ReparsePoints += 1
                        Else
                            Interlocked.Increment(_pending)
                            _queue.Add(fullPath)
                        End If
                    Else
                        stats.Files += 1
                    End If
                End If
            Loop While NativeMethods.FindNextFileW(handle, buffer)

            Dim lastError As Integer = Marshal.GetLastWin32Error()
            If lastError <> NativeMethods.ERROR_NO_MORE_FILES Then AddError(stats, lastError)
        End Using
    End Sub

    Private Shared Sub AddError(stats As WorkerStats, code As Integer)
        Dim count As Integer = 0
        stats.Errors.TryGetValue(code, count)
        stats.Errors(code) = count + 1
    End Sub

    Private Shared Function CombinePath(directory As String, name As String) As String
        If directory.EndsWith("\", StringComparison.Ordinal) Then Return directory & name
        Return directory & "\" & name
    End Function

    ''' <summary>長いパスを扱えるように \\?\（UNC は \\?\UNC\）を付ける（04 §4.3）。</summary>
    Friend Shared Function ToExtendedPath(path As String) As String
        If path.StartsWith("\\?\", StringComparison.Ordinal) Then Return path
        If path.StartsWith("\\", StringComparison.Ordinal) Then Return "\\?\UNC\" & path.Substring(2)
        Return "\\?\" & path
    End Function

End Class
