Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーのフォルダのツリーの読み直し（02 §4.1。M4-161。07 §1 の 410）: 開いているフォルダを、変更の監視・F5・Ctrl+H・アプリの中の
' ファイル操作の後に読み直す。変更の監視は、開いているフォルダのあるローカルの固定ドライブごとに 1 つ、ドライブのルートからフォルダの名前の変化だけを見張り、
' 開いているフォルダの直下の変化だけを拾う（フォルダごとに見張ると、Windows がその祖先の名前の変更を断るため）。知らせは 0.3 秒待ってまとめ、同じフォルダは
' 1 秒に 1 回まで読み直す。読み直しは開いたときと同じく関所を通して UI スレッドの外で読み（LoadSidebarFolder）、増えた・消えたフォルダだけを足し引きし、
' 読めなければ前の並びを残す。ツリーで名前を変えている間は、その親とその祖先の読み直しを後回しにする。
' 表示中のフォルダまで開く（設定。M4-161a）も、ここに書く。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>ツリーのフォルダの読み方。</summary>
    Private Enum SidebarFolderReadMode
        ''' <summary>開いたとき（読めなければ、その旨の行を出す）。</summary>
        Open
        ''' <summary>読み直し（F5・Ctrl+H・アプリの中のファイル操作の後・見張りがあふれたとき）。読めなければ前の並びと印を残す。印のない項目も調べ直す。</summary>
        Refresh
        ''' <summary>変更の監視での読み直し（Refresh と同じく、読めなければ前の並びを残す。サブフォルダの有無は、増えたフォルダだけ調べる）。</summary>
        Watch
    End Enum

    ''' <summary>同じフォルダを変更の監視で読み直す間隔の下限（変化が続くフォルダで、画面が何度も待たないように）。</summary>
    Private Shared ReadOnly TreeWatchRefreshInterval As TimeSpan = TimeSpan.FromSeconds(1)

    ''' <summary>開いた、ツリーのフォルダ・ドライブ・共有の項目とフォルダのピン（ツリーから外れたものは、使うときに除く。ピンは M4-257）。</summary>
    Private ReadOnly _expandedTreeNodes As New HashSet(Of TreeNode)()

    ''' <summary>読んでいる間に頼まれた読み直し（読み終えたら、もう一度読む）。</summary>
    Private ReadOnly _pendingFolderReads As New Dictionary(Of TreeNode, SidebarFolderReadMode)()

    ''' <summary>ドライブのルート（「C:\」）ごとの見張り（UI スレッドで扱う）。</summary>
    Private ReadOnly _treeWatchers As New Dictionary(Of String, IO.FileSystemWatcher)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>見張りを張っている途中のドライブのルート。</summary>
    Private ReadOnly _treeWatchersStarting As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>見張らないドライブのルート（ローカルの固定ドライブでない・張れなかった・見張りが止まった。ドライブを並べ直すと、もう一度確かめる）。</summary>
    Private ReadOnly _treeUnwatchedRoots As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>見張りの知らせ（スレッドプール）で、直下が変わったフォルダ。<see cref="_treeChangeLock"/> で守る。</summary>
    Private ReadOnly _treeChanges As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _treeChangeLock As New Object()

    ''' <summary>知らせを UI スレッドへ渡して、まだ受け取っていない（続く知らせでは渡さない）。<see cref="_treeChangeLock"/> で守る。</summary>
    Private _treeChangesPosted As Boolean

    ''' <summary>変更の監視で読み直すのを待っているフォルダ（<see cref="FolderPath.Normalize(String)"/> の形。UI スレッド）。</summary>
    Private ReadOnly _treeRefreshWaiting As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>変更の監視でフォルダを読み直した時刻（1 秒に 1 回までにするため）。</summary>
    Private ReadOnly _treeRefreshTimes As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>ツリーで名前を変えている項目の親（編集を始めてから、変え終えるまで。なければ Nothing）。</summary>
    Private _treeRenameParent As TreeNode

    ''' <summary>名前を変えている間に読み直しを後回しにした項目（<see cref="_treeRenameParent"/> とその祖先）。</summary>
    Private ReadOnly _treeRenameDeferredNodes As New HashSet(Of TreeNode)()

    ''' <summary>ウィンドウを閉じた（見張りを張らない。閉じてから捨てるまでの間に、張り終えた見張りを残さない）。</summary>
    Private _treeWatchersClosed As Boolean

    ''' <summary>
    ''' ツリーのフォルダ・ドライブ・共有の項目とフォルダのピンを開いた・畳んだ。開いているフォルダと見張りを合わせる（ピンの節を作り直している間に、使い回した
    ''' 項目を WinForms が開き直したときは、下を読み直さない。M4-257）。
    ''' </summary>
    Private Sub SidebarTree_FolderExpandOrCollapse(sender As Object, e As TreeViewEventArgs) Handles SidebarTree.AfterExpand, SidebarTree.AfterCollapse
        If TreeFolderPath(e.Node) Is Nothing Then Return
        If e.Node.IsExpanded Then
            _expandedTreeNodes.Add(e.Node)
            ' 畳んでいた間に見えなくなっていた、下の開いたフォルダを読み直す（見えない間は、開いているフォルダとして見張らないため）
            If Not _buildingPins Then
                For Each descendant As TreeNode In OpenSidebarFolders()
                    If descendant IsNot e.Node AndAlso IsDescendantNode(descendant, e.Node) Then
                        LoadSidebarFolder(descendant, SidebarFolderOf(descendant), SidebarFolderReadMode.Watch)
                    End If
                Next
            End If
        Else
            _expandedTreeNodes.Remove(e.Node)
        End If
        UpdateTreeWatchers()
    End Sub

    ''' <summary>node が ancestor の下（孫以下も）にあるか。</summary>
    Private Shared Function IsDescendantNode(node As TreeNode, ancestor As TreeNode) As Boolean
        Dim current As TreeNode = node.Parent
        While current IsNot Nothing
            If current Is ancestor Then Return True
            current = current.Parent
        End While
        Return False
    End Function

    ''' <summary>
    ''' 開いているフォルダ・ドライブ・共有の項目とフォルダのピン（開いていて、ツリーの一番上の項目〔ドライブ・共有・フォルダのピン〕まで上がどれも開いているもの。
    ''' 節の見出しとピンのグループの開閉は見ない。見出しを畳んで開き直しても、下の開き方は保つため。M4-257）。
    ''' </summary>
    Private Function OpenSidebarFolders() As List(Of TreeNode)
        _expandedTreeNodes.RemoveWhere(Function(node) node.TreeView Is Nothing)
        Dim result As New List(Of TreeNode)()
        For Each node As TreeNode In _expandedTreeNodes
            If IsOpenSidebarFolder(node) Then result.Add(node)
        Next
        Return result
    End Function

    Private Function IsOpenSidebarFolder(node As TreeNode) As Boolean
        If node.TreeView Is Nothing OrElse Not node.IsExpanded OrElse SidebarFolderOf(node) Is Nothing Then Return False
        Dim current As TreeNode = node.Parent
        While SidebarFolderOf(current) IsNot Nothing
            If Not current.IsExpanded Then Return False
            current = current.Parent
        End While
        Return True
    End Function

    ''' <summary>
    ''' 開いているフォルダをすべて読み直す（F5・Ctrl+H。ネットワークの下でも。読めなければ前の並びを残す）。root を渡せば、そのドライブで開いているフォルダだけ
    ''' （見張りがあふれたとき。リンクの下は除く）。
    ''' </summary>
    Private Sub RefreshOpenSidebarFolders(Optional root As String = Nothing)
        If IsDisposed OrElse _drivesNode Is Nothing Then Return
        For Each node As TreeNode In OpenSidebarFolders()
            If root IsNot Nothing AndAlso (IsUnderLink(node) OrElse Not String.Equals(DriveLetterRoot(TreeFolderPath(node)), root, StringComparison.OrdinalIgnoreCase)) Then Continue For
            LoadSidebarFolder(node, SidebarFolderOf(node), SidebarFolderReadMode.Refresh)
        Next
    End Sub

    ''' <summary>
    ''' アプリの中のファイル操作の後に、項目を足した・消したフォルダ folders のうち、ツリーで開いているものを読み直す（ネットワークの下でも。見張っていない場所の
    ''' ため。02 §4.1）。
    ''' </summary>
    Private Sub RefreshSidebarFolders(folders As IEnumerable(Of String))
        If IsDisposed OrElse _drivesNode Is Nothing Then Return
        Dim wanted As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each folder As String In folders
            Dim normalized As String = FolderPath.Normalize(folder)
            If normalized IsNot Nothing Then wanted.Add(normalized)
        Next
        If wanted.Count = 0 Then Return
        For Each node As TreeNode In OpenSidebarFolders()
            Dim path As String = TreeFolderPath(node)
            If path IsNot Nothing AndAlso wanted.Contains(path) Then LoadSidebarFolder(node, SidebarFolderOf(node), SidebarFolderReadMode.Refresh)
        Next
    End Sub

    ''' <summary>ツリーで開いているフォルダ・ドライブ・共有の項目 node の下を読み直す（開いていなければ何もしない。読めなければ前の並びを残す）。</summary>
    Private Sub RefreshOpenSidebarFolder(node As TreeNode)
        If node Is Nothing OrElse node.TreeView Is Nothing OrElse Not node.IsExpanded Then Return
        Dim path As String = SidebarFolderOf(node)
        If path IsNot Nothing Then LoadSidebarFolder(node, path, SidebarFolderReadMode.Refresh)
    End Sub

    ''' <summary>node を読んでいる間に頼まれた読み直しを覚える（読み終えたら読む。Refresh と Watch が重なれば Refresh）。</summary>
    Private Sub RequestFolderReadAfterLoad(node As TreeNode, mode As SidebarFolderReadMode)
        Dim requested As SidebarFolderReadMode
        If _pendingFolderReads.TryGetValue(node, requested) AndAlso requested = SidebarFolderReadMode.Refresh Then Return
        _pendingFolderReads(node) = mode
    End Sub

    ''' <summary>node を読み終えた。読んでいる間に頼まれた読み直しがあれば、今のパスで読む（開いていなければ読まない）。</summary>
    Private Sub RunPendingFolderRead(node As TreeNode)
        Dim mode As SidebarFolderReadMode
        If Not _pendingFolderReads.TryGetValue(node, mode) Then Return
        _pendingFolderReads.Remove(node)
        Dim path As String = SidebarFolderOf(node)
        If IsDisposed OrElse node.TreeView Is Nothing OrElse Not node.IsExpanded OrElse path Is Nothing Then Return
        LoadSidebarFolder(node, path, mode)
    End Sub

    ''' <summary>node の下のフォルダの項目の名前（大文字小文字は区別しない）。</summary>
    Private Shared Function SidebarChildNames(node As TreeNode) As HashSet(Of String)
        Dim names As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each child As TreeNode In node.Nodes
            If TypeOf child.Tag Is String Then names.Add(child.Text)
        Next
        Return names
    End Function

    ' ---- ツリーで名前を変えている間の読み直し（02 §4.1） ----

    ''' <summary>
    ''' node がツリーで名前を変えている項目の親かその祖先なら、読み直しを後回しにして True を返す（親を読み直すと、編集が消えたり、確定した名前が古い名前に
    ''' 戻って見えたりする。祖先を読み直すと、並びが動いた親を付け直すときに編集が打ち切られる。変え終えたら 1 回ずつ読み直す）。
    ''' </summary>
    Private Function DeferForTreeRename(node As TreeNode) As Boolean
        If _treeRenameParent Is Nothing Then Return False
        If node IsNot _treeRenameParent AndAlso Not IsDescendantNode(_treeRenameParent, node) Then Return False
        _treeRenameDeferredNodes.Add(node)
        Return True
    End Function

    ''' <summary>ツリーの項目 node の名前を変え始めた（親とその祖先の読み直しを、変え終えるまで後回しにする）。</summary>
    Private Sub BeginTreeRenameDeferral(node As TreeNode)
        _treeRenameParent = node.Parent
        _treeRenameDeferredNodes.Clear()
    End Sub

    ''' <summary>
    ''' ツリーで名前を変え終えた・やめた（後回しをやめる）。後回しにした項目（alsoRefresh なら親も）を返す（読み直すのは呼び出し元。編集の通知の中では
    ''' ツリーを変えないため）。
    ''' </summary>
    Private Function TakeTreeRenameDeferral(alsoRefresh As Boolean) As List(Of TreeNode)
        Dim nodes As New List(Of TreeNode)(_treeRenameDeferredNodes)
        If alsoRefresh AndAlso _treeRenameParent IsNot Nothing AndAlso Not nodes.Contains(_treeRenameParent) Then nodes.Add(_treeRenameParent)
        _treeRenameParent = Nothing
        _treeRenameDeferredNodes.Clear()
        Return nodes
    End Function

    ''' <summary>ツリーで名前を変え終えた・やめた。後回しにした読み直しがあれば（alsoRefresh なら親はいつも）、1 回ずつ読み直す。</summary>
    Private Sub EndTreeRenameDeferral(Optional alsoRefresh As Boolean = False)
        For Each node As TreeNode In TakeTreeRenameDeferral(alsoRefresh)
            RefreshOpenSidebarFolder(node)
        Next
    End Sub

    ' ---- 変更の監視（ローカルの固定ドライブごとに 1 つ） ----

    ''' <summary>path（<see cref="FolderPath.Normalize(String)"/> の形）のドライブのルート（「C:\」。ドライブの文字のないもの〔共有〕と Nothing は Nothing）。</summary>
    Private Shared Function DriveLetterRoot(path As String) As String
        If path Is Nothing OrElse path.Length < 2 OrElse path(1) <> ":"c OrElse Not Char.IsLetter(path(0)) Then Return Nothing
        Return Char.ToUpperInvariant(path(0)) & ":\"
    End Function

    ''' <summary>見張りの要るドライブのルート（開いているフォルダのあるドライブ。リンクの下は数えない）。</summary>
    Private Function WantedTreeWatchRoots() As HashSet(Of String)
        Dim roots As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each node As TreeNode In OpenSidebarFolders()
            If IsUnderLink(node) Then Continue For
            Dim root As String = DriveLetterRoot(TreeFolderPath(node))
            If root IsNot Nothing Then roots.Add(root)
        Next
        Return roots
    End Function

    ''' <summary>
    ''' 見張りを、開いているフォルダのあるドライブに合わせる（開いているフォルダがなくなったドライブは外す。張るのは UI スレッドの外で、ローカルの固定ドライブ
    ''' だけ。ネットワーク・リムーバブルは張らない）。
    ''' </summary>
    Private Sub UpdateTreeWatchers()
        If IsDisposed OrElse _treeWatchersClosed Then Return
        Dim wanted As HashSet(Of String) = WantedTreeWatchRoots()
        For Each root As String In _treeWatchers.Keys.Where(Function(key) Not wanted.Contains(key)).ToList()
            _treeWatchers(root).Dispose()
            _treeWatchers.Remove(root)
        Next
        For Each root As String In wanted
            If Not _treeWatchers.ContainsKey(root) AndAlso Not _treeWatchersStarting.Contains(root) AndAlso Not _treeUnwatchedRoots.Contains(root) Then StartTreeWatcher(root)
        Next
    End Sub

    ''' <summary>ドライブのルート root に見張りを張る（UI スレッドの外で。張っている間に要らなくなったら捨てる）。</summary>
    Private Async Sub StartTreeWatcher(root As String)
        _treeWatchersStarting.Add(root)
        Dim watcher As IO.FileSystemWatcher = Nothing
        Try
            watcher = Await Task.Run(Function() CreateTreeWatcher(root))
        Catch ex As Exception
            ' 想定内（切断・アクセス拒否・監視に対応しないファイルシステム）は Warning、それ以外は Error で記録する。どちらでもツリーは出せるので、見張りなしで続ける
            Dim expected As Boolean = TypeOf ex Is ArgumentException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is PlatformNotSupportedException
            AppServices.Log.Write(If(expected, LogLevel.Warning, LogLevel.Error), "サイドバーのツリーの変更を監視できない: " & root, ex)
        Finally
            _treeWatchersStarting.Remove(root)
        End Try
        If watcher Is Nothing Then
            ' ローカルの固定ドライブでない・張れなかった（ドライブを並べ直すまで張らない）
            _treeUnwatchedRoots.Add(root)
            Return
        End If
        ' 張っている間にウィンドウを閉じた・そのドライブで開いているフォルダがなくなった
        If IsDisposed OrElse _treeWatchersClosed OrElse _treeWatchers.ContainsKey(root) OrElse Not WantedTreeWatchRoots().Contains(root) Then
            watcher.Dispose()
            Return
        End If
        _treeWatchers.Add(root, watcher)
    End Sub

    ''' <summary>
    ''' ドライブのルート root からサブフォルダも、フォルダの名前の変化だけを見張る（ローカルの固定ドライブでなければ Nothing。UI スレッドから呼ばない）。イベントは
    ''' スレッドプールで起きる。
    ''' </summary>
    Private Function CreateTreeWatcher(root As String) As IO.FileSystemWatcher
        If Not RootKinds.IsLocalFixed(root) Then Return Nothing
        ' USB で接続したディスク（OS が固定ドライブと答える外付けの HDD・SSD）は、見張るとルートを開いたままにして、安全な取り外しを妨げる。見張らない
        ' （サイドバーのツリーは、開くとき・F5 で読み直す。B-EX-10。M4-326）。UI スレッドの外で呼ばれる
        If root.Length >= 2 AndAlso StorageVolumes.BusOf(root.Substring(0, 2)) = DriveBus.Usb Then Return Nothing
        Dim watcher As New IO.FileSystemWatcher(root) With {
            .IncludeSubdirectories = True,
            .NotifyFilter = IO.NotifyFilters.DirectoryName,
            .InternalBufferSize = 64 * 1024}
        Try
            AddHandler watcher.Created, AddressOf TreeWatcher_Changed
            AddHandler watcher.Deleted, AddressOf TreeWatcher_Changed
            AddHandler watcher.Renamed, AddressOf TreeWatcher_Changed
            AddHandler watcher.Error, Sub(sender, e) TreeWatcher_Error(root, sender, e)
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch
            watcher.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>フォルダが増えた・消えた・名前が変わった（スレッドプール）。その親を溜め、UI スレッドで 0.3 秒待ってからまとめて読み直す。</summary>
    Private Sub TreeWatcher_Changed(sender As Object, e As IO.FileSystemEventArgs)
        Dim renamed As IO.RenamedEventArgs = TryCast(e, IO.RenamedEventArgs)
        Dim parent As String = FolderPath.GetParent(e.FullPath)
        Dim oldParent As String = If(renamed Is Nothing, Nothing, FolderPath.GetParent(renamed.OldFullPath))
        Dim post As Boolean
        SyncLock _treeChangeLock
            If parent IsNot Nothing Then _treeChanges.Add(parent)
            If oldParent IsNot Nothing Then _treeChanges.Add(oldParent)
            post = Not _treeChangesPosted
            _treeChangesPosted = True
        End SyncLock
        If post Then PostToUi(AddressOf ScheduleTreeRefresh)
    End Sub

    Private Sub ScheduleTreeRefresh()
        If Not IsDisposed AndAlso Not SidebarRefreshTimer.Enabled Then SidebarRefreshTimer.Start()
    End Sub

    ''' <summary>
    ''' 溜めた変化のうち、開いているフォルダ（リンクの下は除く）を読み直す。1 秒以内に読み直したフォルダは、次の回に回す。開いていないフォルダの変化は捨てる。
    ''' </summary>
    Private Sub SidebarRefreshTimer_Tick(sender As Object, e As EventArgs) Handles SidebarRefreshTimer.Tick
        SidebarRefreshTimer.Stop()
        SyncLock _treeChangeLock
            _treeRefreshWaiting.UnionWith(_treeChanges)
            _treeChanges.Clear()
            _treeChangesPosted = False
        End SyncLock
        If IsDisposed OrElse _treeRefreshWaiting.Count = 0 Then Return
        ' 同じフォルダを、ピンの下とドライブの下の両方で開いていることがある（どちらも読み直す。M4-257）
        Dim open As New Dictionary(Of String, List(Of TreeNode))(StringComparer.OrdinalIgnoreCase)
        For Each node As TreeNode In OpenSidebarFolders()
            Dim path As String = TreeFolderPath(node)
            If path Is Nothing OrElse IsUnderLink(node) Then Continue For
            Dim nodes As List(Of TreeNode) = Nothing
            If Not open.TryGetValue(path, nodes) Then
                nodes = New List(Of TreeNode)()
                open.Add(path, nodes)
            End If
            nodes.Add(node)
        Next
        Dim now As DateTime = DateTime.UtcNow
        For Each expired As String In _treeRefreshTimes.Where(Function(pair) now - pair.Value >= TreeWatchRefreshInterval OrElse pair.Value > now).Select(Function(pair) pair.Key).ToList()
            _treeRefreshTimes.Remove(expired)
        Next
        For Each folder As String In _treeRefreshWaiting.ToList()
            Dim nodes As List(Of TreeNode) = Nothing
            If Not open.TryGetValue(folder, nodes) Then
                ' 開いていない（直下の変化は拾わない）
                _treeRefreshWaiting.Remove(folder)
            ElseIf Not _treeRefreshTimes.ContainsKey(folder) Then
                _treeRefreshWaiting.Remove(folder)
                _treeRefreshTimes.Add(folder, now)
                For Each node As TreeNode In nodes
                    LoadSidebarFolder(node, SidebarFolderOf(node), SidebarFolderReadMode.Watch)
                Next
            End If
        Next
        ' 1 秒以内に読み直したフォルダの変化は、間を置いてから読み直す
        If _treeRefreshWaiting.Count > 0 Then SidebarRefreshTimer.Start()
    End Sub

    ''' <summary>
    ''' 見張りが続けられなくなった（スレッドプール）。知らせがあふれたなら、そのドライブで開いているフォルダをすべて読み直す。見張りが止まった（ドライブが外れた
    ''' など）なら、見張りを外して読み直す（ドライブを並べ直すまで張らない）。
    ''' </summary>
    Private Sub TreeWatcher_Error(root As String, sender As Object, e As IO.ErrorEventArgs)
        Dim exception As Exception = e.GetException()
        Dim overflow As Boolean = TypeOf exception Is IO.InternalBufferOverflowException
        AppServices.Log.Write(LogLevel.Warning, "サイドバーのツリーの変更の監視でエラー: " & root, exception)
        PostToUi(
            Sub()
                Dim watcher As IO.FileSystemWatcher = Nothing
                If IsDisposed OrElse Not _treeWatchers.TryGetValue(root, watcher) OrElse watcher IsNot sender Then Return
                If Not overflow Then
                    watcher.Dispose()
                    _treeWatchers.Remove(root)
                    _treeUnwatchedRoots.Add(root)
                End If
                RefreshOpenSidebarFolders(root)
            End Sub)
    End Sub

    ' ---- 表示中のフォルダまで開く（02 §4.1。M4-161a。07 §1 の 409） ----

    ''' <summary>表示中のフォルダまで開くのを始めた回数（続けて移ったら、前の開き方をやめる）。</summary>
    Private _treeRevealVersion As Integer

    ''' <summary>
    ''' ツリーを表示中のフォルダまで開いてよいか（サイドバーを出していて、利用者がツリーを操作しておらず〔サイドバーにフォーカスがない〕、ツリーで名前を変えて
    ''' いない）。
    ''' </summary>
    Private Function CanRevealInSidebarTree() As Boolean
        Return Not IsDisposed AndAlso _drivesNode IsNot Nothing AndAlso SidebarTree.IsHandleCreated AndAlso SidebarVisible AndAlso Not SidebarTree.ContainsFocus AndAlso
               _treeRenameParent Is Nothing AndAlso Not IsTreeRenaming()
    End Function

    ''' <summary>表示中のフォルダまで開いている途中なら、やめる（ほかへ移り始めた）。</summary>
    Private Sub CancelSidebarReveal()
        _treeRevealVersion += 1
    End Sub

    ''' <summary>
    ''' 表示したフォルダ path まで、ドライブ／ネットワークの節のツリーを開き、その項目を選ぶ（設定で ON のとき。選んでもそこへは移らず、利用にも数えない）。節を
    ''' 畳んでいれば開く。途中のフォルダは開いたときと同じく関所を通して UI スレッドの外で読み、読めない・その名前がない（隠しフォルダを出していないなど）・時間内に
    ''' 読めなければそこで止める。止まったときと、節に出ていない場所（索引のルートにしていない共有など）では、ツリーの選択を外す（前のフォルダの項目を選んだまま
    ''' にしない。M4-219）。ドライブの一覧なら、節の見出しを選ぶ（02 §5.7。M4-272）。
    ''' </summary>
    Private Async Sub RevealInSidebarTree(path As String)
        CancelSidebarReveal()
        Dim version As Integer = _treeRevealVersion
        Try
            If Not AppServices.Settings.Explorer.ExpandTreeToCurrentFolder OrElse Not CanRevealInSidebarTree() Then Return
            If DriveListLocation.IsPath(path) Then
                SidebarTree.SelectedNode = _drivesNode
                _drivesNode.EnsureVisible()
                Return
            End If
            Dim target As String = FolderPath.Normalize(path)
            If target Is Nothing Then Return
            Dim node As TreeNode = Await ExpandSidebarTreeToAsync(target, version)
            ' ほかへ移った・利用者がツリーを操作し始めたら、選択に触らない
            If version <> _treeRevealVersion OrElse Not CanRevealInSidebarTree() Then Return
            SidebarTree.SelectedNode = node
            If node IsNot Nothing Then node.EnsureVisible()
        Catch ex As Exception
            ' 想定外（読めないのは LoadSidebarFolder が扱う）。開くのは飾りなので、記録して続ける（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "サイドバーのツリーを表示中のフォルダまで開けなかった: " & path, ex)
        End Try
    End Sub

    ''' <summary>
    ''' ドライブ／ネットワークの節のツリーを target（正規化したパス）まで開き、その項目を返す（<see cref="RevealInSidebarTree"/>）。節の項目を上から順に探すので、
    ''' デスクトップ・ダウンロードそのものかその下なら、ドライブではなくその項目の下で開く（M4-259）。節に出ていない・途中で止まった・ほかへ移ったなら Nothing。
    ''' </summary>
    Private Async Function ExpandSidebarTreeToAsync(target As String, version As Integer) As Task(Of TreeNode)
        Dim node As TreeNode = Nothing
        For Each root As TreeNode In _drivesNode.Nodes
            Dim rootPath As String = DriveTreePath(root)
            If rootPath IsNot Nothing AndAlso FolderPath.IsSameOrUnder(target, rootPath) Then
                node = root
                Exit For
            End If
        Next
        If node Is Nothing Then Return Nothing
        If Not _drivesNode.IsExpanded Then _drivesNode.Expand()
        Do
            Dim nodePath As String = DriveTreePath(node)
            If nodePath Is Nothing Then Return Nothing
            If String.Equals(nodePath, target, StringComparison.OrdinalIgnoreCase) Then Return node
            ' 次に開く子の名前（GetChildToward は名前を返す。パスではないので GetName に渡さない。M4-216）
            Dim name As String = FolderPath.GetChildToward(nodePath, target)
            If name Is Nothing Then Return Nothing
            ' 開く（畳んでいれば、開いたときと同じく読む）。読んでいる途中なら、読み終えるまで待つ
            Dim opened As Boolean = Not node.IsExpanded
            If opened Then
                ' 開閉の印のない項目（読んだときにサブフォルダがなかった）は Expand しても開かない。作ったばかりの子へ移ったのかもしれないので、仮の行を
                ' 置いて開き、読ませる（閉じたフォルダの中の変化は見張らないので、印は付かない。M4-220）
                SetFolderExpandable(node, expandable:=True)
                node.Expand()
            End If
            If Not Await WaitSidebarFolderRead(node, version) Then Return Nothing
            Dim child As TreeNode = FindSidebarChild(node, name)
            If child Is Nothing AndAlso Not opened Then
                ' 前から開いていた（並びが古いかもしれない。作ったばかりのフォルダなど）。1 回だけ読み直して探す
                RefreshOpenSidebarFolder(node)
                If Not Await WaitSidebarFolderRead(node, version) Then Return Nothing
                child = FindSidebarChild(node, name)
            End If
            If child Is Nothing Then Return Nothing
            node = child
        Loop
    End Function

    ''' <summary>
    ''' node を読んでいれば、読み終えるまで待つ（読んでいる間に頼まれた読み直しが続けて始まったら、それも待つ。変化が続くフォルダで待ち続けないよう、3 回まで）。
    ''' 待った後も続けてよいか（ほかへ移っていない・項目がツリーにあって開いている・ツリーを開いてよい）を返す。
    ''' </summary>
    Private Async Function WaitSidebarFolderRead(node As TreeNode, version As Integer) As Task(Of Boolean)
        Dim reading As TaskCompletionSource(Of Boolean) = Nothing
        Dim waits As Integer = 0
        While waits < 3 AndAlso _loadingFolderNodes.TryGetValue(node, reading)
            Await reading.Task
            waits += 1
            If version <> _treeRevealVersion Then Return False
        End While
        Return version = _treeRevealVersion AndAlso node.TreeView IsNot Nothing AndAlso node.IsExpanded AndAlso CanRevealInSidebarTree()
    End Function

    ''' <summary>node の下の、名前が name のフォルダの項目（大文字小文字は区別しない。なければ Nothing）。</summary>
    Private Shared Function FindSidebarChild(node As TreeNode, name As String) As TreeNode
        For Each child As TreeNode In node.Nodes
            If TypeOf child.Tag Is String AndAlso String.Equals(child.Text, name, StringComparison.OrdinalIgnoreCase) Then Return child
        Next
        Return Nothing
    End Function

    ''' <summary>ドライブを並べ直した。見張らないとしたドライブも確かめ直し、見張りを合わせる。</summary>
    Private Sub ResetTreeWatchers()
        _treeUnwatchedRoots.Clear()
        UpdateTreeWatchers()
    End Sub

    ''' <summary>見張りをすべて外す（ウィンドウを閉じたとき）。</summary>
    Private Sub StopTreeWatchers()
        _treeWatchersClosed = True
        SidebarRefreshTimer.Stop()
        For Each watcher As IO.FileSystemWatcher In _treeWatchers.Values
            watcher.Dispose()
        Next
        _treeWatchers.Clear()
    End Sub

End Class
