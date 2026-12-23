Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Notices
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのサイドバーのツリーの右クリック（02 §4.1・§5.5。M4-160）: ドライブ／ネットワークの節とピンの下（M4-258）のフォルダ・ドライブ・共有の項目の右クリック
' （項目を選んでアプリケーションキーも）で、アプリのメニューを出す（Shift+右クリック・Shift+F10 は OS 標準のメニュー）。右クリックした項目に効き、選択は
' 動かさない（メニューを出している間は、その項目をドロップ先と同じく強調する。標準エクスプローラと同じく、右クリックではそこへ移らない）。項目はキーと
' 同じ処理を呼ぶ。ピン・グループ・よく使う・最近使ったの項目は、今までどおりサイドバーのメニュー（SidebarMenu）。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' 右クリックメニューで選ばれた項目を実行している間の、ツリーの項目（キーと同じ処理〔ターミナル・パスのコピー・ピン留め〕が、サイドバーで選んでいる項目の
    ''' 代わりにこれに効く。実行していなければ Nothing）。
    ''' </summary>
    Private _sidebarCommandNode As TreeNode

    ''' <summary>サイドバーの項目に効く処理の対象か（右クリックメニューの項目を実行している間か、サイドバーにフォーカスがある）。</summary>
    Private Function SidebarCommandActive() As Boolean
        Return _sidebarCommandNode IsNot Nothing OrElse SidebarTree.Focused
    End Function

    ''' <summary>サイドバーの項目に効く処理の対象の行き先（右クリックメニューの項目を実行している間はその項目、ほかはサイドバーで選んでいる項目。見出しなら Nothing）。</summary>
    Private Function SidebarCommandEntry() As SidebarEntry
        Dim node As TreeNode = If(_sidebarCommandNode, SidebarTree.SelectedNode)
        Return If(node Is Nothing, Nothing, SidebarEntryOf(node))
    End Function

    ''' <summary>
    ''' ツリーのフォルダ・ドライブ・共有の項目 node（パス path）の右クリックメニューを出す（Shift が押されていれば OS 標準のメニュー、そうでなければアプリの
    ''' メニュー。02 §5.5）。position はスクリーン座標。fromDriveList は、ドライブの一覧の行から出すときのそのペイン（強調するのは一覧の行。貼り付けのキーの表示を
    ''' 外す。02 §5.7。M4-273）。
    ''' </summary>
    Private Sub ShowTreeContextMenu(node As TreeNode, path As String, position As Point, shellMenu As Boolean, Optional fromDriveList As ExplorerPane = Nothing)
        If shellMenu Then
            ShowTreeShellMenu(node, path, position, extendedVerbs:=True, fromAppMenu:=False, fromDriveList:=fromDriveList)
        Else
            ShowTreeAppMenu(node, path, position, fromDriveList)
        End If
    End Sub

    ''' <summary>
    ''' メニューを出している間の強調を、node（パス path）にする（ドライブの一覧の行から出したなら、その行。Nothing で外す。02 §5.5・§5.7）。
    ''' </summary>
    Private Sub SetTreeMenuHighlight(node As TreeNode, path As String, fromDriveList As ExplorerPane)
        If fromDriveList Is Nothing Then
            SetSidebarDropHighlight(node)
        Else
            SetDriveMenuHighlight(fromDriveList, If(node Is Nothing, Nothing, path))
        End If
    End Sub

    ''' <summary>node が今もツリーにあり、パス path の項目か（メニューを出している間に、ドライブの並べ直し・親の読み直しで外れていないか）。</summary>
    Private Function TreeNodeStillAt(node As TreeNode, path As String) As Boolean
        Return node.TreeView IsNot Nothing AndAlso String.Equals(DriveTreePath(node), path, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>キーボードからメニューを出すときの位置（項目の左下。スクリーン座標）。</summary>
    Private Function TreeMenuPosition(node As TreeNode) As Point
        ' 見えていない項目の位置は当てにならないので、見える所まで動かしてから読む
        node.EnsureVisible()
        Dim bounds As Rectangle = node.Bounds
        Return SidebarTree.PointToScreen(New Point(bounds.Left + bounds.Height \ 2, bounds.Bottom))
    End Function

    ''' <summary>メニューの項目 action を、ツリーの項目 node に効かせて実行する（キーと同じ処理が、選んでいる項目の代わりに node に効く）。</summary>
    Private Sub RunTreeMenuAction(node As TreeNode, action As MethodInvoker)
        _sidebarCommandNode = node
        Try
            action.Invoke()
        Finally
            _sidebarCommandNode = Nothing
        End Try
    End Sub

    ''' <summary>
    ''' ツリーの項目の、開く群とパスのコピー・ピン留めの群（02 §5.5 の「ツリーの右クリック」の 1・3）。forAppMenu が False（OS 標準のメニューの先頭に足す）なら、
    ''' OS の項目と重なる「開く」「VS Code で開く」を除く。
    ''' </summary>
    Private Function TreeOpenMenuItems(node As TreeNode, path As String, forAppMenu As Boolean) As List(Of AppMenuItem)
        Dim entry As SidebarEntry = SidebarEntryOf(node)
        Dim items As New List(Of AppMenuItem)()
        If forAppMenu Then items.Add(New AppMenuItem("開く" & vbTab & "Enter", Sub() PerformSidebarAction(entry, SidebarGesture.Click)))
        items.Add(New AppMenuItem("新しいタブで開く" & vbTab & "Ctrl+Enter", Sub() PerformSidebarAction(entry, SidebarGesture.NewTab)))
        items.Add(New AppMenuItem("新しいウィンドウで開く", Sub() OpenNewWindow(path, NavigationSource.Drive)))
        items.Add(New AppMenuItem("ビューワで開く", Sub() OpenFolderInViewer(path, Nothing)))
        If forAppMenu AndAlso MayHaveVsCode() Then items.Add(New AppMenuItem("VS Code で開く", Sub() OpenFolderInVsCode(path, Nothing)))
        items.Add(New AppMenuItem("ターミナルで開く" & vbTab & "Ctrl+Shift+T", AddressOf OpenTerminal))
        Return items
    End Function

    ''' <summary>ツリーの項目のパスのコピー・ピン留めの群（02 §5.5 の「ツリーの右クリック」の 3。ピン留めの文字は、項目の右クリックと同じ）。</summary>
    Private Function TreePinMenuItems(path As String) As List(Of AppMenuItem)
        Dim pinned As Boolean? = AllPinned(New List(Of String) From {path})
        Return New List(Of AppMenuItem) From {
            New AppMenuItem("パスのコピー" & vbTab & "Ctrl+Shift+C", AddressOf CopySelectionPaths),
            New AppMenuItem(If(Not pinned.HasValue, "クイックアクセスにピン留め／外す", If(pinned.Value, "クイックアクセスからピン留めを外す", "クイックアクセスにピン留めする")) & vbTab & "Ctrl+Shift+P", AddressOf TogglePinForSelection)}
    End Function

    ''' <summary>
    ''' ツリーの項目のアプリのメニュー（02 §5.5 の「ツリーの右クリック」）。1. 開く群、2. 切り取り・コピー・貼り付け・削除・名前の変更（ドライブ・共有の項目では
    ''' 貼り付けだけ）、3. パスのコピー・ピン留め、4. プロパティ、5. その他のオプションを確認（OS 標準のメニュー。直近に届いていない場所では「場所を確かめて
    ''' います」と薄く出し、裏で確かめ始める）。選ばれたら、項目が今もツリーにあることを確かめてから、キーと同じ処理を呼ぶ。
    ''' </summary>
    Private Sub ShowTreeAppMenu(node As TreeNode, path As String, position As Point, Optional fromDriveList As ExplorerPane = Nothing)
        If IsDisposed OrElse IsRenaming() OrElse _editingSidebar OrElse _showingContextMenu Then Return
        Dim root As Boolean = IsDriveTreeRoot(node)
        Dim edit As New List(Of AppMenuItem)()
        If Not root Then
            edit.Add(New AppMenuItem("切り取り" & vbTab & "Ctrl+X", Sub() CopyTreeFolder(path, cut:=True)))
            edit.Add(New AppMenuItem("コピー" & vbTab & "Ctrl+C", Sub() CopyTreeFolder(path, cut:=False)))
        End If
        ' ドライブの一覧の行では、Ctrl+V は効かないのでキーを出さない（候補表示と同じ。02 §5.5・§5.7）
        edit.Add(New AppMenuItem(If(fromDriveList Is Nothing, "貼り付け" & vbTab & "Ctrl+V", "貼り付け"), Sub() PasteIntoTreeFolder(path), ClipboardCanPaste()))
        If Not root Then
            edit.Add(New AppMenuItem("削除" & vbTab & "Delete", Sub() DeleteTreeFolder(path, toRecycleBin:=True)))
            ' メニューが閉じて、フォーカスがサイドバーに戻ってから始める
            edit.Add(New AppMenuItem("名前の変更" & vbTab & "F2", Sub() BeginInvoke(New MethodInvoker(Sub() BeginTreeRename(node)))))
        End If
        Dim groups As New List(Of List(Of AppMenuItem)) From {
            TreeOpenMenuItems(node, path, forAppMenu:=True),
            edit,
            TreePinMenuItems(path),
            New List(Of AppMenuItem) From {New AppMenuItem("プロパティ" & vbTab & "Alt+Enter", Sub() ShowShellProperties(New List(Of String) From {path}))}}
        Dim items As New List(Of AppMenuItem)()
        For Each group As List(Of AppMenuItem) In groups
            If items.Count > 0 Then items.Add(Nothing)
            items.AddRange(group)
        Next
        ' 「その他のオプションを確認」: 項目（ドライブ・共有なら、そのもの）の親に直近に届いているときだけ選べる（UI スレッドで NAS を待たない。M3-28）
        Dim moreText As String = "その他のオプションを確認"
        Dim moreEnabled As Boolean = True
        Dim parent As String = If(FolderPath.GetParent(path), path)
        If Not IsReachableNow(parent) Then
            moreText = "その他のオプションを確認（場所を確かめています）"
            moreEnabled = False
            CheckReachabilityLater(parent)
        End If
        Dim command As Integer
        Dim showShellMenu As Boolean = False
        _showingContextMenu = True
        SetTreeMenuHighlight(node, path, fromDriveList)
        Try
            Using menu As New PopupMenu()
                For index As Integer = 0 To items.Count - 1
                    If items(index) Is Nothing Then
                        menu.AddSeparator()
                    Else
                        menu.Add(index + 1, items(index).Text, items(index).Enabled)
                    End If
                Next
                menu.AddSeparator()
                menu.Add(MoreOptionsCommand, moreText & vbTab & "Shift+F10", moreEnabled)
                command = menu.Track(Handle, position.X, position.Y)
            End Using
            If command <= 0 OrElse IsDisposed Then Return
            If Not TreeNodeStillAt(node, path) Then
                MessageLabel.PlainText = "右クリックした項目がなくなったので、実行しませんでした"
                Return
            End If
            If command = MoreOptionsCommand Then
                ' このメニューの後始末を済ませてから出す
                showShellMenu = True
            Else
                RunTreeMenuAction(node, items(command - 1).Action)
            End If
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ツリーの右クリックメニューを出せなかった・実行できなかった: " & path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "右クリックメニューの項目を実行できませんでした（" & ex.Message & "）"
        Finally
            _showingContextMenu = False
            If Not IsDisposed Then SetTreeMenuHighlight(Nothing, Nothing, fromDriveList)
        End Try
        If showShellMenu AndAlso Not IsDisposed Then ShowTreeShellMenu(node, path, position, extendedVerbs:=False, fromAppMenu:=True, fromDriveList:=fromDriveList)
    End Sub

    ''' <summary>
    ''' ツリーの項目の OS 標準の右クリックメニュー（Shift+右クリック・Shift+F10・「その他のオプションを確認」。02 §5.5）。項目の右クリックと同じく、先頭にアプリの
    ''' 項目（開く群から「開く」「VS Code で開く」を除いたものと、パスのコピー・ピン留め）を足し、フォルダの項目では、アプリで受け持つ動詞（開く・名前の変更・
    ''' 削除・切り取り・コピー）をアプリの処理に回す。ドライブ・共有の項目では、項目そのもののメニューを出し、動詞は OS に任せる（07 §1 の 413。デスクトップ・
    ''' ダウンロードも同じだが、削除・切り取り・名前の変更を外す。M4-259）。直近に
    ''' 届いていない場所・長いパスで出せないときは、Shift で来たならアプリのメニューに回し、アプリのメニューから来たなら知らせるだけ。
    ''' </summary>
    Private Sub ShowTreeShellMenu(node As TreeNode, path As String, position As Point, extendedVerbs As Boolean, fromAppMenu As Boolean,
                                  Optional fromDriveList As ExplorerPane = Nothing)
        If IsDisposed OrElse IsRenaming() OrElse _editingSidebar OrElse _showingContextMenu Then Return
        If Not TreeNodeStillAt(node, path) Then Return
        Dim root As Boolean = IsDriveTreeRoot(node)
        Dim paths As New List(Of String) From {path}
        ' 親に直近に届いていなければ、OS 標準のメニューは出さない（UI スレッドで作るので、つながらない場所で画面が止まらないように。04 §14。M3-28）
        Dim parent As String = If(FolderPath.GetParent(path), path)
        If Not IsReachableNow(parent) Then
            MessageLabel.ShowOwned("場所を確かめています（確かめ終えたら、OS のメニューを出せます）", StatusNoticeOwner.LocationCheck)
            CheckReachabilityLater(parent)
            If Not fromAppMenu Then ShowTreeAppMenu(node, path, position, fromDriveList)
            Return
        End If
        ' アプリの項目は、印を立てる前に組み立てる
        Dim appItems As List(Of AppMenuItem) = TreePinMenuItems(path)
        appItems.AddRange(TreeOpenMenuItems(node, path, forAppMenu:=False))
        _showingContextMenu = True
        SetTreeMenuHighlight(node, path, fromDriveList)
        Dim menu As ShellContextMenu = Nothing
        Dim command As Integer = 0
        Dim showAppMenuAfter As Boolean = False
        Try
            Try
                menu = New ShellContextMenu(Handle, paths, canRename:=Not root, extendedVerbs:=extendedVerbs)
                ' シェルの「パスのコピー」はアプリの項目と重なるので外す（M3-26）
                menu.RemoveVerb("copyaspath")
                ' デスクトップ・ダウンロードは、ドライブと同じく動詞を OS に任せるが、フォルダそのものを動かす項目は外す（02 §5.5。M4-259）
                If root AndAlso _knownFolderPaths.Contains(path) Then
                    For Each moving As String In {"delete", "cut", "rename"}
                        menu.RemoveVerb(moving)
                    Next
                End If
                menu.InsertTopItems(appItems.Select(Function(item, order) New KeyValuePair(Of Integer, String)(AppCommandBase + order, item.Text)).ToList())
                _activeContextMenu = menu
                command = menu.Track(Handle, position.X, position.Y)
            Catch ex As Exception
                ' 見つからない・つながらない・長いパスを扱えない・シェル拡張の失敗など（HRESULT によって例外の型が変わるので、すべて受ける）
                AppServices.Log.Write(LogLevel.Warning, "ツリーの右クリックメニューを出せなかった: " & path, ex)
                If IsDisposed Then Return
                Dim longPathReason As String = ShellPathLimit.Describe(ex, paths)
                If longPathReason IsNot Nothing AndAlso menu Is Nothing Then
                    MessageLabel.PlainText = "OS の右クリックメニューを出せません（" & longPathReason & "）"
                    showAppMenuAfter = Not fromAppMenu
                Else
                    MessageLabel.PlainText = "右クリックメニューを出せませんでした（" & If(longPathReason, ex.Message) & "）"
                End If
                Return
            Finally
                _activeContextMenu = Nothing
            End Try
            If command <= 0 OrElse IsDisposed Then Return
            If Not TreeNodeStillAt(node, path) Then
                MessageLabel.PlainText = "右クリックした項目がなくなったので、実行しませんでした"
                Return
            End If
            If command >= AppCommandBase Then
                RunTreeMenuAction(node, appItems(command - AppCommandBase).Action)
                Return
            End If
            Dim verb As String = menu.VerbOf(command).ToLowerInvariant()
            If Not root Then
                Select Case verb
                    Case "open"
                        PerformSidebarAction(SidebarEntryOf(node), SidebarGesture.Click)
                        Return
                    Case "rename"
                        ' メニューが閉じてから編集を始める
                        BeginInvoke(New MethodInvoker(Sub() BeginTreeRename(node)))
                        Return
                    Case "delete"
                        DeleteTreeFolder(path, toRecycleBin:=True)
                        Return
                    Case "cut", "copy"
                        CopyTreeFolder(path, cut:=verb = "cut")
                        Return
                End Select
            End If
            Dim name As String = If(verb.Length = 0, "（動詞なし " & command.ToString(Globalization.CultureInfo.InvariantCulture) & "）", verb)
            Try
                menu.Invoke(Handle, command, position.X, position.Y)
                AppServices.Log.Write(LogLevel.Info, "ツリーの右クリックメニューの項目を実行した: " & name)
                ' 何も変えない項目（プロパティ・プログラムから開く）では、フォルダを列挙し直さない
                If Not {"properties", "openas"}.Contains(verb) Then ReflectShellCommand(paths, paths)
            Catch ex As Exception When IsUserCancel(ex)
                ' 利用者が取り消した（シェルの確かめで「いいえ」など）
                AppServices.Log.Write(LogLevel.Info, "ツリーの右クリックメニューの項目を取り消した: " & name)
            End Try
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ツリーの右クリックメニューの項目を実行できなかった: " & path, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "項目を実行できませんでした（" & If(ShellPathLimit.Describe(ex, paths), ex.Message) & "）"
        Finally
            _showingContextMenu = False
            If menu IsNot Nothing Then menu.Dispose()
            If Not IsDisposed Then SetTreeMenuHighlight(Nothing, Nothing, fromDriveList)
        End Try
        If showAppMenuAfter AndAlso Not IsDisposed Then ShowTreeAppMenu(node, path, position, fromDriveList)
    End Sub

End Class
