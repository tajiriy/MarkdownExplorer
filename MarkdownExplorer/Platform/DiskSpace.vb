Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' 空き容量（すべて展開・zip の中の項目のコピーの前の確かめ。02 §5.6。04 §15。M4-109）。<c>GetDiskFreeSpaceExW</c> に、場所の根（<c>C:\</c>・
    ''' <c>\\server\share\</c>）を渡す。ネットワークの場所では止まりうるので、UI スレッドの外で呼ぶ。
    ''' </summary>
    Friend NotInheritable Class DiskSpace

        Private Sub New()
        End Sub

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

    End Class

End Namespace
