Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes

' T12: 実体のないもの・画像を渡すデータオブジェクト（OLE の IDataObject を自前で実装する。WinForms の DataObject は FileContents の lindex と
' IStream・IStorage を渡せないため）。

''' <summary>見本の種類。</summary>
Friend Enum SampleKind
    ''' <summary>HGLOBAL の中身 2 つと、フォルダ（中のパスを含む名前）。</summary>
    Hglobal
    ''' <summary>IStream の中身（添付ファイルと同じ形）。</summary>
    Stream
    ''' <summary>IStorage の中身（Outlook のメールと同じ形。名前に使えない文字を含む）。</summary>
    Storage
    ''' <summary>大きい IStream（50MB。読み取りの時間）。</summary>
    Big
    ''' <summary>PNG のデータだけ（名前なし）。</summary>
    Png
    ''' <summary>ビットマップ（CF_DIB）だけ（名前なし）。</summary>
    Bitmap
    ''' <summary>入る先の外を指す名前（..\）。</summary>
    Escape
    ''' <summary>実体のあるファイル（source --files &lt;フォルダ&gt; で渡したフォルダの直下の項目。標準エクスプローラと同じ形で渡す。ShellDrag）。</summary>
    Files
End Enum

''' <summary>実体のない項目 1 つ。</summary>
Friend NotInheritable Class VirtualItem

    Friend Sub New(name As String, isFolder As Boolean, content As Byte(), medium As TYMED)
        Me.Name = name
        Me.IsFolder = isFolder
        Me.Content = content
        Me.Medium = medium
    End Sub

    Friend ReadOnly Property Name As String
    Friend ReadOnly Property IsFolder As Boolean
    Friend ReadOnly Property Content As Byte()
    Friend ReadOnly Property Medium As TYMED

End Class

Friend NotInheritable Class VirtualDataObject
    Implements IDataObject

    Private ReadOnly _items As New List(Of VirtualItem)()
    Private _png As Byte()
    Private _dib As Byte()

    ''' <summary>True にすると、もう渡さない（落とした後に渡さない元の真似。Outlook など）。</summary>
    Friend Property Expired As Boolean

    ''' <summary>受けた求め（読み取りの順を見る）。</summary>
    Friend Event Requested(text As String)

    Friend Shared Function Create(kind As SampleKind) As VirtualDataObject
        Dim data As New VirtualDataObject()
        Dim utf8 As New Text.UTF8Encoding(False)
        Select Case kind
            Case SampleKind.Hglobal
                data._items.Add(New VirtualItem("メモ.txt", False, utf8.GetBytes("HGLOBAL で渡した中身" & vbCrLf), TYMED.TYMED_HGLOBAL))
                data._items.Add(New VirtualItem("フォルダ", True, Nothing, TYMED.TYMED_HGLOBAL))
                data._items.Add(New VirtualItem("フォルダ\中.txt", False, utf8.GetBytes("フォルダの中の中身" & vbCrLf), TYMED.TYMED_HGLOBAL))
            Case SampleKind.Stream
                Dim bytes(100 * 1024 - 1) As Byte
                For i As Integer = 0 To bytes.Length - 1
                    bytes(i) = CByte(i Mod 251)
                Next
                data._items.Add(New VirtualItem("添付ファイル.bin", False, bytes, TYMED.TYMED_ISTREAM))
            Case SampleKind.Storage
                data._items.Add(New VirtualItem("Re: 会議の件?.msg", False, Text.Encoding.Unicode.GetBytes("会議の件"), TYMED.TYMED_ISTORAGE))
            Case SampleKind.Big
                Dim bytes(50 * 1024 * 1024 - 1) As Byte
                Dim random As New Random(12)
                random.NextBytes(bytes)
                data._items.Add(New VirtualItem("大きい添付.bin", False, bytes, TYMED.TYMED_ISTREAM))
            Case SampleKind.Png
                data._png = SampleImage(Drawing.Imaging.ImageFormat.Png)
            Case SampleKind.Bitmap
                ' BMP のファイルの頭（14 バイト）を除くと CF_DIB の形
                Dim bmp As Byte() = SampleImage(Drawing.Imaging.ImageFormat.Bmp)
                data._dib = bmp.Skip(14).ToArray()
            Case SampleKind.Escape
                data._items.Add(New VirtualItem("..\外.txt", False, utf8.GetBytes("外"), TYMED.TYMED_HGLOBAL))
        End Select
        Return data
    End Function

    ''' <summary>見本の画像（64×48。左上から色が変わる）。</summary>
    Private Shared Function SampleImage(format As Drawing.Imaging.ImageFormat) As Byte()
        Using image As New Drawing.Bitmap(64, 48, Drawing.Imaging.PixelFormat.Format24bppRgb)
            For y As Integer = 0 To 47
                For x As Integer = 0 To 63
                    image.SetPixel(x, y, Drawing.Color.FromArgb(x * 4, y * 5, 128))
                Next
            Next
            Using stream As New IO.MemoryStream()
                image.Save(stream, format)
                Return stream.ToArray()
            End Using
        End Using
    End Function

    ''' <summary>FILEGROUPDESCRIPTORW（項目の数 + FILEDESCRIPTORW〔592 バイト〕の並び）。</summary>
    Private Function Descriptor() As Byte()
        Const size As Integer = 592
        Dim bytes(4 + size * _items.Count - 1) As Byte
        BitConverter.GetBytes(_items.Count).CopyTo(bytes, 0)
        For i As Integer = 0 To _items.Count - 1
            Dim offset As Integer = 4 + size * i
            Dim item As VirtualItem = _items(i)
            ' FD_ATTRIBUTES (4) | FD_FILESIZE (0x40) | FD_UNICODE (0x80000000)
            Dim flags As UInteger = &H4UI Or &H80000000UI Or If(item.IsFolder, 0UI, &H40UI)
            BitConverter.GetBytes(flags).CopyTo(bytes, offset)
            BitConverter.GetBytes(If(item.IsFolder, &H10, &H80)).CopyTo(bytes, offset + 36)
            If Not item.IsFolder Then
                Dim length As Long = item.Content.LongLength
                BitConverter.GetBytes(CUInt(length >> 32)).CopyTo(bytes, offset + 64)
                BitConverter.GetBytes(CUInt(length And &HFFFFFFFFL)).CopyTo(bytes, offset + 68)
            End If
            Dim name As Byte() = Text.Encoding.Unicode.GetBytes(item.Name)
            Array.Copy(name, 0, bytes, offset + 72, Math.Min(name.Length, 518))
        Next
        Return bytes
    End Function

    Private Function Formats() As List(Of FORMATETC)
        Dim list As New List(Of FORMATETC)()
        If _items.Count > 0 Then
            list.Add(Format(CfDescriptorW, TYMED.TYMED_HGLOBAL))
            list.Add(Format(CfContents, TYMED.TYMED_HGLOBAL Or TYMED.TYMED_ISTREAM Or TYMED.TYMED_ISTORAGE))
        End If
        If _png IsNot Nothing Then list.Add(Format(CfPng, TYMED.TYMED_HGLOBAL))
        If _dib IsNot Nothing Then list.Add(Format(CF_DIB, TYMED.TYMED_HGLOBAL))
        Return list
    End Function

    Private Shared Function Format(cf As Short, tymed As TYMED) As FORMATETC
        Return New FORMATETC With {.cfFormat = cf, .dwAspect = DVASPECT.DVASPECT_CONTENT, .lindex = -1, .ptd = IntPtr.Zero, .tymed = tymed}
    End Function

    Public Sub GetData(ByRef format As FORMATETC, ByRef medium As STGMEDIUM) Implements IDataObject.GetData
        RaiseEvent Requested("GetData " & FormatName(format.cfFormat) & " lindex=" & format.lindex.ToString(Globalization.CultureInfo.InvariantCulture) &
                             " tymed=" & format.tymed.ToString() & If(Expired, "（期限切れ）", ""))
        If Expired Then Throw New COMException("落とした後は渡さない", E_UNEXPECTED)
        medium = New STGMEDIUM()
        If format.cfFormat = CfDescriptorW AndAlso _items.Count > 0 Then
            Require(format, TYMED.TYMED_HGLOBAL)
            medium.tymed = TYMED.TYMED_HGLOBAL
            medium.unionmember = ToHGlobal(Descriptor())
            Return
        End If
        If format.cfFormat = CfContents AndAlso _items.Count > 0 Then
            If format.lindex < 0 OrElse format.lindex >= _items.Count OrElse _items(format.lindex).IsFolder Then Throw New COMException("lindex", DV_E_LINDEX)
            Dim item As VirtualItem = _items(format.lindex)
            Require(format, item.Medium)
            medium.tymed = item.Medium
            Select Case item.Medium
                Case TYMED.TYMED_HGLOBAL
                    medium.unionmember = ToHGlobal(item.Content)
                Case TYMED.TYMED_ISTREAM
                    Dim stream As IStream = Nothing
                    Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, True, stream))
                    stream.Write(item.Content, item.Content.Length, IntPtr.Zero)
                    ' 読み手が頭から読むかを確かめるため、終わりに置いたまま渡す（Seek しない）
                    medium.unionmember = Marshal.GetComInterfaceForObject(stream, GetType(IStream))
                    Marshal.ReleaseComObject(stream)
                Case TYMED.TYMED_ISTORAGE
                    Dim lockBytes As ILockBytes = Nothing
                    Marshal.ThrowExceptionForHR(CreateILockBytesOnHGlobal(IntPtr.Zero, True, lockBytes))
                    Dim storage As IStorage = Nothing
                    Marshal.ThrowExceptionForHR(StgCreateDocfileOnILockBytes(lockBytes, STGM_CREATE Or STGM_READWRITE Or STGM_SHARE_EXCLUSIVE, 0, storage))
                    ' Outlook のメールの件名（PR_SUBJECT_W）と同じ名前のストリーム
                    Dim stream As IStream = Nothing
                    storage.CreateStream("__substg1.0_0037001F", STGM_CREATE Or STGM_WRITE Or STGM_SHARE_EXCLUSIVE, 0, 0, stream)
                    stream.Write(item.Content, item.Content.Length, IntPtr.Zero)
                    Marshal.ReleaseComObject(stream)
                    storage.Commit(0)
                    medium.unionmember = Marshal.GetComInterfaceForObject(storage, GetType(IStorage))
                    Marshal.ReleaseComObject(storage)
                    Marshal.ReleaseComObject(lockBytes)
            End Select
            Return
        End If
        If format.cfFormat = CfPng AndAlso _png IsNot Nothing Then
            Require(format, TYMED.TYMED_HGLOBAL)
            medium.tymed = TYMED.TYMED_HGLOBAL
            medium.unionmember = ToHGlobal(_png)
            Return
        End If
        If format.cfFormat = CF_DIB AndAlso _dib IsNot Nothing Then
            Require(format, TYMED.TYMED_HGLOBAL)
            medium.tymed = TYMED.TYMED_HGLOBAL
            medium.unionmember = ToHGlobal(_dib)
            Return
        End If
        Throw New COMException("形がない", DV_E_FORMATETC)
    End Sub

    Private Shared Sub Require(format As FORMATETC, tymed As TYMED)
        If (format.tymed And tymed) = 0 Then Throw New COMException("TYMED が合わない", DV_E_TYMED)
    End Sub

    Public Function QueryGetData(ByRef format As FORMATETC) As Integer Implements IDataObject.QueryGetData
        For Each known As FORMATETC In Formats()
            If known.cfFormat = format.cfFormat Then Return If((known.tymed And format.tymed) <> 0, 0, DV_E_TYMED)
        Next
        Return DV_E_FORMATETC
    End Function

    Public Function EnumFormatEtc(direction As DATADIR) As IEnumFORMATETC Implements IDataObject.EnumFormatEtc
        If direction <> DATADIR.DATADIR_GET Then Throw New COMException("SET はない", E_NOTIMPL)
        Return New FormatEnumerator(Formats())
    End Function

    Public Function GetCanonicalFormatEtc(ByRef formatIn As FORMATETC, ByRef formatOut As FORMATETC) As Integer Implements IDataObject.GetCanonicalFormatEtc
        formatOut = formatIn
        formatOut.ptd = IntPtr.Zero
        Return &H40130 ' DATA_S_SAMEFORMATETC
    End Function

    Public Sub GetDataHere(ByRef format As FORMATETC, ByRef medium As STGMEDIUM) Implements IDataObject.GetDataHere
        Throw New COMException("GetDataHere はない", E_NOTIMPL)
    End Sub

    Public Sub SetData(ByRef formatIn As FORMATETC, ByRef medium As STGMEDIUM, release As Boolean) Implements IDataObject.SetData
        ' 受け手の添え書き（DropDescription）などは受けて捨てる
        RaiseEvent Requested("SetData " & FormatName(formatIn.cfFormat))
        If release Then ReleaseStgMedium(medium)
    End Sub

    Public Function DAdvise(ByRef pFormatetc As FORMATETC, advf As ADVF, adviseSink As IAdviseSink, ByRef connection As Integer) As Integer Implements IDataObject.DAdvise
        Return OLE_E_ADVISENOTSUPPORTED
    End Function

    Public Sub DUnadvise(connection As Integer) Implements IDataObject.DUnadvise
        Throw New COMException("通知はない", OLE_E_ADVISENOTSUPPORTED)
    End Sub

    Public Function EnumDAdvise(ByRef enumAdvise As IEnumSTATDATA) As Integer Implements IDataObject.EnumDAdvise
        Return OLE_E_ADVISENOTSUPPORTED
    End Function

    Private NotInheritable Class FormatEnumerator
        Implements IEnumFORMATETC

        Private ReadOnly _formats As List(Of FORMATETC)
        Private _index As Integer

        Friend Sub New(formats As List(Of FORMATETC))
            _formats = formats
        End Sub

        Public Function [Next](celt As Integer, rgelt() As FORMATETC, pceltFetched() As Integer) As Integer Implements IEnumFORMATETC.Next
            Dim fetched As Integer = 0
            While fetched < celt AndAlso _index < _formats.Count
                rgelt(fetched) = _formats(_index)
                fetched += 1
                _index += 1
            End While
            If pceltFetched IsNot Nothing AndAlso pceltFetched.Length > 0 Then pceltFetched(0) = fetched
            Return If(fetched = celt, 0, 1)
        End Function

        Public Function Skip(celt As Integer) As Integer Implements IEnumFORMATETC.Skip
            _index = Math.Min(_formats.Count, _index + celt)
            Return If(_index < _formats.Count, 0, 1)
        End Function

        Public Function Reset() As Integer Implements IEnumFORMATETC.Reset
            _index = 0
            Return 0
        End Function

        Public Sub Clone(ByRef newEnum As IEnumFORMATETC) Implements IEnumFORMATETC.Clone
            newEnum = New FormatEnumerator(_formats) With {._index = _index}
        End Sub

    End Class

End Class
