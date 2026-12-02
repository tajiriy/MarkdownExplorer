Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' <c>FindFirstFileExW</c>（<c>FindExInfoBasic</c> + <c>FIND_FIRST_EX_LARGE_FETCH</c>）でフォルダの中身を列挙する（04 §4.3。技術検証 T2）。
    ''' 長いパスに対応するため、<c>\\?\</c>（UNC は <c>\\?\UNC\</c>）を付けて呼ぶ。短い名前（8.3 形式）は取らない。
    ''' </summary>
    Friend NotInheritable Class Win32DirectoryEnumerator
        Implements IDirectoryEnumerator

        Private Const FindExInfoBasic As Integer = 1
        Private Const FindExSearchNameMatch As Integer = 0
        Private Const FIND_FIRST_EX_LARGE_FETCH As Integer = 2
        Private Const ERROR_FILE_NOT_FOUND As Integer = 2
        Private Const ERROR_PATH_NOT_FOUND As Integer = 3
        Private Const ERROR_ACCESS_DENIED As Integer = 5
        Private Const ERROR_NO_MORE_FILES As Integer = 18
        Private Shared ReadOnly InvalidHandle As New IntPtr(-1)

        ' FILETIME は 4 バイト境界の 2 つの DWORD なので、Long で受けるときは Pack:=4 にする（8 バイト境界の詰め物が入らないように）
        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode, Pack:=4)>
        Private Structure WIN32_FIND_DATAW
            Public dwFileAttributes As UInteger
            Public ftCreationTime As Long
            Public ftLastAccessTime As Long
            Public ftLastWriteTime As Long
            Public nFileSizeHigh As UInteger
            Public nFileSizeLow As UInteger
            Public dwReserved0 As UInteger
            Public dwReserved1 As UInteger
            <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=260)> Public cFileName As String
            <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=14)> Public cAlternateFileName As String
        End Structure

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, EntryPoint:="FindFirstFileExW", ExactSpelling:=True, SetLastError:=True)>
        Private Shared Function FindFirstFileEx(lpFileName As String, fInfoLevelId As Integer, ByRef lpFindFileData As WIN32_FIND_DATAW,
                                                fSearchOp As Integer, lpSearchFilter As IntPtr, dwAdditionalFlags As Integer) As IntPtr
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, EntryPoint:="FindNextFileW", ExactSpelling:=True, SetLastError:=True)>
        Private Shared Function FindNextFile(hFindFile As IntPtr, ByRef lpFindFileData As WIN32_FIND_DATAW) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Shared Function FindClose(hFindFile As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Public Iterator Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
            Dim pattern As String = LongPath.ToExtended(path).TrimEnd("\"c) & "\*"
            Dim data As New WIN32_FIND_DATAW()
            Dim handle As IntPtr = FindFirstFileEx(pattern, FindExInfoBasic, data, FindExSearchNameMatch, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH)
            If handle = InvalidHandle Then
                Dim errorCode As Integer = Marshal.GetLastWin32Error()
                ' 空のフォルダ（ドライブの直下など）では「見つからない」が返る
                If errorCode = ERROR_FILE_NOT_FOUND Then Return
                Throw ToException(errorCode, path)
            End If
            Try
                Do
                    cancellationToken.ThrowIfCancellationRequested()
                    If data.cFileName <> "." AndAlso data.cFileName <> ".." Then
                        Dim isDirectory As Boolean = (data.dwFileAttributes And CUInt(FileAttributes.Directory)) <> 0UI
                        Dim size As Long = If(isDirectory, 0L, (CLng(data.nFileSizeHigh) << 32) Or CLng(data.nFileSizeLow))
                        ' 最上位のビットを使う属性はないが、あっても OverflowException にならないように落とす
                        Dim attributes As FileAttributes = CType(CInt(data.dwFileAttributes And &H7FFFFFFFUI), FileAttributes)
                        Yield New FileEntry(data.cFileName, attributes, size, ToUtc(data.ftLastWriteTime))
                    End If
                    If Not FindNextFile(handle, data) Then
                        Dim errorCode As Integer = Marshal.GetLastWin32Error()
                        If errorCode = ERROR_NO_MORE_FILES Then Exit Do
                        Throw ToException(errorCode, path)
                    End If
                Loop
            Finally
                FindClose(handle)
            End Try
        End Function

        Private Shared ReadOnly MaxFileTime As Long = DateTime.MaxValue.ToFileTimeUtc()

        ''' <summary>
        ''' FILETIME を UTC の日時にする。範囲外の値（NAS や書庫から来た壊れた日時など）は DateTime.MinValue にする
        ''' （1 つのファイルのためにフォルダ全体の列挙が失敗しないように）。
        ''' </summary>
        Private Shared Function ToUtc(fileTime As Long) As DateTime
            If fileTime < 0 OrElse fileTime > MaxFileTime Then Return DateTime.MinValue
            Return DateTime.FromFileTimeUtc(fileTime)
        End Function

        ''' <summary>Win32 のエラーを、呼び出し側が区別できる .NET の例外にする。</summary>
        Private Shared Function ToException(errorCode As Integer, path As String) As Exception
            Dim message As String = New Win32Exception(errorCode).Message & ": " & path
            Select Case errorCode
                Case ERROR_ACCESS_DENIED
                    Return New UnauthorizedAccessException(message)
                Case ERROR_PATH_NOT_FOUND
                    Return New DirectoryNotFoundException(message)
                Case Else
                    Return New IOException(message, New Win32Exception(errorCode))
            End Select
        End Function

    End Class

End Namespace
