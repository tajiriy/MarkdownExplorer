Imports System.Security.Cryptography

Namespace Documents

    ''' <summary>
    ''' 表示中のファイル自体（PDF・画像など）の URL（04 §7、M2-07a。<c>https://view.mdexplorer.example/&lt;トークン&gt;/&lt;名前&gt;</c>）。
    ''' WebView2 ごとに 1 つ持ち、その時点の表示対象の 1 ファイルだけに結び付ける。表示対象を変えたら（<see cref="Issue"/>・<see cref="Revoke"/>）、
    ''' 古い URL は使えなくなる。トークンは推測できない乱数（本文から作れる URL ではないが、表示対象でないファイルを返さないため）。どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class ViewTarget

        Private ReadOnly _lock As New Object()
        Private _token As String
        Private _path As String
        Private _allowCloudDownload As Boolean

        ''' <summary>
        ''' path を表示対象にし、その URL を返す（前の URL は使えなくなる）。URL の最後には、ビューア〔PDF〕の題名に出るように名前を付ける。
        ''' allowCloudDownload は、クラウドのみのファイルでも読んでよいか（利用者が「表示する」を押したとき。04 §9）。
        ''' </summary>
        Public Function Issue(path As String, Optional allowCloudDownload As Boolean = False) As String
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim token As String = NewToken()
            SyncLock _lock
                _token = token
                _path = path
                _allowCloudDownload = allowCloudDownload
            End SyncLock
            Dim name As String = path.Substring(path.TrimEnd("\"c).LastIndexOf("\"c) + 1).TrimEnd("\"c)
            Return VirtualHosts.ViewOrigin & token & "/" & Uri.EscapeDataString(If(name.Length = 0, "file", name))
        End Function

        ''' <summary>表示対象をなくす（前の URL は使えなくなる）。</summary>
        Public Sub Revoke()
            SyncLock _lock
                _token = Nothing
                _path = Nothing
                _allowCloudDownload = False
            End SyncLock
        End Sub

        ''' <summary>
        ''' url が今の表示対象の URL なら、そのパスを返す（トークンの後の名前、「?」「#」の後〔PDF の <c>#page=2</c> など〕は見ない）。
        ''' </summary>
        Public Function TryResolve(url As String, ByRef path As String, ByRef allowCloudDownload As Boolean) As Boolean
            path = Nothing
            allowCloudDownload = False
            If url Is Nothing OrElse Not url.StartsWith(VirtualHosts.ViewOrigin, StringComparison.OrdinalIgnoreCase) Then Return False
            Dim rest As String = url.Substring(VirtualHosts.ViewOrigin.Length)
            Dim cut As Integer = rest.IndexOfAny({"/"c, "?"c, "#"c})
            Dim token As String = If(cut >= 0, rest.Substring(0, cut), rest)
            If token.Length = 0 Then Return False
            SyncLock _lock
                If _token Is Nothing OrElse Not String.Equals(token, _token, StringComparison.Ordinal) Then Return False
                path = _path
                allowCloudDownload = _allowCloudDownload
                Return True
            End SyncLock
        End Function

        ''' <summary>推測できないトークン（128 ビットの乱数を 16 進で）。</summary>
        Private Shared Function NewToken() As String
            Dim bytes(15) As Byte
            Using random As RandomNumberGenerator = RandomNumberGenerator.Create()
                random.GetBytes(bytes)
            End Using
            Return String.Concat(bytes.Select(Function(b) b.ToString("x2")))
        End Function

    End Class

End Namespace
