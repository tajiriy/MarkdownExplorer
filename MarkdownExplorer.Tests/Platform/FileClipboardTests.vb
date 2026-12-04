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

    ''' <summary>
    ''' 貼り付けで読む（M3-15）: 入れた形をそのまま読める。ほかのアプリが入れたもの（COM の IDataObject だけを持つ。クリップボードから読むときと
    ''' 同じく、WinForms が HGLOBAL から読み直す）も読める。切り取りだけが移動で、標準エクスプローラのコピー（コピー + リンク = 5）はコピー。
    ''' </summary>
    <TestMethod>
    Public Sub ReadsFilesAndEffect()
        Dim paths As String() = {"C:\work\a.md", "C:\work\フォルダ"}
        Dim own As ClipboardFiles = FileClipboard.Read(FileClipboard.CreateDataObject(paths, cut:=True))
        CollectionAssert.AreEqual(paths, own.Paths.ToList())
        Assert.IsTrue(own.Move)
        Dim foreign As New System.Windows.Forms.DataObject(New ComOnlyDataObject(FileClipboard.CreateDataObject(paths, cut:=True)))
        Dim read As ClipboardFiles = FileClipboard.Read(foreign)
        CollectionAssert.AreEqual(paths, read.Paths.ToList())
        Assert.IsTrue(read.Move)
        Assert.IsFalse(FileClipboard.Read(New System.Windows.Forms.DataObject(New ComOnlyDataObject(FileClipboard.CreateDataObject(paths, cut:=False)))).Move)
        ' 標準エクスプローラのコピー（5）・効果なしはコピー
        Assert.IsFalse(FileClipboard.Read(WithEffect(paths, BitConverter.GetBytes(5))).Move)
        Assert.IsFalse(FileClipboard.Read(WithEffect(paths, Nothing)).Move)
        Assert.IsTrue(FileClipboard.Read(WithEffect(paths, BitConverter.GetBytes(2))).Move)
        ' ファイルがなければ Nothing
        Assert.IsNull(FileClipboard.Read(New System.Windows.Forms.DataObject(System.Windows.Forms.DataFormats.UnicodeText, "text")))
        Assert.IsNull(FileClipboard.Read(Nothing))
    End Sub

    Private Shared Function WithEffect(paths As String(), effect As Byte()) As System.Windows.Forms.DataObject
        Dim data As New System.Windows.Forms.DataObject()
        data.SetData(System.Windows.Forms.DataFormats.FileDrop, paths)
        If effect IsNot Nothing Then data.SetData(FileClipboard.PreferredDropEffectFormat, New IO.MemoryStream(effect))
        Return data
    End Function

    ''' <summary>COM の IDataObject だけを持つ入れ物（ほかのアプリがクリップボードに入れたものと同じく、WinForms が HGLOBAL から読む）。</summary>
    Private NotInheritable Class ComOnlyDataObject
        Implements IDataObject

        Private ReadOnly _inner As IDataObject

        Public Sub New(inner As IDataObject)
            _inner = inner
        End Sub

        Public Function DAdvise(ByRef pFormatetc As FORMATETC, advf As ADVF, adviseSink As IAdviseSink, ByRef connection As Integer) As Integer Implements IDataObject.DAdvise
            Return _inner.DAdvise(pFormatetc, advf, adviseSink, connection)
        End Function

        Public Sub DUnadvise(connection As Integer) Implements IDataObject.DUnadvise
            _inner.DUnadvise(connection)
        End Sub

        Public Function EnumDAdvise(ByRef enumAdvise As IEnumSTATDATA) As Integer Implements IDataObject.EnumDAdvise
            Return _inner.EnumDAdvise(enumAdvise)
        End Function

        Public Function EnumFormatEtc(direction As DATADIR) As IEnumFORMATETC Implements IDataObject.EnumFormatEtc
            Return _inner.EnumFormatEtc(direction)
        End Function

        Public Function GetCanonicalFormatEtc(ByRef formatIn As FORMATETC, ByRef formatOut As FORMATETC) As Integer Implements IDataObject.GetCanonicalFormatEtc
            Return _inner.GetCanonicalFormatEtc(formatIn, formatOut)
        End Function

        Public Sub GetData(ByRef format As FORMATETC, ByRef medium As STGMEDIUM) Implements IDataObject.GetData
            _inner.GetData(format, medium)
        End Sub

        Public Sub GetDataHere(ByRef format As FORMATETC, ByRef medium As STGMEDIUM) Implements IDataObject.GetDataHere
            _inner.GetDataHere(format, medium)
        End Sub

        Public Function QueryGetData(ByRef format As FORMATETC) As Integer Implements IDataObject.QueryGetData
            Return _inner.QueryGetData(format)
        End Function

        Public Sub SetData(ByRef formatIn As FORMATETC, ByRef medium As STGMEDIUM, release As Boolean) Implements IDataObject.SetData
            _inner.SetData(formatIn, medium, release)
        End Sub

    End Class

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
