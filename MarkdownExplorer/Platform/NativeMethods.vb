Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>Win32 API（Unicode 版）の宣言。Windows 連携の実装（Platform）だけから使う。</summary>
    Friend NotInheritable Class NativeMethods

        Private Sub New()
        End Sub

        ''' <summary>最小化・最大化の前の状態に戻す。</summary>
        Friend Const SW_RESTORE As Integer = 9

        <DllImport("user32.dll")>
        Friend Shared Function ShowWindow(hWnd As IntPtr, nCmdShow As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

    End Class

End Namespace
