Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Viewer

''' <summary>
''' 表示中の文書の自動リロードの監視（02 §7.4、04 §4.4）。プレビュー（M2-44a）とビューワ（M2-44）で共有する（M3-00f）。文書のフォルダの直下を監視し、
''' 文書に関わる知らせだけを受けて、最後の知らせから少し待ってまとめ（<see cref="ReloadDebounce"/>）、読み直す時になったら <see cref="ReloadDue"/> を起こす。
''' 監視がエラーで続けられなくなったら張り直して読み直す（同じフォルダで <see cref="MaxErrors"/> 回を超えたら、張れなかった場所として扱う）。張れなかった
''' フォルダには、もう張りに行かない。読み込みが返っていない（止まった）場所では張らない（次に張るときに、また確かめる。M3-00a）。
''' UI スレッドで作り、UI スレッドで使う（監視のイベントはスレッドプールで受けて、UI スレッドへ渡す）。
''' </summary>
Friend NotInheritable Class DocumentReloadWatcher
    Implements IDisposable

    ''' <summary>監視の状態（ビューワはステータスバーに出す）。</summary>
    Friend Enum WatchState
        ''' <summary>監視していない（張っている途中を含む）。</summary>
        None
        ''' <summary>監視している。</summary>
        Watching
        ''' <summary>張れなかった（長いパス・切断・アクセス拒否・監視に対応しないファイルシステム・エラーが続いた）。</summary>
        Failed
        ''' <summary>場所が応答しないので張らなかった。</summary>
        Stalled
    End Enum

    ''' <summary>監視のエラーで張り直す回数の上限（同じフォルダで、これを超えたら張りに行かない）。</summary>
    Friend Const MaxErrors As Integer = 3

    ''' <summary>張れなかったフォルダを覚える上限（超えたら忘れる）。</summary>
    Private Const MaxFailedFolders As Integer = 100

    Private ReadOnly _owner As Control
    Private ReadOnly _timer As Timer
    Private ReadOnly _name As String
    Private ReadOnly _isLoading As Func(Of Boolean)

    ''' <summary>知らせを受ける文書（UI スレッドで書き、監視のスレッドが知らせを絞るのに読む。Volatile で読み書きする）。</summary>
    Private _document As String

    ''' <summary>張っている監視（張っている途中・張っていなければ Nothing）。</summary>
    Private _watcher As IO.FileSystemWatcher

    ''' <summary>張っている・張っている途中のフォルダ。</summary>
    Private _folder As String

    ''' <summary>張り直した回数（張っている間に替えた・やめたら、張り終えた監視を捨てる）。</summary>
    Private _version As Integer

    ''' <summary>張れなかったフォルダ（もう張りに行かない）。</summary>
    Private ReadOnly _failed As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>監視のエラーで張り直したフォルダと回数（続けば、張れなかった場所として扱う）。</summary>
    Private _errorFolder As String
    Private _errors As Integer

    ''' <summary>知らせのまとめ。</summary>
    Private ReadOnly _debounce As New ReloadDebounce()

    ''' <summary>読めなかったのでやり直した回数（知らせをまとめて読み直すたびに 0 に戻す）。</summary>
    Private _retries As Integer

    Private _state As WatchState = WatchState.None
    Private _disposed As Boolean

    ''' <summary>
    ''' owner は UI スレッドへ渡す先（閉じたら知らせを捨てる）、timer は知らせをまとめるタイマー（デザイナに置いたもの。Tick はここで受ける）、name は記録に
    ''' 書く名前（「プレビュー」「ビューワ」）、isLoading は利用者の読み込みの途中か（その間は、読み直しを待たせる）。
    ''' </summary>
    Friend Sub New(owner As Control, timer As Timer, name As String, isLoading As Func(Of Boolean))
        If owner Is Nothing Then Throw New ArgumentNullException(NameOf(owner))
        If timer Is Nothing Then Throw New ArgumentNullException(NameOf(timer))
        If isLoading Is Nothing Then Throw New ArgumentNullException(NameOf(isLoading))
        _owner = owner
        _timer = timer
        _name = name
        _isLoading = isLoading
        AddHandler _timer.Tick, AddressOf Timer_Tick
    End Sub

    ''' <summary>読み直す時になった（UI スレッド。知らせを受ける文書は <see cref="Document"/>）。</summary>
    Friend Event ReloadDue As EventHandler

    ''' <summary>監視の状態が変わった（UI スレッド）。</summary>
    Friend Event StateChanged As EventHandler

    ''' <summary>知らせを受ける文書（なければ Nothing）。</summary>
    Friend ReadOnly Property Document As String
        Get
            Return _document
        End Get
    End Property

    ''' <summary>監視の状態。</summary>
    Friend ReadOnly Property State As WatchState
        Get
            Return _state
        End Get
    End Property

    ''' <summary>張っている・張っている途中のフォルダ（なければ Nothing）。</summary>
    Friend ReadOnly Property Folder As String
        Get
            Return _folder
        End Get
    End Property

    ''' <summary>知らせを受ける文書を替える（Nothing なら受けない）。前の文書の待っている知らせは捨てる。監視は替えない。</summary>
    Friend Sub SetDocument(path As String)
        If String.Equals(path, _document, StringComparison.OrdinalIgnoreCase) Then Return
        Threading.Volatile.Write(_document, path)
        _debounce.Clear()
        _timer.Stop()
    End Sub

    ''' <summary>
    ''' folder を監視する（フォルダを開くので、UI スレッドの外で張る）。同じフォルダを張っていれば、そのまま。張れなかったフォルダと、読み込みが返っていない
    ''' 場所には張らない（止まった場所は覚えないので、次に呼ばれたときに、また確かめる）。Nothing なら監視をやめる。
    ''' </summary>
    Friend Sub Watch(folder As String)
        If folder Is Nothing Then
            StopWatching()
            Return
        End If
        If String.Equals(folder, _folder, StringComparison.OrdinalIgnoreCase) Then Return
        ' 状態は、次の状態が決まってから替える（張れなかった場所で呼ばれるたびに、いったん「監視していない」に戻して表示をちらつかせない）
        ReleaseWatcher()
        If _failed.Contains(folder) Then
            SetState(WatchState.Failed)
            Return
        End If
        ' 読み込みが返っていない（止まった）場所では張らない（フォルダを開く処理は取り消せないので、塞がれるスレッドを積み上げない。M3-00a）
        If AppServices.PreviewReads.IsStalled(folder) Then
            AppServices.Log.Write(LogLevel.Info, _name & "の自動リロード: 場所が応答しないので、監視を張らない: " & folder)
            SetState(WatchState.Stalled)
            Return
        End If
        SetState(WatchState.None)
        StartWatching(folder)
    End Sub

    Private Async Sub StartWatching(folder As String)
        _folder = folder
        Dim version As Integer = _version
        Dim watcher As IO.FileSystemWatcher
        Try
            watcher = Await Task.Run(Function() CreateWatcher(folder))
        Catch ex As Exception
            ' 想定内（長すぎるパス・切断・アクセス拒否・監視に対応しないファイルシステム）は Warning、それ以外は Error。どちらでも表示は続ける
            Dim expected As Boolean = LocationChecker.IsExpected(ex) OrElse TypeOf ex Is PlatformNotSupportedException
            AppServices.Log.Write(If(expected, LogLevel.Warning, LogLevel.Error), _name & "の自動リロードで、フォルダを監視できない: " & folder, ex)
            If Not _disposed AndAlso version = _version Then
                RememberFailed(folder)
                _folder = Nothing
                SetState(WatchState.Failed)
            End If
            Return
        End Try
        If _disposed OrElse version <> _version Then
            watcher.Dispose()
            Return
        End If
        _watcher = watcher
        AppServices.Log.Write(LogLevel.Debug, _name & ": 変更の監視を張った: " & folder)
        SetState(WatchState.Watching)
    End Sub

    ''' <summary>
    ''' 監視を作って有効にする（フォルダを開く。UI スレッドから呼ばない）。直下だけを、名前・大きさ・更新日時の変化で見る（属性は見ない。クラウドのみ⇔ローカルの
    ''' 切り替わりでは読み直さない）。イベントはスレッドプールで起きる。長いパスのフォルダは、いちばん近い短い祖先に配下ごと張る（FileSystemWatcher が長いパスに
    ''' 張れないため。知らせは文書のパスで絞るので、配下の知らせは捨てられる。04 §4.4）。
    ''' </summary>
    Private Function CreateWatcher(folder As String) As IO.FileSystemWatcher
        Dim scope As FolderWatchScope = FolderWatchScope.Create(folder)
        If scope Is Nothing Then Throw New IO.PathTooLongException("パスが長く、監視を張れる短い祖先がドライブの直下・共有しかないので張らない: " & folder)
        Dim watcher As New IO.FileSystemWatcher(scope.WatchPath) With {
            .IncludeSubdirectories = scope.IncludeSubdirectories,
            .NotifyFilter = IO.NotifyFilters.FileName Or IO.NotifyFilters.LastWrite Or IO.NotifyFilters.Size,
            .InternalBufferSize = 64 * 1024}
        Try
            AddHandler watcher.Created, AddressOf Watcher_Changed
            AddHandler watcher.Deleted, AddressOf Watcher_Changed
            AddHandler watcher.Changed, AddressOf Watcher_Changed
            AddHandler watcher.Renamed, AddressOf Watcher_Changed
            AddHandler watcher.Error, AddressOf Watcher_Error
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch
            watcher.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>監視をやめる（知らせを受ける文書と、待っている知らせはそのまま）。</summary>
    Friend Sub StopWatching()
        ReleaseWatcher()
        SetState(WatchState.None)
    End Sub

    ''' <summary>張っている監視を外す（張っている途中なら、張り終えた監視を捨てる）。状態は替えない。</summary>
    Private Sub ReleaseWatcher()
        _version += 1
        If _watcher IsNot Nothing Then
            _watcher.Dispose()
            _watcher = Nothing
        End If
        _folder = Nothing
    End Sub

    ''' <summary>
    ''' ほかの監視（エクスプローラの表示中のフォルダの監視など）が受けた変更を知らせる（スレッドプールから呼んでよい）。文書に関わるものだけを、UI スレッドで
    ''' まとめる。
    ''' </summary>
    Friend Sub Notify(e As IO.FileSystemEventArgs)
        If Touches(e) Then PostToUi(Sub() Schedule(Nothing))
    End Sub

    ''' <summary>読み直しを予約する（取りこぼした保存を拾うときなど。UI スレッド）。</summary>
    Friend Sub ScheduleReload()
        Schedule(Nothing)
    End Sub

    ''' <summary>
    ''' 読めなかった（共有違反・書いている途中）ので、間を置いてやり直してよいか。<see cref="AutoReload.RetryCount"/> 回までは間を置いて True を返す（待つ間に
    ''' 別の読み込みが始まったかは、呼んだ側が確かめる）。それを超えたら、すぐに False を返す（前の表示を残す）。
    ''' </summary>
    Friend Async Function WaitForRetryAsync() As Task(Of Boolean)
        If _retries >= AutoReload.RetryCount Then Return False
        _retries += 1
        Await Task.Delay(AutoReload.RetryDelayMilliseconds)
        Return Not _disposed
    End Function

    Private Function Touches(e As IO.FileSystemEventArgs) As Boolean
        Dim renamed As IO.RenamedEventArgs = TryCast(e, IO.RenamedEventArgs)
        Return AutoReload.Touches(Threading.Volatile.Read(_document), e.FullPath, If(renamed Is Nothing, Nothing, renamed.OldFullPath))
    End Function

    ''' <summary>フォルダの変更を受けた（スレッドプール）。文書に関わるものだけを、UI スレッドでまとめる。</summary>
    Private Sub Watcher_Changed(sender As Object, e As IO.FileSystemEventArgs)
        If Touches(e) Then PostToUi(Sub() Schedule(sender))
    End Sub

    ''' <summary>
    ''' 監視が続けられなくなった（取りこぼした・切断・フォルダが消えた。スレッドプール）。監視を張り直し、文書を読み直す（取りこぼした保存・削除を拾う）。
    ''' 同じフォルダで続けば、張れなかった場所として扱う。
    ''' </summary>
    Private Sub Watcher_Error(sender As Object, e As IO.ErrorEventArgs)
        Dim watcher As IO.FileSystemWatcher = TryCast(sender, IO.FileSystemWatcher)
        AppServices.Log.Write(LogLevel.Warning, _name & "の自動リロードの監視でエラー: " & If(watcher Is Nothing, "", watcher.Path), e.GetException())
        PostToUi(
            Sub()
                ' 張り終える前（監視を作ってから、UI スレッドで受け取るまで）に起きたエラーは、張ろうとしているフォルダで見分ける
                ' （長いパスのフォルダは祖先に張っているので、張る先のフォルダと比べる）
                Dim scope As FolderWatchScope = If(_folder Is Nothing, Nothing, FolderWatchScope.Create(_folder))
                Dim current As Boolean = sender Is _watcher OrElse
                    (_watcher Is Nothing AndAlso watcher IsNot Nothing AndAlso scope IsNot Nothing AndAlso
                     String.Equals(watcher.Path, scope.WatchPath, StringComparison.OrdinalIgnoreCase))
                If _disposed OrElse Not current Then Return
                Dim folder As String = _folder
                StopWatching()
                If folder IsNot Nothing Then
                    If Not String.Equals(folder, _errorFolder, StringComparison.OrdinalIgnoreCase) Then
                        _errorFolder = folder
                        _errors = 0
                    End If
                    _errors += 1
                    If _errors > MaxErrors Then
                        AppServices.Log.Write(LogLevel.Warning, _name & "の自動リロードの監視でエラーが続くので、このフォルダは監視しない: " & folder)
                        RememberFailed(folder)
                        SetState(WatchState.Failed)
                    Else
                        Watch(folder)
                    End If
                End If
                Schedule(Nothing)
            End Sub)
    End Sub

    ''' <summary>
    ''' 読み直しを予約する（最後の知らせから 200ms 後。知らせが続いても、最初の知らせから 2 秒で読む。<see cref="ReloadDebounce"/>）。sender は知らせた監視
    ''' （古い監視からの知らせは捨てる。ほかの監視・張り直しなら Nothing）。
    ''' </summary>
    Private Sub Schedule(sender As Object)
        If _disposed OrElse _document Is Nothing OrElse (sender IsNot Nothing AndAlso sender IsNot _watcher) Then Return
        Dim now As Long = NowMilliseconds()
        _debounce.Notify(now)
        _timer.Stop()
        _timer.Interval = Math.Max(1, _debounce.DelayUntilDue(now))
        _timer.Start()
    End Sub

    Private Sub Timer_Tick(sender As Object, e As EventArgs)
        _timer.Stop()
        If _disposed Then Return
        Dim wait As Integer = _debounce.DelayUntilDue(NowMilliseconds())
        If wait < 0 Then Return
        If wait > 0 Then
            _timer.Interval = wait
            _timer.Start()
            Return
        End If
        ' 利用者の読み込みの間は、終わるまで待つ（その読み込みが新しい内容を読む。終わった後に、もう一度確かめる）
        If _isLoading() Then
            _timer.Interval = AutoReload.QuietMilliseconds
            _timer.Start()
            Return
        End If
        _debounce.Clear()
        _retries = 0
        If _document Is Nothing Then Return
        RaiseEvent ReloadDue(Me, EventArgs.Empty)
    End Sub

    Private Sub RememberFailed(folder As String)
        If _failed.Count >= MaxFailedFolders Then _failed.Clear()
        _failed.Add(folder)
    End Sub

    Private Sub SetState(state As WatchState)
        If state = _state Then Return
        _state = state
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>単調に増える時計の値（ミリ秒）。</summary>
    Private Shared Function NowMilliseconds() As Long
        Return Stopwatch.GetTimestamp() \ (Stopwatch.Frequency \ 1000)
    End Function

    ''' <summary>ほかのスレッドから UI スレッドへ処理を渡す。閉じていく途中なら捨てる。</summary>
    Private Sub PostToUi(action As Action)
        Try
            If _owner.IsHandleCreated AndAlso Not _owner.IsDisposed Then _owner.BeginInvoke(action)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>監視をやめ、知らせを受けない（閉じるとき。UI スレッド）。</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        StopWatching()
        SetDocument(Nothing)
        _disposed = True
        RemoveHandler _timer.Tick, AddressOf Timer_Tick
    End Sub

End Class
