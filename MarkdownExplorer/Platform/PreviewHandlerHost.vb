Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview

Namespace Platform

    ''' <summary>OS のプレビューハンドラで表示した結果（UI スレッドへ知らせる。M4-133）。</summary>
    Friend NotInheritable Class PreviewHandlerResult

        Friend Sub New(version As Integer, path As String, failure As HandlerPreviewFailure?, hresult As Integer)
            Me.Version = version
            Me.Path = path
            Me.Failure = failure
            Me.HResult = hresult
        End Sub

        ''' <summary>表示を頼んだときの版（画面は、今の版のときだけ使う）。</summary>
        Friend ReadOnly Property Version As Integer

        Friend ReadOnly Property Path As String

        ''' <summary>表示できなかったわけ・表示をやめたわけ（表示できたら Nothing）。</summary>
        Friend ReadOnly Property Failure As HandlerPreviewFailure?

        ''' <summary>失敗した呼び出しの HRESULT（記録用）。</summary>
        Friend ReadOnly Property HResult As Integer

    End Class

    ''' <summary>
    ''' OS のプレビューハンドラ（Office 等）を、エクスプローラウィンドウのハンドラ用のパネルの中に出す（02 §6.2・04 §8・§14。M4-133）。ウィンドウごとに 1 つ作り、
    ''' UI スレッドから呼ぶ。ハンドラは、UI スレッドとは別の、ハンドラ専用の STA スレッドで作って呼ぶ（作成から表示まで、呼んだスレッドが xlsx で約 2 秒
    ''' 止まるため。技術検証 T6）。スレッドごとに、パネルの中に入れ物（<see cref="PreviewHandlerContainer"/>）を作り、ハンドラのウィンドウはその子にする。
    ''' 入れ物は、表示を頼むたびに入力を受けないようにし（ハンドラが表示の途中でフォーカスを取れないように）、画面が落ち着いたら <see cref="AllowInput"/> で
    ''' 受けるようにする。頼まれた表示は最後の 1 つだけを持ち（↑↓ で移る途中の項目は作らない）、結果は版を付けて UI スレッドへ知らせる。スレッドが
    ''' <see cref="HandlerPreview.Timeout"/> を超えて 1 つの呼び出しから返らないまま次の表示を頼まれたら、そのスレッドを捨て（入れ物を隠す）、新しいスレッドで
    ''' 作る（捨てたスレッドは、返ったら解放して終わり、入れ物を消す）。返らないまま捨てたスレッドは <see cref="MaxAbandoned"/> 本まで。ウィンドウを閉じるときに
    ''' 返らないスレッドの入れ物は、パネルから切り離して残す（<see cref="PreviewHandlerContainer.Detach"/>）。
    ''' 表示の後にハンドラのウィンドウがなくなったら（アプリが終わった。表示中は <see cref="EndedCheckInterval"/> ごとに見る）、
    ''' <see cref="HandlerPreviewFailure.Ended"/> を知らせる。
    ''' </summary>
    Friend NotInheritable Class PreviewHandlerHost
        Implements IDisposable

        ''' <summary>返らないまま捨てておくスレッドの数の上限（応答しないハンドラのたびに、スレッドとハンドラのプロセスが増えないように。04 §8）。</summary>
        Private Const MaxAbandoned As Integer = 1

        ''' <summary>
        ''' 表示中に、ハンドラのウィンドウが残っているかを見る間隔（ハンドラのプロセスが落ちた・終了させられたときは、子のウィンドウの破棄の知らせ
        ''' 〔<c>WM_PARENTNOTIFY</c>〕が来ないため。自分のウィンドウの子を数えるだけ）。
        ''' </summary>
        Private Const EndedCheckInterval As Integer = 1000

        ''' <summary>ウィンドウを閉じるときに、スレッドが表示を終えるのを待つ長さ（パネルがあるうちに終えるため。返らないスレッドは待ちきらず、入れ物を切り離す）。</summary>
        Private Shared ReadOnly CloseWait As TimeSpan = TimeSpan.FromSeconds(2)

        ''' <summary>結果を渡す UI スレッド。</summary>
        Private ReadOnly _context As SynchronizationContext

        ''' <summary>入れ物を置くパネル。</summary>
        Private ReadOnly _parent As Control

        Private ReadOnly _completed As Action(Of PreviewHandlerResult)

        ''' <summary>今のハンドラ専用のスレッド（まだ作っていない・捨てたなら Nothing）。</summary>
        Private _worker As HandlerThread

        ''' <summary>返らないまま捨てたスレッド（終わったら、入れ物を消して除く）。</summary>
        Private ReadOnly _abandoned As New List(Of HandlerThread)()

        ''' <summary>今頼んでいる版（頼んでいない・表示を終えたなら 0）。結果は、この版のものだけを画面へ渡す（遅れて届いた前の結果で、表示中の版を書き換えない）。</summary>
        Private _requestedVersion As Integer

        ''' <summary>今のスレッドで表示できた版とパス（表示を頼み直す・終える・失敗を知らせると 0）。表示の後の終了を知らせるのに使う。</summary>
        Private _shownVersion As Integer
        Private _shownPath As String

        ''' <summary>表示した後に、ハンドラのウィンドウを入れ物の子に見た（見る前に「ない」と決めない。ウィンドウを後から作るハンドラのため）。</summary>
        Private _sawChild As Boolean

        ''' <summary>表示中に、ハンドラのウィンドウが残っているかを見る時計（UI スレッド）。</summary>
        Private ReadOnly _endedCheck As New System.Windows.Forms.Timer() With {.Interval = EndedCheckInterval}

        Private _disposed As Boolean

        <DllImport("user32.dll", SetLastError:=False)>
        Private Shared Function GetForegroundWindow() As IntPtr
        End Function

        ''' <summary>window が前面の窓か（ハンドラのアプリが落ちた後に、アクティブに戻すかを決める）。</summary>
        Friend Shared Function IsForeground(window As IntPtr) As Boolean
            Return window <> IntPtr.Zero AndAlso GetForegroundWindow() = window
        End Function

        ''' <summary>UI スレッドで作る。parent はハンドラ用のパネル、completed は結果を UI スレッドで受け取る。</summary>
        Friend Sub New(parent As Control, completed As Action(Of PreviewHandlerResult))
            If parent Is Nothing Then Throw New ArgumentNullException(NameOf(parent))
            If completed Is Nothing Then Throw New ArgumentNullException(NameOf(completed))
            _context = SynchronizationContext.Current
            If _context Is Nothing Then Throw New InvalidOperationException("UI スレッドで作ってください。")
            _parent = parent
            _completed = completed
            AddHandler _endedCheck.Tick, AddressOf EndedCheck_Tick
        End Sub

        ''' <summary>
        ''' path を、ハンドラ clsid で、パネルの bounds（クライアントの座標。実際の画素）に出すよう頼む。前の表示は、新しいものを作る前に終える。
        ''' 結果は version を付けて知らせる。
        ''' </summary>
        Friend Sub Show(path As String, clsid As Guid, bounds As Rectangle, version As Integer)
            If _disposed Then Return
            _requestedVersion = version
            ForgetShown()
            If _worker IsNot Nothing AndAlso _worker.Container.IsDisposed Then
                ' 入れ物のウィンドウが、パネルのハンドルの作り直しなどで消えていた（そのスレッドには出す先がない）。終えて、作り直す
                AppServices.Log.Write(LogLevel.Info, "プレビューハンドラの入れ物がなくなっていたので、スレッドを作り直す")
                _worker.Abandon()
                _worker = Nothing
            End If
            If _worker IsNot Nothing AndAlso _worker.BusyLongerThan(HandlerPreview.Timeout) Then
                If _abandoned.Count < MaxAbandoned Then
                    AppServices.Log.Write(LogLevel.Info, "プレビューハンドラのスレッドが返らないので、捨てて新しいスレッドで作る")
                    _worker.Abandon()
                    _worker.Container.Hide()
                    _abandoned.Add(_worker)
                    _worker = Nothing
                Else
                    AppServices.Log.Write(LogLevel.Info, "プレビューハンドラのスレッドが返らないが、前に捨てたスレッドも返らないので、今のスレッドに頼む")
                End If
            End If
            If _worker Is Nothing Then _worker = CreateWorker(bounds.Size)
            ' 落ち着くまで入力を受けない（前の表示で受けるようにしていても）
            _worker.Container.SetInputEnabled(False)
            _worker.Container.SetSize(bounds.Size)
            _worker.Request(New HandlerRequest(path, clsid, version), bounds)
        End Sub

        ''' <summary>パネルの大きさが変わった（入れ物を合わせ、表示中なら <c>SetRect</c> で合わせる）。</summary>
        Friend Sub Resize(bounds As Rectangle)
            If _disposed OrElse _worker Is Nothing Then Return
            _worker.Container.SetSize(bounds.Size)
            _worker.Resize(bounds)
        End Sub

        ''' <summary>
        ''' 表示中のハンドラが入力（クリック・ホイール・フォーカス）を受けられるようにする（version が表示できた版のときだけ。表示して画面が落ち着いてから
        ''' 呼ぶ。02 §6.2）。
        ''' </summary>
        Friend Sub AllowInput(version As Integer)
            If _disposed OrElse _worker Is Nothing OrElse version = 0 OrElse version <> _shownVersion Then Return
            _worker.Container.SetInputEnabled(True)
        End Sub

        ''' <summary>表示を終える（ほかのものを出す・プレビューを隠すとき）。</summary>
        Friend Sub Clear()
            If _disposed OrElse _worker Is Nothing Then Return
            _requestedVersion = 0
            ForgetShown()
            _worker.Request(Nothing, Rectangle.Empty)
        End Sub

        ''' <summary>
        ''' 表示を終え、スレッドを終える（ウィンドウを閉じるとき。今のスレッドが終えるのを <see cref="CloseWait"/> まで待つ。捨てたスレッドは待たない）。
        ''' 終わらなかったスレッドと捨てたスレッドの入れ物は、パネルから切り離す（ウィンドウの破棄が、応答しないハンドラのウィンドウで止まらないように）。
        ''' </summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            _requestedVersion = 0
            ForgetShown()
            _endedCheck.Dispose()
            If _worker IsNot Nothing Then
                _worker.Abandon()
                ' UI スレッドの待ち（CLR の STA の待ち）は、ハンドラのウィンドウの破棄で送られるメッセージを処理しながら待つ
                If Not _worker.Join(CloseWait) Then
                    AppServices.Log.Write(LogLevel.Info, "プレビューハンドラのスレッドが、閉じるまでに終わらなかった（入れ物を切り離して残す）")
                    _worker.Container.Detach()
                End If
                _worker = Nothing
            End If
            ' 捨てたスレッドは、返っていれば終わった知らせ（OnWorkerExited）で入れ物を消す。返っていなければ残す
            For Each abandoned As HandlerThread In _abandoned
                abandoned.Container.Detach()
            Next
        End Sub

        Private Function CreateWorker(size As Size) As HandlerThread
            ' ハンドルは UI スレッドで作ってから渡す（ハンドラ専用のスレッドは、入れ物のハンドルだけを使う）
            Dim container As New PreviewHandlerContainer(_parent, size)
            Return New HandlerThread(container, container.Handle, AddressOf Report, AddressOf ReportExited)
        End Function

        ''' <summary>表示中の版を忘れる（見る時計も止める）。</summary>
        Private Sub ForgetShown()
            _shownVersion = 0
            _sawChild = False
            _endedCheck.Stop()
        End Sub

        ''' <summary>
        ''' 表示中に、ハンドラのウィンドウが残っているかを見る。一度見たウィンドウがなくなっていたら（アプリが終わった・落ちた）、解放して
        ''' <see cref="HandlerPreviewFailure.Ended"/> を知らせる。
        ''' </summary>
        Private Sub EndedCheck_Tick(sender As Object, e As EventArgs)
            If _disposed OrElse _worker Is Nothing OrElse _shownVersion = 0 OrElse _shownVersion <> _requestedVersion Then
                _endedCheck.Stop()
                Return
            End If
            If _worker.Container.HasChildWindow Then
                _sawChild = True
                Return
            End If
            If Not _sawChild Then Return
            Dim result As New PreviewHandlerResult(_shownVersion, _shownPath, HandlerPreviewFailure.Ended, 0)
            AppServices.Log.Write(LogLevel.Info, "プレビューハンドラのウィンドウがなくなった（表示していたアプリが終わった）: " & _shownPath)
            ForgetShown()
            _worker.Request(Nothing, Rectangle.Empty)
            Deliver(_worker, result)
        End Sub

        ''' <summary>ハンドラ専用のスレッドで呼ばれる。UI スレッドへ渡す。</summary>
        Private Sub Report(worker As HandlerThread, result As PreviewHandlerResult)
            Post(Sub() Deliver(worker, result))
        End Sub

        ''' <summary>ハンドラ専用のスレッドが終わる直前に呼ばれる。UI スレッドで、捨てたスレッドの入れ物を消す。</summary>
        Private Sub ReportExited(worker As HandlerThread)
            Post(Sub() OnWorkerExited(worker))
        End Sub

        Private Sub Post(action As Action)
            Try
                _context.Post(Sub(state) action(), Nothing)
            Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
                ' UI スレッドが終わる途中（渡す先がない・破棄した）
            End Try
        End Sub

        ''' <summary>
        ''' 結果を画面へ渡す（今のスレッドの、今頼んでいる版のものだけ。捨てたスレッドの結果と、頼み直す・終える前に出て遅れて届いた結果は使わない）。
        ''' </summary>
        Private Sub Deliver(worker As HandlerThread, result As PreviewHandlerResult)
            If _disposed OrElse worker IsNot _worker OrElse result.Version <> _requestedVersion Then Return
            If result.Failure.HasValue Then
                ForgetShown()
            Else
                _shownVersion = result.Version
                _shownPath = result.Path
                _sawChild = _worker.Container.HasChildWindow
                _endedCheck.Start()
            End If
            Try
                _completed(result)
            Catch ex As Exception
                ' 想定外（記録する。UI スレッドのメッセージの処理の外へ出さない）
                AppServices.Log.Write(LogLevel.Error, "プレビューハンドラの結果を出せなかった: " & result.Path, ex)
            End Try
        End Sub

        Private Sub OnWorkerExited(worker As HandlerThread)
            _abandoned.Remove(worker)
            If worker Is _worker Then _worker = Nothing
            ' ハンドラのウィンドウは、スレッドが終わる前に Unload で消えている（返らないままのものは消さない）。切り離した入れ物も、ここで消す
            worker.Container.Dispose()
        End Sub

        ''' <summary>頼まれた表示（作った後は変えない）。</summary>
        Private NotInheritable Class HandlerRequest

            Friend Sub New(path As String, clsid As Guid, version As Integer)
                Me.Path = path
                Me.Clsid = clsid
                Me.Version = version
            End Sub

            Friend ReadOnly Property Path As String
            Friend ReadOnly Property Clsid As Guid
            Friend ReadOnly Property Version As Integer

        End Class

        ''' <summary>
        ''' ハンドラ専用の STA スレッド 1 本（バックグラウンド）と、その入れ物。仕事を待つ間も、CLR の STA の待ちが COM のメッセージを回す（ストリームで初期化した
        ''' ハンドラの読み込みは、このスレッドに届く）。
        ''' </summary>
        Private NotInheritable Class HandlerThread

            Private Const E_NOINTERFACE As Integer = &H80004002
            Private Const RPC_E_SERVER_DIED As Integer = &H80010007
            Private Const RPC_E_DISCONNECTED As Integer = &H80010108
            Private Const RPC_E_SERVER_DIED_DNE As Integer = &H80010012
            Private Const CO_E_OBJNOTCONNECTED As Integer = &H800401FD
            Private Const RPC_S_SERVER_UNAVAILABLE As Integer = &H800706BA

            Private ReadOnly _window As IntPtr
            Private ReadOnly _report As Action(Of HandlerThread, PreviewHandlerResult)
            Private ReadOnly _exited As Action(Of HandlerThread)
            Private ReadOnly _signal As New AutoResetEvent(False)
            Private ReadOnly _thread As Thread

            ' ---- _gate で守る（UI スレッドとこのスレッドの両方が触る） ----
            Private ReadOnly _gate As New Object()
            ''' <summary>出したいもの（Nothing なら何も出さない）。</summary>
            Private _wanted As HandlerRequest
            ''' <summary>出したいものを替えた回数（このスレッドは、終えた回数と比べて追いつく）。</summary>
            Private _wantedSerial As Integer
            Private _bounds As Rectangle
            Private _stopping As Boolean
            ''' <summary>呼び出しを始めた時刻（<see cref="Stopwatch.GetTimestamp"/>。呼び出しの外では 0）。</summary>
            Private _busySince As Long

            ' ---- このスレッドだけが触る ----
            Private _doneSerial As Integer
            Private _handler As PreviewHandlerInterop.IPreviewHandler
            Private _stream As IStream
            Private _item As IntPtr
            Private _shown As HandlerRequest
            Private _shownBounds As Rectangle

            ''' <param name="container">入れ物（UI スレッドだけが触る）。</param>
            ''' <param name="window">入れ物のハンドル（UI スレッドで作ったもの）。</param>
            Friend Sub New(container As PreviewHandlerContainer, window As IntPtr, report As Action(Of HandlerThread, PreviewHandlerResult), exited As Action(Of HandlerThread))
                Me.Container = container
                _window = window
                _report = report
                _exited = exited
                _thread = New Thread(AddressOf Run) With {.IsBackground = True, .Name = "PreviewHandler"}
                _thread.SetApartmentState(ApartmentState.STA)
                _thread.Start()
            End Sub

            ''' <summary>このスレッドのハンドラのウィンドウを入れる入れ物（UI スレッドだけが触る）。</summary>
            Friend ReadOnly Property Container As PreviewHandlerContainer

            ''' <summary>スレッドが終わるのを timeout まで待つ（終わったら True）。</summary>
            Friend Function Join(timeout As TimeSpan) As Boolean
                Return _thread.Join(timeout)
            End Function

            ''' <summary>出したいものを替える（request が Nothing なら何も出さない）。bounds は空なら今のまま。</summary>
            Friend Sub Request(request As HandlerRequest, bounds As Rectangle)
                SyncLock _gate
                    _wanted = request
                    _wantedSerial += 1
                    If Not bounds.IsEmpty Then _bounds = bounds
                End SyncLock
                _signal.Set()
            End Sub

            Friend Sub Resize(bounds As Rectangle)
                SyncLock _gate
                    _bounds = bounds
                End SyncLock
                _signal.Set()
            End Sub

            ''' <summary>1 つの呼び出しから limit を超えて返っていない。</summary>
            Friend Function BusyLongerThan(limit As TimeSpan) As Boolean
                SyncLock _gate
                    Return _busySince <> 0 AndAlso Stopwatch.GetTimestamp() - _busySince > CLng(limit.TotalSeconds * Stopwatch.Frequency)
                End SyncLock
            End Function

            ''' <summary>終える（今の呼び出しが返ったら、表示を終えて解放し、スレッドを終える）。</summary>
            Friend Sub Abandon()
                SyncLock _gate
                    _stopping = True
                End SyncLock
                _signal.Set()
            End Sub

            Private Sub Run()
                Try
                    Do
                        _signal.WaitOne()
                    Loop While CatchUp()
                Catch ex As Exception
                    ' 想定外（記録する。スレッドの外へ出すとアプリが落ちる）
                    AppServices.Log.Write(LogLevel.Error, "プレビューハンドラのスレッドが止まった", ex)
                Finally
                    Try
                        UnloadCurrent()
                    Catch ex As Exception
                        AppServices.Log.Write(LogLevel.Error, "プレビューハンドラのスレッドの後始末に失敗した", ex)
                    End Try
                    _exited(Me)
                End Try
            End Sub

            ''' <summary>最新の頼みと大きさに追いつく。終えるなら False。</summary>
            Private Function CatchUp() As Boolean
                Do
                    Dim request As HandlerRequest
                    Dim serial As Integer
                    Dim bounds As Rectangle
                    SyncLock _gate
                        If _stopping Then Return False
                        request = _wanted
                        serial = _wantedSerial
                        bounds = _bounds
                    End SyncLock
                    If serial <> _doneSerial Then
                        _doneSerial = serial
                        UnloadCurrent()
                        If request IsNot Nothing Then Load(request, serial, bounds)
                    ElseIf _handler IsNot Nothing AndAlso bounds <> _shownBounds Then
                        _shownBounds = bounds
                        ApplyBounds(bounds)
                    Else
                        Return True
                    End If
                Loop
            End Function

            ''' <summary>頼みが替わった・終えるよう言われた（作る途中でやめる）。</summary>
            Private Function Superseded(serial As Integer) As Boolean
                SyncLock _gate
                    Return _stopping OrElse serial <> _wantedSerial
                End SyncLock
            End Function

            Private Sub MarkBusy(busy As Boolean)
                SyncLock _gate
                    _busySince = If(busy, Stopwatch.GetTimestamp(), 0L)
                End SyncLock
            End Sub

            ''' <summary>
            ''' 作って、初期化して、入れ物に出す（04 §8 の 1〜3）。途中で頼みが替わったら、そこでやめる（解放は、次の <see cref="CatchUp"/> か、終えるときの
            ''' <see cref="UnloadCurrent"/>）。何度試しても使えないハンドラは、アプリを終えるまで使わない（<see cref="PreviewHandlerRegistry.MarkFailed"/>）。
            ''' </summary>
            Private Sub Load(request As HandlerRequest, serial As Integer, bounds As Rectangle)
                ' 前の表示を終える間に、頼みが替わった・捨てられた（返らなかった Unload から戻ったときなど）。作らない
                If Superseded(serial) Then Return
                Dim stage As HandlerPreviewFailure = HandlerPreviewFailure.CreateFailed
                Dim watch As Stopwatch = Stopwatch.StartNew()
                MarkBusy(True)
                Try
                    Dim instance As Object = Nothing
                    Dim clsid As Guid = request.Clsid
                    Dim iid As Guid = PreviewHandlerInterop.IID_IPreviewHandler
                    ' 別のプロセスに作る（Office は Office のアプリ自身、ほかは多くが prevhost.exe。ハンドラが落ちても巻き込まれない）
                    Dim hr As Integer = PreviewHandlerInterop.CoCreateInstance(clsid, IntPtr.Zero, PreviewHandlerInterop.CLSCTX_LOCAL_SERVER, iid, instance)
                    If hr >= 0 AndAlso instance IsNot Nothing Then _handler = TryCast(instance, PreviewHandlerInterop.IPreviewHandler)
                    If _handler Is Nothing Then
                        If instance IsNot Nothing Then Marshal.FinalReleaseComObject(instance)
                        If hr >= 0 Then hr = E_NOINTERFACE
                        If HandlerPreview.IsLastingFailure(hr) Then PreviewHandlerRegistry.MarkFailed(clsid)
                        Fail(request, stage, hr)
                        Return
                    End If
                    Dim created As Long = watch.ElapsedMilliseconds
                    If Superseded(serial) Then Return
                    stage = HandlerPreviewFailure.InitializeFailed
                    Dim unsupported As Boolean
                    hr = Initialize(instance, request.Path, unsupported)
                    If hr < 0 Then
                        UnloadCurrent()
                        ' 初期化のインターフェイスがどれもない（何度試しても同じ）
                        If unsupported Then PreviewHandlerRegistry.MarkFailed(clsid)
                        Fail(request, stage, hr)
                        Return
                    End If
                    Dim initialized As Long = watch.ElapsedMilliseconds
                    If Superseded(serial) Then Return
                    stage = HandlerPreviewFailure.PreviewFailed
                    Dim rect As New PreviewHandlerInterop.RECT(bounds)
                    hr = _handler.SetWindow(_window, rect)
                    If hr >= 0 Then hr = _handler.DoPreview()
                    If hr < 0 Then
                        UnloadCurrent()
                        Fail(request, stage, hr)
                        Return
                    End If
                    _shownBounds = bounds
                    If Superseded(serial) Then Return
                    _shown = request
                    AppServices.Log.Write(LogLevel.Info, String.Format("プレビューハンドラで表示した（作成 {0} ms・初期化まで {1} ms・表示まで {2} ms）: {3}",
                                                                      created, initialized, watch.ElapsedMilliseconds, request.Path))
                    _report(Me, New PreviewHandlerResult(request.Version, request.Path, Nothing, 0))
                Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidComObjectException OrElse TypeOf ex Is InvalidCastException
                    ' ハンドラのプロセスが落ちた・切れたなど（PreserveSig でない呼び出し〔型の確かめ〕から来る）
                    UnloadCurrent()
                    Fail(request, stage, ex.HResult)
                Catch ex As Exception
                    ' 想定外（記録して、表示できなかったと知らせる。スレッドは続ける）
                    AppServices.Log.Write(LogLevel.Error, "プレビューハンドラで表示する途中で、想定外の失敗をした: " & request.Path, ex)
                    UnloadCurrent()
                    Fail(request, stage, ex.HResult)
                Finally
                    MarkBusy(False)
                End Try
            End Sub

            ''' <summary>
            ''' ハンドラが対応しているもので初期化する（ストリーム → 項目 → ファイルの順。標準エクスプローラと同じく、ストリームが先。Office はファイルだけ。T6）。
            ''' ストリームは <c>\\?\</c> を付けたパスで、ほかのアプリの書き込み・名前の変更・削除を妨げずに開き（M4-130 で確かめた）、項目とファイルは付けない
            ''' パスで渡す（04 §4.3・01 §7.3。Office のアプリは、長いパスのファイルを開けない。04 §8）。どれにも対応していなければ unsupported を True にする。
            ''' </summary>
            Private Function Initialize(instance As Object, path As String, ByRef unsupported As Boolean) As Integer
                unsupported = False
                Dim mode As Integer = PreviewHandlerInterop.STGM_READ
                Dim withStream As PreviewHandlerInterop.IInitializeWithStream = TryCast(instance, PreviewHandlerInterop.IInitializeWithStream)
                If withStream IsNot Nothing Then
                    Dim hr As Integer = PreviewHandlerInterop.SHCreateStreamOnFileEx(LongPath.ToExtended(path), mode Or PreviewHandlerInterop.STGM_SHARE_DENY_NONE, 0, False,
                                                                                    IntPtr.Zero, _stream)
                    If hr < 0 Then Return hr
                    Return withStream.Initialize(_stream, mode)
                End If
                Dim withItem As PreviewHandlerInterop.IInitializeWithItem = TryCast(instance, PreviewHandlerInterop.IInitializeWithItem)
                If withItem IsNot Nothing Then
                    Dim iid As Guid = PreviewHandlerInterop.IID_IShellItem
                    Dim hr As Integer = PreviewHandlerInterop.SHCreateItemFromParsingName(path, IntPtr.Zero, iid, _item)
                    If hr < 0 Then Return hr
                    Return withItem.Initialize(_item, mode)
                End If
                Dim withFile As PreviewHandlerInterop.IInitializeWithFile = TryCast(instance, PreviewHandlerInterop.IInitializeWithFile)
                If withFile IsNot Nothing Then Return withFile.Initialize(path, mode)
                unsupported = True
                Return E_NOINTERFACE
            End Function

            ''' <summary>
            ''' 表示中のハンドラの大きさを合わせる。ハンドラのプロセスが切れていたら（落ちた・終わった）、解放して <see cref="HandlerPreviewFailure.Ended"/> を
            ''' 知らせる。想定外の失敗は、解放して <see cref="HandlerPreviewFailure.PreviewFailed"/> を知らせる。ほかの失敗は記録だけ。
            ''' </summary>
            Private Sub ApplyBounds(bounds As Rectangle)
                Dim hr As Integer
                Dim unexpected As Boolean
                MarkBusy(True)
                Try
                    Dim rect As New PreviewHandlerInterop.RECT(bounds)
                    hr = _handler.SetRect(rect)
                Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidComObjectException
                    hr = ex.HResult
                Catch ex As Exception
                    ' 想定外（記録して、表示をやめたと知らせる。スレッドは続ける）
                    AppServices.Log.Write(LogLevel.Error, "プレビューハンドラの大きさを変える途中で、想定外の失敗をした", ex)
                    hr = ex.HResult
                    unexpected = True
                Finally
                    MarkBusy(False)
                End Try
                If unexpected Then
                    Dim current As HandlerRequest = _shown
                    UnloadCurrent()
                    If current IsNot Nothing Then _report(Me, New PreviewHandlerResult(current.Version, current.Path, HandlerPreviewFailure.PreviewFailed, hr))
                    Return
                End If
                If hr >= 0 Then Return
                AppServices.Log.Write(LogLevel.Info, "プレビューハンドラの大きさを変えられなかった（0x" & hr.ToString("X8") & "）")
                Select Case hr
                    Case RPC_E_SERVER_DIED, RPC_E_DISCONNECTED, RPC_E_SERVER_DIED_DNE, CO_E_OBJNOTCONNECTED, RPC_S_SERVER_UNAVAILABLE
                        Dim shown As HandlerRequest = _shown
                        UnloadCurrent()
                        If shown IsNot Nothing Then _report(Me, New PreviewHandlerResult(shown.Version, shown.Path, HandlerPreviewFailure.Ended, hr))
                End Select
            End Sub

            ''' <summary>表示を終えて、ハンドラ・ストリーム・項目を解放する（04 §8 の 4）。ハンドラのプロセスが落ちていても続ける。</summary>
            Private Sub UnloadCurrent()
                _shown = Nothing
                If _handler Is Nothing AndAlso _stream Is Nothing AndAlso _item = IntPtr.Zero Then Return
                MarkBusy(True)
                Try
                    If _handler IsNot Nothing Then
                        Dim handler As PreviewHandlerInterop.IPreviewHandler = _handler
                        _handler = Nothing
                        Try
                            handler.Unload()
                        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidComObjectException
                            AppServices.Log.Write(LogLevel.Info, "プレビューハンドラの表示を終えられなかった（" & ex.GetType().Name & "）")
                        Finally
                            Marshal.FinalReleaseComObject(handler)
                        End Try
                    End If
                Finally
                    ' ハンドラの後始末が想定外の失敗をしても、ストリーム（ファイルを開いている）と項目は解放する
                    Try
                        If _stream IsNot Nothing Then
                            Dim stream As IStream = _stream
                            _stream = Nothing
                            Marshal.FinalReleaseComObject(stream)
                        End If
                    Finally
                        If _item <> IntPtr.Zero Then
                            Dim item As IntPtr = _item
                            _item = IntPtr.Zero
                            Marshal.Release(item)
                        End If
                        MarkBusy(False)
                    End Try
                End Try
            End Sub

            Private Sub Fail(request As HandlerRequest, failure As HandlerPreviewFailure, hr As Integer)
                AppServices.Log.Write(LogLevel.Info, "プレビューハンドラで表示できなかった（" & failure.ToString() & "、0x" & hr.ToString("X8") & "）: " & request.Path)
                _report(Me, New PreviewHandlerResult(request.Version, request.Path, failure, hr))
            End Sub

        End Class

    End Class

End Namespace
