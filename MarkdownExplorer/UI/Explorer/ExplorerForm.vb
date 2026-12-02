Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform

''' <summary>
''' エクスプローラウィンドウ（03 §1）。配置はデザイナ（ExplorerForm.Designer.vb）にあり、ここにはイベントの処理と表示のロジックだけを書く。
''' 中身（検索、サイドバーなど）は、M1 の各タスクで足していく。
''' </summary>
Public Class ExplorerForm

    Private ReadOnly _enumerator As IDirectoryEnumerator = New Win32DirectoryEnumerator()
    Private _contents As New FolderContents("", New List(Of FileEntry)())
    Private _loadCancellation As CancellationTokenSource
    ''' <summary>フォルダの移動のたびに上げる。待っている間に利用者が別のフォルダへ移ったら、古い操作の結果で移動しないために使う。</summary>
    Private _navigationVersion As Integer

    ' アイコン（M1-12）: 拡張子ごとのキャッシュと、ファイルごとに取ったもの
    Private ReadOnly _keyIcons As New Dictionary(Of String, ShellIconInfo)(StringComparer.Ordinal)
    Private ReadOnly _fileIcons As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _pendingFileIcons As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _fileIconLoader As PerFileIconLoader

    ' 並べ替え（M1-13）。_sortVersion は、列見出しを続けてクリックしたときに古い並べ替えの結果を捨てるためのもの
    Private _sortColumn As SortColumn = SortColumn.Name
    Private _sortDescending As Boolean
    Private _sortVersion As Integer

    ' DPI に合わせる配置（M1-01b）。WinForms（.NET Framework 4.8）は、一覧の列の幅と分割の位置を DPI に合わせて広げないので、
    ' 96 DPI での値（デザイナの値と、利用者が変えた後の値）を持っておき、起動時と DPI が変わったときに合わせ直す
    Private _logicalColumnWidths As Integer()
    Private _logicalSidebarWidth As Integer
    Private _logicalPreviewWidth As Integer
    Private _applyingDpiLayout As Boolean

    ''' <summary>最初に開くフォルダ（Nothing なら %USERPROFILE%）。表示する前にホストが設定する。</summary>
    Friend Property InitialFolder As String

    ''' <summary>表示中のフォルダ。</summary>
    Friend ReadOnly Property CurrentFolder As String
        Get
            Return _contents.Path
        End Get
    End Property

    Private Sub ExplorerForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 検索の範囲は「全体」から始める（03 §1.1 の (2)）
        ScopeComboBox.SelectedIndex = 0
        ShellIcons.AttachSmallImageList(ItemList)
        _fileIconLoader = New PerFileIconLoader(AddressOf FileIconLoaded)
        UpdateSortArrow()
        ' デザイナの列の幅と分割の位置は 96 DPI での値。フォームの自動拡大（AutoScaleMode.Dpi）はこれらを広げないので、ここで合わせる
        _logicalColumnWidths = ItemList.Columns.Cast(Of ColumnHeader)().Select(Function(column) column.Width).ToArray()
        _logicalSidebarWidth = MainSplit.SplitterDistance
        _logicalPreviewWidth = ContentSplit.Panel2.Width
        ApplyDpiLayout()
        NavigateTo(If(InitialFolder, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
    End Sub

    ''' <summary>
    ''' DPI が変わった（拡大率の違うモニターへ移った）。フォームの拡大は WinForms が行うので、その後で列の幅と分割の位置を合わせる。
    ''' このイベントは WinForms が拡大する前に来るので、拡大の途中の幅を利用者の変更として覚えないように、合わせ終わるまで止める。
    ''' </summary>
    Private Sub ExplorerForm_DpiChanged(sender As Object, e As DpiChangedEventArgs) Handles MyBase.DpiChanged
        If _logicalColumnWidths Is Nothing Then Return
        _applyingDpiLayout = True
        BeginInvoke(New MethodInvoker(AddressOf ApplyDpiLayout))
    End Sub

    ''' <summary>列の幅と分割の位置を、今の DPI に合わせる。</summary>
    Private Sub ApplyDpiLayout()
        _applyingDpiLayout = True
        Try
            ' 列は今は固定。実行時に列を足すとき（列の表示の切り替えなど）は、_logicalColumnWidths も作り直す
            For index As Integer = 0 To Math.Min(ItemList.Columns.Count, _logicalColumnWidths.Length) - 1
                ItemList.Columns(index).Width = ToDevice(_logicalColumnWidths(index))
            Next
            SetSplitterDistance(MainSplit, ToDevice(_logicalSidebarWidth))
            SetSplitterDistance(ContentSplit, ContentSplit.Width - ContentSplit.SplitterWidth - ToDevice(_logicalPreviewWidth))
        Finally
            _applyingDpiLayout = False
        End Try
    End Sub

    ''' <summary>分割の位置を、両側の最小の幅に収めて設定する（収まらないほど狭ければ変えない）。</summary>
    Private Shared Sub SetSplitterDistance(split As SplitContainer, distance As Integer)
        Dim maximum As Integer = split.Width - split.SplitterWidth - split.Panel2MinSize
        If maximum < split.Panel1MinSize Then Return
        split.SplitterDistance = Math.Max(split.Panel1MinSize, Math.Min(distance, maximum))
    End Sub

    Private Function ToDevice(logical As Integer) As Integer
        Return CInt(Math.Round(logical * DeviceDpi / 96.0))
    End Function

    Private Function ToLogical(device As Integer) As Integer
        Return CInt(Math.Round(device * 96.0 / DeviceDpi))
    End Function

    ' 利用者が列の幅や分割の位置を変えたら、96 DPI での値として覚える（DPI が変わったときと、M1-25 で保存するときに使う）
    Private Sub ItemList_ColumnWidthChanged(sender As Object, e As ColumnWidthChangedEventArgs) Handles ItemList.ColumnWidthChanged
        If _applyingDpiLayout OrElse _logicalColumnWidths Is Nothing OrElse e.ColumnIndex >= _logicalColumnWidths.Length Then Return
        _logicalColumnWidths(e.ColumnIndex) = ToLogical(ItemList.Columns(e.ColumnIndex).Width)
    End Sub

    Private Sub MainSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles MainSplit.SplitterMoved
        If _applyingDpiLayout OrElse _logicalColumnWidths Is Nothing Then Return
        _logicalSidebarWidth = ToLogical(MainSplit.SplitterDistance)
    End Sub

    Private Sub ContentSplit_SplitterMoved(sender As Object, e As SplitterEventArgs) Handles ContentSplit.SplitterMoved
        If _applyingDpiLayout OrElse _logicalColumnWidths Is Nothing Then Return
        _logicalPreviewWidth = ToLogical(ContentSplit.Panel2.Width)
    End Sub

    ''' <summary>
    ''' フォルダを開く（M1-11）。列挙は UI スレッドの外で行い、前の読み込みは取り消す。
    ''' 開けない（アクセス拒否・ない・切断）ときは、記録してステータスバーに出す。
    ''' </summary>
    Friend Async Sub NavigateTo(path As String)
        _navigationVersion += 1
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        Dim source As New CancellationTokenSource()
        _loadCancellation = source
        Dim watch As Stopwatch = Stopwatch.StartNew()
        ItemCountLabel.Text = "読み込み中…"
        Try
            Dim contents As FolderContents = Await Task.Run(Function() FolderContents.Load(_enumerator, path, False, source.Token))
            If source.IsCancellationRequested Then Return
            ' 読んだ直後は名前の昇順。ほかの順で表示しているなら、その順に並べ替える
            Dim column As SortColumn = _sortColumn
            Dim descending As Boolean = _sortDescending
            If column <> SortColumn.Name OrElse descending Then
                contents = Await SortAsync(contents, column, descending)
                If source.IsCancellationRequested Then Return
            End If
            ShowContents(contents)
            ' 並べ替えている間に列見出しがクリックされていたら、その順に並べ直す
            If column <> _sortColumn OrElse descending <> _sortDescending Then ResortCurrent()
            ' 01 §7.1 の「フォルダ表示」の測り方（移動の操作 → 一覧に全項目が並ぶ）に合わせて、描き終えるまでを測る
            ItemList.Update()
            AppServices.Log.Write(LogLevel.Debug, String.Format("フォルダを表示した: {0}、{1:N0} 件、{2:F0} ms", path, contents.Entries.Count, watch.Elapsed.TotalMilliseconds))
        Catch ex As OperationCanceledException
            ' 新しい移動に取って代わられた
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is ArgumentException
            ' 想定内（アクセス拒否・ない・切断・パスの形が不正）。標準エクスプローラと同じく、前のフォルダの表示のまま知らせる
            If source.IsCancellationRequested Then Return
            AppServices.Log.Write(LogLevel.Warning, "フォルダを開けなかった: " & path, ex)
            ShowError(path, ex)
        Catch ex As Exception
            ' 想定外。記録して知らせ、「読み込み中」のままにしない（利用者の操作なので、アプリは止めない）
            If source.IsCancellationRequested Then Return
            AppServices.Log.Write(LogLevel.Error, "フォルダを開く途中で想定外のエラー: " & path, ex)
            ShowError(path, ex)
        Finally
            If _loadCancellation Is source Then _loadCancellation = Nothing
            source.Dispose()
        End Try
    End Sub

    ''' <summary>開けなかったことをステータスバーに出す。一覧と表示中のフォルダ（CurrentFolder）は前のままにする。</summary>
    Private Sub ShowError(path As String, ex As Exception)
        ItemCountLabel.Text = String.Format("{0:N0} 個の項目", _contents.Entries.Count)
        IndexStatusLabel.Text = "開けません: " & path & "（" & ex.Message & "）"
    End Sub

    Private Sub ShowContents(contents As FolderContents)
        ' 仮想リストは、項目の数が変わっても選択の番号を残すので、別のフォルダの項目が選ばれたままにならないように消す
        ItemList.SelectedIndices.Clear()
        IndexStatusLabel.Text = ""
        ' ファイルごとのアイコンは、フォルダを移るたびに取り直す（前のフォルダの要求を捨て、失敗した結果も残さない）
        _fileIcons.Clear()
        _pendingFileIcons.Clear()
        If _fileIconLoader IsNot Nothing Then _fileIconLoader.Reset()
        _contents = contents
        Text = If(String.IsNullOrEmpty(contents.Path), "MarkdownExplorer", IO.Path.GetFileName(contents.Path.TrimEnd("\"c)) & " - MarkdownExplorer")
        If Text.StartsWith(" - ", StringComparison.Ordinal) Then Text = contents.Path & Text
        ItemList.VirtualListSize = contents.Entries.Count
        ItemList.Invalidate()
        ItemCountLabel.Text = String.Format("{0:N0} 個の項目", contents.Entries.Count)
    End Sub

    ''' <summary>仮想リストの 1 行を作る（見えている行だけが呼ばれる）。</summary>
    Private Sub ItemList_RetrieveVirtualItem(sender As Object, e As RetrieveVirtualItemEventArgs) Handles ItemList.RetrieveVirtualItem
        Dim entry As FileEntry = _contents.Entries(e.ItemIndex)
        Dim key As String = IconKey.ForEntry(entry)
        Dim keyInfo As ShellIconInfo = KeyInfoFor(entry, key)
        Dim item As New ListViewItem(entry.Name) With {.ImageIndex = If(key IsNot Nothing, keyInfo.Index, PerFileIconIndex(entry, keyInfo))}
        item.SubItems.Add(If(entry.LastWriteTimeUtc = DateTime.MinValue, "", entry.LastWriteTimeUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")))
        item.SubItems.Add(keyInfo.TypeName)
        item.SubItems.Add(FolderContents.FormatSize(entry))
        e.Item = item
    End Sub

    ''' <summary>
    ''' 項目の、拡張子ごとのアイコンと種類の名前。key は <see cref="IconKey.ForEntry"/> の結果で、Nothing（ファイルごとに違う種類）なら
    ''' 拡張子のものを返す（種類の名前は、ファイルごとに違う種類でも拡張子のものを出す）。
    ''' </summary>
    Private Function KeyInfoFor(entry As FileEntry, key As String) As ShellIconInfo
        Return IconForKey(If(key, IO.Path.GetExtension(entry.Name).ToLowerInvariant()))
    End Function

    ''' <summary>
    ''' 拡張子ごとのアイコンと種類の名前（キャッシュ。ファイルに触れずに OS から取るので、UI スレッドで呼んでよい）。
    ''' </summary>
    Private Function IconForKey(key As String) As ShellIconInfo
        Dim info As ShellIconInfo = Nothing
        If Not _keyIcons.TryGetValue(key, info) Then
            info = ShellIcons.ForKey(key)
            _keyIcons(key) = info
        End If
        Return info
    End Function

    ''' <summary>
    ''' ファイルごとに違う種類（実行ファイル・ショートカットなど）のアイコンの番号。取れるまで拡張子のアイコンを出し、
    ''' 別のスレッドで取ったら描き直す（04 §9。クラウドのみのファイルは IconKey が拡張子のキーを返すので、ここには来ない）。
    ''' </summary>
    Private Function PerFileIconIndex(entry As FileEntry, keyInfo As ShellIconInfo) As Integer
        Dim fullPath As String = IO.Path.Combine(_contents.Path, entry.Name)
        Dim index As Integer
        If _fileIcons.TryGetValue(fullPath, index) Then Return If(index >= 0, index, keyInfo.Index)
        If _pendingFileIcons.Add(fullPath) Then _fileIconLoader.Request(fullPath)
        Return keyInfo.Index
    End Function

    Private Sub FileIconLoaded(path As String, index As Integer)
        _pendingFileIcons.Remove(path)
        _fileIcons(path) = index
        ItemList.Invalidate()
    End Sub

    ''' <summary>
    ''' 列見出しのクリックで並べ替える（M1-13）。同じ列なら向きを変える。別の列は昇順から（更新日時だけは、新しいものを探すことが多いので新しい順から）。
    ''' フォルダは、どの順でもファイルより前に置く（<see cref="FolderSort"/>）。
    ''' </summary>
    Private Sub ItemList_ColumnClick(sender As Object, e As ColumnClickEventArgs) Handles ItemList.ColumnClick
        Dim column As SortColumn = SortColumnOf(ItemList.Columns(e.Column))
        If column = _sortColumn Then
            _sortDescending = Not _sortDescending
        Else
            _sortColumn = column
            _sortDescending = column = SortColumn.Modified
        End If
        UpdateSortArrow()
        ResortCurrent()
    End Sub

    Private Function SortColumnOf(header As ColumnHeader) As SortColumn
        If header Is ModifiedColumn Then Return SortColumn.Modified
        If header Is TypeColumn Then Return SortColumn.Type
        If header Is SizeColumn Then Return SortColumn.Size
        Return SortColumn.Name
    End Function

    Private Function HeaderOf(column As SortColumn) As ColumnHeader
        Select Case column
            Case SortColumn.Modified
                Return ModifiedColumn
            Case SortColumn.Type
                Return TypeColumn
            Case SortColumn.Size
                Return SizeColumn
            Case Else
                Return NameColumn
        End Select
    End Function

    Private Sub UpdateSortArrow()
        ListViewSortArrow.Apply(ItemList, HeaderOf(_sortColumn), _sortDescending)
    End Sub

    ''' <summary>
    ''' contents を並べ替える。並べ替えは UI スレッドの外で行う（項目の多いフォルダでも画面を止めない）。
    ''' 種類の名前は OS から取るので、先に UI スレッドで項目ごとに引いておく（キャッシュは UI スレッドだけで使う）。
    ''' </summary>
    Private Async Function SortAsync(contents As FolderContents, column As SortColumn, descending As Boolean) As Task(Of FolderContents)
        Dim typeName As Func(Of FileEntry, String) = Nothing
        If column = SortColumn.Type Then
            ' FileEntry は参照で比べる（同じ中身の項目でも別のもの）
            Dim names As New Dictionary(Of FileEntry, String)(contents.Entries.Count)
            For Each entry As FileEntry In contents.Entries
                names(entry) = KeyInfoFor(entry, IconKey.ForEntry(entry)).TypeName
            Next
            typeName = Function(entry) names(entry)
        End If
        Return Await Task.Run(Function() contents.Sorted(column, descending, typeName))
    End Function

    ''' <summary>表示中の中身を、今の並べ替えの順に並べ直す。選択とフォーカスは同じ項目に残す。</summary>
    Private Async Sub ResortCurrent()
        _sortVersion += 1
        Dim version As Integer = _sortVersion
        Dim contents As FolderContents = _contents
        Dim sorted As FolderContents
        Try
            sorted = Await SortAsync(contents, _sortColumn, _sortDescending)
        Catch ex As Exception
            ' 想定外。記録して知らせ、一覧は前の順のままにする（利用者の操作なので、アプリは止めない）
            AppServices.Log.Write(LogLevel.Error, "並べ替えの途中で想定外のエラー: " & contents.Path, ex)
            If version = _sortVersion Then IndexStatusLabel.Text = "並べ替えられません（" & ex.Message & "）"
            Return
        End Try
        ' 並べ替えている間に、別の並べ替えやフォルダの移動があったら捨てる
        If version <> _sortVersion OrElse contents IsNot _contents Then Return
        Dim selected As New List(Of FileEntry)()
        For Each index As Integer In ItemList.SelectedIndices
            selected.Add(contents.Entries(index))
        Next
        Dim focusedItem As ListViewItem = ItemList.FocusedItem
        Dim focused As FileEntry = If(focusedItem IsNot Nothing, contents.Entries(focusedItem.Index), Nothing)
        _contents = sorted
        Dim positions As New Dictionary(Of FileEntry, Integer)(sorted.Entries.Count)
        For index As Integer = 0 To sorted.Entries.Count - 1
            positions(sorted.Entries(index)) = index
        Next
        ItemList.BeginUpdate()
        Try
            ItemList.SelectedIndices.Clear()
            For Each entry As FileEntry In selected
                ItemList.SelectedIndices.Add(positions(entry))
            Next
            If focused IsNot Nothing Then
                Dim focusedIndex As Integer = positions(focused)
                ItemList.Items(focusedIndex).Focused = True
                ItemList.EnsureVisible(focusedIndex)
            End If
        Finally
            ItemList.EndUpdate()
        End Try
        ItemList.Invalidate()
    End Sub

    ''' <summary>
    ''' ダブルクリック／Enter で開く（02 §5.3、M1-14）。フォーカスのある項目（選ばれているもの）を 1 つだけ開く
    ''' （複数を選んでいても、アプリをまとめて起こさない。07 §1 #12）。Ctrl・Shift・Alt を押しているときは何もしない
    ''' （Ctrl+Enter は M1-89、Shift+Enter は M3-20、Alt+Enter は M3-22 で割り当てる。03 §5.2）。
    ''' </summary>
    Private Sub ItemList_ItemActivate(sender As Object, e As EventArgs) Handles ItemList.ItemActivate
        If ModifierKeys <> Keys.None Then Return
        Dim focusedItem As ListViewItem = ItemList.FocusedItem
        If focusedItem Is Nothing OrElse Not focusedItem.Selected Then Return
        OpenEntry(_contents.Entries(focusedItem.Index))
    End Sub

    ''' <summary>
    ''' 項目を開く。フォルダならそこへ移動し、ファイルは関連付けられたアプリで開く（呼び出しは UI スレッドの外。Platform の ShellLauncher）。
    ''' クラウドのみのファイルも、利用者が開いたのでそのまま渡す（ダウンロードは OS に任せる）。
    ''' </summary>
    Private Async Sub OpenEntry(entry As FileEntry)
        Dim fullPath As String = IO.Path.Combine(_contents.Path, entry.Name)
        Dim action As OpenActionKind = OpenAction.For(entry)
        If action = OpenActionKind.Navigate Then
            NavigateTo(fullPath)
            Return
        End If
        Try
            If action = OpenActionKind.OpenShortcut AndAlso Await NavigateToShortcutTargetAsync(fullPath) Then Return
            Await ShellLauncher.OpenAsync(fullPath, Handle)
        Catch ex As Exception
            ' Win32Exception は想定内（ない・アクセス拒否・関連付けの失敗など）。OS がダイアログを出すこともあるが、記録とステータスバーにも残す
            If TypeOf ex Is ComponentModel.Win32Exception Then
                AppServices.Log.Write(LogLevel.Warning, "開けなかった: " & fullPath, ex)
            Else
                AppServices.Log.Write(LogLevel.Error, "開く途中で想定外のエラー: " & fullPath, ex)
            End If
            If Not IsDisposed Then IndexStatusLabel.Text = "開けません: " & entry.Name & "（" & ex.Message & "）"
        End Try
    End Sub

    ''' <summary>
    ''' ショートカットのリンク先がフォルダなら、そこへ移動して True を返す（02 §5.3、M1-15）。フォルダでない・読めないときは False
    ''' （呼び出し側が .lnk を OS に開かせる。壊れた .lnk やなくなったリンク先は、OS が知らせる）。
    ''' 解決している間（切断した NAS で数秒かかることがある）に利用者が別のフォルダへ移ったら、移動せずに True を返す。
    ''' </summary>
    Private Async Function NavigateToShortcutTargetAsync(linkPath As String) As Task(Of Boolean)
        Dim version As Integer = _navigationVersion
        Dim target As ShortcutTarget
        Try
            target = Await ShellLinkResolver.ResolveAsync(linkPath)
        Catch ex As Exception
            ' 壊れている・アクセス拒否・ないなど（COM の HRESULT はいろいろな例外になる）。記録して、OS に .lnk を開かせ、OS の表示に任せる
            AppServices.Log.Write(LogLevel.Warning, "ショートカットを読めなかった: " & linkPath, ex)
            Return IsDisposed
        End Try
        ' 待っている間にウィンドウが閉じたら何もしない
        If IsDisposed Then Return True
        If target Is Nothing OrElse Not target.IsDirectory Then Return False
        ' 待っている間に利用者が別のフォルダへ移ったら、リンク先へは移らない（ファイルを指すものは、上で開かせている）
        If version = _navigationVersion Then NavigateTo(target.Path)
        Return True
    End Function

    ''' <summary>一覧のハンドルが作り直されたら、システムのイメージリストと並べ替えの矢印を付け直す。</summary>
    Private Sub ItemList_HandleCreated(sender As Object, e As EventArgs) Handles ItemList.HandleCreated
        ShellIcons.AttachSmallImageList(ItemList)
        UpdateSortArrow()
    End Sub

    Private Sub ExplorerForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        If _fileIconLoader IsNot Nothing Then _fileIconLoader.Dispose()
    End Sub

End Class
