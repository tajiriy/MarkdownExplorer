Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ComTypes = System.Runtime.InteropServices.ComTypes

''' <summary>
''' ほかのアプリの入力を受ける <c>DropPayload.WriteVirtual</c>（実体のないものの書き出し。S-24・T-12。M4-323）を、元のアプリの代わりの偽の
''' <c>IDataObject</c> と一時フォルダで確かめる（画面は出さない）。
''' </summary>
<TestClass>
Public Class DropPayloadVirtualTests

    ''' <summary>FileContents を lindex ごとに HGLOBAL で渡す、元のアプリの代わり。contents にない番号は、渡せない（<c>DV_E_FORMATETC</c>）。</summary>
    Private NotInheritable Class FakeSource
        Inherits DataObject
        Implements ComTypes.IDataObject

        Private Const GMEM_MOVEABLE_ZEROINIT As UInteger = &H42UI

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalAlloc(flags As UInteger, size As UIntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalLock(handle As IntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalUnlock(handle As IntPtr) As Boolean
        End Function

        Friend ReadOnly Contents As New Dictionary(Of Integer, Byte())()

        Public Overloads Sub GetData(ByRef format As ComTypes.FORMATETC, ByRef medium As ComTypes.STGMEDIUM) Implements ComTypes.IDataObject.GetData
            Dim bytes As Byte() = Nothing
            If Not Contents.TryGetValue(format.lindex, bytes) Then Throw New COMException("渡せない", &H80040064)
            Dim handle As IntPtr = GlobalAlloc(GMEM_MOVEABLE_ZEROINIT, New UIntPtr(CUInt(Math.Max(bytes.Length, 1))))
            Dim pointer As IntPtr = GlobalLock(handle)
            Marshal.Copy(bytes, 0, pointer, bytes.Length)
            GlobalUnlock(handle)
            medium = New ComTypes.STGMEDIUM With {.tymed = ComTypes.TYMED.TYMED_HGLOBAL, .unionmember = handle, .pUnkForRelease = Nothing}
        End Sub

        Public Sub GetDataHere(ByRef format As ComTypes.FORMATETC, ByRef medium As ComTypes.STGMEDIUM) Implements ComTypes.IDataObject.GetDataHere
            Throw New NotImplementedException()
        End Sub

        Public Function QueryGetData(ByRef format As ComTypes.FORMATETC) As Integer Implements ComTypes.IDataObject.QueryGetData
            Return 0
        End Function

        Public Function GetCanonicalFormatEtc(ByRef formatIn As ComTypes.FORMATETC, ByRef formatOut As ComTypes.FORMATETC) As Integer Implements ComTypes.IDataObject.GetCanonicalFormatEtc
            Throw New NotImplementedException()
        End Function

        Public Overloads Sub SetData(ByRef formatIn As ComTypes.FORMATETC, ByRef medium As ComTypes.STGMEDIUM, release As Boolean) Implements ComTypes.IDataObject.SetData
            Throw New NotImplementedException()
        End Sub

        Public Function EnumFormatEtc(direction As ComTypes.DATADIR) As ComTypes.IEnumFORMATETC Implements ComTypes.IDataObject.EnumFormatEtc
            Throw New NotImplementedException()
        End Function

        Public Function DAdvise(ByRef pFormatetc As ComTypes.FORMATETC, advf As ComTypes.ADVF, adviseSink As ComTypes.IAdviseSink, ByRef connection As Integer) As Integer Implements ComTypes.IDataObject.DAdvise
            Throw New NotImplementedException()
        End Function

        Public Sub DUnadvise(connection As Integer) Implements ComTypes.IDataObject.DUnadvise
            Throw New NotImplementedException()
        End Sub

        Public Function EnumDAdvise(ByRef enumAdvise As ComTypes.IEnumSTATDATA) As Integer Implements ComTypes.IDataObject.EnumDAdvise
            Throw New NotImplementedException()
        End Function

    End Class

    Private Shared Function NewFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Private Shared Function Bytes(text As String) As Byte()
        Return System.Text.Encoding.UTF8.GetBytes(text)
    End Function

    ''' <summary>ファイル・フォルダ・入れ子のファイルを、名前の整え方どおりに一時フォルダへ書き出す。</summary>
    <TestMethod>
    Public Sub WritesFilesAndFolders()
        Dim folder As String = NewFolder()
        Try
            Dim source As New FakeSource()
            source.Contents(0) = Bytes("hello")
            source.Contents(2) = Bytes("nested")
            Dim payload As DropPayload = DropPayload.ForVirtual(source, {
                New DroppedEntry(0, "a.txt", False, 5),
                New DroppedEntry(1, "sub", True, Nothing),
                New DroppedEntry(2, "sub\b.txt", False, 6)})
            Dim result As VirtualWriteResult = payload.WriteVirtual(Path.Combine(folder, "out"), NullLog.Instance)
            Assert.AreEqual(0, result.Failed.Count)
            Assert.AreEqual("hello", File.ReadAllText(Path.Combine(folder, "out", "a.txt")))
            Assert.AreEqual("nested", File.ReadAllText(Path.Combine(folder, "out", "sub", "b.txt")))
            CollectionAssert.AreEquivalent(New String() {Path.Combine(folder, "out", "a.txt"), Path.Combine(folder, "out", "sub")}, result.TopLevel)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>元のアプリが中身を渡さない項目は、失敗に入れて、ほかは書く（書きかけを残さない）。</summary>
    <TestMethod>
    Public Sub FailsItemsTheSourceDoesNotProvide()
        Dim folder As String = NewFolder()
        Try
            Dim source As New FakeSource()
            source.Contents(1) = Bytes("ok")
            Dim payload As DropPayload = DropPayload.ForVirtual(source, {
                New DroppedEntry(0, "missing.txt", False, 3),
                New DroppedEntry(1, "ok.txt", False, 2)})
            Dim result As VirtualWriteResult = payload.WriteVirtual(Path.Combine(folder, "out"), NullLog.Instance)
            CollectionAssert.AreEqual(New String() {"missing.txt"}, result.Failed)
            Assert.IsFalse(File.Exists(Path.Combine(folder, "out", "missing.txt")))
            Assert.IsTrue(File.Exists(Path.Combine(folder, "out", "ok.txt")))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>項目が多すぎる・大きさの合計が上限を超えるときは、何も書かずに IOException（UI スレッドを長く止めない。S-24）。</summary>
    <TestMethod>
    Public Sub RefusesTooManyOrTooLargeBeforeWriting()
        Dim folder As String = NewFolder()
        Try
            Dim source As New FakeSource()
            Dim many As New List(Of DroppedEntry)()
            For index As Integer = 0 To VirtualDropLimits.MaxItems
                many.Add(New DroppedEntry(index, "f" & index & ".txt", False, 1))
            Next
            Dim out As String = Path.Combine(folder, "out")
            Assert.ThrowsExactly(Of IOException)(Function() DropPayload.ForVirtual(source, many).WriteVirtual(out, NullLog.Instance))
            Dim large As DropPayload = DropPayload.ForVirtual(source, {New DroppedEntry(0, "huge.bin", False, VirtualDropLimits.MaxTotalBytes + 1)})
            Assert.ThrowsExactly(Of IOException)(Function() large.WriteVirtual(out, NullLog.Instance))
            Assert.AreEqual(0, Directory.GetFileSystemEntries(out).Length, "何も書かない")
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>印の項目（名前:Zone.Identifier）は、その項目の印として書く。読める。</summary>
    <TestMethod>
    Public Sub WritesZoneIdentifierMark()
        Dim folder As String = NewFolder()
        Try
            Dim source As New FakeSource()
            source.Contents(0) = Bytes("data")
            Dim mark As Byte() = Bytes("[ZoneTransfer]" & vbCrLf & "ZoneId=3" & vbCrLf)
            source.Contents(1) = mark
            Dim payload As DropPayload = DropPayload.ForVirtual(source, {
                New DroppedEntry(0, "a.txt", False, 4),
                New DroppedEntry(1, "a.txt:Zone.Identifier", False, mark.Length)})
            Dim result As VirtualWriteResult = payload.WriteVirtual(Path.Combine(folder, "out"), NullLog.Instance)
            Assert.AreEqual(0, result.Failed.Count)
            CollectionAssert.AreEqual(mark, ZoneIdentifier.ReadMark(Path.Combine(folder, "out", "a.txt")))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>印を書けなかった（元のアプリが印の中身を渡さない）項目は、印のないまま使わせない: 書いたファイルを消して、失敗に入れ、コピーの対象から外す。</summary>
    <TestMethod>
    Public Sub DropsFilesWhoseMarkCannotBeWritten()
        Dim folder As String = NewFolder()
        Try
            Dim source As New FakeSource()
            source.Contents(0) = Bytes("data")
            source.Contents(2) = Bytes("fine")
            Dim payload As DropPayload = DropPayload.ForVirtual(source, {
                New DroppedEntry(0, "a.txt", False, 4),
                New DroppedEntry(1, "a.txt:Zone.Identifier", False, 40),
                New DroppedEntry(2, "b.txt", False, 4)})
            Dim result As VirtualWriteResult = payload.WriteVirtual(Path.Combine(folder, "out"), NullLog.Instance)
            CollectionAssert.AreEqual(New String() {"a.txt"}, result.Failed)
            Assert.IsFalse(File.Exists(Path.Combine(folder, "out", "a.txt")), "印のないまま残さない")
            CollectionAssert.AreEqual(New String() {Path.Combine(folder, "out", "b.txt")}, result.TopLevel)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>入る先の外を指す名前は落とさない。同じ名前が重なれば「 (2)」を付ける。</summary>
    <TestMethod>
    Public Sub RefusesEscapingNamesAndNumbersDuplicates()
        Dim folder As String = NewFolder()
        Try
            Dim source As New FakeSource()
            source.Contents(0) = Bytes("1")
            source.Contents(1) = Bytes("2")
            source.Contents(2) = Bytes("3")
            Dim payload As DropPayload = DropPayload.ForVirtual(source, {
                New DroppedEntry(0, "a.txt", False, 1),
                New DroppedEntry(1, "a.txt", False, 1),
                New DroppedEntry(2, "..\..\evil.txt", False, 1)})
            Dim result As VirtualWriteResult = payload.WriteVirtual(Path.Combine(folder, "out"), NullLog.Instance)
            Assert.AreEqual(1, result.Refused.Count)
            Assert.AreEqual("1", File.ReadAllText(Path.Combine(folder, "out", "a.txt")))
            Assert.AreEqual("2", File.ReadAllText(Path.Combine(folder, "out", "a (2).txt")))
            Assert.IsFalse(File.Exists(Path.Combine(folder, "evil.txt")))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

End Class
