Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports System.Text
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.Win32.SafeHandles

Namespace Platform

    ''' <summary>
    ''' 簡易編集の保存で使う Windows の呼び出し（02 §7.7、04 §7.4。M4-55）: シンボリックリンクのリンク先のパス（<c>GetFinalPathNameByHandle</c>）と、
    ''' 未保存の変更があるときに OS のシャットダウンの画面に出す理由（<c>ShutdownBlockReasonCreate</c>）。
    ''' </summary>
    Friend NotInheritable Class EditingNativeMethods

        Private Sub New()
        End Sub

        Private Const FILE_READ_ATTRIBUTES As UInteger = &H80UI
        Private Const FILE_SHARE_ALL As UInteger = &H7UI
        Private Const OPEN_EXISTING As UInteger = 3UI
        Private Const FILE_FLAG_BACKUP_SEMANTICS As UInteger = &H2000000UI
        Private Const FILE_NAME_NORMALIZED As UInteger = 0UI

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
        Private Shared Function CreateFileW(fileName As String, desiredAccess As UInteger, shareMode As UInteger, securityAttributes As IntPtr,
                                            creationDisposition As UInteger, flagsAndAttributes As UInteger, templateFile As IntPtr) As SafeFileHandle
        End Function

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
        Private Shared Function GetFinalPathNameByHandleW(file As SafeFileHandle, path As StringBuilder, length As UInteger, flags As UInteger) As UInteger
        End Function

        <DllImport("user32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
        Private Shared Function ShutdownBlockReasonCreate(hWnd As IntPtr, reason As String) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function ShutdownBlockReasonDestroy(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>
        ''' path（リンクをたどった後の）最後のパス（<c>\\?\</c> を外した形。UNC は <c>\\server\share\…</c>）。求められなければ Nothing。呼んだスレッドで
        ''' ファイルを開くので、UI スレッドからは呼ばず、関所を通す。
        ''' </summary>
        Friend Shared Function FinalPath(path As String) As String
            Using handle As SafeFileHandle = CreateFileW(LongPath.ToExtended(path), FILE_READ_ATTRIBUTES, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                                                         FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero)
                If handle.IsInvalid Then Return Nothing
                Dim buffer As New StringBuilder(1024)
                Dim length As UInteger = GetFinalPathNameByHandleW(handle, buffer, CUInt(buffer.Capacity), FILE_NAME_NORMALIZED)
                If length = 0 Then Return Nothing
                If length >= buffer.Capacity Then
                    buffer = New StringBuilder(CInt(length) + 1)
                    length = GetFinalPathNameByHandleW(handle, buffer, CUInt(buffer.Capacity), FILE_NAME_NORMALIZED)
                    If length = 0 OrElse length >= buffer.Capacity Then Return Nothing
                End If
                Dim result As String = buffer.ToString()
                If result.StartsWith("\\?\UNC\", StringComparison.OrdinalIgnoreCase) Then Return "\\" & result.Substring(8)
                If result.StartsWith("\\?\", StringComparison.Ordinal) Then Return result.Substring(4)
                Return result
            End Using
        End Function

        ''' <summary>OS のシャットダウンの画面に出す理由を付ける（付けられなければ False。記録は呼び出し側）。</summary>
        Friend Shared Function SetShutdownReason(window As IWin32Window, reason As String) As Boolean
            Return ShutdownBlockReasonCreate(window.Handle, reason)
        End Function

        ''' <summary>OS のシャットダウンの画面に出す理由を外す。</summary>
        Friend Shared Sub ClearShutdownReason(window As IWin32Window)
            ShutdownBlockReasonDestroy(window.Handle)
        End Sub

    End Class

End Namespace
