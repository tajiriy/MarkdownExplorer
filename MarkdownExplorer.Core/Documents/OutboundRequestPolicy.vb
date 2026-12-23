Namespace Documents

    ''' <summary>
    ''' WebView2 が出す要求のうち、外へ出るものをホストの側で拒むための判定（04 §7。M4-289。S-12）。ページの CSP とサニタイズ（外部の画像の URL を設定に従って
    ''' 落とす）に加えて、どちらかをすり抜けた要求も外へ出さない二重の守り。純粋な関数で、WebView2 には依存しない。
    '''
    ''' 通すもの（応答を入れずに WebView2 の既定の処理に任せる、またはこのアプリの配信が応える）:
    ''' アプリの仮想ホスト（<c>*.mdexplorer.example</c>。アプリの資産・ローカルの画像・表示中のファイル）、<c>data:</c>・<c>blob:</c>・<c>about:</c>、
    ''' ブラウザの内部のスキーム（<c>edge:</c>・<c>chrome:</c>・<c>chrome-extension:</c> など。PDF の内蔵のビューアが使う）。
    ''' 外部の画像の読み込みが ON（表示中のページがそのテンプレート）で、要求の種類が画像なら <c>https:</c> も通す。それ以外
    ''' （<c>http:</c>・<c>ws:</c>・<c>ftp:</c>・<c>file:</c>・知らないスキーム、画像以外の https など）は拒む。
    ''' </summary>
    Public NotInheritable Class OutboundRequestPolicy

        Private Sub New()
        End Sub

        ''' <summary>判定の結果。</summary>
        Public Enum Decision
            ''' <summary>通す（ホストは応答を入れない。WebView2 の既定の処理か、アプリの配信に任せる）。</summary>
            Allow
            ''' <summary>拒む（ホストが 403 を返す）。</summary>
            Deny
        End Enum

        ''' <summary>ブラウザの内部のスキーム（通す）。</summary>
        Private Shared ReadOnly InternalSchemes As String() = {
            "data", "blob", "about", "edge", "chrome", "chrome-extension", "chrome-untrusted", "chrome-error", "devtools", "edge-extension"}

        ''' <summary>
        ''' uri の要求を通すか。isImage は要求の種類が画像か、allowExternalImages は外部の画像（https）を読み込む表示か（設定。表示中のページのテンプレートで決まる）。
        ''' </summary>
        Public Shared Function Decide(uri As String, isImage As Boolean, allowExternalImages As Boolean) As Decision
            ' 空・スキームのない URI（<c>//host/…</c> のような形を含む）は、読めない形なので拒む（安全な側）
            If String.IsNullOrEmpty(uri) Then Return Decision.Deny
            Dim colon As Integer = uri.IndexOf(":"c)
            If colon <= 0 Then Return Decision.Deny
            Dim scheme As String = uri.Substring(0, colon).ToLowerInvariant()
            If Array.IndexOf(InternalSchemes, scheme) >= 0 Then Return Decision.Allow
            If scheme = "http" OrElse scheme = "https" Then
                If IsVirtualHostUri(uri, colon) Then Return Decision.Allow
                If scheme = "https" AndAlso isImage AndAlso allowExternalImages Then Return Decision.Allow
                Return Decision.Deny
            End If
            ' ws・wss・ftp・file・知らないスキーム
            Return Decision.Deny
        End Function

        ''' <summary>http(s) の URI のホストが仮想ホストか（権限部だけを取り出して比べる。ユーザー情報・ポートは除く）。</summary>
        Private Shared Function IsVirtualHostUri(uri As String, colon As Integer) As Boolean
            Dim start As Integer = colon + 1
            If uri.Length < start + 2 OrElse uri(start) <> "/"c OrElse uri(start + 1) <> "/"c Then Return False
            start += 2
            Dim finish As Integer = uri.IndexOfAny({"/"c, "?"c, "#"c, "\"c}, start)
            Dim authority As String = If(finish < 0, uri.Substring(start), uri.Substring(start, finish - start))
            ' ユーザー情報（user@host）があるものは、見かけのホストと実際のホストがずれるので、仮想ホストとは認めない
            If authority.IndexOf("@"c) >= 0 Then Return False
            Dim portAt As Integer = authority.LastIndexOf(":"c)
            Dim host As String = If(portAt >= 0, authority.Substring(0, portAt), authority)
            Return VirtualHosts.IsVirtualHost(host)
        End Function

    End Class

End Namespace
