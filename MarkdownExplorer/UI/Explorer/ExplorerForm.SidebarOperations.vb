Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーのフォルダのツリーでのファイル操作（02 §4.1。M4-159）: ドライブ／ネットワークの節とピンの下（M4-258）のフォルダの項目の Delete・Ctrl+D
' （ごみ箱へ）・Shift+Delete（完全に削除）・F2（その場で名前の変更）・Ctrl+C／Ctrl+X・Ctrl+V（そのフォルダへ貼り付け）・Alt+Enter（プロパティ）と、ドラッグ
' （一覧の項目と同じく、コピー・移動・リンクを許して渡す）。ドライブ・共有・デスクトップ・ダウンロードの項目（節の直下）は Ctrl+V・Alt+Enter と、リンクだけのドラッグ。どれも一覧の操作と
' 同じ処理で、対象がツリーの項目になるだけ。表示中のフォルダかその祖先を変えたときの扱いは ExplorerForm.Relocation.vb。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>その場で名前を編集しているツリーのフォルダの項目（F2 で始めた編集だけを通す。なければ Nothing）。</summary>
    Private _treeRenaming As TreeNode

    ''' <summary>
    ''' node が、ツリーのフォルダの項目（ドライブ／ネットワークの節のフォルダ・ドライブ・共有と、ピンの下のフォルダ。M4-258）なら、そのパス
    ''' （<see cref="FolderPath.Normalize(String)"/> の形。ほかは Nothing。ピンの項目そのものは、ピンとして扱うので Nothing）。
    ''' </summary>
    Private Function DriveTreePath(node As TreeNode) As String
        If node Is Nothing OrElse TypeOf node.Tag IsNot String Then Return Nothing
        Return TreeFolderPath(node)
    End Function

    ''' <summary>node が、ドライブ・共有の項目（ドライブ／ネットワークの節の直下）か。</summary>
    Private Function IsDriveTreeRoot(node As TreeNode) As Boolean
        Return node IsNot Nothing AndAlso _drivesNode IsNot Nothing AndAlso node.Parent Is _drivesNode
    End Function

    ''' <summary>node が、開いてみて読めなかった（「（開けません）」・「（時間内に読めませんでした）」を出している）フォルダの項目か。</summary>
    Private Shared Function IsUnreadableFolderNode(node As TreeNode) As Boolean
        If node.Nodes.Count <> 1 OrElse node.Nodes(0).Tag IsNot FolderPlaceholderTag Then Return False
        Dim text As String = node.Nodes(0).Text
        Return String.Equals(text, FolderUnreadableText, StringComparison.Ordinal) OrElse String.Equals(text, FolderTimedOutText, StringComparison.Ordinal)
    End Function

    ''' <summary>
    ''' ツリーのフォルダ・ドライブ・共有の項目 node のファイル操作のキー（03 §5。一覧のキーと同じ処理で、対象が node になる）。ドライブ・共有の項目では
    ''' Ctrl+V と Alt+Enter だけ（07 §1 の 413）。当てはまらなければ Nothing。
    ''' </summary>
    Private Function TreeFileOperationKeyAction(node As TreeNode, keyData As Keys) As MethodInvoker
        Dim key As SidebarKey
        If Not TryGetSidebarKey(keyData, key) Then Return Nothing
        Return TreeFolderKeyInvoker(node, SidebarKeyActions.FileOperationAction(SidebarKindOf(node), False, key))
    End Function

    ''' <summary>
    ''' サイドバーのキー（コマンドキーの段）。Core の <see cref="SidebarKeyActions"/> が扱うキー（Ctrl+V・Alt+Enter・Delete・Ctrl+D・Shift+Delete・Ctrl+C・
    ''' Ctrl+X・F2）なら True。それ以外のキーは、振り分けに渡さない。
    ''' </summary>
    Private Shared Function TryGetSidebarKey(keyData As Keys, ByRef key As SidebarKey) As Boolean
        Select Case keyData
            Case Keys.Control Or Keys.V
                key = SidebarKey.CtrlV
            Case Keys.Alt Or Keys.Enter
                key = SidebarKey.AltEnter
            Case Keys.Delete
                key = SidebarKey.Delete
            Case Keys.Control Or Keys.D
                key = SidebarKey.CtrlD
            Case Keys.Shift Or Keys.Delete
                key = SidebarKey.ShiftDelete
            Case Keys.Control Or Keys.C
                key = SidebarKey.CtrlC
            Case Keys.Control Or Keys.X
                key = SidebarKey.CtrlX
            Case Keys.F2
                key = SidebarKey.F2
            Case Else
                Return False
        End Select
        Return True
    End Function

    ''' <summary>ツリーのフォルダ・ドライブ・共有の項目 node への、Core が決めたキーの動きの処理（当てはまらなければ Nothing）。</summary>
    Private Function TreeFolderKeyInvoker(node As TreeNode, action As SidebarKeyAction) As MethodInvoker
        Dim path As String = DriveTreePath(node)
        If path Is Nothing Then Return Nothing
        Select Case action
            Case SidebarKeyAction.PasteIntoTreeFolder
                Return Sub() PasteIntoTreeFolder(path)
            Case SidebarKeyAction.ShowProperties
                Return Sub() ShowShellProperties(New List(Of String) From {path})
            Case SidebarKeyAction.DeleteTreeFolderToRecycleBin
                Return Sub() DeleteTreeFolder(path, toRecycleBin:=True)
            Case SidebarKeyAction.DeleteTreeFolderPermanently
                Return Sub() DeleteTreeFolder(path, toRecycleBin:=False)
            Case SidebarKeyAction.CopyTreeFolder
                Return Sub() CopyTreeFolder(path, False)
            Case SidebarKeyAction.CutTreeFolder
                Return Sub() CopyTreeFolder(path, True)
            Case SidebarKeyAction.RenameTreeFolder
                Return Sub() BeginTreeRename(node)
        End Select
        Return Nothing
    End Function

    ''' <summary>ツリーのフォルダ path をクリップボードに入れる（cut なら切り取り。貼り付けた側が移す。一覧の <see cref="CopySelection"/> と同じ）。</summary>
    Private Sub CopyTreeFolder(path As String, cut As Boolean)
        If IsDisposed Then Return
        Dim paths As New List(Of String) From {path}
        Try
            FileClipboard.SetFiles(paths, cut)
            MessageLabel.PlainText = ItemsText(paths) & If(cut, " を切り取りました", " をコピーしました")
        Catch ex As Runtime.InteropServices.ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内）
            AppServices.Log.Write(LogLevel.Warning, "フォルダをクリップボードに入れられなかった", ex)
            MessageLabel.PlainText = If(cut, "切り取れませんでした", "コピーできませんでした") & "（ほかのアプリがクリップボードを使っています）"
        End Try
    End Sub

    ''' <summary>クリップボードの中身を、ツリーのフォルダ・ドライブ・共有 path へ貼り付ける（一覧の貼り付けと同じ。実体のないもの・画像も作る）。</summary>
    Private Sub PasteIntoTreeFolder(path As String)
        If FileOperationBusy() OrElse IsRenaming() OrElse IsDisposed Then Return
        PasteInto(path, Nothing)
    End Sub

    ''' <summary>
    ''' ツリーのフォルダ path を消す（toRecycleBin ならごみ箱へ、そうでなければ完全に削除。確かめは一覧の削除と同じく OS に任せる）。表示中のフォルダか
    ''' その祖先なら、先に一覧の監視を外し、消したら親へ移る。終えたら、親の下を読み直す（消えた項目を除く。索引への反映と一緒に。M4-161）。
    ''' </summary>
    Private Async Sub DeleteTreeFolder(path As String, toRecycleBin As Boolean)
        Try
            Await DeleteTreeFolderCore(path, toRecycleBin)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない。B-EX-12 (c)）
            AppServices.Log.Write(LogLevel.Error, "ツリーのフォルダの削除の途中で想定外のエラー", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "削除できませんでした（ログを確認してください）"
        End Try
    End Sub

    Private Async Function DeleteTreeFolderCore(path As String, toRecycleBin As Boolean) As Task
        If FileOperationBusy() OrElse IsRenaming() OrElse IsDisposed Then Return
        Dim paths As New List(Of String) From {path}
        ' 消す項目を選んでいたら、消した後は親を選ぶ（隣の兄弟に選択が移って、続けて消さないように。B-EX-08）。消す前に親のパスを覚え、
        ' 消した後に、そのパスの項目を引き直す（ツリーが先に読み直されても、項目の参照に頼らない）
        Dim selectedNode As TreeNode = SidebarTree.SelectedNode
        Dim wasSelected As Boolean = selectedNode IsNot Nothing AndAlso String.Equals(DriveTreePath(selectedNode), path, StringComparison.OrdinalIgnoreCase)
        Dim parentPath As String = If(wasSelected, FolderPath.Normalize(FolderPath.GetParent(path)), Nothing)
        Dim held As List(Of String) = BeginRelocation(paths)
        Dim result As FileOperationResult = Await RunFileOperationAsync(
            If(toRecycleBin, "ごみ箱へ移動", "完全に削除"), paths, If(toRecycleBin, ShellFileOperation.FOF_ALLOWUNDO, 0UI),
            Sub(operation) operation.QueueDelete(path),
            ItemsText(paths) & If(toRecycleBin, " をごみ箱へ移しました", " を完全に削除しました"), "削除を取り消しました", "削除できませんでした")
        FollowRelocation(held, {New KeyValuePair(Of String, String)(path, Nothing)})
        If result Is Nothing Then Return
        If wasSelected AndAlso Not IsDisposed AndAlso parentPath IsNot Nothing Then SelectTreeFolderByPath(parentPath)
        ReflectInIndex({FolderPath.GetParent(path)})
        If IsDisposed Then Return
        AfterFileOperation(ActivePane, paths)
    End Function

    ''' <summary>ツリー（ドライブ／ネットワークの節とピンの下）で、<see cref="FolderPath.Normalize(String)"/> の形のパスが path のフォルダの項目を選ぶ（なければ何もしない）。</summary>
    Private Sub SelectTreeFolderByPath(path As String)
        For Each section As TreeNode In {_drivesNode, _pinsNode}
            If section Is Nothing Then Continue For
            For Each node As TreeNode In SidebarFolderNodes(section)
                If String.Equals(TreeFolderPath(node), path, StringComparison.OrdinalIgnoreCase) Then
                    SidebarTree.SelectedNode = node
                    Return
                End If
            Next
        Next
    End Sub

    ''' <summary>
    ''' ツリーのフォルダの項目 node の名前を、その場で編集し始める（F2。名前の文字のもう一度のクリックでは始めない。02 §4.1）。ファイル操作・名前の編集の途中は
    ''' 始めない。
    ''' </summary>
    Private Sub BeginTreeRename(node As TreeNode)
        If FileOperationBusy() OrElse IsRenaming() OrElse SidebarEditing() OrElse IsDisposed OrElse node.TreeView Is Nothing Then Return
        SidebarTree.SelectedNode = node
        _treeRenaming = node
        ' 編集している間は、サイドバーの節を作り直さない（ピンの別名の編集と同じ）
        _editingSidebar = True
        SidebarTree.LabelEdit = True
        node.BeginEdit()
        If Not node.IsEditing Then
            ' 始められなかった（項目が見えないなど）。元に戻す
            _treeRenaming = Nothing
            _editingSidebar = False
            SidebarTree.LabelEdit = False
            RunPendingSidebarReloads()
            Return
        End If
        ' 変え終えるまで、親の読み直しを後回しにする（M4-161）
        BeginTreeRenameDeferral(node)
    End Sub

    ''' <summary>
    ''' ツリーのフォルダの名前を、その場で編集している（確定するまで。一覧の <see cref="IsRenaming"/> と同じく、確定してから変え終えるまでは含めない。その間の
    ''' 親とその祖先の読み直しは後回しにする）。
    ''' </summary>
    Private Function IsTreeRenaming() As Boolean
        Return _treeRenaming IsNot Nothing AndAlso _editingSidebar
    End Function

    ''' <summary>
    ''' サイドバーの名前を編集しているか（その間は節を作り直さない）。ツリーのフォルダの名前を編集している項目が、編集の途中でツリーから外れた（ドライブの
    ''' 抜き差しで並べ直した・親を読み直した）・編集の窓が閉じていたら、編集の終わりの知らせが来ないことがあるので、ここで編集の印を外す（印が残ると、
    ''' ピン・よく使う・最近使ったをずっと読み直さなくなるため）。
    ''' </summary>
    Private Function SidebarEditing() As Boolean
        Dim node As TreeNode = _treeRenaming
        If _editingSidebar AndAlso node IsNot Nothing AndAlso (node.TreeView Is Nothing OrElse Not node.IsEditing) Then
            AppServices.Log.Write(LogLevel.Info, "ツリーで名前を編集していた項目が外れたので、編集をやめた")
            _treeRenaming = Nothing
            _editingSidebar = False
            SidebarTree.LabelEdit = False
            BeginInvoke(New MethodInvoker(AddressOf RunPendingSidebarReloads))
            EndTreeRenameDeferral()
        End If
        Return _editingSidebar
    End Function

    ''' <summary>
    ''' ツリーのフォルダの名前の編集を終えた（Enter・ほかへ移った。Esc なら e.Label が Nothing）。項目の名前は、名前を変え終えるまでこちらで出すので、TreeView には
    ''' 替えさせない（編集の通知の中ではツリーを変えないので、変えるのは通知の後）。
    ''' </summary>
    Private Sub EndTreeRenameEdit(e As NodeLabelEditEventArgs)
        e.CancelEdit = True
        Dim node As TreeNode = e.Node
        Dim label As String = e.Label
        Dim path As String = DriveTreePath(node)
        If label Is Nothing OrElse path Is Nothing Then
            ' やめた。後回しはすぐにやめ（続けて始めた次の編集の後回しを消さない）、後回しにした読み直しは編集の通知の後に
            Dim deferred As List(Of TreeNode) = TakeTreeRenameDeferral(alsoRefresh:=False)
            If deferred.Count > 0 Then BeginInvoke(New MethodInvoker(Sub() deferred.ForEach(AddressOf RefreshOpenSidebarFolder)))
            Return
        End If
        BeginInvoke(New MethodInvoker(Sub() CommitTreeRename(node, path, label)))
    End Sub

    ''' <summary>
    ''' 編集を終えた名前 label で、ツリーのフォルダ oldPath（項目 node）の名前を変える（一覧の名前の変更〔<see cref="CommitRename"/>〕と同じ確かめ: 整えた名前が元と
    ''' 同じなら何もせず、付けられない名前・同じ名前の項目があれば変えずに知らせる）。変え終えるまでは、項目に新しい名前を出す（変えられなければ戻す）。表示中の
    ''' フォルダかその祖先なら、先に一覧の監視を外し、変えたら新しい名前の場所へ移る。変えたら、項目と、その下の開いた項目のパスを付け替え、親の並びを直す。
    ''' </summary>
    Private Async Sub CommitTreeRename(node As TreeNode, oldPath As String, label As String)
        Dim oldName As String = FolderPath.GetName(oldPath)
        Dim parent As String = FolderPath.GetParent(oldPath)
        Dim holding As Boolean = False
        Dim held As List(Of String) = Nothing
        Dim newPath As String = Nothing
        Dim renamed As Boolean = False
        Dim shown As Boolean = False
        Try
            If IsDisposed OrElse oldName Is Nothing OrElse parent Is Nothing Then Return
            Dim newName As String = FileNameRules.Clean(label)
            If String.Equals(newName, oldName, StringComparison.Ordinal) Then Return
            Dim problem As String = FileNameProblemText(newName)
            If problem IsNot Nothing Then
                MessageLabel.PlainText = problem
                Return
            End If
            If FileOperationBusy() Then
                MessageLabel.PlainText = "ほかのファイル操作の途中なので、名前を変えませんでした"
                Return
            End If
            newPath = IO.Path.Combine(parent, newName)
            ' 変え終えるまでは、新しい名前で出す（一覧の名前の変更と同じ。M4-102）。確かめている間も、ほかのファイル操作を始めない
            node.Text = newName
            shown = True
            _operations.Begin(OperationKind.Checking)
            holding = True
            ' 同じ名前の項目があれば変えない（大文字小文字だけを変えるときは自分なので見ない。UI スレッドの外で確かめる）
            If Not String.Equals(newName, oldName, StringComparison.OrdinalIgnoreCase) Then
                Dim exists As Boolean = Await Task.Run(Function() ItemExists(newPath))
                If IsDisposed Then Return
                If exists Then
                    MessageLabel.PlainText = "「" & newName & "」がもうあるので、名前を変えませんでした"
                    Return
                End If
            End If
            _operations.Finish(OperationKind.Checking)
            holding = False
            held = BeginRelocation({oldPath})
            Dim result As FileOperationResult = Await RunFileOperationAsync(
                "名前の変更", New List(Of String) From {oldPath}, ShellFileOperation.FOF_ALLOWUNDO,
                Sub(operation) operation.QueueRename(oldPath, newName),
                "名前を「" & newName & "」に変えました", "名前の変更を取り消しました", "名前を変えられませんでした", created:={newPath})
            FollowRelocation(held, {New KeyValuePair(Of String, String)(oldPath, newPath)})
            held = Nothing
            If result Is Nothing OrElse result.Outcome <> FileOperationOutcome.Completed Then Return
            renamed = True
            ReflectInIndex(Enumerable.Empty(Of String)(), {New KeyValuePair(Of String, String)(oldPath, newPath)})
            ' 一覧に出している項目（表示中のフォルダの直下・検索結果の行）も新しい名前にする（見えているペインのすべて。サイドバーの操作はペインで始めない）
            If Not IsDisposed Then
                For Each visible As ExplorerPane In VisiblePanes.ToList()
                    If visible.IsShowingResults Then
                        RelocateResultRows(visible, oldPath, newPath)
                    Else
                        ReplaceRenamedEntry(visible, oldPath, newName)
                    End If
                Next
                AfterFileOperation(ActivePane, New List(Of String)())
            End If
        Catch ex As Exception
            ' 想定外（想定内の失敗は RunFileOperationAsync が知らせる）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ツリーのフォルダの名前を変える途中で想定外のエラー: " & oldPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "名前を変えられませんでした（ログを確認してください）"
        Finally
            If holding Then _operations.Finish(OperationKind.Checking)
            EndRelocation(held, rewatch:=True)
            If Not IsDisposed AndAlso node.TreeView IsNot Nothing Then
                If renamed Then
                    RelocateSidebarNode(node, oldPath, newPath)
                ElseIf shown AndAlso String.Equals(FolderPath.Normalize(TryCast(node.Tag, String)), oldPath, StringComparison.OrdinalIgnoreCase) Then
                    ' 変えられなかった・やめた。元の名前に戻す
                    node.Text = oldName
                End If
            End If
            ' 親を読み直す（変えたら名前順に並べ直す。変えている間に後回しにした読み直しも、ここで 1 回にまとめる。M4-161）
            EndTreeRenameDeferral(alsoRefresh:=renamed)
        End Try
    End Sub

    ''' <summary>
    ''' 名前を変えたツリーのフォルダの項目 node（と、その下の開いた項目）を、oldPath から newPath に付け替える（開き方は保つ。並びは、親を読み直して直す）。
    ''' </summary>
    Private Sub RelocateSidebarNode(node As TreeNode, oldPath As String, newPath As String)
        If Not String.Equals(FolderPath.Normalize(TryCast(node.Tag, String)), oldPath, StringComparison.OrdinalIgnoreCase) Then Return
        Dim name As String = FolderPath.GetName(newPath)
        If name Is Nothing Then Return
        node.Text = name
        node.Tag = newPath
        node.ToolTipText = newPath
        For Each child As TreeNode In SidebarFolderNodes(node)
            Dim relocated As String = FolderPath.Relocate(DirectCast(child.Tag, String), oldPath, newPath)
            If relocated Is Nothing Then Continue For
            child.Tag = relocated
            child.ToolTipText = relocated
        Next
    End Sub

    ''' <summary>
    ''' ツリーのフォルダ・ドライブ・共有の項目 node（パス path）をドラッグし始めた（02 §4.1）。一覧の項目のドラッグと同じく、ファイルの一覧（<c>CF_HDROP</c>）として
    ''' 渡し、フォルダの項目はコピー・移動・リンクを許す（落とした先のアプリが決める）。ドライブ・共有・読めなかった項目と、ファイル操作の途中はリンクだけ。
    ''' 表示中のフォルダかその祖先を渡すなら、移されてもよいように、渡している間は一覧の監視を外す（アプリの中に落としたら、受けた側が移し終えてから張り直す）。
    ''' 落とした先が移したかもしれなければ、索引と表示（ツリーの親を含む）を直す。
    ''' </summary>
    Private Sub DragTreeFolder(node As TreeNode, path As String)
        If SidebarEditing() OrElse IsRenaming() OrElse IsDisposed Then Return
        Dim allowed As DragDropEffects = DragDropEffects.Link
        If Not IsDriveTreeRoot(node) AndAlso Not IsUnreadableFolderNode(node) AndAlso Not FileOperationBusy() Then
            allowed = allowed Or DragDropEffects.Copy Or DragDropEffects.Move
        End If
        Dim held As List(Of String) = If((allowed And DragDropEffects.Move) <> 0, BeginRelocation({path}), Nothing)
        Dim effect As DragDropEffects
        Try
            effect = SidebarTree.DoDragDrop(New DataObject(DataFormats.FileDrop, {path}), allowed)
        Finally
            ' ドラッグが例外で終わっても、外した監視を張り直す（アプリの中に落としたなら、受けた側が先に外しているので、移し終えてから張り直す）
            If held IsNot Nothing Then PostToUi(Sub() EndRelocation(held, rewatch:=True))
        End Try
        ' 移動を許していて、結果がコピー・リンクでなければ、移ったかもしれない（一覧の項目のドラッグと同じ。移っていなければ何も変わらない）
        If (allowed And DragDropEffects.Move) = 0 OrElse effect = DragDropEffects.Copy OrElse effect = DragDropEffects.Link OrElse IsDisposed Then Return
        ReflectInIndex({FolderPath.GetParent(path)})
        AfterFileOperation(ActivePane, New List(Of String) From {path})
    End Sub

End Class
