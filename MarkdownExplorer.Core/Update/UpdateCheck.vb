Imports System.Globalization

Namespace Update

    ''' <summary>
    ''' 更新の確認の決まり（02 §11。04 §10.1）: 確かめる先、版の比べ方、知らせるか、アセットの選び方。接続は本体（Platform）が行う。
    ''' </summary>
    Public NotInheritable Class UpdateCheck

        Private Sub New()
        End Sub

        ''' <summary>確かめる先のリポジトリ（02 §11.1）。</summary>
        Public Const Repository As String = "tajiriy/MarkdownExplorer"

        ''' <summary>最新のリリースを返す API の URL（認証なし。下書き・プレリリースは含まれない）。</summary>
        Public Const LatestReleaseUrl As String = "https://api.github.com/repos/" & Repository & "/releases/latest"

        ''' <summary>リリースのページ・ダウンロードの URL として受け付ける頭（02 §11.2・§11.3）。</summary>
        Public Const GitHubPrefix As String = "https://github.com/"

        ''' <summary>ダウンロードする zip の大きさの上限（02 §11.3 の 3）。</summary>
        Public Const MaxPackageBytes As Long = 200L * 1024 * 1024

        ''' <summary>版の先頭 3 つ（<c>AssemblyVersion</c> の 4 つ目は使わない）。</summary>
        Public Shared Function Normalize(version As Version) As Version
            If version Is Nothing Then Throw New ArgumentNullException(NameOf(version))
            Return New Version(version.Major, version.Minor, Math.Max(0, version.Build))
        End Function

        ''' <summary>版の表記（<c>X.Y.Z</c>）。</summary>
        Public Shared Function VersionText(version As Version) As String
            Dim normal As Version = Normalize(version)
            Return String.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", normal.Major, normal.Minor, normal.Build)
        End Function

        ''' <summary>配布 zip の名前（<c>release.ps1</c> が作る <c>MarkdownExplorer-vX.Y.Z-win-x64.zip</c>）。</summary>
        Public Shared Function PackageName(version As Version) As String
            Return PackageFolderName(version) & ".zip"
        End Function

        ''' <summary>配布 zip の根のフォルダの名前（<c>MarkdownExplorer-vX.Y.Z-win-x64</c>。<c>release.ps1</c> の zip は、中身をこのフォルダにまとめる）。</summary>
        Public Shared Function PackageFolderName(version As Version) As String
            Return "MarkdownExplorer-v" & VersionText(version) & "-win-x64"
        End Function

        ''' <summary>release の版（タグ）が current より新しいか。タグが <c>vX.Y.Z</c> の形でなければ False。</summary>
        Public Shared Function IsNewer(release As ReleaseInfo, current As Version) As Boolean
            If release Is Nothing Then Throw New ArgumentNullException(NameOf(release))
            If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
            Return release.Version IsNot Nothing AndAlso release.Version > Normalize(current)
        End Function

        ''' <summary>
        ''' 知らせるか（02 §11.2）: 新しい版で、起動時の確認（manual が False）なら、飛ばした版（skippedVersion。<c>X.Y.Z</c>）でないこと。
        ''' 「今すぐ確かめる」（manual）なら、飛ばした版も知らせる。
        ''' </summary>
        Public Shared Function ShouldNotify(release As ReleaseInfo, current As Version, skippedVersion As String, manual As Boolean) As Boolean
            If Not IsNewer(release, current) Then Return False
            If manual OrElse String.IsNullOrWhiteSpace(skippedVersion) Then Return True
            Return Not String.Equals(skippedVersion.Trim(), VersionText(release.Version), StringComparison.Ordinal)
        End Function

        ''' <summary>
        ''' 更新に使うアセットを選ぶ（02 §11.3 の 3・4）: 名前が <see cref="PackageName"/> のもの。URL が allowedPrefix（既定は <see cref="GitHubPrefix"/>）で始まり、
        ''' 大きさが 1 バイト以上 <see cref="MaxPackageBytes"/> 以下で、<c>digest</c> が SHA-256 の形であること。合わなければ Nothing を返し、problem にわけ。
        ''' </summary>
        Public Shared Function FindPackage(release As ReleaseInfo, ByRef problem As String, Optional allowedPrefix As String = GitHubPrefix) As ReleaseAsset
            If release Is Nothing Then Throw New ArgumentNullException(NameOf(release))
            problem = Nothing
            If release.Version Is Nothing Then
                problem = "リリースのタグが版の形（vX.Y.Z）ではありません: " & release.TagName
                Return Nothing
            End If
            Dim name As String = PackageName(release.Version)
            Dim asset As ReleaseAsset = release.Assets.FirstOrDefault(Function(item) String.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
            If asset Is Nothing Then
                problem = "リリースに " & name & " がありません"
            ElseIf Not asset.DownloadUrl.StartsWith(allowedPrefix, StringComparison.OrdinalIgnoreCase) Then
                problem = "ダウンロードの URL が想定と違います: " & asset.DownloadUrl
            ElseIf asset.Size <= 0 OrElse asset.Size > MaxPackageBytes Then
                problem = String.Format(CultureInfo.InvariantCulture, "zip の大きさが想定と違います（{0:N0} バイト）", asset.Size)
            ElseIf asset.Sha256 Is Nothing Then
                problem = "リリースに SHA-256 のハッシュ（digest）がないので、ダウンロードした中身を確かめられません"
            Else
                Return asset
            End If
            Return Nothing
        End Function

        ''' <summary>リリースのページとして開いてよい URL か（<see cref="GitHubPrefix"/> で始まる。既定のブラウザに渡すため）。</summary>
        Public Shared Function IsAllowedPageUrl(url As String) As Boolean
            Return Not String.IsNullOrEmpty(url) AndAlso url.StartsWith(GitHubPrefix, StringComparison.OrdinalIgnoreCase) AndAlso Not url.Any(Function(c) c <= " "c OrElse c = """"c OrElse c = ChrW(&H7F))
        End Function

    End Class

End Namespace
