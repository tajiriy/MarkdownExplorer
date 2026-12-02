Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Text

''' <summary>
''' OS のプレビューハンドラを、指定したコントロールの中に表示する（T6）。
''' 標準エクスプローラと同じく、ハンドラは別のプロセス（CLSCTX_LOCAL_SERVER）で動かす（ハンドラが落ちても巻き込まれないため）。
''' すべての呼び出しは UI スレッド（STA）で行う（04 §14）。
''' </summary>
Friend NotInheritable Class PreviewHost
    Implements IDisposable

    Private ReadOnly _owner As Control
    Private _handler As PreviewInterop.IPreviewHandler
    Private _stream As IStream
    Private _item As IntPtr

    Friend Sub New(owner As Control)
        _owner = owner
    End Sub

    ''' <summary>拡張子に登録されたプレビューハンドラの CLSID。なければ Nothing。</summary>
    Friend Shared Function FindHandler(extension As String) As Guid?
        Dim buffer As New StringBuilder(64)
        Dim size As UInteger = CUInt(buffer.Capacity)
        Dim hr As Integer = PreviewInterop.AssocQueryString(PreviewInterop.ASSOCF_INIT_DEFAULTTOSTAR, PreviewInterop.ASSOCSTR_SHELLEXTENSION,
                                                            extension, PreviewInterop.PreviewHandlerKey, buffer, size)
        If hr <> 0 Then Return Nothing
        Return New Guid(buffer.ToString())
    End Function

    ''' <summary>
    ''' ファイルを表示する。表示中のものがあれば先に解放する。
    ''' init は初期化のインターフェイスの選び方（auto なら stream → item → file の順に、ハンドラが対応しているものを使う）。
    ''' </summary>
    Friend Sub Load(path As String, init As String, log As Action(Of String))
        Unload()
        Dim clsid As Guid? = FindHandler(IO.Path.GetExtension(path))
        If Not clsid.HasValue Then
            log("プレビューハンドラが登録されていない: " & IO.Path.GetExtension(path))
            Return
        End If
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim instance As Object = Nothing
        Dim clsidValue As Guid = clsid.Value
        Dim iid As Guid = PreviewInterop.IID_IPreviewHandler
        Check(PreviewInterop.CoCreateInstance(clsidValue, IntPtr.Zero, PreviewInterop.CLSCTX_LOCAL_SERVER, iid, instance), "CoCreateInstance")
        _handler = DirectCast(instance, PreviewInterop.IPreviewHandler)
        Dim createMs As Double = watch.Elapsed.TotalMilliseconds

        Dim supported As String = String.Format("stream {0}、item {1}、file {2}",
                                                TypeOf instance Is PreviewInterop.IInitializeWithStream,
                                                TypeOf instance Is PreviewInterop.IInitializeWithItem,
                                                TypeOf instance Is PreviewInterop.IInitializeWithFile)
        Dim used As String = Initialize(instance, path, init)
        Dim initMs As Double = watch.Elapsed.TotalMilliseconds

        Dim bounds As New PreviewInterop.RECT(_owner.ClientRectangle)
        Check(_handler.SetWindow(_owner.Handle, bounds), "SetWindow")
        Check(_handler.DoPreview(), "DoPreview")
        Dim previewMs As Double = watch.Elapsed.TotalMilliseconds
        log(String.Format("{0}: ハンドラ {1}、対応 {2}、使った初期化 {3}、作成 {4:F0} ms、初期化まで {5:F0} ms、DoPreview まで {6:F0} ms",
                          IO.Path.GetFileName(path), clsidValue.ToString("B"), supported, used, createMs, initMs, previewMs))
    End Sub

    Private Function Initialize(instance As Object, path As String, init As String) As String
        Dim mode As Integer = PreviewInterop.STGM_READ
        If (init = "auto" OrElse init = "stream") AndAlso TypeOf instance Is PreviewInterop.IInitializeWithStream Then
            Check(PreviewInterop.SHCreateStreamOnFileEx(path, PreviewInterop.STGM_READ Or PreviewInterop.STGM_SHARE_DENY_NONE, 0, False, IntPtr.Zero, _stream), "SHCreateStreamOnFileEx")
            Check(DirectCast(instance, PreviewInterop.IInitializeWithStream).Initialize(_stream, mode), "IInitializeWithStream.Initialize")
            Return "stream"
        End If
        If (init = "auto" OrElse init = "item") AndAlso TypeOf instance Is PreviewInterop.IInitializeWithItem Then
            Dim iid As Guid = PreviewInterop.IID_IShellItem
            Check(PreviewInterop.SHCreateItemFromParsingName(path, IntPtr.Zero, iid, _item), "SHCreateItemFromParsingName")
            Check(DirectCast(instance, PreviewInterop.IInitializeWithItem).Initialize(_item, mode), "IInitializeWithItem.Initialize")
            Return "item"
        End If
        If (init = "auto" OrElse init = "file") AndAlso TypeOf instance Is PreviewInterop.IInitializeWithFile Then
            Check(DirectCast(instance, PreviewInterop.IInitializeWithFile).Initialize(path, mode), "IInitializeWithFile.Initialize")
            Return "file"
        End If
        Throw New NotSupportedException("指定の初期化（" & init & "）にハンドラが対応していない")
    End Function

    ''' <summary>表示する領域の大きさが変わったときに呼ぶ。</summary>
    Friend Sub UpdateBounds()
        If _handler Is Nothing Then Return
        Dim bounds As New PreviewInterop.RECT(_owner.ClientRectangle)
        _handler.SetRect(bounds)
    End Sub

    ''' <summary>表示を終えて、ハンドラとストリームを解放する。</summary>
    Friend Sub Unload()
        If _handler IsNot Nothing Then
            _handler.Unload()
            Marshal.FinalReleaseComObject(_handler)
            _handler = Nothing
        End If
        If _stream IsNot Nothing Then
            Marshal.FinalReleaseComObject(_stream)
            _stream = Nothing
        End If
        If _item <> IntPtr.Zero Then
            Marshal.Release(_item)
            _item = IntPtr.Zero
        End If
    End Sub

    ''' <summary>表示領域の子ウィンドウ（ハンドラが作ったもの）を、クラス名とプロセス名で一覧にする。</summary>
    Friend Function DescribeChildWindows() As List(Of String)
        Dim lines As New List(Of String)()
        Dim callback As New PreviewInterop.EnumWindowsProc(
            Function(hwnd, lParam)
                Dim className As New StringBuilder(256)
                PreviewInterop.GetClassName(hwnd, className, className.Capacity)
                Dim processId As UInteger = 0
                PreviewInterop.GetWindowThreadProcessId(hwnd, processId)
                Dim processName As String
                Try
                    Using owner As Process = Process.GetProcessById(CInt(processId))
                        processName = owner.ProcessName
                    End Using
                Catch ex As ArgumentException
                    processName = "（終了済み）"
                End Try
                Dim text As String = String.Format("  {0}（{1}、PID {2}、表示 {3}）", className, processName, processId, PreviewInterop.IsWindowVisible(hwnd))
                ' 表示領域の直下の子は、大きさも出す（表示領域いっぱいに広がっているかを見るため）
                If PreviewInterop.GetParent(hwnd) = _owner.Handle Then
                    Dim bounds As New PreviewInterop.RECT()
                    PreviewInterop.GetWindowRect(hwnd, bounds)
                    text &= String.Format(" 直下の子 {0}×{1}", bounds.Right - bounds.Left, bounds.Bottom - bounds.Top)
                End If
                lines.Add(text)
                Return True
            End Function)
        PreviewInterop.EnumChildWindows(_owner.Handle, callback, IntPtr.Zero)
        GC.KeepAlive(callback)
        Return lines
    End Function

    Private Shared Sub Check(hr As Integer, name As String)
        If hr < 0 Then Throw New COMException(name & " が失敗した", hr)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Unload()
    End Sub

End Class
