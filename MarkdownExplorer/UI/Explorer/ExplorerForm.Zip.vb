Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの zip の処理（02 §5.6。04 §15。M4-105〜）。処理は UI スレッドの外で行い、0.5 秒で終わらなければ進み具合の窓（ZipProgressForm）を
' 出す。その間はファイル操作をしているのと同じ扱い（FileOperationBusy）。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>進み具合の窓を出すまでの時間（ミリ秒。02 §5.6）。</summary>
    Private Const ZipProgressDelayMilliseconds As Integer = 500

    ''' <summary>OS のシャットダウン・ログオフで、取り消した zip の処理が書きかけを消し終えるのを待つ時間の上限。</summary>
    Private Shared ReadOnly ZipShutdownWait As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>OS のシャットダウン・ログオフで、zip の中の変更の置き換え（取り消せない）が終わるのを待つ時間の上限（02 §5.6）。</summary>
    Private Shared ReadOnly ZipReplaceShutdownWait As TimeSpan = TimeSpan.FromSeconds(30)

    ''' <summary>動いている zip の処理（1 つだけ。なければ Nothing）。</summary>
    Private _zipJob As ZipJob

    ''' <summary>zip の処理の途中でウィンドウを閉じようとした（取り消して、書きかけを消し終えたら閉じ直す。02 §5.6）。</summary>
    Private _closeAfterZipJob As Boolean

    ''' <summary>zip の処理 1 つ（取り消し・進み具合の窓・裏の作業）。</summary>
    Private NotInheritable Class ZipJob

        Private ReadOnly _watch As Stopwatch = Stopwatch.StartNew()
        Private _form As ZipProgressForm
        Private _last As ZipProgress

        Friend Sub New(operation As String)
            Me.Operation = operation
        End Sub

        ''' <summary>進み具合の窓の 1 行目（「zip を作っています（docs.zip）」など）。</summary>
        Friend ReadOnly Property Operation As String

        ''' <summary>取り消し（キャンセル・ウィンドウを閉じる・シャットダウン）。</summary>
        Friend ReadOnly Property Cancellation As New CancellationTokenSource()

        ''' <summary>動いている裏の作業（なければ Nothing）。シャットダウンでは、これが書きかけを消し終えるのを待つ。</summary>
        Friend Property Work As Task

        ''' <summary>
        ''' zip の中の変更で、置き換えを始めた（もう取り消せない。02 §5.6）。作業のスレッドが書き、UI スレッド（閉じるとき）が読むので、Volatile で読み書きする。
        ''' </summary>
        Friend Property Replacing As Boolean
            Get
                Return Volatile.Read(_replacing)
            End Get
            Set(value As Boolean)
                Volatile.Write(_replacing, value)
            End Set
        End Property

        Private _replacing As Boolean

        ''' <summary>始めてからの時間。</summary>
        Friend ReadOnly Property Elapsed As TimeSpan
            Get
                Return _watch.Elapsed
            End Get
        End Property

        ''' <summary>進み具合を受ける（窓を出していれば出す。出す前なら、出すときに使う）。</summary>
        Friend Sub Report(value As ZipProgress)
            _last = value
            If _form IsNot Nothing AndAlso Not _form.IsDisposed Then _form.ReportProgress(value)
        End Sub

        ''' <summary>進み具合の窓を出す（出していなければ）。</summary>
        Friend Sub ShowWindow(owner As Form)
            If _form IsNot Nothing OrElse owner.IsDisposed Then Return
            _form = New ZipProgressForm(Operation)
            AddHandler _form.CancelRequested, Sub(sender, e) Cancel()
            If _last IsNot Nothing Then _form.ReportProgress(_last)
            If Cancellation.IsCancellationRequested Then _form.ShowCanceling()
            If Replacing Then _form.ShowReplacing()
            _form.Show(owner)
        End Sub

        ''' <summary>置き換えを始めた（窓を出していれば、キャンセルを押せなくする）。</summary>
        Friend Sub ShowReplacing()
            Replacing = True
            If _form IsNot Nothing AndAlso Not _form.IsDisposed Then _form.ShowReplacing()
        End Sub

        ''' <summary>取り消す（窓を出していれば「キャンセルしています…」にする）。</summary>
        Friend Sub Cancel()
            If Not Cancellation.IsCancellationRequested Then Cancellation.Cancel()
            If _form IsNot Nothing AndAlso Not _form.IsDisposed Then _form.ShowCanceling()
        End Sub

        ''' <summary>進み具合の窓を閉じる。</summary>
        Friend Sub CloseWindow()
            If _form Is Nothing Then Return
            _form.CloseByOwner()
            _form.Dispose()
            _form = Nothing
        End Sub

    End Class

    ''' <summary>zip の処理を始める（ファイル操作をしているのと同じ扱いにする）。</summary>
    Private Sub BeginZipJob(job As ZipJob)
        _zipJob = job
        _fileOperationRunning = True
    End Sub

    ''' <summary>zip の処理を終える（進み具合の窓を閉じる。途中でウィンドウを閉じようとしていたら、閉じ直す）。</summary>
    Private Sub EndZipJob(job As ZipJob)
        job.CloseWindow()
        If _zipJob Is job Then _zipJob = Nothing
        _fileOperationRunning = False
        If _closeAfterZipJob AndAlso Not IsDisposed Then
            _closeAfterZipJob = False
            BeginInvoke(New MethodInvoker(AddressOf Close))
        End If
    End Sub

    ''' <summary>
    ''' zip の処理 1 つの枠（RF-14。M4-359d）。処理を始め（<see cref="BeginZipJob"/>）、body を行い、失敗・取り消しは texts の文で記録して知らせ
    ''' （<see cref="ReportZipFailure"/>）、終える（<see cref="EndZipJob"/>）。body の中身（確かめる・実行する・結果を知らせる）は呼び出し側が持つ。
    ''' </summary>
    ''' <returns>終えるときに、閉じようとして待っていたか（<see cref="EndZipJob"/> が閉じ直す。閉じる前に一覧を直しても無駄なので、呼び出し側が見る）。</returns>
    Private Async Function RunZipJobAsync(job As ZipJob, texts As ZipFailureTexts, body As Func(Of Task)) As Task(Of Boolean)
        Dim closing As Boolean = False
        BeginZipJob(job)
        Try
            Await body()
        Catch ex As Exception
            ReportZipFailure(ex, texts)
        Finally
            closing = _closeAfterZipJob
            EndZipJob(job)
        End Try
        Return closing
    End Function

    ''' <summary>zip の処理の失敗・取り消しを記録し、ウィンドウが残っていれば知らせる（文は <see cref="ZipFailureReport.Describe"/> が決める）。</summary>
    Private Sub ReportZipFailure(ex As Exception, texts As ZipFailureTexts)
        Dim failure As ZipFailure = ZipFailureReport.Describe(ex, texts)
        If failure.Exception Is Nothing Then
            AppServices.Log.Write(failure.Level, failure.LogMessage)
        Else
            AppServices.Log.Write(failure.Level, failure.LogMessage, failure.Exception)
        End If
        If Not IsDisposed Then MessageLabel.PlainText = failure.Notice
    End Sub
    ''' <summary>
    ''' zip の待ち合わせ（<see cref="ZipLocks"/>）を取る。待たされそうなら（書き直している・書き直しを待っている。書き直すときは、読んでいるものも）、待つ間だけ
    ''' ステータスバーに知らせる（何も出ないと止まったように見える。B-ZP-12）。取れたとき・取り消したときは、その知らせがまだ出ていれば消す。
    ''' </summary>
    Private Async Function EnterZipLockAsync(zipPath As String, forWrite As Boolean, token As CancellationToken) As Task(Of IDisposable)
        Dim notice As String = Nothing
        If Not IsDisposed AndAlso If(forWrite, AppServices.ZipLocks.IsBusy(zipPath), AppServices.ZipLocks.IsWriting(zipPath)) Then
            notice = "zip の別の処理が終わるのを待っています（" & FolderPath.GetName(zipPath) & "）…"
            MessageLabel.PlainText = notice
        End If
        Try
            If forWrite Then Return Await AppServices.ZipLocks.EnterWriteAsync(zipPath, token)
            Return Await AppServices.ZipLocks.EnterReadAsync(zipPath, token)
        Finally
            If notice IsNot Nothing AndAlso Not IsDisposed AndAlso String.Equals(MessageLabel.PlainText, notice, StringComparison.Ordinal) Then MessageLabel.PlainText = ""
        End Try
    End Function

    ''' <summary>
    ''' work を UI スレッドの外で行い、結果を返す（例外はそのまま投げる。取り消しは <see cref="OperationCanceledException"/>）。処理を始めてから 0.5 秒たっても
    ''' 終わらなければ、進み具合の窓を出す。
    ''' </summary>
    Private Async Function RunZipWorkAsync(Of T)(job As ZipJob, work As Func(Of CancellationToken, IProgress(Of ZipProgress), T)) As Task(Of T)
        Dim token As CancellationToken = job.Cancellation.Token
        Dim progress As New Progress(Of ZipProgress)(Sub(value) job.Report(value))
        Dim running As Task(Of T) = Task.Run(Function() work(token, progress), token)
        job.Work = running
        Try
            If Not running.IsCompleted Then
                Dim remaining As Integer = ZipProgressDelayMilliseconds - CInt(Math.Min(job.Elapsed.TotalMilliseconds, ZipProgressDelayMilliseconds))
                If remaining > 0 Then Await Task.WhenAny(running, Task.Delay(remaining))
                If Not running.IsCompleted AndAlso Not IsDisposed Then job.ShowWindow(Me)
            End If
            Return Await running
        Finally
            job.Work = Nothing
        End Try
    End Function

    ''' <summary>
    ''' pending を待つ（取り消しを受けない確かめ〔場所の確かめ〕を待つため）。待っている間に token が取り消されたら、終わるのを待たずに
    ''' <see cref="OperationCanceledException"/> を投げる（確かめは裏で終わる）。
    ''' </summary>
    Private Shared Async Function WaitOrCancelAsync(Of T)(pending As Task(Of T), token As CancellationToken) As Task(Of T)
        If Not pending.IsCompleted Then
            Dim canceled As New TaskCompletionSource(Of Boolean)()
            Using registration As CancellationTokenRegistration = token.Register(Sub() canceled.TrySetResult(True))
                Await Task.WhenAny(pending, canceled.Task)
            End Using
        End If
        token.ThrowIfCancellationRequested()
        Return Await pending
    End Function

    ''' <summary>
    ''' ZIP ファイルに圧縮できる・ショートカットを作れる選択か（02 §5.4・§5.6。M4-105・M4-113）: 操作の対象（paths。見出し・未接続の行を除く）が選んだ行
    ''' （selected）のすべてで、親フォルダがすべて同じ。ドライブの直下・共有を含む選択では出さない。
    ''' </summary>
    Private Shared Function IsSameParentSelection(paths As List(Of String), selected As List(Of String)) As Boolean
        If paths.Count = 0 OrElse selected.Count <> paths.Count Then Return False
        Dim parents As List(Of String) = selected.Select(Function(path) FolderPath.GetParent(path)).ToList()
        If parents.Any(Function(parent) parent Is Nothing) Then Return False
        Return parents.Distinct(StringComparer.OrdinalIgnoreCase).Count() = 1
    End Function

    ''' <summary>
    ''' 選んでいる項目を、親フォルダに 1 つの zip にまとめる（右クリックの「ZIP ファイルに圧縮する」。02 §5.6。07 §1 の 345。M4-105）。名前は、フォーカスのある
    ''' 項目（なければ選んでいる最初の項目）の名前から決め、同じ名前の項目があれば「 (2)」…を付ける。場所を確かめてから、項目を数え（クラウドのみのファイルが
    ''' あれば確かめる）、zip を書く。作り終えたら索引に反映し、同じフォルダを表示していれば、作った zip を選んで名前の編集を始める。
    ''' </summary>
    Private Async Sub CompressSelection()
        If IsDisposed Then Return
        If FileOperationBusy() Then
            MessageLabel.PlainText = "ほかのファイル操作の途中なので、zip を作りませんでした"
            Return
        End If
        ' 作った zip を選ぶのは、始めたペイン（見えていなければアクティブなペイン。04 §3。M4-186）
        Dim pane As ExplorerPane = ActivePane
        Dim paths As List(Of String) = SelectedItemsForOperation()
        Dim pinItems As List(Of Tuple(Of String, Boolean)) = If(pane.List.SelectedIndices.Count = 0, New List(Of Tuple(Of String, Boolean))(), SelectedItemsForPin())
        If Not IsSameParentSelection(paths, pinItems.Select(Function(item) item.Item1).ToList()) Then
            MessageLabel.PlainText = "ZIP ファイルに圧縮できるのは、同じフォルダの項目だけです"
            Return
        End If
        Dim focusedPath As String = ItemPathAt(pane, pane.FocusedSelectedIndex())
        Dim focused As Tuple(Of String, Boolean) = pinItems.FirstOrDefault(Function(item) String.Equals(item.Item1, focusedPath, StringComparison.OrdinalIgnoreCase))
        If focused Is Nothing Then focused = pinItems(0)
        Dim folder As String = FolderPath.GetParent(paths(0))
        Dim zipName As String = ZipCreator.ZipNameFor(FolderPath.GetName(focused.Item1), focused.Item2)
        Dim job As New ZipJob("zip を作っています（" & zipName & "）")
        Dim created As String = Nothing
        BeginZipJob(job)
        Try
            ' つながらない場所では始めない（04 §15）。確かめている間に閉じようとしたら、確かめを待たずに取り消す
            Dim status As LocationStatus = (Await WaitOrCancelAsync(AppServices.Locations.CheckAsync(folder, LocationProbe.OpenTimeout, readInsideUnavailableRoot:=True),
                                                                    job.Cancellation.Token)).Status
            If IsDisposed Then Return
            If status = LocationStatus.Missing Then
                MessageLabel.PlainText = "フォルダが見つかりません: " & folder
                Return
            ElseIf status <> LocationStatus.Available Then
                MessageLabel.PlainText = "場所にアクセスできません（未接続）: " & folder
                Return
            End If
            Dim plan As ZipCreationPlan = Await RunZipWorkAsync(job, Function(token, progress) ZipCreator.Plan(paths, New FileAttributesReader(), New Win32DirectoryEnumerator(), progress, token))
            If IsDisposed Then Return
            ' クラウドのみのファイルは、読むとダウンロードされるので確かめる（04 §9）
            If plan.CloudOnlyCount > 0 Then
                Dim answer As DialogResult = MessageBox.Show(Me, "クラウドにだけある " & plan.CloudOnlyCount.ToString("N0", Globalization.CultureInfo.CurrentCulture) &
                                                             " 個のファイルをダウンロードして圧縮します。続けますか？", "ZIP ファイルに圧縮する",
                                                             MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                If IsDisposed Then Return
                If answer <> DialogResult.Yes Then
                    MessageLabel.PlainText = "zip を作るのを取り消しました"
                    Return
                End If
            End If
            Dim creator As New ZipCreator(AppServices.Log)
            created = Await RunZipWorkAsync(job, Function(token, progress) creator.Create(plan, folder, zipName, progress, token))
            AppServices.Log.Write(LogLevel.Info, "zip を作った: " & created & "（" & plan.FileCount.ToString(Globalization.CultureInfo.InvariantCulture) & " 個のファイル）")
        Catch ex As OperationCanceledException
            AppServices.Log.Write(LogLevel.Info, "zip を作るのを取り消した: " & IO.Path.Combine(folder, zipName))
            If Not IsDisposed Then MessageLabel.PlainText = "zip を作るのを取り消しました"
        Catch ex As ZipSourceException
            AppServices.Log.Write(LogLevel.Warning, "zip に入れる項目を読めなかった: " & ex.SourcePath, ex)
            If Not IsDisposed Then
                MessageLabel.PlainText = "zip を作れませんでした（「" & If(FolderPath.GetName(ex.SourcePath), ex.SourcePath) & "」を読めません: " & ex.Message & "）"
            End If
        Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppServices.Log.Write(LogLevel.Warning, "zip を作れなかった: " & IO.Path.Combine(folder, zipName), ex)
            If Not IsDisposed Then MessageLabel.PlainText = "zip を作れませんでした（" & ex.Message & "）"
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "zip を作る途中で想定外のエラー: " & IO.Path.Combine(folder, zipName), ex)
            If Not IsDisposed Then MessageLabel.PlainText = "zip を作れませんでした（ログを確認してください）"
        Finally
            EndZipJob(job)
        End Try
        If created Is Nothing Then Return
        ReflectInIndex({folder})
        If IsDisposed Then Return
        Dim name As String = IO.Path.GetFileName(created)
        MessageLabel.PlainText = "「" & name & "」を作りました"
        ' ほかのフォルダへ移った・検索結果のとき、取り消した（閉じようとした）が書き終えていたときは選ばない（02 §5.6）
        Dim shown As ExplorerPane = ShownPaneOr(pane)
        If job.Cancellation.IsCancellationRequested OrElse shown.IsShowingResults OrElse
           Not String.Equals(shown.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) Then Return
        ' 読み直して選び、続けて名前を編集する（新規作成と同じ。監視していても、知らせを待たずに読み直す）。名前の編集は、アクティブなペインでだけ
        ' 始まる（ほかのペインをアクティブにしていたら、選ぶだけ）
        shown.SelectAfterReload = New ReloadSelection(folder, name, rename:=shown Is ActivePane)
        If shown Is ActivePane Then shown.List.Focus()
        LoadFolder(shown, New FolderLoad(folder) With {.Refresh = True})
    End Sub

    ''' <summary>
    ''' zip の処理の途中で閉じるとき（02 §5.6）: ふだんは閉じるのをいったんやめて取り消し、書きかけを消し終えたら閉じ直す（<see cref="EndZipJob"/>）。OS の
    ''' シャットダウン・ログオフでは、取り消して、裏の作業が書きかけを消し終えるのを待ってから閉じる（作業は UI スレッドを使わないので、ここで待ってよい）。
    ''' 利用者が閉じる以外の理由（HostForm がすべてのウィンドウを閉じる〔タスク マネージャーなど〕・Application.Exit）でも、いったんやめて閉じ直す。
    ''' 閉じ直して最後のウィンドウになれば、HostForm がアプリを終える（ウィンドウが残っている間の終了は、HostForm が取りやめる）。更新の再起動は、
    ''' zip の処理の途中では始めない（<see cref="UpdateCloseBlocker"/>）。
    ''' </summary>
    Private Sub ExplorerForm_ZipFormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        Dim job As ZipJob = _zipJob
        If job Is Nothing OrElse e.Cancel Then Return
        ' 置き換えを始めていたら取り消せないので、取り消さずに終わるのを待つ（02 §5.6）
        Dim replacing As Boolean = job.Replacing
        If Not replacing Then job.Cancel()
        If e.CloseReason = CloseReason.WindowsShutDown Then
            Dim work As Task = job.Work
            If work Is Nothing Then Return
            Try
                ' 置き換えを始めていたら取り消せないので、置き換え終えるのを待つ（02 §5.6）
                If Not work.Wait(If(replacing OrElse job.Replacing, ZipReplaceShutdownWait, ZipShutdownWait)) Then AppServices.Log.Write(LogLevel.Warning, "シャットダウンで、取り消した zip の処理が時間内に終わらないまま閉じる")
            Catch ex As AggregateException
                ' 取り消し・失敗（書きかけは作業が消している。記録だけ）
                AppServices.Log.Write(LogLevel.Debug, "シャットダウンで zip の処理を取り消した", ex)
            End Try
            Return
        End If
        e.Cancel = True
        _closeAfterZipJob = True
        AppServices.Log.Write(LogLevel.Info, If(replacing, "zip の置き換えの途中で閉じようとしたので、置き換え終えてから閉じる", "zip の処理の途中で閉じようとしたので、取り消してから閉じる"))
    End Sub

End Class
