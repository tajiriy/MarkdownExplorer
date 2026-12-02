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

        ''' <summary>装置の抜き差し（トップレベルのウィンドウに届く）。DBT_DEVICEARRIVAL・DBT_DEVICEREMOVECOMPLETE でドライブが増減する。</summary>
        Friend Const WM_DEVICECHANGE As Integer = &H219
        Friend Const DBT_DEVICEARRIVAL As Integer = &H8000
        Friend Const DBT_DEVICEREMOVECOMPLETE As Integer = &H8004

        ''' <summary>マウスの戻る／進むボタンや、キーボードのブラウザ用のキーから届くコマンド（子のウィンドウから親へ送られる）。</summary>
        Friend Const WM_APPCOMMAND As Integer = &H319
        Friend Const APPCOMMAND_BROWSER_BACKWARD As Integer = 1
        Friend Const APPCOMMAND_BROWSER_FORWARD As Integer = 2
        ''' <summary>lParam の上位の語のうち、コマンドではない部分（どの装置から来たか）。</summary>
        Private Const FAPPCOMMAND_MASK As Integer = &HF000

        ''' <summary>WM_APPCOMMAND の lParam から、コマンド（APPCOMMAND_*）を取り出す（GET_APPCOMMAND_LPARAM）。</summary>
        Friend Shared Function GetAppCommand(lParam As IntPtr) As Integer
            Return CInt((lParam.ToInt64() >> 16) And &HFFFFL) And Not FAPPCOMMAND_MASK
        End Function

    End Class

End Namespace
