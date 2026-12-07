Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>更新の確認の決まり（02 §11。04 §10.1。M4-62）: 版の比べ方、知らせるか、アセットの選び方。</summary>
<TestClass>
Public Class UpdateCheckTests

    Private Shared ReadOnly Sha As String = New String("b"c, 64)

    Private Shared Function Release(tag As String, ParamArray assets As String()) As ReleaseInfo
        Dim items As String = String.Join(",", assets)
        Return ReleaseInfo.Parse("{ ""tag_name"": """ & tag & """, ""assets"": [" & items & "] }")
    End Function

    Private Shared Function Asset(name As String, Optional size As Long = 1000, Optional digest As String = Nothing,
                                  Optional url As String = Nothing) As String
        Dim digestText As String = If(digest Is Nothing, "null", """" & digest & """")
        Return String.Format(Globalization.CultureInfo.InvariantCulture, "{{ ""name"": ""{0}"", ""size"": {1}, ""digest"": {2}, ""browser_download_url"": ""{3}"" }}",
                             name, size, digestText, If(url, "https://github.com/tajiriy/MarkdownExplorer/releases/download/v/" & name))
    End Function

    ''' <summary>版は先頭 3 つで比べる（AssemblyVersion の 4 つ目は見ない）。タグが版の形でなければ新しくない。</summary>
    <TestMethod>
    Public Sub ComparesFirstThreeParts()
        Dim current As New Version(0, 9, 0, 0)
        Assert.IsTrue(UpdateCheck.IsNewer(Release("v0.9.1"), current))
        Assert.IsTrue(UpdateCheck.IsNewer(Release("v0.10.0"), current), "数として比べる（0.10 は 0.9 より新しい）")
        Assert.IsTrue(UpdateCheck.IsNewer(Release("v1.0.0"), current))
        Assert.IsFalse(UpdateCheck.IsNewer(Release("v0.9.0"), current), "同じ版")
        Assert.IsFalse(UpdateCheck.IsNewer(Release("v0.9.0"), New Version(0, 9, 0, 7)), "4 つ目が違っても同じ版")
        Assert.IsFalse(UpdateCheck.IsNewer(Release("v0.8.9"), current))
        Assert.IsFalse(UpdateCheck.IsNewer(Release("latest"), current))
        Assert.AreEqual("0.9.0", UpdateCheck.VersionText(current))
    End Sub

    ''' <summary>起動時の確認では飛ばした版を知らせない。「今すぐ確かめる」では知らせる。もっと新しい版は知らせる。</summary>
    <TestMethod>
    Public Sub HonorsSkippedVersionOnlyOnStartup()
        Dim current As New Version(0, 9, 0, 0)
        Dim candidate As ReleaseInfo = Release("v0.9.1")
        Assert.IsTrue(UpdateCheck.ShouldNotify(candidate, current, Nothing, manual:=False))
        Assert.IsFalse(UpdateCheck.ShouldNotify(candidate, current, "0.9.1", manual:=False))
        Assert.IsFalse(UpdateCheck.ShouldNotify(candidate, current, " 0.9.1 ", manual:=False))
        Assert.IsTrue(UpdateCheck.ShouldNotify(candidate, current, "0.9.1", manual:=True))
        Assert.IsTrue(UpdateCheck.ShouldNotify(Release("v0.9.2"), current, "0.9.1", manual:=False), "飛ばした版より新しい版は知らせる")
        Assert.IsFalse(UpdateCheck.ShouldNotify(Release("v0.9.0"), current, Nothing, manual:=True), "新しくなければ知らせない")
    End Sub

    ''' <summary>配布 zip と根のフォルダの名前は release.ps1 と同じ。</summary>
    <TestMethod>
    Public Sub NamesPackagesLikeReleaseScript()
        Assert.AreEqual("MarkdownExplorer-v0.9.1-win-x64.zip", UpdateCheck.PackageName(New Version(0, 9, 1)))
        Assert.AreEqual("MarkdownExplorer-v0.9.1-win-x64", UpdateCheck.PackageFolderName(New Version(0, 9, 1, 0)))
    End Sub

    ''' <summary>アセットは名前で選び、URL・大きさ・digest を確かめる。合わなければ Nothing とわけ。</summary>
    <TestMethod>
    Public Sub FindsPackageAndChecksIt()
        Dim name As String = "MarkdownExplorer-v0.9.1-win-x64.zip"
        Dim problem As String = Nothing
        Dim found As ReleaseAsset = UpdateCheck.FindPackage(Release("v0.9.1", Asset("other.zip", digest:="sha256:" & Sha), Asset(name, digest:="sha256:" & Sha)), problem)
        Assert.IsNotNull(found)
        Assert.AreEqual(name, found.Name)
        Assert.IsNull(problem)
        Dim cases As New Dictionary(Of String, ReleaseInfo) From {
            {"名前のアセットがない", Release("v0.9.1", Asset("MarkdownExplorer-v0.9.0-win-x64.zip", digest:="sha256:" & Sha))},
            {"digest がない", Release("v0.9.1", Asset(name))},
            {"digest がほかの算法", Release("v0.9.1", Asset(name, digest:="sha512:" & New String("c"c, 128)))},
            {"大きさが 0", Release("v0.9.1", Asset(name, size:=0, digest:="sha256:" & Sha))},
            {"大きさが上限を超える", Release("v0.9.1", Asset(name, size:=UpdateCheck.MaxPackageBytes + 1, digest:="sha256:" & Sha))},
            {"URL が github.com でない", Release("v0.9.1", Asset(name, digest:="sha256:" & Sha, url:="http://github.com/x/" & name))},
            {"タグが版の形でない", Release("latest", Asset(name, digest:="sha256:" & Sha))}}
        For Each pair As KeyValuePair(Of String, ReleaseInfo) In cases
            problem = Nothing
            Assert.IsNull(UpdateCheck.FindPackage(pair.Value, problem), pair.Key)
            Assert.IsFalse(String.IsNullOrEmpty(problem), pair.Key)
        Next
        ' 確かめの手順（Debug の偽のサーバー）では、受け付ける URL の頭を替えられる
        problem = Nothing
        Assert.IsNotNull(UpdateCheck.FindPackage(Release("v0.9.1", Asset(name, digest:="sha256:" & Sha, url:="http://127.0.0.1:5000/" & name)), problem, "http://127.0.0.1:5000/"))
    End Sub

    ''' <summary>既定のブラウザで開くのは https://github.com/ で始まる URL だけ。</summary>
    <TestMethod>
    Public Sub AllowsOnlyGitHubPages()
        Assert.IsTrue(UpdateCheck.IsAllowedPageUrl("https://github.com/tajiriy/MarkdownExplorer/releases/tag/v0.9.1"))
        For Each url As String In {Nothing, "", "http://github.com/x", "https://github.com.evil.example/x", "https://example.com/", "https://github.com/x"" --y", "file:///C:/x"}
            Assert.IsFalse(UpdateCheck.IsAllowedPageUrl(url), url)
        Next
    End Sub

End Class
