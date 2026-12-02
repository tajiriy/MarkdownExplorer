Imports System.Collections.Concurrent
Imports System.Runtime.InteropServices
Imports System.Threading

''' <summary>
''' フォルダの木を列挙して、名前索引（<see cref="NameIndex"/>）に載せる（M0-10）。
''' 列挙は複数のスレッドで行い、索引への追加は 1 つの書き込みスレッドがフォルダ単位のまとまりで行う（04 §4.1 の排他の方針）。
''' 親は子より先に追加されるので、番号は常に「親 &lt; 子」になる。
''' </summary>
Friend NotInheritable Class IndexBuilder

    Private Structure EntryData
        Public Name As String
        Public Normalized As String
        Public Attributes As Integer
        Public Size As Long
        Public LastWriteTime As Long
    End Structure

    Private NotInheritable Class DirectoryWork
        Public Path As String
        Public Index As Integer
    End Class

    ''' <summary>1 つのフォルダの直下の列挙結果。</summary>
    Private NotInheritable Class Batch
        Public Directory As DirectoryWork
        Public ReadOnly Entries As New List(Of EntryData)()
        Public ErrorCode As Integer
    End Class

    Private ReadOnly _directories As New BlockingCollection(Of DirectoryWork)()
    Private ReadOnly _batches As New BlockingCollection(Of Batch)()
    ''' <summary>列挙と追加がまだ終わっていないフォルダの数。書き込みスレッドだけが変える。</summary>
    Private _pending As Integer

    Public Property ErrorCount As Integer

    Public Function Build(rootPath As String, threadCount As Integer) As NameIndex
        Dim index As New NameIndex(1 << 16)
        Dim rootIndex As Integer = index.Add(-1, rootPath, NameNormalizer.Normalize(rootPath), NameIndex.FlagDirectory, 0, 0)
        _pending = 1
        _directories.Add(New DirectoryWork With {.Path = rootPath, .Index = rootIndex})

        Dim workers As New List(Of Thread)()
        For i As Integer = 1 To threadCount
            Dim t As New Thread(AddressOf Work) With {.IsBackground = True, .Priority = ThreadPriority.BelowNormal}
            workers.Add(t)
            t.Start()
        Next

        ' 書き込みはこのスレッドで行う
        For Each batch As Batch In _batches.GetConsumingEnumerable()
            If batch.ErrorCode <> 0 Then ErrorCount += 1
            For Each entry As EntryData In batch.Entries
                Dim flags As UShort = ToFlags(entry.Attributes)
                Dim added As Integer = index.Add(batch.Directory.Index, entry.Name, entry.Normalized, flags, entry.Size, entry.LastWriteTime)
                If (flags And NameIndex.FlagDirectory) <> 0 AndAlso (flags And NameIndex.FlagReparsePoint) = 0 Then
                    _pending += 1
                    _directories.Add(New DirectoryWork With {.Path = TreeEnumerator.CombinePath(batch.Directory.Path, entry.Name), .Index = added})
                End If
            Next
            _pending -= 1
            If _pending = 0 Then
                _directories.CompleteAdding()
                _batches.CompleteAdding()
            End If
        Next

        For Each t As Thread In workers
            t.Join()
        Next
        Return index
    End Function

    Private Sub Work()
        Dim buffer As IntPtr = Marshal.AllocHGlobal(NativeMethods.FindDataSize)
        Try
            For Each directory As DirectoryWork In _directories.GetConsumingEnumerable()
                _batches.Add(Enumerate(directory, buffer))
            Next
        Finally
            Marshal.FreeHGlobal(buffer)
        End Try
    End Sub

    Private Shared Function Enumerate(directory As DirectoryWork, buffer As IntPtr) As Batch
        Dim batch As New Batch With {.Directory = directory}
        Dim pattern As String = TreeEnumerator.ToExtendedPath(directory.Path) &
                                If(directory.Path.EndsWith("\", StringComparison.Ordinal), "*", "\*")
        Using handle As SafeFindHandle = NativeMethods.FindFirstFileExW(
            pattern, NativeMethods.FINDEX_INFO_LEVELS.FindExInfoBasic, buffer,
            NativeMethods.FINDEX_SEARCH_OPS.FindExSearchNameMatch, IntPtr.Zero, NativeMethods.FIND_FIRST_EX_LARGE_FETCH)
            If handle.IsInvalid Then
                batch.ErrorCode = Marshal.GetLastWin32Error()
                Return batch
            End If
            Do
                Dim name As String = Marshal.PtrToStringUni(IntPtr.Add(buffer, NativeMethods.OffsetFileName))
                If name <> "." AndAlso name <> ".." Then
                    Dim sizeHigh As UInteger = CUInt(Marshal.ReadInt32(buffer, NativeMethods.OffsetSizeHigh) And &HFFFFFFFFL)
                    Dim sizeLow As UInteger = CUInt(Marshal.ReadInt32(buffer, NativeMethods.OffsetSizeLow) And &HFFFFFFFFL)
                    batch.Entries.Add(New EntryData With {
                        .Name = name,
                        .Normalized = NameNormalizer.Normalize(name),
                        .Attributes = Marshal.ReadInt32(buffer, NativeMethods.OffsetAttributes),
                        .Size = (CLng(sizeHigh) << 32) Or sizeLow,
                        .LastWriteTime = Marshal.ReadInt64(buffer, NativeMethods.OffsetLastWriteTime)})
                End If
            Loop While NativeMethods.FindNextFileW(handle, buffer)
            Dim lastError As Integer = Marshal.GetLastWin32Error()
            If lastError <> NativeMethods.ERROR_NO_MORE_FILES Then batch.ErrorCode = lastError
        End Using
        Return batch
    End Function

    Private Shared Function ToFlags(attributes As Integer) As UShort
        Dim flags As UShort = 0US
        If (attributes And NativeMethods.FILE_ATTRIBUTE_DIRECTORY) <> 0 Then flags = flags Or NameIndex.FlagDirectory
        If (attributes And NativeMethods.FILE_ATTRIBUTE_HIDDEN) <> 0 Then flags = flags Or NameIndex.FlagHidden
        If (attributes And NativeMethods.FILE_ATTRIBUTE_SYSTEM) <> 0 Then flags = flags Or NameIndex.FlagSystem
        If (attributes And NativeMethods.FILE_ATTRIBUTE_REPARSE_POINT) <> 0 Then flags = flags Or NameIndex.FlagReparsePoint
        If (attributes And NativeMethods.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS) <> 0 Then flags = flags Or NameIndex.FlagCloudOnly
        Return flags
    End Function

End Class
