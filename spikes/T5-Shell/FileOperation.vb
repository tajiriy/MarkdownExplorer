Imports System.Runtime.InteropServices

''' <summary>
''' IFileOperation（04 §9。ファイル操作は OS 標準の進捗ダイアログ・競合確認ダイアログを使う）。
''' 親フォルダの異なる複数の項目を、1 回の PerformOperations でまとめて処理する（M0-23）。
''' STA のスレッド（UI スレッド）で使う。
''' </summary>
Friend NotInheritable Class FileOperation
    Implements IDisposable

    Friend Const FOF_ALLOWUNDO As UInteger = &H40UI
    Friend Const FOF_NOCONFIRMMKDIR As UInteger = &H200UI
    Friend Const FOFX_ADDUNDORECORD As UInteger = &H20000000UI
    Friend Const FOF_WANTNUKEWARNING As UInteger = &H4000UI

    Private Shared ReadOnly CLSID_FileOperation As New Guid("3AD05575-8857-4850-9277-11B85BDB8E09")
    Private Shared ReadOnly IID_IShellItem As New Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")

    <ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Private Interface IFileOperation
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
        ' 呼ばないので中身は宣言しない（引数として渡すだけ）
    End Interface

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Private Shared Function SHCreateItemFromParsingName(pszPath As String, pbc As IntPtr, ByRef riid As Guid,
                                                        <MarshalAs(UnmanagedType.Interface)> ByRef ppv As IShellItem) As Integer
    End Function

    ''' <summary>SHELLFLAGSTATE（ビットフィールド）。fNoConfirmRecycle は 3 番目のビット（値 4）。</summary>
    <StructLayout(LayoutKind.Sequential)>
    Private Structure SHELLFLAGSTATE
        Public Flags As Integer
    End Structure

    Private Const SSF_NOCONFIRMRECYCLE As UInteger = &H8000UI

    <DllImport("shell32.dll")>
    Private Shared Sub SHGetSettings(ByRef lpsfs As SHELLFLAGSTATE, dwMask As UInteger)
    End Sub

    ''' <summary>
    ''' OS の「ごみ箱へ移動するときに確認しない」の設定（Q16）。True なら確認しない。
    ''' ごみ箱のプロパティの「削除の確認メッセージを表示する」とは向きが逆。
    ''' </summary>
    Friend Shared Function NoConfirmRecycle() As Boolean
        Dim state As New SHELLFLAGSTATE()
        SHGetSettings(state, SSF_NOCONFIRMRECYCLE)
        Return (state.Flags And 4) <> 0
    End Function

    Private _operation As IFileOperation
    Private ReadOnly _items As New List(Of IShellItem)()

    Friend Sub New(owner As IntPtr, flags As UInteger)
        Dim instance As Object = Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_FileOperation))
        _operation = CType(instance, IFileOperation)
        Marshal.ThrowExceptionForHR(_operation.SetOwnerWindow(owner))
        Marshal.ThrowExceptionForHR(_operation.SetOperationFlags(flags))
    End Sub

    Private Function CreateItem(path As String) As IShellItem
        Dim iid As Guid = IID_IShellItem
        Dim item As IShellItem = Nothing
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, iid, item))
        _items.Add(item)
        Return item
    End Function

    Friend Sub QueueCopy(source As String, destinationFolder As String)
        Marshal.ThrowExceptionForHR(_operation.CopyItem(CreateItem(source), CreateItem(destinationFolder), Nothing, IntPtr.Zero))
    End Sub

    Friend Sub QueueDelete(path As String)
        Marshal.ThrowExceptionForHR(_operation.DeleteItem(CreateItem(path), IntPtr.Zero))
    End Sub

    ''' <summary>積んだ操作をまとめて実行する（進捗ダイアログは 1 つ）。取り消された操作があれば True を返す。</summary>
    Friend Function Perform() As Boolean
        Dim hr As Integer = _operation.PerformOperations()
        Dim aborted As Boolean = False
        _operation.GetAnyOperationsAborted(aborted)
        ' 取り消し（COPYENGINE_E_USER_CANCELLED・E_ABORT など）は例外にせず、aborted で知らせる
        If hr < 0 AndAlso Not aborted Then Marshal.ThrowExceptionForHR(hr)
        Return aborted
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each item As IShellItem In _items
            Marshal.ReleaseComObject(item)
        Next
        _items.Clear()
        If _operation IsNot Nothing Then
            Marshal.ReleaseComObject(_operation)
            _operation = Nothing
        End If
    End Sub

End Class
