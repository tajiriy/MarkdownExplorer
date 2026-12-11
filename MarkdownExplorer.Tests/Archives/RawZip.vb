Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Archives

''' <summary>
''' 単体テスト用に、zip のバイト列を手で組む（名前のバイト列・一般目的フラグ・圧縮方式・zip64 の印・拡張・データ記述子を思いどおりにするため。04 §15）。
''' 中身はそのまま（Stored）で書き、方式の番号だけを変えられる。
''' </summary>
Friend NotInheritable Class RawZip

    Private ReadOnly _items As New List(Of Item)()

    ''' <summary>zip のコメント。</summary>
    Public Property Comment As Byte() = New Byte() {}

    ''' <summary>zip64 の終わりの印と、項目の zip64 の拡張を書く。</summary>
    Public Property Zip64 As Boolean

    ''' <summary>項目を足す（名前は UTF-8 の印を立てて UTF-8 で書く。フォルダは名前の末尾を <c>/</c> にする）。</summary>
    Public Function Add(name As String, Optional content As String = "", Optional flags As Integer = ZipEntryInfo.FlagUtf8, Optional method As Integer = ZipEntryInfo.MethodStored,
                        Optional dosTime As Integer = &H6000, Optional dosDate As Integer = &H5A2A) As RawZip
        Return AddRaw(Encoding.UTF8.GetBytes(name), Encoding.UTF8.GetBytes(content), flags Or ZipEntryInfo.FlagUtf8, method, dosTime, dosDate)
    End Function

    ''' <summary>
    ''' 項目を足す（名前のバイト列・フラグをそのまま書く）。localExtra・centralExtra はローカルヘッダー・中央ディレクトリの拡張（id・長さ・中身の並び）。
    ''' dataDescriptor なら、ローカルヘッダーの CRC-32 と大きさを 0 にし、中身の後ろにデータ記述子を書く（ビット 3 を立てる。descriptorSignature が False なら、
    ''' 印〔0x08074b50〕のない 12 バイトの形）。
    ''' </summary>
    Public Function AddRaw(name As Byte(), content As Byte(), flags As Integer, method As Integer, Optional dosTime As Integer = &H6000, Optional dosDate As Integer = &H5A2A,
                           Optional localExtra As Byte() = Nothing, Optional centralExtra As Byte() = Nothing, Optional dataDescriptor As Boolean = False,
                           Optional descriptorSignature As Boolean = True) As RawZip
        _items.Add(New Item With {.Name = name, .Content = content, .Flags = flags Or If(dataDescriptor, ZipEntryInfo.FlagDataDescriptor, 0), .Method = method,
                                  .DosTime = dosTime, .DosDate = dosDate, .LocalExtra = If(localExtra, New Byte() {}), .CentralExtra = If(centralExtra, New Byte() {}),
                                  .DataDescriptor = dataDescriptor, .DescriptorSignature = descriptorSignature})
        Return Me
    End Function

    ''' <summary>拡張 1 つ（id・長さ・中身）のバイト列。</summary>
    Public Shared Function Extra(id As Integer, data As Byte()) As Byte()
        Dim result(3 + data.Length) As Byte
        result(0) = CByte(id And &HFF)
        result(1) = CByte(id >> 8)
        result(2) = CByte(data.Length And &HFF)
        result(3) = CByte(data.Length >> 8)
        Array.Copy(data, 0, result, 4, data.Length)
        Return result
    End Function

    ''' <summary>zip のバイト列。</summary>
    Public Function Build() As Byte()
        Using stream As New MemoryStream(), writer As New BinaryWriter(stream)
            Dim offsets As New List(Of Long)()
            For Each item As Item In _items
                offsets.Add(stream.Position)
                Dim crc As UInteger = Crc32.Compute(item.Content)
                writer.Write(&H4034B50UI)
                writer.Write(CUShort(If(Zip64, 45, 20)))
                writer.Write(CUShort(item.Flags))
                writer.Write(CUShort(item.Method))
                writer.Write(CUShort(item.DosTime))
                writer.Write(CUShort(item.DosDate))
                writer.Write(If(item.DataDescriptor, 0UI, crc))
                writer.Write(If(item.DataDescriptor, 0UI, CUInt(item.Content.Length)))
                writer.Write(If(item.DataDescriptor, 0UI, CUInt(item.Content.Length)))
                writer.Write(CUShort(item.Name.Length))
                writer.Write(CUShort(item.LocalExtra.Length))
                writer.Write(item.Name)
                writer.Write(item.LocalExtra)
                writer.Write(item.Content)
                If item.DataDescriptor Then
                    If item.DescriptorSignature Then writer.Write(&H8074B50UI)
                    writer.Write(crc)
                    writer.Write(CUInt(item.Content.Length))
                    writer.Write(CUInt(item.Content.Length))
                End If
            Next
            Dim centralOffset As Long = stream.Position
            For index As Integer = 0 To _items.Count - 1
                Dim item As Item = _items(index)
                Dim crc As UInteger = Crc32.Compute(item.Content)
                writer.Write(&H2014B50UI)
                writer.Write(CUShort(If(Zip64, 45, 20)))
                writer.Write(CUShort(If(Zip64, 45, 20)))
                writer.Write(CUShort(item.Flags))
                writer.Write(CUShort(item.Method))
                writer.Write(CUShort(item.DosTime))
                writer.Write(CUShort(item.DosDate))
                writer.Write(crc)
                writer.Write(If(Zip64, &HFFFFFFFFUI, CUInt(item.Content.Length)))
                writer.Write(If(Zip64, &HFFFFFFFFUI, CUInt(item.Content.Length)))
                writer.Write(CUShort(item.Name.Length))
                writer.Write(CUShort(If(Zip64, 28, 0) + item.CentralExtra.Length))
                writer.Write(CUShort(0))
                writer.Write(CUShort(0))
                writer.Write(CUShort(0))
                writer.Write(CUInt(If(item.Name.Length > 0 AndAlso item.Name(item.Name.Length - 1) = AscW("/"c), &H10, &H20)))
                writer.Write(If(Zip64, &HFFFFFFFFUI, CUInt(offsets(index))))
                writer.Write(item.Name)
                If Zip64 Then
                    writer.Write(CUShort(1))
                    writer.Write(CUShort(24))
                    writer.Write(CLng(item.Content.Length))
                    writer.Write(CLng(item.Content.Length))
                    writer.Write(offsets(index))
                End If
                writer.Write(item.CentralExtra)
            Next
            Dim centralSize As Long = stream.Position - centralOffset
            If Zip64 Then
                Dim zip64EndOffset As Long = stream.Position
                writer.Write(&H6064B50UI)
                writer.Write(44L)
                writer.Write(CUShort(45))
                writer.Write(CUShort(45))
                writer.Write(0UI)
                writer.Write(0UI)
                writer.Write(CLng(_items.Count))
                writer.Write(CLng(_items.Count))
                writer.Write(centralSize)
                writer.Write(centralOffset)
                writer.Write(&H7064B50UI)
                writer.Write(0UI)
                writer.Write(zip64EndOffset)
                writer.Write(1UI)
            End If
            writer.Write(&H6054B50UI)
            writer.Write(CUShort(0))
            writer.Write(CUShort(0))
            writer.Write(If(Zip64, CUShort(&HFFFF), CUShort(_items.Count)))
            writer.Write(If(Zip64, CUShort(&HFFFF), CUShort(_items.Count)))
            writer.Write(If(Zip64, &HFFFFFFFFUI, CUInt(centralSize)))
            writer.Write(If(Zip64, &HFFFFFFFFUI, CUInt(centralOffset)))
            writer.Write(CUShort(Comment.Length))
            writer.Write(Comment)
            writer.Flush()
            Return stream.ToArray()
        End Using
    End Function

    Private NotInheritable Class Item
        Public Property Name As Byte()
        Public Property Content As Byte()
        Public Property Flags As Integer
        Public Property Method As Integer
        Public Property DosTime As Integer
        Public Property DosDate As Integer
        Public Property LocalExtra As Byte()
        Public Property CentralExtra As Byte()
        Public Property DataDescriptor As Boolean
        Public Property DescriptorSignature As Boolean
    End Class

End Class
