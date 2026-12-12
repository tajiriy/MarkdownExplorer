Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes

' T12: 実体のないもの（FileGroupDescriptorW + FileContents）と画像の受け渡しに使う宣言。

<ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
Friend Interface IStorage
    Sub CreateStream(<MarshalAs(UnmanagedType.LPWStr)> name As String, mode As Integer, reserved1 As Integer, reserved2 As Integer, ByRef stream As IStream)
    Sub OpenStream(<MarshalAs(UnmanagedType.LPWStr)> name As String, reserved1 As IntPtr, mode As Integer, reserved2 As Integer, ByRef stream As IStream)
    Sub CreateStorage(<MarshalAs(UnmanagedType.LPWStr)> name As String, mode As Integer, reserved1 As Integer, reserved2 As Integer, ByRef storage As IStorage)
    Sub OpenStorage(<MarshalAs(UnmanagedType.LPWStr)> name As String, priority As IntPtr, mode As Integer, exclude As IntPtr, reserved As Integer, ByRef storage As IStorage)
    Sub CopyTo(excludeCount As Integer, excludeIids As IntPtr, excludeNames As IntPtr, destination As IStorage)
    Sub MoveElementTo(<MarshalAs(UnmanagedType.LPWStr)> name As String, destination As IStorage, <MarshalAs(UnmanagedType.LPWStr)> newName As String, flags As Integer)
    Sub Commit(flags As Integer)
    Sub Revert()
    Sub EnumElements(reserved1 As Integer, reserved2 As IntPtr, reserved3 As Integer, ByRef enumerator As IntPtr)
    Sub DestroyElement(<MarshalAs(UnmanagedType.LPWStr)> name As String)
    Sub RenameElement(<MarshalAs(UnmanagedType.LPWStr)> oldName As String, <MarshalAs(UnmanagedType.LPWStr)> newName As String)
    Sub SetElementTimes(<MarshalAs(UnmanagedType.LPWStr)> name As String, created As IntPtr, accessed As IntPtr, modified As IntPtr)
    Sub SetClass(ByRef clsid As Guid)
    Sub SetStateBits(bits As Integer, mask As Integer)
    Sub Stat(ByRef stat As ComTypes.STATSTG, flags As Integer)
End Interface

<ComImport, Guid("0000000a-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
Friend Interface ILockBytes
End Interface

Friend Module NativeMethods

    Friend Const DV_E_FORMATETC As Integer = &H80040064
    Friend Const DV_E_TYMED As Integer = &H80040069
    Friend Const DV_E_LINDEX As Integer = &H80040068
    Friend Const E_NOTIMPL As Integer = &H80004001
    Friend Const E_UNEXPECTED As Integer = &H8000FFFF
    Friend Const OLE_E_ADVISENOTSUPPORTED As Integer = &H80040003

    Friend Const STGM_READ As Integer = 0
    Friend Const STGM_WRITE As Integer = 1
    Friend Const STGM_READWRITE As Integer = 2
    Friend Const STGM_SHARE_EXCLUSIVE As Integer = &H10
    Friend Const STGM_CREATE As Integer = &H1000
    Friend Const STGFMT_STORAGE As Integer = 0
    Friend Const CF_DIB As Short = 8

    Friend ReadOnly IID_IStorage As New Guid("0000000b-0000-0000-C000-000000000046")

    <DllImport("ole32.dll")>
    Friend Function CreateStreamOnHGlobal(hGlobal As IntPtr, deleteOnRelease As Boolean, ByRef stream As IStream) As Integer
    End Function

    <DllImport("ole32.dll")>
    Friend Function CreateILockBytesOnHGlobal(hGlobal As IntPtr, deleteOnRelease As Boolean, ByRef lockBytes As ILockBytes) As Integer
    End Function

    <DllImport("ole32.dll")>
    Friend Function StgCreateDocfileOnILockBytes(lockBytes As ILockBytes, mode As Integer, reserved As Integer, ByRef storage As IStorage) As Integer
    End Function

    <DllImport("ole32.dll", CharSet:=CharSet.Unicode)>
    Friend Function StgCreateStorageEx(name As String, mode As Integer, format As Integer, attributes As Integer, options As IntPtr, security As IntPtr,
                                       ByRef iid As Guid, <MarshalAs(UnmanagedType.Interface)> ByRef storage As IStorage) As Integer
    End Function

    <DllImport("ole32.dll")>
    Friend Function OleSetClipboard(data As IDataObject) As Integer
    End Function

    <DllImport("ole32.dll")>
    Friend Function OleGetClipboard(ByRef data As IDataObject) As Integer
    End Function

    <DllImport("ole32.dll")>
    Friend Function CoMarshalInterface(stream As IStream, ByRef iid As Guid, unknown As IntPtr, destContext As Integer, reserved As IntPtr, flags As Integer) As Integer
    End Function

    <DllImport("ole32.dll")>
    Friend Function CoUnmarshalInterface(stream As IStream, ByRef iid As Guid, ByRef result As IntPtr) As Integer
    End Function

    Friend ReadOnly IID_IDataObject As New Guid("0000010e-0000-0000-C000-000000000046")

    <DllImport("ole32.dll")>
    Friend Sub ReleaseStgMedium(ByRef medium As STGMEDIUM)
    End Sub

    <DllImport("kernel32.dll")>
    Friend Function GlobalAlloc(flags As Integer, size As IntPtr) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Friend Function GlobalLock(handle As IntPtr) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Friend Function GlobalUnlock(handle As IntPtr) As Boolean
    End Function

    <DllImport("kernel32.dll")>
    Friend Function GlobalSize(handle As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Friend Function RegisterClipboardFormat(name As String) As Integer
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Friend Function GetClipboardFormatName(format As Integer, name As Text.StringBuilder, size As Integer) As Integer
    End Function

    Friend ReadOnly CfDescriptorW As Short = ToCf(RegisterClipboardFormat("FileGroupDescriptorW"))
    Friend ReadOnly CfContents As Short = ToCf(RegisterClipboardFormat("FileContents"))
    Friend ReadOnly CfPng As Short = ToCf(RegisterClipboardFormat("PNG"))

    ''' <summary>登録した形の番号（0xC000〜0xFFFF）を FORMATETC の Short にする（そのままの CShort はあふれる）。</summary>
    Friend Function ToCf(value As Integer) As Short
        Return If(value > Short.MaxValue, CShort(value - 65536), CShort(value))
    End Function

    ''' <summary>bytes を入れた HGLOBAL（GMEM_MOVEABLE）。</summary>
    Friend Function ToHGlobal(bytes As Byte()) As IntPtr
        Dim handle As IntPtr = GlobalAlloc(&H2, New IntPtr(Math.Max(1, bytes.Length)))
        Dim pointer As IntPtr = GlobalLock(handle)
        Marshal.Copy(bytes, 0, pointer, bytes.Length)
        GlobalUnlock(handle)
        Return handle
    End Function

    ''' <summary>HGLOBAL の中身。</summary>
    Friend Function FromHGlobal(handle As IntPtr) As Byte()
        Dim size As Integer = CInt(GlobalSize(handle).ToInt64())
        Dim bytes(size - 1) As Byte
        Dim pointer As IntPtr = GlobalLock(handle)
        Try
            Marshal.Copy(pointer, bytes, 0, size)
        Finally
            GlobalUnlock(handle)
        End Try
        Return bytes
    End Function

    ''' <summary>形の名前（登録した形は名前、ほかは番号）。</summary>
    Friend Function FormatName(format As Short) As String
        Dim builder As New Text.StringBuilder(256)
        Dim id As Integer = format And &HFFFF
        If GetClipboardFormatName(id, builder, builder.Capacity) > 0 Then Return builder.ToString()
        Return "#" & id.ToString(Globalization.CultureInfo.InvariantCulture)
    End Function

End Module
