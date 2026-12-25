Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウのショートカット（03 §5.1、M1-98）。キーが効く場所の規則（03 §5）に従い、フォームの ProcessCmdKey と、プレビューの WebView2 の
' KeyDown（M2-04）から呼ぶ。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' ウィンドウのどこにフォーカスがあっても効くキー（03 §5 の「上記以外の、表にあるキー」）の処理。当てはまらなければ Nothing。判定はすぐ行い、
    ''' 処理は返したものを呼んで行う（プレビューの WebView2 からは、後に回して呼ぶ。04 §7）。
    ''' Ctrl+F／Ctrl+E／F3: 検索ボックスへ（文字を全選択）。Ctrl+1〜5: 検索モード（すべて・フォルダ・ファイル・Markdown・本文）。Ctrl+Shift+F: 検索範囲の切替。Ctrl+Shift+L: フルパス照合の切替（M4-192）。
    ''' Alt+D／Ctrl+L／F4: アドレスバーを編集。
    ''' Ctrl+W: タブを閉じる（最後のタブならウィンドウを閉じる）。Ctrl+T: 新しいタブ。Ctrl+Tab／Ctrl+PageDown・Ctrl+Shift+Tab／Ctrl+PageUp: 次・前のタブ（M4-19）。Ctrl+A: 一覧ですべて選ぶ（一覧にフォーカスがあるときだけ。テキスト入力・プレビューでは、その場の動作）。Ctrl+,: 設定（M1-99）。
    ''' Alt+←／→／↑: 戻る・進む・上へ。Ctrl+H: 隠しの表示の切替。Ctrl+Shift+P: クイックアクセスにピン留め・外す。Ctrl+N: 新しいウィンドウ。F5: 読み直す。
    ''' Alt+P: プレビューペインの表示の切替（M2-29a）。Ctrl+B: サイドバーの表示の切替（M4-88）。Ctrl+Shift+N: 新しいフォルダ（M3-17）。Ctrl+Shift+C: パスのコピー（M3-19）。Ctrl+Shift+T: ターミナルで開く（M3-21）。
    ''' F6／Shift+F6: 次・前のペインをアクティブにする（ペインが 2 つ以上のときだけ。M4-173）。
    ''' </summary>
    Private Function WindowKeyAction(keyData As Keys) As MethodInvoker
        Select Case keyData
            Case Keys.Control Or Keys.F, Keys.Control Or Keys.E, Keys.F3
                Return AddressOf FocusSearchBox
            Case Keys.Control Or Keys.D1
                Return Sub() SetSearchMode(SearchMode.All)
            Case Keys.Control Or Keys.D2
                Return Sub() SetSearchMode(SearchMode.Folders)
            Case Keys.Control Or Keys.D3
                Return Sub() SetSearchMode(SearchMode.Files)
            Case Keys.Control Or Keys.D4
                Return Sub() SetSearchMode(SearchMode.Markdown)
            Case Keys.Control Or Keys.D5
                Return Sub() SetSearchMode(SearchMode.Body)
            Case Keys.Control Or Keys.Shift Or Keys.F
                ' 全体 → このフォルダ以下 → このフォルダ直下 → 全体の順に回す（範囲が変わったときの検索し直しと、前回の範囲を覚えるのは、選択の変更の通知で行う）
                Return Sub() ScopeComboBox.SelectedIndex = (Math.Max(0, ScopeComboBox.SelectedIndex) + 1) Mod ScopeComboBox.Items.Count
            Case Keys.Control Or Keys.Shift Or Keys.L
                ' フルパス照合の切替（検索バーの [P] と同じ。02 §3.4。07 §4 の 11。M4-192）
                Return AddressOf ToggleFullPathMatch
            Case Keys.Alt Or Keys.D, Keys.Control Or Keys.L, Keys.F4
                ' F4 は、範囲のコンボボックスでは一覧を開くキーなので、そこでは任せる
                If keyData = Keys.F4 AndAlso ScopeComboBox.Focused Then Return Nothing
                Return AddressOf BeginAddressEdit
            Case Keys.Control Or Keys.W
                ' タブを閉じる（最後のタブならウィンドウを閉じる。02 §5.1、M4-19）
                Return Sub() CloseTab(CurrentTab)
            Case Keys.Control Or Keys.T
                Return AddressOf OpenNewTab
            Case Keys.F6, Keys.Shift Or Keys.F6
                ' 次／前のペイン（ペインが 1 つなら何もしない。02 §5.1。M4-173）
                If CurrentTab.Panes.Count < 2 Then Return Nothing
                Dim forward As Boolean = keyData = Keys.F6
                Return Sub() ActivateAdjacentPane(forward)
            Case Keys.Control Or Keys.Tab, Keys.Control Or Keys.PageDown
                Return Sub() SwitchToAdjacentTab(True)
            Case Keys.Control Or Keys.Shift Or Keys.Tab, Keys.Control Or Keys.PageUp
                Return Sub() SwitchToAdjacentTab(False)
            Case Keys.Control Or Keys.Oemcomma
                ' 設定ウィンドウ（02 §10、M1-99）
                Return AddressOf OpenSettings
            Case Keys.Control Or Keys.A
                If Not ActivePane.List.Focused Then Return Nothing
                Return AddressOf SelectAllItems
            Case Keys.Alt Or Keys.Left
                Return AddressOf GoBack
            Case Keys.Alt Or Keys.Right
                Return AddressOf GoForward
            Case Keys.Alt Or Keys.Up
                Return AddressOf GoUp
            Case Keys.Control Or Keys.H
                Return AddressOf ToggleHidden
            Case Keys.Control Or Keys.Shift Or Keys.P
                ' ピン留め・解除（02 §4.2、M1-93）
                Return AddressOf TogglePinForSelection
            Case Keys.Control Or Keys.Shift Or Keys.E
                ' 外部エディタで開く（02 §8、M2-54）
                Return AddressOf OpenSelectionInEditor
            Case Keys.Control Or Keys.N
                ' 標準エクスプローラと同じく、今のフォルダを新しいウィンドウで開く（タブを切り替えて読み込んでいる間は、切り替え先のタブのフォルダ）
                Return Sub()
                           Dim folder As String = PaneFolder(ActivePane)
                           OpenNewWindow(If(String.IsNullOrEmpty(folder), Nothing, folder))
                       End Sub
            Case Keys.Control Or Keys.Shift Or Keys.C
                ' パスのコピー（02 §5.4。ファイル操作のキーではないので、どこでも効く。対象の決め方はピン留めと同じ。M3-19）
                Return AddressOf CopySelectionPaths
            Case Keys.Control Or Keys.Shift Or Keys.T
                ' ターミナルで開く（02 §5.4。ファイル操作のキーではないので、どこでも効く。M3-21）
                Return AddressOf OpenTerminal
            Case Keys.Control Or Keys.Shift Or Keys.N
                ' 新しいフォルダ（02 §5.4。ファイル操作のキーではないので、どこでも効く。03 §5。M3-17）
                Return AddressOf CreateNewFolder
            Case Keys.F5
                Return AddressOf Reload
            Case Keys.Alt Or Keys.P
                ' プレビューペインの表示の切替（02 §6.1、03 §5.1。M2-29a）
                Return AddressOf TogglePreviewPane
            Case Keys.Control Or Keys.B
                ' サイドバーの表示の切替（02 §4.1、03 §5.1。ビューワのファイルパネルと同じキー。M4-88）
                Return AddressOf ToggleSidebar
        End Select
        Return Nothing
    End Function

    ''' <summary>
    ''' F5（03 §5.1）。検索結果なら検索し直し、候補なら作り直す（M1-85・M1-86）。フォルダなら一覧を読み直し、索引にも反映する（読み直した後の閲覧時補正。
    ''' 02 §2.5、M1-59）。ドライブの一覧なら、ドライブを並べ直して空きを問い合わせ直す（02 §5.7。M4-271）。どれでも、サイドバーのツリーで開いているフォルダを
    ''' すべて読み直す（02 §4.1。M4-161）。
    ''' </summary>
    Private Sub Reload()
        RefreshOpenSidebarFolders()
        ' ドライブの一覧なら、ドライブを並べ直してから、すべての空きを問い合わせ直す（LoadDrives が問い合わせ、出している一覧も作り直す。開いたツリーは、
        ' 上で読み直したので畳まない。02 §5.7。M4-271）
        If ActivePane.IsShowingDrives Then
            LoadDrives(keepRemovableTrees:=True)
            Return
        End If
        RefreshDriveSpaces(TimeSpan.Zero)
        If ActivePane.IsShowingResults Then
            RunSearch(ActivePane)
        ElseIf ActivePane.ContentsIncomplete AndAlso ActivePane.LoadCancellation IsNot Nothing AndAlso Not ActivePane.LoadIsRefresh Then
            ' 途中まで出しているフォルダは、読み込みを止めずに、読み終えた後で読み直す（02 §5.2）
            ActivePane.ChangedWhileLoading = True
            MessageLabel.PlainText = LoadingReloadNotice
        ElseIf Not ActivePane.TabShown Then
            ' タブを出し直している途中（一覧は空）。読み込んでいなければ、履歴の今の項目へ移る（読み込み中なら、その読み込みが出す。M4-184）
            Dim folder As String = PaneFolder(ActivePane)
            If ActivePane.LoadCancellation Is Nothing AndAlso Not String.IsNullOrEmpty(folder) Then LoadFolder(ActivePane, New FolderLoad(folder))
        ElseIf Not String.IsNullOrEmpty(ActivePane.Contents.Path) Then
            ' zip の中なら、目録を読み直す（覚えた目録を使わない。02 §5.6。M4-106）
            If ActivePane.Archive IsNot Nothing Then AppServices.ZipCatalogs.Forget(ActivePane.Archive.ZipPath)
            LoadFolder(ActivePane, New FolderLoad(ActivePane.Contents.Path) With {.Refresh = True, .Force = True})
        End If
    End Sub

    ''' <summary>設定ウィンドウを開く（1 つだけ。ホストが開いて数える）。</summary>
    Private Sub OpenSettings()
        Dim host As HostForm = My.Application.Host
        If host IsNot Nothing Then host.OpenSettingsWindow()
    End Sub

    Private Sub SettingsButton_Click(sender As Object, e As EventArgs) Handles SettingsButton.Click
        OpenSettings()
    End Sub

    ''' <summary>ツールバーの再読み込み（F5 と同じ。03 §1.1。M1-09 から処理がなく、押しても何も起きなかった。M4 の 2 回目の区切りのレビューの指摘）。</summary>
    Private Sub RefreshButton_Click(sender As Object, e As EventArgs) Handles RefreshButton.Click
        Reload()
    End Sub

    ''' <summary>検索ボックスへ移り、文字を全選択する（標準エクスプローラと同じ。続けて打つと置き換わる）。</summary>
    Private Sub FocusSearchBox()
        SearchBox.Focus()
        SearchBox.SelectAll()
    End Sub

    ''' <summary>一覧の項目をすべて選ぶ（1 回のメッセージで。見出しの行は選ばない）。</summary>
    Private Sub SelectAllItems()
        If ActivePane.List.VirtualListSize = 0 Then Return
        NativeMethods.SetListViewSelection(ActivePane.List.Handle, -1, True)
        DeselectHeaderRows(ActivePane, 0, ActivePane.List.VirtualListSize - 1)
        If ActivePane.ContentsIncomplete AndAlso Not ActivePane.IsShowingResults Then
            MessageLabel.PlainText = String.Format("読み込み中なので、ここまでに読めた {0:N0} 個の項目を選びました", ActivePane.RowCount)
        End If
    End Sub

    ''' <summary>
    ''' 1 件ずつの選択の変更（クリック・Ctrl+クリック・Shift+↓ など）でも、見出しの行は選ばない（範囲の変更は VirtualItemsSelectionRangeChanged で外す。
    ''' 見出しの行は「選べず、開けない」。07 §1 #75）。
    ''' </summary>
    Private Sub ItemList_ItemSelectionChanged(sender As Object, e As ListViewItemSelectionChangedEventArgs) Handles ItemList1.ItemSelectionChanged, ItemList2.ItemSelectionChanged, ItemList3.ItemSelectionChanged
        If Not e.IsSelected Then Return
        Dim pane As ExplorerPane = PaneOf(sender)
        DeselectHeaderRows(pane, e.ItemIndex, e.ItemIndex)
    End Sub

    ''' <summary>検索結果・候補の表示で、start〜finish に入った見出しの行（候補表示の「よく使う」など）の選択を外す。フォルダ表示では何もしない。</summary>
    Private Sub DeselectHeaderRows(pane As ExplorerPane, start As Integer, finish As Integer)
        If Not pane.IsShowingResults Then Return
        For index As Integer = Math.Max(0, start) To Math.Min(finish, pane.ResultRows.Count - 1)
            If pane.ResultRows(index).Kind = SearchRowKind.Header Then NativeMethods.SetListViewSelection(pane.List.Handle, index, False)
        Next
    End Sub

    ''' <summary>
    ''' フォルダ表示で、フォーカスのある項目を新しいタブ・ビューワで開く（Ctrl+Enter。中クリックと同じ）。フォルダと zip は新しいタブ（後ろ。M4-20・M4-106）、
    ''' Markdown は新しいビューワで開く（M3-00h。10MB を超えるものは確かめる）。フォルダへのショートカット・ほかのファイルには何もしない。
    ''' </summary>
    Private Sub OpenFocusedItemInNewTab()
        ' ドライブの一覧の行は、そのドライブ・共有を新しいタブ（後ろ）で開く（利用は、サイドバーのドライブの項目と同じく数える。02 §5.7。M4-273）
        If ActivePane.IsShowingDrives Then
            Dim root As String = FocusedDriveRoot(ActivePane)
            If root IsNot Nothing Then OpenFolderInNewTab(root, NavigationSource.Drive)
            Return
        End If
        Dim focused As ListViewItem = ActivePane.List.FocusedItem
        If focused Is Nothing OrElse Not focused.Selected OrElse focused.Index >= ActivePane.Contents.Entries.Count Then Return
        Dim entry As FileEntry = ActivePane.Contents.Entries(focused.Index)
        OpenEntryElsewhere(IO.Path.Combine(ActivePane.Contents.Path, entry.Name), entry, newTab:=True)
    End Sub

End Class
