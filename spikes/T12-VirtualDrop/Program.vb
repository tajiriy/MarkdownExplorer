Imports System.Runtime.InteropServices.ComTypes

' T12: 使い方
'   T12-VirtualDrop.exe source [--clip <見本>]   ドラッグの元の窓（--clip なら、起動したときにその見本をクリップボードに入れる）
'   T12-VirtualDrop.exe source --files <フォルダ>  見本「Files」で、そのフォルダの直下の項目を標準エクスプローラと同じ形（ドラッグの絵つき）で渡す
'   T12-VirtualDrop.exe read <書き出すフォルダ>     クリップボードを読み取って書き出す（別のプロセスから）
'   T12-VirtualDrop.exe target <フォルダ> [--delay <ミリ秒>] [--only <フォルダ>]  落とす先の窓（ファイルの一覧を受けて、そのフォルダへ移す。Ctrl ならコピー。
'                                                     --delay なら、ドロップを返してから移す。--only のフォルダの下の項目だけを扱い、なければ何も動かさない）
Friend NotInheritable Class Program

    Private Sub New()
    End Sub

    <STAThread>
    Friend Shared Function Main(args As String()) As Integer
        Console.WriteLine("64bit: " & Environment.Is64BitProcess.ToString())
        If args.Length >= 2 AndAlso args(0) = "read" Then
            Dim data As IDataObject = Nothing
            Dim hr As Integer = OleGetClipboard(data)
            If hr <> 0 OrElse data Is Nothing Then
                Console.WriteLine("クリップボードを開けない: " & hr.ToString("X8", Globalization.CultureInfo.InvariantCulture))
                Return 1
            End If
            For Each line As String In Reader.Extract(data, args(1))
                Console.WriteLine(line)
            Next
            Return 0
        End If
        If args.Length >= 3 AndAlso args(0) = "readm" Then
            ' 元がマーシャリングしたデータオブジェクトを直接呼ぶ（ドラッグの受け手と同じ形）
            Dim bytes As Byte() = IO.File.ReadAllBytes(args(1))
            Dim stream As IStream = Nothing
            Runtime.InteropServices.Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, True, stream))
            stream.Write(bytes, bytes.Length, IntPtr.Zero)
            stream.Seek(0, 0, IntPtr.Zero)
            Dim iid As Guid = IID_IDataObject
            Dim pointer As IntPtr = IntPtr.Zero
            Runtime.InteropServices.Marshal.ThrowExceptionForHR(CoUnmarshalInterface(stream, iid, pointer))
            Dim data As IDataObject = DirectCast(Runtime.InteropServices.Marshal.GetObjectForIUnknown(pointer), IDataObject)
            Runtime.InteropServices.Marshal.Release(pointer)
            For Each line As String In Reader.Extract(data, args(2))
                Console.WriteLine(line)
            Next
            Return 0
        End If
        Windows.Forms.Application.EnableVisualStyles()
        If args.Length >= 2 AndAlso args(0) = "target" Then
            Dim target As New TargetForm() With {.TargetFolder = args(1)}
            Dim delayIndex As Integer = Array.IndexOf(args, "--delay")
            If delayIndex >= 2 AndAlso delayIndex + 1 < args.Length Then target.DelayMs = Integer.Parse(args(delayIndex + 1), Globalization.CultureInfo.InvariantCulture)
            Dim onlyIndex As Integer = Array.IndexOf(args, "--only")
            If onlyIndex >= 2 AndAlso onlyIndex + 1 < args.Length Then target.AllowedRoot = args(onlyIndex + 1)
            Windows.Forms.Application.Run(target)
            Return 0
        End If
        Dim initial As SampleKind? = Nothing
        If args.Length >= 3 AndAlso args(1) = "--clip" Then
            initial = DirectCast([Enum].Parse(GetType(SampleKind), args(2), True), SampleKind)
        End If
        Dim form As New SourceForm(initial)
        If args.Length >= 5 AndAlso args(3) = "--marshal" Then form.MarshalFile = args(4)
        Dim filesIndex As Integer = Array.IndexOf(args, "--files")
        If filesIndex >= 1 AndAlso filesIndex + 1 < args.Length Then form.FilesFolder = args(filesIndex + 1)
        Windows.Forms.Application.Run(form)
        Return 0
    End Function

End Class
