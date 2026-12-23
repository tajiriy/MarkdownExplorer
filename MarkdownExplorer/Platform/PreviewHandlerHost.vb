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
    ''' 表示を終えたハンドラは、<see cref="KeepAlive"/> の間、スレッドが CLSID ごとに 1 つまで解放せずに持ち、次の同じ CLSID の表示で初期化し直して使い回す
    ''' （Office のアプリを起動し直さない。02 §6.2・04 §8 の「使い回し」。M4-146）。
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

        ''' <summary>表示を終えたハンドラを残して使い回す時間（0 なら残さない。スレッドを作るときと、変えたときに渡す）。</summary>
        Private _keepAlive As TimeSpan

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
                PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラの入れ物がなくなっていたので、スレッドを作り直す")
                _worker.Abandon()
                _worker = Nothing
            End If
            If _worker IsNot Nothing AndAlso _worker.BusyLongerThan(HandlerPreview.Timeout) Then
                If _abandoned.Count < MaxAbandoned Then
                    PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラのスレッドが返らないので、捨てて新しいスレッドで作る")
                    _worker.Abandon()
                    _worker.Container.Hide()
                    _abandoned.Add(_worker)
                    _worker = Nothing
                Else
                    PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラのスレッドが返らないが、前に捨てたスレッドも返らないので、今のスレッドに頼む")
                End If
            End If
            If _worker Is Nothing Then _worker = CreateWorker(bounds.Size)
            ' 落ち着くまで入力を受けない（前の表示で受けるようにしていても）
            _worker.Container.SetInputEnabled(False)
            _worker.Container.SetSize(bounds.Size)
            _worker.Request(New HandlerRequest(path, clsid, version), bounds)
        End Sub

        ''' <summary>
        ''' 表示を終えたハンドラを残して使い回す時間（<see cref="HandlerPreview.KeepAliveFor"/>。0 なら残さない。短くしたら、過ぎたものをすぐ解放する）。
        ''' 画面が、作ったときと設定を適用したときに渡す。
        ''' </summary>
        Friend Property KeepAlive As TimeSpan
            Get
                Return _keepAlive
            End Get
            Set(value As TimeSpan)
                _keepAlive = If(value < TimeSpan.Zero, TimeSpan.Zero, value)
                If Not _disposed AndAlso _worker IsNot Nothing Then _worker.SetKeepAlive(_keepAlive)
            End Set
        End Property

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
                    PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラのスレッドが、閉じるまでに終わらなかった（入れ物を切り離して残す）")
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
            Return New HandlerThread(container, container.Handle, _keepAlive, AddressOf Report, AddressOf ReportExited)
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
            PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラのウィンドウがなくなった（表示していたアプリが終わった）: " & _shownPath)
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
                PlatformLog.Current.Write(LogLevel.Error, "プレビューハンドラの結果を出せなかった: " & result.Path, ex)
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

        ''' <summary>表示を終えて残しているハンドラと、残し始めた時刻（04 §8 の「使い回し」）。</summary>
        Private NotInheritable Class IdleHandler

            Friend Sub New(handler As PreviewHandlerInterop.IPreviewHandler)
                Me.Handler = handler
                Since = Stopwatch.GetTimestamp()
            End Sub

            Friend ReadOnly Property Handler As PreviewHandlerInterop.IPreviewHandler

            ''' <summary>残し始めた時刻（<see cref="Stopwatch.GetTimestamp"/>）。</summary>
            Friend ReadOnly Property Since As Long

            ''' <summary>残し始めてから now（<see cref="Stopwatch.GetTimestamp"/>）までの長さ。</summary>
            Friend Function Elapsed(now As Long) As TimeSpan
                Return TimeSpan.FromSeconds((now - Since) / CDbl(Stopwatch.Frequency))
            End Function

        End Class

        ''' <summary>
        ''' ハンドラ専用の STA スレッド 1 本（バックグラウンド）と、その入れ物。仕事を待つ間も、CLR の STA の待ちが COM のメッセージを回す（ストリームで初期化した
        ''' ハンドラの読み込みは、このスレッドに届く）。
        ''' </summary>
        Private NotInheritable Class HandlerThread

            Private Const E_NOINTERFACE As Integer = &H80004002
            Private Const E_FAIL As Integer = &H80004005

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
            ''' <summary>表示を終えたハンドラを残す時間（0 なら残さない）。</summary>
            Private _keepAlive As TimeSpan

            ' ---- このスレッドだけが触る ----
            Private _doneSerial As Integer
            Private _handler As PreviewHandlerInterop.IPreviewHandler
            ''' <summary><see cref="_handler"/> の CLSID。</summary>
            Private _handlerClsid As Guid
            ''' <summary><see cref="_handler"/> の初期化を呼んだ（解放の前に <c>Unload</c> を呼ぶ）。</summary>
            Private _handlerInitialized As Boolean
            ''' <summary><see cref="_handler"/> を、表示を終えた後に残してよい（作った・残したものを取り出した後、初期化か表示が失敗するまで）。</summary>
            Private _handlerReusable As Boolean
            Private _stream As IStream
            Private _item As IntPtr
            Private _shown As HandlerRequest
            Private _shownBounds As Rectangle
            ''' <summary>表示を終えて残しているハンドラ（CLSID ごとに 1 つまで。04 §8 の「使い回し」）。</summary>
            Private ReadOnly _idle As New Dictionary(Of Guid, IdleHandler)()
            ''' <summary>初期化し直しを受け付けなかった CLSID（このスレッドの間は使い回さない）。</summary>
            Private ReadOnly _noReuse As New HashSet(Of Guid)()

            ''' <param name="container">入れ物（UI スレッドだけが触る）。</param>
            ''' <param name="window">入れ物のハンドル（UI スレッドで作ったもの）。</param>
            ''' <param name="keepAlive">表示を終えたハンドラを残す時間（0 なら残さない）。</param>
            Friend Sub New(container As PreviewHandlerContainer, window As IntPtr, keepAlive As TimeSpan, report As Action(Of HandlerThread, PreviewHandlerResult),
                           exited As Action(Of HandlerThread))
                Me.Container = container
                _window = window
                _keepAlive = keepAlive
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

            ''' <summary>表示を終えたハンドラを残す時間を替える（短くなったら、過ぎたものをすぐ解放する）。</summary>
            Friend Sub SetKeepAlive(value As TimeSpan)
                SyncLock _gate
                    _keepAlive = value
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
                        ' 残しているハンドラがあれば、いちばん早く時間が来るときに起きて解放する
                        _signal.WaitOne(IdleWait())
                        If Not CatchUp() Then Exit Do
                        ReleaseIdle(expiredOnly:=True)
                    Loop
                Catch ex As Exception
                    ' 想定外（記録する。スレッドの外へ出すとアプリが落ちる）
                    PlatformLog.Current.Write(LogLevel.Error, "プレビューハンドラのスレッドが止まった", ex)
                Finally
                    Try
                        UnloadCurrent(keep:=False)
                    Catch ex As Exception
                        PlatformLog.Current.Write(LogLevel.Error, "プレビューハンドラのスレッドの後始末に失敗した", ex)
                    End Try
                    Try
                        ReleaseIdle(expiredOnly:=False)
                    Catch ex As Exception
                        PlatformLog.Current.Write(LogLevel.Error, "残したプレビューハンドラの後始末に失敗した", ex)
                    End Try
                    _exited(Me)
                End Try
            End Sub

            ''' <summary>残す時間（呼ぶたびに読む。UI スレッドが替える）。</summary>
            Private Function CurrentKeepAlive() As TimeSpan
                SyncLock _gate
                    Return _keepAlive
                End SyncLock
            End Function

            ''' <summary>次に起きるまでの待ち（ミリ秒。残しているハンドラがなければ無期限）。</summary>
            Private Function IdleWait() As Integer
                If _idle.Count = 0 Then Return Timeout.Infinite
                Dim keepAlive As TimeSpan = CurrentKeepAlive()
                Dim now As Long = Stopwatch.GetTimestamp()
                Dim earliest As Double = Double.MaxValue
                For Each idle As IdleHandler In _idle.Values
                    earliest = Math.Min(earliest, (keepAlive - idle.Elapsed(now)).TotalMilliseconds)
                Next
                ' 時計の粗さで早く起きすぎないよう、少し足す
                Return CInt(Math.Max(0.0, Math.Min(Integer.MaxValue - 1000, earliest)) + 50)
            End Function

            ''' <summary>
            ''' 残しているハンドラを解放する（expiredOnly なら、表示を終えてから残す時間がたったものだけ。残す時間が 0 なら、すべて）。Excel・PowerPoint の
            ''' プロセスは、最後のハンドラを解放すると終わる。
            ''' </summary>
            Private Sub ReleaseIdle(expiredOnly As Boolean)
                If _idle.Count = 0 Then Return
                Dim keepAlive As TimeSpan = CurrentKeepAlive()
                Dim now As Long = Stopwatch.GetTimestamp()
                For Each clsid As Guid In _idle.Keys.ToList()
                    Dim idle As IdleHandler = _idle(clsid)
                    If expiredOnly AndAlso idle.Elapsed(now) < keepAlive Then Continue For
                    _idle.Remove(clsid)
                    PlatformLog.Current.Write(LogLevel.Info, String.Format("表示の後に残したプレビューハンドラを解放した（{0}。{1:F0} 秒残した）",
                                                                      clsid.ToString("B"), idle.Elapsed(now).TotalSeconds))
                    Dim marked As Boolean = MarkBusyUnlessBusy()
                    Try
                        Marshal.FinalReleaseComObject(idle.Handler)
                    Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidComObjectException
                        PlatformLog.Current.Write(LogLevel.Info, "残したプレビューハンドラを解放できなかった（" & ex.GetType().Name & "）")
                    Finally
                        If marked Then MarkBusy(False)
                    End Try
                Next
            End Sub

            ''' <summary>clsid のハンドラを残していれば、取り出して表示中のハンドラにする（使い回す。初期化はまだ）。</summary>
            Private Function TakeIdle(clsid As Guid) As Boolean
                Dim idle As IdleHandler = Nothing
                If Not _idle.TryGetValue(clsid, idle) Then Return False
                _idle.Remove(clsid)
                SetHandler(idle.Handler, clsid)
                Return True
            End Function

            ''' <summary>作った・取り出したハンドラを、表示中のハンドラにする（まだ初期化していない。表示を終えたら残してよい）。</summary>
            Private Sub SetHandler(handler As PreviewHandlerInterop.IPreviewHandler, clsid As Guid)
                _handler = handler
                _handlerClsid = clsid
                _handlerInitialized = False
                _handlerReusable = True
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
                        ' 前の表示を終える（残す時間の間は、解放せずに残して使い回す）
                        UnloadCurrent(keep:=True)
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
            ''' 呼び出し中でなければ、呼び出し中にして True を返す（終えたら <c>MarkBusy(False)</c>）。呼び出し中（<see cref="Load"/> の途中など）なら、外側の印を
            ''' そのまま使い、False を返す（中で印を消すと、続く作成が返らなくても時間切れにならない）。
            ''' </summary>
            Private Function MarkBusyUnlessBusy() As Boolean
                SyncLock _gate
                    If _busySince <> 0 Then Return False
                    _busySince = Stopwatch.GetTimestamp()
                    Return True
                End SyncLock
            End Function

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
                    Dim clsid As Guid = request.Clsid
                    Dim hr As Integer
                    Dim unsupported As Boolean
                    ' 表示を終えて残したハンドラがあれば、作らずに初期化し直して使う（04 §8 の「使い回し」）
                    Dim reused As Boolean = TakeIdle(clsid)
                    ' 作成までの時間（使い回したときは取り出した時点。初期化し直しは「初期化まで」に入る）
                    Dim createdAt As Long = watch.ElapsedMilliseconds
                    ' 初期化し直しを受け付けないと返された（新しく作ったものが初期化できたら、そのハンドラはこのスレッドでは使い回さない）
                    Dim refused As Boolean = False
                    If reused Then
                        stage = HandlerPreviewFailure.InitializeFailed
                        _handlerInitialized = True
                        Try
                            hr = Initialize(_handler, request.Path, unsupported)
                        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidComObjectException OrElse TypeOf ex Is InvalidCastException
                            ' 切れたプロキシは、戻り値でなく例外で失敗することがある。戻り値の失敗と同じく、作り直す
                            hr = If(ex.HResult < 0, ex.HResult, E_FAIL)
                        End Try
                        If hr < 0 Then
                            ' 残している間にアプリが終わった（切断）・初期化し直しを受け付けない・ファイルが原因など。解放して新しく作る（04 §8）
                            PlatformLog.Current.Write(LogLevel.Info, "残したプレビューハンドラを初期化し直せなかったので、新しく作る（0x" & hr.ToString("X8") & "）: " & request.Path)
                            _handlerReusable = False
                            UnloadCurrent(keep:=False)
                            refused = HandlerPreview.RefusesReinitialize(hr)
                            reused = False
                            If Superseded(serial) Then Return
                        End If
                    End If
                    If Not reused Then
                        stage = HandlerPreviewFailure.CreateFailed
                        Dim instance As Object = Nothing
                        Dim iid As Guid = PreviewHandlerInterop.IID_IPreviewHandler
                        ' 別のプロセスに作る（Office は Office のアプリ自身、ほかは多くが prevhost.exe。ハンドラが落ちても巻き込まれない）
                        hr = PreviewHandlerInterop.CoCreateInstance(clsid, IntPtr.Zero, PreviewHandlerInterop.CLSCTX_LOCAL_SERVER, iid, instance)
                        Dim created As PreviewHandlerInterop.IPreviewHandler = Nothing
                        If hr >= 0 AndAlso instance IsNot Nothing Then created = TryCast(instance, PreviewHandlerInterop.IPreviewHandler)
                        If created Is Nothing Then
                            If instance IsNot Nothing Then Marshal.FinalReleaseComObject(instance)
                            If hr >= 0 Then hr = E_NOINTERFACE
                            If HandlerPreview.IsLastingFailure(hr) Then PreviewHandlerRegistry.MarkFailed(clsid)
                            Fail(request, stage, hr)
                            Return
                        End If
                        SetHandler(created, clsid)
                        createdAt = watch.ElapsedMilliseconds
                    End If
                    If Superseded(serial) Then Return
                    If Not reused Then
                        stage = HandlerPreviewFailure.InitializeFailed
                        _handlerInitialized = True
                        hr = Initialize(_handler, request.Path, unsupported)
                        If hr < 0 Then
                            _handlerReusable = False
                            UnloadCurrent(keep:=False)
                            ' 初期化のインターフェイスがどれもない（何度試しても同じ）
                            If unsupported Then PreviewHandlerRegistry.MarkFailed(clsid)
                            Fail(request, stage, hr)
                            Return
                        End If
                        If refused Then
                            ' 新しく作ったものは初期化できた。初期化し直しを受け付けないハンドラとみて、このスレッドでは使い回さない
                            PlatformLog.Current.Write(LogLevel.Info, "初期化し直しを受け付けないプレビューハンドラなので、使い回さない（" & clsid.ToString("B") & "）")
                            _noReuse.Add(clsid)
                        End If
                    End If
                    Dim initializedAt As Long = watch.ElapsedMilliseconds
                    If Superseded(serial) Then Return
                    stage = HandlerPreviewFailure.PreviewFailed
                    Dim rect As New PreviewHandlerInterop.RECT(bounds)
                    hr = _handler.SetWindow(_window, rect)
                    If hr >= 0 Then hr = _handler.DoPreview()
                    If hr < 0 Then
                        ' 初期化はできたので、表示を終えられたら残す（長いパスの xlsx などで、次の xlsx のために Excel を起動し直さない。04 §8）
                        UnloadCurrent(keep:=True)
                        Fail(request, stage, hr)
                        Return
                    End If
                    _shownBounds = bounds
                    If Superseded(serial) Then Return
                    _shown = request
                    PlatformLog.Current.Write(LogLevel.Info, String.Format("プレビューハンドラで表示した（{0}作成 {1} ms・初期化まで {2} ms・表示まで {3} ms）: {4}",
                                                                      If(reused, "使い回し・", ""), createdAt, initializedAt, watch.ElapsedMilliseconds, request.Path))
                    _report(Me, New PreviewHandlerResult(request.Version, request.Path, Nothing, 0))
                Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidComObjectException OrElse TypeOf ex Is InvalidCastException
                    ' ハンドラのプロセスが落ちた・切れたなど（PreserveSig でない呼び出し〔型の確かめ〕から来る）
                    _handlerReusable = False
                    UnloadCurrent(keep:=False)
                    Fail(request, stage, ex.HResult)
                Catch ex As Exception
                    ' 想定外（記録して、表示できなかったと知らせる。スレッドは続ける）
                    PlatformLog.Current.Write(LogLevel.Error, "プレビューハンドラで表示する途中で、想定外の失敗をした: " & request.Path, ex)
                    _handlerReusable = False
                    UnloadCurrent(keep:=False)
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
                    PlatformLog.Current.Write(LogLevel.Error, "プレビューハンドラの大きさを変える途中で、想定外の失敗をした", ex)
                    hr = ex.HResult
                    unexpected = True
                Finally
                    MarkBusy(False)
                End Try
                If unexpected Then
                    Dim current As HandlerRequest = _shown
                    _handlerReusable = False
                    UnloadCurrent(keep:=False)
                    If current IsNot Nothing Then _report(Me, New PreviewHandlerResult(current.Version, current.Path, HandlerPreviewFailure.PreviewFailed, hr))
                    Return
                End If
                If hr >= 0 Then Return
                PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラの大きさを変えられなかった（0x" & hr.ToString("X8") & "）")
                If HandlerPreview.IsDisconnected(hr) Then
                    Dim shown As HandlerRequest = _shown
                    _handlerReusable = False
                    UnloadCurrent(keep:=False)
                    If shown IsNot Nothing Then _report(Me, New PreviewHandlerResult(shown.Version, shown.Path, HandlerPreviewFailure.Ended, hr))
                End If
            End Sub

            ''' <summary>
            ''' 表示を終えて、ハンドラ・ストリーム・項目を解放する（04 §8 の 4）。ハンドラのプロセスが落ちていても続ける。keep なら、ハンドラは解放せずに残す
            ''' （残す時間が 0 でなく、残してよいハンドラで、表示を終えられたとき。同じ CLSID は 1 つまで。04 §8 の「使い回し」）。
            ''' </summary>
            Private Sub UnloadCurrent(keep As Boolean)
                _shown = Nothing
                If _handler Is Nothing AndAlso _stream Is Nothing AndAlso _item = IntPtr.Zero Then Return
                ' Load の途中（初期化し直しが失敗して作り直す前など）から呼ばれたら、Load の呼び出し中の印をそのまま使う
                Dim marked As Boolean = MarkBusyUnlessBusy()
                Try
                    If _handler IsNot Nothing Then
                        Dim handler As PreviewHandlerInterop.IPreviewHandler = _handler
                        Dim clsid As Guid = _handlerClsid
                        Dim initialized As Boolean = _handlerInitialized
                        Dim keepIt As Boolean = keep AndAlso _handlerReusable AndAlso HandlerPreview.IsReusableHandler(clsid) AndAlso CurrentKeepAlive() > TimeSpan.Zero AndAlso
                                                Not _noReuse.Contains(clsid) AndAlso Not _idle.ContainsKey(clsid)
                        _handler = Nothing
                        _handlerInitialized = False
                        _handlerReusable = False
                        ' 表示を最後まで終えられたときだけ残す（想定外の例外が出たら、解放してから外へ出す）
                        Dim kept As Boolean = False
                        Try
                            ' 初期化する前に頼みが替わったもの（作っただけ）は、表示を終えるものがない
                            If initialized OrElse Not keepIt Then
                                Dim hr As Integer = handler.Unload()
                                If hr < 0 Then keepIt = False
                            End If
                            kept = keepIt
                        Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidComObjectException
                            PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラの表示を終えられなかった（" & ex.GetType().Name & "）")
                        Finally
                            If kept Then
                                _idle(clsid) = New IdleHandler(handler)
                            Else
                                Marshal.FinalReleaseComObject(handler)
                            End If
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
                        If marked Then MarkBusy(False)
                    End Try
                End Try
            End Sub

            Private Sub Fail(request As HandlerRequest, failure As HandlerPreviewFailure, hr As Integer)
                PlatformLog.Current.Write(LogLevel.Info, "プレビューハンドラで表示できなかった（" & failure.ToString() & "、0x" & hr.ToString("X8") & "）: " & request.Path)
                _report(Me, New PreviewHandlerResult(request.Version, request.Path, failure, hr))
            End Sub

        End Class

    End Class

End Namespace
