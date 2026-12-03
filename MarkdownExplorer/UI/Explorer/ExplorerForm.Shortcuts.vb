Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの M1 の範囲のショートカット（03 §5.1、M1-98）。キーが効く場所の規則（03 §5）に従い、フォームの ProcessCmdKey から呼ぶ。
Partial Public Class ExplorerForm

    ''' <summary>
    ''' M1 の範囲のショートカット（03 §5.1）。処理したら True。
    ''' Ctrl+F／Ctrl+E／F3: 検索ボックスへ（文字を全選択）。Ctrl+1〜4: 検索モード。Ctrl+Shift+F: 検索範囲の切替。Alt+D／Ctrl+L／F4: アドレスバーを編集。
    ''' Ctrl+W: ウィンドウを閉じる。Ctrl+A: 一覧ですべて選ぶ（一覧にフォーカスがあるときだけ。テキスト入力では、その場の動作）。Ctrl+,: 設定（M1-99）。
    ''' </summary>
    Private Function ProcessShortcutKey(keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.Control Or Keys.F, Keys.Control Or Keys.E, Keys.F3
                FocusSearchBox()
                Return True
            Case Keys.Control Or Keys.D1
                SetSearchMode(SearchMode.All)
                Return True
            Case Keys.Control Or Keys.D2
                SetSearchMode(SearchMode.Folders)
                Return True
            Case Keys.Control Or Keys.D3
                SetSearchMode(SearchMode.Files)
                Return True
            Case Keys.Control Or Keys.D4
                SetSearchMode(SearchMode.Markdown)
                Return True
            Case Keys.Control Or Keys.Shift Or Keys.F
                ' 全体 ⇔ このフォルダ以下（範囲が変わったときの検索し直しは、選択の変更の通知で行う）
                ScopeComboBox.SelectedIndex = If(ScopeComboBox.SelectedIndex = 1, 0, 1)
                Return True
            Case Keys.Alt Or Keys.D, Keys.Control Or Keys.L, Keys.F4
                ' F4 は、範囲のコンボボックスでは一覧を開くキーなので、そこでは任せる
                If keyData = Keys.F4 AndAlso ScopeComboBox.Focused Then Return False
                BeginAddressEdit()
                Return True
            Case Keys.Control Or Keys.W
                Close()
                Return True
            Case Keys.Control Or Keys.Oemcomma
                ' 設定ウィンドウ（02 §10、M1-99）
                OpenSettings()
                Return True
            Case Keys.Control Or Keys.A
                If Not ItemList.Focused Then Return False
                SelectAllItems()
                Return True
        End Select
        Return False
    End Function

    ''' <summary>設定ウィンドウを開く（1 つだけ。ホストが開いて数える）。</summary>
    Private Sub OpenSettings()
        Dim host As HostForm = My.Application.Host
        If host IsNot Nothing Then host.OpenSettingsWindow()
    End Sub

    Private Sub SettingsButton_Click(sender As Object, e As EventArgs) Handles SettingsButton.Click
        OpenSettings()
    End Sub

    ''' <summary>検索ボックスへ移り、文字を全選択する（標準エクスプローラと同じ。続けて打つと置き換わる）。</summary>
    Private Sub FocusSearchBox()
        SearchBox.Focus()
        SearchBox.SelectAll()
    End Sub

    ''' <summary>一覧の項目をすべて選ぶ（1 回のメッセージで。見出しの行は選ばない）。</summary>
    Private Sub SelectAllItems()
        If ItemList.VirtualListSize = 0 Then Return
        NativeMethods.SetListViewSelection(ItemList.Handle, -1, True)
        DeselectHeaderRows(0, ItemList.VirtualListSize - 1)
    End Sub

    ''' <summary>
    ''' 1 件ずつの選択の変更（クリック・Ctrl+クリック・Shift+↓ など）でも、見出しの行は選ばない（範囲の変更は VirtualItemsSelectionRangeChanged で外す。
    ''' 見出しの行は「選べず、開けない」。07 §1 #75）。
    ''' </summary>
    Private Sub ItemList_ItemSelectionChanged(sender As Object, e As ListViewItemSelectionChangedEventArgs) Handles ItemList.ItemSelectionChanged
        If e.IsSelected Then DeselectHeaderRows(e.ItemIndex, e.ItemIndex)
    End Sub

    ''' <summary>検索結果・候補の表示で、start〜finish に入った見出しの行（候補表示の「よく使う」など）の選択を外す。フォルダ表示では何もしない。</summary>
    Private Sub DeselectHeaderRows(start As Integer, finish As Integer)
        If Not IsShowingResults Then Return
        For index As Integer = Math.Max(0, start) To Math.Min(finish, _resultRows.Count - 1)
            If _resultRows(index).Kind = SearchRowKind.Header Then NativeMethods.SetListViewSelection(ItemList.Handle, index, False)
        Next
    End Sub

    ''' <summary>フォルダ表示で、フォーカスのあるフォルダ（フォルダへのショートカットを除く）を新しいウィンドウで開く（Ctrl+Enter。中クリックと同じ）。</summary>
    Private Sub OpenFocusedFolderInNewWindow()
        Dim focused As ListViewItem = ItemList.FocusedItem
        If focused Is Nothing OrElse Not focused.Selected OrElse focused.Index >= _contents.Entries.Count Then Return
        Dim entry As FileEntry = _contents.Entries(focused.Index)
        If OpenAction.For(entry) = OpenActionKind.Navigate Then OpenNewWindow(IO.Path.Combine(_contents.Path, entry.Name), NavigationSource.List)
    End Sub

End Class
