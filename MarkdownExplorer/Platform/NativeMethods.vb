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

        ''' <summary>プロセスのメモリの量（GetProcessMemoryInfo の PROCESS_MEMORY_COUNTERS_EX）。PrivateUsage がプライベートバイト。</summary>
        <StructLayout(LayoutKind.Sequential)>
        Friend Structure PROCESS_MEMORY_COUNTERS_EX
            Public cb As Integer
            Public PageFaultCount As Integer
            Public PeakWorkingSetSize As UIntPtr
            Public WorkingSetSize As UIntPtr
            Public QuotaPeakPagedPoolUsage As UIntPtr
            Public QuotaPagedPoolUsage As UIntPtr
            Public QuotaPeakNonPagedPoolUsage As UIntPtr
            Public QuotaNonPagedPoolUsage As UIntPtr
            Public PagefileUsage As UIntPtr
            Public PeakPagefileUsage As UIntPtr
            Public PrivateUsage As UIntPtr
        End Structure

        <DllImport("kernel32.dll", EntryPoint:="K32GetProcessMemoryInfo", SetLastError:=True)>
        Private Shared Function GetProcessMemoryInfo(process As IntPtr, ByRef counters As PROCESS_MEMORY_COUNTERS_EX, size As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GetCurrentProcess() As IntPtr
        End Function

        ''' <summary>
        ''' このプロセスのプライベートバイト（01 §7.1 のメモリの測り方。M1-83b）。Process.PrivateMemorySize64 はすべてのプロセスの情報を取り直すので、
        ''' 何度も見るときはこちらを使う。
        ''' </summary>
        Friend Shared Function PrivateBytes() As Long
            Dim counters As New PROCESS_MEMORY_COUNTERS_EX With {.cb = Marshal.SizeOf(GetType(PROCESS_MEMORY_COUNTERS_EX))}
            If Not GetProcessMemoryInfo(GetCurrentProcess(), counters, counters.cb) Then Throw New ComponentModel.Win32Exception(Marshal.GetLastWin32Error())
            Return CLng(counters.PrivateUsage.ToUInt64())
        End Function

    End Class

End Namespace
