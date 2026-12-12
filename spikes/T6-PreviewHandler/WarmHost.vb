Imports System.Runtime.InteropServices

''' <summary>
''' Office のアプリを起動し直さずに表示する 2 つのやり方を測る（M4 の 27 回目の要望。Office のプレビューを速くする）。
'''   reuse: 表示を終えた（Unload した）ハンドラを解放せずに覚え、次の同じ種類のファイルで、そのハンドラを初期化し直す
'''   spare: 表示したら、次の分のハンドラ（初期化しない）を同じ種類でもう 1 つ作っておき、次の同じ種類のファイルではそれを使う
''' どちらも、ハンドラは IInitializeWithFile で初期化する（Office は file だけに対応する。T6）。呼び出しは UI スレッドで行う（スパイク）。
''' </summary>
Friend NotInheritable Class WarmHost
    Implements IDisposable

    Private Const ERROR_ALREADY_INITIALIZED As Integer = &H800704DF

    Private ReadOnly _owner As Control
    Private ReadOnly _mode As String
    ''' <summary>CLSID ごとの、表示していないハンドラ（reuse: 表示を終えたもの。spare: まだ初期化していない控え）。</summary>
    Private ReadOnly _idle As New Dictionary(Of Guid, PreviewInterop.IPreviewHandler)()
    Private _shown As PreviewInterop.IPreviewHandler
    Private _shownClsid As Guid

    Friend Sub New(owner As Control, mode As String)
        _owner = owner
        _mode = mode
    End Sub

    Friend Sub Load(path As String, log As Action(Of String))
        Dim clsid As Guid? = PreviewHost.FindHandler(IO.Path.GetExtension(path))
        If Not clsid.HasValue Then
            log("プレビューハンドラが登録されていない: " & IO.Path.GetExtension(path))
            Return
        End If
        Dim watch As Stopwatch = Stopwatch.StartNew()
        EndShown()
        Dim ended As Double = watch.Elapsed.TotalMilliseconds
        Dim handler As PreviewInterop.IPreviewHandler = Nothing
        Dim source As String
        If _idle.TryGetValue(clsid.Value, handler) Then
            _idle.Remove(clsid.Value)
            source = If(_mode = "reuse", "使い回し", "控え")
        Else
            handler = Create(clsid.Value)
            source = "新しく作った"
        End If
        Dim created As Double = watch.Elapsed.TotalMilliseconds
        Dim hr As Integer = DirectCast(handler, PreviewInterop.IInitializeWithFile).Initialize(path, PreviewInterop.STGM_READ)
        Dim initNote As String = "0x" & hr.ToString("X8")
        If hr < 0 AndAlso source <> "新しく作った" Then
            ' 初期化し直せない（ERROR_ALREADY_INITIALIZED など）。新しく作って続ける
            Marshal.FinalReleaseComObject(handler)
            handler = Create(clsid.Value)
            source &= "（初期化し直せず " & initNote & "、新しく作った）"
            hr = DirectCast(handler, PreviewInterop.IInitializeWithFile).Initialize(path, PreviewInterop.STGM_READ)
            initNote = "0x" & hr.ToString("X8")
        End If
        Check(hr, "Initialize")
        Dim initialized As Double = watch.Elapsed.TotalMilliseconds
        Dim bounds As New PreviewInterop.RECT(_owner.ClientRectangle)
        Check(handler.SetWindow(_owner.Handle, bounds), "SetWindow")
        Check(handler.DoPreview(), "DoPreview")
        Dim previewed As Double = watch.Elapsed.TotalMilliseconds
        _shown = handler
        _shownClsid = clsid.Value
        log(String.Format("{0}: {1}、前の表示を終える {2:F0} ms、作成まで {3:F0} ms、初期化まで {4:F0} ms、DoPreview まで {5:F0} ms",
                          IO.Path.GetFileName(path), source, ended, created, initialized, previewed))
        If _mode = "spare" AndAlso Not _idle.ContainsKey(clsid.Value) Then
            ' 表示の後に、次の分を作っておく（本体では裏で作る。スパイクでは時間だけ測る）
            Dim spareWatch As Stopwatch = Stopwatch.StartNew()
            _idle(clsid.Value) = Create(clsid.Value)
            log(String.Format("  控えを作った（{0:F0} ms）", spareWatch.Elapsed.TotalMilliseconds))
        End If
    End Sub

    Private Shared Function Create(clsid As Guid) As PreviewInterop.IPreviewHandler
        Dim instance As Object = Nothing
        Dim iid As Guid = PreviewInterop.IID_IPreviewHandler
        Check(PreviewInterop.CoCreateInstance(clsid, IntPtr.Zero, PreviewInterop.CLSCTX_LOCAL_SERVER, iid, instance), "CoCreateInstance")
        Return DirectCast(instance, PreviewInterop.IPreviewHandler)
    End Function

    ''' <summary>表示中のものを終える（reuse は Unload して覚える。spare は Unload して解放する）。</summary>
    Private Sub EndShown()
        If _shown Is Nothing Then Return
        _shown.Unload()
        If _mode = "reuse" AndAlso Not _idle.ContainsKey(_shownClsid) Then
            _idle(_shownClsid) = _shown
        Else
            Marshal.FinalReleaseComObject(_shown)
        End If
        _shown = Nothing
    End Sub

    ''' <summary>覚えているハンドラをすべて解放する（Office のアプリが終わるかを見るため）。</summary>
    Friend Sub ReleaseAll()
        EndShown()
        For Each handler As PreviewInterop.IPreviewHandler In _idle.Values
            Marshal.FinalReleaseComObject(handler)
        Next
        _idle.Clear()
    End Sub

    Private Shared Sub Check(hr As Integer, name As String)
        If hr < 0 Then Throw New COMException(name & " が失敗した", hr)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        ReleaseAll()
    End Sub

End Class
