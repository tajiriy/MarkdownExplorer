Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

''' <summary>
''' 独自スタイル（02 §7.8・04 §7。M4-74・M4-74a）の一覧と、選んでいる独自スタイルの中身を、アプリで 1 つにまとめて覚える。プレビュー・ビューワはこれを使い、
''' ウィンドウごとには読まない。列挙と読み込みは、場所ごとの関所を通して UI スレッドの外で行う。読み直して中身が替わったら、開いているエクスプローラ
''' （プレビュー）とビューワのフォームへ当て直しを配る（PDF に出力するウィンドウには配らない。開いたときの写しのため。02 §7.6）。
''' スタイルのフォルダの直下を見張り、<c>.css</c> の変化を 200ms まとめてから読み直す（読み直しで共有違反などなら、間を置いて 3 回までやり直し、だめなら前の
''' 中身を残す）。見張れない間は、ウィンドウを開いたとき・[Style] のメニューを開いたときに読み直す。UI スレッドで使う（結果も UI スレッドで受ける）。
''' </summary>
Friend NotInheritable Class UserStyleService

    ''' <summary>ある時点の独自スタイル（変えない）。</summary>
    Friend NotInheritable Class Snapshot

        Friend Sub New(folder As String, name As String, list As UserStyleList, listProblem As String, style As UserStyleRead, Optional transient As Boolean = False)
            Me.Folder = folder
            Me.Name = name
            Me.List = list
            Me.ListProblem = listProblem
            Me.Style = style
            Me.Transient = transient
        End Sub

        ''' <summary>スタイルのフォルダ（設定が空なら既定）。</summary>
        Friend ReadOnly Property Folder As String

        ''' <summary>選んでいる独自スタイルの名前（なし・使えない名前なら Nothing）。</summary>
        Friend ReadOnly Property Name As String

        ''' <summary>フォルダの独自スタイルの一覧（列挙できなかったら Nothing）。</summary>
        Friend ReadOnly Property List As UserStyleList

        ''' <summary>一覧を列挙できなかった理由（列挙できたら Nothing）。</summary>
        Friend ReadOnly Property ListProblem As String

        ''' <summary>選んでいる独自スタイルを読んだ結果（選んでいなければ Nothing）。</summary>
        Friend ReadOnly Property Style As UserStyleRead

        ''' <summary>選んでいるものを、一時的な理由（共有違反・切断などの I/O の失敗・時間切れ）で読めなかった（やり直せば読めうる。02 §7.8 の表）。</summary>
        Friend ReadOnly Property Transient As Boolean

        ''' <summary>当てる CSS（なし・読めなければ Nothing）。</summary>
        Friend ReadOnly Property Css As String
            Get
                Return If(Style Is Nothing, Nothing, Style.Css)
            End Get
        End Property

        ''' <summary>読めなかったときの、ビューワのステータスバーに出す知らせ（読めた・選んでいなければ Nothing）。</summary>
        Friend ReadOnly Property Notice As String
            Get
                If Style Is Nothing OrElse Style.Problem Is Nothing Then Return Nothing
                Return NoticePrefix & Name & "」を読めませんでした（" & Style.Problem & "）"
            End Get
        End Property

        ''' <summary>当てるもの（名前・CSS・読めなかった理由）が同じか。</summary>
        Friend Function SameStyleAs(other As Snapshot) As Boolean
            If other Is Nothing Then Return False
            Return String.Equals(Name, other.Name, StringComparison.Ordinal) AndAlso String.Equals(Css, other.Css, StringComparison.Ordinal) AndAlso
                   String.Equals(If(Style Is Nothing, Nothing, Style.Problem), If(other.Style Is Nothing, Nothing, other.Style.Problem), StringComparison.Ordinal)
        End Function

        ''' <summary>一覧（列挙できなかった理由を含む）が同じか。</summary>
        Friend Function SameListAs(other As Snapshot) As Boolean
            If other Is Nothing OrElse Not String.Equals(ListProblem, other.ListProblem, StringComparison.Ordinal) Then Return False
            If List Is Nothing OrElse other.List Is Nothing Then Return List Is other.List
            Return List.SameAs(other.List)
        End Function

    End Class

    ''' <summary>見張りの状態（04 §7 の (3)）。</summary>
    Private Enum WatchState
        ''' <summary>張っていない（まだ読んでいない）。</summary>
        None
        ''' <summary>張っている途中。</summary>
        Starting
        ''' <summary>見張っている。</summary>
        Watching
        ''' <summary>フォルダがない（張れない場所としては覚えない。フォルダを作ったら張る）。</summary>
        NoFolder
        ''' <summary>張れない（長いパス・切断・拒否・監視に対応しない・エラーが続いた。覚えて、明示の契機まで張りに行かない）。</summary>
        Failed
        ''' <summary>場所が応答しない（関所が止まっている）。</summary>
        Stalled
    End Enum

    ''' <summary>独自スタイルの知らせの書き出し（ステータスバーの知らせが独自スタイルのものかを見分ける）。</summary>
    Friend Const NoticePrefix As String = "独自スタイル「"

    ''' <summary>監視のエラーで張り直す回数の上限（同じフォルダで、これを超えたら張れない場所として扱う）。</summary>
    Private Const MaxWatchErrors As Integer = 3

    ''' <summary>最後に読み終えたもの（まだ読んでいなければ Nothing）。</summary>
    Private _current As Snapshot

    ''' <summary>読んでいる途中のもの（なければ Nothing）と、その相手。</summary>
    Private _loading As Task(Of Snapshot)
    Private _loadingFolder As String
    Private _loadingName As String

    ''' <summary>読み込みを始めた回数（古い読み込みの結果を捨てる）。</summary>
    Private _version As Integer

    ''' <summary>UI スレッド（見張りの知らせを渡す先。初めて読み終えたときに覚える）。</summary>
    Private _ui As SynchronizationContext

    ''' <summary>見張り。</summary>
    Private _watcher As FileSystemWatcher
    Private _watchFolder As String
    Private _watchState As WatchState = WatchState.None
    Private _watchVersion As Integer
    Private ReadOnly _failedFolders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _errorFolder As String
    Private _watchErrors As Integer

    ''' <summary>アプリを閉じた（もう見張らない）。</summary>
    Private _shutDown As Boolean

    ''' <summary>知らせのまとめと、まとめている途中か。</summary>
    Private ReadOnly _debounce As New ReloadDebounce()
    Private _debouncing As Boolean

    ''' <summary>一覧が替わった（[Style] のメニュー・設定のページが受ける。UI スレッド）。</summary>
    Friend Event ListChanged As EventHandler

    ''' <summary>最後に読み終えたもの（まだ読んでいなければ Nothing）。</summary>
    Friend ReadOnly Property Current As Snapshot
        Get
            Return _current
        End Get
    End Property

    ''' <summary>スタイルのフォルダを見張っているか。</summary>
    Friend ReadOnly Property Watching As Boolean
        Get
            Return _watchState = WatchState.Watching
        End Get
    End Property

    ''' <summary>
    ''' 今の設定の独自スタイルを返す。読み終えていて設定と合っていれば、すぐに返す（返す Task は終わっている）。読んでいる途中ならそれを待ち、設定と
    ''' 合っていなければ読み始める。待つ間に新しい読み込みが始まったら、そちらを待つ。refreshIfUnwatched なら、見張っていないとき（フォルダがない・張れない・
    ''' 応答しない）は読み直す（ウィンドウを開いたとき。02 §7.8）。
    ''' </summary>
    Friend Async Function GetAsync(Optional refreshIfUnwatched As Boolean = False) As Task(Of Snapshot)
        Dim folder As String = Nothing
        Dim name As String = Nothing
        Selection(folder, name)
        Dim watchingOrStarting As Boolean = _watchState = WatchState.Watching OrElse _watchState = WatchState.Starting
        Dim fresh As Boolean = Matches(_current, folder, name) AndAlso Not (refreshIfUnwatched AndAlso Not watchingOrStarting)
        If _loading Is Nothing AndAlso fresh Then Return _current
        If _loading Is Nothing OrElse Not SameSelection(_loadingFolder, _loadingName, folder, name) Then StartLoad(folder, name, False, False)
        Return Await WaitLatestAsync()
    End Function

    ''' <summary>
    ''' 読み直す（設定を替えた・フォルダを作った・確かめたいとき）。読み終えて、当てるものが前と替わっていれば、開いているウィンドウへ当て直しを配る。
    ''' rewatch なら、張れなかった場所の記憶を消して、見張りを張り直す（02 §7.8 の、張り直す契機）。
    ''' </summary>
    Friend Async Function RefreshAsync(Optional rewatch As Boolean = False) As Task(Of Snapshot)
        Dim folder As String = Nothing
        Dim name As String = Nothing
        Selection(folder, name)
        StartLoad(folder, name, rewatch, False)
        Return Await WaitLatestAsync()
    End Function

    ''' <summary>読んでいる途中のものを、いちばん新しいものまで待つ。</summary>
    Private Async Function WaitLatestAsync() As Task(Of Snapshot)
        Do
            Dim loading As Task(Of Snapshot) = _loading
            If loading Is Nothing Then Return _current
            Dim result As Snapshot = Await loading
            If _loading Is Nothing OrElse _loading Is loading Then Return If(_current, result)
        Loop
    End Function

    ''' <summary>読み込みを始める（<c>_loading</c> の Task は読んだそのままのものを返す。覚えるのは新しい読み込みが始まっていないときだけ）。</summary>
    Private Sub StartLoad(folder As String, name As String, rewatch As Boolean, keepOnTransient As Boolean)
        _version += 1
        _loadingFolder = folder
        _loadingName = name
        _loading = LoadAndPublishAsync(folder, name, _version, rewatch, keepOnTransient)
    End Sub

    ''' <summary>
    ''' 読み、新しい読み込みが始まっていなければ覚えて、替わったものを知らせ、見張りを張る。keepOnTransient（見張りの知らせでの読み直し）で、一時的な理由で
    ''' 読めなかったときは、前に読めた中身を残す（知らせない）。想定外の例外でも、読み込み中の印（<c>_loading</c>）を戻し、読めなかったものとして覚える
    ''' （壊れた読み込みを待ち続けない。次の読み直しで試し直す）。返すのは読んだそのままのもの（やり直すかを決めるため）。
    ''' </summary>
    Private Async Function LoadAndPublishAsync(folder As String, name As String, version As Integer, rewatch As Boolean, keepOnTransient As Boolean) As Task(Of Snapshot)
        Dim snapshot As Snapshot
        Try
            snapshot = Await LoadAsync(folder, name)
        Catch ex As Exception
            ' 想定外（記録して、読めなかったものとして扱う）
            AppServices.Log.Write(LogLevel.Error, "独自スタイルを読めなかった（想定外）: " & folder, ex)
            Const Problem As String = "読めませんでした（ログを確認してください）"
            snapshot = New Snapshot(folder, name, Nothing, Problem, If(name Is Nothing, Nothing, UserStyleRead.Failed(Problem)))
        End Try
        If version <> _version Then Return snapshot
        Dim previous As Snapshot = _current
        Dim published As Snapshot = snapshot
        If keepOnTransient AndAlso snapshot.Transient AndAlso Matches(previous, folder, name) AndAlso previous.Style IsNot Nothing AndAlso previous.Style.Problem Is Nothing Then
            ' 前に読めた中身を残す（一覧は新しいもの）
            published = New Snapshot(folder, name, snapshot.List, snapshot.ListProblem, previous.Style)
        End If
        _current = published
        _loading = Nothing
        If previous Is Nothing OrElse Not published.SameStyleAs(previous) Then Record(published)
        If previous IsNot Nothing Then
            If Not published.SameListAs(previous) Then
                Try
                    RaiseEvent ListChanged(Me, EventArgs.Empty)
                Catch ex As Exception
                    ' 想定外（記録して続ける。受けた側の表示は、次に開いたときに合う）
                    AppServices.Log.Write(LogLevel.Error, "独自スタイルの一覧の変更を知らせられなかった", ex)
                End Try
            End If
            If Not published.SameStyleAs(previous) Then ApplyToOpenWindows()
        End If
        EnsureWatching(folder, rewatch)
        Return snapshot
    End Function

    ''' <summary>フォルダを列挙し、選んでいるものを読む（どちらも関所を通して UI スレッドの外で）。想定内の失敗は理由にする。</summary>
    Private Shared Async Function LoadAsync(folder As String, name As String) As Task(Of Snapshot)
        Dim list As UserStyleList = Nothing
        Dim listProblem As String = Nothing
        Try
            Dim listed As GateResult(Of UserStyleList) = Await AppServices.PreviewReads.RunAsync(folder, Function() UserStyleCatalog.List(folder, New Win32DirectoryEnumerator(), CancellationToken.None))
            If listed.Outcome = GateOutcome.Completed Then
                list = listed.Value
                If list.Omitted > 0 Then AppServices.Log.Write(LogLevel.Warning, "独自スタイルが多いので、" & UserStyleCatalog.MaxStyles & " 個を超える " & list.Omitted & " 個は一覧に出さない: " & folder)
            Else
                listProblem = "時間内に読めませんでした"
            End If
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            listProblem = DocumentReader.FailureText(ex, folder).TrimEnd("。"c)
            AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダを列挙できなかった: " & folder & "（" & ex.GetType().Name & "）")
        End Try
        Dim style As UserStyleRead = Nothing
        Dim transient As Boolean = False
        If name IsNot Nothing Then
            Dim path As String = UserStyleCatalog.PathFor(folder, name)
            Try
                Dim reader As New FileAttributesReader()
                Dim result As GateResult(Of UserStyleRead) = Await AppServices.PreviewReads.RunAsync(path, Function() UserStyleSheet.Read(path, reader))
                If result.Outcome = GateOutcome.Completed Then
                    style = result.Value
                Else
                    style = UserStyleRead.Failed("時間内に読めませんでした")
                    transient = True
                End If
            Catch ex As Exception When LocationChecker.IsExpected(ex)
                ' 見つからない・アクセス拒否・切断など（想定内）。共有違反・切断などの I/O の失敗は、やり直せば読めうる（02 §7.8 の表）
                style = UserStyleRead.Failed(DocumentReader.FailureText(ex, path).TrimEnd("。"c))
                transient = TypeOf ex Is IOException AndAlso Not (TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException OrElse TypeOf ex Is PathTooLongException)
            End Try
        End If
        Return New Snapshot(folder, name, list, listProblem, style, transient)
    End Function

    ''' <summary>読んだ結果を記録に残す（当てるものが替わったときだけ）。</summary>
    Private Shared Sub Record(snapshot As Snapshot)
        If snapshot.Style Is Nothing Then
            AppServices.Log.Write(LogLevel.Info, "独自スタイルなし（スタイルのフォルダ: " & snapshot.Folder & "）")
        ElseIf snapshot.Style.Problem IsNot Nothing Then
            AppServices.Log.Write(LogLevel.Warning, "独自スタイルを読まなかった（" & snapshot.Style.Problem & "）: " & UserStyleCatalog.PathFor(snapshot.Folder, snapshot.Name))
        Else
            AppServices.Log.Write(LogLevel.Info, "独自スタイルを読んだ（" & snapshot.Style.Css.Length & " 文字）: " & UserStyleCatalog.PathFor(snapshot.Folder, snapshot.Name))
        End If
    End Sub

    ''' <summary>
    ''' 開いているエクスプローラ（プレビュー）とビューワのフォームへ、独自スタイルの当て直しを配る（PDF に出力するウィンドウには配らない）。1 つのウィンドウで
    ''' 失敗しても、ほかのウィンドウには配る。
    ''' </summary>
    Private Shared Sub ApplyToOpenWindows()
        For Each window As Form In Application.OpenForms.Cast(Of Form)().ToList()
            Try
                Dim explorer As ExplorerForm = TryCast(window, ExplorerForm)
                If explorer IsNot Nothing Then explorer.UserStyleChanged()
                Dim viewer As ViewerForm = TryCast(window, ViewerForm)
                If viewer IsNot Nothing Then viewer.UserStyleChanged()
            Catch ex As Exception
                ' 想定外（記録して、ほかのウィンドウには配る。ウィンドウを開き直せば効く）
                AppServices.Log.Write(LogLevel.Error, "独自スタイルを、開いているウィンドウへ当て直せなかった", ex)
            End Try
        Next
    End Sub

    ' ---- 見張り（M4-74a。04 §7 の (2)・(3)） ----

    ''' <summary>
    ''' folder を見張る（読み終えたときに UI スレッドで呼ぶ）。同じフォルダを見張っていれば、そのまま。rewatch なら、張れなかった場所の記憶を消して張り直す。
    ''' 張れなかった場所（覚えたもの）には張りに行かない。応答しない場所では張らない（次の読み直しで、また確かめる）。フォルダを開くので、UI スレッドの外で張る。
    ''' </summary>
    Private Sub EnsureWatching(folder As String, rewatch As Boolean)
        If _shutDown Then Return
        If _ui Is Nothing Then _ui = SynchronizationContext.Current
        If _ui Is Nothing Then Return
        Dim sameFolder As Boolean = String.Equals(folder, _watchFolder, StringComparison.OrdinalIgnoreCase)
        If rewatch AndAlso _failedFolders.Remove(folder) Then
            AppServices.Log.Write(LogLevel.Info, "張れなかったスタイルのフォルダに、見張りを張り直す: " & folder)
            If String.Equals(folder, _errorFolder, StringComparison.OrdinalIgnoreCase) Then _watchErrors = 0
        End If
        If sameFolder AndAlso (_watchState = WatchState.Watching OrElse _watchState = WatchState.Starting) Then Return
        ReleaseWatcher()
        _watchFolder = folder
        If _failedFolders.Contains(folder) Then
            _watchState = WatchState.Failed
            Return
        End If
        If AppServices.PreviewReads.IsStalled(folder) Then
            AppServices.Log.Write(LogLevel.Info, "スタイルのフォルダが応答しないので、見張らない: " & folder)
            _watchState = WatchState.Stalled
            Return
        End If
        _watchState = WatchState.Starting
        StartWatching(folder)
    End Sub

    Private Async Sub StartWatching(folder As String)
        Dim version As Integer = _watchVersion
        Dim watcher As FileSystemWatcher
        Try
            ' フォルダを開くので、UI スレッドの外で張る。応答しない場所で戻ってこなければ、時間で打ち切って捨てる（張り終えたら閉じる）
            Dim creating As Task(Of FileSystemWatcher) = Task.Run(Function() CreateWatcher(folder, version))
            If Await Task.WhenAny(creating, Task.Delay(LocationProbe.OpenTimeout)) IsNot creating Then
                AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダに見張りを時間内に張れなかったので、見張らない: " & folder)
                Dim abandoned As Task = creating.ContinueWith(
                    Sub(done)
                        If done.Status = TaskStatus.RanToCompletion Then done.Result.Dispose()
                    End Sub, TaskScheduler.Default)
                If version = _watchVersion Then
                    _watchVersion += 1
                    _watchState = WatchState.Stalled
                End If
                Return
            End If
            watcher = Await creating
        Catch ex As Exception When TypeOf ex Is DirectoryNotFoundException OrElse TypeOf ex Is ArgumentException
            ' フォルダがない（FileSystemWatcher は、ないフォルダに ArgumentException を投げる。張れない場所としては覚えない。作ったときに張る）
            If version = _watchVersion Then _watchState = WatchState.NoFolder
            Return
        Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is PlatformNotSupportedException
            ' 想定内（長すぎるパス・切断・アクセス拒否・監視に対応しないファイルシステム）。読み込みは続け、見張りだけをやめる
            AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダを見張れない: " & folder, ex)
            If version = _watchVersion Then
                _failedFolders.Add(folder)
                _watchState = WatchState.Failed
            End If
            Return
        Catch ex As Exception
            ' 想定外（記録して、見張らずに続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "スタイルのフォルダを見張れなかった（想定外）: " & folder, ex)
            If version = _watchVersion Then
                _failedFolders.Add(folder)
                _watchState = WatchState.Failed
            End If
            Return
        End Try
        If version <> _watchVersion Then
            watcher.Dispose()
            Return
        End If
        _watcher = watcher
        _watchState = WatchState.Watching
        AppServices.Log.Write(LogLevel.Debug, "スタイルのフォルダを見張り始めた: " & folder)
        ' 読み終えてから見張りを張り終えるまでの変更を拾う（張り直しのときは、取りこぼした保存・削除も拾う）
        If _current IsNot Nothing Then OnStyleFolderChanged(version)
    End Sub

    ''' <summary>
    ''' 見張りを作って有効にする（フォルダを開く。UI スレッドから呼ばない）。直下の名前・大きさ・更新日時の変化を見る。長いパスのフォルダは、いちばん近い
    ''' 短い祖先に配下ごと張る（04 §4.4。知らせはフォルダの直下で絞る）。知らせはスレッドプールで起き、<c>.css</c> のもの（と、祖先に張ったときのフォルダ自身・
    ''' 祖先の削除・名前の変更）だけを、張ったときの世代（version）を付けて UI スレッドへ渡す（UI スレッドで、今の世代の知らせだけを受ける。張り終えて
    ''' 受け取る前の知らせも捨てない）。
    ''' </summary>
    Private Function CreateWatcher(folder As String, version As Integer) As FileSystemWatcher
        Dim scope As FolderWatchScope = FolderWatchScope.Create(folder)
        If scope Is Nothing Then Throw New PathTooLongException("パスが長く、見張りを張れる短い祖先がドライブの直下・共有しかないので張らない: " & folder)
        If Not Directory.Exists(scope.WatchPath) Then Throw New DirectoryNotFoundException("スタイルのフォルダがない: " & folder)
        Dim watcher As New FileSystemWatcher(scope.WatchPath) With {
            .IncludeSubdirectories = scope.IncludeSubdirectories,
            .NotifyFilter = NotifyFilters.FileName Or NotifyFilters.LastWrite Or NotifyFilters.Size,
            .InternalBufferSize = 64 * 1024}
        Try
            Dim changed As FileSystemEventHandler =
                Sub(sender, e)
                    Dim renamed As RenamedEventArgs = TryCast(e, RenamedEventArgs)
                    Dim oldPath As String = If(renamed Is Nothing, Nothing, renamed.OldFullPath)
                    If Not scope.Touches(e.ChangeType, e.FullPath, oldPath) Then Return
                    ' .css の変化。削除・名前の変更は、祖先に張ったときのフォルダ自身・祖先のものも通す（.css でない項目のものも通るが、読み直すだけ）
                    Dim removed As Boolean = e.ChangeType = WatcherChangeTypes.Deleted OrElse e.ChangeType = WatcherChangeTypes.Renamed
                    If Not (IsStyleFile(e.FullPath) OrElse IsStyleFile(oldPath) OrElse removed) Then Return
                    PostToUi(Sub() OnStyleFolderChanged(version))
                End Sub
            AddHandler watcher.Created, changed
            AddHandler watcher.Deleted, changed
            AddHandler watcher.Changed, changed
            AddHandler watcher.Renamed, Sub(sender, e) changed(sender, e)
            AddHandler watcher.Error, Sub(sender, e) PostToUi(Sub() OnWatchError(version, folder, e.GetException()))
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch
            watcher.Dispose()
            Throw
        End Try
    End Function

    Private Shared Function IsStyleFile(path As String) As Boolean
        Return path IsNot Nothing AndAlso path.EndsWith(UserStyleCatalog.Extension, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>張っている見張りを外す（張っている途中なら、張り終えた見張りを捨てる）。状態は替えない。</summary>
    Private Sub ReleaseWatcher()
        _watchVersion += 1
        If _watcher IsNot Nothing Then
            _watcher.Dispose()
            _watcher = Nothing
        End If
    End Sub

    ''' <summary>スタイルのフォルダの <c>.css</c> が変わった（UI スレッド）。最後の知らせから 200ms 待ってから（知らせが続いても 2 秒で）読み直す。</summary>
    Private Sub OnStyleFolderChanged(version As Integer)
        If version <> _watchVersion OrElse _ui Is Nothing Then Return
        _debounce.Notify(NowMilliseconds())
        If Not _debouncing Then WaitAndReload()
    End Sub

    Private Async Sub WaitAndReload()
        _debouncing = True
        Try
            Do
                Dim wait As Integer = _debounce.DelayUntilDue(NowMilliseconds())
                If wait < 0 Then Return
                If wait = 0 Then Exit Do
                Await Task.Delay(wait)
            Loop
            _debounce.Clear()
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "独自スタイルの読み直しを待てなかった", ex)
            Return
        Finally
            _debouncing = False
        End Try
        ReloadAfterChange()
    End Sub

    ''' <summary>
    ''' 見張りの知らせで読み直す。一時的な理由（共有違反・切断・時間切れ）で読めなければ、間を置いて <see cref="AutoReload.RetryCount"/> 回までやり直し、
    ''' だめなら前の中身を残す（知らせない。02 §7.8 の表）。待つ間に新しい知らせ・読み込みが来たら、そちらに任せる。
    ''' </summary>
    Private Async Sub ReloadAfterChange()
        Try
            For attempt As Integer = 0 To AutoReload.RetryCount
                Dim folder As String = Nothing
                Dim name As String = Nothing
                Selection(folder, name)
                StartLoad(folder, name, False, True)
                Dim raw As Snapshot = Await _loading
                If Not raw.Transient OrElse _loading IsNot Nothing Then Return
                If attempt = AutoReload.RetryCount Then Exit For
                Await Task.Delay(AutoReload.RetryDelayMilliseconds)
                If _debounce.Pending OrElse _debouncing OrElse _loading IsNot Nothing Then Return
            Next
            Dim kept As Boolean = _current IsNot Nothing AndAlso _current.Style IsNot Nothing AndAlso _current.Style.Problem Is Nothing
            AppServices.Log.Write(LogLevel.Warning, If(kept, "保存された独自スタイルを読めなかったので、前の中身を残す: ", "保存された独自スタイルを読めなかった: ") &
                                  If(_current Is Nothing, "", _current.Folder))
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "独自スタイルを読み直せなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 見張りが続けられなくなった（取りこぼした・切断・フォルダが消えた。UI スレッド）。張り直して読み直す（取りこぼした保存・削除を拾う）。同じフォルダで
    ''' 続けば、張れない場所として扱う。
    ''' </summary>
    Private Sub OnWatchError(version As Integer, folder As String, failure As Exception)
        If version <> _watchVersion OrElse _ui Is Nothing Then Return
        AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダの見張りでエラー: " & folder, failure)
        ReleaseWatcher()
        If Not String.Equals(folder, _errorFolder, StringComparison.OrdinalIgnoreCase) Then
            _errorFolder = folder
            _watchErrors = 0
        End If
        _watchErrors += 1
        If _watchErrors > MaxWatchErrors Then
            AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダの見張りでエラーが続くので、見張らない: " & folder)
            _failedFolders.Add(folder)
            _watchState = WatchState.Failed
        Else
            _watchState = WatchState.None
        End If
        ' 読み直す（読み終えたときに、張れなかった場所でなければ張り直す）
        ReloadAfterChange()
    End Sub

    ''' <summary>見張りを止め、知らせを受けない（アプリを閉じるとき。UI スレッド。04 §7 の (3)）。</summary>
    Friend Sub Shutdown()
        _shutDown = True
        ReleaseWatcher()
        _watchState = WatchState.None
        _ui = Nothing
    End Sub

    ''' <summary>スレッドプールから UI スレッドへ処理を渡す（アプリを閉じていく途中なら捨てる）。</summary>
    Private Sub PostToUi(action As Action)
        Dim ui As SynchronizationContext = _ui
        If ui Is Nothing Then Return
        Try
            ui.Post(Sub(state) action(), Nothing)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is ComponentModel.InvalidAsynchronousStateException
            ' 閉じる途中で、UI スレッドへ渡せなくなった
        End Try
    End Sub

    ''' <summary>単調に増える時計の値（ミリ秒）。</summary>
    Private Shared Function NowMilliseconds() As Long
        Return Stopwatch.GetTimestamp() \ (Stopwatch.Frequency \ 1000)
    End Function

    ' ---- 設定 ----

    ''' <summary>今の設定のスタイルのフォルダと、選んでいる名前（なし・使えない名前なら Nothing）。</summary>
    Private Shared Sub Selection(ByRef folder As String, ByRef name As String)
        Dim viewer As ViewerSettings = AppServices.Settings.Viewer
        folder = UserStyleCatalog.ResolveFolder(viewer.StylesFolder, AppServices.Paths.StylesFolder)
        Dim selected As String = If(viewer.UserStyle, "").Trim()
        name = If(UserStyleCatalog.CheckName(selected) = UserStyleNameProblem.None, selected, Nothing)
    End Sub

    Private Shared Function Matches(snapshot As Snapshot, folder As String, name As String) As Boolean
        Return snapshot IsNot Nothing AndAlso SameSelection(snapshot.Folder, snapshot.Name, folder, name)
    End Function

    Private Shared Function SameSelection(folderA As String, nameA As String, folderB As String, nameB As String) As Boolean
        Return String.Equals(folderA, folderB, StringComparison.OrdinalIgnoreCase) AndAlso String.Equals(nameA, nameB, StringComparison.Ordinal)
    End Function

End Class
