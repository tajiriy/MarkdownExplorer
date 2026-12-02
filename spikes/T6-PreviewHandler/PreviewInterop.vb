Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Text

''' <summary>
''' OS のプレビューハンドラのホストに使う COM のインターフェイスと Win32 API（Unicode 版）の宣言（T6）。
''' COM のインターフェイスは、vtable の順番どおりにメソッドを並べる。
''' </summary>
Friend NotInheritable Class PreviewInterop

    Private Sub New()
    End Sub

    ''' <summary>shellex の下でプレビューハンドラを表すキー（IPreviewHandler の IID と同じ）。</summary>
    Friend Const PreviewHandlerKey As String = "{8895b1c6-b41f-4c1c-a562-0d564250836f}"
    Friend Shared ReadOnly IID_IPreviewHandler As New Guid("8895b1c6-b41f-4c1c-a562-0d564250836f")
    Friend Shared ReadOnly IID_IShellItem As New Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")

    Friend Const CLSCTX_LOCAL_SERVER As UInteger = &H4UI
    Friend Const STGM_READ As Integer = &H0
    Friend Const STGM_SHARE_DENY_NONE As Integer = &H40
    Friend Const ASSOCF_INIT_DEFAULTTOSTAR As UInteger = &H4UI
    Friend Const ASSOCSTR_SHELLEXTENSION As Integer = 16
    Friend Const GR_GDIOBJECTS As UInteger = 0UI
    Friend Const GR_USEROBJECTS As UInteger = 1UI

    <StructLayout(LayoutKind.Sequential)>
    Friend Structure RECT
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer

        Friend Sub New(bounds As Drawing.Rectangle)
            Left = bounds.Left
            Top = bounds.Top
            Right = bounds.Right
            Bottom = bounds.Bottom
        End Sub
    End Structure

    <ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IPreviewHandler
        <PreserveSig> Function SetWindow(hwnd As IntPtr, ByRef prc As RECT) As Integer
        <PreserveSig> Function SetRect(ByRef prc As RECT) As Integer
        <PreserveSig> Function DoPreview() As Integer
        <PreserveSig> Function Unload() As Integer
        <PreserveSig> Function SetFocus() As Integer
        <PreserveSig> Function QueryFocus(ByRef phwnd As IntPtr) As Integer
        ''' <summary>pmsg は MSG 構造体へのポインタ（スパイクでは呼ばない）。</summary>
        <PreserveSig> Function TranslateAccelerator(pmsg As IntPtr) As Integer
    End Interface

    <ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IInitializeWithFile
        <PreserveSig> Function Initialize(<MarshalAs(UnmanagedType.LPWStr)> pszFilePath As String, grfMode As Integer) As Integer
    End Interface

    <ComImport, Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IInitializeWithItem
        ''' <summary>psi は IShellItem のポインタ。プロセスをまたぐときの受け渡しは、OS のプロキシが行う。</summary>
        <PreserveSig> Function Initialize(psi As IntPtr, grfMode As Integer) As Integer
    End Interface

    <ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IInitializeWithStream
        <PreserveSig> Function Initialize(pstream As IStream, grfMode As Integer) As Integer
    End Interface

    <DllImport("ole32.dll", ExactSpelling:=True)>
    Friend Shared Function CoCreateInstance(ByRef rclsid As Guid, pUnkOuter As IntPtr, dwClsContext As UInteger, ByRef riid As Guid,
                                            <MarshalAs(UnmanagedType.IUnknown)> ByRef ppv As Object) As Integer
    End Function

    <DllImport("shlwapi.dll", CharSet:=CharSet.Unicode, EntryPoint:="AssocQueryStringW", ExactSpelling:=True)>
    Friend Shared Function AssocQueryString(flags As UInteger, str As Integer, pszAssoc As String, pszExtra As String,
                                            pszOut As StringBuilder, ByRef pcchOut As UInteger) As Integer
    End Function

    <DllImport("shlwapi.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Friend Shared Function SHCreateStreamOnFileEx(pszFile As String, grfMode As Integer, dwAttributes As Integer, <MarshalAs(UnmanagedType.Bool)> fCreate As Boolean,
                                                  pstmTemplate As IntPtr, ByRef ppstm As IStream) As Integer
    End Function

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Friend Shared Function SHCreateItemFromParsingName(pszPath As String, pbc As IntPtr, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
    End Function

    Friend Delegate Function EnumWindowsProc(hwnd As IntPtr, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean

    <DllImport("user32.dll")>
    Friend Shared Function EnumChildWindows(hwndParent As IntPtr, lpEnumFunc As EnumWindowsProc, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode, EntryPoint:="GetClassNameW", ExactSpelling:=True)>
    Friend Shared Function GetClassName(hWnd As IntPtr, lpClassName As StringBuilder, nMaxCount As Integer) As Integer
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetWindowThreadProcessId(hWnd As IntPtr, ByRef lpdwProcessId As UInteger) As UInteger
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function IsWindowVisible(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetWindowRect(hWnd As IntPtr, ByRef lpRect As RECT) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetParent(hWnd As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetGuiResources(hProcess As IntPtr, uiFlags As UInteger) As UInteger
    End Function

End Class
