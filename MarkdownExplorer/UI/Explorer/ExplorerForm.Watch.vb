Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

' エクスプローラウィンドウの、表示中のフォルダの変更の監視（02 §5.2。M1-22）: ペインごとに張り（今のタブの見えているペインだけ。M4-172）、知らせは
' スレッドプールで受けて UI スレッドで読み直しを予約し、タイマーで 1 回にまとめて読み直す。表示中のフォルダが消えたら、残っている上のフォルダへ移る。
' zip を表示しているときは、zip のあるフォルダに張り、その zip の変化だけで読み直す（02 §5.6。M4-106）。張る範囲と知らせの絞り込みは Core の
' FolderWatchScope。M4-208 で ExplorerForm.vb から移した。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' 表示中のフォルダの変更を監視する（02 §5.2、M1-22）。直下の項目の作成・削除・名前の変更・大きさ・更新日時・属性の変化で読み直す。
    ''' 監視を張るときはフォルダを開くので、UI スレッドの外で張る（切断した NAS で画面を止めない）。張れなかったら記録して、監視なしで続ける。
    ''' 一覧を読んでから監視を張るまでの間の変更は、次の変更まで反映されない（毎回読み直すと、移動のたびに列挙が 2 回になるため）。
    ''' isZip なら、path は表示中の zip ファイルで、zip のあるフォルダを監視し、その zip の変化（作成・削除・名前の変更・大きさ・更新日時）だけで読み直す
    ''' （02 §5.6。M4-106）。
    ''' </summary>
    Private Async Sub StartWatching(pane As ExplorerPane, path As String, Optional isZip As Boolean = False)
        StopWatching(pane)
        ' 表示中の場所かその祖先の名前を変える・移す・消す途中なら張らない（終えたら張り直す。02 §4.1。M4-159）
        If IsRelocating(path) Then Return
        ' 張り終えたら、始めたペインに付ける（その間にアクティブなペインを替えても。M4-172）
        pane.WatchedPath = path
        pane.WatchedIsZip = isZip
        Dim watcher As IO.FileSystemWatcher = Nothing
        Try
            watcher = Await Task.Run(Function() CreateWatcher(pane, path, isZip))
        Catch ex As Exception
            ' 想定内（長すぎるパス・切断・アクセス拒否・監視に対応しないファイルシステム）は Warning、それ以外は Error で記録する。
            ' どちらでも一覧は表示できているので、監視なしで続ける（監視は付随の機能なので、アプリは止めない）
            Dim expected As Boolean = TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is PlatformNotSupportedException
            AppServices.Log.Write(If(expected, LogLevel.Warning, LogLevel.Error), "フォルダの変更を監視できない: " & path, ex)
            If Not IsDisposed AndAlso String.Equals(path, pane.WatchedPath, StringComparison.OrdinalIgnoreCase) AndAlso isZip = pane.WatchedIsZip Then
                pane.WatchedPath = Nothing
                pane.WatchedIsZip = False
                ' 索引の状態（WatchStatusLabel。M1-61）とは別の欄に出す（フォルダを移るたびに、索引の監視・未接続の表示を消さないように。アクティブなペインのもの）
                SetWatchNotice(pane, If(isZip, "この zip の変更を監視していません", "このフォルダの変更を監視していません"))
            End If
            Return
        End Try
        ' 張っている間に別のフォルダへ移った・ウィンドウを閉じたら捨てる
        If IsDisposed OrElse Not String.Equals(path, pane.WatchedPath, StringComparison.OrdinalIgnoreCase) OrElse isZip <> pane.WatchedIsZip OrElse pane.FolderWatcher IsNot Nothing Then
            watcher.Dispose()
            Return
        End If
        ' 張っている間に、その場所かその祖先の名前を変え始めた・移し始めた・消し始めた（終えたら張り直す。M4-159）
        If IsRelocating(path) Then
            watcher.Dispose()
            pane.WatchedPath = Nothing
            pane.WatchedIsZip = False
            Return
        End If
        pane.FolderWatcher = watcher
        SetWatchNotice(pane, Nothing)
    End Sub

    ''' <summary>pane の監視の知らせを替える（ステータスバーには、アクティブなペインのものを出す。M4-172）。</summary>
    Private Sub SetWatchNotice(pane As ExplorerPane, notice As String)
        pane.WatchNotice = notice
        If pane Is ActivePane Then FolderWatchLabel.Text = If(notice, "")
    End Sub

    ''' <summary>
    ''' 監視を作って有効にする（フォルダを開く。UI スレッドから呼ばない）。イベントはスレッドプールで起きる。isZip なら、path（zip ファイル）のあるフォルダに張り、
    ''' その zip の知らせだけを受ける。
    ''' </summary>
    Private Function CreateWatcher(pane As ExplorerPane, path As String, isZip As Boolean) As IO.FileSystemWatcher
        Dim folder As String = If(isZip, FolderPath.GetParent(path), path)
        If folder Is Nothing Then Throw New ArgumentException("監視するフォルダがない: " & path)
        ' 長いパスのフォルダは、いちばん近い短い祖先に配下ごと張り、このフォルダに関わる知らせだけを受ける（FileSystemWatcher が長いパスに張れないため。04 §4.4）
        Dim scope As FolderWatchScope = FolderWatchScope.Create(folder)
        If scope Is Nothing Then Throw New IO.PathTooLongException("パスが長く、監視を張れる短い祖先がドライブの直下・共有しかないので張らない: " & folder)
        Dim watcher As New IO.FileSystemWatcher(scope.WatchPath) With {
            .IncludeSubdirectories = scope.IncludeSubdirectories,
            .NotifyFilter = IO.NotifyFilters.FileName Or IO.NotifyFilters.DirectoryName Or IO.NotifyFilters.Size Or IO.NotifyFilters.LastWrite Or IO.NotifyFilters.Attributes,
            .InternalBufferSize = 64 * 1024}
        Try
            Dim handler As IO.FileSystemEventHandler =
                Sub(sender, e)
                    Dim renamed As IO.RenamedEventArgs = TryCast(e, IO.RenamedEventArgs)
                    Dim oldPath As String = If(renamed Is Nothing, Nothing, renamed.OldFullPath)
                    If Not scope.Touches(e.ChangeType, e.FullPath, oldPath) Then Return
                    ' zip のあるフォルダのほかの項目の変化では、読み直さない
                    If isZip AndAlso Not FolderWatchScope.TouchesFile(path, e.FullPath, oldPath) Then Return
                    FolderWatcher_Changed(pane, sender, e)
                End Sub
            AddHandler watcher.Created, handler
            AddHandler watcher.Deleted, handler
            AddHandler watcher.Changed, handler
            AddHandler watcher.Renamed, Sub(sender, e) handler(sender, e)
            AddHandler watcher.Error, AddressOf FolderWatcher_Error
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch
            watcher.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>監視をやめる。予約した読み直し（タイマー）は止めない（張り直すときにも呼ぶため。Tick は表示中のフォルダを読み直す）。</summary>
    Private Sub StopWatching(pane As ExplorerPane)
        If pane.FolderWatcher IsNot Nothing Then
            pane.FolderWatcher.Dispose()
            pane.FolderWatcher = Nothing
        End If
        pane.WatchedPath = Nothing
        pane.WatchedIsZip = False
    End Sub

    ''' <summary>変更を受けた（スレッドプール）。UI スレッドで読み直しを予約する。</summary>
    Private Sub FolderWatcher_Changed(pane As ExplorerPane, sender As Object, e As IO.FileSystemEventArgs)
        ' プレビューに出しているファイルの変更なら、プレビューも読み直す（M2-44a）
        _previewReload.Notify(e)
        PostToUi(Sub() ScheduleRefresh(pane, sender))
    End Sub

    ''' <summary>
    ''' 監視が続けられなくなった（変更が多すぎて取りこぼした・切断）。読み直して、監視を張り直す。
    ''' </summary>
    Private Sub FolderWatcher_Error(sender As Object, e As IO.ErrorEventArgs)
        Dim watcher As IO.FileSystemWatcher = TryCast(sender, IO.FileSystemWatcher)
        AppServices.Log.Write(LogLevel.Warning, "フォルダの変更の監視でエラー: " & If(watcher Is Nothing, "", watcher.Path), e.GetException())
        PostToUi(
            Sub()
                ' 監視はペインごと。送り主の監視のペインを読み直す（古い監視なら捨てる。M4-172）
                Dim pane As ExplorerPane = _panes.FirstOrDefault(Function(candidate) candidate.FolderWatcher Is sender)
                If pane Is Nothing Then Return
                Dim path As String = pane.WatchedPath
                Dim isZip As Boolean = pane.WatchedIsZip
                StopWatching(pane)
                If path IsNot Nothing Then StartWatching(pane, path, isZip)
                ScheduleRefresh(pane, Nothing)
            End Sub)
    End Sub

    ''' <summary>
    ''' path の上のフォルダのうち、今もある一番近いものへ移る（表示中のフォルダが消えたとき。M1-22）。あるかどうかは UI スレッドの外で見る。
    ''' 見ている間に利用者が別のフォルダへ移ったら何もしない。どこも見つからなければ、今の表示とエラーの表示のままにする。
    ''' </summary>
    Private Async Sub NavigateToExistingAncestor(pane As ExplorerPane, path As String)
        ' 表示中のフォルダが消えたペインを移す（その間にアクティブなペインを替えても。M4-172）
        ' アクティブなペインを替えても続ける。そのペインで別の場所を出した・利用者が移り始めたらやめる（移動の版はアクティブでなくなると上がるので使わない）
        Dim shown As Integer = pane.FolderShownVersion
        Dim ancestor As String
        Try
            ancestor = Await Task.Run(Function() FindExistingAncestor(path))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "上のフォルダを探す途中で想定外のエラー: " & path, ex)
            Return
        End Try
        If ancestor Is Nothing OrElse IsDisposed OrElse shown <> pane.FolderShownVersion OrElse pane.LoadCancellation IsNot Nothing OrElse
           Not VisiblePanes.Contains(pane) Then Return
        AppServices.Log.Write(LogLevel.Info, "表示中のフォルダが見つからないので、上のフォルダへ移る: " & path & " → " & ancestor)
        NavigateTo(pane, ancestor)
    End Sub

    ''' <summary>
    ''' 読み直しを予約する。続けて変更が来ても、最初の変更から <see cref="WatchRefreshTimer"/> の間隔の後に 1 回だけ読み直す
    ''' （ログを書き続けるファイルなどがあっても、読み直しは間隔に 1 回に収まる）。古い監視からの知らせは捨てる。
    ''' </summary>
    Private Sub ScheduleRefresh(pane As ExplorerPane, sender As Object)
        ' 監視はペインごと。送り主の監視のペイン（sender が Nothing なら pane）に印を付ける。古い監視からの知らせは捨てる（M4-172）
        Dim target As ExplorerPane = If(sender Is Nothing, pane, _panes.FirstOrDefault(Function(candidate) candidate.FolderWatcher Is sender))
        If target Is Nothing Then Return
        target.RefreshPending = True
        If Not WatchRefreshTimer.Enabled Then WatchRefreshTimer.Start()
    End Sub

    Private Sub WatchRefreshTimer_Tick(sender As Object, e As EventArgs) Handles WatchRefreshTimer.Tick
        WatchRefreshTimer.Stop()
        ' 一覧の上で名前を編集している間・右クリックメニューを出している間は読み直さない（読み直すと編集が消える・メニューの項目と選択がずれる。終わってから
        ' 読み直す。M3-16・M3-24）
        If IsRenaming() OrElse _showingContextMenu Then
            WatchRefreshTimer.Start()
            Return
        End If
        ' 印の付いたペインを読み直す（見えていないペインの印は捨てる。M4-172）
        Dim visible As List(Of ExplorerPane) = VisiblePanes.ToList()
        For Each pane As ExplorerPane In _panes
            If Not pane.RefreshPending Then Continue For
            pane.RefreshPending = False
            If Not visible.Contains(pane) Then Continue For
            RefreshPaneFromWatcher(pane)
        Next
    End Sub

    ''' <summary>変更の監視の知らせで、ペイン pane を読み直す（M1-22）。</summary>
    Private Sub RefreshPaneFromWatcher(pane As ExplorerPane)
        ' 検索結果を出している間は読み直さず、フォルダ表示に戻ったときに読み直す（一覧を検索結果から替えないため。M1-85）
        If pane.IsShowingResults Then
            pane.FolderRefreshPending = True
            Return
        End If
        ' 利用者の移動で読み込み中なら読み直さない（移動を取り消さないため。移動した先は新しく読まれる）
        If pane.LoadCancellation IsNot Nothing OrElse String.IsNullOrEmpty(pane.Contents.Path) Then Return
        LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True, .Automatic = True})
    End Sub

End Class
