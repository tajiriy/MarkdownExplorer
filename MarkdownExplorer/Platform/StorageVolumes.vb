Imports System.Collections.Concurrent
Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports Microsoft.Win32.SafeHandles

Namespace Platform

    ''' <summary>
    ''' スキャンの並列化のための、ボリュームの見分け方と並列度（04 §4.3、M1-47・M1-57）。OS に問い合わせる（読み取りだけ。管理者権限は要らない）。
    '''
    ''' - ボリューム: ドライブの文字のパスは、そのドライブがある物理ディスク（<c>IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS</c>）で見分ける
    '''   （同じディスクの C: と D: は同じボリュームとして並列度を共有する）。UNC はサーバー、ネットワークのドライブ（割り当てた文字）は「remote:」を付ける。
    '''   問い合わせられなければ、ドライブの文字で見分ける。
    ''' - 並列度: ネットワークは 1。ローカルは、シークの遅れ（<c>IOCTL_STORAGE_QUERY_PROPERTY</c> の <c>StorageDeviceSeekPenaltyProperty</c>）が
    '''   なければ SSD として 3、あれば HDD として 1。分からなければ 2（<see cref="ScanCoordinator.DefaultLocalParallelism"/>）。
    ''' - 結果は覚えておく（起動中にディスクが変わることは考えない）。
    ''' </summary>
    Friend NotInheritable Class StorageVolumes

        Friend Const SsdParallelism As Integer = 3
        Friend Const HddParallelism As Integer = 1
        Friend Const NetworkParallelism As Integer = 1

        Private Const IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS As Integer = &H560000
        Private Const IOCTL_STORAGE_QUERY_PROPERTY As Integer = &H2D1400
        Private Const StorageDeviceSeekPenaltyProperty As Integer = 7
        Private Const StorageDeviceProperty As Integer = 0
        Private Const BusTypeUsb As Integer = 7
        ''' <summary>内蔵とみなすバスの種類（STORAGE_BUS_TYPE の SCSI・ATA・RAID・SAS・SATA・Spaces・NVMe・SCM・UFS）。</summary>
        Private Shared ReadOnly InternalBusTypes As New HashSet(Of Integer) From {1, 3, 8, 10, 11, 16, 17, 18, 19}
        Private Const PropertyStandardQuery As Integer = 0
        Private Const FILE_SHARE_READ As Integer = 1
        Private Const FILE_SHARE_WRITE As Integer = 2
        Private Const OPEN_EXISTING As Integer = 3
        Private Const DRIVE_REMOTE As Integer = 4

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="CreateFileW")>
        Private Shared Function CreateFile(lpFileName As String, dwDesiredAccess As Integer, dwShareMode As Integer, lpSecurityAttributes As IntPtr,
                                           dwCreationDisposition As Integer, dwFlagsAndAttributes As Integer, hTemplateFile As IntPtr) As SafeFileHandle
        End Function

        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Shared Function DeviceIoControl(hDevice As SafeFileHandle, dwIoControlCode As Integer, lpInBuffer As Byte(), nInBufferSize As Integer,
                                                lpOutBuffer As Byte(), nOutBufferSize As Integer, ByRef lpBytesReturned As Integer, lpOverlapped As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, EntryPoint:="GetDriveTypeW")>
        Private Shared Function GetDriveType(lpRootPathName As String) As Integer
        End Function

        Private ReadOnly _log As ILog
        ' ドライブ（C:）→ ボリュームのキー、ボリュームのキー → 並列度
        Private ReadOnly _keys As New ConcurrentDictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly _parallelism As New ConcurrentDictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)

        Public Sub New(Optional log As ILog = Nothing)
            _log = If(log, DirectCast(NullLog.Instance, ILog))
        End Sub

        ''' <summary>ルートのパスから、ボリュームのキー（<see cref="ScanCoordinator"/> の volumeOf）。</summary>
        Public Function VolumeOf(path As String) As String
            If String.IsNullOrEmpty(path) OrElse path.StartsWith("\\", StringComparison.Ordinal) Then Return ScanCoordinator.DefaultVolumeOf(path)
            If path.Length < 2 OrElse path(1) <> ":"c Then Return ScanCoordinator.DefaultVolumeOf(path)
            Return _keys.GetOrAdd(path.Substring(0, 2).ToUpperInvariant(), AddressOf QueryVolumeKey)
        End Function

        ''' <summary>ボリュームのキーから、並列度（<see cref="ScanCoordinator"/> の parallelismOf）。</summary>
        Public Function ParallelismOf(volume As String) As Integer
            If String.IsNullOrEmpty(volume) Then Return ScanCoordinator.DefaultLocalParallelism
            If volume.StartsWith("\\", StringComparison.Ordinal) OrElse volume.StartsWith("remote:", StringComparison.OrdinalIgnoreCase) Then Return NetworkParallelism
            Return _parallelism.GetOrAdd(volume, AddressOf QueryParallelism)
        End Function

        ''' <summary>ドライブ（C:）が、どの物理ディスクにあるか（disk:番号）。ネットワークのドライブは remote:C:。分からなければドライブのまま。</summary>
        Private Function QueryVolumeKey(drive As String) As String
            If GetDriveType(drive & "\") = DRIVE_REMOTE Then Return "remote:" & drive
            Try
                Using handle As SafeFileHandle = Open("\\.\" & drive)
                    ' VOLUME_DISK_EXTENTS: NumberOfDiskExtents（4）+ 詰め物（4）+ DISK_EXTENT（DiskNumber 4 + 詰め物 4 + StartingOffset 8 + ExtentLength 8）…
                    Dim output As Byte() = New Byte(255) {}
                    Dim returned As Integer = 0
                    If Not DeviceIoControl(handle, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, Nothing, 0, output, output.Length, returned, IntPtr.Zero) OrElse returned < 12 Then
                        Throw New Win32Exception(Marshal.GetLastWin32Error())
                    End If
                    If BitConverter.ToInt32(output, 0) < 1 Then Return drive
                    Return "disk:" & BitConverter.ToInt32(output, 8).ToString(Globalization.CultureInfo.InvariantCulture)
                End Using
            Catch ex As Exception When TypeOf ex Is Win32Exception OrElse TypeOf ex Is IOException
                _log.Write(LogLevel.Debug, "ドライブの物理ディスクを調べられないので、ドライブの文字で見分ける: " & drive, ex)
                Return drive
            End Try
        End Function

        ''' <summary>ボリュームのキー（disk:番号・ドライブ）の並列度。シークの遅れがなければ SSD、あれば HDD。</summary>
        Private Function QueryParallelism(volume As String) As Integer
            Dim device As String
            If volume.StartsWith("disk:", StringComparison.OrdinalIgnoreCase) Then
                device = "\\.\PhysicalDrive" & volume.Substring(5)
            ElseIf volume.Length = 2 AndAlso volume(1) = ":"c Then
                device = "\\.\" & volume
            Else
                Return ScanCoordinator.DefaultLocalParallelism
            End If
            Try
                Using handle As SafeFileHandle = Open(device)
                    ' STORAGE_PROPERTY_QUERY: PropertyId（4）・QueryType（4）・AdditionalParameters（1 + 詰め物）
                    Dim input As Byte() = New Byte(11) {}
                    BitConverter.GetBytes(StorageDeviceSeekPenaltyProperty).CopyTo(input, 0)
                    BitConverter.GetBytes(PropertyStandardQuery).CopyTo(input, 4)
                    ' DEVICE_SEEK_PENALTY_DESCRIPTOR: Version（4）・Size（4）・IncursSeekPenalty（1）
                    Dim output As Byte() = New Byte(11) {}
                    Dim returned As Integer = 0
                    If Not DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, input, input.Length, output, output.Length, returned, IntPtr.Zero) OrElse returned < 9 Then
                        Throw New Win32Exception(Marshal.GetLastWin32Error())
                    End If
                    Dim parallelism As Integer = If(output(8) = 0, SsdParallelism, HddParallelism)
                    _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "スキャンの並列度: {0} は {1}（{2}）",
                                                           volume, parallelism, If(output(8) = 0, "SSD", "HDD")))
                    Return parallelism
                End Using
            Catch ex As Exception When TypeOf ex Is Win32Exception OrElse TypeOf ex Is IOException
                _log.Write(LogLevel.Info, "ディスクの種類を調べられないので、既定の並列度にする: " & volume, ex)
                Return ScanCoordinator.DefaultLocalParallelism
            End Try
        End Function

        ''' <summary>
        ''' ドライブ（C:）のディスクのつなぎ方（初回セットアップの既定のチェック。02 §2.2、M1-103）。<c>IOCTL_STORAGE_QUERY_PROPERTY</c> の
        ''' <c>StorageDeviceProperty</c> の BusType で見る。ATA・SCSI・RAID・SAS・SATA・NVMe・記憶域スペースなどは内蔵、USB は USB、
        ''' 仮想ドライブ（クラウドのドライブなど）・そのほか・分からないときは Other（内蔵とみなさない）。
        ''' </summary>
        Friend Shared Function BusOf(drive As String, Optional log As ILog = Nothing) As DriveBus
            Try
                Using handle As SafeFileHandle = Open("\\.\" & drive)
                    Dim input As Byte() = New Byte(11) {}
                    BitConverter.GetBytes(StorageDeviceProperty).CopyTo(input, 0)
                    BitConverter.GetBytes(PropertyStandardQuery).CopyTo(input, 4)
                    ' STORAGE_DEVICE_DESCRIPTOR: Version（4）・Size（4）・DeviceType など（4）・各文字列の位置（4 × 4）・BusType（4。28 バイト目）…
                    Dim output As Byte() = New Byte(1023) {}
                    Dim returned As Integer = 0
                    If Not DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, input, input.Length, output, output.Length, returned, IntPtr.Zero) OrElse returned < 32 Then
                        Throw New Win32Exception(Marshal.GetLastWin32Error())
                    End If
                    Dim bus As Integer = BitConverter.ToInt32(output, 28)
                    If bus = BusTypeUsb Then Return DriveBus.Usb
                    Return If(InternalBusTypes.Contains(bus), DriveBus.Internal, DriveBus.Other)
                End Using
            Catch ex As Exception When TypeOf ex Is Win32Exception OrElse TypeOf ex Is IOException
                If log IsNot Nothing Then log.Write(LogLevel.Debug, "ディスクのつなぎ方を調べられないので、内蔵とみなさない: " & drive, ex)
                Return DriveBus.Other
            End Try
        End Function

        ''' <summary>デバイスを、読み書きの権限なしで開く（問い合わせだけなので、管理者権限は要らない）。</summary>
        Private Shared Function Open(device As String) As SafeFileHandle
            Dim handle As SafeFileHandle = CreateFile(device, 0, FILE_SHARE_READ Or FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero)
            If handle.IsInvalid Then
                Dim errorCode As Integer = Marshal.GetLastWin32Error()
                handle.Dispose()
                Throw New Win32Exception(errorCode)
            End If
            Return handle
        End Function

    End Class

End Namespace
