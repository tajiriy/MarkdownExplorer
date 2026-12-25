Imports MarkdownExplorer.Core.FileSystem
Imports System.Threading
Imports MarkdownExplorer.Core.Logging

' エクスプローラウィンドウの、表示中のフォルダの変更の監視（02 §5.2。M1-22）: ペインごとに張り（今のタブの見えているペインだけ。M4-172）、知らせは
' スレッドプールで受けて UI スレッドで読み直しを予約し、タイマーで 1 回にまとめて読み直す。表示中のフォルダが消えたら、残っている上のフォルダへ移る。
' 表示中のフォルダの名前がほかのアプリで変わったら、新しい名前の場所へ移る（親にも、そのフォルダの名前の変化だけを見る監視を張る。M4-217。名前の編集中・
' メニューの間・利用者の移動の途中なら、終えてから追う。ほかのフォルダへ移されたら、消えたときと同じ。M4-219）。zip を表示しているときは、zip のある
' フォルダに張り、その zip の変化だけで読み直す（02 §5.6。M4-106。zip のあるフォルダの名前の変更は、フォルダと同じく追う。M4-219）。張る範囲と知らせの絞り込みは Core の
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
        Dim nameWatcher As IO.FileSystemWatcher = Nothing
        Try
            Dim created As Tuple(Of IO.FileSystemWatcher, IO.FileSystemWatcher) = Await Task.Run(Function() CreateWatchers(pane, path, isZip))
            watcher = created.Item1
            nameWatcher = created.Item2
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
            If nameWatcher IsNot Nothing Then nameWatcher.Dispose()
            Return
        End If
        ' 張っている間に、その場所かその祖先の名前を変え始めた・移し始めた・消し始めた（終えたら張り直す。M4-159）
        If IsRelocating(path) Then
            watcher.Dispose()
            If nameWatcher IsNot Nothing Then nameWatcher.Dispose()
            pane.WatchedPath = Nothing
            pane.WatchedIsZip = False
            Return
        End If
        pane.FolderWatcher = watcher
        pane.FolderNameWatcher = nameWatcher
        SetWatchNotice(pane, Nothing)
    End Sub

    ''' <summary>pane の監視の知らせを替える（ステータスバーには、アクティブなペインのものを出す。M4-172）。</summary>
    Private Sub SetWatchNotice(pane As ExplorerPane, notice As String)
        pane.WatchNotice = notice
        If pane Is ActivePane Then FolderWatchLabel.PlainText = If(notice, "")
    End Sub

    ''' <summary>
    ''' 監視を作って有効にする（フォルダを開く。UI スレッドから呼ばない）。イベントはスレッドプールで起きる。isZip なら、path（zip ファイル）のあるフォルダに張り、
    ''' その zip の知らせだけを受ける。親にも、そのフォルダ（zip なら zip のあるフォルダ）の名前の変化だけを見る監視を張る（2 つ目。張らない・張れなければ Nothing。
    ''' M4-217・M4-219）。
    ''' </summary>
    Private Function CreateWatchers(pane As ExplorerPane, path As String, isZip As Boolean) As Tuple(Of IO.FileSystemWatcher, IO.FileSystemWatcher)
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
                    ' スレッドプールで動く。例外を出させない（B-EX-07）。閉じた後の知らせは、警告を書かずに捨てる
                    If IsDisposed Then Return
                    Try
                        Dim renamed As IO.RenamedEventArgs = TryCast(e, IO.RenamedEventArgs)
                        Dim oldPath As String = If(renamed Is Nothing, Nothing, renamed.OldFullPath)
                        If Not scope.Touches(e.ChangeType, e.FullPath, oldPath) Then Return
                        ' 祖先に配下ごと張っているときは、フォルダ（zip を出しているなら zip のあるフォルダ。M4-219）自身・その上の名前の変更もこの監視に来る
                        Dim renamedTo As String = scope.RenamedTo(e.ChangeType, e.FullPath, oldPath)
                        If renamedTo IsNot Nothing Then
                            PostToUi(Sub() FollowWatchedFolderRename(pane, sender, New WatchedFolderRename(path, scope.Folder, renamedTo)))
                            Return
                        End If
                        ' zip のあるフォルダのほかの項目の変化では、読み直さない
                        If isZip AndAlso Not FolderWatchScope.TouchesFile(path, e.FullPath, oldPath) Then Return
                        FolderWatcher_Changed(pane, sender, e)
                    Catch ex As Exception
                        AppServices.Log.Write(LogLevel.Warning, "フォルダの変更の知らせを扱えなかった", ex)
                    End Try
                End Sub
            AddHandler watcher.Created, handler
            AddHandler watcher.Deleted, handler
            AddHandler watcher.Changed, handler
            AddHandler watcher.Renamed, Sub(sender, e) handler(sender, e)
            AddHandler watcher.Error, AddressOf FolderWatcher_Error
            watcher.EnableRaisingEvents = True
        Catch
            watcher.Dispose()
            Throw
        End Try
        Return Tuple.Create(watcher, CreateNameWatcher(pane, path, scope))
    End Function

    ''' <summary>
    ''' 監視のフォルダ（scope.Folder。path のフォルダか、zip のあるフォルダ）自身の名前の変更・削除を受ける監視を、親に張る（名前の変化だけを、そのフォルダの
    ''' 名前で絞って見る。02 §5.2。M4-217）。張らない（祖先に配下ごと張っている・フォルダがドライブの直下か共有のルート）・張れない（親を読めないなど）なら
    ''' Nothing（名前の変更を追わないだけで、ほかは今までどおり）。UI スレッドから呼ばない。
    ''' </summary>
    Private Function CreateNameWatcher(pane As ExplorerPane, path As String, scope As FolderWatchScope) As IO.FileSystemWatcher
        Dim parent As String = scope.NameWatchPath
        If parent Is Nothing Then Return Nothing
        Dim watcher As IO.FileSystemWatcher = Nothing
        Try
            watcher = New IO.FileSystemWatcher(parent) With {
                .IncludeSubdirectories = False,
                .NotifyFilter = IO.NotifyFilters.DirectoryName,
                .Filter = FolderPath.GetName(scope.Folder),
                .InternalBufferSize = 8 * 1024}
            ' 名前の変更は、前か後の名前が絞りに合えば来る
            AddHandler watcher.Renamed,
                Sub(sender, e)
                    If IsDisposed Then Return
                    Try
                        Dim renamedTo As String = scope.RenamedTo(e.ChangeType, e.FullPath, e.OldFullPath)
                        If renamedTo IsNot Nothing Then PostToUi(Sub() FollowWatchedFolderRename(pane, sender, New WatchedFolderRename(path, scope.Folder, renamedTo)))
                    Catch ex As Exception
                        AppServices.Log.Write(LogLevel.Warning, "フォルダの名前の変更の知らせを扱えなかった", ex)
                    End Try
                End Sub
            ' ほかのフォルダへ移された（ディレクトリをまたぐ名前の変更は、元の親では削除として来る）・消された。読み直して、消えたときと同じく残っている上の
            ' フォルダへ移る（移った先へは追わない。表示中のフォルダの監視は、移ったフォルダを見続けるので、それだけでは気づかない。M4-219）
            AddHandler watcher.Deleted, Sub(sender, e) PostToUi(Sub() WatchedFolderGone(pane, sender, path))
            ' 続けられなくなったら、一覧の監視と同じく、張り直して読み直す（その間に名前が変わっていたら、消えたときと同じく上へ移る。M4-219）
            AddHandler watcher.Error, AddressOf FolderWatcher_Error
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch ex As Exception
            ' 付随の監視なので、張れなくても一覧の監視は続ける（呼び出し元の 1 つ目の監視を残さないよう、ここで受ける）。想定内（親を読めない・切断・対応しない
            ' ファイルシステム）は Info、それ以外は Warning で記録する
            If watcher IsNot Nothing Then watcher.Dispose()
            Dim expected As Boolean = TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                      TypeOf ex Is PlatformNotSupportedException
            AppServices.Log.Write(If(expected, LogLevel.Info, LogLevel.Warning), "表示中のフォルダの名前の変更を監視できない（名前を変えられても追わない）: " & path, ex)
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' ほかのアプリで変わった、表示中のフォルダ（かその上）の名前（M4-219）。Watched は知らせた監視の場所（ペインの <c>WatchedPath</c>。zip を出しているなら
    ''' zip ファイル）、Folder はその監視のフォルダ（zip を出しているなら zip のあるフォルダ）、NewFolder は名前の変更の後の Folder のパス。
    ''' </summary>
    Friend NotInheritable Class WatchedFolderRename
        Friend ReadOnly Watched As String
        Friend ReadOnly Folder As String
        Friend ReadOnly NewFolder As String

        Friend Sub New(watched As String, folder As String, newFolder As String)
            Me.Watched = watched
            Me.Folder = folder
            Me.NewFolder = newFolder
        End Sub
    End Class

    ''' <summary>
    ''' 表示中のフォルダ（かその上）の名前がほかのアプリで変わった（UI スレッド）。知らせが今の監視からなら、表示を新しいパスの同じ場所へ移す（アプリの中で
    ''' 名前を変えたときと同じ。履歴の今の項目を差し替え、フォーカスのあった項目を選ぶ。02 §5.2。M4-217）。今は移れなければ、覚えて読み直しのタイマーで追う（M4-219）。
    ''' </summary>
    Private Sub FollowWatchedFolderRename(pane As ExplorerPane, sender As Object, rename As WatchedFolderRename, Optional retried As Boolean = False)
        If IsDisposed OrElse Not String.Equals(pane.WatchedPath, rename.Watched, StringComparison.OrdinalIgnoreCase) Then Return
        If pane.FolderWatcher IsNot sender AndAlso pane.FolderNameWatcher IsNot sender Then
            If Not retried AndAlso IsInstallingWatchers(pane) Then PostToUi(Sub() FollowWatchedFolderRename(pane, sender, rename, retried:=True))
            Return
        End If
        If TryFollowFolderRename(pane, rename) Then Return
        pane.PendingRename = rename
        If Not WatchRefreshTimer.Enabled Then WatchRefreshTimer.Start()
    End Sub

    ''' <summary>
    ''' 親に張った名前の監視が、監視のフォルダの削除（ほかのフォルダへの移動を含む）を知らせた（UI スレッド）。今の監視からなら読み直しを予約する（見つからなければ、
    ''' 消えたときと同じく上へ移る。M4-219）。
    ''' </summary>
    Private Sub WatchedFolderGone(pane As ExplorerPane, sender As Object, watched As String, Optional retried As Boolean = False)
        If IsDisposed OrElse Not String.Equals(pane.WatchedPath, watched, StringComparison.OrdinalIgnoreCase) Then Return
        If pane.FolderNameWatcher IsNot sender Then
            If Not retried AndAlso IsInstallingWatchers(pane) Then PostToUi(Sub() WatchedFolderGone(pane, sender, watched, retried:=True))
            Return
        End If
        ScheduleRefresh(pane, Nothing)
    End Sub

    ''' <summary>
    ''' pane の監視を張っている途中か（張った監視をペインに付ける前。監視は UI スレッドの外で張って有効にしてから付けるので、その間に来た知らせは送り主の照合に
    ''' 外れる。フォルダ自身の名前の変更・削除の知らせは、捨てると古い名前の表示のまま残るので、付けた後にもう一度見る。要望のレビュー。M4-222）。
    ''' </summary>
    Private Shared Function IsInstallingWatchers(pane As ExplorerPane) As Boolean
        Return pane.WatchedPath IsNot Nothing AndAlso pane.FolderWatcher Is Nothing
    End Function

    ''' <summary>
    ''' ペイン pane が今も rename の監視の場所を出していれば、表示を新しいパスの同じ場所へ移す。済んだか、もう要らない（ほかへ移った・見えない・アプリの中で
    ''' 変えている）なら True、今は移れない（一覧の上で名前を編集している・右クリックメニューを出している・利用者がほかへ移っている途中）なら False（後で呼び直す。
    ''' 02 §5.2。M4-219）。
    ''' </summary>
    Private Function TryFollowFolderRename(pane As ExplorerPane, rename As WatchedFolderRename) As Boolean
        ' 名前の編集中・メニューの間は、読み直しと同じく終えてから（一覧を入れ替えると、編集が消える・メニューの項目が古いパスに効く。M3-16・M3-24）
        If IsRenaming() OrElse _showingContextMenu Then Return False
        ' 利用者がほかへ移り始めていたら、その移動を待つ（移れたら監視が張り替わるので捨て、読めずに前の表示が残ったら追う）。読み直しの途中なら、古い名前で
        ' 読み直しても読めないので、移る先を読み直す
        If pane.LoadCancellation IsNot Nothing AndAlso Not pane.LoadIsRefresh Then Return False
        If IsDisposed OrElse Not VisiblePanes.Contains(pane) OrElse IsRelocating(rename.Folder) OrElse
           Not String.Equals(pane.WatchedPath, rename.Watched, StringComparison.OrdinalIgnoreCase) Then Return True
        Dim current As String = PaneFolder(pane)
        If String.IsNullOrEmpty(current) OrElse Not FolderPath.IsSameOrUnder(current, rename.Folder) Then Return True
        ' 移す先（zip の中なら、新しい場所の同じ zip の同じ場所）。求められなければ、監視を外さずにやめる
        Dim destination As String = FolderPath.Relocate(current, rename.Folder, rename.NewFolder)
        If destination Is Nothing Then Return True
        ' 古いパスに張った監視は外す（移った先を読み終えたら張り直す）
        StopWatching(pane)
        FollowRelocatedFolder(pane, current, destination)
        Return True
    End Function

    ''' <summary>監視をやめる。予約した読み直し（タイマー）は止めない（張り直すときにも呼ぶため。Tick は表示中のフォルダを読み直す）。</summary>
    Private Sub StopWatching(pane As ExplorerPane)
        If pane.FolderWatcher IsNot Nothing Then
            pane.FolderWatcher.Dispose()
            pane.FolderWatcher = Nothing
        End If
        If pane.FolderNameWatcher IsNot Nothing Then
            pane.FolderNameWatcher.Dispose()
            pane.FolderNameWatcher = Nothing
        End If
        pane.WatchedPath = Nothing
        pane.WatchedIsZip = False
    End Sub

    ''' <summary>変更を受けた（スレッドプール）。UI スレッドで読み直しを予約する。</summary>
    Private Sub FolderWatcher_Changed(pane As ExplorerPane, sender As Object, e As IO.FileSystemEventArgs)
        ' スレッドプールのハンドラから例外を出すとアプリが落ちる（ウィンドウを閉じた後の呼び出しなど）。記録して捨てる（B-EX-07）
        Try
            If IsDisposed Then Return
            ' プレビューに出しているファイルの変更なら、プレビューも読み直す（M2-44a）
            _previewReload.Notify(e)
            ' 同じ監視の知らせを回してあれば、続きは回さない（UI スレッドは、回した 1 つで読み直しを予約する。B-EX-07）
            If Interlocked.CompareExchange(pane.PostedWatcher, sender, Nothing) IsNot Nothing Then Return
            PostToUi(Sub()
                         Interlocked.Exchange(pane.PostedWatcher, Nothing)
                         ScheduleRefresh(pane, sender)
                     End Sub)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "フォルダの変更の知らせを扱えなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 監視が続けられなくなった（変更が多すぎて取りこぼした・切断）。読み直して、監視を張り直す。
    ''' </summary>
    Private Sub FolderWatcher_Error(sender As Object, e As IO.ErrorEventArgs)
        Dim watcher As IO.FileSystemWatcher = TryCast(sender, IO.FileSystemWatcher)
        ' 名前の監視（M4-219）は親に張り、そのフォルダの名前で絞っている（Filter）ので、どちらの監視か分かるように絞りも書く
        AppServices.Log.Write(LogLevel.Warning, "フォルダの変更の監視でエラー: " & If(watcher Is Nothing, "", watcher.Path & If(watcher.Filter = "*.*" OrElse watcher.Filter = "", "", "（名前 " & watcher.Filter & " の監視）")), e.GetException())
        PostToUi(
            Sub()
                ' 監視はペインごと。送り主の監視（親に張った名前の監視も。M4-219）のペインを読み直す（古い監視なら捨てる。M4-172）
                Dim pane As ExplorerPane = _panes.FirstOrDefault(Function(candidate) candidate.FolderWatcher Is sender OrElse candidate.FolderNameWatcher Is sender)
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
        ' 追うのを待っている名前の変更を、読み直しより先に追う（古い名前で読み直すと、消えたとして上へ移るため。まだ移れないペインは、読み直しも待つ。M4-219）
        Dim waiting As Boolean = False
        For Each pane As ExplorerPane In _panes
            If pane.PendingRename Is Nothing Then Continue For
            If TryFollowFolderRename(pane, pane.PendingRename) Then
                pane.PendingRename = Nothing
            Else
                waiting = True
            End If
        Next
        If waiting Then WatchRefreshTimer.Start()
        ' 印の付いたペインを読み直す（見えていないペインの印は捨てる。M4-172）
        Dim visible As List(Of ExplorerPane) = VisiblePanes.ToList()
        For Each pane As ExplorerPane In _panes
            If Not pane.RefreshPending OrElse pane.PendingRename IsNot Nothing Then Continue For
            pane.RefreshPending = False
            If Not visible.Contains(pane) Then Continue For
            RefreshPaneFromWatcher(pane)
        Next
    End Sub

    ''' <summary>変更の監視の知らせで、ペイン pane を読み直す（M1-22）。</summary>
    Private Sub RefreshPaneFromWatcher(pane As ExplorerPane)
        ' 規則は Core の RefreshPolicy（検索結果の間は戻ったときに。利用者の移動の読み込み中は読み直さない。読み直しの最中に届いた知らせは取りこぼさない。
        ' B-EX-03）
        Select Case RefreshPolicy.ForWatcher(pane.IsShowingResults, pane.LoadCancellation IsNot Nothing, pane.LoadIsRefresh, Not String.IsNullOrEmpty(pane.Contents.Path))
            Case WatcherRefreshAction.AfterResults
                ' 一覧を検索結果から替えないため（M1-85）
                pane.FolderRefreshPending = True
            Case WatcherRefreshAction.Again
                ' 読み直しの最中に届いた知らせ。印を立て直してタイマーを始め直し、終わった後にもう一度読む
                pane.RefreshPending = True
                If Not WatchRefreshTimer.Enabled Then WatchRefreshTimer.Start()
            Case WatcherRefreshAction.Skip
                ' 途中まで出しているフォルダは、読み終えた後に読み直す（M4-385）
                If pane.ContentsIncomplete Then pane.ChangedWhileLoading = True
            Case WatcherRefreshAction.Load
                LoadFolder(pane, New FolderLoad(pane.Contents.Path) With {.Refresh = True, .Automatic = True})
        End Select
    End Sub

End Class
