Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.Win32.SafeHandles

Namespace Platform

    ''' <summary>
    ''' パスの最後の要素が、どこを指すシンボリックリンク・ジャンクションかを調べる（04 §7.1。M4-288）。<b>リンクそのもの</b>を開く
    ''' （<c>CreateFileW</c>。アクセス 0・<c>FILE_FLAG_OPEN_REPARSE_POINT</c>・<c>FILE_FLAG_BACKUP_SEMANTICS</c>。先は開かないので、先がほかの共有でも接続は出ない。
    ''' 中身は読まないので、クラウドのみのファイルのダウンロードも起きない）。属性に再解析ポイントがなければ、開かずに「ふつう」。あれば
    ''' <c>FSCTL_GET_REPARSE_POINT</c> で読み、<see cref="ReparseBuffer"/> が指す先を取り出す。ファイル I/O なので <c>\\?\</c> を付けて呼ぶ（04 §4.3）。
    ''' ネットワークの切断では長く止まることがあるので、呼び出し側が関所（<c>ReadGate</c>）の中で呼ぶ。
    ''' </summary>
    Friend NotInheritable Class ReparseLinkProbe
        Implements ILinkProbe

        Private Const FILE_SHARE_ALL As UInteger = 7UI
        Private Const OPEN_EXISTING As UInteger = 3UI
        Private Const FILE_FLAG_BACKUP_SEMANTICS As UInteger = &H2000000UI
        Private Const FILE_FLAG_OPEN_REPARSE_POINT As UInteger = &H200000UI
        Private Const FILE_ATTRIBUTE_REPARSE_POINT As UInteger = &H400UI
        Private Const INVALID_FILE_ATTRIBUTES As UInteger = &HFFFFFFFFUI
        Private Const FSCTL_GET_REPARSE_POINT As UInteger = &H900A8UI
        Private Const BufferSize As Integer = 16 * 1024

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="GetFileAttributesW")>
        Private Shared Function GetFileAttributes(lpFileName As String) As UInteger
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="CreateFileW")>
        Private Shared Function CreateFile(lpFileName As String, dwDesiredAccess As UInteger, dwShareMode As UInteger, lpSecurityAttributes As IntPtr,
                                           dwCreationDisposition As UInteger, dwFlagsAndAttributes As UInteger, hTemplateFile As IntPtr) As SafeFileHandle
        End Function

        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Shared Function DeviceIoControl(hDevice As SafeFileHandle, dwIoControlCode As UInteger, lpInBuffer As IntPtr, nInBufferSize As UInteger,
                                                lpOutBuffer As Byte(), nOutBufferSize As UInteger, ByRef lpBytesReturned As UInteger, lpOverlapped As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Public Function Probe(path As String) As LinkProbeResult Implements ILinkProbe.Probe
            Dim extended As String
            Try
                extended = LongPath.ToExtended(path)
            Catch ex As ArgumentException
                Return LinkProbeResult.Unavailable
            End Try
            ' GetFileAttributesW は、最後の要素が再解析ポイントなら、リンクそのものの属性を返す（先へは行かない）
            Dim attributes As UInteger = GetFileAttributes(extended)
            If attributes = INVALID_FILE_ATTRIBUTES Then Return LinkProbeResult.Unavailable
            If (attributes And FILE_ATTRIBUTE_REPARSE_POINT) = 0UI Then Return LinkProbeResult.Plain
            Using handle As SafeFileHandle = CreateFile(extended, 0UI, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                                                         FILE_FLAG_BACKUP_SEMANTICS Or FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero)
                If handle.IsInvalid Then Return LinkProbeResult.Unavailable
                Dim buffer(BufferSize - 1) As Byte
                Dim returned As UInteger = 0UI
                If Not DeviceIoControl(handle, FSCTL_GET_REPARSE_POINT, IntPtr.Zero, 0UI, buffer, CUInt(buffer.Length), returned, IntPtr.Zero) Then Return LinkProbeResult.Unavailable
                Return ReparseBuffer.Parse(buffer, CInt(returned))
            End Using
        End Function

        ''' <summary>
        ''' path が共有か、割り当てたネットワークのドライブにあるか（ドライブの種類だけを見る。ネットワークには触れない）。
        ''' ドライブの文字でない形は False（確かめる側に倒す）。
        ''' </summary>
        Friend Shared Function IsNetworkLocation(path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Return False
            If path.StartsWith("\\", StringComparison.Ordinal) Then Return True
            If path.Length < 2 OrElse path(1) <> ":"c Then Return False
            Try
                Return New DriveInfo(path.Substring(0, 1)).DriveType = DriveType.Network
            Catch ex As ArgumentException
                Return False
            End Try
        End Function

    End Class

End Namespace
