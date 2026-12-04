Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Text
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' コピー・切り取りでクリップボードに入れる形（M3-14）を、標準エクスプローラが読むのと同じ COM の <c>IDataObject</c> を通して確かめる
''' （本物のクリップボードには触れない。標準エクスプローラへの貼り付けは 07 §3 で確かめる）。
''' </summary>
<TestClass>
Public Class FileClipboardTests

    Private Const CF_HDROP As Short = 15

    ''' <summary><c>CF_HDROP</c> にパスの一覧（<c>\\?\</c> を外した形）が、<c>Preferred DropEffect</c> にコピー（1）か切り取り（2）が入る。</summary>
    <TestMethod>
    Public Sub PutsFileListAndDropEffect()
        Dim paths As String() = {"C:\work\a.md", "\\?\C:\work\フォルダ", "\\server\share\b.txt"}
        Dim copied As IDataObject = FileClipboard.CreateDataObject(paths, cut:=False)
        CollectionAssert.AreEqual({"C:\work\a.md", "C:\work\フォルダ", "\\server\share\b.txt"}, ReadFileList(copied))
        Assert.AreEqual(FileClipboard.DropEffectCopy, ReadDropEffect(copied))
        Dim cut As IDataObject = FileClipboard.CreateDataObject(paths, cut:=True)
        Assert.AreEqual(FileClipboard.DropEffectMove, ReadDropEffect(cut))
        Assert.AreEqual(3, ReadFileList(cut).Count)
    End Sub

    ''' <summary>入れる項目がなければ例外（空のクリップボードを作らない）。</summary>
    <TestMethod>
    Public Sub RejectsEmptyList()
        Assert.ThrowsExactly(Of ArgumentException)(Function() FileClipboard.CreateDataObject(New String() {}, cut:=False))
    End Sub

    Private Shared Function HGlobalFormat(id As Short) As FORMATETC
        Return New FORMATETC With {.cfFormat = id, .dwAspect = DVASPECT.DVASPECT_CONTENT, .lindex = -1, .tymed = TYMED.TYMED_HGLOBAL}
    End Function

    Private Shared Function ReadFileList(data As IDataObject) As List(Of String)
        Dim format As FORMATETC = HGlobalFormat(CF_HDROP)
        Dim medium As New STGMEDIUM()
        data.GetData(format, medium)
        Try
            Assert.AreEqual(TYMED.TYMED_HGLOBAL, medium.tymed)
            Dim files As New List(Of String)()
            Dim count As Integer = DragQueryFile(medium.unionmember, &HFFFFFFFFUI, Nothing, 0)
            For index As Integer = 0 To count - 1
                Dim length As Integer = DragQueryFile(medium.unionmember, CUInt(index), Nothing, 0)
                Dim buffer As New StringBuilder(length + 1)
                DragQueryFile(medium.unionmember, CUInt(index), buffer, buffer.Capacity)
                files.Add(buffer.ToString())
            Next
            Return files
        Finally
            ReleaseStgMedium(medium)
        End Try
    End Function

    Private Shared Function ReadDropEffect(data As IDataObject) As Integer
        ' 登録した形式の番号は &HC000 以上なので、FORMATETC の Short には下位 16 ビットをそのまま入れる
        Dim id As UInteger = RegisterClipboardFormat(FileClipboard.PreferredDropEffectFormat)
        Assert.AreNotEqual(0UI, id)
        Dim format As FORMATETC = HGlobalFormat(BitConverter.ToInt16(BitConverter.GetBytes(id), 0))
        Dim medium As New STGMEDIUM()
        data.GetData(format, medium)
        Try
            Assert.IsTrue(GlobalSize(medium.unionmember).ToUInt64() >= 4UL)
            Dim pointer As IntPtr = GlobalLock(medium.unionmember)
            Assert.AreNotEqual(IntPtr.Zero, pointer)
            Try
                Return Marshal.ReadInt32(pointer)
            Finally
                GlobalUnlock(medium.unionmember)
            End Try
        Finally
            ReleaseStgMedium(medium)
        End Try
    End Function

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, EntryPoint:="DragQueryFileW")>
    Private Shared Function DragQueryFile(drop As IntPtr, index As UInteger, file As StringBuilder, size As Integer) As Integer
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode, EntryPoint:="RegisterClipboardFormatW")>
    Private Shared Function RegisterClipboardFormat(name As String) As UInteger
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GlobalLock(handle As IntPtr) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GlobalUnlock(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GlobalSize(handle As IntPtr) As UIntPtr
    End Function

    <DllImport("ole32.dll")>
    Private Shared Sub ReleaseStgMedium(ByRef medium As STGMEDIUM)
    End Sub

End Class
