Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Threading
Imports MarkdownExplorer.Core.Update

''' <summary>更新の確かめの結果の種類（02 §11.1）。</summary>
Friend Enum UpdateCheckStatus
    ''' <summary>リリースを読めた（新しいかは呼び出し側が比べる）。</summary>
    Found
    ''' <summary>404（リポジトリが非公開・リリースがない）。</summary>
    NotFound
    ''' <summary>403・429（回数の制限）。</summary>
    Limited
    ''' <summary>つながらない・プロキシで止められた・時間切れ。</summary>
    Unreachable
    ''' <summary>答えの形が違う・ほかの状態。</summary>
    Malformed
    ''' <summary>取得元が配布フォルダで、配布フォルダを指定していない（02 §11.5）。</summary>
    FolderNotSet
    ''' <summary>配布フォルダの形が違う（手で書き換えた設定など）。</summary>
    FolderInvalid
    ''' <summary>配布フォルダが見つからない・読めない（アクセス拒否・切断・時間切れ）。</summary>
    FolderUnreachable
    ''' <summary>配布フォルダに版の形の zip がない。</summary>
    FolderEmpty
End Enum

''' <summary>更新の確かめの結果。</summary>
Friend NotInheritable Class UpdateCheckResult

    ''' <summary>folder は配布フォルダ（配布フォルダから確かめたとき。わけの文に出す）。</summary>
    Friend Sub New(status As UpdateCheckStatus, release As ReleaseInfo, detail As String, Optional folder As String = Nothing)
        Me.Status = status
        Me.Release = release
        Me.Detail = detail
        Me.Folder = folder
    End Sub

    Friend ReadOnly Property Status As UpdateCheckStatus
    ''' <summary>読めたリリース（Found のときだけ）。</summary>
    Friend ReadOnly Property Release As ReleaseInfo
    ''' <summary>記録に残す詳しいわけ（状態の番号・例外の文）。</summary>
    Friend ReadOnly Property Detail As String
    ''' <summary>配布フォルダ（配布フォルダから確かめたとき。GitHub なら Nothing）。</summary>
    Friend ReadOnly Property Folder As String

    ''' <summary>「今すぐ確かめる」で出す、確かめられなかったわけ（02 §11.1・§11.5）。</summary>
    Friend ReadOnly Property Message As String
        Get
            Select Case Status
                Case UpdateCheckStatus.FolderNotSet
                    Return "新しい版を確かめられませんでした（配布フォルダを指定してください）。"
                Case UpdateCheckStatus.FolderInvalid
                    Return "新しい版を確かめられませんでした（配布フォルダは、ドライブか UNC の絶対パスで指定してください）: " & Folder
                Case UpdateCheckStatus.FolderUnreachable
                    Return "配布フォルダを読めませんでした（つながっているかを確かめてください）: " & Folder
                Case UpdateCheckStatus.FolderEmpty
                    Return "配布フォルダに MarkdownExplorer の zip がありません: " & Folder
                Case UpdateCheckStatus.NotFound
                    Return "新しい版を確かめられませんでした（リポジトリが公開されていないか、リリースがありません）。"
                Case UpdateCheckStatus.Limited
                    Return "新しい版を確かめられませんでした（GitHub の回数の制限です。しばらくしてから確かめてください）。"
                Case UpdateCheckStatus.Unreachable
                    Return "新しい版を確かめられませんでした（GitHub につながりません。ネットワークやプロキシの設定を確かめてください）。"
                Case UpdateCheckStatus.Malformed
                    Return "新しい版を確かめられませんでした（答えの形が想定と違います）。"
                Case Else
                    Return ""
            End Select
        End Get
    End Property

End Class

''' <summary>ダウンロードできなかった（わけは画面に出す文）。</summary>
Friend NotInheritable Class UpdateDownloadException
    Inherits Exception

    Friend Sub New(message As String, Optional inner As Exception = Nothing)
        MyBase.New(message, inner)
    End Sub

End Class

''' <summary>
''' 更新の確かめとダウンロード（02 §11.1・§11.3。04 §10.1）。HTTPS だけ。OS のプロキシと既定の資格情報を使う。自動の転送は切り、転送先が HTTPS であることを
''' 確かめてから自分で追う（技術検証 T10）。送るのは API の決まりの見出しだけ（User-Agent は <c>MarkdownExplorer/&lt;版&gt;</c>）。
''' Debug ビルドだけ、環境変数 <c>MDEXPLORER_DEBUG_UPDATE_URL</c> があれば、確かめる先をその URL にし、<c>http://127.0.0.1</c> を許す（ローカルの偽のサーバー。04 §13）。
''' </summary>
Friend NotInheritable Class UpdateClient
    Implements IDisposable

    ''' <summary>確かめの時間切れ（02 §11.1）。</summary>
    Friend Shared ReadOnly CheckTimeout As TimeSpan = TimeSpan.FromSeconds(15)

    ''' <summary>ダウンロードでデータが届かないまま待つ時間（02 §11.3 の 3）。</summary>
    Friend Shared ReadOnly IdleTimeout As TimeSpan = TimeSpan.FromSeconds(30)

#If DEBUG Then
    ''' <summary>確かめる先の URL を替える環境変数（Debug ビルドだけ。Release には名前も入れない）。</summary>
    Friend Const DebugUrlVariable As String = "MDEXPLORER_DEBUG_UPDATE_URL"
#End If

    Private Const MaxRedirects As Integer = 5

    Private ReadOnly _client As HttpClient
    Private ReadOnly _apiUrl As String
    Private ReadOnly _allowedApiPrefix As String
    Private ReadOnly _allowedPrefix As String
    Private ReadOnly _allowLoopbackHttp As Boolean
    Private ReadOnly _idleTimeout As TimeSpan

    ''' <summary>handler は接続（テストでは偽物）。apiUrl は確かめる先、allowedPrefix はダウンロードの URL の頭。allowLoopbackHttp なら http://127.0.0.1 の転送を許す。</summary>
    Friend Sub New(handler As HttpMessageHandler, apiUrl As String, allowedPrefix As String, allowLoopbackHttp As Boolean, version As Version,
                   Optional idleTimeout As TimeSpan = Nothing)
        _client = New HttpClient(handler, disposeHandler:=True) With {.Timeout = Timeout.InfiniteTimeSpan}
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("MarkdownExplorer/" & UpdateCheck.VersionText(version))
        _apiUrl = apiUrl
        _client.MaxResponseContentBufferSize = MaxCheckResponseBytes
        _allowedApiPrefix = New Uri(apiUrl).GetLeftPart(UriPartial.Authority) & "/"
        _allowedPrefix = allowedPrefix
        _allowLoopbackHttp = allowLoopbackHttp
        _idleTimeout = If(idleTimeout = TimeSpan.Zero, UpdateClient.IdleTimeout, idleTimeout)
    End Sub

    ''' <summary>アプリで使う接続（OS のプロキシ・既定の資格情報。自動の転送は切る）。</summary>
    Friend Shared Function Create(version As Version) As UpdateClient
        Dim handler As New HttpClientHandler() With {
            .AllowAutoRedirect = False, .UseProxy = True, .DefaultProxyCredentials = CredentialCache.DefaultCredentials,
            .AutomaticDecompression = DecompressionMethods.GZip Or DecompressionMethods.Deflate}
#If DEBUG Then
        Dim debugUrl As String = Environment.GetEnvironmentVariable(DebugUrlVariable)
        Dim debugUri As Uri = Nothing
        If Not String.IsNullOrEmpty(debugUrl) AndAlso Uri.TryCreate(debugUrl, UriKind.Absolute, debugUri) AndAlso debugUri.IsLoopback Then
            handler.UseProxy = False
            Return New UpdateClient(handler, debugUrl, debugUri.GetLeftPart(UriPartial.Authority) & "/", True, version)
        End If
#End If
        Return New UpdateClient(handler, UpdateCheck.LatestReleaseUrl, UpdateCheck.GitHubPrefix, False, version)
    End Function

    ''' <summary>ダウンロードの URL として受け付ける頭（<see cref="UpdateCheck.FindPackage"/> に渡す）。</summary>
    Friend ReadOnly Property AllowedPrefix As String
        Get
            Return _allowedPrefix
        End Get
    End Property

    ''' <summary>確かめの答えの大きさの上限（B-UP-03。リリースの JSON は数 KB。変な答えをメモリに読み込まない）。</summary>
    Friend Const MaxCheckResponseBytes As Integer = 2 * 1024 * 1024

    ''' <summary>確かめで追う転送の回数の上限（B-UP-04。リポジトリの名前の変更・移管で、API が転送を返す）。</summary>
    Friend Const MaxCheckRedirects As Integer = 2

    ''' <summary>最新のリリースを確かめる（15 秒で時間切れ）。例外は投げず、結果の種類で返す（取り消しだけは OperationCanceledException）。</summary>
    Friend Async Function CheckAsync(cancellation As CancellationToken) As Task(Of UpdateCheckResult)
        Using timeout As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
            timeout.CancelAfter(CheckTimeout)
            Try
                Dim current As Uri = New Uri(_apiUrl)
                For hop As Integer = 0 To MaxCheckRedirects
                    Using request As New HttpRequestMessage(HttpMethod.Get, current)
                        request.Headers.Accept.ParseAdd("application/vnd.github+json")
                        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28")
                        Using response As HttpResponseMessage = Await _client.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(False)
                            Dim code As Integer = CInt(response.StatusCode)
                            If code = 301 OrElse code = 302 OrElse code = 307 OrElse code = 308 Then
                                ' 転送先が同じ API の置き場（HTTPS）のときだけ、1〜2 回追う（B-UP-04）。ほかの場所へは行かない
                                Dim location As Uri = response.Headers.Location
                                Dim nextUri As Uri = If(location Is Nothing, Nothing, If(location.IsAbsoluteUri, location, New Uri(current, location)))
                                If nextUri Is Nothing OrElse hop >= MaxCheckRedirects OrElse Not IsAllowedScheme(nextUri) OrElse
                                   Not nextUri.AbsoluteUri.StartsWith(_allowedApiPrefix, StringComparison.OrdinalIgnoreCase) Then
                                    Return New UpdateCheckResult(UpdateCheckStatus.Malformed, Nothing, "HTTP " & code.ToString(Globalization.CultureInfo.InvariantCulture) & "（転送先を追えない）")
                                End If
                                current = nextUri
                                Continue For
                            End If
                            If code = 404 Then Return New UpdateCheckResult(UpdateCheckStatus.NotFound, Nothing, "HTTP 404")
                            If code = 403 OrElse code = 429 Then Return New UpdateCheckResult(UpdateCheckStatus.Limited, Nothing, "HTTP " & code.ToString(Globalization.CultureInfo.InvariantCulture))
                            If code <> 200 Then Return New UpdateCheckResult(UpdateCheckStatus.Malformed, Nothing, "HTTP " & code.ToString(Globalization.CultureInfo.InvariantCulture))
                            Dim json As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                            Return New UpdateCheckResult(UpdateCheckStatus.Found, ReleaseInfo.Parse(json), "HTTP 200")
                        End Using
                    End Using
                Next
                Return New UpdateCheckResult(UpdateCheckStatus.Malformed, Nothing, "転送が多すぎる")
            Catch ex As FormatException
                Return New UpdateCheckResult(UpdateCheckStatus.Malformed, Nothing, ex.Message)
            Catch ex As OperationCanceledException When Not cancellation.IsCancellationRequested
                Return New UpdateCheckResult(UpdateCheckStatus.Unreachable, Nothing, "時間切れ（15 秒）")
            Catch ex As HttpRequestException
                Return New UpdateCheckResult(UpdateCheckStatus.Unreachable, Nothing, If(ex.InnerException, ex).Message)
            End Try
        End Using
    End Function

    ''' <summary>ダウンロードの書きかけの名前の後ろ（<c>&lt;zip&gt;.partial</c>）。</summary>
    Friend Const PartialSuffix As String = ".partial"

    ''' <summary>
    ''' アセットを file にダウンロードし、大きさと SHA-256 を確かめる（02 §11.3 の 3・4）。<c>file.partial</c> に書いてから名前を替える。
    ''' 確かめられない・合わないときは <see cref="UpdateDownloadException"/>（書きかけは消す）。取り消しは OperationCanceledException（例外の種類によらず）。
    ''' progress には受け取ったバイト数を知らせる。UI スレッドから呼ぶときは Task.Run で包む（net48 の接続の開始は、プロキシの解決などで呼んだスレッドを止めることがある）。
    ''' </summary>
    Friend Async Function DownloadAsync(asset As ReleaseAsset, file As String, progress As IProgress(Of Long), cancellation As CancellationToken) As Task
        If asset Is Nothing Then Throw New ArgumentNullException(NameOf(asset))
        If Not asset.DownloadUrl.StartsWith(_allowedPrefix, StringComparison.OrdinalIgnoreCase) Then
            Throw New UpdateDownloadException("ダウンロードの URL が想定と違います: " & asset.DownloadUrl)
        End If
        Dim partialFile As String = file & PartialSuffix
        Dim succeeded As Boolean = False
        Try
            Using response As HttpResponseMessage = Await GetFollowingRedirectsAsync(New Uri(asset.DownloadUrl), cancellation).ConfigureAwait(False)
                Directory.CreateDirectory(Path.GetDirectoryName(partialFile))
                Dim received As Long = 0
                Using source As Stream = Await response.Content.ReadAsStreamAsync().ConfigureAwait(False),
                      output As New FileStream(partialFile, FileMode.Create, FileAccess.Write, FileShare.None),
                      hash As SHA256 = SHA256.Create()
                    Dim buffer(81919) As Byte
                    Do
                        Dim read As Integer = Await ReadWithIdleTimeoutAsync(source, buffer, response, cancellation).ConfigureAwait(False)
                        If read <= 0 Then Exit Do
                        received += read
                        If received > asset.Size Then Throw New UpdateDownloadException("ダウンロードした大きさが、リリースの大きさを超えました")
                        hash.TransformBlock(buffer, 0, read, Nothing, 0)
                        Await output.WriteAsync(buffer, 0, read, cancellation).ConfigureAwait(False)
                        If progress IsNot Nothing Then progress.Report(received)
                    Loop
                    hash.TransformFinalBlock(New Byte() {}, 0, 0)
                    If received <> asset.Size Then
                        Throw New UpdateDownloadException(String.Format(Globalization.CultureInfo.InvariantCulture, "ダウンロードが途中で切れました（{0:N0}／{1:N0} バイト）", received, asset.Size))
                    End If
                    Dim actual As String = String.Concat(hash.Hash.Select(Function(b) b.ToString("x2", Globalization.CultureInfo.InvariantCulture)))
                    If Not String.Equals(actual, asset.Sha256, StringComparison.Ordinal) Then
                        Throw New UpdateDownloadException("ダウンロードした中身が壊れています（SHA-256 が合いません）")
                    End If
                End Using
            End Using
            If IO.File.Exists(file) Then IO.File.Delete(file)
            IO.File.Move(partialFile, file)
            succeeded = True
        Catch ex As Exception When cancellation.IsCancellationRequested
            ' 利用者が取り消した（読みの途中のどの例外も、取り消しとして返す）
            Throw New OperationCanceledException("ダウンロードを取り消しました。", ex, cancellation)
        Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is WebException OrElse TypeOf ex Is NotSupportedException
            Throw New UpdateDownloadException("ダウンロードできませんでした（" & ex.Message & "）", ex)
        Finally
            ' うまくいかなかったら（どの例外でも）、書きかけを残さない
            If Not succeeded Then DeletePartial(partialFile)
        End Try
    End Function

    ''' <summary>
    ''' 転送（3xx）を自分で追い、200 の答えを返す（転送先は HTTPS か、許したときだけ http://127.0.0.1）。答えの見出しが <see cref="IdleTimeout"/> の間届かなければ止める。
    ''' </summary>
    Private Async Function GetFollowingRedirectsAsync(start As Uri, cancellation As CancellationToken) As Task(Of HttpResponseMessage)
        Dim current As Uri = start
        For hop As Integer = 0 To MaxRedirects
            Dim response As HttpResponseMessage
            Using headers As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
                headers.CancelAfter(_idleTimeout)
                Try
                    response = Await _client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, headers.Token).ConfigureAwait(False)
                Catch ex As OperationCanceledException When Not cancellation.IsCancellationRequested
                    Throw New UpdateDownloadException("ダウンロードが止まりました（30 秒、答えが届きませんでした）", ex)
                End Try
            End Using
            Dim code As Integer = CInt(response.StatusCode)
            If code = 200 Then Return response
            Dim location As Uri = response.Headers.Location
            response.Dispose()
            If code < 300 OrElse code >= 400 OrElse location Is Nothing Then
                Throw New UpdateDownloadException("ダウンロードできませんでした（HTTP " & code.ToString(Globalization.CultureInfo.InvariantCulture) & "）")
            End If
            Dim nextUri As Uri = If(location.IsAbsoluteUri, location, New Uri(current, location))
            If Not IsAllowedScheme(nextUri) Then Throw New UpdateDownloadException("ダウンロードが HTTPS でない場所へ転送されたので、止めました: " & nextUri.GetLeftPart(UriPartial.Authority))
            current = nextUri
        Next
        Throw New UpdateDownloadException("ダウンロードの転送が多すぎます")
    End Function

    Private Function IsAllowedScheme(uri As Uri) As Boolean
        If uri.Scheme = Uri.UriSchemeHttps Then Return True
        Return _allowLoopbackHttp AndAlso uri.Scheme = Uri.UriSchemeHttp AndAlso uri.IsLoopback
    End Function

    ''' <summary>
    ''' 読む（30 秒データが届かなければ止める）。.NET Framework の応答の流れは、読む途中の取り消しを受けないことがあるので、時間が来たら応答を閉じて読みを終わらせる。
    ''' </summary>
    Private Async Function ReadWithIdleTimeoutAsync(source As Stream, buffer As Byte(), response As HttpResponseMessage, cancellation As CancellationToken) As Task(Of Integer)
        Using idle As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
            idle.CancelAfter(_idleTimeout)
            Using registration As CancellationTokenRegistration = idle.Token.Register(Sub() response.Dispose())
                Try
                    Return Await source.ReadAsync(buffer, 0, buffer.Length, idle.Token).ConfigureAwait(False)
                Catch ex As Exception When idle.IsCancellationRequested AndAlso Not cancellation.IsCancellationRequested AndAlso
                                           (TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is WebException)
                    Throw New UpdateDownloadException("ダウンロードが止まりました（30 秒、データが届きませんでした）", ex)
                End Try
            End Using
        End Using
    End Function

    Private Shared Sub DeletePartial(partialFile As String)
        Try
            If IO.File.Exists(partialFile) Then IO.File.Delete(partialFile)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            If Platform.PlatformLog.Current IsNot Nothing Then Platform.PlatformLog.Current.Write(Core.Logging.LogLevel.Warning, "ダウンロードの書きかけを消せなかった（次の更新・起動で片付ける）: " & partialFile, ex)
        End Try
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        _client.Dispose()
    End Sub

End Class
