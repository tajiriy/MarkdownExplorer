Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Logging
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' プレビュー・ビューワのページ（<c>Assets/web/template.html</c>・<c>app.js</c>）とのやり取り（04 §7、M2-19）。本文・知らせをページへ送る。
''' ページの準備ができた（<c>ready</c>）ときは、最後に送った内容を送り直す（最初の読み込みと、描画のプロセスが止まって読み直した後。M2-03）。
''' ページからのメッセージは、送り元がアプリの資産のときだけ受け付ける（04 §7）。UI スレッドで使う。
''' </summary>
Friend NotInheritable Class MarkdownPage

    Private ReadOnly _core As CoreWebView2
    Private ReadOnly _name As String

    ''' <summary>最後に送った内容（ページの準備ができたときに送り直す）。</summary>
    Private _current As String

    ''' <param name="core">ページを表示する WebView2（守り〔<see cref="WebViewGuard"/>〕を付けたもの）。</param>
    ''' <param name="name">記録に書く名前（「プレビュー」など）。</param>
    Friend Sub New(core As CoreWebView2, name As String)
        If core Is Nothing Then Throw New ArgumentNullException(NameOf(core))
        _core = core
        _name = name
        AddHandler core.WebMessageReceived, AddressOf OnWebMessageReceived
    End Sub

    ''' <summary>本文（サニタイズ済みの HTML）を出す。</summary>
    Friend Sub Show(html As String)
        Post(PageMessages.Render(html))
    End Sub

    ''' <summary>表示できないときの知らせを出す（文字だけ）。</summary>
    Friend Sub ShowNotice(text As String)
        Post(PageMessages.Notice(text))
    End Sub

    ''' <summary>何も出さない。</summary>
    Friend Sub Clear()
        Post(PageMessages.Clear())
    End Sub

    ''' <summary>
    ''' 送る（ページの準備がまだなら、ページには届かず、準備ができたときに送り直す。読み込み中のページに送っても、同じく送り直しで届く）。
    ''' </summary>
    Private Sub Post(message As String)
        _current = message
        Send(message)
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
        Select Case PageMessages.KindOf(e.WebMessageAsJson)
            Case "ready"
                If _current IsNot Nothing Then Send(_current)
            Case "csp"
                ' CSP で止めたもの（同梱のライブラリが CSP に触れていないかを確かめるため。ページが本文 1 つにつき 10 件までに区切る。M2-21）
                Dim violation As String = PageMessages.DescribeCspViolation(e.WebMessageAsJson)
                If violation IsNot Nothing Then AppServices.Log.Write(LogLevel.Warning, _name & ": CSP で止めた: " & violation)
            Case Else
                ' リンクのクリックなどは M2-26
        End Select
    End Sub

End Class
