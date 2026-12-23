Imports System.IO
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' ローカルファイルの配信（04 §7・§7.1・§9・§14）。プレビューとビューワで使う。WebResourceRequested で次の 2 つの要求を受ける。
'''
''' - <c>https://file.mdexplorer.example/…</c>: Markdown が参照する画像（M2-07）。許可規則（<see cref="ContentPolicy.CheckLocalFile"/>）に合う画像だけを
'''   返す。画像として読み込む要求（<c>ResourceContext</c> が <c>Image</c>）にだけ応える（SVG を文書として開くと、中のスクリプトが CSP なしで動くため）。
'''   要求の URL は <see cref="System.Uri"/> を通さずに戻す（<see cref="LocalFileUrl"/>）。zip の中の画像（zip の中の文書の相対の画像など）は、関所の中で
'''   zip の中かを確かめ、置き場に取り出してから返す（zip がクラウドのみ・書き直している間は、代わりの画像。04 §15。M4-108）。
''' - <c>https://view.mdexplorer.example/&lt;トークン&gt;/…</c>: 表示中のファイル自体（PDF・画像。M2-07a）。今の表示対象（<see cref="View"/>）の URL
'''   だけに応える（表示対象を変えると、古い URL には応えない）。MIME 型は拡張子で決める。画像は <c>Image</c> の要求だけ、PDF は内蔵のビューアが
'''   読む要求すべて（遷移を含む。遷移を許すのは PDF のときだけ。<see cref="IsViewDocument"/>）。
'''
''' 本文が自動で読む画像（<c>file.mdexplorer.example</c>）は、文書のフォルダからリンクを通ってほかのネットワークの共有へ出るものを読まない（関所の中で、画像を開く前に
''' 確かめる。クラウドのみと分かったものには問い合わせない。<see cref="ShareLeaveCheck"/>。04 §7.1。M4-288）。表示中のファイル自体は、利用者が選んだものなので確かめない。
'''
''' どの経路でも必ず応答を設定する（設定しないと要求がネットワークへ流れ、<c>*.mdexplorer.example</c> の名前解決が外へ出る。技術検証 T1）。
''' フィルタは <c>All</c> で登録する（<c>Image</c> に絞ると、対象外の要求がネットワークへ流れる）。ファイルは UI スレッドの外で、場所ごとの関所
''' （<see cref="ReadGate"/>。止まった共有へは読みに行かない）を通して読む。読む前に属性を見て、クラウドのみのファイルは、ダウンロードしてよいとき
''' （ビューワ、利用者が「表示する」を押した表示対象）を除いて読まない（参照された画像は代わりの画像を返す。04 §9）。大きすぎるファイルは読まない。
''' 返すファイルには <c>nosniff</c> と、スクリプトを動かさない CSP（<c>sandbox</c>。PDF も表示できることを確かめた）、キャッシュしない指定を付ける。
''' </summary>
Friend NotInheritable Class LocalFileServer

    ''' <summary>返す画像の大きさの上限（メモリに読み込んでから返すので、これより大きい画像は読まない）。</summary>
    Friend Const MaxImageBytes As Long = Core.Preview.ImagePreview.MaxBytes

    ''' <summary>返す PDF の大きさの上限（画像と同じく、メモリに読み込んでから返す）。</summary>
    Friend Const MaxPdfBytes As Long = Core.Preview.PdfPreview.MaxBytes

    ''' <summary>返すファイルに付けるヘッダー（Content-Type の後に続ける）。</summary>
    Private Const SafetyHeaders As String =
        "X-Content-Type-Options: nosniff" & vbCrLf &
        "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; sandbox" & vbCrLf &
        "Cache-Control: no-store"

    Private ReadOnly _core As CoreWebView2
    Private ReadOnly _name As String
    Private ReadOnly _gate As ReadGate
    Private ReadOnly _entries As IFileEntryReader
    Private ReadOnly _allowCloudDownload As Boolean
    Private ReadOnly _externalImages As Func(Of Boolean)
    Private ReadOnly _shareCheck As New ShareLeaveCheck(New ReparseLinkProbe(), AddressOf ReparseLinkProbe.IsNetworkLocation)

    ''' <summary>要求に応えるために読むもの（判定を通ったもの）。</summary>
    Private NotInheritable Class ServePlan
        Public Sub New(path As String, mimeType As String, maxBytes As Long, allowCloudDownload As Boolean, cloudPlaceholder As Boolean,
                       Optional linkBaseFolder As String = Nothing)
            Me.LinkBaseFolder = linkBaseFolder
            Me.Path = path
            Me.MimeType = mimeType
            Me.MaxBytes = maxBytes
            Me.AllowCloudDownload = allowCloudDownload
            Me.CloudPlaceholder = cloudPlaceholder
        End Sub
        Public ReadOnly Property Path As String
        Public ReadOnly Property MimeType As String
        Public ReadOnly Property MaxBytes As Long
        Public ReadOnly Property AllowCloudDownload As Boolean
        ''' <summary>クラウドのみで読まないとき、代わりの画像を返す（参照された画像）。False なら拒否する。</summary>
        Public ReadOnly Property CloudPlaceholder As Boolean
        ''' <summary>リンクを通るかを確かめるときの、文書のフォルダ（本文が自動で読む画像。Nothing なら確かめない。04 §7.1。M4-288）。</summary>
        Public ReadOnly Property LinkBaseFolder As String
    End Class

    ''' <param name="core">配信する WebView2（UI スレッドで使う）。</param>
    ''' <param name="name">記録に書く名前（「プレビュー」など）。</param>
    ''' <param name="gate">場所ごとの読み込みの関所（アプリで共有する）。</param>
    ''' <param name="entries">読む前に属性・大きさを読む。</param>
    ''' <param name="externalImages">いま使っているページのテンプレートが外部画像用か（ホストが決めている値。<c>MarkdownPage.TemplateUri</c> から。M4-289）。</param>
    ''' <param name="allowCloudDownload">クラウドのみのファイルも読む（ビューワ。利用者が文書を開いたため。04 §9）。</param>
    Friend Sub New(core As CoreWebView2, name As String, gate As ReadGate, entries As IFileEntryReader, allowCloudDownload As Boolean,
                   externalImages As Func(Of Boolean))
        If core Is Nothing Then Throw New ArgumentNullException(NameOf(core))
        If gate Is Nothing Then Throw New ArgumentNullException(NameOf(gate))
        If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
        _core = core
        _name = name
        _gate = gate
        _entries = entries
        _allowCloudDownload = allowCloudDownload
        _externalImages = If(externalImages, Function() False)
        ' すべての要求を受ける（ファイル・表示中のファイルの仮想ホストには応え、それ以外は外へ出るものを既定で拒む。M4-289。S-12）
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All)
        AddHandler core.WebResourceRequested, AddressOf OnWebResourceRequested
    End Sub

    ''' <summary>表示中のファイル自体の URL（表示対象を変えるときに、呼び出し側が発行し直す・取り消す。M2-33・M2-34）。</summary>
    Friend ReadOnly Property View As New ViewTarget()

    ''' <summary>url が今の表示対象の PDF の URL か（その URL への遷移だけを許す。<see cref="WebViewGuard.ViewNavigationAllowed"/>）。</summary>
    Friend Function IsViewDocument(url As String) As Boolean
        Dim path As String = Nothing
        Dim allowCloudDownload As Boolean
        Return View.TryResolve(url, path, allowCloudDownload) AndAlso ContentPolicy.AllowsViewNavigation(ContentPolicy.ViewMimeType(path))
    End Function

    ''' <summary>
    ''' 表示中の文書のパス（UNC の画像は、この文書と同じ共有の中だけ返す。04 §7.1）。表示対象を変えたときに、呼び出し側が設定する（M2-19・M2-29）。
    ''' </summary>
    Friend Property DocumentPath As String
        Get
            Return _documentPath
        End Get
        Set(value As String)
            ' 「リンクなし」の覚えは、文書ごと（文書が替わる・読み直すたびに捨てる）
            _shareCheck.Reset()
            _documentPath = value
        End Set
    End Property

    Private _documentPath As String

    Private Async Sub OnWebResourceRequested(sender As Object, e As CoreWebView2WebResourceRequestedEventArgs)
        Dim requestUri As String = e.Request.Uri
        Dim isFile As Boolean = requestUri.StartsWith(VirtualHosts.FileOrigin, StringComparison.OrdinalIgnoreCase)
        ' ファイル・表示中のファイルの仮想ホスト以外の要求は、外へ出るものだけを拒む（通すものには応答を入れず、WebView2 の既定の処理に任せる）
        If Not isFile AndAlso Not requestUri.StartsWith(VirtualHosts.ViewOrigin, StringComparison.OrdinalIgnoreCase) Then
            DenyOutbound(e, requestUri)
            Return
        End If
        Dim deferral As CoreWebView2Deferral = Nothing
        Dim path As String = Nothing
        Try
            ' 返すものを決める（返さないときは、その中で拒否の応答を設定する）
            Dim plan As ServePlan = If(isFile, PlanLocalFile(e, requestUri), PlanView(e, requestUri))
            If plan Is Nothing Then Return
            path = plan.Path
            deferral = e.GetDeferral()
            Dim result As GateResult(Of ServedFile)
            Try
                Dim work As Func(Of ServedFile) = Function() ReadPlanned(plan, plan.AllowCloudDownload)
                If Not isFile AndAlso plan.AllowCloudDownload Then
                    ' 表示中のファイル（PDF・画像）を、利用者が「表示する（ダウンロードされます）」で読むときは、5 秒で打ち切らず、同じ場所のほかの読み込みも
                    ' 塞がない（M2 のレビュー）
                    result = Await _gate.RunLongAsync(path, work, ReadGate.LongReadTimeout)
                ElseIf plan.AllowCloudDownload Then
                    ' 本文が参照する画像で、ダウンロードを許すもの（ビューワ）: まずダウンロードせずに関所の順番で読み、クラウドのみと分かったものだけを、
                    ' 長い読み込みでダウンロードする（プレビューの順番を長く塞がない。M3-00a）
                    result = Await _gate.RunAsync(path, Function() ReadPlanned(plan, allowCloudDownload:=False))
                    If result.Outcome = GateOutcome.Completed AndAlso result.Value IsNot Nothing AndAlso result.Value.Kind = ServedFileKind.CloudOnly Then
                        result = Await _gate.RunLongAsync(path, work, ReadGate.LongReadTimeout)
                    End If
                Else
                    result = Await _gate.RunAsync(path, work)
                End If
            Catch ex As Exception When LocationChecker.IsExpected(ex) OrElse TypeOf ex Is InvalidDataException
                ' ファイルがない・アクセス拒否・切断・壊れた zip など（想定内）
                Respond(e, 404, "Not Found", "読めなかった（" & ex.GetType().Name & "）", path)
                Return
            End Try
            ' Await の後は UI スレッドに戻っている（応答は UI スレッドで作る）
            Select Case result.Outcome
                Case GateOutcome.TimedOut
                    Respond(e, 504, "Gateway Timeout", "時間内に読めなかった", path, LogLevel.Info)
                Case GateOutcome.Busy
                    Respond(e, 503, "Service Unavailable", "同じ場所で前の読み込みが止まっている", path, LogLevel.Info)
                Case Else
                    Dim read As ServedFile = result.Value
                    Select Case read.Kind
                        Case ServedFileKind.Read
                            Respond(e, 200, "OK", Nothing, path, content:=read.Bytes, mimeType:=plan.MimeType)
                        Case ServedFileKind.CloudOnly
                            If plan.CloudPlaceholder Then
                                Respond(e, 200, "OK", "クラウドのみなので、代わりの画像を返した", path, content:=System.Text.Encoding.UTF8.GetBytes(ServedFileReader.CloudOnlyPlaceholder),
                                        mimeType:="image/svg+xml")
                            Else
                                Respond(e, 403, "Forbidden", "クラウドのみ（ダウンロードしてよいと指定されていない）", path)
                            End If
                        Case ServedFileKind.Unavailable
                            ' zip がクラウドのみ・書き直している（M4-108）
                            If plan.CloudPlaceholder Then
                                Respond(e, 200, "OK", "zip の中の画像を今は取り出さないので、代わりの画像を返した", path,
                                        content:=System.Text.Encoding.UTF8.GetBytes(read.Placeholder), mimeType:="image/svg+xml")
                            Else
                                Respond(e, 503, "Service Unavailable", "zip の中の画像を今は取り出さない", path)
                            End If
                        Case ServedFileKind.ToAnotherShare
                            ' ほかの共有へ出るものは自動では読まない（ページは「読めなかった画像」として扱う）
                            Respond(e, 403, "Forbidden", "リンクを通ってほかの共有へ出るので読まない", path)
                        Case ServedFileKind.TooLarge
                            Respond(e, 413, "Payload Too Large", "大きすぎる（上限 " & (plan.MaxBytes \ (1024 * 1024)).ToString() & "MB）", path)
                        Case Else
                            Respond(e, 404, "Not Found", "ファイルではない", path)
                    End Select
            End Select
        Catch ex As Exception
            ' 想定外（記録し、下で 500 を返す。Async Sub の外へ出さない）
            AppServices.Log.Write(LogLevel.Error, _name & ": ファイルを返せなかった: " & If(path, requestUri), ex)
        Finally
            ' 応答を設定してから保留を解く。どちらかが失敗しても、もう一方は行い、Async Sub の外へ例外を出さない
            Try
                If e.Response Is Nothing Then Respond(e, 500, "Internal Server Error", Nothing, Nothing)
            Catch ex As Exception
                AppServices.Log.Write(LogLevel.Warning, _name & ": 応答を設定できなかった: " & If(path, requestUri), ex)
            End Try
            If deferral IsNot Nothing Then
                Try
                    deferral.Complete()
                Catch ex As Exception
                    ' WebView2 を閉じた後など（応える先がない）
                    AppServices.Log.Write(LogLevel.Warning, _name & ": 保留を解けなかった: " & If(path, requestUri), ex)
                End Try
            End If
        End Try
    End Sub

    ''' <summary>拒んだ URL の記録の上限（同じ URL のくり返しで記録があふれないように、覚えるのはこの数まで）。</summary>
    Private Const MaxLoggedDenials As Integer = 100

    Private ReadOnly _loggedDenials As New HashSet(Of String)(StringComparer.Ordinal)

    ''' <summary>
    ''' 仮想ホスト以外の要求を判定し、外へ出るもの（<see cref="OutboundRequestPolicy"/> が拒むもの）には 403 を返す。通すものには何もしない
    ''' （応答を入れなければ、WebView2 が今までどおり処理する）。外部の画像を読み込むかは、ホストが決めている値（ページのテンプレート。
    ''' <c>MarkdownPage.TemplateUri</c>。ページの CSP と同じ向き）で決める。
    ''' </summary>
    Private Sub DenyOutbound(e As CoreWebView2WebResourceRequestedEventArgs, requestUri As String)
        Try
            Dim allowExternal As Boolean = _externalImages()
            Dim isImage As Boolean = e.ResourceContext = CoreWebView2WebResourceContext.Image
            If OutboundRequestPolicy.Decide(requestUri, isImage, allowExternal) = OutboundRequestPolicy.Decision.Allow Then Return
            Dim first As Boolean = _loggedDenials.Count < MaxLoggedDenials AndAlso _loggedDenials.Add(requestUri)
            Dim shown As String = If(requestUri.Length > 200, requestUri.Substring(0, 200) & "…", requestUri)
            Respond(e, 403, "Forbidden", If(first, "外への要求を既定で拒否した（" & e.ResourceContext.ToString() & "）", Nothing), shown)
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is ObjectDisposedException
            ' WebView2 を閉じた後など。外へ出さないよう、応答が作れなければ要求は WebView2 に任せるしかないので、記録だけにする
            AppServices.Log.Write(LogLevel.Warning, _name & ": 外への要求の判定ができなかった: " & requestUri, ex)
        End Try
    End Sub

    ''' <summary>
    ''' plan のファイルを読む（関所の中で呼ぶ）。パスに名前が <c>.zip</c> の要素があり、zip の中（zip 自身は除く）なら、置き場に取り出してから読む（04 §15。
    ''' M4-108。zip の中では allowCloudDownload にかかわらず、クラウドのみの zip は取り出さない）。
    ''' </summary>
    Private Function ReadPlanned(plan As ServePlan, allowCloudDownload As Boolean) As ServedFile
        Dim fetcher As ZipItemFetcher = AppServices.ZipItems
        If fetcher IsNot Nothing AndAlso ArchivePath.ZipCandidates(plan.Path).Count > 0 Then
            Dim location As ArchivePath = New ZipBrowser(AppServices.ZipCatalogs, _entries).Split(plan.Path)
            If location IsNot Nothing AndAlso Not location.IsRoot Then
                Return ServedFileReader.ReadArchived(location, fetcher, AppServices.ZipLocks, _entries, plan.MaxBytes)
            End If
        End If
        ' 本文が自動で読む画像は、リンクを通ってほかのネットワークの共有へ出るものを読まない（利用者が押して開くものではないため。04 §7.1。M4-288）
        Dim linkCheck As Func(Of String, Boolean) = Nothing
        If plan.LinkBaseFolder IsNot Nothing Then
            Dim folder As String = plan.LinkBaseFolder
            linkCheck = Function(target) _shareCheck.LeavesToAnotherShare(folder, target)
        End If
        Return ServedFileReader.Read(plan.Path, _entries, plan.MaxBytes, allowCloudDownload, linkCheck)
    End Function

    ''' <summary>Markdown が参照する画像（04 §7.1 の規則。UNC は表示中の文書と同じ共有の中だけ）。</summary>
    Private Function PlanLocalFile(e As CoreWebView2WebResourceRequestedEventArgs, requestUri As String) As ServePlan
        If e.ResourceContext <> CoreWebView2WebResourceContext.Image Then
            Respond(e, 403, "Forbidden", "画像以外の読み込み（" & e.ResourceContext.ToString() & "）", requestUri)
            Return Nothing
        End If
        Dim path As String = Nothing
        Dim fragment As String = Nothing
        If Not LocalFileUrl.TryGetPath(requestUri, path, fragment) Then
            ' 呼び出し側で起点を確かめているので、ここには来ない
            Respond(e, 404, "Not Found", "仮想 URL ではない", requestUri)
            Return Nothing
        End If
        Dim check As ResourceCheck = ContentPolicy.CheckLocalFile(path, DocumentPath)
        If Not check.IsAllowed Then
            Respond(e, 403, "Forbidden", check.Reason, path)
            Return Nothing
        End If
        Dim documentFolder As String = Nothing
        If Not String.IsNullOrEmpty(DocumentPath) Then
            Try
                documentFolder = IO.Path.GetDirectoryName(DocumentPath)
            Catch ex As ArgumentException
                ' 文書のパスが正しい形でない（リンクの確認はしない。読み取りは今までどおり）
                documentFolder = Nothing
            End Try
        End If
        Return New ServePlan(path, check.MimeType, MaxImageBytes, _allowCloudDownload, cloudPlaceholder:=True, linkBaseFolder:=documentFolder)
    End Function

    ''' <summary>
    ''' 表示中のファイル自体（今の表示対象の URL だけ）。画像は <c>Image</c> の要求だけに応える（SVG を文書として開かない）。PDF は、内蔵のビューアが
    ''' 文書として・ほかの形で読む要求に応える。
    ''' </summary>
    Private Function PlanView(e As CoreWebView2WebResourceRequestedEventArgs, requestUri As String) As ServePlan
        Dim path As String = Nothing
        Dim allowCloudDownload As Boolean
        If Not View.TryResolve(requestUri, path, allowCloudDownload) Then
            ' 古い表示対象の URL、ビューアの favicon など
            Respond(e, 404, "Not Found", "表示対象の URL ではない", requestUri)
            Return Nothing
        End If
        Dim mimeType As String = ContentPolicy.ViewMimeType(path)
        If mimeType Is Nothing Then
            Respond(e, 415, "Unsupported Media Type", "返さない種類", path)
            Return Nothing
        End If
        If Not ContentPolicy.AllowsViewRequest(mimeType, e.ResourceContext = CoreWebView2WebResourceContext.Image) Then
            Respond(e, 403, "Forbidden", "画像を画像以外として読む要求（" & e.ResourceContext.ToString() & "）", path)
            Return Nothing
        End If
        Dim isPdf As Boolean = mimeType = ContentPolicy.PdfMimeType
        Return New ServePlan(path, mimeType, If(isPdf, MaxPdfBytes, MaxImageBytes), allowCloudDownload, cloudPlaceholder:=False)
    End Function

    ''' <summary>
    ''' 応答を設定する（reason があれば記録する）。content があれば、mimeType と守りのヘッダーを付けて返す。作れないとき（WebView2 を閉じた後など）は
    ''' 記録だけにする。
    ''' </summary>
    Private Sub Respond(e As CoreWebView2WebResourceRequestedEventArgs, status As Integer, statusText As String, reason As String, target As String,
                        Optional level As LogLevel = LogLevel.Debug, Optional content As Byte() = Nothing, Optional mimeType As String = Nothing)
        If reason IsNot Nothing Then AppServices.Log.Write(level, _name & ": ファイル " & status.ToString() & "（" & reason & "）: " & If(target, ""))
        Try
            If content Is Nothing Then
                e.Response = _core.Environment.CreateWebResourceResponse(Nothing, status, statusText, "")
            Else
                e.Response = _core.Environment.CreateWebResourceResponse(New MemoryStream(content, writable:=False), status, statusText,
                                                                         "Content-Type: " & mimeType & vbCrLf & SafetyHeaders)
            End If
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is ObjectDisposedException
            ' WebView2 を閉じた後、応答の作成の失敗など（記録して、呼び出し側の 500 の応答に任せる）
            AppServices.Log.Write(LogLevel.Warning, _name & ": 応答を作れなかった（" & status.ToString() & "）: " & If(target, ""), ex)
        End Try
    End Sub

End Class
