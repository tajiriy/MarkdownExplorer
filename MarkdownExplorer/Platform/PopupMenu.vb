Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' アプリの項目だけの右クリックメニュー（OS 標準のメニューを出せない選択のとき。親フォルダの違う複数など。02 §5.5。M3-27）。OS 標準のメニューと
    ''' 同じ見た目・操作にするため、WinForms の ContextMenuStrip ではなく、Win32 のポップアップメニュー（<c>TrackPopupMenuEx</c>）で出す。UI スレッドで使う。
    ''' </summary>
    Friend NotInheritable Class PopupMenu
        Implements IDisposable

        Private _menu As IntPtr

        Friend Sub New()
            _menu = CreatePopupMenu()
            If _menu = IntPtr.Zero Then Throw New ComponentModel.Win32Exception()
        End Sub

        ''' <summary>項目を末尾に足す（id は 1 以上。enabled が False なら薄く出して選べなくする）。</summary>
        Friend Sub Add(id As Integer, text As String, Optional enabled As Boolean = True)
            If id <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(id), "番号は 1 以上にします。")
            If Not AppendMenu(_menu, MF_STRING Or If(enabled, 0UI, MF_GRAYED), New UIntPtr(CUInt(id)), text) Then Throw New ComponentModel.Win32Exception()
        End Sub

        ''' <summary>区切り線を末尾に足す。</summary>
        Friend Sub AddSeparator()
            AppendMenu(_menu, MF_SEPARATOR, UIntPtr.Zero, Nothing)
        End Sub

        ''' <summary>メニューを出し、選ばれた番号を返す（取り消しなら 0）。出す前に持ち主のウィンドウを前面に出す（TrackPopupMenu の決まり）。</summary>
        Friend Function Track(owner As IntPtr, screenX As Integer, screenY As Integer) As Integer
            SetForegroundWindow(owner)
            ' 閉じた後に WM_NULL を送る（SetForegroundWindow の後の TrackPopupMenu の決まり。送らないと、まれに次のメニューがすぐ閉じる）
            Dim command As Integer = TrackPopupMenuEx(_menu, TPM_RETURNCMD Or TPM_RIGHTBUTTON, screenX, screenY, owner, IntPtr.Zero)
            PostMessage(owner, WM_NULL, IntPtr.Zero, IntPtr.Zero)
            Return command
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If _menu <> IntPtr.Zero Then
                DestroyMenu(_menu)
                _menu = IntPtr.Zero
            End If
        End Sub

        Private Const MF_STRING As UInteger = &H0UI
        Private Const MF_GRAYED As UInteger = &H1UI
        Private Const MF_SEPARATOR As UInteger = &H800UI
        Private Const TPM_RETURNCMD As UInteger = &H100UI
        Private Const TPM_RIGHTBUTTON As UInteger = &H2UI

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function CreatePopupMenu() As IntPtr
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function DestroyMenu(hMenu As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", CharSet:=CharSet.Unicode, EntryPoint:="AppendMenuW", ExactSpelling:=True, SetLastError:=True)>
        Private Shared Function AppendMenu(hMenu As IntPtr, flags As UInteger, newItem As UIntPtr, text As String) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function TrackPopupMenuEx(hMenu As IntPtr, uFlags As UInteger, x As Integer, y As Integer, hwnd As IntPtr, lptpm As IntPtr) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Shared Function SetForegroundWindow(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        Private Const WM_NULL As Integer = &H0

        <DllImport("user32.dll")>
        Private Shared Function PostMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

    End Class

End Namespace
