Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Storage

' 設定ウィンドウの「索引」ページの「統計」タブ（02 §2.6。M3-43）。ルートごとのフォルダ・ファイルの数、最終スキャン、所要時間、飛ばしたフォルダの数、状態と、
' 名前索引・本文索引のファイルの大きさ、このアプリのメモリ。件数の多いフォルダ TOP 20 と、そこからの除外のルールの作成（M3-44）。タブを開いたとき・
' 「最新にする」で、UI スレッドの外で取り直す。
Partial Class IndexSettingsPage

    ''' <summary>件数の多いフォルダの数（02 §2.6 の TOP 20）。</summary>
    Private Const TopFolderCount As Integer = 20

    ''' <summary>統計を取り直した回数（取り直している間に、また頼まれたら、古い結果を出さない）。</summary>
    Private _statsVersion As Integer

    Private Sub IndexTabs_SelectedIndexChanged(sender As Object, e As EventArgs) Handles IndexTabs.SelectedIndexChanged
        If IndexTabs.SelectedTab Is StatsTab Then RefreshStatistics()
    End Sub

    Private Sub RefreshStatsButton_Click(sender As Object, e As EventArgs) Handles RefreshStatsButton.Click
        RefreshStatistics()
    End Sub

    ''' <summary>統計を UI スレッドの外で取り直して出す（索引の全項目をなめ、索引のファイルの大きさを読む）。</summary>
    Private Async Sub RefreshStatistics()
        _statsVersion += 1
        Dim version As Integer = _statsVersion
        Dim service As IndexService = AppServices.Index
        If service Is Nothing Then
            StatsList.Items.Clear()
            TopFoldersList.Items.Clear()
            SizesLabel.Text = "索引のサービスが動いていません（ログを確認してください）。"
            Return
        End If
        Dim paths As AppDataPaths = AppServices.Paths
        RefreshStatsButton.Enabled = False
        Try
            Dim result As Tuple(Of List(Of RootStatistics), String, List(Of FolderWeight)) =
                Await Task.Run(Function() Tuple.Create(service.GetRootStatistics(), DescribeSizes(paths), service.GetTopFolders(TopFolderCount)))
            If IsDisposed OrElse version <> _statsVersion Then Return
            ShowStatistics(result.Item1)
            SizesLabel.Text = result.Item2
            ShowTopFolders(result.Item3)
        Catch ex As Exception
            ' 統計は表示だけなので、取れなければその旨を出して続ける（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Warning, "索引の統計を取れなかった", ex)
            If Not IsDisposed AndAlso version = _statsVersion Then
                StatsList.Items.Clear()
                TopFoldersList.Items.Clear()
                SizesLabel.Text = "統計を取れませんでした（" & ex.Message & "）。"
            End If
        Finally
            If Not IsDisposed AndAlso version = _statsVersion Then RefreshStatsButton.Enabled = True
        End Try
    End Sub

    ''' <summary>ルートごとの統計を一覧に出す（まだスキャンしていない・この起動でスキャンしていない値は「—」）。</summary>
    Private Sub ShowStatistics(statistics As List(Of RootStatistics))
        Dim culture As Globalization.CultureInfo = Globalization.CultureInfo.CurrentCulture
        StatsList.BeginUpdate()
        Try
            StatsList.Items.Clear()
            For Each item As RootStatistics In statistics
                StatsList.Items.Add(New ListViewItem(New String() {
                    FolderPath.ShortForDisplay(item.Path, 28),
                    item.FolderCount.ToString("N0", culture),
                    item.FileCount.ToString("N0", culture),
                    If(item.LastScanUtc.HasValue, item.LastScanUtc.Value.ToLocalTime().ToString("yyyy/MM/dd HH:mm", culture), "—"),
                    If(item.ScanDuration.HasValue, IndexStatistics.DurationText(item.ScanDuration.Value), "—"),
                    If(item.SkippedFolders.HasValue, item.SkippedFolders.Value.ToString("N0", culture), "—"),
                    item.StateText}) With {.ToolTipText = item.Path})
            Next
        Finally
            StatsList.EndUpdate()
        End Try
    End Sub

    ''' <summary>件数の多いフォルダを一覧に出す（選んでいたフォルダは選び直す）。</summary>
    Private Sub ShowTopFolders(folders As List(Of FolderWeight))
        Dim culture As Globalization.CultureInfo = Globalization.CultureInfo.CurrentCulture
        Dim selected As String = SelectedTopFolder()
        TopFoldersList.BeginUpdate()
        Try
            TopFoldersList.Items.Clear()
            For Each folder As FolderWeight In folders
                ' 長いパスは途中を「…」にして、名前が見えるようにする（全体はヒントに出す）
                Dim item As New ListViewItem(New String() {FolderPath.ShortForDisplay(folder.Path, 60), folder.DescendantCount.ToString("N0", culture), folder.ChildCount.ToString("N0", culture)}) With {
                    .Tag = folder.Path, .ToolTipText = folder.Path}
                TopFoldersList.Items.Add(item)
                If String.Equals(folder.Path, selected, StringComparison.OrdinalIgnoreCase) Then item.Selected = True
            Next
        Finally
            TopFoldersList.EndUpdate()
        End Try
    End Sub

    ''' <summary>一覧で選んでいるフォルダ（なければ Nothing）。</summary>
    Private Function SelectedTopFolder() As String
        If TopFoldersList.SelectedItems.Count = 0 Then Return Nothing
        Return CStr(TopFoldersList.SelectedItems(0).Tag)
    End Function

    ''' <summary>フォルダを選んでいないときは、右クリックのメニューを出さない。</summary>
    Private Sub TopFoldersMenu_Opening(sender As Object, e As ComponentModel.CancelEventArgs) Handles TopFoldersMenu.Opening
        e.Cancel = SelectedTopFolder() Is Nothing
    End Sub

    ''' <summary>
    ''' 選んだフォルダを対象にした除外のルールを、「除外ルール」タブの入力欄に入れる（02 §2.6 の「その場で作れる」。足すのは「追加」、当てるのは OK・適用で、
    ''' ふだんのルールの追加と同じ。M3-26b の右クリックの「索引から除外...」と同じ入り口）。
    ''' </summary>
    Private Sub TopFolderRuleMenuItem_Click(sender As Object, e As EventArgs) Handles ExcludeTopFolderMenuItem.Click, ExcludeContentsTopFolderMenuItem.Click,
                                                                                    LimitDepthTopFolderMenuItem.Click
        Dim folder As String = SelectedTopFolder()
        If folder Is Nothing Then Return
        Dim kind As ExclusionKind = If(sender Is ExcludeContentsTopFolderMenuItem, ExclusionKind.ExcludeContents,
                                       If(sender Is LimitDepthTopFolderMenuItem, ExclusionKind.DepthLimit, ExclusionKind.Exclude))
        DraftRule(folder, kind)
    End Sub

    ''' <summary>
    ''' 索引のファイルの大きさと、このアプリのメモリの文（UI スレッドの外で呼ぶ。ファイルは %LOCALAPPDATA% の中なので、待たない）。本文索引は -wal も足す。
    ''' </summary>
    Private Shared Function DescribeSizes(paths As AppDataPaths) As String
        Dim parts As New List(Of String)()
        If paths IsNot Nothing Then
            parts.Add("名前索引のファイル: " & FileSizeText(paths.IndexSnapshotFile))
            parts.Add("本文索引のファイル: " & FileSizeText(paths.FullTextDatabaseFile, paths.FullTextDatabaseFile & "-wal"))
        End If
        Using current As Process = Process.GetCurrentProcess()
            parts.Add("このアプリのメモリ: " & SizeText.FormatTotal(current.PrivateMemorySize64) & "（うち .NET のヒープ " & SizeText.FormatTotal(GC.GetTotalMemory(False)) & "）")
        End Using
        Return String.Join("　／　", parts)
    End Function

    ''' <summary>ファイルの大きさの合計の文（どれもなければ「まだありません」）。</summary>
    Private Shared Function FileSizeText(ParamArray files As String()) As String
        Dim total As Long = 0
        Dim found As Boolean = False
        For Each file As String In files
            Try
                Dim info As New IO.FileInfo(file)
                If Not info.Exists Then Continue For
                total += info.Length
                found = True
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppServices.Log.Write(LogLevel.Warning, "索引のファイルの大きさを読めなかった: " & file, ex)
            End Try
        Next
        Return If(found, SizeText.FormatTotal(total), "まだありません")
    End Function

End Class
