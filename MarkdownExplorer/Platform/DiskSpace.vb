Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' 空き容量（すべて展開・zip の中の項目のコピーの前の確かめ。02 §5.6。04 §15。M4-109。サイドバーのドライブ・共有の 2 段目。02 §4.1。M4-260）。
    ''' <c>GetDiskFreeSpaceExW</c> に、場所の根（<c>C:\</c>・<c>\\server\share\</c>）を渡す。ネットワークの場所では止まりうるので、UI スレッドの外で呼ぶ。
    ''' </summary>
    Friend NotInheritable Class DiskSpace

        Private Sub New()
        End Sub

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, EntryPoint:="GetDriveTypeW")>
        Private Shared Function GetDriveType(lpRootPathName As String) As UInteger
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GetThreadErrorMode() As UInteger
        End Function

        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Shared Function SetThreadErrorMode(dwNewMode As UInteger, ByRef lpOldMode As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Private Const DRIVE_CDROM As UInteger = 5UI
        Private Const SEM_FAILCRITICALERRORS As UInteger = &H1UI

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="GetDiskFreeSpaceExW")>
        Private Shared Function GetDiskFreeSpaceEx(lpDirectoryName As String, ByRef lpFreeBytesAvailableToCaller As ULong, ByRef lpTotalNumberOfBytes As ULong,
                                                   ByRef lpTotalNumberOfFreeBytes As ULong) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>
        ''' folder のある場所で、この利用者が使える空き容量（バイト。クォータを引いたもの）。分からなければ（形の違うパス・読めない）Nothing（記録は呼び出し側）。
        ''' </summary>
        Friend Shared Function FreeBytes(folder As String) As Long?
            If String.IsNullOrEmpty(folder) Then Return Nothing
            Dim root As String
            Try
                root = IO.Path.GetPathRoot(folder)
            Catch ex As ArgumentException
                Return Nothing
            End Try
            If String.IsNullOrEmpty(root) Then Return Nothing
            If Not root.EndsWith("\", StringComparison.Ordinal) Then root &= "\"
            Dim available As ULong
            Dim total As ULong
            Dim free As ULong
            If Not GetDiskFreeSpaceEx(root, available, total, free) Then Return Nothing
            Return CLng(Math.Min(available, CULng(Long.MaxValue)))
        End Function

        ''' <summary>
        ''' サイドバーのドライブ・共有の項目 root（<c>C:\</c>・<c>\\server\share</c>）の、この利用者が使える空きと合計（02 §4.1。M4-260）。取れない
        ''' （メディアのないドライブ・切断・アクセス拒否・合計が 0）ときと、CD・DVD のドライブ（書き込んだメディアはいつも空き 0 と返る）は Nothing。
        ''' 取れなかったときの Win32 のエラー番号を errorCode に返す（取れた・CD・DVD なら 0。記録は呼び出し側）。メディアのないドライブでも OS のエラーの窓
        ''' （「ドライブにディスクがありません」）を出さないよう、このスレッドのエラーモードに SEM_FAILCRITICALERRORS を足して呼び、終えたら戻す。
        ''' 止まりうるので、UI スレッドの外で呼ぶ。
        ''' </summary>
        Friend Shared Function SpaceOf(root As String, ByRef errorCode As Integer) As DriveSpace
            errorCode = 0
            If String.IsNullOrEmpty(root) Then Return Nothing
            Dim directory As String = If(root.EndsWith("\", StringComparison.Ordinal), root, root & "\")
            Dim previous As UInteger
            Dim changed As Boolean = SetThreadErrorMode(GetThreadErrorMode() Or SEM_FAILCRITICALERRORS, previous)
            Try
                If GetDriveType(directory) = DRIVE_CDROM Then Return Nothing
                Dim available As ULong
                Dim total As ULong
                Dim free As ULong
                If Not GetDiskFreeSpaceEx(directory, available, total, free) Then
                    errorCode = Marshal.GetLastWin32Error()
                    Return Nothing
                End If
                Return DriveSpace.FromQuery(available, total)
            Finally
                If changed Then
                    Dim ignored As UInteger
                    SetThreadErrorMode(previous, ignored)
                End If
            End Try
        End Function

    End Class

End Namespace
