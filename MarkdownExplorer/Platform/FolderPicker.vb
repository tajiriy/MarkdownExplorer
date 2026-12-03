Imports System.Runtime.InteropServices

Namespace Platform

    ''' <summary>
    ''' フォルダを選ぶ画面（IFileOpenDialog の FOS_PICKFOLDERS。.NET Framework 4.8 の FolderBrowserDialog は古いツリーの画面で、パスを貼り付けられない
    ''' ため。02 §2.2、M1-100a）。UI スレッド（STA）で呼ぶ。シェルの API なので、パスには <c>\\?\</c> を付けない（CLAUDE.md）。
    ''' </summary>
    Friend NotInheritable Class FolderPicker

        Private Sub New()
        End Sub

        Private Const FOS_PICKFOLDERS As UInteger = &H20UI
        Private Const FOS_FORCEFILESYSTEM As UInteger = &H40UI
        Private Const FOS_PATHMUSTEXIST As UInteger = &H800UI
        Private Const SIGDN_FILESYSPATH As UInteger = &H80058000UI
        ''' <summary>利用者が取り消した（HRESULT_FROM_WIN32(ERROR_CANCELLED)）。</summary>
        Private Const HRESULT_CANCELLED As Integer = &H800704C7

        ''' <summary>
        ''' フォルダを選ばせる（取り消したら Nothing）。initialFolder があれば、そこから始める（なければ OS の既定）。ファイルシステムのフォルダだけを選べる。
        ''' </summary>
        Friend Shared Function Pick(owner As IWin32Window, title As String, initialFolder As String) As String
            Dim dialog As IFileOpenDialog = DirectCast(New FileOpenDialogObject(), IFileOpenDialog)
            Try
                Dim options As UInteger
                dialog.GetOptions(options)
                dialog.SetOptions(options Or FOS_PICKFOLDERS Or FOS_FORCEFILESYSTEM Or FOS_PATHMUSTEXIST)
                If Not String.IsNullOrEmpty(title) Then dialog.SetTitle(title)
                If Not String.IsNullOrEmpty(initialFolder) Then
                    Dim folder As IShellItem = Nothing
                    Dim iid As Guid = GetType(IShellItem).GUID
                    If SHCreateItemFromParsingName(initialFolder, IntPtr.Zero, iid, folder) = 0 AndAlso folder IsNot Nothing Then
                        Try
                            dialog.SetFolder(folder)
                        Finally
                            Marshal.ReleaseComObject(folder)
                        End Try
                    End If
                End If
                Dim hr As Integer = dialog.Show(If(owner Is Nothing, IntPtr.Zero, owner.Handle))
                If hr = HRESULT_CANCELLED Then Return Nothing
                Marshal.ThrowExceptionForHR(hr)
                Dim result As IShellItem = Nothing
                dialog.GetResult(result)
                Try
                    Dim name As IntPtr = IntPtr.Zero
                    result.GetDisplayName(SIGDN_FILESYSPATH, name)
                    Try
                        Return Marshal.PtrToStringUni(name)
                    Finally
                        Marshal.FreeCoTaskMem(name)
                    End Try
                Finally
                    Marshal.ReleaseComObject(result)
                End Try
            Finally
                Marshal.ReleaseComObject(dialog)
            End Try
        End Function

        <DllImport("shell32.dll", CharSet:=CharSet.Unicode, PreserveSig:=True)>
        Private Shared Function SHCreateItemFromParsingName(<MarshalAs(UnmanagedType.LPWStr)> pszPath As String, pbc As IntPtr, ByRef riid As Guid,
                                                            <MarshalAs(UnmanagedType.Interface)> ByRef ppv As IShellItem) As Integer
        End Function

        <ComImport(), Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")>
        Private Class FileOpenDialogObject
        End Class

        <ComImport(), Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IFileOpenDialog
            ' IModalWindow
            <PreserveSig()> Function Show(hwndOwner As IntPtr) As Integer
            ' IFileDialog
            Sub SetFileTypes(cFileTypes As UInteger, rgFilterSpec As IntPtr)
            Sub SetFileTypeIndex(iFileType As UInteger)
            Sub GetFileTypeIndex(ByRef piFileType As UInteger)
            Sub Advise(pfde As IntPtr, ByRef pdwCookie As UInteger)
            Sub Unadvise(dwCookie As UInteger)
            Sub SetOptions(fos As UInteger)
            Sub GetOptions(ByRef pfos As UInteger)
            Sub SetDefaultFolder(psi As IShellItem)
            Sub SetFolder(psi As IShellItem)
            Sub GetFolder(ByRef ppsi As IShellItem)
            Sub GetCurrentSelection(ByRef ppsi As IShellItem)
            Sub SetFileName(<MarshalAs(UnmanagedType.LPWStr)> pszName As String)
            Sub GetFileName(ByRef pszName As IntPtr)
            Sub SetTitle(<MarshalAs(UnmanagedType.LPWStr)> pszTitle As String)
            Sub SetOkButtonLabel(<MarshalAs(UnmanagedType.LPWStr)> pszText As String)
            Sub SetFileNameLabel(<MarshalAs(UnmanagedType.LPWStr)> pszLabel As String)
            Sub GetResult(ByRef ppsi As IShellItem)
            Sub AddPlace(psi As IShellItem, fdap As Integer)
            Sub SetDefaultExtension(<MarshalAs(UnmanagedType.LPWStr)> pszDefaultExtension As String)
            Sub Close(hr As Integer)
            Sub SetClientGuid(ByRef guid As Guid)
            Sub ClearClientData()
            Sub SetFilter(pFilter As IntPtr)
            ' IFileOpenDialog
            Sub GetResults(ByRef ppenum As IntPtr)
            Sub GetSelectedItems(ByRef ppsai As IntPtr)
        End Interface

        <ComImport(), Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IShellItem
            Sub BindToHandler(pbc As IntPtr, ByRef bhid As Guid, ByRef riid As Guid, ByRef ppv As IntPtr)
            Sub GetParent(ByRef ppsi As IShellItem)
            Sub GetDisplayName(sigdnName As UInteger, ByRef ppszName As IntPtr)
            Sub GetAttributes(sfgaoMask As UInteger, ByRef psfgaoAttribs As UInteger)
            Sub Compare(psi As IShellItem, hint As UInteger, ByRef piOrder As Integer)
        End Interface

    End Class

End Namespace
