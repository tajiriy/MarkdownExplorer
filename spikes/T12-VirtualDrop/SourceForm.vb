Imports System.Runtime.InteropServices

' T12: ドラッグの元。見本を並べ、ドラッグとクリップボードで渡す。
Public Class SourceForm

    ''' <summary>クリップボードに入れている見本（入れている間はこのプロセスが持つ）。</summary>
    Private _clipboardData As VirtualDataObject

    ''' <summary>起動したときにクリップボードに入れる見本（なければ Nothing）。</summary>
    Private ReadOnly _initialClip As SampleKind?

    Public Sub New()
        Me.New(Nothing)
    End Sub

    Friend Sub New(initialClip As SampleKind?)
        InitializeComponent()
        _initialClip = initialClip
        For Each kind As SampleKind In [Enum].GetValues(GetType(SampleKind))
            SampleList.Items.Add(kind)
        Next
        SampleList.SelectedIndex = 0
    End Sub

    ''' <summary>マーシャリングして渡す先のファイル（ドラッグと同じく、受け手が元のデータオブジェクトを直接呼ぶ形。なければ Nothing）。</summary>
    Friend Property MarshalFile As String

    ''' <summary>マーシャリングして渡している見本（受け手が呼ぶ間はこのプロセスが持つ）。</summary>
    Private _marshaledData As VirtualDataObject

    Private Sub SourceForm_Shown(sender As Object, e As EventArgs) Handles Me.Shown
        If Not _initialClip.HasValue Then Return
        SampleList.SelectedItem = _initialClip.Value
        If MarshalFile Is Nothing Then
            PutOnClipboard(_initialClip.Value)
            Return
        End If
        ' 受け手が元のオブジェクトを直接呼ぶ形（DoDragDrop の受け手と同じ）で渡す
        _marshaledData = VirtualDataObject.Create(_initialClip.Value)
        AddHandler _marshaledData.Requested, AddressOf AppendLog
        Dim stream As Runtime.InteropServices.ComTypes.IStream = Nothing
        Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, True, stream))
        Dim unknown As IntPtr = Marshal.GetComInterfaceForObject(_marshaledData, GetType(Runtime.InteropServices.ComTypes.IDataObject))
        Try
            Dim iid As Guid = IID_IDataObject
            ' MSHCTX_LOCAL = 0、MSHLFLAGS_TABLESTRONG = 1
            Marshal.ThrowExceptionForHR(CoMarshalInterface(stream, iid, unknown, 0, IntPtr.Zero, 1))
        Finally
            Marshal.Release(unknown)
        End Try
        Dim position As Long = 0
        Dim sizePointer As IntPtr = Marshal.AllocCoTaskMem(8)
        stream.Seek(0, 1, sizePointer)
        position = Marshal.ReadInt64(sizePointer)
        Marshal.FreeCoTaskMem(sizePointer)
        stream.Seek(0, 0, IntPtr.Zero)
        Dim bytes(CInt(position) - 1) As Byte
        stream.Read(bytes, bytes.Length, IntPtr.Zero)
        IO.File.WriteAllBytes(MarshalFile, bytes)
        AppendLog("マーシャリングして書いた: " & _initialClip.Value.ToString())
    End Sub

    Private Sub SampleList_MouseDown(sender As Object, e As MouseEventArgs) Handles SampleList.MouseDown
        If e.Button <> MouseButtons.Left AndAlso e.Button <> MouseButtons.Right Then Return
        Dim index As Integer = SampleList.IndexFromPoint(e.Location)
        If index < 0 Then Return
        SampleList.SelectedIndex = index
        Dim kind As SampleKind = DirectCast(SampleList.Items(index), SampleKind)
        If kind = SampleKind.Files Then
            DragFiles()
            Return
        End If
        Dim data As VirtualDataObject = VirtualDataObject.Create(kind)
        AddHandler data.Requested, AddressOf AppendLog
        AppendLog("ドラッグを始めた: " & kind.ToString())
        Dim effect As DragDropEffects = SampleList.DoDragDrop(data, DragDropEffects.Copy)
        AppendLog("ドラッグが終わった: " & effect.ToString())
        If ExpireCheckBox.Checked Then data.Expired = True
    End Sub

    ''' <summary>実体のあるファイルを渡すときの、項目のあるフォルダ（source --files &lt;フォルダ&gt;。なければ Nothing）。</summary>
    Friend Property FilesFolder As String

    ''' <summary><see cref="FilesFolder"/> の直下の項目を、標準エクスプローラと同じ形でドラッグする（ShellDrag）。</summary>
    Private Sub DragFiles()
        If FilesFolder Is Nothing OrElse Not IO.Directory.Exists(FilesFolder) Then
            AppendLog("Files: --files <フォルダ> で起動していない（または、フォルダがない）")
            Return
        End If
        Dim paths As List(Of String) = IO.Directory.GetFileSystemEntries(FilesFolder).OrderBy(Function(path) path, StringComparer.OrdinalIgnoreCase).ToList()
        If paths.Count = 0 Then
            AppendLog("Files: 渡す項目がない: " & FilesFolder)
            Return
        End If
        AppendLog("ドラッグを始めた: Files（" & String.Join("、", paths.Select(Function(path) IO.Path.GetFileName(path))) & "）")
        Try
            Dim effect As Integer = ShellDrag.Run(Handle, paths, AddressOf AppendLog)
            AppendLog("ドラッグが終わった: Files effect=" & effect.ToString(Globalization.CultureInfo.InvariantCulture))
        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidCastException
            AppendLog("Files: ドラッグできなかった: " & ex.Message)
        End Try
    End Sub

    Private Sub ClipboardButton_Click(sender As Object, e As EventArgs) Handles ClipboardButton.Click
        PutOnClipboard(DirectCast(SampleList.SelectedItem, SampleKind))
    End Sub

    Private Sub PutOnClipboard(kind As SampleKind)
        _clipboardData = VirtualDataObject.Create(kind)
        AddHandler _clipboardData.Requested, AddressOf AppendLog
        Dim hr As Integer = OleSetClipboard(_clipboardData)
        AppendLog("クリップボードに入れた: " & kind.ToString() & " hr=" & hr.ToString("X8", Globalization.CultureInfo.InvariantCulture))
    End Sub

    Private Sub AppendLog(text As String)
        LogBox.AppendText(text & vbCrLf)
        Console.WriteLine(text)
    End Sub

End Class
