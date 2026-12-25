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

        ''' <summary>WNetGetConnection の結果: 成功。</summary>
        Friend Const NO_ERROR As Integer = 0
        ''' <summary>WNetGetConnection の結果: 覚えている接続だが、今はつながっていない（共有の名前は返る）。</summary>
        Friend Const ERROR_CONNECTION_UNAVAIL As Integer = 1201
        ''' <summary>WNetGetConnection の結果: バッファーが足りない（必要な長さが返る）。</summary>
        Friend Const ERROR_MORE_DATA As Integer = 234

        ''' <summary>割り当てたドライブ（<c>Z:</c>）の共有の名前（<c>\\server\share</c>）を返す（M1-91）。ネットワークを引くことがあるので、UI スレッドからは呼ばない。</summary>
        <DllImport("mpr.dll", CharSet:=CharSet.Unicode, EntryPoint:="WNetGetConnectionW")>
        Friend Shared Function WNetGetConnection(localName As String, remoteName As System.Text.StringBuilder, ByRef length As Integer) As Integer
        End Function

        ''' <summary>変換中の文字列（ImmGetCompositionString の GCS_COMPSTR）。</summary>
        Private Const GCS_COMPSTR As Integer = &H8

        <DllImport("imm32.dll")>
        Private Shared Function ImmGetContext(hWnd As IntPtr) As IntPtr
        End Function

        <DllImport("imm32.dll")>
        Private Shared Function ImmReleaseContext(hWnd As IntPtr, hIMC As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("imm32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function ImmGetCompositionStringW(hIMC As IntPtr, index As Integer, buffer As IntPtr, length As Integer) As Integer
        End Function

        ''' <summary>
        ''' ウィンドウで日本語入力の変換中か（変換中の文字列がある。02 §3.1 の「変換の確定後に検索する」。M1-84）。入力の文脈がなければ False。
        ''' </summary>
        Friend Shared Function IsComposing(hWnd As IntPtr) As Boolean
            Dim context As IntPtr = ImmGetContext(hWnd)
            If context = IntPtr.Zero Then Return False
            Try
                Return ImmGetCompositionStringW(context, GCS_COMPSTR, IntPtr.Zero, 0) > 0
            Finally
                ImmReleaseContext(hWnd, context)
            End Try
        End Function

        Private Const LVM_SETITEMSTATE As Integer = &H1000 + 43
        Private Const LVIS_SELECTED As Integer = &H2

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure LVITEM
            Public mask As Integer
            Public iItem As Integer
            Public iSubItem As Integer
            Public state As Integer
            Public stateMask As Integer
            Public pszText As IntPtr
            Public cchTextMax As Integer
            Public iImage As Integer
            Public lParam As IntPtr
            Public iIndent As Integer
            Public iGroupId As Integer
            Public cColumns As Integer
            Public puColumns As IntPtr
            Public piColFmt As IntPtr
            Public iGroup As Integer
        End Structure

        <DllImport("user32.dll", EntryPoint:="SendMessageW")>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As LVITEM) As IntPtr
        End Function

        Private Const LVM_GETEDITCONTROL As Integer = &H1000 + 24
        Private Const EM_SETSEL As Integer = &HB1

        <DllImport("user32.dll", EntryPoint:="SendMessageW")>
        Friend Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        End Function

        Private Const WM_VSCROLL As Integer = &H115
        Private Const SB_LINEUP As Integer = 0
        Private Const SB_LINEDOWN As Integer = 1

        ''' <summary>window（リストビュー・ツリービュー）を 1 行スクロールする（down なら下へ。ドラッグを端へ寄せたとき。02 §5.4。M4-156）。</summary>
        Friend Shared Sub ScrollLine(window As IntPtr, down As Boolean)
            SendMessage(window, WM_VSCROLL, New IntPtr(If(down, SB_LINEDOWN, SB_LINEUP)), IntPtr.Zero)
        End Sub

        ''' <summary>リストビューの、名前を編集している窓（編集していなければ IntPtr.Zero。M3-16）。</summary>
        Friend Shared Function GetListViewEditControl(listView As IntPtr) As IntPtr
            Return SendMessage(listView, LVM_GETEDITCONTROL, IntPtr.Zero, IntPtr.Zero)
        End Function

        ''' <summary>リストビューの名前を編集している窓で、先頭から length 文字を選ぶ（編集していなければ何もしない。M3-16）。</summary>
        Friend Shared Sub SelectListViewEditText(listView As IntPtr, length As Integer)
            Dim editControl As IntPtr = GetListViewEditControl(listView)
            If editControl = IntPtr.Zero Then Return
            SendMessage(editControl, EM_SETSEL, IntPtr.Zero, New IntPtr(length))
        End Sub

        Private Const EM_SETCUEBANNER As Integer = &H1501

        <DllImport("user32.dll", EntryPoint:="SendMessageW", CharSet:=CharSet.Unicode)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As String) As IntPtr
        End Function

        ''' <summary>
        ''' 1 行の入力欄が空のときに薄い字で出す説明（EM_SETCUEBANNER。コモンコントロール 6 が要る）。showWhenFocused なら、フォーカスがあっても
        ''' 打つまで出しておく。M4-77。
        ''' </summary>
        Friend Shared Sub SetCueBanner(editControl As IntPtr, text As String, showWhenFocused As Boolean)
            SendMessage(editControl, EM_SETCUEBANNER, New IntPtr(If(showWhenFocused, 1, 0)), If(text, ""))
        End Sub

        Private Const WM_QUERYUISTATE As Integer = &H129
        Private Const UISF_HIDEFOCUS As Integer = &H1

        ''' <summary>
        ''' 窓がフォーカスの枠（点線）を出す状態か（WM_QUERYUISTATE。マウスだけで操作している間は出さない。OS が描く枠と同じ決まりで、自分で描く枠を
        ''' 出す。M4-34a）。
        ''' </summary>
        Friend Shared Function ShowsFocusCues(hWnd As IntPtr) As Boolean
            Return (SendMessage(hWnd, WM_QUERYUISTATE, IntPtr.Zero, IntPtr.Zero).ToInt64() And UISF_HIDEFOCUS) = 0
        End Function

        ''' <summary>
        ''' リストビューの項目 index（-1 ならすべての項目）の選択を、1 回のメッセージで付ける・外す（LVM_SETITEMSTATE。仮想リストで 10 万件を全選択しても
        ''' 1 件ずつ送らない。M1-98）。
        ''' </summary>
        Friend Shared Sub SetListViewSelection(listView As IntPtr, index As Integer, selected As Boolean)
            Dim item As New LVITEM With {.stateMask = LVIS_SELECTED, .state = If(selected, LVIS_SELECTED, 0)}
            SendMessage(listView, LVM_SETITEMSTATE, New IntPtr(index), item)
        End Sub

        Private Const LVM_GETSELECTIONMARK As Integer = &H1000 + 66
        Private Const LVM_SETSELECTIONMARK As Integer = &H1000 + 67

        ''' <summary>リストビューの、Shift での範囲の選択の起点の行（なければ -1）。</summary>
        Friend Shared Function GetListViewSelectionMark(listView As IntPtr) As Integer
            Dim mark As Long = SendMessage(listView, LVM_GETSELECTIONMARK, IntPtr.Zero, IntPtr.Zero).ToInt64()
            Return If(mark < 0 OrElse mark > Integer.MaxValue, -1, CInt(mark))
        End Function

        ''' <summary>リストビューの、Shift での範囲の選択の起点を index の行にする。</summary>
        Friend Shared Sub SetListViewSelectionMark(listView As IntPtr, index As Integer)
            SendMessage(listView, LVM_SETSELECTIONMARK, IntPtr.Zero, New IntPtr(index))
        End Sub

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

        ''' <summary>OS の OEM コードページ（日本語の Windows では 932。zip の名前の読み方。02 §5.6。M4-106）。</summary>
        <DllImport("kernel32.dll")>
        Friend Shared Function GetOEMCP() As UInteger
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

        ' ---- 複数のファイルで使う宣言（M4-360a。同じ API の宣言を 1 か所にまとめた） ----

        <DllImport("user32.dll")>
        Friend Shared Function IsWindowVisible(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        ''' <summary>ドライブの種類（Win32 の戻りは <c>UINT</c>。5 が CD-ROM、4 がネットワーク）。</summary>
        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, EntryPoint:="GetDriveTypeW")>
        Friend Shared Function GetDriveType(lpRootPathName As String) As UInteger
        End Function

        <DllImport("kernel32.dll")>
        Friend Shared Function GlobalAlloc(flags As UInteger, size As UIntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Friend Shared Function GlobalLock(handle As IntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Friend Shared Function GlobalUnlock(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll")>
        Friend Shared Function GlobalSize(handle As IntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Friend Shared Function GlobalFree(handle As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Friend Shared Function CreatePopupMenu() As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Friend Shared Function DestroyMenu(hMenu As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Friend Shared Function TrackPopupMenuEx(hMenu As IntPtr, uFlags As UInteger, x As Integer, y As Integer, hwnd As IntPtr, lptpm As IntPtr) As Integer
        End Function

        <DllImport("user32.dll")>
        Friend Shared Function SetForegroundWindow(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll")>
        Friend Shared Function PostMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

    End Class

End Namespace
