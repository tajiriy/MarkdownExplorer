Namespace Documents

    ''' <summary>
    ''' プレビュー・ビューワのページが使う仮想ホスト（04 §7）。どれも <c>*.mdexplorer.example</c>（予約されたドメインなので、外の誰かのものにならない）。
    ''' </summary>
    Public NotInheritable Class VirtualHosts

        Private Sub New()
        End Sub

        ''' <summary>仮想ホストのドメイン（先頭の「.」を含む）。</summary>
        Public Const Domain As String = ".mdexplorer.example"

        ''' <summary>アプリの資産（テンプレート・CSS・スクリプト）のホスト名。</summary>
        Public Const AppHostName As String = "app" & Domain

        ''' <summary>アプリの資産の起点（末尾の「/」を含む）。</summary>
        Public Const AppOrigin As String = "https://" & AppHostName & "/"

        ''' <summary>Markdown が参照するローカルファイル（画像）の起点（末尾の「/」を含む）。</summary>
        Public Const FileOrigin As String = "https://file" & Domain & "/"

        ''' <summary>表示中のファイル自体（PDF・画像など）の起点（末尾の「/」を含む。M2-07a）。</summary>
        Public Const ViewOrigin As String = "https://view" & Domain & "/"

        ''' <summary>URI のホストが仮想ホストのどれか（大文字・小文字は区別しない。末尾の「.」〔完全修飾の書き方〕は除いて比べる）。</summary>
        Public Shared Function IsVirtualHost(host As String) As Boolean
            If String.IsNullOrEmpty(host) Then Return False
            Dim name As String = host.TrimEnd("."c)
            Return name.EndsWith(Domain, StringComparison.OrdinalIgnoreCase) OrElse
                String.Equals(name, Domain.Substring(1), StringComparison.OrdinalIgnoreCase)
        End Function

    End Class

    ''' <summary>
    ''' ローカルファイルの仮想 URL（04 §7。<c>https://file.mdexplorer.example/&lt;符号化した絶対パス&gt;</c>）。絶対パス全体を 1 つの区間として符号化するので、
    ''' ドライブのパスと UNC を同じ形で扱える。戻すときは <see cref="System.Uri"/> を通さない（区間の中の <c>%5C</c> などを正規化させないため。技術検証 T1）。
    ''' </summary>
    Public NotInheritable Class LocalFileUrl

        Private Sub New()
        End Sub

        ''' <summary>絶対パスを仮想 URL にする。fragment（「#」の後。符号化しない形）があれば付ける。</summary>
        Public Shared Function FromPath(path As String, Optional fragment As String = Nothing) As String
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim url As String = VirtualHosts.FileOrigin & Uri.EscapeDataString(path)
            If Not String.IsNullOrEmpty(fragment) Then url &= "#" & Uri.EscapeDataString(fragment)
            Return url
        End Function

        ''' <summary>
        ''' 仮想 URL ならパスに戻す（「?」の後は捨て、「#」の後は fragment に入れる）。仮想 URL でなければ False。戻したパスが受け付ける形かは
        ''' 見ない（<see cref="ContentPolicy.IsAcceptedPath"/> で判定する）。
        ''' </summary>
        Public Shared Function TryGetPath(url As String, ByRef path As String, ByRef fragment As String) As Boolean
            path = Nothing
            fragment = Nothing
            If url Is Nothing OrElse Not url.StartsWith(VirtualHosts.FileOrigin, StringComparison.OrdinalIgnoreCase) Then Return False
            Dim encoded As String = url.Substring(VirtualHosts.FileOrigin.Length)
            Dim hash As Integer = encoded.IndexOf("#"c)
            If hash >= 0 Then
                fragment = Uri.UnescapeDataString(encoded.Substring(hash + 1))
                encoded = encoded.Substring(0, hash)
            End If
            Dim query As Integer = encoded.IndexOf("?"c)
            If query >= 0 Then encoded = encoded.Substring(0, query)
            path = Uri.UnescapeDataString(encoded)
            Return True
        End Function

    End Class

End Namespace
