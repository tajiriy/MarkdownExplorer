Imports System.Runtime.InteropServices
Imports ComTypes = System.Runtime.InteropServices.ComTypes

' T12: 実体のあるファイルを、標準エクスプローラと同じ形（シェルのデータオブジェクト〔SHCreateDataObject〕・SHDoDragDrop・OS が作るドラッグの絵）で渡す。
' 本体のアプリでの確かめ（ドラッグの絵と添え書き・右ボタンのドラッグ。M4-199a）に使う。
Friend NotInheritable Class ShellDrag

    Private Sub New()
    End Sub

    Private Const DROPEFFECT_COPY As Integer = 1
    Private Const DROPEFFECT_MOVE As Integer = 2
    Private Const DROPEFFECT_LINK As Integer = 4

    Private Shared ReadOnly CLSID_DragDropHelper As New Guid("4657278A-411B-11D2-839A-00C04FD918D0")

    ''' <summary>paths（同じフォルダの項目）をドラッグする（コピー・移動・リンクを許す）。返すのは SHDoDragDrop が返した動き。</summary>
    Friend Shared Function Run(owner As IntPtr, paths As IList(Of String), log As Action(Of String)) As Integer
        Dim folder As String = IO.Path.GetDirectoryName(paths(0))
        Dim folderPidl As IntPtr = IntPtr.Zero
        Dim itemPidls As New List(Of IntPtr)()
        Dim helper As IDragSourceHelper = Nothing
        Try
            Dim attributes As UInteger = 0
            Marshal.ThrowExceptionForHR(SHParseDisplayName(folder, IntPtr.Zero, folderPidl, 0UI, attributes))
            For Each path As String In paths
                Dim pidl As IntPtr = IntPtr.Zero
                Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, pidl, 0UI, attributes))
                itemPidls.Add(pidl)
            Next
            Dim children As IntPtr() = itemPidls.Select(Function(pidl) ILFindLastID(pidl)).ToArray()
            Dim iid As Guid = IID_IDataObject
            Dim data As ComTypes.IDataObject = Nothing
            Marshal.ThrowExceptionForHR(SHCreateDataObject(folderPidl, CUInt(children.Length), children, Nothing, iid, data))
            ' 既定のドラッグの絵（窓を渡さないと、OS がデータの中身からアイコンと数の絵を作る）
            helper = DirectCast(Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_DragDropHelper)), IDragSourceHelper)
            Dim point As New NativePoint With {.X = Windows.Forms.Cursor.Position.X, .Y = Windows.Forms.Cursor.Position.Y}
            Dim hr As Integer = helper.InitializeFromWindow(IntPtr.Zero, point, data)
            log("ドラッグの絵を用意した: hr=" & hr.ToString("X8", Globalization.CultureInfo.InvariantCulture))
            Dim effect As Integer = 0
            hr = SHDoDragDrop(owner, data, IntPtr.Zero, DROPEFFECT_COPY Or DROPEFFECT_MOVE Or DROPEFFECT_LINK, effect)
            log("SHDoDragDrop: hr=" & hr.ToString("X8", Globalization.CultureInfo.InvariantCulture) & " effect=" & effect.ToString(Globalization.CultureInfo.InvariantCulture))
            Return effect
        Finally
            If helper IsNot Nothing Then Marshal.ReleaseComObject(helper)
            For Each pidl As IntPtr In itemPidls
                Marshal.FreeCoTaskMem(pidl)
            Next
            If folderPidl <> IntPtr.Zero Then Marshal.FreeCoTaskMem(folderPidl)
        End Try
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativePoint
        Public X As Integer
        Public Y As Integer
    End Structure

    ''' <summary>ドラッグの絵を作る OS の部品（<c>IDragSourceHelper</c>。並びは vtable の順のまま）。</summary>
    <ComImport, Guid("DE5BF786-477A-11D2-839D-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Private Interface IDragSourceHelper
        <PreserveSig>
        Function InitializeFromBitmap(dragImage As IntPtr, data As ComTypes.IDataObject) As Integer
        <PreserveSig>
        Function InitializeFromWindow(hwnd As IntPtr, ByRef point As NativePoint, data As ComTypes.IDataObject) As Integer
    End Interface

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Private Shared Function SHParseDisplayName(name As String, bindContext As IntPtr, ByRef pidl As IntPtr, attributesIn As UInteger, ByRef attributesOut As UInteger) As Integer
    End Function

    <DllImport("shell32.dll")>
    Private Shared Function ILFindLastID(pidl As IntPtr) As IntPtr
    End Function

    <DllImport("shell32.dll")>
    Private Shared Function SHCreateDataObject(folder As IntPtr, count As UInteger, <MarshalAs(UnmanagedType.LPArray)> children As IntPtr(), inner As ComTypes.IDataObject,
                                               ByRef iid As Guid, <MarshalAs(UnmanagedType.Interface)> ByRef result As ComTypes.IDataObject) As Integer
    End Function

    <DllImport("shell32.dll")>
    Private Shared Function SHDoDragDrop(owner As IntPtr, data As ComTypes.IDataObject, dropSource As IntPtr, allowed As Integer, ByRef effect As Integer) As Integer
    End Function

End Class
