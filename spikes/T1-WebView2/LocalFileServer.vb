Imports System.IO
Imports Microsoft.Web.WebView2.Core

''' <summary>
''' Markdown が参照するローカルの画像を https://file.mdexplorer.example/&lt;符号化した絶対パス&gt; で返す（04 §7、§7.1）。
''' WebResourceRequested で受け、GetDeferral で応答を遅らせて、ファイルの読み込みは UI スレッドの外で行う。
''' 返すのは画像の MIME 型のファイルだけ。UNC パスは、表示中の文書と同じ共有の中だけ返す。
''' </summary>
Friend NotInheritable Class LocalFileServer

    Friend Const HostName As String = "file.mdexplorer.example"
    Friend Const Origin As String = "https://" & HostName & "/"

    ''' <summary>テスト用: 名前に "slow" を含む画像は、この時間だけ待ってから返す（遅い NAS を模す）。</summary>
    Private Const SlowDelayMilliseconds As Integer = 3000

    ''' <summary>返してよい画像の拡張子と MIME 型（04 §7.1）。</summary>
    Private Shared ReadOnly ImageTypes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {".png", "image/png"}, {".jpg", "image/jpeg"}, {".jpeg", "image/jpeg"}, {".gif", "image/gif"},
        {".bmp", "image/bmp"}, {".webp", "image/webp"}, {".svg", "image/svg+xml"}, {".ico", "image/x-icon"}}

    Private ReadOnly _webView As CoreWebView2
    ''' <summary>表示中の文書の共有（\\server\share）。ローカルの文書なら Nothing。</summary>
    Private ReadOnly _documentShare As String

    Private _served As Integer
    Private _rejected As Integer
    Private _failed As Integer
    Private _inFlight As Integer
    Private _firstProblem As String

    ''' <summary>件数が変わったとき（UI スレッドで発生する）。</summary>
    Friend Event StatsChanged As EventHandler

    Friend Sub New(webView As CoreWebView2, documentPath As String)
        _webView = webView
        _documentShare = GetShareRoot(documentPath)
        webView.AddWebResourceRequestedFilter(Origin & "*", CoreWebView2WebResourceContext.All)
        AddHandler webView.WebResourceRequested, AddressOf OnWebResourceRequested
    End Sub

    ''' <summary>別の Markdown を開き直すときに、要求の受け付けをやめる（M0-36。新しい LocalFileServer に差し替える前に呼ぶ）。</summary>
    Friend Sub Detach()
        RemoveHandler _webView.WebResourceRequested, AddressOf OnWebResourceRequested
        _webView.RemoveWebResourceRequestedFilter(Origin & "*", CoreWebView2WebResourceContext.All)
    End Sub

    ''' <summary>配信・拒否・失敗・読み込み中の件数。</summary>
    Friend ReadOnly Property Summary As String
        Get
            Return String.Format("画像: 配信 {0}・拒否 {1}・失敗 {2}・読み込み中 {3}{4}", _served, _rejected, _failed, _inFlight,
                                 If(_firstProblem Is Nothing, "", "（最初の問題: " & _firstProblem & "）"))
        End Get
    End Property

    ''' <summary>絶対パスを仮想 URL にする。パス全体を 1 つの区間として符号化する。</summary>
    Friend Shared Function ToUrl(fullPath As String) As String
        Return Origin & Uri.EscapeDataString(fullPath)
    End Function

    Private Async Sub OnWebResourceRequested(sender As Object, e As CoreWebView2WebResourceRequestedEventArgs)
        Dim requestUri As String = e.Request.Uri
        If Not requestUri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase) Then Return

        ' どの経路でも、抜けるときには必ず応答を設定する。設定しないと、要求がそのままネットワークへ流れるため
        Dim deferral As CoreWebView2Deferral = Nothing
        Dim path As String = ""
        Try
            ' 画像として読み込む要求だけに応える。SVG を文書として開くと、中のスクリプトが CSP なしで動くため（04 §7.1）
            If e.ResourceContext <> CoreWebView2WebResourceContext.Image Then
                Reject(e, "画像以外の読み込み（" & e.ResourceContext.ToString() & "）")
                Return
            End If

            ' System.Uri は区間の中の %5C などを正規化することがあるので、文字列のまま取り出して戻す
            Dim encoded As String = requestUri.Substring(Origin.Length)
            Dim cut As Integer = encoded.IndexOfAny({"?"c, "#"c})
            If cut >= 0 Then encoded = encoded.Substring(0, cut)
            path = Uri.UnescapeDataString(encoded)

            Dim mimeType As String = Nothing
            Dim reason As String = CheckAllowed(path, mimeType)
            If reason IsNot Nothing Then
                Reject(e, reason & ": " & ShortName(path))
                Return
            End If

            deferral = e.GetDeferral()
            _inFlight += 1
            RaiseEvent StatsChanged(Me, EventArgs.Empty)
            Try
                Dim bytes As Byte() = Await Task.Run(Function() ReadImage(path))
                ' 応答の作成は UI スレッドで行う（Await の後は UI スレッドに戻っている）。
                ' 万一、文書として扱われても何も動かないように、CSP と nosniff を付ける
                e.Response = _webView.Environment.CreateWebResourceResponse(
                    New MemoryStream(bytes), 200, "OK",
                    "Content-Type: " & mimeType & vbCrLf &
                    "X-Content-Type-Options: nosniff" & vbCrLf &
                    "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; sandbox")
                _served += 1
            Catch ex As IOException
                ' ファイルがない、フォルダがない、ネットワークの切断など（想定内。記録して 404 を返す）
                _failed += 1
                Note(ex.GetType().Name & ": " & ShortName(path))
                e.Response = _webView.Environment.CreateWebResourceResponse(Nothing, 404, "Not Found", "")
            Catch ex As UnauthorizedAccessException
                _failed += 1
                Note("アクセス拒否: " & ShortName(path))
                e.Response = _webView.Environment.CreateWebResourceResponse(Nothing, 403, "Forbidden", "")
            Finally
                _inFlight -= 1
            End Try
        Catch ex As Exception
            ' 想定外の例外（不正な文字を含むパスなど）。記録し、下の Finally で 500 を返す
            _failed += 1
            Note("想定外の例外 " & ex.GetType().Name & ": " & ShortName(path))
            Debug.WriteLine(ex.ToString())
        Finally
            If e.Response Is Nothing Then
                e.Response = _webView.Environment.CreateWebResourceResponse(Nothing, 500, "Internal Server Error", "")
            End If
            If deferral IsNot Nothing Then deferral.Complete()
            RaiseEvent StatsChanged(Me, EventArgs.Empty)
        End Try
    End Sub

    Private Sub Reject(e As CoreWebView2WebResourceRequestedEventArgs, reason As String)
        _rejected += 1
        Note(reason)
        e.Response = _webView.Environment.CreateWebResourceResponse(Nothing, 403, "Forbidden", "")
    End Sub

    ''' <summary>パスの最後の要素。不正な文字を含んでいても例外にしない（System.IO.Path を使わない）。</summary>
    Private Shared Function ShortName(path As String) As String
        Return path.Substring(path.LastIndexOf("\"c) + 1)
    End Function

    ''' <summary>返してよいかを判定する。よければ Nothing を返し、mimeType に MIME 型を入れる。だめなら理由を返す。</summary>
    Private Function CheckAllowed(path As String, ByRef mimeType As String) As String
        If Not IsAbsolutePath(path) Then Return "絶対パスではない"
        If Not ImageTypes.TryGetValue(System.IO.Path.GetExtension(path), mimeType) Then Return "画像以外"
        Dim imageShare As String = GetShareRoot(path)
        If imageShare IsNot Nothing AndAlso Not String.Equals(imageShare, _documentShare, StringComparison.OrdinalIgnoreCase) Then
            Return "文書と別の共有"
        End If
        Return Nothing
    End Function

    Private Shared Function ReadImage(path As String) As Byte()
        If path.IndexOf("slow", StringComparison.OrdinalIgnoreCase) >= 0 Then
            Threading.Thread.Sleep(SlowDelayMilliseconds)
        End If
        Return File.ReadAllBytes(ToExtendedPath(path))
    End Function

    ''' <summary>問題を記録する。ステータスバーに収まるように、パスはファイル名だけにして渡す。</summary>
    Private Sub Note(problem As String)
        If _firstProblem Is Nothing Then _firstProblem = problem
        Debug.WriteLine("LocalFileServer: " & problem)
    End Sub

    ''' <summary>
    ''' 受け付けるパスの形: ドライブの絶対パス（X:\…）と UNC（\\server\share\…）だけ。
    ''' \\?\ や \\.\ で始まるデバイス形式（\\?\GLOBALROOT\… など）は、共有の判定をすり抜けて
    ''' 外部へ接続できるので受け付けない（仮想 URL は通常のパスからしか作らないため、正しい参照は影響を受けない）。
    ''' </summary>
    Private Shared Function IsAbsolutePath(path As String) As Boolean
        If path.StartsWith("\\", StringComparison.Ordinal) Then
            Dim parts As String() = path.Substring(2).Split("\"c)
            If parts.Length < 3 Then Return False
            Dim server As String = parts(0)
            Return server.Length > 0 AndAlso server <> "?" AndAlso server <> "." AndAlso parts(1).Length > 0
        End If
        Return path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso path(2) = "\"c
    End Function

    ''' <summary>UNC パスなら \\server\share を返す。ローカルのパスなら Nothing。</summary>
    Friend Shared Function GetShareRoot(path As String) As String
        Dim p As String = path
        If p.StartsWith("\\?\UNC\", StringComparison.OrdinalIgnoreCase) Then
            p = "\\" & p.Substring(8)
        ElseIf p.StartsWith("\\?\", StringComparison.Ordinal) Then
            Return Nothing
        End If
        If Not p.StartsWith("\\", StringComparison.Ordinal) Then Return Nothing
        Dim parts As String() = p.Substring(2).Split("\"c)
        If parts.Length < 2 Then Return Nothing
        Return "\\" & parts(0) & "\" & parts(1)
    End Function

    ''' <summary>長いパスを扱えるように \\?\（UNC は \\?\UNC\）を付ける（04 §4.3）。</summary>
    Private Shared Function ToExtendedPath(path As String) As String
        If path.StartsWith("\\?\", StringComparison.Ordinal) Then Return path
        If path.StartsWith("\\", StringComparison.Ordinal) Then Return "\\?\UNC\" & path.Substring(2)
        Return "\\?\" & path
    End Function

End Class
