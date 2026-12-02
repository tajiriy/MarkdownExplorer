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
        Dim item As New ListViewItem(entry.Name)
        item.SubItems.Add(If(entry.LastWriteTimeUtc = DateTime.MinValue, "", entry.LastWriteTimeUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")))
        item.SubItems.Add(TypeName(entry))
        item.SubItems.Add(FolderContents.FormatSize(entry))
        e.Item = item
    End Sub

    ''' <summary>種類の表示（仮。M1-12 で OS の種類の名前にする）。</summary>
    Private Shared Function TypeName(entry As FileEntry) As String
        If entry.IsDirectory Then Return "ファイル フォルダー"
        Dim extension As String = IO.Path.GetExtension(entry.Name)
        Return If(String.IsNullOrEmpty(extension), "ファイル", extension.TrimStart("."c).ToUpperInvariant() & " ファイル")
    End Function

    Private Sub ExplorerForm_FormClosed(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
    End Sub

End Class
