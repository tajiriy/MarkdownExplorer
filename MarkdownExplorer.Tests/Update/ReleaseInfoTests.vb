Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>GitHub のリリースの答えの読み取り（02 §11.1。04 §10.1。M4-62）。</summary>
<TestClass>
Public Class ReleaseInfoTests

    Private Const Digest As String = "sha256:1A662C450CA83BB7CED24C15A5434BD99A5A03A063E2C5622EAA2EF7B4E58731"

    ''' <summary>使う項目を読み、ほかの項目は無視する。digest は小文字の 16 進にする。</summary>
    <TestMethod>
    Public Sub ReadsReleaseFields()
        Dim json As String = "{ ""tag_name"": ""v0.9.1"", ""name"": ""x"", ""draft"": false, ""body"": ""変更点\r\n- a"", ""html_url"": ""https://github.com/o/r/releases/tag/v0.9.1""," &
                             " ""assets"": [ { ""name"": ""MarkdownExplorer-v0.9.1-win-x64.zip"", ""size"": 5562521, ""digest"": """ & Digest & """," &
                             " ""browser_download_url"": ""https://github.com/o/r/releases/download/v0.9.1/MarkdownExplorer-v0.9.1-win-x64.zip"", ""uploader"": {} } ] }"
        Dim release As ReleaseInfo = ReleaseInfo.Parse(json)
        Assert.AreEqual("v0.9.1", release.TagName)
        Assert.AreEqual(New Version(0, 9, 1), release.Version)
        Assert.AreEqual("変更点" & vbCrLf & "- a", release.Notes)
        Assert.AreEqual("https://github.com/o/r/releases/tag/v0.9.1", release.PageUrl)
        Assert.AreEqual(1, release.Assets.Count)
        Dim asset As ReleaseAsset = release.Assets(0)
        Assert.AreEqual("MarkdownExplorer-v0.9.1-win-x64.zip", asset.Name)
        Assert.AreEqual(5562521L, asset.Size)
        Assert.AreEqual(Digest.Substring(7).ToLowerInvariant(), asset.Sha256)
    End Sub

    ''' <summary>本文・ページ・アセットがなくても読める。形の違うアセット（名前・URL が文字列でない、大きさが数でない、オブジェクトでない）は除く。</summary>
    <TestMethod>
    Public Sub ToleratesMissingAndMalformedFields()
        Dim bare As ReleaseInfo = ReleaseInfo.Parse("{ ""tag_name"": ""v1.0.0"", ""body"": null }")
        Assert.AreEqual("", bare.Notes)
        Assert.AreEqual("", bare.PageUrl)
        Assert.AreEqual(0, bare.Assets.Count)
        Dim json As String = "{ ""tag_name"": ""v1.0.0"", ""assets"": [ 1, { ""name"": 2, ""size"": 1, ""browser_download_url"": ""u"" }," &
                             " { ""name"": ""a"", ""size"": ""1"", ""browser_download_url"": ""u"" }, { ""name"": ""b"", ""size"": 1 }," &
                             " { ""name"": ""huge"", ""size"": 99999999999999999999, ""browser_download_url"": ""u"" }," &
                             " { ""name"": ""float"", ""size"": 1.5, ""browser_download_url"": ""u"" }," &
                             " { ""name"": ""ok"", ""size"": 3, ""browser_download_url"": ""u"", ""digest"": null } ] }"
        Dim release As ReleaseInfo = ReleaseInfo.Parse(json)
        Assert.AreEqual(1, release.Assets.Count)
        Assert.AreEqual("ok", release.Assets(0).Name)
        Assert.IsNull(release.Assets(0).Sha256, "digest がなければ Nothing")
    End Sub

    ''' <summary>JSON でない・オブジェクトでない・tag_name が文字列でないときは FormatException。</summary>
    <TestMethod>
    Public Sub RejectsMalformedResponses()
        For Each json As String In {"", "<html>", "[]", "{ }", "{ ""tag_name"": 1 }", "{ ""message"": ""Not Found"" }"}
            Assert.ThrowsExactly(Of FormatException)(Function() ReleaseInfo.Parse(json), json)
        Next
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() ReleaseInfo.Parse(Nothing))
    End Sub

    ''' <summary>タグは vX.Y.Z（数 3 つ）だけを版にする。</summary>
    <TestMethod>
    Public Sub ParsesOnlyVersionTags()
        Assert.AreEqual(New Version(0, 9, 1), ReleaseInfo.ParseTag("v0.9.1"))
        Assert.AreEqual(New Version(10, 20, 300), ReleaseInfo.ParseTag("v10.20.300"))
        For Each tag As String In {Nothing, "", "0.9.1", "v0.9", "v0.9.1.0", "v0.9.1-beta", "V0.9.1", " v0.9.1", "v1.2.x", "v9999999999.0.0",
                                   "v1.2.3" & vbLf, "v１.2.3", "v" & ChrW(&H661) & ".2.3"}
            Assert.IsNull(ReleaseInfo.ParseTag(tag), tag)
        Next
    End Sub

    ''' <summary>digest は sha256: と 16 進 64 文字だけを受ける（ほかの算法・長さ・null は Nothing）。</summary>
    <TestMethod>
    Public Sub ParsesOnlySha256Digests()
        Assert.AreEqual(New String("a"c, 64), ReleaseInfo.ParseSha256("sha256:" & New String("A"c, 64)))
        For Each digest As String In {Nothing, "", New String("a"c, 64), "sha512:" & New String("a"c, 128), "sha256:" & New String("a"c, 63), "sha256:" & New String("g"c, 64), "md5:00"}
            Assert.IsNull(ReleaseInfo.ParseSha256(digest), digest)
        Next
    End Sub

End Class
