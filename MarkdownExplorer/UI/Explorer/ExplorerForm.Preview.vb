Imports System.ComponentModel
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Viewer
Imports MarkdownExplorer.Platform
Imports Microsoft.Web.WebView2.Core

' エクスプローラウィンドウのプレビュー領域（02 §6、04 §7・§8。M2-01 から）。表示の仕組み（出すものの種類の振り分け・選択後の待ち・中断）は M2-29、
' Markdown の表示は M2-19。ほかの種類の表示は M2-30〜M2-36。表示中のファイルの自動リロードは M2-44a、ズームは M2-45a。
Partial Class ExplorerForm

    ''' <summary>プレビューの WebView2 を用意し終えた（CoreWebView2 が使える）。</summary>
    Private _previewReady As Boolean

    ''' <summary>プレビューの WebView2 の設定と遷移の守り（M2-03）。</summary>
    Private _previewGuard As WebViewGuard

    ''' <summary>プレビューの Markdown が参照する画像（M2-07。クラウドのみの画像はダウンロードさせない）と、表示中のファイル自体（M2-07a）の配信。</summary>
    Private _previewFiles As LocalFileServer

    ''' <summary>プレビューのページとのやり取り（M2-19）。</summary>
    Private _previewPage As MarkdownPage

    ''' <summary>プレビューで外部の画像（https）を読み込む（読み込んだテンプレートの CSP とそろえる。05 §3 の Q8。M2-28）。</summary>
    Private _previewExternalImages As Boolean

    ''' <summary>プレビューに出している（読み込み中・待ち中を含む）もの（M2-29）。</summary>
    Private _previewTarget As PreviewTarget = PreviewTarget.None

    ''' <summary>
    ''' 実際に出したもの（待ちを抜けて、提供者へ渡したもの）。待つ間に元の項目へ戻したときに、読み直さないために使う。読めなかった知らせを出したときは
    ''' Nothing（出せていないので、また読む）。
    ''' </summary>
    Private _shownTarget As PreviewTarget = PreviewTarget.None

    ''' <summary>選択してから読み込むまでの待ち（02 §6.1 の 150ms。途中の項目は読み込まない。M2-29）。</summary>
    Private ReadOnly _previewScheduler As New PreviewScheduler(PreviewScheduler.DefaultDelay)

    ''' <summary>
    ''' 今の文書を一時的な理由（時間切れ・ロック・アクセス拒否・切断など）で読めなかった。同じ項目を選んだままでも、次の選択の通知（一覧の読み直し・F5）で
    ''' 読み直す。
    ''' </summary>
    Private _previewRetry As Boolean

    ''' <summary>プレビューの読み込みの番号（選択が変わったら進める。古い読み込みの結果は出さない）。</summary>
    Private _previewVersion As Integer

    ''' <summary>プレビューする Markdown の大きさの上限（02 §6.1。設定〔M3-38〕は後で足す）。</summary>
    Private Const PreviewMaxBytes As Long = 1024L * 1024

    ''' <summary>プレビューの代わりに出す案内の種類（M2-02・M2-03。文言はデザイナの Label に置く）。</summary>
    Private Enum PreviewGuideKind
        ''' <summary>WebView2 ランタイムがない（入手方法とリンクを出す）。</summary>
        RuntimeMissing
        ''' <summary>ランタイムがない以外の理由で、用意できなかった。</summary>
        Failed
        ''' <summary>描画のプロセスが続けて止まった・ブラウザのプロセスが止まった。</summary>
        Stopped
    End Enum

    ''' <summary>
    ''' ウィンドウを出した後の最初のアイドルのときに、プレビューの WebView2 を用意する（起動 → 検索可能の時間〔01 §7.1〕に響かないように、
    ''' ウィンドウを出すのを待たせない。M2-01）。
    ''' </summary>
    Private Sub SchedulePreviewInitialization()
        If _previewInitializationScheduled Then Return
        _previewInitializationScheduled = True
        AddHandler Application.Idle, AddressOf InitializePreviewOnIdle
    End Sub

    ''' <summary>プレビューの WebView2 の用意を始めた（2 回目は始めない）。</summary>
    Private _previewInitializationScheduled As Boolean

    ''' <summary>プレビューペインを隠している（Alt+P。02 §6.1。M2-29a）。隠している間は読み込まず、監視もしない。</summary>
    Private _previewHidden As Boolean

    ''' <summary>
    ''' プレビューペインの表示を切り替える（Alt+P。02 §6.1、03 §5.1。M2-29a）。新しく開くウィンドウもこれに合わせるよう、設定にもすぐ書く（保存は終了時。
    ''' 閉じたときは、そのウィンドウの状態を書く）。
    ''' </summary>
    Private Sub TogglePreviewPane()
        SetPreviewHidden(Not _previewHidden)
        AppServices.Settings.Explorer.ShowPreview = Not _previewHidden
    End Sub

    ''' <summary>
    ''' プレビューペインを隠す・出す。隠すときは、読み込みと監視をやめて中身を消し（隠したまま古い表示や監視を持ち続けない）、プレビューにフォーカスがあれば
    ''' 一覧へ移す。出すときは、覚えている幅に戻し、選んでいる項目を出す（WebView2 をまだ用意していなければ、ここで用意を始める）。
    ''' </summary>
    Private Sub SetPreviewHidden(hidden As Boolean)
        If hidden = _previewHidden Then Return
        _previewHidden = hidden
        If hidden Then
            Dim hadFocus As Boolean = ContentSplit.Panel2.ContainsFocus
            _previewScheduler.Cancel()
            _previewVersion += 1
            ' 自動リロード（M2-44a）をやめる（表示中のファイルの知らせも受けない）
            PreviewReloadTimer.Stop()
            StopPreviewWatching()
            Threading.Volatile.Write(_previewReloadPath, Nothing)
            _previewReloadDebounce.Clear()
            _previewStamp = Nothing
            _previewTarget = PreviewTarget.None
            _shownTarget = PreviewTarget.None
            _openableTarget = Nothing
            _downloadableTarget = Nothing
            _viewableTarget = Nothing
            If _previewReady AndAlso _previewPage IsNot Nothing Then
                ' 出していたファイルの URL も取り消す（ShowPreviewTarget と同じ。M2-07a）
                _previewFiles.View.Revoke()
                _previewFiles.DocumentPath = Nothing
                _previewPage.Clear()
            End If
            ' 倍率の表示はプレビューのものなので、隠している間は出さない
            PreviewZoomLabel.Visible = False
            ' 折りたたむ途中の分割の位置の変化は、利用者が変えた幅として覚えない
            _applyingDpiLayout = True
            Try
                ContentSplit.Panel2Collapsed = True
            Finally
                _applyingDpiLayout = False
            End Try
            If hadFocus Then ItemList.Focus()
            Return
        End If
        ' 隠している間に大きさが変わっても、覚えている幅で出す（出す途中の分割の位置の変化も、利用者が変えた幅として覚え直さない）
        _applyingDpiLayout = True
        Try
            ContentSplit.Panel2Collapsed = False
            SetSplitterDistance(ContentSplit, ContentSplit.Width - ContentSplit.SplitterWidth - ToDevice(_logicalPreviewWidth))
        Finally
            _applyingDpiLayout = False
        End Try
        PreviewZoomLabel.Visible = Not ZoomLevels.IsNormal(_previewZoom)
        If _previewReady Then
            UpdatePreviewForSelection()
        ElseIf IsHandleCreated Then
            SchedulePreviewInitialization()
        End If
    End Sub

    Private Sub InitializePreviewOnIdle(sender As Object, e As EventArgs)
        RemoveHandler Application.Idle, AddressOf InitializePreviewOnIdle
        If IsDisposed Then Return
        InitializePreview()
    End Sub

    ''' <summary>共有の環境でプレビューの WebView2 を作る（失敗は記録して、プレビューなしで続ける。ランタイムがないときの案内は M2-02）。</summary>
    Private Async Sub InitializePreview()
        Try
            Dim environment As CoreWebView2Environment = Await WebViewEnvironment.GetAsync()
            If IsDisposed Then Return
            Await PreviewView.EnsureCoreWebView2Async(environment)
            If IsDisposed Then Return
            _previewGuard = New WebViewGuard(PreviewView, "プレビュー", AddressOf OnPreviewLinkRequested, AddressOf OnPreviewUnusable)
            _previewFiles = New LocalFileServer(PreviewView.CoreWebView2, "プレビュー", AppServices.PreviewReads, New FileAttributesReader(), allowCloudDownload:=False)
            _previewGuard.ViewNavigationAllowed = AddressOf _previewFiles.IsViewDocument
            _previewPage = New MarkdownPage(PreviewView.CoreWebView2, "プレビュー")
            _previewPage.LinkRequested = Sub(link) FollowPreviewLinkLater(link.Href, link.NewWindow)
            _previewPage.NavigateRequested = AddressOf GoHistoryLater
            _previewPage.OpenRequested = AddressOf OpenFromPreviewLater
            _previewPage.DownloadRequested = AddressOf DownloadFromPreviewLater
            _previewPage.ViewerRequested = AddressOf ViewerFromPreviewLater
            _previewPage.ImageFailed = AddressOf OnPreviewImageFailed
            _previewPage.DocumentFailed = AddressOf OnPreviewDocumentFailed
            _previewPage.ZoomRequested = AddressOf ZoomPreviewLater
            ' 本文を差し込む入れ物を読み込んでおく（本文はページの準備ができてから届く）。外部の画像を読み込むかは、ここで決めた値を、テンプレート（CSP）と
            ' サニタイズの両方に使う（設定を変えたときの読み直しは、設定のプレビューのページ〔M3-38〕で行う。M2-28）。PDF を出した後は、同じ入れ物へ戻る（M2-34）
            _previewExternalImages = AppServices.Settings.Preview.LoadExternalImages
            _previewPage.TemplateUri = PageTemplates.UriFor(_previewExternalImages, compact:=True)
            PreviewView.CoreWebView2.Navigate(_previewPage.TemplateUri)
            ApplyPreviewUserStyle()
            _previewReady = True
            AppServices.Log.Write(LogLevel.Info, "プレビューの WebView2 を用意した（ランタイム " & environment.BrowserVersionString & "）")
            ' 最初の表示を待たせないように、変換を空打ちしておく（作業のスレッドで。アプリで 1 回だけ。ページ側の空打ちは app.js。M2-19a）
            AppServices.WarmUpConverter()
            ' 用意する前に選んでいた項目を出す
            UpdatePreviewForSelection()
        Catch ex As WebView2RuntimeNotFoundException
            ' ランタイムがない（02 §1、M2-02）。プレビューの代わりに入手方法を案内する（ほかの機能はそのまま使える）
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムが見つからないので、プレビューを使えない", ex)
            If Not IsDisposed Then ShowPreviewGuide(PreviewGuideKind.RuntimeMissing)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ObjectDisposedException
            ' ウィンドウを閉じた・作っている途中で破棄された
            If Not IsDisposed Then AppServices.Log.Write(LogLevel.Warning, "プレビューの WebView2 を用意できなかった", ex)
        Catch ex As Exception
            ' 想定外（ユーザーデータのフォルダに書けない、ランタイムの場所の指定が正しくないなど）。記録して、その旨を出し、プレビューなしで続ける
            ' （Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューの WebView2 を用意できなかった", ex)
            If Not IsDisposed Then ShowPreviewGuide(PreviewGuideKind.Failed)
        End Try
    End Sub

    ''' <summary>独自 CSS（設定のファイル）を読んで、プレビューのページに差し込む（M2-46。読めなければ記録だけ。ビューワと同じ CSS）。</summary>
    Private Async Sub ApplyPreviewUserStyle()
        Try
            Dim style As UserStyleRead = Await UserStyles.LoadAsync("プレビュー")
            If style Is Nothing OrElse style.Css Is Nothing OrElse IsDisposed OrElse _previewPage Is Nothing Then Return
            _previewPage.SetStyle(style.Css)
        Catch ex As Exception
            ' 想定外（記録して、独自 CSS なしで続ける。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビュー: 独自 CSS を差し込めなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' プレビューの代わりに案内を出す（02 §1、M2-02・M2-03）。このウィンドウのプレビューは、もう使わない（新しいウィンドウでは、また用意する）。
    ''' </summary>
    Private Sub ShowPreviewGuide(kind As PreviewGuideKind)
        PreviewRuntimeLabel.Visible = (kind = PreviewGuideKind.RuntimeMissing)
        PreviewRuntimeLink.Visible = (kind = PreviewGuideKind.RuntimeMissing)
        PreviewFailedLabel.Visible = (kind = PreviewGuideKind.Failed)
        PreviewStoppedLabel.Visible = (kind = PreviewGuideKind.Stopped)
        _previewReady = False
        PreviewView.Visible = False
        PreviewGuidePanel.Visible = True
        ' 倍率は、もう変えられないので出さない（M2-45a）
        PreviewZoomLabel.Visible = False
    End Sub

    ''' <summary>プレビューの描画のプロセスが続けて止まった・ブラウザのプロセスが止まった（M2-03）。</summary>
    Private Sub OnPreviewUnusable()
        ShowPreviewGuide(PreviewGuideKind.Stopped)
    End Sub

    ''' <summary>
    ''' プレビューで守りが横取りした遷移・新しいウィンドウ（ページのスクリプトが横取りしなかったもの。04 §7）。本文のリンクと同じ規則で開く。
    ''' </summary>
    Private Sub OnPreviewLinkRequested(uri As String)
        FollowPreviewLinkLater(uri, newWindow:=False)
    End Sub

    ''' <summary>
    ''' 本文のリンクを、後で開く（04 §7.1。WebView2 のイベントの中では、ダイアログ・シェル・フォルダの読み込みを始めない）。
    ''' </summary>
    Private Sub FollowPreviewLinkLater(href As String, newWindow As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() FollowPreviewLink(href, newWindow)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' 本文のリンクを、04 §7.1 の規則で開く（M2-26）。http(s)・mailto は既定のアプリで開く。フォルダはこのウィンドウ（newWindow なら新しいウィンドウ）で開く。
    ''' Markdown はビューワで開く（newWindow なら新しいビューワで。M2-40）。その他のファイルは、実行も関連付けアプリでの起動もせず、場所を開いてその
    ''' ファイルを選ぶ。表示中の文書と別の共有を指すものは、開く前に確かめる。開かない種類のリンクは、開かなかったことをステータスバーに出す。
    ''' フォルダかどうかの確かめは、場所ごとの関所を通して UI スレッドの外で行う（NAS が応答しないときに固めない）。
    ''' </summary>
    Private Async Sub FollowPreviewLink(href As String, newWindow As Boolean)
        Try
            If IsDisposed Then Return
            Dim documentPath As String = If(_previewFiles Is Nothing, Nothing, _previewFiles.DocumentPath)
            Dim target As LinkTarget = ContentPolicy.ClassifyLink(href, documentPath)
            Select Case target.Kind
                Case LinkKind.Anchor
                    ' 本文の中の見出しは、ページがスクロールする（ここには来ない）
                    Return
                Case LinkKind.Ignored
                    AppServices.Log.Write(LogLevel.Info, "プレビューのリンクを開かなかった（" & target.Reason & "）: " & ShortenLink(href))
                    MessageLabel.Text = "このリンクは開きません（安全のため、開かない種類のリンクです）"
                    Return
                Case LinkKind.External
                    Await ShellLauncher.OpenUrlAsync(target.Uri, Handle)
                    Return
            End Select
            ' フォルダへのリンク（sub/）の末尾の区切りは除く（履歴・利用の記録で、同じ場所を別の表記にしない）
            Dim path As String = If(FolderPath.Normalize(target.Path), target.Path)
            If target.RequiresConfirmation Then
                Dim answer As DialogResult = MessageBox.Show(Me, "表示中の文書と別の共有にある場所を開きます。" & vbCrLf & vbCrLf & path & vbCrLf & vbCrLf & "開きますか？",
                                                             "リンクを開く", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                If answer <> DialogResult.Yes OrElse IsDisposed Then Return
            End If
            Dim reader As New FileAttributesReader()
            Dim result As GateResult(Of FileEntry) = Await AppServices.PreviewReads.RunAsync(path, Function() reader.GetEntry(path))
            If IsDisposed Then Return
            If result.Outcome <> GateOutcome.Completed Then
                MessageLabel.Text = "リンク先を確かめられませんでした（ネットワークの場所が応答しません）: " & path
                Return
            End If
            Select Case ContentPolicy.DecideLocalLink(path, result.Value.IsDirectory, AppServices.Settings.General.MarkdownExtensions)
                Case LocalLinkAction.OpenFolder
                    If newWindow Then
                        OpenNewWindow(path, NavigationSource.List)
                    Else
                        NavigateTo(path, NavigationSource.List)
                    End If
                Case LocalLinkAction.OpenMarkdown
                    ' Markdown はビューワで開く（02 §7.3。M2-40。新しいウィンドウの指定なら新しいビューワで。リンクの # の後は、その見出しへ）
                    OpenInViewer(path, result.Value.Size, newWindow, target.Fragment)
                Case Else
                    RevealFromPreview(path, newWindow)
            End Select
        Catch ex As Win32Exception
            ' 既定のアプリがない・開けない（mailto でメールのアプリがないなど）
            AppServices.Log.Write(LogLevel.Warning, "プレビューのリンクを既定のアプリで開けなかった: " & ShortenLink(href), ex)
            If Not IsDisposed Then MessageLabel.Text = "リンクを開けませんでした（" & ex.Message & "）"
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' リンク先がない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューのリンク先を開けなかった: " & ShortenLink(href) & "（" & ex.GetType().Name & "）")
            If Not IsDisposed Then MessageLabel.Text = "リンク先を開けませんでした。" & DocumentReader.FailureText(ex, Nothing)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューのリンクを開けなかった: " & ShortenLink(href), ex)
            If Not IsDisposed Then MessageLabel.Text = "リンクを開けませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>プレビューの上のマウスのサイドボタン（back が True なら戻る）。後で行う（閉じる途中なら何もしない）。</summary>
    Private Sub GoHistoryLater(back As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(If(back, New MethodInvoker(AddressOf GoBack), New MethodInvoker(AddressOf GoForward)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>リンク先のファイルの場所を開いて、そのファイルを選ぶ（新しいウィンドウでは、場所を開くだけ）。</summary>
    Private Sub RevealFromPreview(path As String, newWindow As Boolean)
        Dim folder As String = FolderPath.GetParent(path)
        If folder Is Nothing Then Return
        If newWindow Then
            OpenNewWindow(folder, NavigationSource.List)
        Else
            LoadFolder(folder, -1, FolderPath.GetName(path), usage:=NavigationSource.List)
        End If
    End Sub

    ''' <summary>記録に書くリンク（長いものは切る）。</summary>
    Private Shared Function ShortenLink(href As String) As String
        If href Is Nothing Then Return "(なし)"
        Return If(href.Length > 300, href.Substring(0, 300) & "…", href)
    End Function

    ''' <summary>
    ''' プレビューの WebView2 にフォーカスがあるときのキー（04 §7、M2-04）。WinForms の WebView2 は、アクセラレータキー（Ctrl・Alt との組、F キー、Esc など）を
    ''' KeyDown として回してくる（フォームの ProcessCmdKey には来ない）。ウィンドウのどこでも効くキーだけを受け取り（Handled）、処理は後に回す
    ''' （AcceleratorKeyPressed の中では、プロセスをまたぐ COM の呼び出し〔ダイアログ・シェル〕が失敗するため）。文字の選択・コピー（Ctrl+A・Ctrl+C）や
    ''' スクロールは受け取らず、WebView2 の中の動作のままにする（03 §5）。
    ''' </summary>
    Private Sub PreviewView_KeyDown(sender As Object, e As KeyEventArgs) Handles PreviewView.KeyDown
        Dim action As MethodInvoker = PreviewKeyAction(e.KeyData)
        If action Is Nothing Then Return
        e.Handled = True
        BeginInvoke(action)
    End Sub

    ''' <summary>
    ''' プレビューで受けるキー。候補表示・検索結果の Esc は、一覧にフォーカスがあるときと同じ（02 §3.1 の表）。F5 は、一覧と同じ動作に加えて、プレビューを
    ''' 読み直す（02 §3.1 の表。見えている位置は保つ。M2-25）。Ctrl+±・Ctrl+0 は、プレビューの倍率（ビューワと同じキー。M2-45a）。ほかは、ウィンドウの
    ''' どこでも効くキー。
    ''' </summary>
    Private Function PreviewKeyAction(keyData As Keys) As MethodInvoker
        If keyData = Keys.Escape Then
            If Not IsShowingResults Then Return Nothing
            Return AddressOf EscapeFromPreview
        End If
        If keyData = Keys.F5 Then
            Return Sub()
                       Reload()
                       ReloadPreview()
                   End Sub
        End If
        Select Case keyData
            Case Keys.Control Or Keys.Oemplus, Keys.Control Or Keys.Shift Or Keys.Oemplus, Keys.Control Or Keys.Add
                Return Sub() ZoomPreviewBy(True)
            Case Keys.Control Or Keys.OemMinus, Keys.Control Or Keys.Subtract
                Return Sub() ZoomPreviewBy(False)
            Case Keys.Control Or Keys.D0, Keys.Control Or Keys.NumPad0
                Return Sub() SetPreviewZoom(ZoomLevels.Normal)
        End Select
        Return WindowKeyAction(keyData)
    End Function

    ''' <summary>
    ''' 選んでいるファイル（1 つだけのとき。フォルダは除く）を、外部エディタで開く（Ctrl+Shift+E。02 §8。M2-54）。プレビューにその Markdown を出していれば、
    ''' プレビューで今見えている先頭の行で開く（なければ 1 行目）。開けなければステータスバーに出す。
    ''' </summary>
    Private Async Sub OpenSelectionInEditor()
        Try
            Dim target As PreviewTarget = SelectedPreviewTarget()
            Dim isFile As Boolean = target.Kind <> PreviewKind.None AndAlso target.Kind <> PreviewKind.Multiple AndAlso target.Kind <> PreviewKind.Folder AndAlso
                                   target.Kind <> PreviewKind.Unreachable
            If IsDisposed OrElse Not isFile OrElse String.IsNullOrEmpty(target.Path) Then
                MessageLabel.Text = "外部エディタで開くファイルを 1 つ選んでください"
                Return
            End If
            Dim line As Integer = 1
            If _previewReady AndAlso _previewPage IsNot Nothing AndAlso target.Kind = PreviewKind.Markdown AndAlso _previewStamp IsNot Nothing AndAlso target.SameAs(_shownTarget) Then
                Dim top As Integer = Await _previewPage.RequestTopLineAsync(500)
                If top > 0 Then line = top
            End If
            If IsDisposed Then Return
            Dim problem As String = Await EditorLauncher.OpenAsync(target.Path, line)
            If problem IsNot Nothing AndAlso Not IsDisposed Then MessageLabel.Text = problem
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "外部エディタで開けなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "外部エディタで開けませんでした（ログを確認してください）"
        End Try
    End Sub

    ''' <summary>プレビューの表示の倍率（1.0 が 100%。このウィンドウの間だけ。M2-45a）。</summary>
    Private _previewZoom As Double = ZoomLevels.Normal

    ''' <summary>Ctrl + ホイール（ページから）。WebView2 のイベントの中では WebView2 の設定を変えず、後に回す（04 §14）。</summary>
    Private Sub ZoomPreviewLater(zoomIn As Boolean)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(Sub() ZoomPreviewBy(zoomIn)))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>プレビューの倍率を 1 段階上げる（zoomIn が False なら下げる。Ctrl + ホイール。プレビューにフォーカスがあるときの Ctrl+±）。</summary>
    Private Sub ZoomPreviewBy(zoomIn As Boolean)
        SetPreviewZoom(ZoomLevels.Step(_previewZoom, zoomIn))
    End Sub

    ''' <summary>
    ''' プレビューの倍率を変える（WebView2 の ZoomFactor。ビューワと同じ段階。M2-45）。選んだ項目を替えても保つ。100% でなければ、ステータスバーに出す。
    ''' </summary>
    Private Sub SetPreviewZoom(value As Double)
        If IsDisposed OrElse Not _previewReady Then Return
        _previewZoom = ZoomLevels.Clamp(value)
        PreviewView.ZoomFactor = _previewZoom
        Dim text As String = If(ZoomLevels.IsNormal(_previewZoom), "", "プレビュー " & ZoomLevels.Describe(_previewZoom))
        PreviewZoomLabel.Text = text
        PreviewZoomLabel.Visible = text.Length > 0
    End Sub

    ''' <summary>
    ''' 表示している文書を読み直して描き直す（見えている位置は保つ。M2-25）。一覧の読み直しで選択が変わったときは、そちらの読み込み（版が新しい）が勝つ。
    ''' </summary>
    Private Sub ReloadPreview()
        If Not _previewReady OrElse _previewPage Is Nothing OrElse IsDisposed OrElse _previewTarget.Kind = PreviewKind.None Then Return
        ' 読めなかった後の読み直しは、ここで行う（一覧の読み直しの選択の通知で、もう一度読まないように）。待たずに出す
        _previewRetry = False
        _previewScheduler.Cancel()
        _previewVersion += 1
        ShowPreviewTarget(_previewTarget, _previewVersion, keepScroll:=True)
    End Sub

    ''' <summary>候補表示ならフォルダ表示に戻って一覧へ、検索結果なら検索ボックスへ戻る（クエリはそのまま。02 §3.1 の表）。</summary>
    Private Sub EscapeFromPreview()
        If Not IsShowingResults Then Return
        If _showingCandidates Then
            LeaveCandidatesToFolder()
            ItemList.Focus()
        Else
            SearchBox.Focus()
            SearchBox.Select(SearchBox.TextLength, 0)
        End If
    End Sub

    ''' <summary>
    ''' 選択に合わせてプレビューを出す（02 §6.1。M2-29）。選んだものが変わっていなければ何もしない（フォルダの変更の監視で一覧を読み直すと、選択を戻すときに
    ''' 選択の変更が届くので、書き続けられるファイルがあるフォルダでちらつかないように）。変わったら 150ms 待ち、その間に次の選択が来たら、この選択は出さない
    ''' （↑↓ で素早く移ったときに、途中の項目を読み込まない）。待つ間は、前の表示を出したままにする。
    ''' </summary>
    Private Async Sub UpdatePreviewForSelection()
        Try
            If _previewHidden OrElse Not _previewReady OrElse _previewPage Is Nothing OrElse IsDisposed Then Return
            Dim target As PreviewTarget = SelectedPreviewTarget()
            If Not _previewRetry AndAlso target.SameAs(_previewTarget) Then Return
            _previewRetry = False
            _previewTarget = target
            _previewVersion += 1
            Dim version As Integer = _previewVersion
            If Not Await _previewScheduler.WaitAsync() OrElse IsDisposed OrElse version <> _previewVersion Then Return
            ' 待つ間に、いま出しているものへ戻した（読み直さない）
            If target.SameAs(_shownTarget) Then Return
            ' 表示対象が変わったので、描画のプロセスの失敗の数を戻す（04 §7。F5 の出し直しでは戻さない）
            _previewGuard.ResetFailures()
            ShowPreviewTarget(target, version)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 出すものの種類ごとに、提供者へ渡す（02 §6.2。今は Markdown、テキスト・コード〔M2-32〕、画像〔M2-33〕、PDF〔M2-34〕、読まない項目とそのほかの
    ''' ファイルのファイル情報〔M2-30〕、複数の件数と合計〔M2-30b〕、フォルダの README・中身の一覧〔M2-36〕）。
    ''' 表示中のファイル自体の URL は、ここで取り消す（前の表示対象の URL に応えない。画像は新しく発行する。M2-07a）。
    ''' </summary>
    Private Sub ShowPreviewTarget(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False)
        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing Then Return
        ' 自動リロードでなければ、表示した版を忘れる（中身を出せたら覚え直す。M2-44a）
        If version <> _previewAutoVersion Then _previewStamp = Nothing
        WatchPreview(target)
        _shownTarget = target
        _openableTarget = Nothing
        _downloadableTarget = Nothing
        _viewableTarget = Nothing
        _previewFiles.View.Revoke()
        Select Case target.Kind
            Case PreviewKind.Markdown
                LoadPreview(target, version, keepScroll)
            Case PreviewKind.Text
                LoadTextPreview(target, version, keepScroll)
            Case PreviewKind.Image
                ShowImagePreview(target, version)
            Case PreviewKind.Pdf
                ShowPdfPreview(target, version)
            Case PreviewKind.Folder
                LoadFolderPreview(target, version, keepScroll)
            Case PreviewKind.Unreachable
                ' 未接続のルートの中・つながらない・見つからない項目は読まず、索引の情報を出す（02 §6.1。開けないので「開く」は出さない）
                ShowFileInfo(target, version, target.Reason, canOpen:=False)
            Case PreviewKind.Other
                ' 表示できない種類は、ファイル情報と「開く」（02 §6.1。M2-30）
                ShowFileInfo(target, version, Nothing, canOpen:=True)
            Case PreviewKind.Multiple
                ' 複数選択は、件数とファイルの大きさの合計（02 §6.1。M2-30b。ファイルは読まない）
                _previewFiles.DocumentPath = Nothing
                _previewPage.ShowFileInfo(FileInfoView.ForSelection(target))
            Case Else
                _previewFiles.DocumentPath = Nothing
                _previewPage.Clear()
        End Select
    End Sub

    ''' <summary>種類ごとの大きいアイコン（PNG の data: URL）と種類の名前（キーは拡張子の種類。UI スレッドで使う）。</summary>
    Private ReadOnly _fileInfoIcons As New Dictionary(Of String, Tuple(Of String, String))(StringComparer.OrdinalIgnoreCase)

    ''' <summary>「開く」を出しているファイル情報の対象（ほかを出したら Nothing）。</summary>
    Private _openableTarget As PreviewTarget

    ''' <summary>
    ''' ファイル情報を出す（02 §6.1。M2-30）。値は一覧・索引のもので、ファイルは読まない。アイコンと種類の名前は、拡張子の種類ごとに OS から取る
    ''' （ファイルに触れない。STA スレッドで取り、ウィンドウの中で覚えておく）。note はプレビューしない理由など。
    ''' </summary>
    Private Async Sub ShowFileInfo(target As PreviewTarget, version As Integer, note As String, canOpen As Boolean, Optional canDownload As Boolean = False,
                                   Optional canOpenInViewer As Boolean = False)
        Try
            ' ファイルに触れないので、ファイルごとにアイコンが違う種類（.exe・.lnk など）も、拡張子のアイコンにする（クラウドのみのファイルと同じ扱い）
            Dim key As String = IconKey.ForName(If(FolderPath.GetName(target.Path), target.Path), False, isCloudOnly:=True)
            Dim typeAndIcon As Tuple(Of String, String) = Nothing
            If Not _fileInfoIcons.TryGetValue(key, typeAndIcon) Then
                typeAndIcon = Await StaWorker.RunAsync("PreviewFileInfo", Function() LoadFileInfoIcon(key))
                _fileInfoIcons(key) = typeAndIcon
            End If
            If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing Then Return
            ' ショートカットは、記録されたリンク先を出す（M2-30a。解決もリンク先の確かめもしない。.lnk は場所ごとの関所を通して読み、クラウドのみなら読まない）
            Dim linkTarget As String = Nothing
            Dim retry As Boolean = False
            If target.IsShortcut AndAlso target.Kind = PreviewKind.Other Then
                If target.IsCloudOnly Then
                    note = JoinNote(note, "クラウドのみのショートカットなので、リンク先は読みません。")
                Else
                    Dim linkPath As String = target.Path
                    Try
                        Dim result As GateResult(Of String) = Await AppServices.PreviewReads.RunAsync(linkPath, Function() ShellLinkResolver.ReadTargetPathAsync(linkPath).GetAwaiter().GetResult())
                        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing Then Return
                        ' 時間切れ・前の読み込みが返っていないときは、次の選択の通知・F5 で読み直す（M2-29 の Markdown と同じ。07 §1 #128）
                        If result.Outcome = GateOutcome.TimedOut Then
                            note = JoinNote(note, "時間内にリンク先を読めませんでした（この場所が応答しません）。")
                            retry = True
                        ElseIf result.Outcome = GateOutcome.Busy Then
                            note = JoinNote(note, "確認中です（この場所への前の読み込みが、まだ終わっていません）。")
                            retry = True
                        ElseIf result.Value Is Nothing Then
                            note = JoinNote(note, "リンク先はファイル・フォルダではありません。")
                        Else
                            linkTarget = result.Value
                        End If
                    Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse
                                               TypeOf ex Is ArgumentException
                        ' 壊れている・アクセス拒否・ないなど（想定内。COM の HRESULT はいろいろな例外になる）
                        AppServices.Log.Write(LogLevel.Info, "プレビューでショートカットを読めなかった: " & linkPath & "（" & ex.GetType().Name & "）")
                        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing Then Return
                        note = JoinNote(note, "ショートカットを読めませんでした。")
                    End Try
                End If
            End If
            _previewFiles.DocumentPath = Nothing
            ' 中身を出していないので、自動リロードはしない（クラウドのみ・大きいなど。M2-44a）
            _previewStamp = Nothing
            _openableTarget = If(canOpen, target, Nothing)
            _downloadableTarget = If(canDownload, target, Nothing)
            _viewableTarget = If(canOpenInViewer, target, Nothing)
            If retry Then
                _previewRetry = True
                _shownTarget = Nothing
            End If
            _previewPage.ShowFileInfo(FileInfoView.For(target, typeAndIcon.Item1, typeAndIcon.Item2, note, canOpen, linkTarget, canDownload, canOpenInViewer))
        Catch ex As Exception
            ' 想定外（記録して、文字だけで知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューのファイル情報を出せなかった: " & target.Path, ex)
            ShowPreviewNotice(version, If(target.Kind = PreviewKind.Unreachable, target.DescribeUnreachable(), If(note, "プレビューできない種類です。")))
        End Try
    End Sub

    ''' <summary>添える文をつなぐ（どちらかが空なら、もう一方）。</summary>
    Private Shared Function JoinNote(first As String, second As String) As String
        If String.IsNullOrEmpty(first) Then Return second
        If String.IsNullOrEmpty(second) Then Return first
        Return first & vbLf & second
    End Function

    ''' <summary>STA スレッドで呼ぶ。種類の名前と大きいアイコン（PNG の data: URL。取れなければ Nothing）。</summary>
    Private Shared Function LoadFileInfoIcon(key As String) As Tuple(Of String, String)
        Dim typeName As String = ShellIcons.ForKey(key).TypeName
        Using image As Bitmap = ShellIcons.LargeImageForKey(key)
            If image Is Nothing Then Return Tuple.Create(typeName, CStr(Nothing))
            Using stream As New IO.MemoryStream()
                image.Save(stream, Imaging.ImageFormat.Png)
                Return Tuple.Create(typeName, "data:image/png;base64," & Convert.ToBase64String(stream.ToArray()))
            End Using
        End Using
    End Function

    ''' <summary>「表示する（ダウンロードされます）」を出しているファイル情報の対象（ほかを出したら Nothing。M2-37）。</summary>
    Private _downloadableTarget As PreviewTarget

    ''' <summary>
    ''' 利用者が「表示する（ダウンロードされます）」を押した項目のパス（押したときの 1 回の表示の間だけ設定する。M2-37）。
    ''' </summary>
    Private _cloudAllowedPath As String

    ''' <summary>target を、クラウドのみでも読んでよいか（利用者が押した項目のときだけ。04 §9）。</summary>
    Private Function AllowsCloudDownload(target As PreviewTarget) As Boolean
        Return _cloudAllowedPath IsNot Nothing AndAlso String.Equals(_cloudAllowedPath, target.Path, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>ファイル情報の「表示する（ダウンロードされます）」（ページから。後で行う。M2-37）。</summary>
    Private Sub DownloadFromPreviewLater()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(AddressOf DownloadFromPreview))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' クラウドのみのファイルを、ダウンロードして出す（02 §6.1・04 §9。M2-37）。ボタンを出している項目を選んだままのときだけ（ページを信頼しない。
    ''' 選択が変わった後の古い押下ではダウンロードしない）。その項目だけ、クラウドのみでも読むようにして、待たずに出し直す。
    ''' </summary>
    Private Sub DownloadFromPreview()
        Dim target As PreviewTarget = _downloadableTarget
        If IsDisposed OrElse target Is Nothing OrElse Not _previewReady OrElse Not SelectedPreviewTarget().SameAs(target) Then Return
        AppServices.Log.Write(LogLevel.Info, "プレビューで、クラウドのみのファイルをダウンロードして出す: " & target.Path)
        _previewRetry = False
        _previewScheduler.Cancel()
        _previewVersion += 1
        _previewTarget = target
        ' 許しは、押したときの 1 回の表示だけ（各提供者は、読み始める前〔最初の待ちの前〕に許しを受け取る）。時間切れの後の読み直し・F5・戻ったときは、
        ' まだクラウドのみなら、またボタンを出す（自動ではダウンロードしない。04 §9）
        _cloudAllowedPath = target.Path
        Try
            ShowPreviewTarget(target, _previewVersion)
        Finally
            _cloudAllowedPath = Nothing
        End Try
    End Sub

    ''' <summary>「ビューワで開く」を出しているファイル情報の対象（ほかを出したら Nothing。M2-39）。</summary>
    Private _viewableTarget As PreviewTarget

    ''' <summary>ファイル情報の「ビューワで開く」（ページから。後で行う。M2-39）。</summary>
    Private Sub ViewerFromPreviewLater()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(AddressOf ViewerFromPreview))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' プレビューしない大きい Markdown を、ビューワで開く（02 §6.1。M2-39）。ボタンを出している項目を選んだままのときだけ（ページを信頼しない。選択が
    ''' 変わった後の古い押下では開かない）。
    ''' </summary>
    Private Sub ViewerFromPreview()
        Dim target As PreviewTarget = _viewableTarget
        If IsDisposed OrElse target Is Nothing OrElse Not SelectedPreviewTarget().SameAs(target) Then Return
        OpenInViewer(target.Path, target.Size)
    End Sub

    ''' <summary>ファイル情報の「開く」（ページから。後で行う）。</summary>
    Private Sub OpenFromPreviewLater()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New MethodInvoker(AddressOf OpenFromPreview))
        Catch ex As InvalidOperationException
            ' 閉じる途中でハンドルがなくなった
        End Try
    End Sub

    ''' <summary>
    ''' ファイル情報の「開く」で、選んでいる項目を一覧で Enter を押したときと同じく開く（関連付けられたアプリ。02 §5.3）。ファイル情報を出している項目を
    ''' 選んだままのときだけ（ページを信頼しない。選択が変わった後の古い押下では開かない）。
    ''' </summary>
    Private Sub OpenFromPreview()
        Dim target As PreviewTarget = _openableTarget
        If IsDisposed OrElse target Is Nothing OrElse Not SelectedPreviewTarget().SameAs(target) Then Return
        If IsShowingResults Then
            OpenSelectedResult()
        ElseIf _contents IsNot Nothing AndAlso ItemList.SelectedIndices.Count = 1 AndAlso ItemList.SelectedIndices(0) < _contents.Entries.Count Then
            OpenEntry(_contents.Entries(ItemList.SelectedIndices(0)))
        End If
    End Sub

    ''' <summary>選択からプレビューに出すものを決める（1 件だけのとき。見出しの行・選択なしは何も出さない。複数は件数と合計）。</summary>
    Private Function SelectedPreviewTarget() As PreviewTarget
        Dim selected As Integer = ItemList.SelectedIndices.Count
        If selected = 0 Then Return PreviewTarget.None
        Dim extensions As IEnumerable(Of String) = AppServices.Settings.General.MarkdownExtensions
        Dim textExtensions As IEnumerable(Of String) = AppServices.Settings.Preview.TextExtensions
        If selected > 1 Then
            Dim count As Integer
            Dim total As Long
            Dim hasFiles As Boolean = MeasureSelection(count, total)
            ' 欄の見出しの行だけを選んだときは、項目がないので何も出さない（ステータスバーと同じ）
            If count = 0 Then Return PreviewTarget.None
            Return PreviewTarget.ForMultiple(count, total, hasFiles)
        End If
        Dim index As Integer = ItemList.SelectedIndices(0)
        If IsShowingResults Then
            If index >= _resultRows.Count Then Return PreviewTarget.None
            Dim row As Core.Search.SearchResultRow = _resultRows(index)
            If row.Kind = Core.Search.SearchRowKind.Header Then Return PreviewTarget.None
            Select Case row.Status
                Case Core.Search.SearchRowStatus.RootUnavailable
                    Return PreviewTarget.ForUnreachable(row.FullPath, row.Size, row.LastWriteTimeUtc, "この場所（索引のルート）は今つながらないので、読み込みません（索引の情報を出しています）。")
                Case Core.Search.SearchRowStatus.Unavailable
                    Return PreviewTarget.ForUnreachable(row.FullPath, row.Size, row.LastWriteTimeUtc, "この場所につながらないので、読み込みません。")
                Case Core.Search.SearchRowStatus.Missing
                    Return PreviewTarget.ForUnreachable(row.FullPath, row.Size, row.LastWriteTimeUtc, "見つかりません（移動・削除されたようです）。")
            End Select
            Return PreviewTarget.ForItem(row.FullPath, row.IsFolder, row.Size, row.LastWriteTimeUtc, extensions,
                                         isCloudOnly:=(row.Flags And Core.Index.EntryFlags.CloudOnly) <> 0, textExtensions:=textExtensions)
        End If
        If _contents Is Nothing OrElse index >= _contents.Entries.Count Then Return PreviewTarget.None
        Dim entry As FileEntry = _contents.Entries(index)
        Return PreviewTarget.ForItem(IO.Path.Combine(_contents.Path, entry.Name), entry.IsDirectory, entry.Size, entry.LastWriteTimeUtc, extensions,
                                     isCloudOnly:=entry.IsCloudOnly, textExtensions:=textExtensions)
    End Function

    ''' <summary>
    ''' 文書を読み（場所ごとの関所を通して、UI スレッドの外で）、変換・URL の書き換え・サニタイズ（UI スレッドの外で）をして、ページに出す（04 §7）。
    ''' 外部の画像は、設定（プレビュー。既定は読み込まない。05 §3 の Q8。M2-28）のときだけ読み込む。読み込みの途中で選択が変わったら、結果は出さない。
    ''' </summary>
    Private Async Sub LoadPreview(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False)
        Dim path As String = target.Path
        _previewLoadingVersion = version
        Try
            ' 表示の時間を測る（01 §7.1。始点は読み込みの前〔選択後の待ちが終わった時点〕）
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim reader As New FileAttributesReader()
            ' クラウドのみのファイルは、利用者が「表示する（ダウンロードされます）」を押したときだけ読む（M2-37）
            Dim allowCloud As Boolean = AllowsCloudDownload(target)
            Dim work As Func(Of DocumentRead) = Function() DocumentReader.Read(path, reader, PreviewMaxBytes, allowCloudDownload:=allowCloud)
            ' 押して始めたダウンロードは、プレビューの 5 秒で打ち切らず、同じ場所のほかの読み込みも塞がない（M2 のレビュー）
            Dim result As GateResult(Of DocumentRead) =
                Await If(allowCloud, AppServices.PreviewReads.RunLongAsync(path, work, ReadGate.LongReadTimeout), AppServices.PreviewReads.RunAsync(path, work))
            Dim readMilliseconds As Double = RenderTiming.Since(started)
            If IsDisposed OrElse version <> _previewVersion Then Return
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    If KeepPreviewOnReload(version, path, Nothing) Then Return
                    ShowPreviewNotice(version, "時間内に読めませんでした（ネットワークの場所が応答しません）。", retry:=True)
                    Return
                Case GateOutcome.Busy
                    ' 同じ場所への前の読み込みが、まだ返っていない（待たずに知らせる。02 §6.1）
                    If KeepPreviewOnReload(version, path, ReloadFailureKind.Retry) Then Return
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            Dim read As DocumentRead = result.Value
            ' プレビューしないものは、理由を添えてファイル情報を出す（02 §6.1。クラウドのみなら「表示する〔ダウンロードされます〕」も。M2-37。ビューワで開くボタンは M2-39）
            Select Case read.Kind
                Case DocumentReadKind.TooLarge
                    ShowFileInfo(target, version, "大きいので、プレビューしません（" & SizeText.FormatTotal(read.Size) & "。プレビューは 1 MB まで）。", canOpen:=True, canOpenInViewer:=True)
                    Return
                Case DocumentReadKind.CloudOnly
                    ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
                    Return
                Case DocumentReadKind.NotText
                    ShowFileInfo(target, version, "文字のファイルではないので、プレビューしません。", canOpen:=True)
                    Return
                Case DocumentReadKind.NotFile
                    ShowPreviewNotice(version, "ファイルではないので、プレビューしません。")
                    Return
            End Select
            Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
            Dim externalImages As Boolean = _previewExternalImages
            Dim converting As Long = Stopwatch.GetTimestamp()
            Dim html As String = Await Task.Run(Function() MarkdownConverter.ToSafeHtml(read.Text, path, allowExternalImages:=externalImages, hardLineBreaks:=hardLineBreaks))
            Dim convertMilliseconds As Double = RenderTiming.Since(converting)
            If IsDisposed OrElse version <> _previewVersion Then Return
            ' 本文が参照する画像の判定（UNC の共有）に使うので、ページに出す前に設定する
            _previewFiles.DocumentPath = path
            _previewPage.Show(html, New RenderTiming(path, started, readMilliseconds, convertMilliseconds), keepScroll)
            _previewStamp = New FileStamp(read.Size, read.LastWriteTimeUtc)
        Catch ex As DocumentTooComplexException
            ShowPreviewNotice(version, "入れ子が深すぎるので、表示できません。")
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューで読めなかった: " & path & "（" & ex.GetType().Name & "）")
            If IsDisposed OrElse KeepPreviewOnReload(version, path, AutoReload.Classify(ex)) Then Return
            ShowPreviewNotice(version, "読めませんでした。" & DocumentReader.FailureText(ex, path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった: " & path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        Finally
            If _previewLoadingVersion = version Then _previewLoadingVersion = 0
        End Try
    End Sub

    ''' <summary>
    ''' テキスト・コードを出す（02 §6.1・§6.2。M2-32）。先頭 1MB までを読み（場所ごとの関所を通して、UI スレッドの外で）、改行をそろえて行を数え（UI スレッドの
    ''' 外で）、ページに渡す。強調表示の言語は拡張子で決め、256KB を超えたら色を付けない（ページの描画で、次の選択の表示を遅らせないため）。読み込みの途中で
    ''' 選択が変わったら、結果は出さない。
    ''' </summary>
    Private Async Sub LoadTextPreview(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False)
        Dim path As String = target.Path
        _previewLoadingVersion = version
        Try
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim reader As New FileAttributesReader()
            Dim allowCloud As Boolean = AllowsCloudDownload(target)
            Dim work As Func(Of DocumentRead) = Function() DocumentReader.ReadHead(path, reader, TextPreview.MaxBytes, allowCloudDownload:=allowCloud)
            ' 押して始めたダウンロードは、プレビューの 5 秒で打ち切らず、同じ場所のほかの読み込みも塞がない（M2 のレビュー）
            Dim result As GateResult(Of DocumentRead) =
                Await If(allowCloud, AppServices.PreviewReads.RunLongAsync(path, work, ReadGate.LongReadTimeout), AppServices.PreviewReads.RunAsync(path, work))
            Dim readMilliseconds As Double = RenderTiming.Since(started)
            If IsDisposed OrElse version <> _previewVersion Then Return
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    If KeepPreviewOnReload(version, path, Nothing) Then Return
                    ShowPreviewNotice(version, "時間内に読めませんでした（ネットワークの場所が応答しません）。", retry:=True)
                    Return
                Case GateOutcome.Busy
                    If KeepPreviewOnReload(version, path, ReloadFailureKind.Retry) Then Return
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            Dim read As DocumentRead = result.Value
            Select Case read.Kind
                Case DocumentReadKind.CloudOnly
                    ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
                    Return
                Case DocumentReadKind.NotText
                    ShowFileInfo(target, version, "文字のファイルではないので、プレビューしません。", canOpen:=True)
                    Return
                Case DocumentReadKind.NotFile
                    ShowPreviewNotice(version, "ファイルではないので、プレビューしません。")
                    Return
            End Select
            Dim preparing As Long = Stopwatch.GetTimestamp()
            Dim prepared As Tuple(Of String, Integer) = Await Task.Run(
                Function()
                    Dim normalized As String = TextPreview.NormalizeNewlines(read.Text)
                    Return Tuple.Create(normalized, TextPreview.CountLines(normalized))
                End Function)
            Dim prepareMilliseconds As Double = RenderTiming.Since(preparing)
            If IsDisposed OrElse version <> _previewVersion Then Return
            Dim text As String = prepared.Item1
            Dim language As String = TextPreview.HighlightLanguage(path, text.Length)
            Dim highlightSkipped As Boolean = language Is Nothing AndAlso TextPreview.LanguageFor(path) IsNot Nothing
            _previewFiles.DocumentPath = Nothing
            _previewPage.ShowText(text, language, TextPreview.Describe(read.EncodingName, prepared.Item2), TextPreview.NoteFor(read.Truncated, read.Size, highlightSkipped),
                                  New RenderTiming(path, started, readMilliseconds, prepareMilliseconds), keepScroll)
            _previewStamp = New FileStamp(read.Size, read.LastWriteTimeUtc)
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューで読めなかった: " & path & "（" & ex.GetType().Name & "）")
            If IsDisposed OrElse KeepPreviewOnReload(version, path, AutoReload.Classify(ex)) Then Return
            ShowPreviewNotice(version, "読めませんでした。" & DocumentReader.FailureText(ex, path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった: " & path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        Finally
            If _previewLoadingVersion = version Then _previewLoadingVersion = 0
        End Try
    End Sub

    ''' <summary>
    ''' フォルダを選んだときのプレビュー（02 §6.1。M2-36）。中身を読み（場所ごとの関所を通して、UI スレッドの外で）、README.md があれば（設定で OFF に
    ''' できる）Markdown として出す（本文の画像・リンクは README の場所から解く）。README がない・クラウドのみ・読めない（大きい・文字でない・時間切れなど）
    ''' ときは、中身の一覧（一覧と同じ順の先頭 100 件）を出す（04 §9）。中身を読めなかったときは知らせを出す。
    ''' </summary>
    Private Async Sub LoadFolderPreview(target As PreviewTarget, version As Integer, Optional keepScroll As Boolean = False)
        Dim path As String = target.Path
        Try
            Dim started As Long = Stopwatch.GetTimestamp()
            Dim showHidden As Boolean = AppServices.Settings.Explorer.ShowHidden
            Dim enumerator As IDirectoryEnumerator = _enumerator
            Dim listing As GateResult(Of FolderContents) =
                Await AppServices.PreviewReads.RunAsync(path, Function() FolderContents.Load(enumerator, path, showHidden, Threading.CancellationToken.None))
            If IsDisposed OrElse version <> _previewVersion Then Return
            Select Case listing.Outcome
                Case GateOutcome.TimedOut
                    ShowPreviewNotice(version, "時間内にフォルダを読めませんでした（ネットワークの場所が応答しません）。", retry:=True)
                    Return
                Case GateOutcome.Busy
                    ShowPreviewNotice(version, "確認中です（この場所への前の読み込みが、まだ終わっていません）。", retry:=True)
                    Return
            End Select
            Dim entries As IReadOnlyList(Of FileEntry) = listing.Value.Entries
            Dim readme As FileEntry = If(AppServices.Settings.Preview.ShowFolderReadme, FolderPreview.FindReadme(entries), Nothing)
            ' クラウドのみの README は読まない（ダウンロードさせない。04 §9）
            If readme IsNot Nothing AndAlso Not readme.IsCloudOnly Then
                Dim readmePath As String = IO.Path.Combine(path, readme.Name)
                Dim read As DocumentRead = Await ReadReadmeAsync(readmePath)
                If IsDisposed OrElse version <> _previewVersion Then Return
                If read IsNot Nothing Then
                    Dim readMilliseconds As Double = RenderTiming.Since(started)
                    Dim hardLineBreaks As Boolean = AppServices.Settings.Viewer.HardLineBreaks
                    Dim externalImages As Boolean = _previewExternalImages
                    Dim converting As Long = Stopwatch.GetTimestamp()
                    Dim html As String = Nothing
                    Try
                        html = Await Task.Run(Function() MarkdownConverter.ToSafeHtml(read.Text, readmePath, allowExternalImages:=externalImages, hardLineBreaks:=hardLineBreaks))
                    Catch ex As DocumentTooComplexException
                        ' 入れ子が深すぎる README は、中身の一覧にする
                        AppServices.Log.Write(LogLevel.Info, "プレビューで README を変換できなかった（入れ子が深すぎる）: " & readmePath)
                    End Try
                    If IsDisposed OrElse version <> _previewVersion Then Return
                    If html IsNot Nothing Then
                        _previewFiles.DocumentPath = readmePath
                        _previewPage.Show(html, New RenderTiming(readmePath, started, readMilliseconds, RenderTiming.Since(converting)), keepScroll)
                        Return
                    End If
                End If
            End If
            _previewFiles.DocumentPath = Nothing
            _previewPage.ShowFolder(FolderPreview.ListFor(path, entries), New RenderTiming(path, started, RenderTiming.Since(started), 0), keepScroll)
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            ' 見つからない・アクセス拒否・切断など（想定内）
            AppServices.Log.Write(LogLevel.Info, "プレビューでフォルダを読めなかった: " & path & "（" & ex.GetType().Name & "）")
            ShowPreviewNotice(version, "フォルダを読めませんでした。" & DocumentReader.FailureText(ex, path), retry:=True)
        Catch ex As Exception
            ' 想定外（記録して知らせる。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューを出せなかった: " & path, ex)
            ShowPreviewNotice(version, "プレビューを出せませんでした（ログを確認してください）。")
        End Try
    End Sub

    ''' <summary>
    ''' フォルダの README を読む（場所ごとの関所を通して）。読めない（時間切れ・前の読み込みが返っていない・大きい・文字でない・見つからない・アクセス拒否など）
    ''' ・空のときは Nothing（呼び出し側は中身の一覧を出す）。
    ''' </summary>
    Private Shared Async Function ReadReadmeAsync(readmePath As String) As Task(Of DocumentRead)
        Try
            Dim reader As New FileAttributesReader()
            Dim result As GateResult(Of DocumentRead) =
                Await AppServices.PreviewReads.RunAsync(readmePath, Function() DocumentReader.Read(readmePath, reader, PreviewMaxBytes, allowCloudDownload:=False))
            If result.Outcome <> GateOutcome.Completed OrElse result.Value.Kind <> DocumentReadKind.Read Then Return Nothing
            ' 空・空白だけの README は出さない（中身の一覧にする）
            If Not FolderPreview.ShowsReadme(result.Value.Text) Then Return Nothing
            Return result.Value
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            AppServices.Log.Write(LogLevel.Info, "プレビューで README を読めなかった: " & readmePath & "（" & ex.GetType().Name & "）")
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' 画像を出す（02 §6.2。M2-33）。表示中のファイル自体の URL を発行し、ページが <c>&lt;img&gt;</c> で読む（配信は場所ごとの関所を通して、UI スレッドの
    ''' 外で読む。<see cref="LocalFileServer"/>）。クラウドのみ（一覧・索引の属性）・64MB を超える画像は読まず、理由を添えてファイル情報を出す
    ''' （配信の側でも、読む前に属性を見直して断る）。
    ''' </summary>
    Private Sub ShowImagePreview(target As PreviewTarget, version As Integer)
        Dim allowCloud As Boolean = AllowsCloudDownload(target)
        If target.IsCloudOnly AndAlso Not allowCloud Then
            ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
            Return
        End If
        If target.Size > ImagePreview.MaxBytes Then
            ShowFileInfo(target, version, ImagePreview.TooLargeNote(target.Size), canOpen:=True)
            Return
        End If
        _previewFiles.DocumentPath = Nothing
        ForgetFailedView(target.Path)
        Dim url As String = _previewFiles.View.Issue(target.Path, allowCloud)
        _previewPage.ShowImage(url, ImagePreview.Describe(target.Path, target.Size), ImagePreview.HasPixelSize(target.Path),
                               New RenderTiming(target.Path, Stopwatch.GetTimestamp(), 0, 0))
        ' 表示した版（一覧の値。自動リロードなら、読み直しを決めたときに確かめた属性から作り直した対象の値。M2-44a）
        _previewStamp = New FileStamp(target.Size, target.LastWriteTimeUtc)
    End Sub

    ''' <summary>
    ''' PDF を出す（02 §6.2。M2-34）。表示中のファイル自体の URL を発行して WebView2 をそこへ遷移させ、内蔵のビューアで出す（配信は場所ごとの関所を
    ''' 通して、UI スレッドの外で読む）。クラウドのみ（一覧・索引の属性）・256MB を超える PDF は読まず、理由を添えてファイル情報を出す。ほかのものを
    ''' 出すときは、ページが入れ物へ戻る（<see cref="MarkdownPage.TemplateUri"/>）。
    ''' </summary>
    Private Sub ShowPdfPreview(target As PreviewTarget, version As Integer)
        Dim allowCloud As Boolean = AllowsCloudDownload(target)
        If target.IsCloudOnly AndAlso Not allowCloud Then
            ShowFileInfo(target, version, FileInfoView.CloudOnlyNote, canOpen:=True, canDownload:=target.CanShowCloudOnly)
            Return
        End If
        If target.Size > PdfPreview.MaxBytes Then
            ShowFileInfo(target, version, PdfPreview.TooLargeNote(target.Size), canOpen:=True)
            Return
        End If
        _previewFiles.DocumentPath = Nothing
        ForgetFailedView(target.Path)
        Dim url As String = _previewFiles.View.Issue(target.Path, allowCloud)
        _previewPage.ShowDocument(url, New RenderTiming(target.Path, Stopwatch.GetTimestamp(), 0, 0))
        _previewStamp = New FileStamp(target.Size, target.LastWriteTimeUtc)
    End Sub

    ''' <summary>続けて読み込めなかったかを見るための、最後に読み込めなかった画像・PDF のパス（M2-33・M2-34）。</summary>
    Private _failedView As String

    ''' <summary>path と違うものの失敗は忘れる（画像・PDF を出すときに呼ぶ）。</summary>
    Private Sub ForgetFailedView(path As String)
        If Not String.Equals(_failedView, path, StringComparison.OrdinalIgnoreCase) Then _failedView = Nothing
    End Sub

    ''' <summary>
    ''' 出している画像・PDF を読み込めなかった。今の選択のものか（kind の種類で、選択が変わっていない）を確かめ、続けての失敗でなければ True を返す
    ''' （一時的な理由〔場所が応答しない・前の読み込みが返っていない〕もありうるので、選択の通知で出し直す。M2-29 の Markdown と同じ。同じものが続けて
    ''' 読み込めなかったとき〔壊れているなど〕は、フォルダの変更の監視の通知のたびに読み直してちらつかないように、出し直さない。F5 では、いつでも出し直す）。
    ''' </summary>
    Private Function NoteViewFailure(kind As PreviewKind, ByRef isCurrent As Boolean) As Boolean
        isCurrent = Not IsDisposed AndAlso _shownTarget IsNot Nothing AndAlso _shownTarget.Kind = kind AndAlso _previewTarget.SameAs(_shownTarget)
        If Not isCurrent Then Return False
        Dim path As String = _shownTarget.Path
        AppServices.Log.Write(LogLevel.Info, "プレビューで" & If(kind = PreviewKind.Pdf, " PDF ", "画像") & "を読み込めなかった: " & path)
        If String.Equals(_failedView, path, StringComparison.OrdinalIgnoreCase) Then Return False
        _failedView = path
        Return True
    End Function

    ''' <summary>出している画像を、ページが読み込めなかった（M2-33。壊れている・読めない・場所が応答しないなど。ページは、その旨を出している）。</summary>
    Private Sub OnPreviewImageFailed()
        Dim isCurrent As Boolean
        If Not NoteViewFailure(PreviewKind.Image, isCurrent) Then Return
        _previewRetry = True
        _shownTarget = Nothing
    End Sub

    ''' <summary>出している PDF を読み込めなかった（M2-34。読めない・ほかのアプリが使用中・場所が応答しないなど）。知らせを出す。</summary>
    Private Sub OnPreviewDocumentFailed()
        Dim isCurrent As Boolean
        Dim retry As Boolean = NoteViewFailure(PreviewKind.Pdf, isCurrent)
        If Not isCurrent Then Return
        ShowPreviewNotice(_previewVersion, "PDF を表示できませんでした（読めない、ほかのアプリが使用中、場所が応答しない、など）。F5 で読み直します。", retry)
    End Sub

    ''' <summary>
    ''' 今の読み込みのときだけ、知らせを出す（本文の画像の判定の基準は外す）。retry は一時的な失敗のとき True（同じ項目を選んだままでも、次の選択の通知で
    ''' 読み直す）。
    ''' </summary>
    Private Sub ShowPreviewNotice(version As Integer, text As String, Optional retry As Boolean = False)
        If IsDisposed OrElse version <> _previewVersion OrElse _previewPage Is Nothing Then Return
        _previewRetry = retry
        ' 一時的に読めなかったときは、出せていないことにする（同じ項目へ戻したときにも、また読む）
        If retry Then _shownTarget = Nothing
        _previewFiles.DocumentPath = Nothing
        _previewStamp = Nothing
        _previewPage.ShowNotice(text)
    End Sub

    ''' <summary>WebView2 ランタイムの入手方法のページを、既定のブラウザで開く（利用者が押したときだけ。アプリ自身は通信しない）。</summary>
    Private Async Sub PreviewRuntimeLink_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles PreviewRuntimeLink.LinkClicked
        Try
            Await ShellLauncher.OpenUrlAsync(WebViewEnvironment.RuntimeDownloadUrl, Handle)
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Warning, "WebView2 ランタイムのページを開けなかった", ex)
            If Not IsDisposed Then MessageLabel.Text = "ブラウザを開けませんでした: " & WebViewEnvironment.RuntimeDownloadUrl
        End Try
    End Sub

    ''' <summary>ウィンドウを閉じるときに、アイドルの待ちを外す（閉じた後に用意し始めないように）。</summary>
    Private Sub CancelPreviewInitialization()
        RemoveHandler Application.Idle, AddressOf InitializePreviewOnIdle
        ' 検索の空打ちの待ちも外す（閉じたウィンドウを、次のアイドルまで持ち続けない。M3-00d）
        RemoveHandler Application.Idle, AddressOf WarmUpSearchOnIdle
        ' 選択後の待ちも取り消す（閉じた後に出さない）
        _previewScheduler.Cancel()
    End Sub

    ' ---- 表示中のファイルの自動リロード（02 §7.4・§8、04 §4.4。M2-44a） ----

    ''' <summary>自動リロードするファイル（中身を出す種類のとき。UI スレッドで書き、監視のスレッドが知らせを絞るのに読む。Volatile で読み書きする）。</summary>
    Private _previewReloadPath As String

    ''' <summary>
    ''' 出している中身の版（大きさと更新日時。中身を出していない〔ファイル情報・知らせ・読み込み中〕なら Nothing）。知らせを受けたら、版が変わったときだけ
    ''' 読み直す（表示中のフォルダの監視は属性の変化も知らせるので、クラウドのみ⇔ローカルの切り替わりなどでは読み直さない）。
    ''' </summary>
    Private _previewStamp As FileStamp

    ''' <summary>自動リロードで始めた読み込みの版（その読み込みで読めなかったら、前の表示を残す）。</summary>
    Private _previewAutoVersion As Integer

    ''' <summary>Markdown・テキストを読み込んでいる版（読み込み中でなければ 0。その間は自動リロードを待たせる）。</summary>
    Private _previewLoadingVersion As Integer

    ''' <summary>知らせのまとめ（最後の知らせから 200ms 待つ）。</summary>
    Private ReadOnly _previewReloadDebounce As New ReloadDebounce()

    ''' <summary>読めなかったのでやり直した回数（知らせをまとめて読み始めるたびに 0 に戻す）。</summary>
    Private _previewReloadRetries As Integer

    ''' <summary>検索結果で表示した項目のフォルダの監視（1 つだけ。表示中のフォルダの監視で足りるときは張らない）。</summary>
    Private _previewWatcher As IO.FileSystemWatcher

    ''' <summary>プレビューの監視を張っている・張っている途中のフォルダ。</summary>
    Private _previewWatchFolder As String

    ''' <summary>プレビューの監視を張り直した回数（張っている間に替えた・やめたら、張り終えた監視を捨てる）。</summary>
    Private _previewWatchVersion As Integer

    ''' <summary>監視を張れなかったフォルダ（もう張りに行かない。多くなったら忘れる）。</summary>
    Private ReadOnly _previewWatchFailed As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>監視のエラーで張り直したフォルダと回数（続けば、張れなかった場所として扱う）。</summary>
    Private _previewWatchErrorFolder As String
    Private _previewWatchErrors As Integer

    ''' <summary>監視のエラーで張り直す回数の上限（同じフォルダで、これを超えたら張りに行かない）。</summary>
    Private Const MaxPreviewWatchErrors As Integer = 3

    ''' <summary>中身を出して自動リロードする種類（Markdown・テキスト・画像・PDF）。</summary>
    Private Shared Function IsReloadable(target As PreviewTarget) As Boolean
        Select Case target.Kind
            Case PreviewKind.Markdown, PreviewKind.Text, PreviewKind.Image, PreviewKind.Pdf
                Return True
        End Select
        Return False
    End Function

    ''' <summary>
    ''' 出すものに合わせて、知らせを受けるファイルを替える（04 §4.4）。フォルダ表示では、表示中のフォルダの監視の知らせを使い、新たに監視を張らない。検索結果では、
    ''' 表示した項目のフォルダが表示中のフォルダでなければ、そのフォルダの監視を 1 つだけ張る（選択後の待ちの後に呼ばれるので、↑↓ のたびには張り直さない。
    ''' 未接続のルートの中の項目〔読まない〕と、張れなかった場所では張らない）。
    ''' </summary>
    Private Sub WatchPreview(target As PreviewTarget)
        Dim path As String = If(IsReloadable(target), target.Path, Nothing)
        If Not String.Equals(path, _previewReloadPath, StringComparison.OrdinalIgnoreCase) Then
            Threading.Volatile.Write(_previewReloadPath, path)
            _previewReloadDebounce.Clear()
            PreviewReloadTimer.Stop()
        End If
        If path Is Nothing Then Return
        Dim folder As String = FolderPath.GetParent(path)
        If folder Is Nothing Then Return
        If Not IsShowingResults OrElse String.Equals(folder, _watchedPath, StringComparison.OrdinalIgnoreCase) Then
            StopPreviewWatching()
            Return
        End If
        If String.Equals(folder, _previewWatchFolder, StringComparison.OrdinalIgnoreCase) OrElse _previewWatchFailed.Contains(folder) Then Return
        StartPreviewWatching(folder)
    End Sub

    ''' <summary>folder の監視を張る（フォルダを開くので、UI スレッドの外で）。張れなかったら記録して、そのフォルダには、もう張りに行かない。</summary>
    Private Async Sub StartPreviewWatching(folder As String)
        StopPreviewWatching()
        ' 読み込みが返っていない（止まった）場所では張らない（フォルダを開く処理は取り消せないので、塞がれるスレッドを積み上げない。次の選択で張り直す。M3-00a）
        If AppServices.PreviewReads.IsStalled(folder) Then
            AppServices.Log.Write(LogLevel.Info, "プレビューの自動リロード: 場所が応答しないので、監視を張らない: " & folder)
            Return
        End If
        _previewWatchFolder = folder
        Dim version As Integer = _previewWatchVersion
        Dim watcher As IO.FileSystemWatcher
        Try
            watcher = Await Task.Run(Function() CreatePreviewWatcher(folder))
        Catch ex As Exception
            Dim expected As Boolean = LocationChecker.IsExpected(ex) OrElse TypeOf ex Is PlatformNotSupportedException
            AppServices.Log.Write(If(expected, LogLevel.Warning, LogLevel.Error), "プレビューの自動リロードで、フォルダを監視できない: " & folder, ex)
            If Not IsDisposed AndAlso version = _previewWatchVersion Then
                If _previewWatchFailed.Count >= 100 Then _previewWatchFailed.Clear()
                _previewWatchFailed.Add(folder)
                _previewWatchFolder = Nothing
            End If
            Return
        End Try
        If IsDisposed OrElse version <> _previewWatchVersion Then
            watcher.Dispose()
            Return
        End If
        _previewWatcher = watcher
        AppServices.Log.Write(LogLevel.Debug, "プレビュー: 変更の監視を張った: " & folder)
    End Sub

    ''' <summary>監視を作って有効にする（フォルダを開く。UI スレッドから呼ばない）。直下だけを、名前・大きさ・更新日時の変化で見る。</summary>
    Private Function CreatePreviewWatcher(folder As String) As IO.FileSystemWatcher
        Dim watcher As New IO.FileSystemWatcher(folder) With {
            .IncludeSubdirectories = False,
            .NotifyFilter = IO.NotifyFilters.FileName Or IO.NotifyFilters.LastWrite Or IO.NotifyFilters.Size,
            .InternalBufferSize = 64 * 1024}
        Try
            AddHandler watcher.Created, AddressOf PreviewWatcher_Changed
            AddHandler watcher.Deleted, AddressOf PreviewWatcher_Changed
            AddHandler watcher.Changed, AddressOf PreviewWatcher_Changed
            AddHandler watcher.Renamed, AddressOf PreviewWatcher_Changed
            AddHandler watcher.Error, AddressOf PreviewWatcher_Error
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch
            watcher.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>プレビューの監視をやめる。</summary>
    Private Sub StopPreviewWatching()
        _previewWatchVersion += 1
        If _previewWatcher IsNot Nothing Then
            _previewWatcher.Dispose()
            _previewWatcher = Nothing
        End If
        _previewWatchFolder = Nothing
    End Sub

    Private Sub PreviewWatcher_Changed(sender As Object, e As IO.FileSystemEventArgs)
        NotePreviewChange(e)
    End Sub

    ''' <summary>プレビューの監視が続けられなくなった（スレッドプール）。張り直し、表示中のファイルを確かめる（取りこぼした保存を拾う）。</summary>
    Private Sub PreviewWatcher_Error(sender As Object, e As IO.ErrorEventArgs)
        Dim watcher As IO.FileSystemWatcher = TryCast(sender, IO.FileSystemWatcher)
        AppServices.Log.Write(LogLevel.Warning, "プレビューの自動リロードの監視でエラー: " & If(watcher Is Nothing, "", watcher.Path), e.GetException())
        PostToUi(
            Sub()
                ' 張り終える前に起きたエラーは、張ろうとしているフォルダで見分ける
                Dim current As Boolean = sender Is _previewWatcher OrElse
                    (_previewWatcher Is Nothing AndAlso watcher IsNot Nothing AndAlso String.Equals(watcher.Path, _previewWatchFolder, StringComparison.OrdinalIgnoreCase))
                If IsDisposed OrElse Not current Then Return
                Dim folder As String = _previewWatchFolder
                StopPreviewWatching()
                If folder IsNot Nothing Then
                    If Not String.Equals(folder, _previewWatchErrorFolder, StringComparison.OrdinalIgnoreCase) Then
                        _previewWatchErrorFolder = folder
                        _previewWatchErrors = 0
                    End If
                    _previewWatchErrors += 1
                    If _previewWatchErrors > MaxPreviewWatchErrors Then
                        AppServices.Log.Write(LogLevel.Warning, "プレビューの自動リロードの監視でエラーが続くので、このフォルダは監視しない: " & folder)
                        _previewWatchFailed.Add(folder)
                    Else
                        StartPreviewWatching(folder)
                    End If
                End If
                SchedulePreviewReload()
            End Sub)
    End Sub

    ''' <summary>フォルダの変更の知らせ（スレッドプール。表示中のフォルダの監視・プレビューの監視から）。表示中のファイルに関わるものだけを、UI スレッドでまとめる。</summary>
    Private Sub NotePreviewChange(e As IO.FileSystemEventArgs)
        Dim renamed As IO.RenamedEventArgs = TryCast(e, IO.RenamedEventArgs)
        If Not AutoReload.Touches(Threading.Volatile.Read(_previewReloadPath), e.FullPath, If(renamed Is Nothing, Nothing, renamed.OldFullPath)) Then Return
        PostToUi(AddressOf SchedulePreviewReload)
    End Sub

    ''' <summary>読み直しを予約する（最後の知らせから 200ms 後。知らせが続いても、最初の知らせから 2 秒で読む）。</summary>
    Private Sub SchedulePreviewReload()
        If IsDisposed OrElse _previewReloadPath Is Nothing Then Return
        Dim now As Long = ReloadClock()
        _previewReloadDebounce.Notify(now)
        PreviewReloadTimer.Stop()
        PreviewReloadTimer.Interval = Math.Max(1, _previewReloadDebounce.DelayUntilDue(now))
        PreviewReloadTimer.Start()
    End Sub

    ''' <summary>
    ''' まとめた知らせを読む。中身を出しているとき（版を覚えている）だけ、版を確かめ（場所ごとの関所を通して、UI スレッドの外で）、変わっていたら見えている位置を
    ''' 保って読み直す。読み込み中なら、終わるまで待つ。選択後の待ちの間（別の項目へ移る途中）なら読まない。
    ''' </summary>
    Private Async Sub PreviewReloadTimer_Tick(sender As Object, e As EventArgs) Handles PreviewReloadTimer.Tick
        Try
            PreviewReloadTimer.Stop()
            Dim wait As Integer = _previewReloadDebounce.DelayUntilDue(ReloadClock())
            If wait < 0 Then Return
            If wait > 0 Then
                PreviewReloadTimer.Interval = wait
                PreviewReloadTimer.Start()
                Return
            End If
            If _previewLoadingVersion <> 0 Then
                PreviewReloadTimer.Interval = AutoReload.QuietMilliseconds
                PreviewReloadTimer.Start()
                Return
            End If
            _previewReloadDebounce.Clear()
            _previewReloadRetries = 0
            Dim target As PreviewTarget = _shownTarget
            Dim path As String = _previewReloadPath
            Dim shown As FileStamp = _previewStamp
            If IsDisposed OrElse Not _previewReady OrElse target Is Nothing OrElse path Is Nothing OrElse shown Is Nothing OrElse
               Not String.Equals(target.Path, path, StringComparison.OrdinalIgnoreCase) OrElse Not _previewTarget.SameAs(target) Then Return
            Dim version As Integer = _previewVersion
            Dim current As FileEntry = Nothing
            Try
                Dim reader As New FileAttributesReader()
                Dim result As GateResult(Of FileEntry) = Await AppServices.PreviewReads.RunAsync(path, Function() reader.GetEntry(path))
                If IsDisposed OrElse version <> _previewVersion Then Return
                If result.Outcome = GateOutcome.Completed Then
                    current = result.Value
                    ' 中身の変わらない知らせ（属性だけの変化など）
                    If FileStamp.For(current).SameAs(shown) Then Return
                End If
            Catch ex As Exception When LocationChecker.IsExpected(ex)
                ' 見つからないなど。読み直して、その旨を出す
                If IsDisposed OrElse version <> _previewVersion Then Return
            End Try
            AutoReloadPreview(current)
        Catch ex As Exception
            ' 想定外（記録する。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, "プレビューの自動リロードに失敗した", ex)
        End Try
    End Sub

    ''' <summary>
    ''' 表示中のものを、見えている位置を保って読み直す（自動リロード）。entry は確かめた項目（わからなければ Nothing）で、あれば、その大きさ・更新日時・
    ''' クラウドのみかで出すものを作り直す（画像・PDF は一覧の値で大きさの上限・クラウドのみを判定するため）。版（_previewStamp）は、
    ''' 中身を出せたときに進める（読めずに前の表示を残したときは、前の版のまま。次の知らせで、また読みに行く）。
    ''' </summary>
    Private Sub AutoReloadPreview(entry As FileEntry)
        Dim target As PreviewTarget = _previewTarget
        If entry IsNot Nothing AndAlso Not entry.IsDirectory Then
            Dim refreshed As PreviewTarget = PreviewTarget.ForItem(target.Path, False, entry.Size, entry.LastWriteTimeUtc, AppServices.Settings.General.MarkdownExtensions,
                                                                   isCloudOnly:=entry.IsCloudOnly, textExtensions:=AppServices.Settings.Preview.TextExtensions)
            If refreshed.SameAs(target) Then target = refreshed
        End If
        AppServices.Log.Write(LogLevel.Debug, "プレビュー: 表示中のファイルが変わったので読み直す: " & target.Path)
        _previewRetry = False
        _previewVersion += 1
        _previewAutoVersion = _previewVersion
        _previewTarget = target
        ShowPreviewTarget(target, _previewVersion, keepScroll:=True)
    End Sub

    ''' <summary>
    ''' 自動リロードの読み込みで読めなかったときに、前の表示を残すか（02 §7.4）。kind が Retry（共有違反など）なら、間を置いてやり直しを予約して True。
    ''' Nothing（応答しない場所）なら、何もせずに True。それ以外（見つからない・やり直しても変わらない）と、自動リロードでない読み込みは False（知らせを出す）。
    ''' </summary>
    Private Function KeepPreviewOnReload(version As Integer, path As String, kind As ReloadFailureKind?) As Boolean
        If version <> _previewAutoVersion OrElse version <> _previewVersion Then Return False
        If Not kind.HasValue Then
            AppServices.Log.Write(LogLevel.Info, "プレビューの自動リロードで、時間内に読めなかったので、前の表示を残す: " & path)
            Return True
        End If
        If kind.Value <> ReloadFailureKind.Retry Then Return False
        RetryPreviewReload(version, path)
        Return True
    End Function

    ''' <summary>間を置いて、<see cref="AutoReload.RetryCount"/> 回までやり直す。だめなら前の表示を残す。待つ間に別の読み込みが始まったら、やり直さない。</summary>
    Private Async Sub RetryPreviewReload(version As Integer, path As String)
        If _previewReloadRetries >= AutoReload.RetryCount Then
            AppServices.Log.Write(LogLevel.Info, "プレビューの自動リロードで、やり直しても読めなかったので、前の表示を残す: " & path)
            Return
        End If
        _previewReloadRetries += 1
        Await Task.Delay(AutoReload.RetryDelayMilliseconds)
        If IsDisposed OrElse version <> _previewVersion OrElse _shownTarget Is Nothing OrElse Not _previewTarget.SameAs(_shownTarget) Then Return
        AutoReloadPreview(Nothing)
    End Sub

    ''' <summary>単調に増える時計の値（ミリ秒）。</summary>
    Private Shared Function ReloadClock() As Long
        Return Stopwatch.GetTimestamp() \ (Stopwatch.Frequency \ 1000)
    End Function

End Class
