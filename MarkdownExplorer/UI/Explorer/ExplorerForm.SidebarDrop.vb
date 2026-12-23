Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーへのドロップと貼り付け（02 §4.1・§4.2・§5.4。M4-158）: ドライブ／ネットワークの節とピンの下（M4-258）のフォルダ・ドライブ・共有、ピン留めした
' フォルダ、よく使う・最近使ったの節のフォルダの項目に落とすと、そのフォルダへコピー・移動・ショートカットの作成（一覧と同じ決まり。ExplorerForm.Drop.vb）。
' クイックアクセスの節の見出し・グループの見出し・「ピンはまだありません」の行と、リンクしか許さないドラッグはピン留め（今までどおり）。閉じたフォルダの上で
' 1 秒止めると開き、上下の端ではスクロールする。ピン・よく使う・最近使ったのフォルダの項目では、Ctrl+V と右クリックの「貼り付け」でそのフォルダへ貼り付ける。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>閉じたフォルダの項目の上で止めて、開くまでの時間（ミリ秒。02 §4.1）。</summary>
    Private Const SidebarExpandDelay As Integer = 1000

    ''' <summary>ドラッグの間、最後にカーソルがあったサイドバーの項目（止めると開く。なければ Nothing）と、その上に来た時刻（UTC）。</summary>
    Private _dropHoverNode As TreeNode
    Private _dropHoverSince As DateTime

    Private Sub SidebarTree_DragEnter(sender As Object, e As DragEventArgs) Handles SidebarTree.DragEnter
        ' サイドバーの中のピン・グループのドラッグ（並べ替え）では、中身を調べない
        _dropPayload = If(DraggedSidebarNode(e.Data) Is Nothing, InspectDrop(e.Data), DropPayload.Empty)
        _dropHoverNode = Nothing
        SidebarTree_DragOver(sender, e)
    End Sub

    ''' <summary>
    ''' サイドバーの上をドラッグしている。受ける間だけ、落とすと入る先を強調する（02 §4.2。M4-99・M4-158）: 並べ替えでは、ピンは落とす先の項目、グループは入る
    ''' 位置のグループの見出し。ピン留めでは入るグループの見出し（節の見出し・「ピンはまだありません」の行なら節の見出し）。フォルダへのコピー・移動では、その
    ''' フォルダの項目（ステータスバーに添え書きも出す）。
    ''' </summary>
    Private Sub SidebarTree_DragOver(sender As Object, e As DragEventArgs) Handles SidebarTree.DragOver
        e.Effect = DragDropEffects.None
        Dim highlight As TreeNode = Nothing
        Dim place As DropPlace = Nothing
        Try
            Dim point As Point = SidebarTree.PointToClient(New Point(e.X, e.Y))
            ScrollAtEdge(SidebarTree, point, 0, SidebarTree.ItemHeight)
            Dim target As TreeNode = SidebarTree.GetNodeAt(point)
            ' サイドバーの中のピン・グループのドラッグ（並べ替え・グループ間の移動。M1-94）。止めても項目を開かない（ピン・フォルダを開いても、その下には
            ' 落とせないため。開くのは外からのドラッグだけ。02 §4.1。M4-258）
            Dim dragged As TreeNode = DraggedSidebarNode(e.Data)
            If dragged Is Nothing Then ExpandSidebarOnHover(target)
            If dragged IsNot Nothing Then
                If _watchedPins Is Nothing Then Return
                Dim targetGroup As TreeNode = SidebarMoveTarget(dragged, target)
                If targetGroup IsNot Nothing Then
                    e.Effect = DragDropEffects.Move
                    highlight = If(TryCast(dragged.Tag, SidebarGroup) IsNot Nothing, targetGroup, target)
                End If
                Return
            End If
            Dim pinGroup As TreeNode = Nothing
            place = SidebarDropPlace(target, e, pinGroup)
            If pinGroup IsNot Nothing Then
                ' ピン留め。ファイルには触れない（リンクとして受ける。リンクを許さなければコピーとして受けるが、コピーはしない）
                If (e.AllowedEffect And DragDropEffects.Link) <> 0 Then
                    e.Effect = DragDropEffects.Link
                ElseIf (e.AllowedEffect And DragDropEffects.Copy) <> 0 Then
                    e.Effect = DragDropEffects.Copy
                End If
                If e.Effect <> DragDropEffects.None Then highlight = pinGroup
                Return
            End If
            e.Effect = DropEffectAt(place, e)
            If e.Effect <> DragDropEffects.None Then highlight = target
        Finally
            SetSidebarDropHighlight(highlight)
            DescribeDrop(If(e.Effect = DragDropEffects.None, Nothing, place), e.Effect)
            TrackDropImage(SidebarTree, e, place)
        End Try
    End Sub

    Private Sub SidebarTree_DragLeave(sender As Object, e As EventArgs) Handles SidebarTree.DragLeave
        EndDropOver(ActivePane)
    End Sub

    ''' <summary>
    ''' サイドバーに落とした。並べ替え（M1-94）・ピン留め（M1-93）は今までどおり、フォルダの項目なら、そのフォルダへコピー・移動・ショートカットの作成
    ''' （一覧と同じ。<see cref="AcceptDrop"/>。M4-158）。
    ''' </summary>
    Private Sub SidebarTree_DragDrop(sender As Object, e As DragEventArgs) Handles SidebarTree.DragDrop
        DropDragImage(e)
        Dim node As TreeNode = SidebarTree.GetNodeAt(SidebarTree.PointToClient(New Point(e.X, e.Y)))
        Dim dragged As TreeNode = DraggedSidebarNode(e.Data)
        If dragged IsNot Nothing Then
            EndDropOver(ActivePane)
            MoveSidebarNode(dragged, node)
            Return
        End If
        Dim pinGroup As TreeNode = Nothing
        Dim place As DropPlace = SidebarDropPlace(node, e, pinGroup)
        If pinGroup IsNot Nothing Then
            Dim paths As IReadOnlyList(Of String) = CurrentDropPayload(e).Paths
            EndDropOver(ActivePane)
            PinDroppedPaths(paths, node)
            Return
        End If
        AcceptDrop(ActivePane, place, e)
    End Sub

    ''' <summary>
    ''' 外からのドラッグ（一覧・パンくず・ツリー・ほかのアプリ）を、サイドバーの node に落としたときに入る先（02 §4.1・§4.2）。ピン留めするときは Nothing を返し、
    ''' pinGroup に入るグループの見出し（節の見出し・「ピンはまだありません」の行なら節の見出し）を返す: クイックアクセスの節の見出し・グループの見出し・
    ''' 「ピンはまだありません」の行と、リンクしか許さないドラッグ（パンくずの階層・ドライブ・共有）をピンの上に落としたとき（07 §1 の 415）。フォルダの項目
    ''' （ドライブ／ネットワークの節とピンの下のフォルダ・ドライブ・共有、ピン留めしたフォルダ、よく使う・最近使ったのフォルダ）なら、そのフォルダ。ファイル・リンク切れ・
    ''' 未接続の項目、名前の編集中・ファイル操作の途中は、どちらも Nothing（落とせない）。
    ''' </summary>
    Private Function SidebarDropPlace(node As TreeNode, e As DragEventArgs, ByRef pinGroup As TreeNode) As DropPlace
        pinGroup = Nothing
        If node Is Nothing OrElse IsDisposed Then Return Nothing
        Dim payload As DropPayload = CurrentDropPayload(e)
        If payload.Kind = DropPayloadKind.None Then Return Nothing
        If _watchedPins IsNot Nothing AndAlso IsPinDropTarget(node) Then
            Dim linkOnly As Boolean = (e.AllowedEffect And (DragDropEffects.Copy Or DragDropEffects.Move)) = 0
            If Not IsPinNode(node) OrElse linkOnly Then
                ' ピン留めできるのは、パスのあるもの（ファイル・フォルダ）だけ
                If payload.Kind = DropPayloadKind.Files Then pinGroup = If(PinGroupNodeOf(node), _pinsNode)
                Return Nothing
            End If
            Return QuickAccessDropPlace(node)
        End If
        If (_watchedUsage IsNot Nothing AndAlso IsInSection(node, _frequentNode)) OrElse (_watchedRecent IsNot Nothing AndAlso IsInSection(node, _recentNode)) Then
            Return QuickAccessDropPlace(node)
        End If
        ' ツリーのフォルダ・ドライブ・共有（ピンの下も。M4-258。読み込み中などの仮の行は、パスを持たない）
        Dim folder As String = DriveTreePath(node)
        If folder Is Nothing OrElse IsRenaming() OrElse FileOperationBusy() Then Return Nothing
        Return New DropPlace(folder, Nothing)
    End Function

    ''' <summary>
    ''' クイックアクセス（ピン・よく使う・最近使った）の node に落とす・貼り付けると入る先（フォルダの項目の表示用の表記。照合用の表記も持つ。02 §4.2）。
    ''' ファイル・リンク切れ・未接続の項目、名前の編集中・ファイル操作の途中は Nothing。
    ''' </summary>
    Private Function QuickAccessDropPlace(node As TreeNode) As DropPlace
        Dim entry As SidebarEntry = QuickAccessFolderEntry(node)
        If entry Is Nothing OrElse IsRenaming() OrElse FileOperationBusy() Then Return Nothing
        Dim folder As String = FolderPath.Normalize(entry.DisplayPath)
        Return If(folder Is Nothing, Nothing, New DropPlace(folder, Nothing, entry.Path))
    End Function

    ''' <summary>node が、ピン・よく使う・最近使ったのフォルダの項目（リンク切れ・未接続でない）なら、その行き先（ほかは Nothing）。</summary>
    Private Function QuickAccessFolderEntry(node As TreeNode) As SidebarEntry
        If node Is Nothing Then Return Nothing
        Dim entry As SidebarEntry = TryCast(node.Tag, SidebarEntry)
        If entry Is Nothing OrElse Not entry.IsFolder Then Return Nothing
        Dim status As LocationStatus
        If _locationStatuses.TryGetValue(entry.Path, status) AndAlso status <> LocationStatus.Available Then Return Nothing
        Return entry
    End Function

    ''' <summary>
    ''' 外からのドラッグの間、閉じたフォルダの項目（ツリーのフォルダ・ドライブ・共有とフォルダのピン。M4-258）と、閉じた「よく使う」「最近使った」の節の見出し
    ''' （ウィンドウを開いたときは閉じている。M4-278）の上で <see cref="SidebarExpandDelay"/> 止めたら開く（02 §4.1。OLE はマウスを止めていても DragOver を
    ''' 呼び続ける）。節の見出しを開いたら、利用者の開閉として覚える。
    ''' </summary>
    Private Sub ExpandSidebarOnHover(node As TreeNode)
        If node IsNot _dropHoverNode Then
            _dropHoverNode = node
            _dropHoverSince = DateTime.UtcNow
            Return
        End If
        If node Is Nothing OrElse node.IsExpanded OrElse node.Nodes.Count = 0 Then Return
        If SidebarFolderOf(node) Is Nothing AndAlso node IsNot _frequentNode AndAlso node IsNot _recentNode Then Return
        If Math.Abs((DateTime.UtcNow - _dropHoverSince).TotalMilliseconds) >= SidebarExpandDelay Then node.Expand()
    End Sub

    ''' <summary>
    ''' サイドバーにフォーカスがあるときのファイル操作のキー（03 §5）。M4-158: ピン・よく使う・最近使ったのフォルダの項目の Ctrl+V（そのフォルダへ貼り付け。
    ''' 07 §1 の 416）。M4-159: ツリーのフォルダ・ドライブ・共有の項目（ピンの下も。M4-258）のキー（<see cref="TreeFileOperationKeyAction"/>）。当てはまらなければ
    ''' Nothing。
    ''' </summary>
    Private Function SidebarFileOperationKeyAction(keyData As Keys) As MethodInvoker
        If Not SidebarTree.Focused OrElse SidebarTree.SelectedNode Is Nothing Then Return Nothing
        If keyData = (Keys.Control Or Keys.V) Then
            Dim entry As SidebarEntry = QuickAccessFolderEntry(SidebarTree.SelectedNode)
            ' ピン・よく使う・最近使ったのフォルダの項目への貼り付けは、Core の SidebarKeyActions.FileOperationAction（M4-353c）
            If entry IsNot Nothing AndAlso SidebarKeyActions.FileOperationAction(SidebarKindOf(SidebarTree.SelectedNode), True, SidebarKey.CtrlV) = SidebarKeyAction.PasteIntoQuickAccessFolder Then
                Return Sub() PasteIntoQuickAccess(entry)
            End If
        End If
        Return TreeFileOperationKeyAction(SidebarTree.SelectedNode, keyData)
    End Function

    ''' <summary>
    ''' クリップボードの中身を、クイックアクセスのフォルダの項目 entry へ貼り付ける（Ctrl+V・右クリックの「貼り付け」。標準エクスプローラのクイックアクセスと
    ''' 同じ。02 §4.1。07 §1 の 416）。入る先は表示用の表記で、入れる前に今も照合用の表記と同じ場所を指すかを確かめる。
    ''' </summary>
    Private Sub PasteIntoQuickAccess(entry As SidebarEntry)
        If entry Is Nothing OrElse FileOperationBusy() OrElse IsDisposed Then Return
        Dim folder As String = FolderPath.Normalize(entry.DisplayPath)
        If folder Is Nothing Then
            MessageLabel.PlainText = "ここには貼り付けられません"
            Return
        End If
        PasteInto(folder, entry.Path)
    End Sub

    Private Sub PasteSidebarMenuItem_Click(sender As Object, e As EventArgs) Handles PasteSidebarMenuItem.Click
        PasteIntoQuickAccess(_menuEntry)
    End Sub

End Class
