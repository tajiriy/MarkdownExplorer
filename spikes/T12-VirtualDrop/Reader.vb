Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes

' T12: 受ける側の読み取り（本体の Platform.DropPayload の下書き。本体へはコピーせず、分かったことをもとに書き直す）。

Friend NotInheritable Class Reader

    Private Sub New()
    End Sub

    ''' <summary>data の形を並べ、実体のないもの・画像を outDir に書き出す。結果を 1 行ずつ返す。</summary>
    Friend Shared Function Extract(data As IDataObject, outDir As String) As List(Of String)
        Dim lines As New List(Of String)()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        ' 形の一覧
        Dim names As New List(Of String)()
        Dim enumerator As IEnumFORMATETC = data.EnumFormatEtc(DATADIR.DATADIR_GET)
        Dim one(0) As FORMATETC
        Dim fetched(0) As Integer
        While enumerator.Next(1, one, fetched) = 0 AndAlso fetched(0) = 1
            names.Add(FormatName(one(0).cfFormat) & "(" & one(0).tymed.ToString() & ")")
        End While
        lines.Add("形: " & String.Join(", ", names))
        IO.Directory.CreateDirectory(outDir)
        ' 名前と中身
        Dim descriptor As FORMATETC = NewFormat(CfDescriptorW, -1, TYMED.TYMED_HGLOBAL)
        If data.QueryGetData(descriptor) = 0 Then
            Dim medium As STGMEDIUM
            data.GetData(descriptor, medium)
            Dim bytes As Byte()
            Try
                bytes = FromHGlobal(medium.unionmember)
            Finally
                ReleaseStgMedium(medium)
            End Try
            Dim count As Integer = BitConverter.ToInt32(bytes, 0)
            For i As Integer = 0 To count - 1
                Dim offset As Integer = 4 + 592 * i
                Dim flags As UInteger = BitConverter.ToUInt32(bytes, offset)
                Dim attributes As Integer = BitConverter.ToInt32(bytes, offset + 36)
                Dim name As String = Text.Encoding.Unicode.GetString(bytes, offset + 72, 520)
                Dim nul As Integer = name.IndexOf(ChrW(0))
                If nul >= 0 Then name = name.Substring(0, nul)
                Dim isFolder As Boolean = (flags And 4UI) <> 0 AndAlso (attributes And &H10) <> 0
                Dim target As String = IO.Path.Combine(outDir, SafeName(name))
                If isFolder Then
                    IO.Directory.CreateDirectory(target)
                    lines.Add("フォルダ: " & name)
                    Continue For
                End If
                Dim started As TimeSpan = watch.Elapsed
                Dim content As New STGMEDIUM()
                Dim got As Boolean = False
                Dim tried As New List(Of String)()
                ' 媒体の組を変えて求め直す（クリップボードの仲立ちは、列挙した組〔HGLOBAL|ISTREAM〕の外を含む求めを断るかを見る）
                For Each tymed As TYMED In {TYMED.TYMED_HGLOBAL Or TYMED.TYMED_ISTREAM Or TYMED.TYMED_ISTORAGE, TYMED.TYMED_HGLOBAL Or TYMED.TYMED_ISTREAM,
                                             TYMED.TYMED_ISTORAGE, TYMED.TYMED_ISTREAM, TYMED.TYMED_HGLOBAL}
                    Dim contents As FORMATETC = NewFormat(CfContents, i, tymed)
                    Try
                        data.GetData(contents, content)
                        got = True
                        tried.Add(tymed.ToString() & "=OK")
                        Exit For
                    Catch ex As COMException
                        tried.Add(tymed.ToString() & "=" & ex.HResult.ToString("X8", Globalization.CultureInfo.InvariantCulture))
                    End Try
                Next
                lines.Add("求め: " & String.Join(" / ", tried))
                If Not got Then
                    lines.Add("中身を読めない: " & name)
                    Continue For
                End If
                Try
                    IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(target))
                    Select Case content.tymed
                        Case TYMED.TYMED_HGLOBAL
                            IO.File.WriteAllBytes(target, FromHGlobal(content.unionmember))
                        Case TYMED.TYMED_ISTREAM
                            Dim stream As IStream = DirectCast(Marshal.GetObjectForIUnknown(content.unionmember), IStream)
                            CopyStream(stream, target)
                            Marshal.ReleaseComObject(stream)
                        Case TYMED.TYMED_ISTORAGE
                            Dim source As IStorage = DirectCast(Marshal.GetObjectForIUnknown(content.unionmember), IStorage)
                            Dim destination As IStorage = Nothing
                            Dim iid As Guid = IID_IStorage
                            Marshal.ThrowExceptionForHR(StgCreateStorageEx(target, STGM_CREATE Or STGM_READWRITE Or STGM_SHARE_EXCLUSIVE, STGFMT_STORAGE, 0,
                                                                          IntPtr.Zero, IntPtr.Zero, iid, destination))
                            Try
                                source.CopyTo(0, IntPtr.Zero, IntPtr.Zero, destination)
                                destination.Commit(0)
                            Finally
                                Marshal.ReleaseComObject(destination)
                                Marshal.ReleaseComObject(source)
                            End Try
                    End Select
                Finally
                    ReleaseStgMedium(content)
                End Try
                lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "ファイル: {0}（{1}。{2:N0} バイト。{3:F0} ms）",
                                        name, content.tymed, New IO.FileInfo(target).Length, (watch.Elapsed - started).TotalMilliseconds))
            Next
        End If
        ' 画像
        Dim png As FORMATETC = NewFormat(CfPng, -1, TYMED.TYMED_HGLOBAL)
        If data.QueryGetData(png) = 0 Then
            Dim medium As STGMEDIUM
            data.GetData(png, medium)
            Try
                IO.File.WriteAllBytes(IO.Path.Combine(outDir, "png.png"), FromHGlobal(medium.unionmember))
            Finally
                ReleaseStgMedium(medium)
            End Try
            lines.Add("PNG を書いた")
        End If
        Dim dib As FORMATETC = NewFormat(CF_DIB, -1, TYMED.TYMED_HGLOBAL)
        If data.QueryGetData(dib) = 0 Then
            ' WinForms の DataObject で包むと、CF_DIB を Bitmap にしてくれる
            Dim wrapped As New Windows.Forms.DataObject(data)
            Using image As Drawing.Image = TryCast(wrapped.GetData(Windows.Forms.DataFormats.Bitmap), Drawing.Image)
                If image Is Nothing Then
                    lines.Add("ビットマップを読めない")
                Else
                    image.Save(IO.Path.Combine(outDir, "dib.png"), Drawing.Imaging.ImageFormat.Png)
                    lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "ビットマップを PNG にした（{0}×{1}）", image.Width, image.Height))
                End If
            End Using
        End If
        lines.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "計 {0:F0} ms", watch.Elapsed.TotalMilliseconds))
        Return lines
    End Function

    Private Shared Function NewFormat(cf As Short, index As Integer, tymed As TYMED) As FORMATETC
        Return New FORMATETC With {.cfFormat = cf, .dwAspect = DVASPECT.DVASPECT_CONTENT, .lindex = index, .ptd = IntPtr.Zero, .tymed = tymed}
    End Function

    ''' <summary>IStream を頭から（頭へ戻せなければ今の位置から）終わりまで写す。</summary>
    Private Shared Sub CopyStream(stream As IStream, target As String)
        Try
            stream.Seek(0, 0, IntPtr.Zero)
        Catch ex As COMException
            ' 戻せないストリーム（今の位置から読む）
        End Try
        Dim buffer(81919) As Byte
        Dim readPointer As IntPtr = Marshal.AllocCoTaskMem(4)
        Try
            Using output As New IO.FileStream(target, IO.FileMode.Create, IO.FileAccess.Write)
                Do
                    stream.Read(buffer, buffer.Length, readPointer)
                    Dim count As Integer = Marshal.ReadInt32(readPointer)
                    If count <= 0 Then Exit Do
                    output.Write(buffer, 0, count)
                Loop
            End Using
        Finally
            Marshal.FreeCoTaskMem(readPointer)
        End Try
    End Sub

    ''' <summary>名前に使えない文字を「_」にする（区切りの \ は残す。.. は外す）。</summary>
    Private Shared Function SafeName(name As String) As String
        Dim parts As New List(Of String)()
        For Each part As String In name.Split("\"c, "/"c)
            If part.Length = 0 OrElse part = "." OrElse part = ".." Then Continue For
            Dim builder As New Text.StringBuilder()
            For Each c As Char In part
                builder.Append(If(IO.Path.GetInvalidFileNameChars().Contains(c), "_"c, c))
            Next
            parts.Add(builder.ToString())
        Next
        Return String.Join("\", parts)
    End Function

End Class
