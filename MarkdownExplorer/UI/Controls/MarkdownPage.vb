Imports System.Globalization
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview
Imports MarkdownExplorer.Core.Search
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' プレビュー・ビューワのページ（<c>Assets/web/template.html</c>・<c>app.js</c>）とのやり取り（04 §7、M2-19）。本文・知らせをページへ送る。
''' ページの準備ができた（<c>ready</c>）ときは、最後に送った内容を送り直す（最初の読み込みと、描画のプロセスが止まって読み直した後。M2-03）。
''' ページからのメッセージは、送り元がアプリの資産のときだけ受け付ける（04 §7）。本文の表示にかかった時間を Debug の記録に残す（01 §7.1。M2-19a）。
''' PDF は、WebView2 を表示中のファイル自体の URL へ遷移させて出し、ほかのものを出すときは入れ物へ戻ってから送る（M2-34）。
''' UI スレッドで使う。
''' </summary>
Friend NotInheritable Class MarkdownPage

    Private ReadOnly _core As CoreWebView2
    Private ReadOnly _name As String

    ''' <summary>最後に送った内容（ページの準備ができたときに送り直す）。</summary>
    Private _current As String

    ''' <summary>
    ''' 最後に送った本文が、簡易編集の描画か（M4-54a。ページの準備ができたときは送り直さず、<see cref="EditPageReloaded"/> でホストに描き直してもらう。
    ''' 打った文字は描き直さないので、送った HTML と目印は打つ前のものになっているため。04 §7.4）。
    ''' </summary>
    Private _currentIsEdit As Boolean

    ''' <summary>本文のスタイル（ページの準備ができたときに、独自 CSS・本文より先に送り直す。M4-14）。</summary>
    Private _look As String

    ''' <summary>独自 CSS（ページの準備ができたときに、本文より先に送り直す。M2-46）。</summary>
    Private _style As String

    ''' <summary>PDF 用の CSS（PDF 出力の印刷元だけ。ページの準備ができたときに、独自 CSS の後・本文の前に送り直す。M4-42）。</summary>
    Private _printStyle As String

    ''' <summary>最後に頼んだ PDF の準備（ページの準備ができたときに、本文の後に頼み直す。M4-42）と、その番号。</summary>
    Private _printPrep As String
    Private _printPrepId As Integer

    ''' <summary>ページ内検索の本文の文字を頼んで、まだ届いていない（ページの準備ができたときに、本文の後に頼み直す。M2-47）。</summary>
    Private _findTextRequested As Boolean

    ''' <summary>最後に送った本文の番号（ページの時間の報告と突き合わせる）。</summary>
    Private _sequence As Integer

    ''' <summary>最後に送った本文の時間の記録（まだ描き終えていない分）。</summary>
    Private _timing As RenderTiming

    ''' <summary>ページの準備ができた（ready）ことが、一度でもあったか。</summary>
    Private _readyReceived As Boolean

    ''' <summary>入れ物の読み込みの後、ready を待つ時間（これを過ぎても一度も来なければ記録する。ふだんは 1 秒もかからない。M4-361）。</summary>
    Private Const ReadyWaitMilliseconds As Integer = 15000

    ''' <summary>ready が来ないことの見張り（<see cref="WatchForReady"/>）を、もう始めたか（最初の読み込みの 1 回だけ見る）。</summary>
    Private _readyWatched As Boolean

    ''' <summary>本文の入れ物（テンプレート）を出している・読み込んでいる（False なら、PDF などの文書へ遷移している。M2-34）。</summary>
    Private _onTemplate As Boolean = True

    ''' <summary>文書から入れ物へ戻る遷移を始めた（その後の ready は、描画のプロセスの読み直しではないので、時間の記録を捨てない）。</summary>
    Private _returningToTemplate As Boolean

    ''' <summary>
    ''' 遷移して出している文書の URL の、トークンまでの部分（<c>https://view…/&lt;トークン&gt;/</c>。遷移の URL と比べる）と、その時間の記録（M2-34）。
    ''' </summary>
    Private _documentPrefix As String
    Private _documentTiming As RenderTiming

    ''' <summary>今の文書への遷移の番号（NavigationStarting で覚え、NavigationCompleted で突き合わせる）。</summary>
    Private _documentNavigationId As ULong
    Private _documentNavigating As Boolean

    ''' <param name="core">ページを表示する WebView2（守り〔<see cref="WebViewGuard"/>〕を付けたもの）。</param>
    ''' <param name="name">記録に書く名前（「プレビュー」など）。</param>
    Friend Sub New(core As CoreWebView2, name As String)
        If core Is Nothing Then Throw New ArgumentNullException(NameOf(core))
        _core = core
        _name = name
        ' ページからのメッセージの入口は Try で囲む（受けた側の例外が、記録されずに消えないように。M4-287。B-MD-06）
        AddHandler core.WebMessageReceived,
            Sub(sender, e)
                Try
                    OnWebMessageReceived(sender, e)
                Catch ex As Exception
                    AppServices.Log.Write(LogLevel.Error, _name & ": ページからのメッセージの処理で想定外の例外", ex)
                Finally
                    ' 大きいメッセージの解析結果を、次のメッセージまで持たない
                    PageMessages.ReleaseParsed()
                End Try
            End Sub
        AddHandler core.NavigationStarting, AddressOf OnNavigationStarting
        AddHandler core.NavigationCompleted, AddressOf OnNavigationCompleted
    End Sub

    ''' <summary>
    ''' 本文の入れ物（テンプレート）の URL（<see cref="PageTemplates.UriFor"/>）。文書（PDF）を出した後に、ほかのものを出すときは、ここへ戻ってから送る（M2-34）。
    ''' </summary>
    Friend Property TemplateUri As String

    ''' <summary>
    ''' 入れ物（テンプレート）を替える（外部の画像の設定を変えたとき。CSP は読み込んだ後に変えられないので、読み直す。M3-38・07 §1 #127）。
    ''' 入れ物を出していれば、すぐ新しい入れ物へ移る（準備ができたら、今の独自 CSS と本文を送り直す。文書〔PDF〕から戻るときと同じ流れ。移る間に送った
    ''' ものも、送り直しで届く）。文書を出していれば、戻るときに新しい入れ物へ戻る。
    ''' </summary>
    Friend Sub ChangeTemplate(uri As String)
        If String.IsNullOrEmpty(uri) Then Throw New ArgumentException("入れ物の URL が空です。", NameOf(uri))
        If String.Equals(uri, TemplateUri, StringComparison.Ordinal) Then Return
        TemplateUri = uri
        If Not _onTemplate Then Return
        _returningToTemplate = True
        Try
            _core.Navigate(TemplateUri)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is ObjectDisposedException
            AppServices.Log.Write(LogLevel.Debug, _name & ": 新しい入れ物へ移れなかった（" & ex.GetType().Name & "）")
        End Try
    End Sub

    ''' <summary>
    ''' 文書（PDF）を出す（02 §6.2。M2-34）。url は表示中のファイル自体の URL（遷移を守りが許すもの）。WebView2 をその URL へ遷移させ、内蔵のビューアで出す。
    ''' 読み込めたら timing の時間を記録し、読み込めなかったら <see cref="DocumentFailed"/> を呼ぶ。この後にほかのものを出すと、入れ物へ戻る。
    ''' </summary>
    Friend Sub ShowDocument(url As String, Optional timing As RenderTiming = Nothing)
        If url Is Nothing OrElse Not url.StartsWith(VirtualHosts.ViewOrigin, StringComparison.OrdinalIgnoreCase) Then
            Throw New ArgumentException("表示中のファイル自体の URL ではありません。", NameOf(url))
        End If
        _sequence = If(_sequence = Integer.MaxValue, 1, _sequence + 1)
        _timing = Nothing
        _current = Nothing
        _onTemplate = False
        _returningToTemplate = False
        Dim slash As Integer = url.IndexOf("/"c, VirtualHosts.ViewOrigin.Length)
        _documentPrefix = If(slash < 0, url, url.Substring(0, slash + 1))
        _documentTiming = timing
        _documentNavigating = False
        Try
            _core.Navigate(url)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is ObjectDisposedException
            AppServices.Log.Write(LogLevel.Debug, _name & ": 文書へ遷移できなかった（" & ex.GetType().Name & "）")
            If DocumentFailed IsNot Nothing Then DocumentFailed.Invoke()
        End Try
    End Sub

    ''' <summary>
    ''' 本文（サニタイズ済みの HTML）を出す。timing を渡すと、描き終えたときに時間を Debug の記録に残す。keepScroll は、同じ文書を描き直すとき True
    ''' （見えている位置を保つ。ページ全体は読み直さない。04 §7 の「再描画」。M2-25）。fragment は、描いた後にスクロールする見出し（リンクの # の後。M2-40）。
    ''' </summary>
    Friend Sub Show(html As String, Optional timing As RenderTiming = Nothing, Optional keepScroll As Boolean = False, Optional fragment As String = Nothing)
        _sequence = If(_sequence = Integer.MaxValue, 1, _sequence + 1)
        _timing = timing
        Post(PageMessages.Render(html, _sequence, keepScroll, fragment))
    End Sub

    ''' <summary>
    ''' 簡易編集の本文（編集用の変換の HTML）を出す（02 §7.7、04 §7.4。M4-54）。token は目印（ページは、目印の合うランを直せるようにする）、shift は
    ''' 置き換えで行がずれる分（keepScroll のとき、ページが位置を保つ目印の行を直す）。
    ''' </summary>
    Friend Sub ShowEdit(html As String, token As String, Optional timing As RenderTiming = Nothing, Optional keepScroll As Boolean = False,
                        Optional shift As Core.Editing.LineShift = Nothing)
        _sequence = If(_sequence = Integer.MaxValue, 1, _sequence + 1)
        _timing = timing
        Post(PageMessages.Render(html, _sequence, keepScroll, Nothing, token, shift))
        _currentIsEdit = True
    End Sub

    ''' <summary>
    ''' 簡易編集のメッセージ（本文を替えないもの）を送る（入れ物を出していないとき・準備の前・入れ物へ戻る途中は送らない。送り直しもしない）。送ったら True。
    ''' </summary>
    Friend Function SendEdit(message As String) As Boolean
        If Not _onTemplate OrElse Not _readyReceived OrElse _returningToTemplate Then Return False
        Send(message)
        Return True
    End Function

    ''' <summary>
    ''' テキスト・コードを出す（02 §6.1。M2-32）。text は改行を LF にそろえたもの、language は強調表示の言語（Nothing なら色を付けない）、info は見出しの文、
    ''' note は添える文。timing・keepScroll は <see cref="Show"/> と同じ。
    ''' </summary>
    Friend Sub ShowText(text As String, language As String, info As String, note As String, Optional timing As RenderTiming = Nothing, Optional keepScroll As Boolean = False)
        _sequence = If(_sequence = Integer.MaxValue, 1, _sequence + 1)
        _timing = timing
        Post(PageMessages.Text(text, language, info, note, _sequence, keepScroll))
    End Sub

    ''' <summary>
    ''' 画像を出す（02 §6.2。M2-33）。url は表示中のファイル自体の URL、info は見出しの文、pixelSize は幅と高さを足すか。timing は <see cref="Show"/> と
    ''' 同じ（ページが画像を読み込んで描いた後に記録する）。読み込めなかったときは <see cref="ImageFailed"/> を呼ぶ。
    ''' </summary>
    Friend Sub ShowImage(url As String, info As String, pixelSize As Boolean, Optional timing As RenderTiming = Nothing)
        _sequence = If(_sequence = Integer.MaxValue, 1, _sequence + 1)
        _timing = timing
        Post(PageMessages.Image(url, info, pixelSize, _sequence))
    End Sub

    ''' <summary>フォルダの中身の一覧を出す（02 §6.1。M2-36）。timing・keepScroll は <see cref="Show"/> と同じ。</summary>
    Friend Sub ShowFolder(view As FolderPreview, Optional timing As RenderTiming = Nothing, Optional keepScroll As Boolean = False)
        _sequence = If(_sequence = Integer.MaxValue, 1, _sequence + 1)
        _timing = timing
        Post(PageMessages.Folder(view, _sequence, keepScroll))
    End Sub

    ''' <summary>
    ''' 出している本文の見出し（id）へスクロールする（目次パネル。M2-41）。本文を変えないので、最後に送った内容（準備ができたときに送り直すもの）は
    ''' 変えない。文書（PDF）を出しているときは送らない。
    ''' </summary>
    Friend Sub ScrollToHeading(id As String)
        If Not _onTemplate OrElse String.IsNullOrEmpty(id) Then Return
        Send(PageMessages.ScrollTo(id))
    End Sub

    ''' <summary>表示できないときの知らせを出す（文字だけ）。</summary>
    Friend Sub ShowNotice(text As String)
        _timing = Nothing
        Post(PageMessages.Notice(text))
    End Sub

    ''' <summary>ファイル情報を出す（02 §6.1。M2-30）。</summary>
    Friend Sub ShowFileInfo(view As FileInfoView)
        _timing = Nothing
        Post(PageMessages.FileInfo(view))
    End Sub

    ''' <summary>
    ''' 独自 CSS を差し込む（02 §7.4。M2-46。空なら外す）。本文の入れ物を出していて準備ができていれば、すぐ送る。そうでなければ、準備ができたときに送る
    ''' （入れ物を読み直したとき・文書〔PDF〕から戻ったときも、本文より先に送り直す）。
    ''' </summary>
    Friend Sub SetStyle(css As String)
        _style = PageMessages.Style(css)
        If _onTemplate AndAlso _readyReceived Then Send(_style)
    End Sub

    ''' <summary>
    ''' 本文のスタイル（02 §7.4。M4-14）を送る（前と同じなら送らない）。本文の入れ物を出していて準備ができていれば、すぐ送る。そうでなければ、準備ができたときに
    ''' 独自 CSS・本文より先に送る（入れ物を読み直したとき・文書〔PDF〕から戻ったときも）。
    ''' </summary>
    Friend Sub SetLook(style As MarkdownStyle)
        Dim message As String = PageMessages.Look(style)
        If String.Equals(message, _look, StringComparison.Ordinal) Then Return
        _look = message
        If _onTemplate AndAlso _readyReceived Then Send(_look)
    End Sub

    ''' <summary>
    ''' PDF 用の CSS を差し込む（PDF 出力の印刷元だけ。02 §7.6・04 §7.3。M4-42）。準備ができていればすぐ送り、そうでなければ準備ができたときに送る
    ''' （独自 CSS の後・本文の前）。
    ''' </summary>
    Friend Sub SetPrintStyle(css As String)
        _printStyle = PageMessages.PrintStyle(css)
        If _onTemplate AndAlso _readyReceived Then Send(_printStyle)
    End Sub

    ''' <summary>
    ''' PDF を作る前の準備を頼み、その番号を返す（M4-42）。本文を送った後に呼ぶ（本文がまだなければ、本文を送るまで頼まない）。ページが準備を終えたら
    ''' <see cref="PrintReady"/> を呼ぶ（最後に頼んだ番号だけ）。準備ができていなければ、準備ができたときに本文の後に頼む（描画のプロセスを読み直したときも
    ''' 頼み直す）。本文を出し直したときは、呼び出し側が頼み直す。
    ''' </summary>
    Friend Function RequestPrintPrep(expandDetails As Boolean, splitImages As Boolean, title As String) As Integer
        _printPrepId = If(_printPrepId = Integer.MaxValue, 1, _printPrepId + 1)
        _printPrep = PageMessages.PrintPrep(_printPrepId, expandDetails, splitImages, title)
        If _onTemplate AndAlso _readyReceived AndAlso _current IsNot Nothing Then Send(_printPrep)
        Return _printPrepId
    End Function

    ''' <summary>最後に送った本文の番号（ページ内検索で、ページが返した本文の文字と突き合わせる。M2-47）。</summary>
    Friend ReadOnly Property Sequence As Integer
        Get
            Return _sequence
        End Get
    End Property

    ''' <summary>今見えている先頭の行を待っている（届いたら、今の本文のものなら行を、そうでなければ 0 を入れる）。</summary>
    Private _topLine As TaskCompletionSource(Of Integer)

    ''' <summary>
    ''' 今見えている先頭の行（1 から）を、ページに尋ねる（外部エディタで、表示中の位置の行で開く。M2-54）。Markdown の本文を出していない・timeout ミリ秒のうちに
    ''' 返事がない・ページの準備ができていないときは 0。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Async Function RequestTopLineAsync(timeout As Integer) As Task(Of Integer)
        If Not _onTemplate OrElse Not _readyReceived OrElse _returningToTemplate Then Return 0
        If _topLine IsNot Nothing Then _topLine.TrySetResult(0)
        ' 返事を受けたハンドラの中で、待っている側の続きを動かさない（後に回す）
        Dim pending As New TaskCompletionSource(Of Integer)(TaskCreationOptions.RunContinuationsAsynchronously)
        _topLine = pending
        Send(PageMessages.TopLineRequest())
        Dim finished As Task = Await Task.WhenAny(pending.Task, Task.Delay(timeout))
        If _topLine Is pending Then _topLine = Nothing
        If finished IsNot pending.Task Then Return 0
        Return pending.Task.Result
    End Function

    ''' <summary>
    ''' ページ内検索（M2-47）。本文の文字を頼む（<see cref="FindTextReceived"/> で届く）。ページの準備がまだ・入れ物へ戻る途中なら、準備ができたときに
    ''' 本文の後に頼む（先に送っても、読み込み中のページには届かないため）。
    ''' </summary>
    Friend Sub RequestFindText()
        _findTextRequested = True
        If _onTemplate AndAlso _readyReceived AndAlso Not _returningToTemplate Then Send(PageMessages.FindTextRequest())
    End Sub

    ''' <summary>ページ内検索の一致を強調する（sequence は本文の文字を受け取った本文の番号。M2-47）。最後に送った内容は変えない。</summary>
    Friend Sub ShowFindHits(sequence As Integer, textLength As Integer, ranges As IEnumerable(Of TextRange), index As Integer, scroll As Boolean)
        If _onTemplate Then Send(PageMessages.FindHits(sequence, textLength, ranges, index, scroll))
    End Sub

    ''' <summary>ページ内検索の今の一致を替えて、そこへスクロールする（M2-47）。</summary>
    Friend Sub MoveFind(sequence As Integer, index As Integer)
        If _onTemplate Then Send(PageMessages.FindMove(sequence, index))
    End Sub

    ''' <summary>ページ内検索の強調を消す（M2-47）。</summary>
    Friend Sub ClearFind()
        If _onTemplate Then Send(PageMessages.FindClear())
    End Sub

    ''' <summary>何も出さない。</summary>
    Friend Sub Clear()
        _timing = Nothing
        Post(PageMessages.Clear())
    End Sub

    ''' <summary>
    ''' 送る（ページの準備がまだなら、ページには届かず、準備ができたときに送り直す。読み込み中のページに送っても、同じく送り直しで届く）。文書（PDF）を
    ''' 出しているときは、入れ物へ戻る遷移を始め、準備ができたときに送る（M2-34）。
    ''' </summary>
    Private Sub Post(message As String)
        _current = message
        _currentIsEdit = False
        If Not _onTemplate AndAlso TemplateUri IsNot Nothing Then
            _onTemplate = True
            _returningToTemplate = True
            _documentPrefix = Nothing
            _documentTiming = Nothing
            _documentNavigating = False
            Try
                _core.Navigate(TemplateUri)
            Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is ObjectDisposedException
                AppServices.Log.Write(LogLevel.Debug, _name & ": 入れ物へ戻れなかった（" & ex.GetType().Name & "）")
            End Try
            Return
        End If
        Send(message)
    End Sub

    ''' <summary>今の文書（PDF）への遷移の番号を覚える（M2-34。守りが取り消すときも、ここには来る）。</summary>
    Private Sub OnNavigationStarting(sender As Object, e As CoreWebView2NavigationStartingEventArgs)
        If _onTemplate OrElse _documentPrefix Is Nothing OrElse e.Uri Is Nothing OrElse Not e.Uri.StartsWith(_documentPrefix, StringComparison.OrdinalIgnoreCase) Then Return
        _documentNavigationId = e.NavigationId
        _documentNavigating = True
    End Sub

    ''' <summary>
    ''' 文書（PDF）の読み込みの結果（M2-34）。今の文書への遷移だけを見る（番号で突き合わせる。前の文書・入れ物への遷移は見ない）。読み込めたら時間を記録し、
    ''' 読み込めなかったら（守りが取り消した場合も含む）<see cref="DocumentFailed"/> を呼ぶ（失敗の記録は守り〔<see cref="WebViewGuard"/>〕が書く）。
    ''' こちらで別の遷移に置き換えたときは、文書の印（入れ物へ戻る・別の文書）を先に変えているので、ここでは見ない。
    ''' </summary>
    Private Sub OnNavigationCompleted(sender As Object, e As CoreWebView2NavigationCompletedEventArgs)
        WatchForReady(e.IsSuccess, e.WebErrorStatus)
        If _onTemplate OrElse Not _documentNavigating OrElse e.NavigationId <> _documentNavigationId Then Return
        _documentNavigating = False
        Dim timing As RenderTiming = _documentTiming
        _documentTiming = Nothing
        If e.IsSuccess Then
            If timing IsNot Nothing Then
                AppServices.Log.Write(LogLevel.Debug, String.Format(CultureInfo.InvariantCulture, "{0}: 表示した（合計 {1:0} ms。文書の読み込み）: {2}", _name, timing.ElapsedMilliseconds(), timing.Label))
            End If
        ElseIf DocumentFailed IsNot Nothing Then
            DocumentFailed.Invoke()
        End If
    End Sub

    ''' <summary>
    ''' 入れ物（テンプレート）の読み込みが終わってから <see cref="ReadyWaitMilliseconds"/> たっても、ページの準備の知らせ（ready）が一度も来なければ、
    ''' 記録に残す（M4-361）。ページのスクリプトは ES モジュールなので、1 つでも読めないと全体が動かず、本文が出ないままになる（04 §7.6）。画面には
    ''' 何も出ないので、原因を追えるようにする。最初の読み込みの 1 回だけ見る（記録するだけで、動きは変えない）。
    ''' </summary>
    Private Async Sub WatchForReady(succeeded As Boolean, status As CoreWebView2WebErrorStatus)
        If _readyReceived OrElse _readyWatched OrElse Not _onTemplate Then Return
        _readyWatched = True
        Try
            Await Threading.Tasks.Task.Delay(ReadyWaitMilliseconds)
            If _readyReceived OrElse Not _onTemplate Then Return
            Dim source As String
            Try
                source = _core.Source
            Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is ObjectDisposedException
                ' 待つ間に WebView2 を閉じた（ウィンドウを閉じた）。記録しない
                Return
            End Try
            AppServices.Log.Write(LogLevel.Warning, String.Format(CultureInfo.InvariantCulture,
                "{0}: ページの準備の知らせ（ready）が {1} 秒たっても来ない（ページのスクリプトを読み込めていない。入れ物の読み込みは{2}。今の URL: {3}）",
                _name, ReadyWaitMilliseconds \ 1000, If(succeeded, "成功", "失敗〔" & status.ToString() & "〕"), source))
        Catch ex As Exception
            AppServices.Log.Write(LogLevel.Error, _name & ": ready の見張りで想定外の例外", ex)
        End Try
    End Sub

    Private Sub Send(message As String)
        Try
            _core.PostWebMessageAsJson(message)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is ObjectDisposedException
            ' WebView2 を閉じた後・作り直し中（記録だけ。準備ができたら送り直す）
            AppServices.Log.Write(LogLevel.Debug, _name & ": ページへ送れなかった（" & ex.GetType().Name & "）")
        End Try
    End Sub

    Private Sub OnWebMessageReceived(sender As Object, e As CoreWebView2WebMessageReceivedEventArgs)
        ' アプリの資産のページからのメッセージだけを受け付ける（表示中の PDF など、ほかのページからは受けない。04 §7）
        If e.Source Is Nothing OrElse Not e.Source.StartsWith(VirtualHosts.AppOrigin, StringComparison.OrdinalIgnoreCase) Then Return
        Dim json As String = e.WebMessageAsJson
        Select Case PageMessages.KindOf(json)
            Case "ready"
                ' 2 回目からの ready は、描画のプロセスを読み直した後（送り直した本文の時間は、読み直しを含むので記録しない）。文書（PDF）から入れ物へ
                ' 戻ったときは、時間を記録する（M2-34）
                If _readyReceived AndAlso Not _returningToTemplate Then _timing = Nothing
                _readyReceived = True
                _returningToTemplate = False
                If _look IsNot Nothing Then Send(_look)
                If _style IsNot Nothing Then Send(_style)
                If _printStyle IsNot Nothing Then Send(_printStyle)
                If _current IsNot Nothing AndAlso _currentIsEdit AndAlso EditPageReloaded IsNot Nothing Then
                    ' 簡易編集の本文は、ホストが今のソースから描き直す（04 §7.4。M4-54a）
                    EditPageReloaded.Invoke()
                ElseIf _current IsNot Nothing Then
                    Send(_current)
                End If
                If _printPrep IsNot Nothing AndAlso _current IsNot Nothing Then Send(_printPrep)
                If _findTextRequested Then Send(PageMessages.FindTextRequest())
            Case "csp"
                ' CSP で止めたもの（同梱のライブラリが CSP に触れていないかを確かめるため。ページが本文 1 つにつき 10 件までに区切る。M2-21）
                Dim violation As String = PageMessages.DescribeCspViolation(json)
                If violation IsNot Nothing Then AppServices.Log.Write(LogLevel.Warning, _name & ": CSP で止めた: " & violation)
            Case "painted", "diagrams"
                RecordTiming(PageMessages.ReadReport(json))
            Case "imagefailed"
                ' 今の画像を読み込めなかった（壊れている・読めない・場所が応答しないなど。M2-33）。前の画像の知らせは受けない
                Dim report As PageReport = PageMessages.ReadReport(json)
                If report Is Nothing OrElse report.Sequence <> _sequence Then Return
                _timing = Nothing
                If ImageFailed IsNot Nothing Then ImageFailed.Invoke()
            Case "link"
                ' 本文のリンクのクリック（ページが横取りした。判定と処理は呼び出し側。04 §7.1。M2-26）
                Dim link As PageLink = PageMessages.ReadLink(json)
                If link IsNot Nothing AndAlso LinkRequested IsNot Nothing Then LinkRequested.Invoke(link)
            Case "open"
                ' ファイル情報の「開く」（M2-30。何を開くかは呼び出し側が、今出しているものから決める）
                If OpenRequested IsNot Nothing Then OpenRequested.Invoke()
            Case "heading"
                ' 目次の今の位置（M2-42）。今の本文の知らせだけを受ける
                Dim heading As PageHeading = PageMessages.ReadHeading(json)
                If heading IsNot Nothing AndAlso heading.Sequence = _sequence AndAlso HeadingChanged IsNot Nothing Then HeadingChanged.Invoke(heading.Id)
            Case "viewer"
                ' ファイル情報の「ビューワで開く」（M2-39。何を開くかは呼び出し側が、今出しているものから決める）
                If ViewerRequested IsNot Nothing Then ViewerRequested.Invoke()
            Case "download"
                ' ファイル情報の「表示する（ダウンロードされます）」（M2-37。何を出すかは呼び出し側が、今出しているものから決める）
                If DownloadRequested IsNot Nothing Then DownloadRequested.Invoke()
            Case "navigate"
                ' マウスのサイドボタン（ページの上では、ホストの WM_APPCOMMAND に来ない。M2-04・M2-26）
                Dim back As Boolean? = PageMessages.ReadNavigate(json)
                If back.HasValue AndAlso NavigateRequested IsNot Nothing Then NavigateRequested.Invoke(back.Value)
            Case "topline"
                ' 今見えている先頭の行（M2-54）。今の本文のものだけを受ける
                Dim top As PageTopLine = PageMessages.ReadTopLine(json)
                Dim pendingTop As TaskCompletionSource(Of Integer) = _topLine
                If pendingTop Is Nothing OrElse top Is Nothing OrElse top.Sequence <> _sequence Then Return
                _topLine = Nothing
                pendingTop.TrySetResult(top.Line)
            Case "findtext"
                ' ページ内検索の本文の文字（M2-47）。今の本文のものだけを受ける
                Dim text As PageFindText = PageMessages.ReadFindText(json)
                If text Is Nothing OrElse text.Sequence <> _sequence Then Return
                _findTextRequested = False
                If FindTextReceived IsNot Nothing Then FindTextReceived.Invoke(text)
            Case "zoom"
                ' Ctrl + ホイール（WebView2 自身の拡大は止めてあるので、ページが受けて送る。倍率はホストが決める。M2-45）
                Dim zoomIn As Boolean? = PageMessages.ReadZoom(json)
                If zoomIn.HasValue AndAlso ZoomRequested IsNot Nothing Then ZoomRequested.Invoke(zoomIn.Value)
            Case "editrun"
                ' 簡易編集: ランの今の文字（M4-54a）
                Dim run As PageEditRun = Nothing
                Dim runResult As RunReadResult = PageEditMessages.TryReadRun(json, run)
                If runResult = RunReadResult.Read Then
                    If EditRunReceived IsNot Nothing Then EditRunReceived.Invoke(run)
                Else
                    ' 読めなかった。黙って捨てると、表示とソースがずれたままになるので、記録して、今のソースから描き直す（M4-285。B-ED-12）。
                    ' 上限（EditSession.MaxRunText）を超えた分と、形の崩れを分けて書く
                    Dim why As String = If(runResult = RunReadResult.TooLong, "文字が上限を超えた", "形が崩れていた")
                    AppServices.Log.Write(LogLevel.Warning, _name & ": 打った文字のメッセージを読めなかった（" & why & "。" & json.Length.ToString(CultureInfo.InvariantCulture) & " 文字）ので、今のソースから描き直す")
                    If _currentIsEdit AndAlso EditPageReloaded IsNot Nothing Then EditPageReloaded.Invoke()
                End If
            Case "editstate"
                ' 簡易編集: 直しているもの（M4-54a）
                Dim state As PageEditState = PageEditMessages.ReadState(json)
                If state IsNot Nothing AndAlso EditStateReceived IsNot Nothing Then EditStateReceived.Invoke(state)
            Case "editmenu"
                ' 簡易編集: 右クリック（M4-56）
                Dim menu As PageEditMenu = PageEditMessages.ReadMenu(json)
                If menu IsNot Nothing AndAlso EditMenuRequested IsNot Nothing Then EditMenuRequested.Invoke(menu)
            Case "editmenudismiss"
                ' 簡易編集: 右クリックメニューを出している間の本文のクリック・ホイール・ほかのキー（M4-239）
                Dim dismissed As Integer? = PageEditMessages.ReadMenuDismiss(json)
                If dismissed.HasValue AndAlso EditMenuDismissed IsNot Nothing Then EditMenuDismissed.Invoke(dismissed.Value)
            Case "editmenukey"
                ' 簡易編集: 右クリックメニューを出している間の、メニューのキー（M4-239）
                Dim menuKey As PageEditMenuKey = PageEditMessages.ReadMenuKey(json)
                If menuKey IsNot Nothing AndAlso EditMenuKeyPressed IsNot Nothing Then EditMenuKeyPressed.Invoke(menuKey)
            Case "editlink"
                ' 簡易編集: Ctrl+K（リンクを設定する。M4-231）
                Dim link As PageEditLink = PageEditMessages.ReadLink(json)
                If link IsNot Nothing AndAlso EditLinkRequested IsNot Nothing Then EditLinkRequested.Invoke(link)
            Case "editsourcecommit"
                ' 簡易編集: ソースの編集の確定（M4-56）
                Dim source As PageEditSource = PageEditMessages.ReadSourceCommit(json)
                If source IsNot Nothing AndAlso EditSourceCommitted IsNot Nothing Then EditSourceCommitted.Invoke(source)
            Case "editinsertcommit"
                ' 簡易編集: 足す入力欄の確定（M4-125）
                Dim insert As PageEditInsertCommit = PageEditMessages.ReadInsertCommit(json)
                If insert IsNot Nothing AndAlso EditInsertCommitted IsNot Nothing Then EditInsertCommitted.Invoke(insert)
            Case "editinsertlimit"
                ' 簡易編集: 足す入力欄の上限を超える分を止めた（M4-125）
                If EditInsertLimited IsNot Nothing Then EditInsertLimited.Invoke()
            Case "editrunlimit"
                ' 簡易編集: 1 か所に打てる文字数の上限（EditSession.MaxRunText）に達して、ページが打つのを止めた（M4-367）
                If EditRunLimited IsNot Nothing Then EditRunLimited.Invoke()
            Case "editdiagramcommit"
                ' 簡易編集: 図の編集の確定（M4-128）
                Dim diagram As PageEditDiagram = PageEditMessages.ReadDiagramCommit(json)
                If diagram IsNot Nothing AndAlso EditDiagramCommitted IsNot Nothing Then EditDiagramCommitted.Invoke(diagram)
            Case "editdiagramopen"
                ' 簡易編集: 図のダブルクリック（M4-128）
                Dim opened As PageEditDiagram = PageEditMessages.ReadDiagramOpen(json)
                If opened IsNot Nothing AndAlso EditDiagramOpened IsNot Nothing Then EditDiagramOpened.Invoke(opened)
            Case "editsynced"
                ' 簡易編集: 打った分を送り切った（M4-55）
                Dim synced As Integer? = PageEditMessages.ReadSynced(json)
                If synced.HasValue AndAlso EditSynced IsNot Nothing Then EditSynced.Invoke(synced.Value)
            Case "editdenied"
                ' 簡易編集: 直せない所のダブルクリック（M4-54a）
                If EditDenied IsNot Nothing Then EditDenied.Invoke()
            Case "printready"
                ' PDF を作る前の準備が終わった（M4-42）。最後に頼んだものだけを受ける
                Dim id As Integer? = PageMessages.ReadPrintReady(json)
                If id.HasValue AndAlso id.Value = _printPrepId AndAlso PrintReady IsNot Nothing Then PrintReady.Invoke(id.Value)
            Case Else
                ' 知らない種類は無視する（ページは信頼しない）
        End Select
    End Sub

    ''' <summary>本文のリンクがクリックされた（UI スレッドで呼ぶ。中で重い処理・ダイアログを出さず、後に回すこと）。</summary>
    Friend Property LinkRequested As Action(Of PageLink)

    ''' <summary>ファイル情報の「開く」が押された（UI スレッドで呼ぶ。中でシェル・ダイアログを出さず、後に回すこと）。</summary>
    Friend Property OpenRequested As Action

    ''' <summary>ファイル情報の「表示する（ダウンロードされます）」が押された（UI スレッドで呼ぶ。中で読み込みを始めず、後に回すこと。M2-37）。</summary>
    Friend Property DownloadRequested As Action

    ''' <summary>本文の今の見出しが変わった（id は接頭辞付き。最初の見出しより上なら空。UI スレッドで呼ぶ。M2-42）。</summary>
    Friend Property HeadingChanged As Action(Of String)

    ''' <summary>ファイル情報の「ビューワで開く」が押された（UI スレッドで呼ぶ。中でダイアログを出さず、後に回すこと。M2-39）。</summary>
    Friend Property ViewerRequested As Action

    ''' <summary>今出している画像を、ページが読み込めなかった（UI スレッドで呼ぶ。M2-33）。</summary>
    Friend Property ImageFailed As Action

    ''' <summary>今出している文書（PDF）を読み込めなかった（UI スレッドで呼ぶ。M2-34）。</summary>
    Friend Property DocumentFailed As Action

    ''' <summary>マウスのサイドボタンが押された（True は戻る、False は進む。UI スレッドで呼ぶ）。</summary>
    Friend Property NavigateRequested As Action(Of Boolean)

    ''' <summary>Ctrl + ホイールが回された（True は拡大、False は縮小。UI スレッドで呼ぶ。M2-45）。</summary>
    Friend Property ZoomRequested As Action(Of Boolean)

    ''' <summary>ページ内検索の本文の文字が届いた（今の本文のものだけ。UI スレッドで呼ぶ。中で重い処理をせず、後に回すこと。M2-47）。</summary>
    Friend Property FindTextReceived As Action(Of PageFindText)

    ''' <summary>本文を描いた（今の本文につき 1 回。UI スレッドで呼ぶ。起動から本文の表示までの記録に使う。M2-57）。</summary>
    Friend Property Painted As Action

    ''' <summary>PDF を作る前の準備が終わった（引数は <see cref="RequestPrintPrep"/> の番号。最後に頼んだものだけ。UI スレッドで呼ぶ。M4-42）。</summary>
    Friend Property PrintReady As Action(Of Integer)

    ''' <summary>簡易編集: ランの今の文字が届いた（UI スレッドで呼ぶ。目印が今のものかは受け取った側が確かめる。M4-54a）。</summary>
    Friend Property EditRunReceived As Action(Of PageEditRun)

    ''' <summary>簡易編集: ページで直しているものが替わった（UI スレッドで呼ぶ。M4-54a）。</summary>
    Friend Property EditStateReceived As Action(Of PageEditState)

    ''' <summary>簡易編集: 本文の右クリック・Shift+F10（UI スレッドで呼ぶ。中でメニューを出さず、後に回すこと。M4-56）。</summary>
    Friend Property EditMenuRequested As Action(Of PageEditMenu)

    ''' <summary>
    ''' 簡易編集: 右クリックメニュー（引数はメニューの番号）を出している間に、本文をクリック・スクロールした、メニューのキーでないキーを押した（UI スレッドで
    ''' 呼ぶ。右クリックの知らせと順をそろえるため、後に回すこと。M4-239）。
    ''' </summary>
    Friend Property EditMenuDismissed As Action(Of Integer)

    ''' <summary>簡易編集: 右クリックメニューを出している間に、メニューのキーを押した（UI スレッドで呼ぶ。右クリックの知らせと順をそろえるため、後に回すこと。M4-239）。</summary>
    Friend Property EditMenuKeyPressed As Action(Of PageEditMenuKey)

    ''' <summary>簡易編集: 本文の Ctrl+K（UI スレッドで呼ぶ。中でダイアログを出さず、後に回すこと。M4-231）。</summary>
    Friend Property EditLinkRequested As Action(Of PageEditLink)

    ''' <summary>簡易編集: ソースの編集の入力欄で確定した（UI スレッドで呼ぶ。M4-56）。</summary>
    Friend Property EditSourceCommitted As Action(Of PageEditSource)

    ''' <summary>簡易編集: 足す入力欄で確定した（UI スレッドで呼ぶ。入力欄の番号が合うかは受け取った側が確かめる。M4-125）。</summary>
    Friend Property EditInsertCommitted As Action(Of PageEditInsertCommit)

    ''' <summary>簡易編集: 足す入力欄の上限（1 つの入力欄の文字・入力欄の数・合計）を超える分を止めた（UI スレッドで呼ぶ。M4-125）。</summary>
    Friend Property EditInsertLimited As Action

    ''' <summary>簡易編集: 1 か所に打てる文字数の上限（<c>EditSession.MaxRunText</c>）に達して、ページが打つのを止めた（UI スレッドで呼ぶ。M4-367）。</summary>
    Friend Property EditRunLimited As Action

    ''' <summary>簡易編集: 図の編集で確定した（UI スレッドで呼ぶ。頼んだ図のものかは受け取った側が確かめる。M4-128）。</summary>
    Friend Property EditDiagramCommitted As Action(Of PageEditDiagram)

    ''' <summary>簡易編集: 図をダブルクリックした（UI スレッドで呼ぶ。中身は持たない。M4-128）。</summary>
    Friend Property EditDiagramOpened As Action(Of PageEditDiagram)

    ''' <summary>簡易編集: 打った分を送り切った（引数は <c>editsync</c> の番号。UI スレッドで呼ぶ。M4-55）。</summary>
    Friend Property EditSynced As Action(Of Integer)

    ''' <summary>簡易編集: 直せない所をダブルクリックした（UI スレッドで呼ぶ。M4-54a）。</summary>
    Friend Property EditDenied As Action

    ''' <summary>簡易編集: 描画のプロセスを読み直したので、ホストが今のソースから編集の本文を描き直す（UI スレッドで呼ぶ。後に回すこと。M4-54a）。</summary>
    Friend Property EditPageReloaded As Action

    ''' <summary>
    ''' 表示の時間を Debug の記録に残す（01 §7.1 の「Markdown プレビュー」。始点は読み込みの前、終点はページが本文を描いた後の次のフレーム。数式は内訳に、
    ''' 図は別に書く）。今の本文の報告だけを使い、同じ本文は 1 回だけ書く（描画のプロセスを読み直した後の送り直しでは書かない。ready で時間の記録を捨てる）。
    ''' </summary>
    Private Sub RecordTiming(report As PageReport)
        Dim timing As RenderTiming = _timing
        If report Is Nothing OrElse timing Is Nothing OrElse report.Sequence <> _sequence Then Return
        If report.Kind = "painted" Then
            If timing.PaintedRecorded Then Return
            timing.PaintedRecorded = True
            Dim total As Double = timing.ElapsedMilliseconds()
            AppServices.Log.Write(LogLevel.Debug, String.Format(CultureInfo.InvariantCulture,
                "{0}: 表示した（合計 {1:0} ms。読み込み {2:0}、変換 {3:0}、ページ {4:0}〔本文 {5:0}・数式 {6:0}〕）: {7}",
                _name, total, timing.ReadMilliseconds, timing.ConvertMilliseconds, report.PageMilliseconds, report.BodyMilliseconds, report.MathMilliseconds, timing.Label))
            If Painted IsNot Nothing Then Painted.Invoke()
        Else
            If timing.DiagramsRecorded Then Return
            timing.DiagramsRecorded = True
            AppServices.Log.Write(LogLevel.Debug, String.Format(CultureInfo.InvariantCulture,
                "{0}: 図を描いた（{1} 個。本文を受け取ってから {2:0} ms）: {3}", _name, report.Count, report.PageMilliseconds, timing.Label))
        End If
    End Sub

End Class

''' <summary>本文の表示の時間の記録（<see cref="MarkdownPage.Show"/> に渡す。M2-19a）。</summary>
Friend NotInheritable Class RenderTiming

    Private ReadOnly _started As Long

    ''' <param name="label">記録に書く名前（文書のパス）。</param>
    ''' <param name="started">始めた時刻（<see cref="Stopwatch.GetTimestamp"/>）。</param>
    ''' <param name="readMilliseconds">読み込みの時間。</param>
    ''' <param name="convertMilliseconds">変換・書き換え・サニタイズの時間。</param>
    Friend Sub New(label As String, started As Long, readMilliseconds As Double, convertMilliseconds As Double)
        Me.Label = label
        _started = started
        Me.ReadMilliseconds = readMilliseconds
        Me.ConvertMilliseconds = convertMilliseconds
    End Sub

    Friend ReadOnly Property Label As String
    Friend ReadOnly Property ReadMilliseconds As Double
    Friend ReadOnly Property ConvertMilliseconds As Double
    Friend Property PaintedRecorded As Boolean
    Friend Property DiagramsRecorded As Boolean

    ''' <summary>始めてからの時間（ミリ秒）。</summary>
    Friend Function ElapsedMilliseconds() As Double
        Return (Stopwatch.GetTimestamp() - _started) * 1000.0 / Stopwatch.Frequency
    End Function

    ''' <summary>start から今までの時間（ミリ秒）。</summary>
    Friend Shared Function Since(start As Long) As Double
        Return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency
    End Function

End Class
