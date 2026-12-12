Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' アプリの右クリックメニュー（一覧の項目・空いた所。02 §5.5。M3-27・M4-70）。OS 標準のメニューと同じ見た目・操作にするため、WinForms の
    ''' ContextMenuStrip ではなく、Win32 のポップアップメニュー（<c>TrackPopupMenuEx</c>）で出す。サブメニュー（<see cref="AddSubmenu"/>）も作れる。UI スレッドで使う。
    ''' </summary>
    Friend NotInheritable Class PopupMenu
        Implements IDisposable

        Private _menu As IntPtr

        ''' <summary>このメニューに付けたサブメニュー（親のメニューを壊すと一緒に壊れるので、自分では壊さない）。</summary>
        Private ReadOnly _submenus As New List(Of PopupMenu)()

        ''' <summary>サブメニューとして親に付けたか（付けたら、親が壊す）。</summary>
        Private _attached As Boolean

        Friend Sub New()
            _menu = CreatePopupMenu()
            If _menu = IntPtr.Zero Then Throw New ComponentModel.Win32Exception()
        End Sub

        ''' <summary>
        ''' サブメニューを末尾に足し、項目を足すためのメニューを返す（text はサブメニューの見出し）。返したメニューは、この親を Dispose すると一緒に壊れる。
        ''' </summary>
        Friend Function AddSubmenu(text As String) As PopupMenu
            Dim child As New PopupMenu()
            If Not AppendMenu(_menu, MF_POPUP, New UIntPtr(CUInt(child._menu.ToInt64())), text) Then
                child.Dispose()
                Throw New ComponentModel.Win32Exception()
            End If
            child._attached = True
            _submenus.Add(child)
            Return child
        End Function

        ''' <summary>項目を末尾に足す（id は 1 以上。enabled が False なら薄く出して選べなくする）。</summary>
        Friend Sub Add(id As Integer, text As String, Optional enabled As Boolean = True)
            If id <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(id), "番号は 1 以上にします。")
            If Not AppendMenu(_menu, MF_STRING Or If(enabled, 0UI, MF_GRAYED), New UIntPtr(CUInt(id)), text) Then Throw New ComponentModel.Win32Exception()
        End Sub

        ''' <summary>番号 id の項目を既定（太字）にする（右ボタンのドラッグのメニュー。02 §5.4。M4-156）。</summary>
        Friend Sub SetDefault(id As Integer)
            SetMenuDefaultItem(_menu, CUInt(id), 0UI)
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
            ' 親に付けたサブメニューは、親の DestroyMenu で一緒に壊れる（二度壊さない）
            If _menu <> IntPtr.Zero AndAlso Not _attached Then DestroyMenu(_menu)
            _menu = IntPtr.Zero
            For Each child As PopupMenu In _submenus
                child._menu = IntPtr.Zero
            Next
            _submenus.Clear()
        End Sub

        Private Const MF_STRING As UInteger = &H0UI
        Private Const MF_POPUP As UInteger = &H10UI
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
        Private Shared Function SetMenuDefaultItem(hMenu As IntPtr, item As UInteger, byPosition As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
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
