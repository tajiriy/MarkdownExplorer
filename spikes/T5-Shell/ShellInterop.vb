Imports System.Runtime.InteropServices
Imports System.Text

''' <summary>
''' シェル連携に使う COM のインターフェイスと Win32 API（Unicode 版）の宣言（T5）。
''' COM のインターフェイスは、vtable の順番どおりにメソッドを並べる（派生のインターフェイスも基底のメソッドから並べ直す）。
''' </summary>
Friend NotInheritable Class ShellInterop

    Private Sub New()
    End Sub

    Friend Shared ReadOnly IID_IShellFolder As New Guid("000214E6-0000-0000-C000-000000000046")
    Friend Shared ReadOnly IID_IContextMenu As New Guid("000214E4-0000-0000-C000-000000000046")

    Friend Const CMF_NORMAL As UInteger = &H0UI
    Friend Const CMF_EXPLORE As UInteger = &H4UI
    Friend Const CMF_CANRENAME As UInteger = &H10UI
    Friend Const CMF_EXTENDEDVERBS As UInteger = &H100UI
    Friend Const CMIC_MASK_UNICODE As UInteger = &H4000UI
    Friend Const CMIC_MASK_PTINVOKE As UInteger = &H20000000UI
    Friend Const GCS_VERBW As UInteger = &H4UI
    Friend Const TPM_RETURNCMD As UInteger = &H100UI
    Friend Const TPM_RIGHTBUTTON As UInteger = &H2UI
    Friend Const SW_SHOWNORMAL As Integer = 1
    Friend Const MIIM_STRING As UInteger = &H40UI
    Friend Const MIIM_ID As UInteger = &H2UI
    Friend Const MIIM_SUBMENU As UInteger = &H4UI
    Friend Const MIIM_FTYPE As UInteger = &H100UI
    Friend Const MFT_SEPARATOR As UInteger = &H800UI

    <ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IShellFolder
        <PreserveSig> Function ParseDisplayName(hwnd As IntPtr, pbc As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszDisplayName As String,
                                                ByRef pchEaten As UInteger, ByRef ppidl As IntPtr, ByRef pdwAttributes As UInteger) As Integer
        <PreserveSig> Function EnumObjects(hwnd As IntPtr, grfFlags As Integer, ByRef ppenumIDList As IntPtr) As Integer
        <PreserveSig> Function BindToObject(pidl As IntPtr, pbc As IntPtr, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
        <PreserveSig> Function BindToStorage(pidl As IntPtr, pbc As IntPtr, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
        <PreserveSig> Function CompareIDs(lParam As IntPtr, pidl1 As IntPtr, pidl2 As IntPtr) As Integer
        <PreserveSig> Function CreateViewObject(hwndOwner As IntPtr, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
        <PreserveSig> Function GetAttributesOf(cidl As UInteger, <MarshalAs(UnmanagedType.LPArray)> apidl As IntPtr(), ByRef rgfInOut As UInteger) As Integer
        <PreserveSig> Function GetUIObjectOf(hwndOwner As IntPtr, cidl As UInteger, <MarshalAs(UnmanagedType.LPArray)> apidl As IntPtr(),
                                             ByRef riid As Guid, rgfReserved As IntPtr, ByRef ppv As IntPtr) As Integer
    End Interface

    <ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IContextMenu
        <PreserveSig> Function QueryContextMenu(hmenu As IntPtr, indexMenu As UInteger, idCmdFirst As UInteger, idCmdLast As UInteger, uFlags As UInteger) As Integer
        <PreserveSig> Function InvokeCommand(ByRef pici As CMINVOKECOMMANDINFOEX) As Integer
        <PreserveSig> Function GetCommandString(idCmd As UIntPtr, uType As UInteger, pReserved As IntPtr, pszName As StringBuilder, cchMax As UInteger) As Integer
    End Interface

    <ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IContextMenu2
        <PreserveSig> Function QueryContextMenu(hmenu As IntPtr, indexMenu As UInteger, idCmdFirst As UInteger, idCmdLast As UInteger, uFlags As UInteger) As Integer
        <PreserveSig> Function InvokeCommand(ByRef pici As CMINVOKECOMMANDINFOEX) As Integer
        <PreserveSig> Function GetCommandString(idCmd As UIntPtr, uType As UInteger, pReserved As IntPtr, pszName As StringBuilder, cchMax As UInteger) As Integer
        <PreserveSig> Function HandleMenuMsg(uMsg As UInteger, wParam As IntPtr, lParam As IntPtr) As Integer
    End Interface

    <ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IContextMenu3
        <PreserveSig> Function QueryContextMenu(hmenu As IntPtr, indexMenu As UInteger, idCmdFirst As UInteger, idCmdLast As UInteger, uFlags As UInteger) As Integer
        <PreserveSig> Function InvokeCommand(ByRef pici As CMINVOKECOMMANDINFOEX) As Integer
        <PreserveSig> Function GetCommandString(idCmd As UIntPtr, uType As UInteger, pReserved As IntPtr, pszName As StringBuilder, cchMax As UInteger) As Integer
        <PreserveSig> Function HandleMenuMsg(uMsg As UInteger, wParam As IntPtr, lParam As IntPtr) As Integer
        <PreserveSig> Function HandleMenuMsg2(uMsg As UInteger, wParam As IntPtr, lParam As IntPtr, ByRef plResult As IntPtr) As Integer
    End Interface

    ''' <summary>CMINVOKECOMMANDINFOEX。ANSI の文字列の欄は使わないので IntPtr にしておく（Unicode の欄に渡す）。</summary>
    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Friend Structure CMINVOKECOMMANDINFOEX
        Public cbSize As Integer
        Public fMask As UInteger
        Public hwnd As IntPtr
        Public lpVerb As IntPtr
        Public lpParameters As IntPtr
        Public lpDirectory As IntPtr
        Public nShow As Integer
        Public dwHotKey As UInteger
        Public hIcon As IntPtr
        Public lpTitle As IntPtr
        Public lpVerbW As IntPtr
        Public lpParametersW As IntPtr
        Public lpDirectoryW As IntPtr
        Public lpTitleW As IntPtr
        Public ptInvoke As POINT
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Friend Structure POINT
        Public X As Integer
        Public Y As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Friend Structure MENUITEMINFO
        Public cbSize As Integer
        Public fMask As UInteger
        Public fType As UInteger
        Public fState As UInteger
        Public wID As UInteger
        Public hSubMenu As IntPtr
        Public hbmpChecked As IntPtr
        Public hbmpUnchecked As IntPtr
        Public dwItemData As IntPtr
        Public dwTypeData As IntPtr
        Public cch As UInteger
        Public hbmpItem As IntPtr
    End Structure

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Friend Shared Function SHParseDisplayName(pszName As String, pbc As IntPtr, ByRef ppidl As IntPtr, sfgaoIn As UInteger, ByRef psfgaoOut As UInteger) As Integer
    End Function

    <DllImport("shell32.dll", ExactSpelling:=True)>
    Friend Shared Function SHBindToParent(pidl As IntPtr, ByRef riid As Guid, <MarshalAs(UnmanagedType.Interface)> ByRef ppv As IShellFolder, ByRef ppidlLast As IntPtr) As Integer
    End Function

    <DllImport("shell32.dll", ExactSpelling:=True)>
    Friend Shared Sub ILFree(pidl As IntPtr)
    End Sub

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
    Friend Shared Function GetMenuItemCount(hMenu As IntPtr) As Integer
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function SetForegroundWindow(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode, EntryPoint:="GetMenuItemInfoW", ExactSpelling:=True)>
    Friend Shared Function GetMenuItemInfo(hMenu As IntPtr, item As UInteger, <MarshalAs(UnmanagedType.Bool)> fByPosition As Boolean, ByRef lpmii As MENUITEMINFO) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ' SHGetFileInfo（M0-24・M0-25）
    Friend Const SHGFI_SMALLICON As UInteger = &H1UI
    Friend Const SHGFI_USEFILEATTRIBUTES As UInteger = &H10UI
    Friend Const SHGFI_ICON As UInteger = &H100UI
    Friend Const SHGFI_TYPENAME As UInteger = &H400UI

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Friend Structure SHFILEINFO
        Public hIcon As IntPtr
        Public iIcon As Integer
        Public dwAttributes As UInteger
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=260)> Public szDisplayName As String
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=80)> Public szTypeName As String
    End Structure

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, EntryPoint:="SHGetFileInfoW", ExactSpelling:=True)>
    Friend Shared Function SHGetFileInfo(pszPath As String, dwFileAttributes As UInteger, ByRef psfi As SHFILEINFO, cbFileInfo As UInteger, uFlags As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function DestroyIcon(hIcon As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

End Class
