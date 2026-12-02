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

    ' アイコン（M1-12）: 拡張子ごとのキャッシュと、ファイルごとに取ったもの
    Private ReadOnly _keyIcons As New Dictionary(Of String, ShellIconInfo)(StringComparer.Ordinal)
    Private ReadOnly _fileIcons As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _pendingFileIcons As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _fileIconLoader As PerFileIconLoader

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
        NavigateTo(If(InitialFolder, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
    End Sub

    ''' <summary>
    ''' フォルダを開く（M1-11）。列挙は UI スレッドの外で行い、前の読み込みは取り消す。
    ''' 開けない（アクセス拒否・ない・切断）ときは、記録してステータスバーに出す。
    ''' </summary>
    Friend Async Sub NavigateTo(path As String)
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        Dim source As New CancellationTokenSource()
        _loadCancellation = source
        Dim watch As Stopwatch = Stopwatch.StartNew()
        ItemCountLabel.Text = "読み込み中…"
        Try
            Dim contents As FolderContents = Await Task.Run(Function() FolderContents.Load(_enumerator, path, False, source.Token))
            If source.IsCancellationRequested Then Return
            ShowContents(contents)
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
        Dim keyInfo As ShellIconInfo = IconForKey(If(key, IO.Path.GetExtension(entry.Name).ToLowerInvariant()))
        Dim item As New ListViewItem(entry.Name) With {.ImageIndex = If(key IsNot Nothing, keyInfo.Index, PerFileIconIndex(entry, keyInfo))}
        item.SubItems.Add(If(entry.LastWriteTimeUtc = DateTime.MinValue, "", entry.LastWriteTimeUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")))
        item.SubItems.Add(keyInfo.TypeName)
        item.SubItems.Add(FolderContents.FormatSize(entry))
        e.Item = item
    End Sub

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

    ''' <summary>一覧のハンドルが作り直されたら、システムのイメージリストを貼り直す。</summary>
    Private Sub ItemList_HandleCreated(sender As Object, e As EventArgs) Handles ItemList.HandleCreated
        ShellIcons.AttachSmallImageList(ItemList)
    End Sub

    Private Sub ExplorerForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        If _fileIconLoader IsNot Nothing Then _fileIconLoader.Dispose()
    End Sub

End Class
