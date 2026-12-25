Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Platform

' エクスプローラウィンドウで zip の中を見る（02 §5.6。04 §15。M4-106）。表示中の場所を zip の中のパス（C:\work\a.zip\docs）で持ち、一覧は zip の目録から
' 作る。zip の中のパスはシェル・OS・索引に渡せないので、渡す操作は zip の中では断る。XML コメントは ExplorerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ExplorerForm

    ''' <summary>zip の中で使えない操作の知らせ（02 §5.6）。</summary>
    Private Const ZipUnavailableNotice As String = "zip の中では使えません"

    ''' <summary>zip の中の項目の切り取り・ドラッグの知らせ（02 §5.6）。</summary>
    Private Const ZipCutNotice As String = "zip の中の項目は、コピー（Ctrl+C）と貼り付けで取り出せます"

    ''' <summary>zip の中で、範囲「このフォルダ以下」「このフォルダ直下」で本文を探したときの知らせ（02 §5.6）。</summary>
    Private Const ZipScopeFullTextNotice As String = "zip の中は本文検索の対象外です。範囲を「全体」にすると、索引の中を探せます。"

    ''' <summary>
    ''' 範囲 scope で探せない（zip の中を出していて、範囲が「全体」でない）なら、探さずに一覧に notice を出して True を返す（本文検索。本文索引には zip の中の
    ''' 文書がない。02 §5.6。名前検索は zip の目録から探す。M4-112）。
    ''' </summary>
    Private Function RefuseScopedSearchInZip(pane As ExplorerPane, scope As SearchScope, notice As String) As Boolean
        If scope = SearchScope.All OrElse Not IsInZip(pane) Then Return False
        CancelSearches(pane)
        _searchPending = False
        _openWait.Cancel(OpenWaitCancelReason.ScopedSearchRefused)
        _searchWaitingForIndex = False
        _searchWaitingForFullText = False
        ShowListMessage(pane, notice)
        Return True
    End Function

    ''' <summary>表示中の場所が zip の中か（検索結果・候補を出していても、その下の場所が zip の中なら True）。</summary>
    Private Function IsInZip(pane As ExplorerPane) As Boolean
        Return pane.Archive IsNot Nothing
    End Function

    ''' <summary>一覧に zip の中を出しているか（検索結果・候補の表示ではない）。一覧の項目と表示中の場所は、どれも zip の中のパス。</summary>
    Private Function InZipView(pane As ExplorerPane) As Boolean
        Return pane.Archive IsNot Nothing AndAlso Not pane.IsShowingResults
    End Function

    ''' <summary>
    ''' 前回のフォルダ・更新の再起動で覚える場所（02 §5.6・§10）: アクティブなペインの表示中のフォルダ。zip の中なら、zip のあるフォルダ（zip が変わる・消えると
    ''' 開けないため）。タブを出し直している途中は、履歴の今の項目（<see cref="RestorableFolderAt"/>。M4-184）。
    ''' </summary>
    Friend ReadOnly Property RestorableFolder As String
        Get
            ' ドライブの一覧は、起動の引数に渡せない（相対パスとして断られる）ので Nothing（引数なしの起動と同じく、前回のフォルダから出す。02 §5.7。M4-270）
            Dim folder As String = RestorableFolderAt(CurrentTab.ActiveIndex)
            Return If(DriveListLocation.IsPath(folder), Nothing, folder)
        End Get
    End Property

    ''' <summary>path が表示中の zip の中の項目か（zip 自身は含まない）。</summary>
    Private Function IsZipInnerPath(pane As ExplorerPane, path As String) As Boolean
        If pane.Archive Is Nothing OrElse String.IsNullOrEmpty(path) Then Return False
        Return path.StartsWith(pane.Archive.ZipPath.TrimEnd("\"c) & "\", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' path が表示中の zip の中の場所か（isFolder なら zip の根〔zip のパス〕も。zip ファイルそのものを指すとき〔検索結果の行など〕は isFolder が False）。
    ''' シェル・OS・索引には渡せない（04 §15）。
    ''' </summary>
    Private Function IsZipVirtual(pane As ExplorerPane, path As String, isFolder As Boolean) As Boolean
        If IsZipInnerPath(pane, path) Then Return True
        Return isFolder AndAlso pane.Archive IsNot Nothing AndAlso String.Equals(path, pane.Archive.ZipPath, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' 一覧に zip の中を出している、または検索結果で zip の中の項目を選んでいる（M4-112）なら、zip の中で使えない操作として、ステータスバーに notice を出して
    ''' True（02 §5.6）。
    ''' </summary>
    Private Function RefuseInZipView(Optional notice As String = ZipUnavailableNotice) As Boolean
        If Not InZipView(ActivePane) AndAlso Not ZipResultsSelected Then Return False
        MessageLabel.PlainText = notice
        Return True
    End Function

    ''' <summary>読み込んだ場所（ふだんのフォルダか、zip の中のフォルダ）。</summary>
    Private NotInheritable Class LoadedLocation

        Friend Sub New(contents As FolderContents, archive As ArchivePath, catalog As ZipCatalog)
            Me.Contents = contents
            Me.Archive = archive
            Me.Catalog = catalog
        End Sub

        Friend ReadOnly Property Contents As FolderContents

        ''' <summary>zip の中の場所（ふだんのフォルダなら Nothing）。</summary>
        Friend ReadOnly Property Archive As ArchivePath

        ''' <summary>zip の目録（ふだんのフォルダなら Nothing）。</summary>
        Friend ReadOnly Property Catalog As ZipCatalog

    End Class

    ''' <summary>
    ''' path を読み込む（UI スレッドの外で）。パスに名前が <c>.zip</c> の要素があれば、場所ごとの関所の長い順番（04 §14）を通して zip の中か（名前が <c>.zip</c>
    ''' のフォルダもある）を見て、zip の中なら目録から一覧を作る（隠し・システムの表示の切り替えは効かせない。02 §5.6）。クラウドのみの zip は、読む前に
    ''' 「ダウンロードしています…」と出す。allowDownload が False（変更の監視による読み直し）なら、クラウドのみの zip は読まない（利用者の操作でないのに
    ''' ダウンロードさせない。04 §9）。allowArchive が False（起動の引数）なら、zip の中のパスは見つからないパスと同じに扱う（zip の根は開く）。
    ''' </summary>
    ''' <exception cref="IO.IOException">時間内に読めない（場所が応答しない）・読めない。</exception>
    ''' <exception cref="IO.InvalidDataException">zip として読めない。</exception>
    Private Async Function LoadLocationAsync(pane As ExplorerPane, path As String, showHidden As Boolean, token As CancellationToken, allowArchive As Boolean,
                                             allowDownload As Boolean, Optional listing As ListingProgress = Nothing) As Task(Of LoadedLocation)
        ' ドライブの一覧（印の場所）は読まない（行はフォームが覚えたドライブから作る。02 §5.7。M4-270）
        If DriveListLocation.IsPath(path) Then Return New LoadedLocation(New FolderContents(DriveListLocation.Path, New List(Of FileEntry)()), Nothing, Nothing)
        If ArchivePath.ZipCandidates(path).Count = 0 Then
            Dim contents As FolderContents = Await Task.Run(Function() FolderContents.Load(_enumerator, path, showHidden, token, listing))
            Return New LoadedLocation(contents, Nothing, Nothing)
        End If
        ' クラウドのみの zip を読む前の知らせ（作業のスレッドから、UI スレッドへ渡す。読み込みを始めたペインの件数の所に出す。M4-172 のレビュー）
        Dim downloading As IProgress(Of String) = New Progress(Of String)(
            Sub(text)
                If Not token.IsCancellationRequested AndAlso Not IsDisposed Then ShowCount(pane, text)
            End Sub)
        Dim result As GateResult(Of LoadedLocation) = Await AppServices.PreviewReads.RunLongAsync(
            path, Function() ReadLocation(path, showHidden, token, allowArchive, allowDownload, Sub() downloading.Report("ダウンロードしています…")),
            ReadGate.LongReadTimeout, turnCancellation:=token)
        If result.Outcome <> GateOutcome.Completed Then Throw New IO.IOException("時間内に読めませんでした（場所が応答しません）")
        Return result.Value
    End Function

    ''' <summary><see cref="LoadLocationAsync"/> の読み込み（関所の中。UI スレッドから呼ばない）。</summary>
    Private Function ReadLocation(path As String, showHidden As Boolean, token As CancellationToken, allowArchive As Boolean, allowDownload As Boolean,
                                  downloading As Action) As LoadedLocation
        Dim browser As New ZipBrowser(AppServices.ZipCatalogs, New FileAttributesReader())
        Dim location As ArchivePath = browser.Split(path)
        If location Is Nothing Then Return New LoadedLocation(FolderContents.Load(_enumerator, path, showHidden, token), Nothing, Nothing)
        If Not allowArchive AndAlso Not location.IsRoot Then Throw New IO.DirectoryNotFoundException("zip の中のパスは、起動の引数では開けません: " & path)
        token.ThrowIfCancellationRequested()
        Dim listing As ZipFolderListing = browser.List(location,
            Sub()
                If Not allowDownload Then Throw New IO.IOException("zip がクラウドにだけあるので、読み直していません（F5 で読み直せます）")
                downloading()
            End Sub)
        Return New LoadedLocation(listing.Contents, listing.Location, listing.Catalog)
    End Function

    ''' <summary>
    ''' zip の中を出しているときの、項目の右クリックのメニュー（02 §5.5 の「zip の中の右クリック」。M4-106・M4-108・M4-109・M4-111）: 開く・新しいタブで開く・
    ''' 新しいウィンドウで開く（フォルダ 1 つ）、開く（Markdown 以外のファイル 1 つ。取り出して既定のアプリで）、ビューワで開く・新しいウィンドウで開く
    ''' （Markdown 1 つ。取り出して）、コピー（取り出してクリップボードへ）・削除・名前の変更（1 つ）、パスのコピー。「その他のオプションを確認」は出さない
    ''' （Shift でも、このメニュー）。zip の中で探した検索結果の行（M4-112）では、1 つなら「場所を開く」を足し、削除・名前の変更は出さない。
    ''' </summary>
    Private Sub ShowZipItemMenu(position As Point)
        If IsDisposed OrElse IsRenaming() OrElse _showingContextMenu OrElse ActivePane.List.SelectedIndices.Count = 0 Then Return
        Dim selected As List(Of Tuple(Of String, Boolean)) = SelectedItemsForPin()
        If selected.Count = 0 Then Return
        Dim folder As String = ActivePane.Contents.Path
        ' 検索結果の zip の中の項目（M4-112）: 場所を開くを足し、削除・名前の変更は出さない（zip の中のフォルダで行う）。Ctrl+Enter は場所を開く
        Dim results As Boolean = ActivePane.IsShowingResults
        Dim rows As List(Of SearchResultRow) = ActivePane.ResultRows
        Dim elsewhereKey As String = If(results, "", vbTab & "Ctrl+Enter")
        Dim paths As List(Of String) = selected.Select(Function(item) item.Item1).ToList()
        Dim items As New List(Of AppMenuItem)()
        If selected.Count = 1 AndAlso selected(0).Item2 Then
            ' 行の番号は、実行するときに引き直す（メニューを出している間に並びが替わっても、選んでいる項目を開く）
            items.Add(New AppMenuItem("開く" & vbTab & "Enter", AddressOf OpenFocusedSelection))
            If results Then items.Add(New AppMenuItem("場所を開く" & vbTab & "Ctrl+Enter", Sub() OpenSelectedResult(ActivePane, location:=True)))
            items.Add(New AppMenuItem("新しいタブで開く" & elsewhereKey, Sub() OpenIndexElsewhere(ActivePane.FocusedSelectedIndex(), newTab:=True)))
            items.Add(New AppMenuItem("新しいウィンドウで開く", Sub() OpenIndexElsewhere(ActivePane.FocusedSelectedIndex(), newTab:=False)))
            items.Add(Nothing)
        ElseIf selected.Count = 1 Then
            ' ファイルは、取り出してから開く（M4-108）
            If IsMarkdownName(FolderPath.GetName(selected(0).Item1)) Then
                items.Add(New AppMenuItem("ビューワで開く" & vbTab & "Enter", AddressOf OpenFocusedSelection))
                If results Then items.Add(New AppMenuItem("場所を開く" & vbTab & "Ctrl+Enter", Sub() OpenSelectedResult(ActivePane, location:=True)))
                items.Add(New AppMenuItem("新しいウィンドウで開く" & elsewhereKey, Sub() OpenIndexElsewhere(ActivePane.FocusedSelectedIndex(), newTab:=False)))
            Else
                items.Add(New AppMenuItem("開く" & vbTab & "Enter", AddressOf OpenFocusedSelection))
                If results Then items.Add(New AppMenuItem("場所を開く" & vbTab & "Ctrl+Enter", Sub() OpenSelectedResult(ActivePane, location:=True)))
            End If
            items.Add(Nothing)
        End If
        items.Add(New AppMenuItem("コピー" & vbTab & "Ctrl+C", Sub() CopySelection(False)))
        If Not results Then
            items.Add(New AppMenuItem("削除" & vbTab & "Delete", Sub() DeleteSelection(toRecycleBin:=True)))
            ' メニューが閉じてから編集を始める（M4-111）
            If selected.Count = 1 Then items.Add(New AppMenuItem("名前の変更" & vbTab & "F2", Sub() BeginInvoke(New MethodInvoker(Sub() BeginRename(ActivePane)))))
        End If
        items.Add(Nothing)
        items.Add(New AppMenuItem("パスのコピー" & vbTab & "Ctrl+Shift+C", AddressOf CopySelectionPaths))
        TrackZipMenu(position, items,
                     Function()
                         Dim current As List(Of String) = SelectedItemsForPin().Select(Function(item) item.Item1).ToList()
                         Dim sameView As Boolean = If(results, ActivePane.IsShowingResults AndAlso ActivePane.ResultRows Is rows,
                                                      InZipView(ActivePane) AndAlso String.Equals(ActivePane.Contents.Path, folder, StringComparison.OrdinalIgnoreCase))
                         Return sameView AndAlso current.Count = paths.Count AndAlso Not current.Except(paths, StringComparer.OrdinalIgnoreCase).Any()
                     End Function)
    End Sub

    ''' <summary>
    ''' zip の中を出しているときの、空いた所の右クリックのメニュー（02 §5.5 の「zip の中の右クリック」。M4-106・M4-109・M4-111）: 新規作成 ▸（フォルダー・
    ''' テキスト ドキュメント・Markdown）、貼り付け、最新の情報に更新、すべて展開（表示中の zip のすべて）、パスのコピー（表示中の zip の中のパス）。選ばれたら、
    ''' 表示中の場所が替わっていない・項目を選んでいないことを確かめてから、キーと同じ処理を呼ぶ。
    ''' </summary>
    Private Sub ShowZipBackgroundMenu(position As Point)
        If IsDisposed OrElse IsRenaming() OrElse _showingContextMenu Then Return
        Dim folder As String = ActivePane.Contents.Path
        Dim zipPath As String = ActivePane.Archive.ZipPath
        Dim actions As New Dictionary(Of Integer, MethodInvoker) From {
            {1, Sub() CreateNewItem(NewItemKind.Folder)},
            {2, Sub() CreateNewItem(NewItemKind.TextDocument)},
            {3, Sub() CreateNewItem(NewItemKind.MarkdownDocument)},
            {4, AddressOf PasteFiles},
            {5, AddressOf Reload},
            {6, Sub() ExtractAll(zipPath)},
            {7, AddressOf CopySelectionPaths}}
        Dim command As Integer
        _showingContextMenu = True
        Try
            Using menu As New PopupMenu()
                Dim create As PopupMenu = menu.AddSubmenu("新規作成")
                create.Add(1, "フォルダー" & vbTab & "Ctrl+Shift+N")
                create.Add(2, "テキスト ドキュメント")
                create.Add(3, "Markdown")
                menu.AddSeparator()
                menu.Add(4, "貼り付け" & vbTab & "Ctrl+V", ClipboardHasFiles())
                menu.Add(5, "最新の情報に更新" & vbTab & "F5")
                menu.AddSeparator()
                menu.Add(6, "すべて展開")
                menu.Add(7, "パスのコピー" & vbTab & "Ctrl+Shift+C")
                command = menu.Track(Handle, position.X, position.Y)
            End Using
            If command <= 0 OrElse IsDisposed OrElse Not actions.ContainsKey(command) Then Return
            If Not InZipView(ActivePane) OrElse Not String.Equals(ActivePane.Contents.Path, folder, StringComparison.OrdinalIgnoreCase) OrElse ActivePane.List.SelectedIndices.Count > 0 Then
                MessageLabel.PlainText = "表示中の場所か選んでいる項目が替わったので、実行しませんでした"
                Return
            End If
            actions(command).Invoke()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "zip の中の空いた所の右クリックメニューを出せなかった・実行できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "右クリックメニューの項目を実行できませんでした（" & ex.Message & "）"
        Finally
            _showingContextMenu = False
        End Try
    End Sub

    ''' <summary>
    ''' zip の中の右クリックのメニュー（items。区切りは Nothing）を出し、選ばれたら、メニューを出したときから表示中の場所と選択が替わっていない（unchanged）
    ''' ことを確かめてから、キーと同じ処理を呼ぶ。
    ''' </summary>
    Private Sub TrackZipMenu(position As Point, items As List(Of AppMenuItem), unchanged As Func(Of Boolean))
        Dim command As Integer
        _showingContextMenu = True
        Try
            Using menu As New PopupMenu()
                ' 番号は 1 から（項目の順）
                For index As Integer = 0 To items.Count - 1
                    If items(index) Is Nothing Then
                        menu.AddSeparator()
                    Else
                        menu.Add(index + 1, items(index).Text, items(index).Enabled)
                    End If
                Next
                command = menu.Track(Handle, position.X, position.Y)
            End Using
            If command <= 0 OrElse IsDisposed OrElse items(command - 1) Is Nothing Then Return
            If Not unchanged() Then
                MessageLabel.PlainText = "表示中の場所か選んでいる項目が替わったので、実行しませんでした"
                Return
            End If
            items(command - 1).Action.Invoke()
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "zip の中の右クリックメニューを出せなかった・実行できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "右クリックメニューの項目を実行できませんでした（" & ex.Message & "）"
        Finally
            _showingContextMenu = False
        End Try
    End Sub

    ''' <summary>
    ''' パンくずの区切り（▸）のドロップダウンに、表示中の zip の中の path（zip の根も）のフォルダを、目録から並べる（読み直さない。02 §5.6）。目録を読めて
    ''' いなければ、その旨を出す。
    ''' </summary>
    Private Sub ShowArchiveBreadcrumbMenu(pane As ExplorerPane, separator As ToolStripDropDownButton, path As String, nextName As String)
        Dim contents As FolderContents = Nothing
        If pane.Archive IsNot Nothing AndAlso pane.ArchiveCatalog IsNot Nothing Then
            contents = pane.ArchiveCatalog.ListFolder(ArchivePath.Create(pane.Archive.ZipPath, path.Substring(pane.Archive.ZipPath.Length)))
        End If
        If contents Is Nothing Then
            SetBreadcrumbMenuMessage(separator, "開けません（zip の中を読めていません）")
            Return
        End If
        FillBreadcrumbMenu(separator, path, contents.Entries.Where(Function(entry) entry.IsDirectory).ToList(), nextName)
    End Sub

    ''' <summary>
    ''' path の上のフォルダのうち、今もあるいちばん近いもの（表示中の場所が消えたとき。UI スレッドから呼ばない）。zip の中なら、まず zip の中で探し（目録の
    ''' 覚え。02 §5.6）、zip ごと消えた・読めないなら、zip のあるフォルダから上を探す。
    ''' </summary>
    Private Shared Function FindExistingAncestor(path As String) As String
        Dim start As String = path
        If ArchivePath.ZipCandidates(path).Count > 0 Then
            Dim browser As New ZipBrowser(AppServices.ZipCatalogs, New FileAttributesReader())
            Dim location As ArchivePath = browser.Split(path)
            If location IsNot Nothing Then
                Dim inside As String = browser.FindExistingFolder(location)
                If inside IsNot Nothing Then Return inside
                start = location.ZipPath
            End If
        End If
        Dim current As String = FolderPath.GetParent(start)
        While current IsNot Nothing
            If IO.Directory.Exists(LongPath.ToExtended(current)) Then Return current
            current = FolderPath.GetParent(current)
        End While
        Return Nothing
    End Function

End Class
