Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

' ビューワのファイルパネル（02 §7.2。M2-43）と、フォルダを開く（02 §7.3。M4-101）。文書のフォルダの Markdown とサブフォルダの節の読み込み、文書への合わせ、
' 選んだ・Enter で開く動き。初期化子のあるフィールド（_enumerator・_panelBrowse・_folderOpenedShown）は、初期化の順を変えないよう ViewerForm.vb に置く。
Partial Class ViewerForm

    ' ---- ファイルパネル（02 §7.2。M2-43） ----

    ''' <summary>ファイルパネルの節に付ける情報。</summary>
    Private NotInheritable Class PanelNode
        Public Sub New(path As String, kind As PanelNodeKind)
            Me.Path = path
            Me.Kind = kind
        End Sub
        Public ReadOnly Property Path As String
        Public ReadOnly Property Kind As PanelNodeKind
        ''' <summary>ファイルの大きさ（バイト。開く前の大きさの確かめに使う。M3-00e）。</summary>
        Public Property Size As Long
        ''' <summary>クラウドのみのファイル（パネルを出したときの属性。キーで選んだだけでは開かない。M4-100）。</summary>
        Public Property IsCloudOnly As Boolean
        ''' <summary>中身を読み込んだ・読み込んでいる（フォルダ）。</summary>
        Public Property Loaded As Boolean
        Public Property Loading As Boolean
        ''' <summary>zip の中のフォルダ（zip の根を含む）なら、その場所（中身は zip の目録から作る。02 §5.6。M4-108a）。</summary>
        Public Property Archive As ArchivePath
    End Class

    Private Enum PanelNodeKind
        ''' <summary>上のフォルダへ（押すと、パネルをそのフォルダで出し直す）。</summary>
        Up
        Folder
        File
        ''' <summary>読み込み中・読めなかったことを出す行。</summary>
        Placeholder
    End Enum

    ''' <summary>ファイルパネルが出しているフォルダ（いちばん上の節）。</summary>
    Private _panelFolder As String

    ''' <summary>ファイルパネルの根が zip（zip の中の文書を出している）なら、その根の場所（そうでなければ Nothing。M4-108a）。</summary>
    Private _panelArchive As ArchivePath

    ''' <summary>ファイルパネルを出し直した回数（古い読み込みの結果は出さない）。</summary>
    Private _panelVersion As Integer

    ''' <summary>索引の読み込みを待っているか（読み込み終えたら、サブフォルダを絞り直す）。</summary>
    Private _panelWaitingForIndex As Boolean

    ''' <summary>
    ''' 文書を出した後に、ファイルパネルをその文書に合わせる（本文の表示を待たせないように、本文を出した後に読む）。文書のフォルダがツリーの根の配下なら、
    ''' 根は替えず、その文書までのフォルダを開いて選ぶ。根の外なら、その文書のフォルダを根にする（02 §7.2、M4-10）。
    ''' </summary>
    Private Sub ShowFilePanelFor(documentPath As String, archive As ArchivePath)
        Dim folder As String = FolderPath.GetParent(documentPath)
        If folder Is Nothing Then Return
        Dim reloaded As Boolean = String.Equals(documentPath, _panelDocument, StringComparison.OrdinalIgnoreCase)
        _panelDocument = documentPath
        ' フォルダを開いてから別の文書を表示し始めていない（前の文書の出し直し〔自動リロード・F5・編集モードの出入り〕・フォルダを開く前に読み始めた文書を
        ' 読み終えた）: パネルは開いたフォルダのままにする（根を替えず、選択も動かさない。前の文書を出したまま根だけを替えた・遅い場所で読んでいる間に
        ' フォルダを開いたときに、開いたフォルダのツリーと選んだ文書を戻さない。02 §7.2・§7.3。M4-101）
        If FolderViewActive Then Return
        ' zip の中の文書: 根は zip（その上へは移れない）。根がその zip でなければ、zip を根にする（02 §5.6。M4-108a）。根がその zip なら、ほかの文書と同じく
        ' 根を替えずに文書まで開いて選ぶ
        If archive IsNot Nothing AndAlso (_panelArchive Is Nothing OrElse Not SameFolder(_panelFolder, archive.ZipPath)) Then
            ShowFilePanelFolder(archive.ZipPath, ArchivePath.Create(archive.ZipPath, ""))
            Return
        End If
        If FilePanelRoot.Contains(_panelFolder, folder) Then
            If reloaded Then
                ' 同じ文書の出し直し（自動リロードなど）: 選ぶだけにする（利用者が閉じたフォルダを開き直さない）
                SelectPanelDocument()
                Return
            End If
            _revealPending = True
            RevealPanelDocument()
            Return
        End If
        ShowFilePanelFolder(folder)
    End Sub

    ''' <summary>ファイルパネルを最後に合わせた文書（同じ文書の出し直しかを見分ける。M4-10）。</summary>
    Private _panelDocument As String

    ''' <summary>
    ''' 今の文書まで開いて選ぶ途中か（文書を表示したとき・根を替えたときだけ。利用者がフォルダを開いて読み込んだときは、選びを動かさない。M4-10）。
    ''' </summary>
    Private _revealPending As Boolean

    ''' <summary>
    ''' 今の文書までのフォルダを、根から順に開いて、文書を選ぶ（M4-10）。まだ読んでいないフォルダは開いて読み始め、読み終えたら（LoadPanelFolder から）
    ''' 続きを開く。途中のフォルダがツリーにない（Markdown を含まないとして絞られた・読めなかった）ときは、その文書のフォルダを根にする。
    ''' </summary>
    Private Sub RevealPanelDocument()
        Dim path As String = _history.Current
        If path Is Nothing OrElse _panelFolder Is Nothing Then
            _revealPending = False
            Return
        End If
        Dim folder As String = FolderPath.GetParent(path)
        Dim chain As List(Of String) = FilePanelRoot.FoldersBetween(_panelFolder, folder)
        Dim node As TreeNode = If(chain Is Nothing, Nothing, FindPanelFolder(FileTree.Nodes, _panelFolder))
        If node Is Nothing Then
            _revealPending = False
            Return
        End If
        For Each target As String In chain
            Dim info As PanelNode = DirectCast(node.Tag, PanelNode)
            ' まだ読んでいなければ開いて読む（読み終えたら、ここに戻って続きを開く）
            If Not info.Loaded Then
                ContinueRevealAfterLoad(node, info)
                Return
            End If
            If Not node.IsExpanded Then node.Expand()
            Dim child As TreeNode = FindPanelFolder(node.Nodes, target)
            If child Is Nothing Then
                ' ツリーにない（絞られた・読めなかった）。文書のフォルダを根にする（根が zip なら、zip の中のフォルダは根にしない。M4-108a）
                If _panelArchive IsNot Nothing Then
                    _revealPending = False
                    Return
                End If
                ShowFilePanelFolder(folder)
                Return
            End If
            node = child
        Next
        Dim last As PanelNode = DirectCast(node.Tag, PanelNode)
        If Not last.Loaded Then
            ContinueRevealAfterLoad(node, last)
            Return
        End If
        If Not node.IsExpanded Then node.Expand()
        _revealPending = False
        SelectPanelDocument()
    End Sub

    ''' <summary>
    ''' まだ読んでいないフォルダの節を開いて読む（読み終えたら LoadPanelFolder から続きを開く）。読んでいる途中なら待つ。開いているのに読めていない
    ''' （読めなかった）なら、開いても読み直さないので、文書まで開くのをやめる（M4-10）。
    ''' </summary>
    Private Sub ContinueRevealAfterLoad(node As TreeNode, info As PanelNode)
        If info.Loading Then Return
        If node.IsExpanded Then
            _revealPending = False
        Else
            node.Expand()
        End If
    End Sub

    ''' <summary>nodes の中の、path のフォルダの節（なければ Nothing）。</summary>
    Private Shared Function FindPanelFolder(nodes As TreeNodeCollection, path As String) As TreeNode
        Dim target As String = FolderPath.Normalize(path)
        For Each node As TreeNode In nodes
            Dim info As PanelNode = TryCast(node.Tag, PanelNode)
            If info IsNot Nothing AndAlso info.Kind = PanelNodeKind.Folder AndAlso String.Equals(FolderPath.Normalize(info.Path), target, StringComparison.OrdinalIgnoreCase) Then
                Return node
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>
    ''' ファイルパネルを folder で出し直す（いちばん上に「上のフォルダ」、その下に folder の節を開いて出す）。archive は、folder が zip（zip の中の文書の根）
    ''' のときの zip の根の場所（「上のフォルダ」は出さない。02 §5.6。M4-108a）。
    ''' </summary>
    Private Sub ShowFilePanelFolder(folder As String, Optional archive As ArchivePath = Nothing)
        ' フォルダを開いて最初の文書を決める前・選ぶだけにした後に、ほかの根へ替えた（上のフォルダなど）なら、もう決めない・選び直さない（同じ根の
        ' 作り直しなら続ける。02 §7.3。M4-101）
        If _folderStart IsNot Nothing AndAlso Not SameFolder(folder, _folderStart) Then _folderStart = Nothing
        If Not SameFolder(folder, _panelFolder) Then _folderPick = Nothing
        _panelFolder = folder
        _panelArchive = archive
        ' 根を替えたら（索引を読み込み終えて絞り直したときも）、今の文書が配下にあれば、そこまで開いて選ぶ（M4-10。利用者が選択を動かしていても、
        ' ツリーを作り直すので選ぶ。M4-100）。フォルダを開いてから別の文書を表示し始めていなければ、前の文書へは合わせない（開いたフォルダの根を替えず、
        ' 選んだ文書を動かさない。02 §7.3。M4-101）
        _revealPending = Not FolderViewActive
        _panelSyncedMoves = _panelUserMoves
        _panelVersion += 1
        ' 項目を作り直す前に、ヒントを消す（M4-232a）
        _fileTips?.Hide()
        FileTree.BeginUpdate()
        Try
            FileTree.Nodes.Clear()
            Dim parent As String = If(archive Is Nothing, FolderPath.GetParent(folder), Nothing)
            If parent IsNot Nothing Then
                FileTree.Nodes.Add(New TreeNode("..（上のフォルダ）") With {.Tag = New PanelNode(parent, PanelNodeKind.Up), .ToolTipText = parent})
            End If
            Dim root As TreeNode = NewFolderNode(folder, If(FolderPath.GetName(folder), folder), archive)
            FileTree.Nodes.Add(root)
            root.Expand()
        Finally
            FileTree.EndUpdate()
        End Try
    End Sub

    ''' <summary>フォルダの節（中身は開いたときに読む。それまでは「読み込み中…」の行を置いて、開けるようにする）。</summary>
    Private Shared Function NewFolderNode(path As String, text As String, Optional archive As ArchivePath = Nothing) As TreeNode
        Dim node As New TreeNode(text) With {.Tag = New PanelNode(path, PanelNodeKind.Folder) With {.Archive = archive}, .ToolTipText = path}
        node.Nodes.Add(NewPlaceholder("読み込み中…"))
        Return node
    End Function

    Private Shared Function NewPlaceholder(text As String) As TreeNode
        Return New TreeNode(text) With {.Tag = New PanelNode(Nothing, PanelNodeKind.Placeholder), .ForeColor = SystemColors.GrayText}
    End Function

    Private Sub FileTree_BeforeExpand(sender As Object, e As TreeViewCancelEventArgs) Handles FileTree.BeforeExpand
        Dim info As PanelNode = TryCast(e.Node.Tag, PanelNode)
        If info IsNot Nothing AndAlso info.Kind = PanelNodeKind.Folder AndAlso Not info.Loaded Then LoadPanelFolder(e.Node)
    End Sub

    ''' <summary>
    ''' フォルダの節の中身を読む（02 §7.2。場所ごとの関所を通して、UI スレッドの外で）。サブフォルダは、索引を読み込み済みで、フォルダが索引の対象のときだけ、
    ''' 配下に Markdown があるものに絞る（それ以外はすべて出す）。Markdown のファイルを出す。読めなかったときは、その旨の行を出す（もう一度開くと読み直す）。
    ''' </summary>
    Private Async Sub LoadPanelFolder(node As TreeNode)
        Dim info As PanelNode = DirectCast(node.Tag, PanelNode)
        If info.Loading Then Return
        info.Loading = True
        Dim version As Integer = _panelVersion
        Dim folder As String = info.Path
        Dim archive As ArchivePath = info.Archive
        Try
            Dim extensions As List(Of String) = AppServices.Settings.General.MarkdownExtensions
            Dim items As List(Of FilePanelItem)
            ' zip がクラウドのみ（zip の中のフォルダ。その中の文書は、キーで選んだだけでは開かない。02 §5.6）
            Dim zipCloudOnly As Boolean = False
            If archive IsNot Nothing Then
                ' zip の中: 目録から、Markdown と、Markdown を含むフォルダを出す（02 §5.6。M4-108a）。目録を初めて読むときは大きい zip・NAS で時間が
                ' かかるので、エクスプローラの zip の中の一覧と同じく、関所の長い順番で読む
                Dim reader As New FileAttributesReader()
                Dim listed As GateResult(Of Tuple(Of List(Of FilePanelItem), Boolean)) =
                    Await AppServices.PreviewReads.RunLongAsync(archive.ZipPath, Function() ListArchivePanel(archive, reader, extensions), ReadGate.LongReadTimeout)
                If IsDisposed OrElse version <> _panelVersion Then Return
                If listed.Outcome <> GateOutcome.Completed Then
                    ShowPanelPlaceholder(node, "（この場所が応答しません）")
                    Return
                End If
                If listed.Value Is Nothing Then
                    ShowPanelPlaceholder(node, ArchiveDocument.PanelCloudOnlyText)
                    Return
                End If
                items = listed.Value.Item1
                zipCloudOnly = listed.Value.Item2
            Else
                Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
                Dim enumerator As IDirectoryEnumerator = _enumerator
                Dim result As GateResult(Of FolderContents) =
                    Await AppServices.PreviewReads.RunAsync(folder, Function() FolderContents.Load(enumerator, folder, showHidden, Threading.CancellationToken.None))
                If IsDisposed OrElse version <> _panelVersion Then Return
                If result.Outcome <> GateOutcome.Completed Then
                    ShowPanelPlaceholder(node, "（この場所が応答しません）")
                    PanelRootFailed(node)
                    Return
                End If
                ' 索引を読み込む前なら、読み込み終えたときに絞り直す
                Dim service As IndexService = AppServices.Index
                If service IsNot Nothing AndAlso service.Store Is Nothing Then _panelWaitingForIndex = True
                Dim filter As HashSet(Of String) = Await Task.Run(Function() MarkdownFoldersFor(folder, extensions))
                If IsDisposed OrElse version <> _panelVersion Then Return
                items = FilePanelListing.Build(result.Value.Entries, extensions, filter)
            End If
            FileTree.BeginUpdate()
            Try
                node.Nodes.Clear()
                ' 1 フォルダの件数を切る（先頭 5,000 件と「ほか n 件」の行。M4-328）
                Dim omitted As Integer
                Dim shown As IReadOnlyList(Of FilePanelItem) = OutlineLimits.LimitPanelItems(items, omitted)
                For Each item As FilePanelItem In shown
                    Dim path As String = IO.Path.Combine(folder, item.Name)
                    If item.IsFolder Then
                        node.Nodes.Add(NewFolderNode(path, item.Name, If(archive Is Nothing, Nothing, archive.Child(item.Name))))
                    Else
                        node.Nodes.Add(New TreeNode(item.Name) With {.Tag = New PanelNode(path, PanelNodeKind.File) With {.Size = item.Size, .IsCloudOnly = item.IsCloudOnly OrElse zipCloudOnly}, .ToolTipText = path})
                    End If
                Next
                If omitted > 0 Then node.Nodes.Add(NewPlaceholder(OutlineLimits.PanelOmittedText(omitted)))
                If items.Count = 0 Then node.Nodes.Add(NewPlaceholder("（Markdown はありません）"))
            Finally
                FileTree.EndUpdate()
            End Try
            info.Loaded = True
            ' 文書を表示したとき・根を替えたときは、今の文書まで開いて選ぶ（続きのフォルダも開く）。利用者が開いたフォルダなら、選びは動かさない（M4-10）
            If _revealPending Then RevealPanelDocument()
            ' 根を読み終えた: フォルダを開いたなら、最初に出す文書を決める・選んだ文書を選び直す（02 §7.3。M4-101）
            If node.Parent Is Nothing Then AfterPanelRootLoaded(node, items)
        Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is IO.InvalidDataException
            ' 見つからない・アクセス拒否・切断・zip として読めないなど（想定内）
            AppServices.Log.Write(LogLevel.Info, "ビューワのファイルパネルで読めなかった: " & folder & "（" & ex.GetType().Name & "）")
            If Not IsDisposed AndAlso version = _panelVersion Then
                ShowPanelPlaceholder(node, "（開けません）")
                PanelRootFailed(node)
            End If
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワのファイルパネルを出せなかった: " & folder, ex)
            If Not IsDisposed AndAlso version = _panelVersion Then
                ShowPanelPlaceholder(node, "（開けません）")
                PanelRootFailed(node)
            End If
        Finally
            info.Loading = False
        End Try
    End Sub

    ''' <summary>
    ''' zip の中のフォルダ location の、ファイルパネルに出すもの（関所の中で呼ぶ。02 §5.6。M4-108a）: Markdown と、配下に Markdown があるフォルダ、zip が
    ''' クラウドのみか。目録は、覚えたときと zip が同じなら覚えたものを使う。クラウドのみの zip は、目録を覚えていなければ読まずに Nothing（読むと
    ''' ダウンロードされる。04 §9）。
    ''' </summary>
    Private Shared Function ListArchivePanel(location As ArchivePath, reader As IFileEntryReader, extensions As List(Of String)) As Tuple(Of List(Of FilePanelItem), Boolean)
        Dim zip As FileEntry = reader.GetEntry(location.ZipPath)
        If zip.IsCloudOnly AndAlso AppServices.ZipCatalogs.TryGet(location.ZipPath, zip.Size, zip.LastWriteTimeUtc) Is Nothing Then Return Nothing
        Dim listing As ZipFolderListing = New ZipBrowser(AppServices.ZipCatalogs, reader).List(location, Sub() Throw New IO.IOException("zip がクラウドにだけあるので、ファイルパネルでは読みません"))
        Dim items As List(Of FilePanelItem) = FilePanelListing.Build(listing.Contents.Entries, extensions, listing.Catalog.ChildFoldersContaining(location, extensions))
        Return Tuple.Create(items, zip.IsCloudOnly)
    End Function

    ''' <summary>読めなかったことを出す（まだ読み込んでいないことにして、もう一度開くと読み直す）。文書まで開く途中なら、やめる（M4-10）。</summary>
    Private Sub ShowPanelPlaceholder(node As TreeNode, text As String)
        _revealPending = False
        node.Nodes.Clear()
        node.Nodes.Add(NewPlaceholder(text))
    End Sub

    ''' <summary>
    ''' 索引で絞り込めるなら、folder の直下のフォルダのうち、配下に Markdown があるものの名前。絞り込めない（索引を読み込む前・索引の対象外・まだ索引にない）
    ''' なら Nothing（すべてのサブフォルダを出す）。UI スレッドの外で呼ぶ（索引の読み取りのロックを取る）。
    ''' </summary>
    Private Shared Function MarkdownFoldersFor(folder As String, extensions As IEnumerable(Of String)) As HashSet(Of String)
        Dim service As IndexService = AppServices.Index
        Dim store As IndexStore = If(service Is Nothing, Nothing, service.Store)
        If store Is Nothing Then Return Nothing
        Try
            Return store.Read(
                Function(index As NameIndex)
                    If service.GetScopeCoverage(index, folder) <> ScopeCoverage.Indexed Then Return Nothing
                    Dim row As Integer = index.FindPath(folder)
                    If row < 0 Then Return Nothing
                    Return index.ChildFoldersContaining(row, extensions)
                End Function)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' 索引が壊れている・終了中（絞らずに、すべて出す）
            Return Nothing
        End Try
    End Function

    ''' <summary>索引を読み込み終えた（索引の作業のスレッドから）。待っていたなら、ファイルパネルを出し直して、サブフォルダを絞る。</summary>
    Private Sub IndexService_Loaded(sender As Object, e As EventArgs)
        If Not _panelWaitingForIndex Then Return
        PostToUi(
            Sub()
                If IsDisposed OrElse Not _panelWaitingForIndex OrElse _panelFolder Is Nothing Then Return
                _panelWaitingForIndex = False
                ShowFilePanelFolder(_panelFolder, _panelArchive)
            End Sub)
    End Sub

    ''' <summary>
    ''' ファイルパネルで、今の文書の節を選ぶ（読み込んだ節の中にあれば）。別の文書を表示し始めた・根を替えた後に、利用者が選択を動かしていれば（キー・
    ''' クリック）、選び直さない（前に開いた文書を読み終えた・自動リロード・F5・編集モードの出入りで、↑↓ で動かした選択を引き戻さない。02 §7.2。M4-100）。
    ''' </summary>
    Private Sub SelectPanelDocument()
        If _panelUserMoves <> _panelSyncedMoves Then Return
        Dim path As String = _history.Current
        If path Is Nothing Then Return
        Dim node As TreeNode = FindPanelNode(FileTree.Nodes, path)
        If node IsNot Nothing AndAlso FileTree.SelectedNode IsNot node Then FileTree.SelectedNode = node
    End Sub

    Private Shared Function FindPanelNode(nodes As TreeNodeCollection, path As String) As TreeNode
        For Each node As TreeNode In nodes
            Dim info As PanelNode = TryCast(node.Tag, PanelNode)
            If info Is Nothing Then Continue For
            If info.Kind = PanelNodeKind.File AndAlso String.Equals(info.Path, path, StringComparison.OrdinalIgnoreCase) Then Return node
            If info.Kind = PanelNodeKind.Folder AndAlso info.Loaded Then
                Dim found As TreeNode = FindPanelNode(node.Nodes, path)
                If found IsNot Nothing Then Return found
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>ファイルパネルの節をクリックした（＋・－の所は除く）。Markdown はこのビューワで開き、「上のフォルダ」はパネルをそのフォルダで出し直す。</summary>
    Private Sub FileTree_NodeMouseClick(sender As Object, e As TreeNodeMouseClickEventArgs) Handles FileTree.NodeMouseClick
        If e.Button <> MouseButtons.Left Then Return
        If FileTree.HitTest(e.Location).Location = TreeViewHitTestLocations.PlusMinus Then Return
        ' 文字の右（と左の空き）のクリックでも、その行を選ぶ（サイドバーと同じ。TreeView は文字・アイコンのクリックでしか選択を動かさない。03 §4。M4-79）
        If FileTree.SelectedNode IsNot e.Node Then
            FileTree.SelectedNode = e.Node
            _panelUserMoves += 1
        End If
        ActivatePanelNode(e.Node)
    End Sub

    Private Sub FileTree_KeyDown(sender As Object, e As KeyEventArgs) Handles FileTree.KeyDown
        If e.KeyCode <> Keys.Enter OrElse FileTree.SelectedNode Is Nothing Then Return
        e.Handled = True
        e.SuppressKeyPress = True
        ActivatePanelNode(FileTree.SelectedNode)
    End Sub

    ''' <summary>ファイルパネルの選択を、利用者が動かした回数（キー・クリック。M4-100）。</summary>
    Private _panelUserMoves As Integer

    ''' <summary>
    ''' パネルの選択を表示中の文書に合わせることにしたときの <see cref="_panelUserMoves"/>（別の文書を表示し始めた・根を替えたときに写す）。違えば、その後に
    ''' 利用者が選択を動かしたので、文書の読み込み・出し直しで選択を戻さない（M4-100）。
    ''' </summary>
    Private _panelSyncedMoves As Integer

    ''' <summary>別の文書を表示し始めた回数（キーで選んで開いた文書を、3 秒表示してから利用として数えるのに使う。M4-100）。</summary>
    Private _documentShownVersion As Integer

    ''' <summary>キーで選んだだけでは開かない文書の知らせ（02 §7.2。M4-100）。</summary>
    Private Const PanelLargeText As String = "大きい文書（10MB を超える）は、選んだだけでは開きません。Enter で開きます"
    Private Const PanelCloudText As String = "クラウドのみの文書は、選んだだけでは開きません。Enter で開きます（ダウンロードします）"
    Private Const PanelEditingText As String = "編集モードの間は、選んだだけでは開きません。Enter で開きます（編集モードを終えます）"

    ''' <summary>
    ''' ファイルパネルの選択が替わった。利用者が動かしたら数え（キー・クリック）、キー（↑↓・Home／End・PageUp／PageDown など）で選んだ Markdown は、
    ''' 少し待ってから開く（M4-100）。
    ''' </summary>
    Private Sub FileTree_AfterSelect(sender As Object, e As TreeViewEventArgs) Handles FileTree.AfterSelect
        If e.Action = TreeViewAction.ByKeyboard OrElse e.Action = TreeViewAction.ByMouse Then _panelUserMoves += 1
        If e.Action = TreeViewAction.ByKeyboard Then BrowsePanelNode(e.Node)
    End Sub

    ''' <summary>
    ''' キーで選んだ Markdown を、待ち（150ms）の後に、このビューワで開く（02 §7.2。2026-12-09 のユーザーの要望。M4-100）。待つ間に次のキーで移った・別の
    ''' 文書を表示し始めたら開かない。クリックと同じく履歴に積む。利用としては、3 秒表示してから数える（通り道の文書を数えない。02 §4.3）。フォーカスは
    ''' パネルに残す。フォルダ・上のフォルダは何もしない。編集モードの間・10MB を超える文書・クラウドのみの文書は、開かずに、Enter で開けることを知らせる
    ''' （開く直前に判定する）。
    ''' </summary>
    Private Async Sub BrowsePanelNode(node As TreeNode)
        Try
            ClearPanelNotice()
            Dim info As PanelNode = If(node Is Nothing, Nothing, TryCast(node.Tag, PanelNode))
            If info Is Nothing OrElse info.Kind <> PanelNodeKind.File Then
                ' 前に選んだ文書の待ちも取り消す
                _panelBrowse.Cancel()
                Return
            End If
            If Not Await _panelBrowse.WaitAsync() Then Return
            ' 待つ間に、閉じた・ツリーを作り直した・選択が替わった
            If IsDisposed OrElse FileTree.SelectedNode IsNot node Then Return
            If String.Equals(info.Path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
            If _edit IsNot Nothing Then
                MessageLabel.PlainText = PanelEditingText
                Return
            End If
            If ViewerDocument.NeedsConfirmation(info.Size) Then
                MessageLabel.PlainText = PanelLargeText
                Return
            End If
            ' 選んで通っただけでダウンロードさせない（04 §9。属性はパネルを出したときのもの）
            If info.IsCloudOnly Then
                MessageLabel.PlainText = PanelCloudText
                Return
            End If
            OpenDocument(info.Path)
            RecordUsageAfterDwell(info.Path)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワのファイルパネルで、キーで選んだ文書を開けなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' キーで選んで開いた文書を、別の文書を表示し始めるまでに 3 秒（<see cref="Core.QuickAccess.UsagePolicy.DwellTime"/>）表示し続けたら、利用として数える
    ''' （一覧からたどったフォルダと同じ。ウィンドウを閉じたら数えない。02 §4.3。M4-100）。
    ''' </summary>
    Private Async Sub RecordUsageAfterDwell(path As String)
        Try
            Dim version As Integer = _documentShownVersion
            Await Task.Delay(Core.QuickAccess.UsagePolicy.DwellTime)
            If IsDisposed OrElse version <> _documentShownVersion OrElse Not String.Equals(path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
            AppServices.RecordUsage(path, False)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: キーで開いた文書を利用として数えられなかった", ex)
        End Try
    End Sub

    ''' <summary>キーで選んだだけでは開かなかった知らせ・フォルダを開いて出す文書がなかった知らせ（M4-101）を消す（次にパネルで選んだ・開いたとき）。</summary>
    Private Sub ClearPanelNotice()
        Dim text As String = MessageLabel.PlainText
        If text = PanelLargeText OrElse text = PanelCloudText OrElse text = PanelEditingText OrElse text = FolderNoMarkdownStatus OrElse text = FolderUnreadableStatus Then
            MessageLabel.PlainText = ""
        End If
    End Sub

    ''' <summary>
    ''' ファイルパネルの中クリック（TreeView の NodeMouseClick は左・右のクリックでしか起きないので、ボタンを離したときに、その位置の節を見る。M2-50）。
    ''' </summary>
    Private Sub FileTree_MouseUp(sender As Object, e As MouseEventArgs) Handles FileTree.MouseUp
        If e.Button <> MouseButtons.Middle Then Return
        OpenPanelNodeInNewWindow(FileTree.GetNodeAt(e.Location))
    End Sub

    ''' <summary>ファイルパネルの Markdown の中クリックで、新しいビューワで開く（02 §7.3。M2-50）。フォルダ・上のフォルダには何もしない。</summary>
    Private Sub OpenPanelNodeInNewWindow(node As TreeNode)
        Dim info As PanelNode = If(node Is Nothing, Nothing, TryCast(node.Tag, PanelNode))
        If info Is Nothing OrElse info.Kind <> PanelNodeKind.File Then Return
        Dim host As HostForm = My.Application.Host
        If host Is Nothing Then Return
        ' 大きい文書（10MB を超える）は、開く前に確かめる（02 §6.1。ほかの開き方と同じ。M3-00e）
        If Not HostForm.ConfirmLargeDocument(Me, info.Path, info.Size) OrElse IsDisposed Then Return
        host.OpenViewer(info.Path, newWindow:=True)
        AppServices.RecordUsage(info.Path, False)
    End Sub

    Private Sub ActivatePanelNode(node As TreeNode)
        ' クリック・Enter で開くので、キーで選んで待っているものは取り消す（M4-100）
        _panelBrowse.Cancel()
        ClearPanelNotice()
        Dim info As PanelNode = If(node Is Nothing, Nothing, TryCast(node.Tag, PanelNode))
        If info Is Nothing Then Return
        Select Case info.Kind
            Case PanelNodeKind.File
                If String.Equals(info.Path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
                ' 大きい文書（10MB を超える）は、開く前に確かめる（02 §6.1。ほかの開き方と同じ。M3-00e）。開かなくても、パネルの選択はそのままにする
                ' （戻すと、↓ でその先へ進めない。M4-100。07 §1 の 177 を改めた）
                If Not HostForm.ConfirmLargeDocument(Me, info.Path, info.Size) Then Return
                If IsDisposed Then Return
                OpenDocument(info.Path, recordUsage:=True)
            Case PanelNodeKind.Up
                ShowFilePanelFolder(info.Path)
        End Select
    End Sub

    ' ---- フォルダを開く（エクスプローラの右クリックの「ビューワで開く」。02 §7.3。M4-101） ----

    ''' <summary>フォルダを開いて、最初に出す文書をまだ決めていないフォルダ（パネルの根。決めた・やめたら Nothing）。</summary>
    Private _folderStart As String

    ''' <summary>文書を出していない間に、本文に出しているフォルダの知らせ（文書を出したら Nothing）。</summary>
    Private _folderNotice As String

    ''' <summary>フォルダを開いて選んだ最初の文書（選ぶだけにした・出している。同じ根を作り直したときに選び直す。根を替えた・別の文書を表示し始めたら Nothing）。</summary>
    Private _folderPick As String

    ''' <summary>フォルダを開いて出す文書がなかったときの知らせ（本文・ステータスバー。02 §7.3）。</summary>
    Private Const FolderNoMarkdownText As String = "このフォルダの直下には Markdown がありません。"
    Private Const FolderChooseInSubfolderText As String = "ファイルパネルのフォルダから文書を選ぶと、ここに表示します。"
    Private Const FolderNoMarkdownStatus As String = "このフォルダの直下には Markdown がありません"
    Private Const FolderChooseText As String = "ファイルパネルで文書を選ぶと、ここに表示します。"
    Private Const FolderUnreadableText As String = "このフォルダを読めませんでした。F5 で読み直せます。"
    Private Const FolderUnreadableStatus As String = "このフォルダを読めませんでした"

    ''' <summary>フォルダを開いてから、別の文書を表示し始めていない（パネルは開いたフォルダのままにし、前の文書に合わせない。02 §7.3）。</summary>
    Private ReadOnly Property FolderViewActive As Boolean
        Get
            Return _documentShownVersion = _folderOpenedShown
        End Get
    End Property

    ''' <summary>a と b が同じフォルダか（大文字小文字・末尾の区切りは問わない。どちらかが Nothing なら False）。</summary>
    Private Shared Function SameFolder(a As String, b As String) As Boolean
        Dim left As String = FolderPath.Normalize(a)
        Return left IsNot Nothing AndAlso String.Equals(left, FolderPath.Normalize(b), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' フォルダを開く（使い回すビューワで。02 §7.3。M4-101）。編集モードなら、文書を開くときと同じく、未保存の変更を確かめて編集モードを終え（今の文書は
    ''' 閲覧モードで出し直す）、それから開く（02 §7.7）。開いたら、そのフォルダを利用として数える（確かめでやめた・確かめている途中で受けなかったら、
    ''' 数えない。02 §4.3）。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Sub OpenFolder(folder As String)
        If String.IsNullOrEmpty(folder) OrElse IsDisposed Then Return
        If _edit IsNot Nothing Then
            Dim path As String = _editPath
            AfterConfirmingEdits(Sub()
                                     EndEditing()
                                     If path IsNot Nothing AndAlso _viewerReady Then LoadDocument(path, keepScroll:=True)
                                     StartFolder(folder)
                                     AppServices.RecordUsage(folder, True)
                                 End Sub)
            Return
        End If
        StartFolder(folder)
        AppServices.RecordUsage(folder, True)
    End Sub

    ''' <summary>
    ''' ファイルパネルの根を folder にし（今の根の配下でも替える）、根の中身を読み終えたら最初に出す文書を決める（<see cref="AfterPanelRootLoaded"/>）。パネルを
    ''' 隠していたら出してフォーカスを置く（続けて ↑↓ で文書を替えられる。02 §7.2）。集中モードの間は、パネルを出さず、フォーカスも動かさない。
    ''' </summary>
    Private Sub StartFolder(folder As String)
        ' キーで選んで待っているもの・前の知らせはやめる
        _panelBrowse.Cancel()
        ClearPanelNotice()
        _folderStart = folder
        _folderPick = Nothing
        ' ここからは、別の文書を表示し始めるまで、パネルを前の文書に合わせない（根を替えたときの前の文書までの展開もしない）
        _folderOpenedShown = _documentShownVersion
        If Not _focusMode Then SetFilePanelVisible(True)
        ShowFilePanelFolder(folder)
        If Not MainSplit.Panel1Collapsed Then ActiveControl = FileTree
    End Sub

    ''' <summary>
    ''' ファイルパネルの根の中身を読み終えた（02 §7.3。M4-101）。フォルダを開いて最初の文書をまだ決めていなければ決める（<see cref="ChooseFolderStart"/>）。
    ''' 決めた後に同じ根を作り直した（索引を読み込み終えて絞り直した）なら、別の文書を表示し始めるまでは、選んだ文書を選び直す。items は根の中身（節と同じ並び）。
    ''' </summary>
    Private Sub AfterPanelRootLoaded(root As TreeNode, items As List(Of FilePanelItem))
        Dim folder As String = PanelRootPath(root)
        If folder Is Nothing Then Return
        If _folderStart IsNot Nothing Then
            If SameFolder(folder, _folderStart) Then ChooseFolderStart(root, items)
        ElseIf _folderPick IsNot Nothing AndAlso FolderViewActive Then
            Dim node As TreeNode = FindPanelNode(root.Nodes, _folderPick)
            If node IsNot Nothing AndAlso FileTree.SelectedNode IsNot node Then FileTree.SelectedNode = node
        End If
    End Sub

    ''' <summary>node がファイルパネルの根（いちばん上のフォルダ）の節なら、そのフォルダ。そうでなければ Nothing。</summary>
    Private Shared Function PanelRootPath(node As TreeNode) As String
        Dim info As PanelNode = If(node.Parent Is Nothing, TryCast(node.Tag, PanelNode), Nothing)
        Return If(info IsNot Nothing AndAlso info.Kind = PanelNodeKind.Folder, info.Path, Nothing)
    End Function

    ''' <summary>
    ''' フォルダを開いて根を読み終えた: 最初に出す文書（README.md、なければ先頭の Markdown。<see cref="FilePanelListing.InitialDocument"/>）をパネルで選び、
    ''' このビューワで開く（履歴に積む。利用は 3 秒表示してから数える。02 §4.3）。キーで選んだときと同じく、編集モードの間（決める前に入り直した）・10MB を
    ''' 超える文書・クラウドのみの文書は選ぶだけにし、Enter で開けることを知らせる（02 §7.2）。出す文書がなければ知らせる（<see cref="ShowFolderNotice"/>）。
    ''' </summary>
    Private Sub ChooseFolderStart(root As TreeNode, items As List(Of FilePanelItem))
        _folderStart = Nothing
        Dim first As FilePanelItem = FilePanelListing.InitialDocument(items)
        If first Is Nothing Then
            ' 根のフォルダを選ぶ（選びがないと、パネルにフォーカスを置いたときに「..（上のフォルダ）」が選ばれ、Enter で上へ移ってしまう。↓ でサブフォルダへ移れる）
            If FileTree.SelectedNode IsNot root Then FileTree.SelectedNode = root
            ' サブフォルダがあれば、そこから選べることを添える（索引で絞られて何もなければ添えない）
            ShowFolderNotice(FolderNoMarkdownText & If(items.Any(Function(item) item.IsFolder), FolderChooseInSubfolderText, ""), FolderNoMarkdownStatus)
            Return
        End If
        Dim node As TreeNode = root.Nodes(items.IndexOf(first))
        Dim info As PanelNode = DirectCast(node.Tag, PanelNode)
        _folderPick = info.Path
        ' コードで選ぶので、キーで選んだときの待ちは始まらない（利用者が動かした数にも入れない）
        FileTree.SelectedNode = node
        If String.Equals(info.Path, _history.Current, StringComparison.OrdinalIgnoreCase) Then Return
        Dim notice As String = If(_edit IsNot Nothing, PanelEditingText,
                                  If(ViewerDocument.NeedsConfirmation(info.Size), PanelLargeText, If(info.IsCloudOnly, PanelCloudText, Nothing)))
        If notice IsNot Nothing Then
            MessageLabel.PlainText = notice
            ShowFolderNotice(FolderChooseText, notice)
            Return
        End If
        OpenDocument(info.Path)
        RecordUsageAfterDwell(info.Path)
    End Sub

    ''' <summary>
    ''' ファイルパネルの根を読めなかった（読めなかった行は呼び出し側が出した）。フォルダを開いて最初の文書を決めていなければ、知らせる（決めるのはやめずに、
    ''' 根を読み直して〔F5・根を開き直す・索引の読み込み〕読めたときに決める。02 §7.3）。
    ''' </summary>
    Private Sub PanelRootFailed(node As TreeNode)
        If _folderStart Is Nothing OrElse Not SameFolder(PanelRootPath(node), _folderStart) Then Return
        ShowFolderNotice(FolderUnreadableText, FolderUnreadableStatus)
    End Sub

    ''' <summary>
    ''' フォルダを開いて出す文書がなかった: 文書を出していなければ（履歴に今の文書がない）本文に bodyText を出し（本文を用意する前なら、用意したときに出す）、
    ''' 出していれば（使い回したビューワ）その文書はそのままにして、ステータスバーに statusText を出す（02 §7.3）。
    ''' </summary>
    Private Sub ShowFolderNotice(bodyText As String, statusText As String)
        If _history.Current IsNot Nothing Then
            MessageLabel.PlainText = statusText
            Return
        End If
        _folderNotice = bodyText
        If _viewerReady AndAlso _page IsNot Nothing Then _page.ShowNotice(bodyText)
    End Sub

End Class
