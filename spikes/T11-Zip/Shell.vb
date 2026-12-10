Imports System.Runtime.InteropServices

    ''' <summary>IFileOperation の最小の口（本体の Platform\ShellFileOperation.vb と同じ宣言）。</summary>
    <ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IFileOperation
        <PreserveSig> Function Advise(pfops As IntPtr, ByRef pdwCookie As UInteger) As Integer
        <PreserveSig> Function Unadvise(dwCookie As UInteger) As Integer
        <PreserveSig> Function SetOperationFlags(dwOperationFlags As UInteger) As Integer
        <PreserveSig> Function SetProgressMessage(<MarshalAs(UnmanagedType.LPWStr)> pszMessage As String) As Integer
        <PreserveSig> Function SetProgressDialog(popd As IntPtr) As Integer
        <PreserveSig> Function SetProperties(pproparray As IntPtr) As Integer
        <PreserveSig> Function SetOwnerWindow(hwndOwner As IntPtr) As Integer
        <PreserveSig> Function ApplyPropertiesToItem(psiItem As IntPtr) As Integer
        <PreserveSig> Function ApplyPropertiesToItems(punkItems As IntPtr) As Integer
        <PreserveSig> Function RenameItem(psiItem As IShellItem, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String, pfopsItem As IntPtr) As Integer
        <PreserveSig> Function RenameItems(pUnkItems As IntPtr, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String) As Integer
        <PreserveSig> Function MoveItem(psiItem As IShellItem, psiDestinationFolder As IShellItem, <MarshalAs(UnmanagedType.LPWStr)> pszNewName As String, pfopsItem As IntPtr) As Integer
        <PreserveSig> Function MoveItems(punkItems As IntPtr, psiDestinationFolder As IShellItem) As Integer
        <PreserveSig> Function CopyItem(psiItem As IShellItem, psiDestinationFolder As IShellItem, <MarshalAs(UnmanagedType.LPWStr)> pszCopyName As String, pfopsItem As IntPtr) As Integer
        <PreserveSig> Function CopyItems(punkItems As IntPtr, psiDestinationFolder As IShellItem) As Integer
        <PreserveSig> Function DeleteItem(psiItem As IShellItem, pfopsItem As IntPtr) As Integer
        <PreserveSig> Function DeleteItems(punkItems As IntPtr) As Integer
        <PreserveSig> Function NewItem(psiDestinationFolder As IShellItem, dwFileAttributes As UInteger, <MarshalAs(UnmanagedType.LPWStr)> pszName As String,
                                       <MarshalAs(UnmanagedType.LPWStr)> pszTemplateName As String, pfopsItem As IntPtr) As Integer
        <PreserveSig> Function PerformOperations() As Integer
        <PreserveSig> Function GetAnyOperationsAborted(<MarshalAs(UnmanagedType.Bool)> ByRef pfAnyOperationsAborted As Boolean) As Integer
    End Interface

    <ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IShellItem
        <PreserveSig> Function BindToHandler(pbc As IntPtr, ByRef bhid As Guid, ByRef riid As Guid, ByRef ppv As IntPtr) As Integer
        <PreserveSig> Function GetParent(ByRef ppsi As IShellItem) As Integer
        <PreserveSig> Function GetDisplayName(sigdnName As UInteger, ByRef ppszName As IntPtr) As Integer
        <PreserveSig> Function GetAttributes(sfgaoMask As UInteger, ByRef psfgaoAttribs As UInteger) As Integer
        <PreserveSig> Function Compare(psi As IShellItem, hint As UInteger, ByRef piOrder As Integer) As Integer
    End Interface

    ''' <summary>シェルの項目とファイル操作を、結果の HRESULT で返す（例外にしない。検証の記録のため）。</summary>
    Friend NotInheritable Class Shell

        Friend Const FOF_NO_UI As UInteger = &H614UI
        Friend Const FOF_ALLOWUNDO As UInteger = &H40UI
        Friend Const SIGDN_DESKTOPABSOLUTEPARSING As UInteger = &H80028000UI
        Friend Const SIGDN_FILESYSPATH As UInteger = &H80058000UI
        Friend Const SFGAO_FOLDER As UInteger = &H20000000UI
        Friend Const SFGAO_FILESYSTEM As UInteger = &H40000000UI
        Friend Const SFGAO_STREAM As UInteger = &H400000UI

        Private Shared ReadOnly CLSID_FileOperation As New Guid("3AD05575-8857-4850-9277-11B85BDB8E09")
        Private Shared ReadOnly IID_IShellItem As New Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
        Private Shared Function SHCreateItemFromParsingName(pszPath As String, pbc As IntPtr, ByRef riid As Guid,
                                                            <MarshalAs(UnmanagedType.Interface)> ByRef ppv As IShellItem) As Integer
        End Function

        ''' <summary>path のシェルの項目（作れなければ Nothing。hr に結果）。</summary>
        Friend Shared Function TryCreateItem(path As String, ByRef hr As Integer) As IShellItem
            Dim iid As Guid = IID_IShellItem
            Dim item As IShellItem = Nothing
            hr = SHCreateItemFromParsingName(path, IntPtr.Zero, iid, item)
            Return If(hr >= 0, item, Nothing)
        End Function

        Friend Shared Function DisplayName(item As IShellItem, sigdn As UInteger) As String
            Dim pointer As IntPtr = IntPtr.Zero
            Dim hr As Integer = item.GetDisplayName(sigdn, pointer)
            If hr < 0 Then Return String.Format("(hr 0x{0:X8})", hr)
            Try
                Return Marshal.PtrToStringUni(pointer)
            Finally
                Marshal.FreeCoTaskMem(pointer)
            End Try
        End Function

        Friend Shared Function Attributes(item As IShellItem) As UInteger
            Dim value As UInteger = 0
            item.GetAttributes(SFGAO_FOLDER Or SFGAO_FILESYSTEM Or SFGAO_STREAM, value)
            Return value
        End Function

        ''' <summary>build で積んだ操作を行い、「hr=…, aborted=…」を返す。積むときの失敗も返す。</summary>
        Friend Shared Function Run(flags As UInteger, build As Func(Of IFileOperation, Integer)) As String
            Dim operation As IFileOperation = CType(Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_FileOperation)), IFileOperation)
            Try
                operation.SetOperationFlags(flags)
                Dim queued As Integer = build(operation)
                If queued < 0 Then Return String.Format("積めない hr=0x{0:X8}", queued)
                Dim hr As Integer = operation.PerformOperations()
                Dim aborted As Boolean = False
                operation.GetAnyOperationsAborted(aborted)
                Return String.Format("hr=0x{0:X8} aborted={1}", hr, aborted)
            Finally
                Marshal.ReleaseComObject(operation)
            End Try
        End Function

    End Class

