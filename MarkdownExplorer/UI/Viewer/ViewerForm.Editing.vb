Imports System.Runtime.InteropServices
Imports System.Threading
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Notices
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform

' ビューワの簡易編集（02 §7.7、03 §2.3、04 §7.4。M4-54〜M4-56）。編集モードの切り替え、打った文字の書き戻しと確かめ、右クリックメニューのブロックの操作、
' 元に戻す・やり直す、保存、未保存の変更の確かめ（閲覧モードに戻る・別の文書へ移る・F5・閉じる・外部エディタ・OS のシャットダウン）、編集モードの
' 自動リロード。文字の扱いと保存の中身は Core（EditSession・EditRendering・EditableFile）にあり、ここにはページとのやり取りと画面の動きだけを書く。
' XML コメントは ViewerForm.vb の側にだけ書く（部分クラスでは 1 つだけ）。
Partial Public Class ViewerForm

    ''' <summary>編集の状態（閲覧モードでは Nothing）。</summary>
    Private _edit As EditSession

    ''' <summary>編集している文書のパス。</summary>
    Private _editPath As String

    ''' <summary>編集のためにファイルを読んでいる（編集モードに入る・F5 で読み直す。その間は [編集] を押せない）。</summary>
    Private _editReading As Boolean

    ''' <summary>編集の本文を描いた回数（描く間にまた描き始めたら、古い結果は出さない）。</summary>
    Private _editRenderVersion As Integer

    ''' <summary>最後にページへ送った編集の本文の目印（ページからのメッセージの目印と比べる）。</summary>
    Private _editToken As String

    ''' <summary>ページが知らせた、直しているもの（ランの文字・ソースの編集の入力欄・なし）。</summary>
    Private _pageEditKind As PageEditStateKind = PageEditStateKind.None

    ''' <summary>ページが知らせた、文字を直しているラン（直していなければ -1。操作の前に、その編集を終える。M4-124）。</summary>
    Private _editingRun As Integer = -1

    ''' <summary>ランを書き戻してから、文字の編集を終えるまでの間（終えたら、ページ内検索の強調を打った後の本文で照合し直す）。</summary>
    Private _typedInRun As Boolean

    ''' <summary>確かめの変換をしている編集（していなければ Nothing。編集ごとに 1 つ）。</summary>
    Private _checkingSession As EditSession

    ''' <summary>動いている確かめ（結果は確かめの結果。確かめられなかったら Nothing。操作の前の確かめが待つ。M4-124）。</summary>
    Private _checkTask As Task(Of CheckOutcome?)

    ''' <summary>
    ''' 操作の前の確かめを待っている数（0 でなければ、確かめで描き直すときの知らせを、操作をやめた知らせにする。待っている間に、別の項目を選んで重なる
    ''' ことがあるので数える。M4-124）。
    ''' </summary>
    Private _operationWaiting As Integer

    ''' <summary>保存している間の Task（書き終えたら Nothing。結果は保存できたか）。</summary>
    Private _saveTask As Task(Of Boolean)

    ''' <summary>保存している間に届いた自動リロードの知らせ（書き終えてから比べる）。</summary>
    Private _reloadAfterSave As Boolean

    ''' <summary>ソースの編集の入力欄を出していたので、自動リロードの読み直しを見送った（入力欄を閉じたら比べ直す）。</summary>
    Private _reloadSkipped As Boolean

    ''' <summary>未保存の変更の確かめをしている（その間の、ほかの確かめ・閉じる操作は受けない）。</summary>
    Private _confirming As Boolean

    ''' <summary>ページとの同期（<c>editsync</c>）の番号と、返事を待つもの（番号ごと。ページの返事は、その番号までのすべてを解く）。</summary>
    Private _syncId As Integer
    Private ReadOnly _syncWaiters As New Dictionary(Of Integer, TaskCompletionSource(Of Boolean))()

    ''' <summary>右クリックメニューの対象（ページが知らせたもの）。</summary>
    Private _menuTarget As PageEditMenu

    ''' <summary>
    ''' 最後に出した右クリックメニューの、ページの番号（まだ出していなければ 0）。閉じた知らせと、ページの知らせとの突き合わせに使う。編集モードを終えても
    ''' 消さない。ページを読み直したら 0 に戻す（ページが 1 から数え直すため。M4-239）。
    ''' </summary>
    Private _shownMenuId As Integer

    ''' <summary>出している足す入力欄（ページに頼んだもの。確定は、これと番号などの合うものだけを受ける。出していなければ Nothing。M4-125）。</summary>
    Private _insertRequest As PageEditInsert

    ''' <summary>足す入力欄の番号（頼むたびに増やす）。</summary>
    Private _insertId As Integer

    ''' <summary>
    ''' 出している Markdown を追加の入力欄の足す所（ページに頼んだもの。確定は、目印・ブロック・上か下かの合うものだけを受ける。出していなければ
    ''' Nothing。M4-127）。
    ''' </summary>
    Private _markdownRequest As MarkdownInsertRequest

    ''' <summary>
    ''' 出している図の編集の図（ページに頼んだもの。確定は、目印・ブロックの合うものだけを受ける。出していなければ Nothing。M4-128）。
    ''' </summary>
    Private _diagramRequest As DiagramEditRequest

    ''' <summary>
    ''' 出している「ソースを編集」の入力欄のブロック（ページに頼んだもの。確定は、目印・ブロックの合うものだけを受ける。出していなければ Nothing。
    ''' 04 §7.4 の「ページは信頼しない」。M4-294）。
    ''' </summary>
    Private _sourceRequest As SourceEditRequest

    ''' <summary>題に付けている未保存の印（変わったときだけ題を出し直す）。</summary>
    Private _titleDirty As Boolean

    ''' <summary>OS のシャットダウンの画面に出している理由（出していなければ Nothing）。</summary>
    Private _shutdownReason As String

    ''' <summary>ページとの同期を待つ上限（返らなければ、持っている中身で進む。04 §7.4）。</summary>
    Private Const SyncTimeoutMilliseconds As Integer = 2000

    Private Const SavingText As String = "保存しています…"

    ''' <summary>
    ''' 操作の前の確かめで描き直したので、操作をやめた（02 §7.7 の右クリックメニュー。07 §1 の 371・373。書式が変わったときと、見出しの文字を変えて
    ''' 目次の名前が変わっただけのときの両方で出す）。
    ''' </summary>
    Private Const OperationRedrawnText As String = "打った文字に合わせて本文を描き直したので、操作をやめました（もう一度操作してください）"

    ''' <summary>メニューを出した後に描き直したので、操作をやめた。</summary>
    Private Const StaleMenuText As String = "本文を描き直したので、操作をやめました（もう一度、右クリックしてください）"

    ''' <summary>リンクのダイアログを出している間に描き直したので、リンクを設定しなかった（02 §7.7。M4-231）。</summary>
    Private Const StaleLinkText As String = "ダイアログを出している間に本文を描き直したので、リンクを設定しませんでした（もう一度操作してください）"

    ''' <summary>右クリックメニューのリンクの項目の名前（リンクの文字の上では「リンクを編集...」。03 §2.3。M4-231）。</summary>
    Private Const SetLinkText As String = "リンクを設定(&H)..."
    Private Const EditLinkText As String = "リンクを編集(&H)..."

    ''' <summary>編集の本文の表示の時間の記録の頭（ログで、閲覧モードの表示と見分ける）。</summary>
    Private Const EditTimingLabel As String = "編集の本文 "
    Private Const SavedText As String = "保存しました"

    ''' <summary>編集モードで、未保存の変更がある。</summary>
    Private ReadOnly Property IsEditDirty As Boolean
        Get
            Return _edit IsNot Nothing AndAlso _edit.IsDirty
        End Get
    End Property

    ''' <summary>
    ''' [再起動して更新] で確かめなしに閉じてよいか（02 §11.3 の 7。M4-67）。閉じられないわけ（なければ Nothing）: 未保存の変更・保存の途中・ソースの編集の入力欄・
    ''' 「PDF に出力」のウィンドウ。
    ''' </summary>
    Friend Function UpdateCloseBlocker() As String
        If IsEditDirty Then Return "保存していない変更があるビューワがあります（" & Text & "）。保存するか変更を捨ててから、もう一度押してください。"
        If _saveTask IsNot Nothing Then Return "保存しているビューワがあります。保存が終わってから、もう一度押してください。"
        If _pageEditKind = PageEditStateKind.Source Then Return "ソースの編集・図の編集・足す入力欄を出しているビューワがあります。確定するか取り消してから、もう一度押してください。"
        If _pdfExport IsNot Nothing AndAlso Not _pdfExport.IsDisposed Then Return "「PDF に出力」のウィンドウを開いているビューワがあります。閉じてから、もう一度押してください。"
        Return Nothing
    End Function

    ''' <summary>表示している文書のパス（なければ Nothing。更新した新しい版で開き直す。02 §11.3 の 7）。</summary>
    Friend ReadOnly Property CurrentDocument As String
        Get
            Return _history.Current
        End Get
    End Property

    ''' <summary>編集モードに入れる（Markdown の本文を出していて、ファイルを読んでいない）。</summary>
    Private ReadOnly Property CanEnterEditMode As Boolean
        Get
            Return _viewerReady AndAlso _page IsNot Nothing AndAlso _showingDocument AndAlso Not _guideShown AndAlso Not _editReading AndAlso
                _shownPath IsNot Nothing AndAlso String.Equals(_shownPath, _history.Current, StringComparison.OrdinalIgnoreCase) AndAlso Not CurrentInZip
        End Get
    End Property

    ''' <summary>ページからの簡易編集のメッセージを受ける（本文の WebView2 を用意したときに 1 回）。</summary>
    Private Sub ConnectEditing()
        _page.EditRunReceived = AddressOf OnEditRun
        _page.EditStateReceived = AddressOf OnEditState
        _page.EditMenuRequested = AddressOf EditMenuLater
        _page.EditMenuDismissed = AddressOf EditMenuDismissLater
        _page.EditMenuKeyPressed = AddressOf EditMenuKeyLater
        _page.EditLinkRequested = AddressOf EditLinkLater
        _page.EditSourceCommitted = AddressOf OnEditSourceCommitted
        _page.EditInsertCommitted = AddressOf OnEditInsertCommitted
        _page.EditInsertLimited = AddressOf OnEditInsertLimited
        _page.EditRunLimited = AddressOf OnEditRunLimited
        _page.EditDiagramCommitted = AddressOf OnEditDiagramCommitted
        _page.EditDiagramOpened = AddressOf OnEditDiagramOpened
        _page.EditSynced = AddressOf OnEditSynced
        _page.EditDenied = AddressOf OnEditDenied
        _page.EditPageReloaded = AddressOf EditPageReloadedLater
    End Sub

    ' ---- 画面の状態 ----

    ''' <summary>[編集]・[保存]・ステータスバーの「編集モード」・題の「*」・[PDF]・シャットダウンの理由を、今の状態に合わせる。</summary>
    Private Sub UpdateEditUi()
        If IsDisposed Then Return
        Dim editing As Boolean = _edit IsNot Nothing
        Dim dirty As Boolean = IsEditDirty
        Dim enterable As Boolean = editing OrElse CanEnterEditMode
        If EditModeButton.Enabled <> enterable Then EditModeButton.Enabled = enterable
        If EditModeButton.Checked <> editing Then EditModeButton.Checked = editing
        If SaveButton.Available <> editing Then
            SaveButton.Available = editing
            FitPathLabel()
        End If
        Dim savable As Boolean = dirty AndAlso _saveTask Is Nothing
        If SaveButton.Enabled <> savable Then SaveButton.Enabled = savable
        Dim label As String = If(Not editing, "", If(dirty, "編集モード（未保存）", "編集モード"))
        If EditModeLabel.PlainText <> label OrElse EditModeLabel.Available <> (label.Length > 0) Then SetStatusLabel(EditModeLabel, label)
        If _titleDirty <> dirty Then
            _titleDirty = dirty
            ShowTitle()
            ' また直し始めたら、前の「保存しました」は消す
            If dirty Then MessageLabel.ClearIfOwnedBy(StatusNoticeOwner.Saved)
        End If
        UpdatePdfButton()
        UpdateShutdownBlock()
        UpdateArchiveUi()
        ' 集中モードでも、編集モードの間はステータスバーを出す（M4-330）
        UpdateStatusBarVisible()
    End Sub

    ''' <summary>
    ''' 未保存の変更がある間は、OS のシャットダウン・ログオフの画面に理由を出す（02 §7.7。閉じるのを止めるのは FormClosing。理由を先に付けておくと、
    ''' OS が止めたアプリの一覧に理由を出す）。
    ''' </summary>
    Private Sub UpdateShutdownBlock()
        Dim reason As String = Nothing
        If IsEditDirty AndAlso _editPath IsNot Nothing Then reason = If(FolderPath.GetName(_editPath), _editPath) & " に未保存の変更があります"
        If String.Equals(reason, _shutdownReason, StringComparison.Ordinal) OrElse Not IsHandleCreated Then Return
        If reason Is Nothing Then
            EditingNativeMethods.ClearShutdownReason(Me)
        ElseIf Not EditingNativeMethods.SetShutdownReason(Me, reason) Then
            AppServices.Log.Write(LogLevel.Warning, "ビューワ: シャットダウンの画面に出す理由を付けられなかった（エラー " & Marshal.GetLastWin32Error().ToString(Globalization.CultureInfo.InvariantCulture) & "）")
        End If
        _shutdownReason = reason
    End Sub

    Private Sub EditModeButton_Click(sender As Object, e As EventArgs) Handles EditModeButton.Click
        ToggleEditMode()
    End Sub

    Private Sub SaveButton_Click(sender As Object, e As EventArgs) Handles SaveButton.Click
        SaveFromCommand()
    End Sub

    ' ---- 編集モードに入る・終える ----

    ''' <summary>編集モードの切り替え（Ctrl+E・[編集]・メニューの「編集モードを終える」）。</summary>
    Private Sub ToggleEditMode()
        If IsDisposed Then Return
        If _edit IsNot Nothing Then
            LeaveEditMode()
        ElseIf CanEnterEditMode Then
            StartEditing(_shownPath, restarting:=False)
        ElseIf CurrentInZip Then
            ' zip の中の文書は閲覧だけ（02 §5.6。M4-108a）
            MessageLabel.PlainText = Core.Viewer.ArchiveDocument.ReadOnlyText
        End If
    End Sub

    ''' <summary>閲覧モードに戻る（未保存の変更があれば確かめる。閲覧モードは、いつもファイルの中身を出す。02 §7.7）。</summary>
    Private Sub LeaveEditMode()
        Dim path As String = _editPath
        AfterConfirmingEdits(Sub()
                                 EndEditing()
                                 If path IsNot Nothing AndAlso _viewerReady Then LoadDocument(path, keepScroll:=True)
                             End Sub)
    End Sub

    ''' <summary>F5（編集モードのまま、ファイルを読み直す。未保存の変更があれば確かめる。02 §7.7）。</summary>
    Private Sub RestartEditing()
        Dim path As String = _editPath
        If path Is Nothing OrElse _editReading Then Return
        AfterConfirmingEdits(Sub() StartEditing(path, restarting:=True))
    End Sub

    ''' <summary>
    ''' 編集のためにファイルを読み（場所ごとの関所の長い順番。UI スレッドの外で）、読めたら編集を始める（今の編集は替え、元に戻す履歴は捨てる）。編集できない・
    ''' 読めないときは、ステータスバーにわけを出す。restarting（F5）なら、そのときは閲覧モードに戻して、ファイルの中身（読めなければその知らせ）を出す。
    ''' </summary>
    Private Async Sub StartEditing(path As String, restarting As Boolean)
        If _editReading OrElse path Is Nothing Then Return
        _editReading = True
        UpdateEditUi()
        ' 編集モードに入る時間（読み直し・変換・描画）を記録する（01 §7.1。Debug の記録）
        Dim started As Long = Stopwatch.GetTimestamp()
        Dim version As Integer = _loadVersion
        ' F5 で読み直す間に打った文字は捨てない（読み終えたときにソースが替わっていたら、置き換えない）
        Dim previous As EditSession = _edit
        Dim previousVersion As Integer = If(previous Is Nothing, 0, previous.Version)
        Dim read As EditFileRead = Nothing
        Dim problem As String = Nothing
        Try
            Dim reader As IFileEntryReader = New FileAttributesReader()
            Dim result As GateResult(Of EditFileRead) =
                Await AppServices.PreviewReads.RunLongAsync(path, Function() EditFileRead.Load(path, reader, allowCloudDownload:=True), ReadGate.LongReadTimeout)
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    problem = "時間内に読めませんでした（ネットワークの場所が応答しない、ダウンロードに時間がかかっているなど）。"
                Case GateOutcome.Busy
                    problem = "確認中です（この場所への前の読み込みが、まだ終わっていません）。"
                Case Else
                    read = result.Value
                    problem = EditableFile.RefusalText(read.Read)
            End Select
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 編集のために読めなかった: " & path & "（" & ex.GetType().Name & "）")
            problem = "読めませんでした。" & DocumentReader.FailureText(ex, path)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 編集のために読めなかった: " & path, ex)
            problem = "読めませんでした（ログを確認してください）。"
        Finally
            _editReading = False
        End Try
        If IsDisposed Then Return
        ' 読む間に別の文書を開いた・読み直した（その文書の表示を優先する）
        If version <> _loadVersion OrElse Not String.Equals(path, _history.Current, StringComparison.OrdinalIgnoreCase) Then
            UpdateEditUi()
            Return
        End If
        If restarting AndAlso (_edit IsNot previous OrElse (previous IsNot Nothing AndAlso previous.Version <> previousVersion)) Then
            MessageLabel.PlainText = "読み直す間に文字を直したので、読み直しをやめました（F5 でもう一度読み直せます）"
            UpdateEditUi()
            Return
        End If
        If problem IsNot Nothing Then
            If restarting AndAlso _edit IsNot Nothing Then
                EndEditing()
                If _viewerReady Then LoadDocument(path, keepScroll:=True)
            End If
            MessageLabel.PlainText = If(restarting, "編集モードを終えました: ", "編集モードに入れません: ") & problem
            UpdateEditUi()
            Return
        End If
        StartSession(path, read, started)
        ClearReloadNotice()
        If Not restarting Then AppServices.Log.Write(LogLevel.Info, "ビューワ: 編集モードに入った: " & path)
    End Sub

    ''' <summary>読んだ中身で編集を始め（元に戻す履歴は空）、編集の本文を描く。</summary>
    Private Sub StartSession(path As String, read As EditFileRead, Optional started As Long = 0)
        ' 進んでいる閲覧モードの読み込み（自動リロード・F5・閲覧モードに戻ったときの読み直し）の結果は出さない（編集の本文を上書きしないように）
        _loadVersion += 1
        If _loadCancellation IsNot Nothing Then _loadCancellation.Cancel()
        ' 前の編集の知らせ（保存しました・書式が変わりましたなど）は消す
        MessageLabel.PlainText = ""
        _edit = New EditSession(read.Read.Text, read.Read.Encoding, read.Read.Stamp)
        _editPath = path
        _pageEditKind = PageEditStateKind.None
        _editingRun = -1
        _insertRequest = Nothing
        _markdownRequest = Nothing
        _diagramRequest = Nothing
        _sourceRequest = Nothing
        _typedInRun = False
        _reloadSkipped = False
        ShowStatus(ViewerStatus.For(New DecodedText(read.Read.Encoding, Nothing).EncodingName, read.Read.Size, read.LastWriteTimeUtc))
        RenderEdit(started:=started)
        UpdateEditUi()
    End Sub

    ''' <summary>編集をやめる（変更は捨てる。本文は呼び出し側が出し直す）。</summary>
    Private Sub EndEditing()
        If _edit Is Nothing Then Return
        AppServices.Log.Write(LogLevel.Info, "ビューワ: 編集モードを終えた: " & _editPath)
        ' 編集の知らせは消す（わけを出すときは、呼び出し側が後で出す）
        MessageLabel.PlainText = ""
        _edit = Nothing
        _editPath = Nothing
        _editToken = Nothing
        ' 描いている途中の編集の本文は出さない
        _editRenderVersion += 1
        _pageEditKind = PageEditStateKind.None
        _editingRun = -1
        _insertRequest = Nothing
        _markdownRequest = Nothing
        _diagramRequest = Nothing
        _sourceRequest = Nothing
        _typedInRun = False
        _reloadAfterSave = False
        _reloadSkipped = False
        ' 出したままのメニューは閉じる（項目はもう何もしない。閉じた知らせで、ページの行の強調も消える。M4-239）
        If Not IsDisposed AndAlso EditMenu.Visible Then EditMenu.Close(ToolStripDropDownCloseReason.AppClicked)
        _menuTarget = Nothing
        ReleaseSyncWaiters()
        UpdateEditUi()
    End Sub

    ' ---- 編集の本文を描く ----

    ''' <summary>
    ''' 手元のソース（未保存の変更を含む）から編集の本文を描き、見えている位置を保って出す（04 §7.4）。shift は、置き換えで行がずれる分（ページが位置の目印の
    ''' 行を直す）。notice は、出した後にステータスバーに出す知らせ。描く間に打った文字があれば、描き直す（打った文字は行をずらさないので、同じずれを使う）。
    ''' </summary>
    Private Async Sub RenderEdit(Optional shift As LineShift = Nothing, Optional notice As String = Nothing, Optional started As Long = 0)
        Dim session As EditSession = _edit
        If session Is Nothing OrElse _page Is Nothing OrElse Not _viewerReady Then Return
        _editRenderVersion += 1
        Dim version As Integer = _editRenderVersion
        Dim path As String = _editPath
        Dim externalImages As Boolean = _externalImages
        Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
        Try
            ' ソースの編集の入力欄を出しているなら、描き直す前に確定してもらう（描き直しで、入力欄に打った文字を捨てない。確定で描き直したら、そちらを出す）
            If _pageEditKind = PageEditStateKind.Source Then
                Await SyncPageAsync()
                If IsDisposed OrElse _edit IsNot session OrElse version <> _editRenderVersion Then Return
            End If
            Do
                Dim sourceVersion As Integer = session.Version
                Dim source As String = session.Text
                Dim converting As Long = Stopwatch.GetTimestamp()
                Dim view As EditView = Await Task.Run(Function() EditRendering.Render(source, path, externalImages, hardLineBreaks))
                If IsDisposed OrElse _edit IsNot session OrElse version <> _editRenderVersion OrElse _page Is Nothing OrElse Not _viewerReady Then Return
                If session.Version <> sourceVersion Then Continue Do
                session.SetMap(view.Map)
                _editToken = view.Map.Token
                _pageEditKind = PageEditStateKind.None
                _editingRun = -1
                ' 描き直した本文には、足す入力欄・Markdown を追加の入力欄はもうない
                _insertRequest = Nothing
                _markdownRequest = Nothing
                _diagramRequest = Nothing
                _sourceRequest = Nothing
                _typedInRun = False
                _files.DocumentPath = path
                ' 時間の始点は、操作の時点（メニューの項目を押した・編集モードに入り始めた。なければ変換の始め）。読み込みの欄に、変換までの待ち（同期・読み直し）を入れる
                Dim begun As Long = If(started <> 0, started, converting)
                Dim timing As New RenderTiming(EditTimingLabel & path, begun, (converting - begun) * 1000.0 / Stopwatch.Frequency, RenderTiming.Since(converting))
                _page.ShowEdit(view.Html, view.Map.Token, timing, keepScroll:=True, shift:=shift)
                ShowOutline(view.Map.Outline)
                If notice IsNot Nothing Then MessageLabel.PlainText = notice
                ' ページ内検索・本文検索の強調を、描き直した本文で付け直す（02 §7.7）
                RefreshFind(True)
                RefreshBodyHighlight(scroll:=False)
                Exit Do
            Loop
        Catch ex As DocumentTooComplexException
            If Not IsDisposed AndAlso _edit Is session Then MessageLabel.PlainText = "入れ子が深すぎるので、表示できません（Ctrl+Z で戻せます）。"
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 編集の本文を描けなかった: " & path, ex)
            If Not IsDisposed AndAlso _edit Is session Then MessageLabel.PlainText = "編集の本文を描けませんでした（ログを確認してください）。"
        End Try
    End Sub

    ''' <summary>描画のプロセスを読み直した（ページが空になった）。今のソースから描き直す（WebView2 のイベントの中なので、後に回す）。</summary>
    Private Sub EditPageReloadedLater()
        PostToUi(Sub()
                     If IsDisposed OrElse Not _viewerReady Then Return
                     ' 読み直したページは、メニューの番号を 1 から数え直す。前のメニューの番号を忘れてから閉じる（閉じた知らせが、新しいメニューの番号と
                     ' ぶつからないように。M4-239）
                     _shownMenuId = 0
                     If EditMenu.Visible Then EditMenu.Close(ToolStripDropDownCloseReason.AppClicked)
                     If _edit IsNot Nothing Then
                         _pageEditKind = PageEditStateKind.None
                         _editingRun = -1
                         _insertRequest = Nothing
                         _markdownRequest = Nothing
                         _diagramRequest = Nothing
                         _sourceRequest = Nothing
                         RenderEdit()
                     Else
                         ReloadDocument()
                     End If
                 End Sub)
    End Sub

    ' ---- ページからのメッセージ ----

    ''' <summary>ランの今の文字（打つたびに）。書き戻し、書けない文字ならランを戻してわけを出す（02 §7.7）。</summary>
    Private Sub OnEditRun(run As PageEditRun)
        Dim session As EditSession = _edit
        If session Is Nothing OrElse IsDisposed Then Return
        Dim writing As Long = Stopwatch.GetTimestamp()
        Dim result As RunEditResult = session.ApplyRunText(run.Token, run.Run, run.Text, run.Group)
        ' 1 打の書き戻しの時間（01 §7.1。Debug の記録）
        If AppServices.Log.MinimumLevel <= LogLevel.Debug Then
            AppServices.Log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture, "ビューワ: 打った文字を書き戻した（{0:0.00} ms。ソース {1} 文字。{2}）",
                                                                RenderTiming.Since(writing), session.Text.Length, result.Outcome))
        End If
        Select Case result.Outcome
            Case RunEditOutcome.Applied
                ' ページ内検索の本文の文字は、次に照合するときに頼み直す
                _find = Nothing
                _typedInRun = True
                UpdateEditUi()
            Case RunEditOutcome.Rejected
                _page.SendEdit(PageEditMessages.EditRevert(run.Token, run.Run, result.Text))
                MessageLabel.PlainText = result.Refusal
        End Select
    End Sub

    ''' <summary>
    ''' ページで直しているものが替わった。文字の編集を終えたら、空になったランの記号を消すか、変換し直して確かめる（02 §7.7）。ソースの編集の入力欄を
    ''' 閉じたら、見送った自動リロードを比べ直す。
    ''' </summary>
    Private Sub OnEditState(state As PageEditState)
        Dim session As EditSession = _edit
        If session Is Nothing OrElse IsDisposed OrElse Not String.Equals(state.Token, _editToken, StringComparison.Ordinal) Then Return
        Dim previous As PageEditStateKind = _pageEditKind
        _pageEditKind = state.Kind
        _editingRun = If(state.Kind = PageEditStateKind.Run, state.Run, -1)
        If state.Kind <> PageEditStateKind.None Then Return
        ' 入力欄を閉じた（確定は editinsertcommit が先に届いている。入力欄を出すときにランから外れた知らせは、source より先に届くので、ここでは
        ' 消さない。M4-125）
        If previous = PageEditStateKind.Source Then
            _insertRequest = Nothing
            _markdownRequest = Nothing
            _diagramRequest = Nothing
            _sourceRequest = Nothing
        End If
        If state.Run >= 0 Then
            If session.FinishRun(state.Token, state.Run) Then
                ' 強調・リンク・コードの中の文字をすべて消したので、記号も消した
                RenderEdit()
                UpdateEditUi()
            ElseIf session.NeedsCheck Then
                CheckEdits()
            End If
            If _typedInRun Then
                _typedInRun = False
                If FindStrip.Visible AndAlso FindBox.Text.Trim().Length > 0 Then RefreshFind(True)
                If _bodyTerms IsNot Nothing Then RefreshBodyHighlight(scroll:=False)
            End If
        End If
        If previous = PageEditStateKind.Source AndAlso _reloadSkipped Then
            _reloadSkipped = False
            ReloadWhileEditing()
        End If
    End Sub

    ''' <summary>
    ''' 書き戻したソースを変換し直して（UI スレッドの外で）、表示と同じ形かを確かめる（02 §7.7）。違えば描き直す（書式が変わったら知らせる。見出しの文字を
    ''' 変えただけなら黙って描き直す）。確かめる間に打ったら、文字の編集を終えたときに、もう一度確かめる。
    ''' </summary>
    Private Async Sub CheckEdits()
        Dim session As EditSession = _edit
        If session Is Nothing OrElse _checkingSession Is session Then Return
        Dim outcome As CheckOutcome? = Await StartCheck(session)
        If outcome.HasValue AndAlso outcome.Value = CheckOutcome.Stale AndAlso Not IsDisposed AndAlso _edit Is session AndAlso session.NeedsCheck AndAlso
            _pageEditKind <> PageEditStateKind.Run Then CheckEdits()
    End Sub

    ''' <summary>確かめを始める（動いていれば、その確かめ）。操作の前の確かめも、これを待つ（M4-124）。</summary>
    Private Function StartCheck(session As EditSession) As Task(Of CheckOutcome?)
        If _checkTask IsNot Nothing AndAlso Not _checkTask.IsCompleted AndAlso _checkingSession Is session Then Return _checkTask
        _checkTask = CheckOnceAsync(session)
        Return _checkTask
    End Function

    ''' <summary>
    ''' 確かめを 1 回する。違えば描き直す（書式が変わったら知らせる。操作の前の確かめを待っているなら、操作をやめた知らせにする）。結果を返す（確かめられ
    ''' なかったら Nothing。例外は記録して外へ出さない）。
    ''' </summary>
    Private Async Function CheckOnceAsync(session As EditSession) As Task(Of CheckOutcome?)
        Dim request As CheckRequest = session.BeginCheck()
        If request Is Nothing Then Return Nothing
        Dim before As EditMap = session.Map
        _checkingSession = session
        Try
            Dim map As EditMap = Nothing
            Try
                map = Await Task.Run(Function() EditRendering.Check(request.Text, request.Token))
            Catch ex As DocumentTooComplexException
                ' 描き直しで知らせる
            End Try
            If IsDisposed OrElse _edit IsNot session Then Return Nothing
            Dim outcome As CheckOutcome = session.CompleteCheck(request, map)
            If outcome = CheckOutcome.Different Then
                Dim formatChanged As Boolean = map Is Nothing OrElse Not before.SameRuns(map)
                If formatChanged Then AppServices.Log.Write(LogLevel.Debug, "ビューワ: 打った文字で書式が変わったので描き直す")
                RenderEdit(notice:=If(_operationWaiting > 0, OperationRedrawnText, If(formatChanged, "打った文字で書式が変わりました（Ctrl+Z で戻せます）", Nothing)))
            End If
            Return outcome
        Catch ex As Exception
            ' 想定外（記録する。呼び出し側へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 打った文字を確かめられなかった", ex)
            Return Nothing
        Finally
            If _checkingSession Is session Then _checkingSession = Nothing
        End Try
    End Function

    ''' <summary>
    ''' 操作の前の確かめ（メニューの項目を選んだとき・入力欄を出す前。02 §7.7 の右クリックメニュー、04 §7.4、07 §1 の 371。M4-124）。同期の後に、直していた
    ''' ランの編集を終え、打った文字の確かめを待つ。描き直すことになったら（空になったランの記号を消した・確かめで形が違った）、操作はせずに描き直してわけを
    ''' 出し、False。メニューを出した後に描き直していても False（わけを出す）。True なら、今のソースから作った対応（同じ目印）で操作できる。
    ''' </summary>
    Private Async Function PrepareOperationAsync(session As EditSession, token As String) As Task(Of Boolean)
        Await SyncPageAsync()
        If IsDisposed OrElse _edit IsNot session Then Return False
        If session.Map Is Nothing OrElse Not String.Equals(session.Map.Token, token, StringComparison.Ordinal) Then
            ' 描き直しを待っている（対応を外した）なら、描き直しの知らせを出すので、ここでは出さない
            If session.Map IsNot Nothing Then MessageLabel.PlainText = StaleMenuText
            Return False
        End If
        If _editingRun >= 0 Then
            ' ページはまだランを直している状態のまま。後で届く editstate の none が FinishRun をもう一度呼んでも、記号を消さなければ同じく何もしない
            ' （消したら描き直して目印が替わるので、その知らせは捨てる）
            Dim run As Integer = _editingRun
            _editingRun = -1
            If session.FinishRun(token, run) Then
                ' 強調・リンク・コードの中の文字をすべて消したので、記号も消した
                RenderEdit(notice:=OperationRedrawnText)
                UpdateEditUi()
                Return False
            End If
        End If
        _operationWaiting += 1
        Try
            ' 確かめの間に打った分は、終えてからもう一度確かめる（ページとは同期したので、ふつうは 1 回で済む）
            For attempt As Integer = 1 To 3
                If _checkingSession IsNot session AndAlso Not session.NeedsCheck Then Exit For
                Await StartCheck(session)
                If IsDisposed OrElse _edit IsNot session Then Return False
            Next
        Finally
            _operationWaiting -= 1
        End Try
        ' 確かめで形が違った（対応を外して描き直している）・確かめが終わらない
        If session.Map Is Nothing OrElse Not String.Equals(session.Map.Token, token, StringComparison.Ordinal) Then Return False
        If _checkingSession Is session OrElse session.NeedsCheck Then
            MessageLabel.PlainText = "打った文字を確かめ終えられなかったので、操作をやめました（もう一度操作してください）"
            Return False
        End If
        Return True
    End Function

    ''' <summary>ソースの編集の入力欄で確定した（置き換えて描き直す。空なら削除。変わらなければ何もしない）。</summary>
    Private Sub OnEditSourceCommitted(source As PageEditSource)
        Dim session As EditSession = _edit
        If session Is Nothing OrElse IsDisposed OrElse Not String.Equals(source.Token, _editToken, StringComparison.Ordinal) Then Return
        If source.Insert Then
            ' Markdown を追加（02 §7.7。M4-127）。頼んだ足す所のものだけを受け、書いたとおりに足して描き直す（空なら何もしない）
            Dim request As MarkdownInsertRequest = _markdownRequest
            If request Is Nothing OrElse Not request.Matches(source) Then Return
            _markdownRequest = Nothing
            ' 描き直しの時間の始点（確定を受けた時点。01 §7.1）
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim previous As String = session.Text
            Dim attempt As EditAttempt = session.InsertMarkdown(source.Token, source.Block, source.Below, source.Text)
            If attempt.Edit IsNot Nothing Then
                AfterChange(previous, started)
            ElseIf attempt.Refusal IsNot Nothing Then
                MessageLabel.PlainText = attempt.Refusal
            End If
            Return
        End If
        ' 頼んだ入力欄のものだけを受ける（目印・ブロックが合わないものは、古いか信頼できない）
        Dim sourceRequest As SourceEditRequest = _sourceRequest
        If sourceRequest Is Nothing OrElse Not sourceRequest.Matches(source) Then
            MessageLabel.PlainText = StaleMenuText
            Return
        End If
        _sourceRequest = Nothing
        Dim before As String = session.Text
        If session.ReplaceBlockSource(source.Token, source.Block, source.Text) Then AfterChange(before)
    End Sub

    ''' <summary>
    ''' 足す入力欄で確定した（02 §7.7 の「段落・行・項目を足す」。M4-125）。頼んだ入力欄のもの（番号・種類・ブロック）だけを受け、打った分をまとめて
    ''' 1 回の変更として足して描き直す。足せなければわけを出す（打った文字がすべて空なら何もしない）。
    ''' </summary>
    Private Sub OnEditInsertCommitted(commit As PageEditInsertCommit)
        Dim session As EditSession = _edit
        Dim request As PageEditInsert = _insertRequest
        If session Is Nothing OrElse IsDisposed OrElse request Is Nothing OrElse Not request.Matches(commit) Then Return
        _insertRequest = Nothing
        ' 描き直しの時間の始点（確定を受けた時点。01 §7.1）
        Dim started As Long = Stopwatch.GetTimestamp()
        Dim before As String = session.Text
        Dim attempt As EditAttempt
        Select Case request.Kind
            Case PageInsertKind.Item
                attempt = session.InsertListItems(request.Token, request.Block, request.Below, commit.Texts)
            Case PageInsertKind.Line
                attempt = session.InsertParagraphLines(request.Token, request.Block, request.Line, request.Below, commit.Texts)
            Case PageInsertKind.Row
                attempt = session.InsertTableRows(request.Token, request.Block, request.Row, request.Below, commit.Rows)
            Case Else
                attempt = session.InsertParagraphs(request.Token, request.Block, request.Below, commit.Texts)
        End Select
        If attempt.Edit IsNot Nothing Then
            AfterChange(before, started)
        ElseIf attempt.Refusal IsNot Nothing Then
            MessageLabel.PlainText = attempt.Refusal
        End If
    End Sub

    ''' <summary>足す入力欄の上限を超える分を、ページが止めた（02 §7.7）。</summary>
    Private Sub OnEditInsertLimited()
        If _edit Is Nothing OrElse _insertRequest Is Nothing OrElse IsDisposed Then Return
        MessageLabel.PlainText = "足す入力欄に打てるのは、1 つの入力欄に 1MB まで、入力欄は 1,000 まで（合わせて 10MB まで）です"
    End Sub

    ''' <summary>1 か所に打てる文字数の上限に達して、ページが打つのを止めた（02 §7.7。M4-367）。</summary>
    Private Sub OnEditRunLimited()
        If _edit Is Nothing OrElse IsDisposed Then Return
        MessageLabel.Text = "1 か所に打てる文字数の上限（" & EditSession.MaxRunText.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) & " 文字）に達しました"
    End Sub

    ''' <summary>
    ''' 図の編集で確定した（02 §7.7 の「図を編集する」。M4-128）。頼んだ図のもの（目印・ブロック）だけを受け、中身の行を置き換えて描き直す（空なら図を
    ''' 削除する。変わらなければ何もしない）。
    ''' </summary>
    Private Sub OnEditDiagramCommitted(diagram As PageEditDiagram)
        Dim session As EditSession = _edit
        Dim request As DiagramEditRequest = _diagramRequest
        If session Is Nothing OrElse IsDisposed OrElse request Is Nothing OrElse Not request.Matches(diagram) Then Return
        _diagramRequest = Nothing
        ' 描き直しの時間の始点（確定を受けた時点。01 §7.1）
        Dim started As Long = Stopwatch.GetTimestamp()
        Dim before As String = session.Text
        If session.ReplaceDiagramSource(diagram.Token, diagram.Block, diagram.Text) Then AfterChange(before, started)
    End Sub

    ''' <summary>図をダブルクリックした（入力欄を出している間は受けない。ページは入力欄へ戻している。M4-128）。</summary>
    Private Sub OnEditDiagramOpened(opened As PageEditDiagram)
        If _edit Is Nothing OrElse IsDisposed OrElse Not String.Equals(opened.Token, _editToken, StringComparison.Ordinal) Then Return
        If _pageEditKind = PageEditStateKind.Source Then Return
        OpenDiagramEditor(opened.Token, opened.Block)
    End Sub

    ''' <summary>ページが同期の返事をした。</summary>
    Private Sub OnEditSynced(id As Integer)
        ' ページからのメッセージは順に届くので、その番号までの同期は、すべて送り切っている
        For Each done As Integer In _syncWaiters.Keys.Where(Function(key) key <= id).ToList()
            _syncWaiters(done).TrySetResult(True)
            _syncWaiters.Remove(done)
        Next
    End Sub

    ''' <summary>待っている同期を、すべて返事なしで解く（編集をやめた）。</summary>
    Private Sub ReleaseSyncWaiters()
        For Each waiter As TaskCompletionSource(Of Boolean) In _syncWaiters.Values
            waiter.TrySetResult(False)
        Next
        _syncWaiters.Clear()
    End Sub

    ''' <summary>直せない所をダブルクリックした。</summary>
    Private Sub OnEditDenied()
        If _edit Is Nothing OrElse IsDisposed Then Return
        MessageLabel.PlainText = "ここはその場では直せません（右クリックの「ソースを編集」で直せます）"
    End Sub

    ''' <summary>
    ''' ページに、打った分を送り切ってもらう（ソースの編集の入力欄を出していれば確定してもらう。04 §7.4）。保存・閲覧モードに戻る・別の文書へ移る・メニューの
    ''' 操作・元に戻す・やり直すの前に待つ。ページの準備ができていない・2 秒で返らないときは、持っている中身で進む。
    ''' </summary>
    Private Async Function SyncPageAsync() As Task
        If _edit Is Nothing OrElse _page Is Nothing OrElse Not _viewerReady Then Return
        _syncId = If(_syncId >= Integer.MaxValue, 1, _syncId + 1)
        Dim id As Integer = _syncId
        ' 番号が一回りしたら、前の待ちは返事で解けないので解いておく（2 秒の待ちより前のもの）
        If id = 1 Then ReleaseSyncWaiters()
        Dim waiter As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        _syncWaiters(id) = waiter
        If Not _page.SendEdit(PageEditMessages.EditSync(id)) Then
            _syncWaiters.Remove(id)
            Return
        End If
        Dim finished As Task = Await Task.WhenAny(waiter.Task, Task.Delay(SyncTimeoutMilliseconds))
        If finished IsNot waiter.Task Then AppServices.Log.Write(LogLevel.Info, "ビューワ: ページとの同期が時間内に返らなかった（持っている中身で続ける）")
        _syncWaiters.Remove(id)
    End Function

    ''' <summary>
    ''' ソースを置き換えた（ブロックの操作・元に戻す・やり直す）。行のずれを添えて描き直す。前の操作の知らせ（断ったわけなど）は消す（保存の途中の
    ''' 知らせは残す。07 §1 の 373）。
    ''' </summary>
    Private Sub AfterChange(before As String, Optional started As Long = 0)
        Dim change As TextEdit = _edit.LastChange
        _find = Nothing
        If Not MessageLabel.IsOwnedBy(StatusNoticeOwner.Saving) Then MessageLabel.PlainText = ""
        RenderEdit(shift:=If(change Is Nothing, Nothing, LineShift.For(before, change)), started:=started)
        UpdateEditUi()
    End Sub

    ' ---- 元に戻す・やり直す ----

    ''' <summary>本文の WebView2 から来たキーの、編集モードの動作（Ctrl+Z・Ctrl+Y・Ctrl+Shift+Z。入力欄を出している間は、入力欄の元に戻す）。</summary>
    Private Function EditKeyAction(keyData As Keys) As MethodInvoker
        If _edit Is Nothing OrElse _pageEditKind = PageEditStateKind.Source Then Return Nothing
        Select Case keyData
            Case Keys.Control Or Keys.Z
                Return AddressOf UndoEdit
            Case Keys.Control Or Keys.Y, Keys.Control Or Keys.Shift Or Keys.Z
                Return AddressOf RedoEdit
        End Select
        Return Nothing
    End Function

    Private Sub UndoEdit()
        ApplyHistory(undo:=True)
    End Sub

    Private Sub RedoEdit()
        ApplyHistory(undo:=False)
    End Sub

    ''' <summary>元に戻す・やり直す（打った分を受け取ってから。戻す所の中身が履歴と合わなければ、履歴を捨てて知らせる。02 §7.7）。</summary>
    Private Async Sub ApplyHistory(undo As Boolean)
        Try
            Dim session As EditSession = _edit
            If session Is Nothing Then Return
            Await SyncPageAsync()
            If IsDisposed OrElse _edit IsNot session Then Return
            Dim before As String = session.Text
            Select Case If(undo, session.Undo(), session.Redo())
                Case HistoryOutcome.Applied
                    AfterChange(before)
                Case HistoryOutcome.Mismatch
                    AppServices.Log.Write(LogLevel.Warning, "ビューワ: 元に戻す履歴が今の中身と合わないので、履歴を捨てた")
                    MessageLabel.PlainText = "元に戻す履歴が今の中身と合わないので、履歴を捨てました（変更はそのままです）"
                    UpdateEditUi()
            End Select
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 元に戻す・やり直すに失敗した", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "元に戻せませんでした（ログを確認してください）"
        End Try
    End Sub

    ' ---- 右クリックメニュー（02 §7.7 の表、03 §2.3。M4-56） ----

    ''' <summary>本文の右クリック・Shift+F10（WebView2 のイベントの中ではメニューを出さず、後に回す）。</summary>
    Private Sub EditMenuLater(menu As PageEditMenu)
        PostToUi(Sub() ShowEditMenu(menu))
    End Sub

    ''' <summary>対象のブロック・表に合わせて項目を選び、右クリックした所（キーで出したときは、ページが決めた所）にメニューを出す。</summary>
    Private Sub ShowEditMenu(menu As PageEditMenu)
        Dim session As EditSession = _edit
        If session Is Nothing OrElse IsDisposed OrElse Not String.Equals(menu.Token, _editToken, StringComparison.Ordinal) Then
            ' ページが付けた行の強調を消し、メニューを出している間を終えさせる
            EndPageEditMenu(menu.Id)
            Return
        End If
        Dim map As EditMap = session.Map
        Dim block As EditBlock = Nothing
        If map IsNot Nothing AndAlso menu.Block >= 0 AndAlso menu.Block < map.Blocks.Count Then block = map.Blocks(menu.Block)
        Dim table As EditBlock = Nothing
        If map IsNot Nothing AndAlso menu.Table >= 0 AndAlso menu.Table < map.Blocks.Count Then table = map.Blocks(menu.Table)
        Dim inTable As Boolean = table IsNot Nothing AndAlso table.Kind = EditBlockKind.Table AndAlso table.Table IsNot Nothing
        ' 段落の中の行（ページが data-break の目印から求めたもの。M4-124）
        Dim paragraph As EditParagraph = Nothing
        If map IsNot Nothing AndAlso menu.Paragraph >= 0 AndAlso menu.Paragraph < map.Blocks.Count Then paragraph = map.Blocks(menu.Paragraph).Paragraph
        If paragraph IsNot Nothing AndAlso menu.Line >= paragraph.LineCount Then paragraph = Nothing
        ' 前のメニューがまだ出ていれば、先に閉じる（閉じた知らせを、前のメニューの番号で送るように。ページは今の番号の知らせだけを受ける）
        If EditMenu.Visible Then EditMenu.Close(ToolStripDropDownCloseReason.AppClicked)
        _menuTarget = menu
        _shownMenuId = menu.Id
        EditUndoItem.Enabled = session.CanUndo
        EditRedoItem.Enabled = session.CanRedo
        ' 図を編集（図のとき。M4-128）
        EditDiagramItem.Visible = block IsNot Nothing AndAlso block.Kind = EditBlockKind.Diagram
        EditSourceItem.Visible = block IsNot Nothing
        EditDeleteItem.Visible = block IsNot Nothing
        If block IsNot Nothing Then EditDeleteItem.Text = map.Blocks(block.DeleteTarget).Name & "を削除(&D)"
        ' 行の削除は本文の行だけ（見出しの行〔0〕では出さない）
        EditDeleteRowItem.Visible = inTable AndAlso menu.Row >= 1
        ' 段落の中の行の削除は 2 行以上の段落だけ（1 行の段落は「段落を削除」と同じ。02 §7.7）
        EditDeleteLineItem.Visible = Not inTable AndAlso paragraph IsNot Nothing AndAlso paragraph.LineCount >= 2
        ' リンク（ランの上で出す。リンクの中でない行の中のコードでは出さない。リンクの文字の上では「リンクを編集...」にして「リンクを外す」も出す。M4-231）
        Dim selection As PageEditSelection = menu.Selection
        Dim run As EditRun = If(map IsNot Nothing AndAlso selection.Run >= 0 AndAlso selection.Run < map.Runs.Count, map.Runs(selection.Run), Nothing)
        Dim inLink As Boolean = run IsNot Nothing AndAlso run.Link IsNot Nothing
        EditLinkItem.Visible = run IsNot Nothing AndAlso (inLink OrElse run.Kind <> EditRunKind.Code)
        EditLinkItem.Text = If(inLink, EditLinkText, SetLinkText)
        EditUnlinkItem.Visible = inLink
        ' 足す項目（02 §7.7 の表、03 §2.3。M4-125）。段落は文書の直下のブロックの上・下に（入れ物なら名前に種類を付ける）、対象がなければ最後に
        Dim insert As InsertMenu = If(map Is Nothing, Nothing, InsertMenu.For(map, If(block Is Nothing, -1, block.Index)))
        ' Markdown を追加は、段落を追加と同じ所・同じ名前（M4-127）
        Dim around As Boolean = insert IsNot Nothing AndAlso (insert.Above OrElse insert.Below)
        Dim atEnd As Boolean = insert IsNot Nothing AndAlso insert.AtEnd
        EditAddParagraphItem.Visible = around
        EditAddParagraphEndItem.Visible = atEnd
        EditAddMarkdownItem.Visible = around
        EditAddMarkdownEndItem.Visible = atEnd
        If insert IsNot Nothing Then
            EditAddParagraphAboveItem.Visible = insert.Above
            EditAddParagraphAboveItem.Text = insert.AboveText & "(&A)"
            EditAddParagraphBelowItem.Visible = insert.Below
            EditAddParagraphBelowItem.Text = insert.BelowText & "(&B)"
            EditAddMarkdownAboveItem.Visible = insert.Above
            EditAddMarkdownAboveItem.Text = insert.AboveText & "(&A)"
            EditAddMarkdownBelowItem.Visible = insert.Below
            EditAddMarkdownBelowItem.Text = insert.BelowText & "(&B)"
        End If
        EditAddItemItem.Visible = insert IsNot Nothing AndAlso insert.Item >= 0
        ' 段落の中の行（見出し・表のセルの中では出さない）
        EditAddLineItem.Visible = Not inTable AndAlso paragraph IsNot Nothing
        ' 表の行（見出しの行では「下に」だけ。M4-126）
        EditAddRowItem.Visible = inTable AndAlso menu.Row >= 0
        EditAddRowAboveItem.Visible = menu.Row >= 1
        EditAlignItem.Visible = inTable AndAlso menu.Column >= 0
        ' 列を折り返さない（見出しのセルに印があれば、印を付けて出す。M4-227）
        EditNoWrapItem.Visible = inTable AndAlso menu.Column >= 0
        EditNoWrapItem.Checked = EditNoWrapItem.Visible AndAlso TableAlignment.NoWrapColumns(table).Contains(menu.Column)
        EditNumericItem.Visible = inTable
        EditSaveItem.Enabled = session.IsDirty AndAlso _saveTask Is Nothing
        ArrangeEditMenuSeparators()
        ' マウスならカーソルの位置に、キーならページが送った位置（本文の WebView2 の中の物理的な px）に出す（04 §7.4）
        If menu.Keyboard Then
            Dim x As Integer = CInt(Math.Max(0, Math.Min(menu.X, ViewerView.ClientSize.Width)))
            Dim y As Integer = CInt(Math.Max(0, Math.Min(menu.Y, ViewerView.ClientSize.Height)))
            EditMenu.Show(ViewerView, New Point(x, y))
        Else
            EditMenu.Show(Cursor.Position)
        End If
    End Sub

    ' ---- 右クリックメニューを閉じる・キーで選ぶ（02 §7.7、04 §7.4。M4-239） ----
    ' メニュー（ContextMenuStrip）は、外のクリックを UI スレッドのマウスのフックで、キーを UI スレッドのメッセージで受けるので、本文の WebView2（別のプロセスの
    ' 窓）のクリックでは閉じず、キーで選べない。そこで、ページが知らせたクリック・キーで閉じ、メニューのキーはメニューの窓へ送る（メッセージのフィルターが、
    ' 開いているサブメニューへ回す）。

    ''' <summary>出しているメニューが、ページの番号 id のものか。</summary>
    Private Function ShowingEditMenu(id As Integer) As Boolean
        Return Not IsDisposed AndAlso EditMenu.Visible AndAlso _shownMenuId = id
    End Function

    ''' <summary>ページに、番号 id のメニューを閉じたことを知らせる（今のメニューなら、ページが行の強調を消し、メニューを出している間を終える）。</summary>
    Private Sub EndPageEditMenu(id As Integer)
        If _page IsNot Nothing AndAlso Not IsDisposed Then _page.SendEdit(PageEditMessages.EditMenuClose(id))
    End Sub

    ''' <summary>
    ''' 本文のクリック・ホイール・メニューのキーでないキー（ページが知らせる）。右クリックの知らせと順をそろえて後に回し、番号の合うメニューを出していれば
    ''' 閉じる。出していなければ（閉じた後に届いた）、ページに閉じたことを知らせ直す（ページがメニューを出していると思ったままにならないように）。
    ''' </summary>
    Private Sub EditMenuDismissLater(id As Integer)
        PostToUi(Sub()
                     If ShowingEditMenu(id) Then
                         EditMenu.Close(ToolStripDropDownCloseReason.AppClicked)
                     Else
                         EndPageEditMenu(id)
                     End If
                 End Sub)
    End Sub

    ''' <summary>本文のメニューのキー（ページが知らせる）。右クリックの知らせと順をそろえて後に回し、番号の合うメニューを出していれば、メニューの窓へ送る。</summary>
    Private Sub EditMenuKeyLater(key As PageEditMenuKey)
        PostToUi(Sub()
                     If ShowingEditMenu(key.Id) Then
                         EditingNativeMethods.PostKey(EditMenu, CType(key.Key, Keys))
                     Else
                         EndPageEditMenu(key.Id)
                     End If
                 End Sub)
    End Sub

    ''' <summary>
    ''' 本文の WebView2 がホストへ回したキー（矢印・Esc・Ctrl の付くキーなど。ページより先に来る）。メニューを出している間は、メニューのキー（修飾キーなし）を
    ''' メニューの窓へ送って True（ページへ渡さない）。ほかのキーはメニューを閉じて（後に回す）False（ふだんどおりに扱う）。Shift・Ctrl・Alt・Windows の
    ''' キーだけでは閉じない。
    ''' </summary>
    Private Function EditMenuKeyDown(e As KeyEventArgs) As Boolean
        If Not EditMenu.Visible Then Return False
        Select Case e.KeyCode
            Case Keys.ShiftKey, Keys.ControlKey, Keys.Menu, Keys.LWin, Keys.RWin
                Return False
        End Select
        If e.Modifiers = Keys.None AndAlso PageEditMessages.IsMenuKey(CInt(e.KeyCode)) Then
            e.Handled = True
            EditingNativeMethods.PostKey(EditMenu, e.KeyCode)
            Return True
        End If
        PostToUi(Sub() If Not IsDisposed AndAlso EditMenu.Visible Then EditMenu.Close(ToolStripDropDownCloseReason.Keyboard))
        Return False
    End Function

    ''' <summary>区切り線は、前と後ろの群に出す項目があるときだけ出す（出す項目のない群は、区切り線も出さない。03 §2.3）。</summary>
    Private Sub ArrangeEditMenuSeparators()
        Dim pending As ToolStripSeparator = Nothing
        Dim seen As Boolean = False
        For Each item As ToolStripItem In EditMenu.Items
            Dim separator As ToolStripSeparator = TryCast(item, ToolStripSeparator)
            If separator IsNot Nothing Then
                ' 出していない間は Visible が False を返すので、出すかどうかは Available で見る
                separator.Available = False
                If seen Then pending = separator
            ElseIf item.Available Then
                If pending IsNot Nothing Then
                    pending.Available = True
                    pending = Nothing
                End If
                seen = True
            End If
        Next
    End Sub

    Private Sub EditUndoItem_Click(sender As Object, e As EventArgs) Handles EditUndoItem.Click
        UndoEdit()
    End Sub

    Private Sub EditRedoItem_Click(sender As Object, e As EventArgs) Handles EditRedoItem.Click
        RedoEdit()
    End Sub

    Private Sub EditSourceItem_Click(sender As Object, e As EventArgs) Handles EditSourceItem.Click
        OpenSourceEditor(_menuTarget)
    End Sub

    Private Sub EditDiagramItem_Click(sender As Object, e As EventArgs) Handles EditDiagramItem.Click
        If _menuTarget IsNot Nothing Then OpenDiagramEditor(_menuTarget.Token, _menuTarget.Block)
    End Sub

    Private Sub EditDeleteItem_Click(sender As Object, e As EventArgs) Handles EditDeleteItem.Click
        RunBlockOperation(_menuTarget, Function(session, target) session.DeleteBlock(target.Token, target.Block), Nothing)
    End Sub

    Private Sub EditDeleteRowItem_Click(sender As Object, e As EventArgs) Handles EditDeleteRowItem.Click
        RunBlockOperation(_menuTarget, Function(session, target) session.DeleteTableRow(target.Token, target.Table, target.Row - 1), Nothing)
    End Sub

    Private Sub EditDeleteLineItem_Click(sender As Object, e As EventArgs) Handles EditDeleteLineItem.Click
        RunAttemptOperation(_menuTarget, Function(session, target) session.DeleteParagraphLine(target.Token, target.Paragraph, target.Line))
    End Sub

    ' ---- リンク（02 §7.7 の「リンクを設定する」、03 §2.3。M4-231） ----

    Private Sub EditLinkItem_Click(sender As Object, e As EventArgs) Handles EditLinkItem.Click
        If _menuTarget IsNot Nothing Then StartLink(_menuTarget.Token, _menuTarget.Selection)
    End Sub

    Private Sub EditUnlinkItem_Click(sender As Object, e As EventArgs) Handles EditUnlinkItem.Click
        RunAttemptOperation(_menuTarget, Function(session, target) session.RemoveLink(target.Token, target.Selection.Run))
    End Sub

    ''' <summary>本文の Ctrl+K（WebView2 のイベントの中ではダイアログを出さず、後に回す）。</summary>
    Private Sub EditLinkLater(link As PageEditLink)
        PostToUi(Sub() StartLink(link.Token, link.Selection))
    End Sub

    ''' <summary>
    ''' リンクを設定する（右クリックの「リンクを設定...」「リンクを編集...」と Ctrl+K）。打った分の確かめを済ませてから、今の対応でランを確かめ（出さない
    ''' ときは、わけをステータスバーに出す）、リンク先のダイアログを出す。OK なら、ダイアログを出している間に描き直していなければ、リンクを付ける・替える・外す。
    ''' </summary>
    Private Async Sub StartLink(token As String, selection As PageEditSelection)
        Try
            Dim session As EditSession = _edit
            If session Is Nothing OrElse selection Is Nothing OrElse IsDisposed OrElse Not String.Equals(token, _editToken, StringComparison.Ordinal) Then Return
            ' 入力欄（ソースの編集・図の編集・足す入力欄）を出している間は、ページが Ctrl+K を送らない。メニューからも、入力欄の確定を待たずには出さない
            If _pageEditKind = PageEditStateKind.Source Then Return
            If Not Await PrepareOperationAsync(session, token) Then Return
            Dim target As EditLinkTarget = session.LinkTargetOf(token, selection.Run, selection.Start, selection.End, selection.Selecting)
            If target Is Nothing Then
                MessageLabel.PlainText = StaleMenuText
                Return
            End If
            If target.Refusal IsNot Nothing Then
                MessageLabel.PlainText = target.Refusal
                Return
            End If
            Dim url As String
            Using dialog As New LinkForm()
                dialog.Prepare(target.Editing, target.Text, If(target.Editing, target.Url, ClipboardUrl()))
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                url = dialog.Url
            End Using
            If IsDisposed OrElse _edit IsNot session Then Return
            ' ダイアログを出している間に描き直した（自動リロードなど）なら何もしない
            If session.Map Is Nothing OrElse Not String.Equals(session.Map.Token, token, StringComparison.Ordinal) Then
                MessageLabel.PlainText = StaleLinkText
                Return
            End If
            ' 描き直しの時間の始点（OK を押した時点。01 §7.1）
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim before As String = session.Text
            Dim attempt As EditAttempt = session.SetLink(token, selection.Run, selection.Start, selection.End, url)
            If attempt.Edit IsNot Nothing Then
                AfterChange(before, started)
            ElseIf attempt.Refusal IsNot Nothing Then
                MessageLabel.PlainText = attempt.Refusal
            End If
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: リンクを設定できなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "リンクを設定できませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>クリップボードの文字が 1 行の URL なら、その URL（ダイアログの初めの値。02 §7.7）。なければ・読めなければ空。</summary>
    Private Shared Function ClipboardUrl() As String
        Try
            If Not Clipboard.ContainsText() Then Return ""
            Return LinkEditing.UrlFromClipboard(Clipboard.GetText())
        Catch ex As ExternalException
            ' ほかのアプリがクリップボードを開いたまま（想定内。空で出す）
            AppServices.Log.Write(LogLevel.Warning, "ビューワ: リンク先の初めの値にクリップボードを読めなかった", ex)
            Return ""
        End Try
    End Function

    Private Sub EditAddParagraphAboveItem_Click(sender As Object, e As EventArgs) Handles EditAddParagraphAboveItem.Click
        StartInsert(_menuTarget, PageInsertKind.Paragraph, below:=False)
    End Sub

    Private Sub EditAddParagraphBelowItem_Click(sender As Object, e As EventArgs) Handles EditAddParagraphBelowItem.Click
        StartInsert(_menuTarget, PageInsertKind.Paragraph, below:=True)
    End Sub

    Private Sub EditAddParagraphEndItem_Click(sender As Object, e As EventArgs) Handles EditAddParagraphEndItem.Click
        StartInsert(_menuTarget, PageInsertKind.Paragraph, below:=True, atEnd:=True)
    End Sub

    Private Sub EditAddMarkdownAboveItem_Click(sender As Object, e As EventArgs) Handles EditAddMarkdownAboveItem.Click
        StartMarkdownInsert(_menuTarget, below:=False)
    End Sub

    Private Sub EditAddMarkdownBelowItem_Click(sender As Object, e As EventArgs) Handles EditAddMarkdownBelowItem.Click
        StartMarkdownInsert(_menuTarget, below:=True)
    End Sub

    Private Sub EditAddMarkdownEndItem_Click(sender As Object, e As EventArgs) Handles EditAddMarkdownEndItem.Click
        StartMarkdownInsert(_menuTarget, below:=True, atEnd:=True)
    End Sub

    Private Sub EditAddItemAboveItem_Click(sender As Object, e As EventArgs) Handles EditAddItemAboveItem.Click
        StartInsert(_menuTarget, PageInsertKind.Item, below:=False)
    End Sub

    Private Sub EditAddItemBelowItem_Click(sender As Object, e As EventArgs) Handles EditAddItemBelowItem.Click
        StartInsert(_menuTarget, PageInsertKind.Item, below:=True)
    End Sub

    Private Sub EditAddLineAboveItem_Click(sender As Object, e As EventArgs) Handles EditAddLineAboveItem.Click
        StartInsert(_menuTarget, PageInsertKind.Line, below:=False)
    End Sub

    Private Sub EditAddLineBelowItem_Click(sender As Object, e As EventArgs) Handles EditAddLineBelowItem.Click
        StartInsert(_menuTarget, PageInsertKind.Line, below:=True)
    End Sub

    Private Sub EditAddRowAboveItem_Click(sender As Object, e As EventArgs) Handles EditAddRowAboveItem.Click
        StartInsert(_menuTarget, PageInsertKind.Row, below:=False)
    End Sub

    Private Sub EditAddRowBelowItem_Click(sender As Object, e As EventArgs) Handles EditAddRowBelowItem.Click
        StartInsert(_menuTarget, PageInsertKind.Row, below:=True)
    End Sub

    ''' <summary>
    ''' 足す入力欄を出す（02 §7.7 の「段落・行・項目を足す」。M4-125）。打った分の確かめを済ませてから、足す所を今の対応で求め、仮の文字で足せるかを
    ''' 確かめて（足せなければ、入力欄を出さずにわけを出す）、ページに入力欄を頼む。atEnd なら文書の最後に段落を足す。
    ''' </summary>
    Private Async Sub StartInsert(target As PageEditMenu, kind As PageInsertKind, below As Boolean, Optional atEnd As Boolean = False)
        Try
            Dim session As EditSession = _edit
            If session Is Nothing OrElse target Is Nothing OrElse _page Is Nothing Then Return
            If Not Await PrepareOperationAsync(session, target.Token) Then Return
            Dim map As EditMap = session.Map
            Dim places As InsertMenu = InsertMenu.For(map, If(atEnd, -1, target.Block))
            Dim probe As String() = {"x"}
            Dim request As PageEditInsert
            Dim attempt As EditAttempt
            _insertId += 1
            Select Case kind
                Case PageInsertKind.Item
                    If places.Item < 0 Then Return
                    Dim item As EditListItem = map.Blocks(places.Item).ListItem
                    request = PageEditInsert.ForItem(map.Token, _insertId, places.Item, below, item IsNot Nothing AndAlso item.Task)
                    attempt = BlockInsertion.ListItems(session.Text, map, places.Item, below, probe)
                Case PageInsertKind.Line
                    If target.Paragraph < 0 OrElse target.Line < 0 Then Return
                    request = PageEditInsert.ForLine(map.Token, _insertId, target.Paragraph, target.Line, below)
                    attempt = ParagraphLines.Insert(session.Text, map, target.Paragraph, target.Line, below, probe)
                Case PageInsertKind.Row
                    ' 表の行（DOM の行。見出しが 0）。列の数と寄せは区切りの行から（M4-126）
                    If target.Table < 0 OrElse target.Table >= map.Blocks.Count OrElse target.Row < 0 Then Return
                    Dim aligns As List(Of ColumnAlignment) = TableAlignment.Alignments(session.Text, map.Blocks(target.Table))
                    If aligns.Count = 0 OrElse aligns.Count > PageEditMessages.MaxInsertInputs Then
                        MessageLabel.PlainText = "この表には、ここから行を足せません（「ソースを編集」で足せます）"
                        Return
                    End If
                    request = PageEditInsert.ForRow(map.Token, _insertId, target.Table, target.Row, below, aligns)
                    Dim cells(aligns.Count - 1) As String
                    cells(0) = "x"
                    attempt = BlockInsertion.TableRows(session.Text, map, target.Table, target.Row, below, {cells})
                Case Else
                    If Not atEnd AndAlso places.Place < 0 Then Return
                    request = PageEditInsert.ForParagraph(map.Token, _insertId, places.Place, below)
                    attempt = BlockInsertion.Paragraphs(session.Text, map, places.Place, below, probe)
            End Select
            If attempt.Edit Is Nothing Then
                If attempt.Refusal IsNot Nothing Then MessageLabel.PlainText = attempt.Refusal
                Return
            End If
            _insertRequest = request
            _page.SendEdit(PageEditMessages.EditInsert(request))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 足す入力欄を出せなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "足す入力欄を出せませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' Markdown を追加の入力欄を出す（02 §7.7 の「段落・行・項目を足す」の Markdown。M4-127）。段落を追加と同じく、打った分の確かめを済ませてから、
    ''' 足す所を今の対応で求め、仮の文字で足せるかを確かめて（足せなければ、入力欄を出さずにわけを出す）、ページに空の入力欄を頼む。atEnd なら文書の最後に足す。
    ''' </summary>
    Private Async Sub StartMarkdownInsert(target As PageEditMenu, below As Boolean, Optional atEnd As Boolean = False)
        Try
            Dim session As EditSession = _edit
            If session Is Nothing OrElse target Is Nothing OrElse _page Is Nothing Then Return
            If Not Await PrepareOperationAsync(session, target.Token) Then Return
            Dim map As EditMap = session.Map
            Dim places As InsertMenu = InsertMenu.For(map, If(atEnd, -1, target.Block))
            If Not atEnd AndAlso places.Place < 0 Then Return
            Dim attempt As EditAttempt = BlockInsertion.Markdown(session.Text, map, places.Place, below, "x")
            If attempt.Edit Is Nothing Then
                If attempt.Refusal IsNot Nothing Then MessageLabel.PlainText = attempt.Refusal
                Return
            End If
            _markdownRequest = New MarkdownInsertRequest(map.Token, places.Place, below)
            _page.SendEdit(PageEditMessages.EditInsertSource(map.Token, places.Place, below))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: Markdown を追加の入力欄を出せなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "Markdown を追加の入力欄を出せませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' メニューを閉じた（ページが付けた行の強調を消し、メニューを出している間を終える。M4-124・M4-239。編集モードを終えた後でも知らせる〔ページが、
    ''' メニューのキーを止めたままにならないように〕）。
    ''' </summary>
    Private Sub EditMenu_Closed(sender As Object, e As ToolStripDropDownClosedEventArgs) Handles EditMenu.Closed
        If _shownMenuId > 0 Then EndPageEditMenu(_shownMenuId)
    End Sub

    Private Sub EditAlignLeftItem_Click(sender As Object, e As EventArgs) Handles EditAlignLeftItem.Click
        AlignColumn(ColumnAlignment.Left)
    End Sub

    Private Sub EditAlignCenterItem_Click(sender As Object, e As EventArgs) Handles EditAlignCenterItem.Click
        AlignColumn(ColumnAlignment.Center)
    End Sub

    Private Sub EditAlignRightItem_Click(sender As Object, e As EventArgs) Handles EditAlignRightItem.Click
        AlignColumn(ColumnAlignment.Right)
    End Sub

    Private Sub EditAlignNoneItem_Click(sender As Object, e As EventArgs) Handles EditAlignNoneItem.Click
        AlignColumn(ColumnAlignment.None)
    End Sub

    Private Sub AlignColumn(alignment As ColumnAlignment)
        RunBlockOperation(_menuTarget, Function(session, target) session.SetColumnAlignment(target.Token, target.Table, target.Column, alignment), Nothing)
    End Sub

    ''' <summary>列を折り返さない（印があれば外し、なければ付ける。02 §7.7。M4-227）。</summary>
    Private Sub EditNoWrapItem_Click(sender As Object, e As EventArgs) Handles EditNoWrapItem.Click
        Dim noWrap As Boolean = Not EditNoWrapItem.Checked
        RunAttemptOperation(_menuTarget, Function(session, target) session.SetColumnNoWrap(target.Token, target.Table, target.Column, noWrap))
    End Sub

    Private Sub EditNumericItem_Click(sender As Object, e As EventArgs) Handles EditNumericItem.Click
        RunBlockOperation(_menuTarget, Function(session, target) session.RightAlignNumericColumns(target.Token, target.Table), "この表には、数値だけの列がありません")
    End Sub

    Private Sub EditSaveItem_Click(sender As Object, e As EventArgs) Handles EditSaveItem.Click
        SaveFromCommand()
    End Sub

    Private Sub EditLeaveItem_Click(sender As Object, e As EventArgs) Handles EditLeaveItem.Click
        ToggleEditMode()
    End Sub

    ''' <summary>
    ''' メニューのブロックの操作（打った分を受け取ってから当てる）。当てたら描き直す。当てられなかったら、unchanged（なければ「描き直したので…」）を出す。
    ''' </summary>
    Private Async Sub RunBlockOperation(target As PageEditMenu, operation As Func(Of EditSession, PageEditMenu, Boolean), unchanged As String)
        Try
            Dim session As EditSession = _edit
            If session Is Nothing OrElse target Is Nothing Then Return
            ' 描き直しの時間の始点（メニューの項目を押した時点。01 §7.1）
            Dim started As Long = Stopwatch.GetTimestamp()
            If Not Await PrepareOperationAsync(session, target.Token) Then Return
            Dim before As String = session.Text
            If operation(session, target) Then
                AfterChange(before, started)
            ElseIf session.Map Is Nothing OrElse Not String.Equals(session.Map.Token, target.Token, StringComparison.Ordinal) Then
                MessageLabel.PlainText = StaleMenuText
            ElseIf unchanged IsNot Nothing Then
                MessageLabel.PlainText = unchanged
            End If
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 編集の操作に失敗した", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "操作できませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' メニューの、置き換えを作る操作（段落の中の行など。打った分を受け取り、確かめを済ませてから当てる。M4-124）。当てたら描き直し、断られたらわけを出す。
    ''' </summary>
    Private Async Sub RunAttemptOperation(target As PageEditMenu, operation As Func(Of EditSession, PageEditMenu, EditAttempt))
        Try
            Dim session As EditSession = _edit
            If session Is Nothing OrElse target Is Nothing Then Return
            ' 描き直しの時間の始点（メニューの項目を押した時点。01 §7.1）
            Dim started As Long = Stopwatch.GetTimestamp()
            If Not Await PrepareOperationAsync(session, target.Token) Then Return
            Dim before As String = session.Text
            Dim attempt As EditAttempt = operation(session, target)
            If attempt.Edit IsNot Nothing Then
                AfterChange(before, started)
            ElseIf attempt.Refusal IsNot Nothing Then
                MessageLabel.PlainText = attempt.Refusal
            Else
                MessageLabel.PlainText = StaleMenuText
            End If
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 編集の操作に失敗した", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "操作できませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>ソースを編集（対象のブロックのソースの行を、ページのその場の入力欄に出す）。</summary>
    Private Async Sub OpenSourceEditor(target As PageEditMenu)
        Try
            Dim session As EditSession = _edit
            If session Is Nothing OrElse target Is Nothing OrElse target.Block < 0 Then Return
            If Not Await PrepareOperationAsync(session, target.Token) Then Return
            If _page Is Nothing Then Return
            ' 待つ間に別の入力欄が出たなら出さない（頼んだ入力欄を上書きしない）
            If _pageEditKind = PageEditStateKind.Source Then Return
            Dim text As String = session.BlockSource(target.Token, target.Block)
            If text Is Nothing Then
                MessageLabel.PlainText = StaleMenuText
                Return
            End If
            _sourceRequest = New SourceEditRequest(target.Token, target.Block)
            _page.SendEdit(PageEditMessages.EditSource(target.Token, target.Block, text))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: ソースの編集を出せなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "ソースの編集を出せませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' 図を編集（02 §7.7 の「図を編集する」。M4-128）。打った分の確かめを済ませてから、図の中身（行頭の印を除いたもの）をページの図の編集に出す。行頭の印が
    ''' そろわない・閉じていない図は開かず、「ソースを編集」へ案内する。
    ''' </summary>
    Private Async Sub OpenDiagramEditor(token As String, block As Integer)
        Try
            Dim session As EditSession = _edit
            If session Is Nothing OrElse _page Is Nothing OrElse block < 0 Then Return
            If Not Await PrepareOperationAsync(session, token) Then Return
            ' 待つ間に別の入力欄が出た（ダブルクリックとメニューが重なった）なら出さない（頼んだ図を上書きしない。ページもその入力欄へ戻す）
            If _page Is Nothing OrElse _pageEditKind = PageEditStateKind.Source Then Return
            Dim map As EditMap = session.Map
            If block >= map.Blocks.Count OrElse map.Blocks(block).Kind <> EditBlockKind.Diagram Then Return
            Dim text As String = session.DiagramSource(map.Token, block)
            If text Is Nothing Then
                MessageLabel.PlainText = "この図は「ソースを編集」で直してください"
                Return
            End If
            _diagramRequest = New DiagramEditRequest(map.Token, block)
            _page.SendEdit(PageEditMessages.EditDiagram(map.Token, block, text))
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 図の編集を出せなかった", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "図の編集を出せませんでした（ログを確認してください）"
        End Try
    End Sub

    ' ---- 保存（02 §7.7 の「保存・元に戻す」） ----

    ''' <summary>Ctrl+S・[保存]・メニューの「保存」（保存している間は何もしない）。</summary>
    Private Async Sub SaveFromCommand()
        If _edit Is Nothing OrElse _saveTask IsNot Nothing Then Return
        Try
            Await SaveEditsAsync()
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 保存に失敗した", ex)
            If Not IsDisposed Then MessageLabel.PlainText = "保存できませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>
    ''' 保存する（未保存の変更がなければ書かない）。保存できた・変更がなかったら True。保存している間にまた呼んだら、その保存の結果を待つ。書き終えたら、保存の
    ''' 間に届いた自動リロードの知らせを比べる。
    ''' </summary>
    Private Async Function SaveEditsAsync() As Task(Of Boolean)
        If _saveTask IsNot Nothing Then Return Await _saveTask
        Dim done As New TaskCompletionSource(Of Boolean)()
        _saveTask = done.Task
        Dim saved As Boolean = False
        Try
            saved = Await WriteEditsAsync()
        Finally
            _saveTask = Nothing
            done.TrySetResult(saved)
            If Not IsDisposed Then
                UpdateEditUi()
                If _reloadAfterSave AndAlso _edit IsNot Nothing Then
                    _reloadAfterSave = False
                    ReloadWhileEditing()
                End If
            End If
        End Try
        Return saved
    End Function

    ''' <summary>
    ''' 打った分を受け取ってから、読んだときの文字コードで書く（場所ごとの関所の長い順番。UI スレッドの外で）。ほかのアプリで変わっていた・なくなっていたら
    ''' 確かめてから書き直す。書けなかったら、メッセージボックスでわけを知らせる（変更は残す）。
    ''' </summary>
    Private Async Function WriteEditsAsync() As Task(Of Boolean)
        Dim session As EditSession = _edit
        If session Is Nothing Then Return False
        UpdateEditUi()
        Await SyncPageAsync()
        If IsDisposed OrElse _edit IsNot session Then Return False
        If Not session.IsDirty Then Return True
        Dim path As String = _editPath
        Dim name As String = If(FolderPath.GetName(path), path)
        Dim point As SavePoint = session.BeginSave()
        Dim encoded As EncodedText = EditableFile.Encode(point.Text, session.Encoding)
        If encoded.Bytes Is Nothing Then
            AskAboutEdits(EditableFile.UnrepresentableText(encoded, session.Encoding), MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return False
        End If
        Dim bytes As Byte() = encoded.Bytes
        Dim force As Boolean = False
        MessageLabel.ShowOwned(SavingText, StatusNoticeOwner.Saving)
        Try
            Do
                Dim expected As Core.Editing.FileStamp = session.Stamp
                Dim forceNow As Boolean = force
                Dim reader As IFileEntryReader = New FileAttributesReader()
                Dim log As ILog = AppServices.Log
                ' 時間切れにした書き込みは止められない。後で終わったら、その結果を受けて中身の印と保存した位置を替える（B-ED-11）
                Dim late As New LateSave(point, session, bytes.LongLength, path, log, AddressOf PostLateSave)
                Dim result As GateResult(Of SaveResult) =
                    Await AppServices.PreviewReads.RunLongAsync(path, Function() WriteForLateSave(late, path, bytes, reader, expected, forceNow, log), ReadGate.LongReadTimeout)
                If IsDisposed Then Return False
                Select Case result.Outcome
                    Case GateOutcome.TimedOut
                        AppServices.Log.Write(LogLevel.Warning, "ビューワ: 時間内に保存できなかった: " & path)
                        late.Abandon()
                        ClearSavingText()
                        AskAboutEdits("時間内に保存できませんでした（ネットワークの場所が応答しないなど）。" & vbCrLf & vbCrLf &
                                      "書き込みは止められないので、後で保存が終わることがあります。変更は残しています。", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                        Return False
                    Case GateOutcome.Busy
                        ClearSavingText()
                        AskAboutEdits("確認中です（この場所への前の読み込みが、まだ終わっていません）。しばらくしてから保存してください。変更は残しています。",
                                      MessageBoxButtons.OK, MessageBoxIcon.Warning)
                        Return False
                End Select
                Dim written As SaveResult = result.Value
                Select Case written.Result.Outcome
                    Case EditableWriteOutcome.Saved
                        session.CompleteSave(point, True, written.Result.Stamp)
                        If written.LastWriteTimeUtc.HasValue Then
                            ShowStatus(ViewerStatus.For(New DecodedText(session.Encoding, Nothing).EncodingName, bytes.LongLength, written.LastWriteTimeUtc.Value))
                        End If
                        ClearReloadNotice()
                        MessageLabel.ShowOwned(SavedText, StatusNoticeOwner.Saved)
                        AppServices.Log.Write(LogLevel.Info, "ビューワ: 保存した: " & path)
                        Return True
                    Case EditableWriteOutcome.Changed
                        ClearSavingText()
                        If AskAboutEdits(name & " は、ほかのアプリで変更されています。上書きして保存しますか？", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                                         MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return False
                    Case Else
                        ClearSavingText()
                        If AskAboutEdits(name & " は削除されたか、移動されました。この場所に保存し直しますか？", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                                         MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return False
                End Select
                If IsDisposed OrElse _edit IsNot session Then Return False
                force = True
                MessageLabel.ShowOwned(SavingText, StatusNoticeOwner.Saving)
            Loop
        Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' 書けない（アクセス拒否・ほかのアプリが使用中・切断など。想定内）
            AppServices.Log.Write(LogLevel.Warning, "ビューワ: 保存できなかった: " & path & "（" & ex.GetType().Name & "）")
            If IsDisposed Then Return False
            ClearSavingText()
            AskAboutEdits("保存できませんでした。" & DocumentReader.FailureText(ex, path) & vbCrLf & vbCrLf & "変更は残しています。", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return False
        End Try
    End Function

    ''' <summary>保存の書き込み（関所の中のスレッドで動く）。結果と失敗を <see cref="LateSave"/> に伝える（時間切れの後で終わったときのため）。</summary>
    Private Shared Function WriteForLateSave(late As LateSave, path As String, bytes As Byte(), reader As IFileEntryReader, expected As Core.Editing.FileStamp,
                                             force As Boolean, log As ILog) As SaveResult
        Try
            Return late.Finish(SaveResult.Write(path, bytes, reader, expected, force, log))
        Catch ex As Exception
            late.Fail(ex)
            Throw
        End Try
    End Function

    ''' <summary>時間切れにした保存の書き込みが後で終わったので、UI スレッドで受ける（ウィンドウが閉じていれば何もしない）。</summary>
    Private Sub PostLateSave(late As LateSave)
        Try
            If IsDisposed OrElse Not IsHandleCreated Then Return
            BeginInvoke(New Action(Sub() OnLateSaveFinished(late)))
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' ウィンドウを閉じる途中（受けなくてよい）
        End Try
    End Sub

    ''' <summary>
    ''' 時間切れにした保存が、後で書き終えた。同じ編集（セッション）なら、書いた中身の印と保存した位置に替える（そのままだと中身の印が古く、次の保存や
    ''' 自動リロードで「ほかのアプリで変更されました」と出る）。書けていなければ（ほかのアプリで変更されていたなど）何もしない。
    ''' </summary>
    Private Sub OnLateSaveFinished(late As LateSave)
        If IsDisposed OrElse _edit IsNot late.Session Then Return
        Dim written As SaveResult = late.Result
        If written Is Nothing OrElse written.Result.Outcome <> EditableWriteOutcome.Saved Then
            AppServices.Log.Write(LogLevel.Warning, "ビューワ: 時間切れの後に保存の書き込みが終わったが、書けていなかった: " & _editPath)
            Return
        End If
        late.Session.CompleteSave(late.Point, True, written.Result.Stamp)
        If written.LastWriteTimeUtc.HasValue Then
            ShowStatus(ViewerStatus.For(New DecodedText(late.Session.Encoding, Nothing).EncodingName, late.Length, written.LastWriteTimeUtc.Value))
        End If
        ClearReloadNotice()
        MessageLabel.ShowOwned(SavedText, StatusNoticeOwner.Saved)
        AppServices.Log.Write(LogLevel.Info, "ビューワ: 時間切れの後に保存が終わった: " & _editPath)
        UpdateEditUi()
        ' 保存の間に見送った自動リロードは、ふつうの保存と同じく、終わってから行う
        If _reloadAfterSave AndAlso _saveTask Is Nothing Then
            _reloadAfterSave = False
            ReloadWhileEditing()
        End If
    End Sub

    ''' <summary>ステータスバーの「保存しています…」を消す（ほかの知らせなら残す）。</summary>
    Private Sub ClearSavingText()
        MessageLabel.ClearIfOwnedBy(StatusNoticeOwner.Saving)
    End Sub

    ''' <summary>ビューワを前に出してから、ビューワを持ち主にしたメッセージボックスを出す（03 §2.3）。</summary>
    Private Function AskAboutEdits(text As String, buttons As MessageBoxButtons, icon As MessageBoxIcon,
                                   Optional defaultButton As MessageBoxDefaultButton = MessageBoxDefaultButton.Button1) As DialogResult
        If WindowState = FormWindowState.Minimized Then WindowState = FormWindowState.Normal
        Activate()
        Return MessageBox.Show(Me, text, "MarkdownExplorer", buttons, icon, defaultButton)
    End Function

    ' ---- 未保存の変更の確かめ ----

    ''' <summary>
    ''' 未保存の変更があれば保存するかを確かめ（保存している間は書き終えるまで待つ）、続けてよければ True（保存した・保存しないを選んだ・変更がない）。
    ''' </summary>
    Private Async Function ConfirmLeaveAsync() As Task(Of Boolean)
        If _edit Is Nothing Then Return True
        If _saveTask IsNot Nothing AndAlso Not Await _saveTask Then Return False
        Await SyncPageAsync()
        If IsDisposed Then Return False
        ' 待つ間に、自動リロードで編集を読み直した・編集をやめたこともあるので、今の編集で確かめる
        Dim session As EditSession = _edit
        If session Is Nothing OrElse Not session.IsDirty Then Return True
        Dim name As String = If(FolderPath.GetName(_editPath), _editPath)
        Select Case AskAboutEdits(name & " の変更を保存しますか？" & vbCrLf & vbCrLf & "「いいえ」を選ぶと、変更を捨てます。", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning)
            Case DialogResult.Yes
                Return Await SaveEditsAsync()
            Case DialogResult.No
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>
    ''' 未保存の変更を確かめてから action を行う（キャンセル・保存できなかったら行わない）。編集モードでなければ、すぐ行う。確かめている間の、ほかの確かめは
    ''' 受けない。
    ''' </summary>
    Private Async Sub AfterConfirmingEdits(action As Action)
        If _edit Is Nothing Then
            action()
            Return
        End If
        If _confirming Then
            ' 確かめている途中の操作は受けない（黙って捨てずに知らせる）
            MessageLabel.PlainText = "未保存の変更を確かめている途中なので、この操作はやめました"
            Return
        End If
        _confirming = True
        Dim proceed As Boolean = False
        Try
            proceed = Await ConfirmLeaveAsync()
        Catch ex As Exception
            ' 想定外（記録して、操作はやめる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 未保存の変更を確かめられなかった", ex)
        Finally
            _confirming = False
        End Try
        If proceed AndAlso Not IsDisposed Then action()
    End Sub

    ''' <summary>別の文書へ移る操作の前（未保存の変更を確かめ、編集モードを終えてから action を行う。02 §7.7）。</summary>
    Private Sub AfterLeavingEditMode(action As Action)
        AfterConfirmingEdits(Sub()
                                 EndEditing()
                                 action()
                             End Sub)
    End Sub

    ''' <summary>
    ''' 外部エディタで開く前の確かめ（02 §7.7）。開かないなら Nothing、ファイルの中身が表示と同じ（保存した・変更がない）なら False、保存せずに開くなら True
    ''' （表示の行を、保存した中身の行に直す）。
    ''' </summary>
    Private Async Function ConfirmEditorAsync() As Task(Of Boolean?)
        Dim session As EditSession = _edit
        If session Is Nothing Then Return False
        If _saveTask IsNot Nothing AndAlso Not Await _saveTask Then Return Nothing
        Await SyncPageAsync()
        If IsDisposed OrElse _edit IsNot session Then Return Nothing
        If Not session.IsDirty Then Return False
        Dim name As String = If(FolderPath.GetName(_editPath), _editPath)
        Select Case AskAboutEdits(name & " の変更を保存してから、エディタで開きますか？" & vbCrLf & vbCrLf &
                                  "「いいえ」を選ぶと、保存せずに開きます（エディタには、保存した中身が開きます）。", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)
            Case DialogResult.Yes
                If Await SaveEditsAsync() Then Return False
                Return Nothing
            Case DialogResult.No
                Return True
            Case Else
                Return Nothing
        End Select
    End Function

    ''' <summary>
    ''' 閉じる前（02 §7.7）。編集モードなら、一度取り消して未保存の変更を確かめてから閉じ直す。OS のシャットダウン・ログオフでは、ダイアログは出さず、未保存なら
    ''' 止める（OS の画面に理由を出す）。
    ''' </summary>
    Private Sub ViewerForm_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If e.Cancel OrElse _edit Is Nothing Then Return
        If e.CloseReason = CloseReason.WindowsShutDown Then
            If IsEditDirty OrElse _saveTask IsNot Nothing Then
                e.Cancel = True
                UpdateShutdownBlock()
                AppServices.Log.Write(LogLevel.Info, "ビューワ: 未保存の変更があるので、シャットダウン・ログオフを止めた: " & _editPath)
            End If
            Return
        End If
        e.Cancel = True
        AfterConfirmingEdits(Sub()
                                 EndEditing()
                                 Close()
                             End Sub)
    End Sub

    ' ---- 編集モードの自動リロード（02 §7.7 の「自動リロード・ほかの機能」） ----

    ''' <summary>
    ''' 編集モードで、表示中の文書の保存の知らせが来た。読み直した中身が手元の印と同じ（自分の保存など）なら何もしない。未保存の変更があるとき・ソースの編集の
    ''' 入力欄を出しているときは読み直さずに知らせる。変更がなければ、読み直した中身で編集を続ける（元に戻す履歴は捨てる）。保存している間は、書き終えてから比べる。
    ''' クラウドのみになったファイルは読まない（04 §9）。
    ''' </summary>
    Private Async Sub ReloadWhileEditing()
        Dim session As EditSession = _edit
        If session Is Nothing OrElse _editReading Then Return
        If _saveTask IsNot Nothing Then
            _reloadAfterSave = True
            Return
        End If
        Dim path As String = _editPath
        Dim read As EditFileRead = Nothing
        Try
            Dim reader As IFileEntryReader = New FileAttributesReader()
            Dim result As GateResult(Of EditFileRead) =
                Await AppServices.PreviewReads.RunLongAsync(path, Function() EditFileRead.Load(path, reader, allowCloudDownload:=False), ReadGate.LongReadTimeout)
            If IsDisposed OrElse _edit IsNot session Then Return
            Select Case result.Outcome
                Case GateOutcome.Busy
                    RetryReloadWhileEditing(session)
                    Return
                Case GateOutcome.TimedOut
                    AppServices.Log.Write(LogLevel.Info, "ビューワ: 編集モードの自動リロードで、時間内に読めなかった: " & path)
                    Return
            End Select
            read = result.Value
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            If IsDisposed OrElse _edit IsNot session Then Return
            AppServices.Log.Write(LogLevel.Info, "ビューワ: 編集モードの自動リロードで読めなかった: " & path & "（" & ex.GetType().Name & "）")
            Select Case AutoReload.Classify(ex)
                Case ReloadFailureKind.Gone
                    ShowReloadNotice("このファイルは削除されたか、移動されました（保存すると、この場所に保存し直すかを確かめます）。")
                Case ReloadFailureKind.Retry
                    RetryReloadWhileEditing(session)
                Case Else
                    ShowReloadNotice("ファイルの変更を確かめられませんでした: " & DocumentReader.FailureText(ex, path))
            End Select
            Return
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 編集モードの自動リロードに失敗した: " & path, ex)
            Return
        End Try
        ' 読む間に保存を始めた（書き終えてから比べる）
        If _saveTask IsNot Nothing Then
            _reloadAfterSave = True
            Return
        End If
        If read.CloudOnly Then
            ShowReloadNotice("クラウドのみのファイルです。F5 で読み込みます。")
            Return
        End If
        If read.Read.Kind = EditableReadKind.Read AndAlso read.Read.Stamp.Equals(session.Stamp) Then
            ' 手元の印と同じ（自分の保存の知らせ・中身の変わらない保存）
            ClearReloadNotice()
            Return
        End If
        If session.IsDirty OrElse _pageEditKind = PageEditStateKind.Source Then
            _reloadSkipped = Not session.IsDirty
            ShowReloadNotice("ほかのアプリでファイルが変更されました（保存すると上書きを確かめます。F5 で読み直すと変更を捨てます）。")
            Return
        End If
        AppServices.Log.Write(LogLevel.Info, "ビューワ: 編集モードで、ほかのアプリの保存を読み直した: " & path)
        If read.Read.Kind <> EditableReadKind.Read Then
            ' 編集できなくなった（読み取り専用にされた・大きくなったなど）。閲覧モードに戻してわけを出す
            EndEditing()
            If _viewerReady Then LoadDocument(path, keepScroll:=True, reloading:=True)
            MessageLabel.PlainText = "編集モードを終えました: " & EditableFile.RefusalText(read.Read)
            Return
        End If
        StartSession(path, read)
        ClearReloadNotice()
    End Sub

    ''' <summary>ほかのアプリが使用中などで読めなかった。間を置いて、やり直す（別の知らせ・操作があったら、やり直さない）。</summary>
    Private Async Sub RetryReloadWhileEditing(session As EditSession)
        Try
            Dim retry As Boolean = Await _reload.WaitForRetryAsync()
            If IsDisposed OrElse Not retry OrElse _edit IsNot session Then Return
            ReloadWhileEditing()
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "ビューワ: 編集モードの自動リロードのやり直しに失敗した", ex)
        End Try
    End Sub

    ''' <summary>編集のために読んだ結果と、ファイルの更新日時（<see cref="EditableFile.Read"/> に、クラウドのみの判定と日時を足したもの）。</summary>
    Private NotInheritable Class EditFileRead

        Private Sub New(read As EditableRead, lastWriteTimeUtc As DateTime, cloudOnly As Boolean)
            Me.Read = read
            Me.LastWriteTimeUtc = lastWriteTimeUtc
            Me.CloudOnly = cloudOnly
        End Sub

        Friend ReadOnly Property Read As EditableRead
        Friend ReadOnly Property LastWriteTimeUtc As DateTime

        ''' <summary>クラウドのみなので読まなかった（allowCloudDownload が False のときだけ）。</summary>
        Friend ReadOnly Property CloudOnly As Boolean

        ''' <summary>path を読む（呼んだスレッドで。関所の中で呼ぶ）。allowCloudDownload が False なら、クラウドのみのファイルは読まない。</summary>
        Friend Shared Function Load(path As String, reader As IFileEntryReader, allowCloudDownload As Boolean) As EditFileRead
            If Not allowCloudDownload Then
                Dim entry As FileEntry = reader.GetEntry(path)
                If entry.IsCloudOnly Then Return New EditFileRead(Nothing, entry.LastWriteTimeUtc, True)
            End If
            Dim read As EditableRead = EditableFile.Read(path, reader)
            Dim written As DateTime = If(read.Kind = EditableReadKind.Read, reader.GetEntry(path).LastWriteTimeUtc, DateTime.MinValue)
            Return New EditFileRead(read, written, False)
        End Function

    End Class

    ''' <summary>
    ''' 1 回の保存の書き込み（関所の中で動く）の結果を、時間切れにした後でも受ける入れ物（B-ED-11）。書き込みの終わり（<see cref="Finish"/>）と時間切れ
    ''' （<see cref="Abandon"/>）は別のスレッドで起きるので、どちらが先でも、時間切れの後に終わった結果を 1 回だけ <c>post</c> へ渡す。
    ''' </summary>
    Private NotInheritable Class LateSave

        Private ReadOnly _post As Action(Of LateSave)
        Private ReadOnly _log As ILog
        Private ReadOnly _path As String
        ''' <summary>_result・_failure・_abandoned・_posted は _lock の中で読み書きする（終わりと時間切れは別のスレッドで、どちらが先でも 1 回だけ渡す）。</summary>
        Private ReadOnly _lock As New Object()
        Private _result As SaveResult
        Private _failure As Exception
        Private _abandoned As Boolean
        Private _posted As Boolean

        Public Sub New(point As SavePoint, session As EditSession, length As Long, path As String, log As ILog, post As Action(Of LateSave))
            Me.Point = point
            Me.Session = session
            Me.Length = length
            _path = path
            _log = log
            _post = post
        End Sub

        Public ReadOnly Property Point As SavePoint
        Public ReadOnly Property Session As EditSession

        ''' <summary>書いたバイト列の長さ（ステータスバーに出す）。</summary>
        Public ReadOnly Property Length As Long

        Public ReadOnly Property Result As SaveResult
            Get
                SyncLock _lock
                    Return _result
                End SyncLock
            End Get
        End Property

        ''' <summary>書き込みが終わった（関所の中のスレッドから。結果をそのまま返す）。</summary>
        Public Function Finish(result As SaveResult) As SaveResult
            Dim post As Boolean = False
            SyncLock _lock
                _result = result
                If _abandoned AndAlso Not _posted Then
                    _posted = True
                    post = True
                End If
            End SyncLock
            If post Then _post(Me)
            Return result
        End Function

        ''' <summary>書き込みが失敗した（関所の中のスレッドから）。時間切れにした後なら記録する（利用者へは、時間切れを知らせてある）。</summary>
        Public Sub Fail(ex As Exception)
            Dim report As Boolean = False
            SyncLock _lock
                _failure = ex
                report = _abandoned
            End SyncLock
            If report Then ReportFailure(ex)
        End Sub

        ''' <summary>時間切れにした（UI スレッドから）。もう終わっていれば、結果を渡す（失敗していれば記録する）。</summary>
        Public Sub Abandon()
            Dim post As Boolean = False
            Dim failure As Exception = Nothing
            SyncLock _lock
                _abandoned = True
                failure = _failure
                If _result IsNot Nothing AndAlso Not _posted Then
                    _posted = True
                    post = True
                End If
            End SyncLock
            If failure IsNot Nothing Then ReportFailure(failure)
            If post Then _post(Me)
        End Sub

        Private Sub ReportFailure(ex As Exception)
            _log.Write(LogLevel.Warning, "ビューワ: 時間切れにした保存の書き込みが、後で失敗した: " & _path, ex)
        End Sub

    End Class

    ''' <summary>保存の結果と、書いた後のファイルの更新日時（読めなければ Nothing）。</summary>
    Private NotInheritable Class SaveResult

        Private Sub New(result As EditableWrite, lastWriteTimeUtc As DateTime?)
            Me.Result = result
            Me.LastWriteTimeUtc = lastWriteTimeUtc
        End Sub

        Friend ReadOnly Property Result As EditableWrite
        Friend ReadOnly Property LastWriteTimeUtc As DateTime?

        ''' <summary>書く（呼んだスレッドで。関所の中で呼ぶ。<see cref="EditableFile.Write"/>）。シンボリックリンクは、リンク先を置き換える。</summary>
        Friend Shared Function Write(path As String, bytes As Byte(), reader As IFileEntryReader, expected As Core.Editing.FileStamp, force As Boolean, log As ILog) As SaveResult
            Dim written As EditableWrite = EditableFile.Write(path, bytes, reader, expected, force, AddressOf EditingNativeMethods.FinalPath, log)
            Dim time As DateTime? = Nothing
            If written.Outcome = EditableWriteOutcome.Saved Then
                Try
                    time = reader.GetEntry(path).LastWriteTimeUtc
                Catch ex As Exception When LocationChecker.IsExpected(ex)
                    ' 書いた後に属性を読めなかった（ステータスバーの更新日時は変えない）
                End Try
            End If
            Return New SaveResult(written, time)
        End Function

    End Class

    ''' <summary>Markdown を追加の入力欄を頼んだ足す所（M4-127）。</summary>
    Private NotInheritable Class MarkdownInsertRequest

        Public Sub New(token As String, block As Integer, below As Boolean)
            Me.Token = token
            Me.Block = block
            Me.Below = below
        End Sub

        Public ReadOnly Property Token As String

        ''' <summary>足す所のブロック（文書の直下のブロック。文書の最後は -1）。</summary>
        Public ReadOnly Property Block As Integer

        Public ReadOnly Property Below As Boolean

        ''' <summary>確定（Markdown を追加のもの）が、この入力欄のもの（目印・ブロック・上か下かが合う）か。</summary>
        Public Function Matches(source As PageEditSource) As Boolean
            Return source IsNot Nothing AndAlso source.Insert AndAlso String.Equals(source.Token, Token, StringComparison.Ordinal) AndAlso
                source.Block = Block AndAlso source.Below = Below
        End Function

    End Class

    ''' <summary>「ソースを編集」を頼んだブロック（M4-294）。</summary>
    Private NotInheritable Class SourceEditRequest

        Public Sub New(token As String, block As Integer)
            Me.Token = token
            Me.Block = block
        End Sub

        Public ReadOnly Property Token As String

        Public ReadOnly Property Block As Integer

        ''' <summary>確定（ふつうのソースの編集のもの）が、この入力欄のもの（目印・ブロックが合う）か。</summary>
        Public Function Matches(source As PageEditSource) As Boolean
            Return source IsNot Nothing AndAlso Not source.Insert AndAlso String.Equals(source.Token, Token, StringComparison.Ordinal) AndAlso source.Block = Block
        End Function

    End Class

    ''' <summary>図の編集を頼んだ図（M4-128）。</summary>
    Private NotInheritable Class DiagramEditRequest

        Public Sub New(token As String, block As Integer)
            Me.Token = token
            Me.Block = block
        End Sub

        Public ReadOnly Property Token As String

        Public ReadOnly Property Block As Integer

        ''' <summary>確定が、この図のもの（目印・ブロックが合う）か。</summary>
        Public Function Matches(diagram As PageEditDiagram) As Boolean
            Return diagram IsNot Nothing AndAlso diagram.Text IsNot Nothing AndAlso String.Equals(diagram.Token, Token, StringComparison.Ordinal) AndAlso
                diagram.Block = Block
        End Function

    End Class

End Class
