Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Notices
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウの、一覧の項目を開く処理（02 §5.3・§7.3。M1-14〜）: ダブルクリック・Enter（フォルダと zip は移り、Markdown はビューワ、
' ショートカットはリンク先のフォルダへ、ほかは関連付けたアプリ）、中クリック・右クリックメニューからの新しいタブ・新しいウィンドウ・新しいビューワ、
' クイックアクセスの表示用の表記で開くときの確かめ（07 §1 #315）、ビューワで開く・場所を出す（ビューワから）。開き方の決まりは Core の OpenAction。
' 検索結果の行を開く処理は ExplorerForm.Search.vb、zip の中のファイルを取り出して開く処理は ExplorerForm.ZipItems.vb。M4-210 で ExplorerForm.vb から移した。
' XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ' 開く・作る前にフォルダ folder に届くかを確かめた結果 status が、届く以外なら、ステータスバーに知らせを出して False を返す（届くなら True。
    ' 文は <see cref="FolderStatusNotice"/>）。what があれば、開かなかった記録も残す（「ターミナルで開く」など。Nothing なら記録しない）。M4-360c。
    Private Function AllowsFolderStatus(status As LocationStatus, folder As String, what As String) As Boolean
        If status = LocationStatus.Available Then Return True
        If what IsNot Nothing Then AppServices.Log.Write(LogLevel.Info, FolderStatusNotice.LogText(status, what, folder))
        MessageLabel.PlainText = FolderStatusNotice.Message(status, folder)
        Return False
    End Function

    ''' <summary>
    ''' ダブルクリック／Enter で開く（02 §5.3、M1-14）。フォーカスのある項目（選ばれているもの）を 1 つだけ開く
    ''' （複数を選んでいても、アプリをまとめて起こさない。07 §1 #12）。Ctrl・Shift・Alt を押しているときは何もしない
    ''' （検索結果の Ctrl+Enter〔場所を開く〕は ProcessCmdKey で受ける〔M1-89〕。Shift+Enter は M3-20、Alt+Enter は M3-22 で割り当てる。03 §5.2）。
    ''' </summary>
    Private Sub ItemList_ItemActivate(sender As Object, e As EventArgs) Handles ItemList1.ItemActivate, ItemList2.ItemActivate, ItemList3.ItemActivate
        ' ボタン・フォーカスでアクティブにしている（替えられなかったペインでは開かない。M4-173）
        If ModifierKeys <> Keys.None OrElse PaneOf(sender) IsNot ActivePane Then Return
        OpenFocusedSelection()
    End Sub

    ''' <summary>フォーカスのある項目（選ばれているもの）を開く（Enter・ダブルクリック・右クリックメニューの「開く」。M3-24）。</summary>
    Private Sub OpenFocusedSelection()
        Dim focusedItem As ListViewItem = ActivePane.List.FocusedItem
        If focusedItem Is Nothing OrElse Not focusedItem.Selected Then Return
        If ActivePane.IsShowingResults Then
            ' 検索結果・候補の行（見出しの行は開かない）
            If focusedItem.Index < ActivePane.ResultRows.Count Then OpenResult(ActivePane, ActivePane.ResultRows(focusedItem.Index))
            Return
        End If
        If ActivePane.IsShowingDrives Then
            ' ドライブの一覧の行は、そのドライブ・共有へ移る（02 §5.7。M4-270）
            OpenDriveRow(ActivePane, focusedItem.Index)
            Return
        End If
        If focusedItem.Index >= ActivePane.Contents.Entries.Count Then Return
        OpenEntry(ActivePane.Contents.Entries(focusedItem.Index))
    End Sub

    ''' <summary>
    ''' 項目を開く。フォルダならそこへ移動し、ファイルは関連付けられたアプリで開く（呼び出しは UI スレッドの外。Platform の ShellLauncher）。
    ''' クラウドのみのファイルも、利用者が開いたのでそのまま渡す（ダウンロードは OS に任せる）。
    ''' </summary>
    Private Sub OpenEntry(entry As FileEntry)
        OpenItem(ActivePane, IO.Path.Combine(ActivePane.Contents.Path, entry.Name), entry)
    End Sub

    ''' <summary>
    ''' fullPath の項目 entry を開く（<see cref="OpenEntry"/>。検索結果の行からも。M1-85）。fromSearch（検索結果・候補から開いた）なら、開けなかったときに
    ''' 見つからなければ索引から消して知らせる（02 §2.5 の「開けなかったとき」、M1-89a）。
    ''' 利用として数える（02 §4.3、M1-91）: ファイルは開けたらすぐ。フォルダは、検索結果からならすぐ、一覧からなら 3 秒表示してから。
    ''' indexPath は、開けなかったときに索引から消す項目のパス（候補の行を表示用の表記で開くとき。照合用の表記。07 §1 #315。Nothing なら fullPath）。
    ''' notice は、フォルダを出し終えたときにステータスバーに出す知らせ（表示用の表記で移れなかった。Nothing なら出さない）。
    ''' </summary>
    Private Async Sub OpenItem(pane As ExplorerPane, fullPath As String, entry As FileEntry, Optional fromSearch As Boolean = False,
                               Optional highlightTerms As IReadOnlyList(Of String) = Nothing, Optional indexPath As String = Nothing,
                               Optional notice As String = Nothing)
        ' zip は、フォルダと同じく中へ移る（zip の中の zip には入らない。02 §5.6。M4-106）
        Dim insideArchive As Boolean = IsZipInnerPath(pane, fullPath)
        Dim action As OpenActionKind = OpenAction.For(entry, AppServices.Settings.General.MarkdownExtensions, insideArchive)
        Dim source As NavigationSource = If(fromSearch, NavigationSource.SearchResult, NavigationSource.List)
        Dim failurePath As String = If(indexPath, fullPath)
        If action = OpenActionKind.Navigate OrElse action = OpenActionKind.OpenArchive Then
            If fromSearch Then
                ' 開けなかったら、見つからなければ索引から消す（zip の中の項目は索引にないので確かめない。M4-112）
                Dim failed As Action(Of Exception) = Nothing
                If Not insideArchive Then failed = Sub(ex) HandleSearchOpenFailure(pane, failurePath, ex)
                LoadFolder(pane, New FolderLoad(fullPath) With {.Failed = failed, .Usage = source, .Loaded = NoticeWhenLoaded(pane, notice)})
            Else
                NavigateTo(pane, fullPath, source)
            End If
            Return
        End If
        If insideArchive Then
            ' zip の中のファイルは、取り出してから開く（Markdown はビューワ、ほかは既定のアプリ。ショートカットもリンク先を解決せずに既定のアプリへ。02 §5.6。M4-108）
            Dim location As Core.Archives.ArchivePath = ArchiveLocationOf(pane, fullPath)
            If location IsNot Nothing AndAlso Not location.IsRoot Then
                OpenArchiveFile(location, entry.Size, inViewer:=action = OpenActionKind.OpenInViewer)
            End If
            Return
        End If
        If action = OpenActionKind.OpenInViewer Then
            ' Markdown はビューワで開く（02 §5.3・§7。M2-39。見つからない・読めないときは、ビューワが知らせる）
            OpenInViewer(fullPath, entry.Size, highlightTerms:=highlightTerms)
            Return
        End If
        Try
            If action = OpenActionKind.OpenShortcut AndAlso Await NavigateToShortcutTargetAsync(pane, fullPath, source) Then Return
            Await ShellLauncher.OpenAsync(fullPath, Handle)
            AppServices.RecordUsage(fullPath, False)
        Catch ex As Exception
            ' Win32Exception は想定内（ない・アクセス拒否・関連付けの失敗など）。OS がダイアログを出すこともあるが、記録とステータスバーにも残す
            If TypeOf ex Is ComponentModel.Win32Exception Then
                AppServices.Log.Write(LogLevel.Warning, "開けなかった: " & fullPath, ex)
            Else
                AppServices.Log.Write(LogLevel.Error, "開く途中で想定外のエラー: " & fullPath, ex)
            End If
            ' 長いパスを OS が扱えなかったときは、その旨を出す（01 §7.3。関連付けアプリが開けなかったときは成功が返るので、アプリ側の表示に任せる。M3-29a）
            If Not IsDisposed Then MessageLabel.PlainText = "開けません: " & entry.Name & "（" & If(ShellPathLimit.Describe(ex, {fullPath}), ex.Message) & "）"
            If fromSearch AndAlso Not IsDisposed AndAlso TypeOf ex Is ComponentModel.Win32Exception Then HandleSearchOpenFailure(pane, failurePath, ex)
        End Try
    End Sub

    ''' <summary>表示用の表記で開く操作の回数（確かめている間に、また開いたら、前の確かめの結果では開かない。07 §1 #315）。</summary>
    Private _displayOpenVersion As Integer

    ''' <summary>
    ''' クイックアクセスの表示用の表記 displayPath で開く（サイドバー・候補表示。02 §4.2、07 §1 #315）。照合用の表記 path と違えば、UI スレッドの外で、
    ''' 今も同じ場所を指すかを確かめてから、open に開く先を渡す（指さなければ path と知らせの文字を渡し、ステータスバーにも出す。フォルダを移る open は、
    ''' 出し終えたときにも知らせを出す〔移るとステータスバーを消すため〕）。確かめている間は、ステータスバーに「場所を確かめています」と出す。確かめている
    ''' 間に、また開いた・ウィンドウを閉じたなら開かない。movesHere（このウィンドウの表示を替える open）なら、ほかの場所へ移ったときも開かない（新しい
    ''' タブ・ウィンドウ・ビューワで開く open は、移っても開く）。同じ表記（ドライブ／ネットワークの項目など）なら、確かめずにすぐ開く。
    ''' </summary>
    Private Async Sub OpenDisplayPath(pane As ExplorerPane, displayPath As String, path As String, open As Action(Of String, String), Optional movesHere As Boolean = True)
        _displayOpenVersion += 1
        If String.IsNullOrEmpty(displayPath) OrElse String.Equals(displayPath, path, StringComparison.Ordinal) Then
            open(path, Nothing)
            Return
        End If
        Dim version As Integer = _displayOpenVersion
        Dim navigation As Integer = pane.NavigationVersion
        ' ネットワークが遅いと確かめに時間がかかるので、その間は知らせる（開いたら消す）
        Dim checking As StatusNoticeTag = MessageLabel.ShowOwned("場所を確かめています: " & displayPath, StatusNoticeOwner.LocationCheck)
        Try
            Dim target As String = Await AppServices.ChooseOpenPathAsync(displayPath, path)
            If IsDisposed Then Return
            MessageLabel.ClearIfSame(checking)
            If version <> _displayOpenVersion OrElse (movesHere AndAlso navigation <> pane.NavigationVersion) Then Return
            Dim notice As String = Nothing
            If Not String.Equals(target, displayPath, StringComparison.Ordinal) Then
                AppServices.Log.Write(LogLevel.Info, "表示用の表記が別の場所を指すので、照合用の表記で開く: " & displayPath & " → " & target)
                notice = AppServices.DisplayPathFallbackNotice(target)
            End If
            ' このウィンドウの表示を替えるもの（movesHere）は、呼び出し元が確かめ始めたペインで開く（版を確かめたので、アクティブなペインのまま。アクティブな
            ' ペインを替えると離れるペインの版を上げる。M4-172 のレビュー）
            open(target, notice)
            If notice IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.PlainText = notice
        Catch ex As Exception
            ' 想定外（開く処理の途中など）。記録して知らせる（Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "表示用の表記で開く途中で想定外のエラー: " & displayPath, ex)
            If Not IsDisposed Then MessageLabel.PlainText = "開けませんでした（ログを確認してください）: " & displayPath
        End Try
    End Sub

    ''' <summary>フォルダを出し終えたときに、ステータスバーに notice を出す処理（LoadFolder の loaded に渡す。notice が Nothing なら Nothing）。</summary>
    Private Function NoticeWhenLoaded(pane As ExplorerPane, notice As String) As Action
        If notice Is Nothing Then Return Nothing
        ' 出し終えたペインの知らせ（アクティブでなければ、アクティブにしたときに出す。M4-172 のレビュー）
        Return Sub() ShowPaneNotice(pane, notice)
    End Function

    ''' <summary>
    ''' Markdown をビューワで開く（02 §7.3。M2-39。最後にアクティブだったビューワで開き、なければ新しく開く）。size（一覧・索引の大きさ）が 10MB を
    ''' 超えるときは、開く前に確かめる（02 §6.1）。開いたら利用として数える。
    ''' </summary>
    Friend Sub OpenInViewer(path As String, size As Long, Optional newWindow As Boolean = False, Optional fragment As String = Nothing,
                            Optional highlightTerms As IReadOnlyList(Of String) = Nothing)
        If IsDisposed OrElse String.IsNullOrEmpty(path) Then Return
        If Not HostForm.ConfirmLargeDocument(Me, path, size) OrElse IsDisposed Then Return
        Dim host As HostForm = My.Application.Host
        If host Is Nothing Then Return
        host.OpenViewer(path, newWindow, fragment, highlightTerms)
        AppServices.RecordUsage(path, False)
    End Sub

    ''' <summary>
    ''' このウィンドウを folder へ移し、selectName があればその項目を選ぶ（ビューワのリンク・「ファイルの場所を開く」から。02 §7.3。M2-40）。
    ''' 検索結果を出していれば、やめてフォルダを出す。一覧から開いたフォルダとして利用を数える。allowArchive が False（起動の引数）なら、zip の中のパスは
    ''' 見つからないパスと同じに扱う（02 §5.6）。
    ''' </summary>
    Friend Sub ShowLocation(folder As String, Optional selectName As String = Nothing, Optional allowArchive As Boolean = True)
        If IsDisposed OrElse String.IsNullOrEmpty(folder) Then Return
        LoadFolder(ActivePane, New FolderLoad(folder) With {.SelectName = selectName, .Usage = NavigationSource.List, .AllowArchive = allowArchive})
    End Sub

    ''' <summary>
    ''' ショートカットのリンク先がフォルダなら、そこへ移動して True を返す（02 §5.3、M1-15）。フォルダでない・読めないときは False
    ''' （呼び出し側が .lnk を OS に開かせる。壊れた .lnk やなくなったリンク先は、OS が知らせる）。
    ''' 解決している間（切断した NAS で数秒かかることがある）に利用者が別のフォルダへ移ったら、移動せずに True を返す。
    ''' </summary>
    Private Async Function NavigateToShortcutTargetAsync(pane As ExplorerPane, linkPath As String, source As NavigationSource) As Task(Of Boolean)
        Dim version As Integer = pane.NavigationVersion
        ' 解決する前に、.lnk 自身の印と、記録されたリンク先を、解決せずに読む（S-09。M4-321）。印があるものは、アプリで解決せず OS に渡す
        ' （OS が確かめを出す）。リンク先が別の共有の UNC なら、解決する（接続する）前に利用者に確かめる（Markdown のリンクと同じ。04 §7.1）
        Dim inspection As ShortcutInspection
        Try
            inspection = Await ShellLinkResolver.InspectAsync(linkPath)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "ショートカットを確かめられなかった: " & linkPath, ex)
            Return IsDisposed
        End Try
        If IsDisposed Then Return True
        If inspection.IsMarked Then
            AppServices.Log.Write(LogLevel.Info, "印のある（または読めない）ショートカットなので、解決せずに OS に渡す: " & linkPath)
            Return False
        End If
        If inspection.TargetPath IsNot Nothing AndAlso ShortcutPolicy.NeedsShareConfirmation(linkPath, inspection.TargetPath) Then
            Dim answer As DialogResult = MessageBox.Show(Me, "このショートカットは、別の共有にある場所を指しています。" & vbCrLf & vbCrLf & inspection.TargetPath & vbCrLf & vbCrLf & "開きますか？",
                                                         "ショートカットを開く", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
            If answer <> DialogResult.Yes OrElse IsDisposed Then Return True
        End If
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
        ' リンク先のフォルダは、ショートカットを開いた元の種類で利用として数える（M1-91）
        If version = pane.NavigationVersion Then
            ' 移すのは、解決し始めたペイン（版を確かめたので、アクティブなペインのまま。M4-172 のレビュー）
            NavigateTo(pane, target.Path, source)
        End If
        Return True
    End Function

    ''' <summary>
    ''' 新しいエクスプローラウィンドウで folder を開く（02 §5.3、M1-24）。ウィンドウはホストが開いて数える（04 §10）ので、ホストに頼む。
    ''' folder が Nothing なら既定のフォルダ（%USERPROFILE%）。ペインは今のタブと同じ並べ方で、folder はアクティブなペインの位置に、ほかのペインには今のタブの
    ''' そのペインのフォルダを出す（02 §5.1。07 §1 の 428。M4-174）。
    ''' </summary>
    Private Sub OpenNewWindow(folder As String, Optional source As NavigationSource = NavigationSource.None)
        Dim host As HostForm = My.Application.Host
        Dim start As PaneStart = CurrentPaneStart()
        ' 新しいウィンドウの最初のフォルダも、開いた元の種類で利用として数える（M1-91）
        If host IsNot Nothing Then host.OpenExplorerWindow(folder, Me, source, configure:=Sub(window) window._initialPanes = start)
    End Sub

    ''' <summary>
    ''' 一覧の中クリック。フォルダは新しいタブ（後ろ。M4-20）で開き、Markdown は新しいビューワで開く（02 §5.3・§7.3。M2-50）。ほかのファイルには何もしない。
    ''' </summary>
    Private Sub ItemList_MouseUp(sender As Object, e As MouseEventArgs) Handles ItemList1.MouseUp, ItemList2.MouseUp, ItemList3.MouseUp
        ' ボタンを押したときにアクティブにしている（名前を変えていて替えられなかったペインでは開かない。M4-173）
        If e.Button <> MouseButtons.Middle OrElse PaneOf(sender) IsNot ActivePane Then Return
        Dim hit As ListViewHitTestInfo = ActivePane.List.HitTest(e.Location)
        If hit.Item Is Nothing Then Return
        OpenIndexElsewhere(hit.Item.Index, newTab:=True)
    End Sub

    ''' <summary>
    ''' 一覧の行 index の項目を、ほかの場所で開く（中クリック・右クリックメニューの「新しいタブで開く」「新しいウィンドウで開く」。M1-24・M2-50・M3-26・
    ''' M4-20）。フォルダは newTab なら新しいタブ（後ろ）、そうでなければ新しいエクスプローラウィンドウ。Markdown は新しいビューワ。ほかのファイルには何もしない。
    ''' 候補の行に表示用の表記があれば、その表記で開く（今も同じ場所を指すかを確かめてから。02 §4.2、07 §1 #315）。
    ''' </summary>
    Private Sub OpenIndexElsewhere(index As Integer, newTab As Boolean)
        If index < 0 Then Return
        If ActivePane.IsShowingResults Then
            If index >= ActivePane.ResultRows.Count OrElse ActivePane.ResultRows(index).Kind <> Core.Search.SearchRowKind.Item Then Return
            Dim row As Core.Search.SearchResultRow = ActivePane.ResultRows(index)
            ' zip の中で探した結果の行は、zip の中の項目と同じく開く（Markdown は取り出してから。02 §5.6。M4-112）
            If IsZipResultRow(ActivePane, row) Then
                OpenEntryElsewhere(row.FullPath, New FileEntry(row.Name, If(row.IsFolder, IO.FileAttributes.Directory, IO.FileAttributes.Normal), row.Size, row.LastWriteTimeUtc),
                                   newTab)
                Return
            End If
            ' zip は、フォルダと同じく中を開く（02 §5.6。M4-106）
            If row.IsFolder OrElse Core.Archives.ArchivePath.IsZipName(row.Name) Then
                OpenDisplayPath(ActivePane, row.DisplayPath, row.FullPath,
                                Sub(target, notice)
                                    If newTab Then OpenFolderInNewTab(target, NavigationSource.SearchResult) Else OpenNewWindow(target, NavigationSource.SearchResult)
                                End Sub, movesHere:=False)
            ElseIf IsMarkdownName(row.Name) Then
                OpenResultInNewViewer(row)
            End If
            Return
        End If
        If ActivePane.IsShowingDrives Then
            ' ドライブの一覧の行は、そのドライブ・共有を開く（利用は、サイドバーのドライブの項目と同じく数える。02 §5.7。M4-273）
            If index >= ActivePane.DriveRows.Count Then Return
            Dim root As String = ActivePane.DriveRows(index).Root
            If newTab Then OpenFolderInNewTab(root, NavigationSource.Drive) Else OpenNewWindow(root, NavigationSource.Drive)
            Return
        End If
        If index >= ActivePane.Contents.Entries.Count Then Return
        Dim entry As FileEntry = ActivePane.Contents.Entries(index)
        OpenEntryElsewhere(IO.Path.Combine(ActivePane.Contents.Path, entry.Name), entry, newTab)
    End Sub

    ''' <summary>
    ''' 一覧の項目 entry（path）を、ほかの場所で開く（<see cref="OpenIndexElsewhere"/>・Ctrl+Enter）。フォルダと zip は newTab なら新しいタブ（後ろ）、
    ''' そうでなければ新しいエクスプローラウィンドウ。Markdown は新しいビューワ（zip の中の Markdown は、取り出してから。02 §5.6。M4-108）。ほかのファイルには
    ''' 何もしない。
    ''' </summary>
    Private Sub OpenEntryElsewhere(path As String, entry As FileEntry, newTab As Boolean)
        Dim insideArchive As Boolean = IsZipInnerPath(ActivePane, path)
        Select Case OpenAction.For(entry, AppServices.Settings.General.MarkdownExtensions, insideArchive)
            Case OpenActionKind.Navigate, OpenActionKind.OpenArchive
                If newTab Then OpenFolderInNewTab(path, NavigationSource.List) Else OpenNewWindow(path, NavigationSource.List)
            Case OpenActionKind.OpenInViewer
                If insideArchive Then
                    Dim location As Core.Archives.ArchivePath = ArchiveLocationOf(ActivePane, path)
                    If location IsNot Nothing AndAlso Not location.IsRoot Then OpenArchiveFile(location, entry.Size, inViewer:=True, newWindow:=True)
                Else
                    OpenInViewer(path, entry.Size, newWindow:=True)
                End If
        End Select
    End Sub

    ''' <summary>name が Markdown の拡張子（設定）か。</summary>
    Private Shared Function IsMarkdownName(name As String) As Boolean
        If String.IsNullOrEmpty(name) Then Return False
        Return OpenAction.For(New FileEntry(name, IO.FileAttributes.Normal, 0, DateTime.MinValue), AppServices.Settings.General.MarkdownExtensions) = OpenActionKind.OpenInViewer
    End Function

    ''' <summary>
    ''' 検索結果の Markdown を、新しいビューワで開く（未接続のルートの項目は、開く前につながるかを確かめる。Enter と同じ。M2-50）。候補の行に表示用の表記が
    ''' あれば、その表記で開く（今も同じ場所を指すかを確かめてから。07 §1 #315）。
    ''' </summary>
    Private Async Sub OpenResultInNewViewer(row As Core.Search.SearchResultRow)
        Try
            If Not Await EnsureReachableAsync(ActivePane, row) OrElse IsDisposed Then Return
            Dim size As Long = row.Size
            OpenDisplayPath(ActivePane, row.DisplayPath, row.FullPath, (Sub(target, notice) OpenInViewer(target, size, newWindow:=True)), movesHere:=False)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "検索結果を新しいビューワで開けなかった: " & row.FullPath, ex)
        End Try
    End Sub

End Class
