Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Threading
Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 更新の確かめ・ダウンロード・準備（02 §11.1・§11.3。04 §10.1。M4-64）。接続は偽の HttpMessageHandler で作る（ネットワークにはつながない）。
''' </summary>
<TestClass>
Public Class UpdateClientTests

    Private Const ApiUrl As String = "https://api.example.test/repos/o/r/releases/latest"

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    ''' <summary>要求ごとに、決めた答えを返す偽の接続（受けた要求を覚える）。</summary>
    Private NotInheritable Class FakeHandler
        Inherits HttpMessageHandler

        Private ReadOnly _respond As Func(Of HttpRequestMessage, HttpResponseMessage)
        Friend ReadOnly Requests As New List(Of HttpRequestMessage)()

        Friend Sub New(respond As Func(Of HttpRequestMessage, HttpResponseMessage))
            _respond = respond
        End Sub

        Protected Overrides Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            cancellationToken.ThrowIfCancellationRequested()
            Requests.Add(request)
            Return Task.FromResult(_respond(request))
        End Function

    End Class

    Private Shared Function Reply(code As HttpStatusCode, Optional body As Byte() = Nothing, Optional location As String = Nothing) As HttpResponseMessage
        Dim response As New HttpResponseMessage(code) With {.Content = New ByteArrayContent(If(body, New Byte() {}))}
        If location IsNot Nothing Then response.Headers.Location = New Uri(location)
        Return response
    End Function

    Private Shared Function Client(handler As FakeHandler) As UpdateClient
        Return New UpdateClient(handler, ApiUrl, UpdateCheck.GitHubPrefix, False, New Version(0, 9, 0, 0))
    End Function

    Private Shared Function Sha256Of(bytes As Byte()) As String
        Using hash As SHA256 = SHA256.Create()
            Return String.Concat(hash.ComputeHash(bytes).Select(Function(b) b.ToString("x2", Globalization.CultureInfo.InvariantCulture)))
        End Using
    End Function

    Private Shared Function Asset(name As String, bytes As Byte(), Optional url As String = Nothing, Optional size As Long = -1) As ReleaseAsset
        Return New ReleaseAsset(name, If(url, "https://github.com/o/r/releases/download/v0.9.1/" & name), If(size < 0, bytes.Length, size), "sha256:" & Sha256Of(bytes))
    End Function

    ''' <summary>答えの状態ごとに結果の種類を分ける。送る見出しは User-Agent と API の決まりのものだけ。</summary>
    <TestMethod>
    Public Sub ClassifiesCheckResponses()
        Dim json As Byte() = Text.Encoding.UTF8.GetBytes("{ ""tag_name"": ""v0.9.1"", ""body"": ""x"", ""assets"": [] }")
        Dim cases As New Dictionary(Of HttpStatusCode, UpdateCheckStatus) From {
            {HttpStatusCode.NotFound, UpdateCheckStatus.NotFound}, {HttpStatusCode.Forbidden, UpdateCheckStatus.Limited},
            {CType(429, HttpStatusCode), UpdateCheckStatus.Limited}, {HttpStatusCode.InternalServerError, UpdateCheckStatus.Malformed}}
        For Each pair As KeyValuePair(Of HttpStatusCode, UpdateCheckStatus) In cases
            Using target As UpdateClient = Client(New FakeHandler(Function(r) Reply(pair.Key)))
                Assert.AreEqual(pair.Value, target.CheckAsync(CancellationToken.None).Result.Status, pair.Key.ToString())
            End Using
        Next
        Dim handler As New FakeHandler(Function(r) Reply(HttpStatusCode.OK, json))
        Using target As UpdateClient = Client(handler)
            Dim found As UpdateCheckResult = target.CheckAsync(CancellationToken.None).Result
            Assert.AreEqual(UpdateCheckStatus.Found, found.Status)
            Assert.AreEqual(New Version(0, 9, 1), found.Release.Version)
        End Using
        Dim request As HttpRequestMessage = handler.Requests.Single()
        Assert.AreEqual(ApiUrl, request.RequestUri.ToString())
        Assert.AreEqual("MarkdownExplorer/0.9.0", request.Headers.UserAgent.ToString())
        Using target As UpdateClient = Client(New FakeHandler(Function(r) Reply(HttpStatusCode.OK, Text.Encoding.UTF8.GetBytes("<html>"))))
            Assert.AreEqual(UpdateCheckStatus.Malformed, target.CheckAsync(CancellationToken.None).Result.Status)
        End Using
        Using target As UpdateClient = Client(New FakeHandler(Function(r) As HttpResponseMessage
                                                                  Throw New HttpRequestException("つながらない")
                                                              End Function))
            Dim unreachable As UpdateCheckResult = target.CheckAsync(CancellationToken.None).Result
            Assert.AreEqual(UpdateCheckStatus.Unreachable, unreachable.Status)
            StringAssert.Contains(unreachable.Message, "つながりません")
        End Using
    End Sub

    ''' <summary>HTTPS の転送を自分で追ってダウンロードし、大きさと SHA-256 が合えばファイルにする（書きかけは残らない）。</summary>
    <TestMethod>
    Public Sub DownloadsFollowingHttpsRedirects()
        Dim bytes As Byte() = Text.Encoding.UTF8.GetBytes(New String("z"c, 200000))
        Dim item As ReleaseAsset = Asset("p.zip", bytes)
        Dim handler As New FakeHandler(Function(request)
                                           If request.RequestUri.Host = "github.com" Then Return Reply(HttpStatusCode.Found, location:="https://release-assets.example.test/p.zip?x=1")
                                           Return Reply(HttpStatusCode.OK, bytes)
                                       End Function)
        Dim file As String = Path.Combine(_folder, "p.zip")
        Dim reports As New List(Of Long)()
        Using target As UpdateClient = Client(handler)
            target.DownloadAsync(item, file, New SyncProgress(reports), CancellationToken.None).Wait()
        End Using
        CollectionAssert.AreEqual(bytes, IO.File.ReadAllBytes(file))
        Assert.IsFalse(IO.File.Exists(file & UpdateClient.PartialSuffix))
        Assert.AreEqual(2, handler.Requests.Count)
        Assert.AreEqual(CLng(bytes.Length), reports.Last())
    End Sub

    ''' <summary>
    ''' HTTP への転送・URL の頭が違う・大きさが違う（短い・長い）・SHA-256 が違う・404 は、UpdateDownloadException にして書きかけを消す。取り消しは OperationCanceledException。
    ''' </summary>
    <TestMethod>
    Public Sub RejectsUnsafeOrBrokenDownloads()
        Dim bytes As Byte() = Text.Encoding.UTF8.GetBytes("package bytes")
        Dim file As String = Path.Combine(_folder, "p.zip")
        Dim cases As New List(Of Tuple(Of String, ReleaseAsset, Func(Of HttpRequestMessage, HttpResponseMessage))) From {
            Tuple.Create("HTTP への転送", Asset("p.zip", bytes), New Func(Of HttpRequestMessage, HttpResponseMessage)(Function(r) Reply(HttpStatusCode.Found, location:="http://evil.example.test/p.zip"))),
            Tuple.Create("URL の頭が違う", Asset("p.zip", bytes, url:="https://evil.example.test/p.zip"), New Func(Of HttpRequestMessage, HttpResponseMessage)(Function(r) Reply(HttpStatusCode.OK, bytes))),
            Tuple.Create("短い", Asset("p.zip", bytes, size:=bytes.Length + 5), New Func(Of HttpRequestMessage, HttpResponseMessage)(Function(r) Reply(HttpStatusCode.OK, bytes))),
            Tuple.Create("長い", Asset("p.zip", bytes, size:=bytes.Length - 1), New Func(Of HttpRequestMessage, HttpResponseMessage)(Function(r) Reply(HttpStatusCode.OK, bytes))),
            Tuple.Create("SHA-256 が違う", New ReleaseAsset("p.zip", "https://github.com/o/r/p.zip", bytes.Length, "sha256:" & New String("0"c, 64)),
                         New Func(Of HttpRequestMessage, HttpResponseMessage)(Function(r) Reply(HttpStatusCode.OK, bytes))),
            Tuple.Create("404", Asset("p.zip", bytes), New Func(Of HttpRequestMessage, HttpResponseMessage)(Function(r) Reply(HttpStatusCode.NotFound)))}
        For Each item As Tuple(Of String, ReleaseAsset, Func(Of HttpRequestMessage, HttpResponseMessage)) In cases
            Using target As UpdateClient = Client(New FakeHandler(item.Item3))
                Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() target.DownloadAsync(item.Item2, file, Nothing, CancellationToken.None).Wait(), item.Item1)
                Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdateDownloadException), item.Item1)
            End Using
            Assert.IsFalse(IO.File.Exists(file), item.Item1)
            Assert.IsFalse(IO.File.Exists(file & UpdateClient.PartialSuffix), item.Item1 & "（書きかけを消す）")
        Next
        Using cancel As New CancellationTokenSource(), target As UpdateClient = Client(New FakeHandler(Function(r) Reply(HttpStatusCode.OK, bytes)))
            cancel.Cancel()
            Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() target.DownloadAsync(Asset("p.zip", bytes), file, Nothing, cancel.Token).Wait())
            Assert.IsInstanceOfType(thrown.InnerException, GetType(OperationCanceledException))
        End Using
    End Sub

    ''' <summary>答えの見出しが届かない・本文が途中で止まったときは、無通信の時間切れで止める（02 §11.3 の 3。書きかけを残さない）。</summary>
    <TestMethod>
    Public Sub StopsStalledDownloads()
        Dim bytes As Byte() = Text.Encoding.UTF8.GetBytes("package bytes")
        Dim file As String = Path.Combine(_folder, "p.zip")
        Dim stalls As New List(Of HttpMessageHandler) From {New StallingHandler(stallHeaders:=True), New StallingHandler(stallHeaders:=False)}
        For Each handler As HttpMessageHandler In stalls
            Using target As New UpdateClient(handler, ApiUrl, UpdateCheck.GitHubPrefix, False, New Version(0, 9, 0), TimeSpan.FromMilliseconds(200))
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() target.DownloadAsync(Asset("p.zip", bytes), file, Nothing, CancellationToken.None).Wait())
                Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdateDownloadException))
                StringAssert.Contains(thrown.InnerException.Message, "止まりました")
                Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "時間切れで止まる")
            End Using
            Assert.IsFalse(IO.File.Exists(file & UpdateClient.PartialSuffix))
        Next
    End Sub

    ''' <summary>見出しを返さない、または本文を返さないまま止まる偽の接続。</summary>
    Private NotInheritable Class StallingHandler
        Inherits HttpMessageHandler

        Private ReadOnly _stallHeaders As Boolean

        Friend Sub New(stallHeaders As Boolean)
            _stallHeaders = stallHeaders
        End Sub

        Protected Overrides Async Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            If _stallHeaders Then Await Task.Delay(Timeout.Infinite, cancellationToken)
            Return New HttpResponseMessage(HttpStatusCode.OK) With {.Content = New StreamContent(New StallingStream())}
        End Function

    End Class

    ''' <summary>読むと、取り消されるまで返らない流れ。</summary>
    Private NotInheritable Class StallingStream
        Inherits MemoryStream

        Public Overrides Async Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
            Await Task.Delay(Timeout.Infinite, cancellationToken)
            Return 0
        End Function

    End Class

    ''' <summary>
    ''' 準備の流れ（02 §11.3 の 1〜5）: 前の残りを消し（記録は残す）、ダウンロード・展開して、展開した exe の版を確かめる。exe の版がタグと違えば、展開したものを消す。
    ''' </summary>
    <TestMethod>
    Public Sub PreparesAndChecksExtractedVersion()
        Dim updateFolder As String = Path.Combine(_folder, "data", "update")
        Directory.CreateDirectory(Path.Combine(updateFolder, "v0.0.1"))
        IO.File.WriteAllText(Path.Combine(updateFolder, "old.zip" & UpdateClient.PartialSuffix), "x")
        IO.File.WriteAllText(Path.Combine(updateFolder, "journal-20261201.txt"), "keep")
        ' 本体の exe には、版の分かるアセンブリ（Core。0.9.0.0）を使う
        Dim coreVersion As Version = Reflection.AssemblyName.GetAssemblyName(GetType(UpdateCheck).Assembly.Location).Version
        Dim tag As String = "v" & UpdateCheck.VersionText(coreVersion)
        Dim zipBytes As Byte() = MakeReleaseZip(UpdateCheck.PackageFolderName(coreVersion))
        Dim name As String = UpdateCheck.PackageName(coreVersion)
        Dim json As String = "{ ""tag_name"": """ & tag & """, ""assets"": [ { ""name"": """ & name & """, ""size"": " & zipBytes.Length.ToString(Globalization.CultureInfo.InvariantCulture) &
                             ", ""digest"": ""sha256:" & Sha256Of(zipBytes) & """, ""browser_download_url"": ""https://github.com/o/r/releases/download/" & tag & "/" & name & """ } ] }"
        Dim release As ReleaseInfo = ReleaseInfo.Parse(json)
        Dim appFolder As String = Path.Combine(_folder, "app")
        Directory.CreateDirectory(appFolder)
        Using target As UpdateClient = Client(New FakeHandler(Function(r) Reply(HttpStatusCode.OK, zipBytes)))
            Dim prepared As PreparedUpdate = New UpdatePreparer(target, updateFolder, appFolder).PrepareAsync(release, Nothing, CancellationToken.None).Result
            Assert.AreEqual(Path.Combine(updateFolder, "v" & UpdateCheck.VersionText(coreVersion), UpdateCheck.PackageFolderName(coreVersion)), prepared.PackageRoot)
            Assert.IsTrue(IO.File.Exists(Path.Combine(prepared.PackageRoot, "MarkdownExplorer.Updater.exe")))
        End Using
        Assert.IsFalse(Directory.Exists(Path.Combine(updateFolder, "v0.0.1")), "前の残りを消す")
        Assert.IsFalse(IO.File.Exists(Path.Combine(updateFolder, "old.zip" & UpdateClient.PartialSuffix)))
        Assert.IsFalse(IO.File.Exists(Path.Combine(updateFolder, name)), "ダウンロードした zip は消す")
        Assert.IsTrue(IO.File.Exists(Path.Combine(updateFolder, "journal-20261201.txt")), "置き換えの記録は残す")
        ' 配布フォルダへ写すとき（02 §11.5）は、確かめた zip を残し、その大きさと SHA-256 を渡す
        Using target As UpdateClient = Client(New FakeHandler(Function(r) Reply(HttpStatusCode.OK, zipBytes)))
            Dim kept As PreparedUpdate = New UpdatePreparer(target, updateFolder, appFolder, keepPackage:=True).PrepareAsync(release, Nothing, CancellationToken.None).Result
            Assert.AreEqual(Path.Combine(updateFolder, name), kept.PackageFile)
            CollectionAssert.AreEqual(zipBytes, IO.File.ReadAllBytes(kept.PackageFile), "ダウンロードした zip を残す")
            Assert.AreEqual(CLng(zipBytes.Length), kept.PackageFileSize)
            Assert.AreEqual(Sha256Of(zipBytes), kept.Sha256)
        End Using
        ' タグの版が exe の版と違えば、展開したものを消して失敗にする
        Dim otherVersion As New Version(coreVersion.Major, coreVersion.Minor, coreVersion.Build + 1)
        Dim otherName As String = UpdateCheck.PackageName(otherVersion)
        Dim otherZip As Byte() = MakeReleaseZip(UpdateCheck.PackageFolderName(otherVersion))
        Dim mismatch As ReleaseInfo = ReleaseInfo.Parse("{ ""tag_name"": ""v" & UpdateCheck.VersionText(otherVersion) & """, ""assets"": [ { ""name"": """ & otherName & """, ""size"": " &
                                                        otherZip.Length.ToString(Globalization.CultureInfo.InvariantCulture) & ", ""digest"": ""sha256:" & Sha256Of(otherZip) &
                                                        """, ""browser_download_url"": ""https://github.com/o/r/" & otherName & """ } ] }")
        Using target As UpdateClient = Client(New FakeHandler(Function(r) Reply(HttpStatusCode.OK, otherZip)))
            Dim preparer As New UpdatePreparer(target, updateFolder, appFolder)
            Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() preparer.PrepareAsync(mismatch, Nothing, CancellationToken.None).Wait())
            Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdatePrepareException))
            StringAssert.Contains(thrown.InnerException.Message, "版")
        End Using
        Assert.IsFalse(Directory.Exists(Path.Combine(updateFolder, "v" & UpdateCheck.VersionText(otherVersion))), "展開したものを消す")
    End Sub

    ''' <summary>確かめ（API）の転送（B-UP-04）: 同じ API の置き場への転送は 2 回まで追う。ほかの場所・HTTP・3 回目・Location のない転送は追わずに Malformed。</summary>
    <TestMethod>
    Public Sub FollowsApiRedirectsOnlyWithinApiHost()
        Dim json As Byte() = Text.Encoding.UTF8.GetBytes("{ ""tag_name"": ""v0.9.1"", ""body"": ""x"", ""assets"": [] }")
        Dim moved As New FakeHandler(Function(r)
                                         If r.RequestUri.AbsolutePath.EndsWith("/latest", StringComparison.Ordinal) Then Return Reply(HttpStatusCode.MovedPermanently, location:="https://api.example.test/repositories/1/releases/latest2")
                                         If r.RequestUri.AbsolutePath.EndsWith("/latest2", StringComparison.Ordinal) Then Return Reply(HttpStatusCode.Redirect, location:="https://api.example.test/repositories/1/releases/latest3")
                                         Return Reply(HttpStatusCode.OK, json)
                                     End Function)
        Using target As UpdateClient = Client(moved)
            Assert.AreEqual(UpdateCheckStatus.Found, target.CheckAsync(CancellationToken.None).Result.Status)
        End Using
        Assert.AreEqual(3, moved.Requests.Count, "最初 + 転送 2 回")
        Dim cases As New Dictionary(Of String, Func(Of HttpRequestMessage, HttpResponseMessage)) From {
            {"ほかのホスト", Function(r) Reply(HttpStatusCode.Found, location:="https://evil.example.test/x")},
            {"HTTP", Function(r) Reply(HttpStatusCode.Found, location:="http://api.example.test/x")},
            {"Location がない", Function(r) Reply(HttpStatusCode.Found)},
            {"3 回続く転送", Function(r) Reply(HttpStatusCode.Found, location:="https://api.example.test/again/" & Guid.NewGuid().ToString("N"))}}
        For Each pair As KeyValuePair(Of String, Func(Of HttpRequestMessage, HttpResponseMessage)) In cases
            Dim handler As New FakeHandler(pair.Value)
            Using target As UpdateClient = Client(handler)
                Assert.AreEqual(UpdateCheckStatus.Malformed, target.CheckAsync(CancellationToken.None).Result.Status, pair.Key)
            End Using
            Assert.IsTrue(handler.Requests.Count <= 3, pair.Key)
            Assert.IsFalse(handler.Requests.Any(Function(r) r.RequestUri.Host = "evil.example.test"), pair.Key & "（追わない）")
        Next
    End Sub

    ''' <summary>確かめの答えが大きすぎれば（B-UP-03）、メモリに読み込まずに失敗にする（Found にならない）。</summary>
    <TestMethod>
    Public Sub RefusesHugeCheckResponse()
        Dim huge As Byte() = New Byte(UpdateClient.MaxCheckResponseBytes + 1024) {}
        Using target As UpdateClient = Client(New FakeHandler(Function(r) Reply(HttpStatusCode.OK, huge)))
            Dim result As UpdateCheckResult = target.CheckAsync(CancellationToken.None).Result
            Assert.AreNotEqual(UpdateCheckStatus.Found, result.Status)
        End Using
    End Sub

    ''' <summary>ダウンロードの転送（T-06）: 6 回続く 302 と、Location のない 302 は UpdateDownloadException（書きかけを残さない）。</summary>
    <TestMethod>
    Public Sub StopsEndlessOrBrokenDownloadRedirects()
        Dim bytes As Byte() = Text.Encoding.UTF8.GetBytes("package bytes")
        Dim file As String = Path.Combine(_folder, "p.zip")
        Dim handlers As New List(Of FakeHandler) From {
            New FakeHandler(Function(r) Reply(HttpStatusCode.Found, location:="https://release-assets.example.test/p.zip?n=" & Guid.NewGuid().ToString("N"))),
            New FakeHandler(Function(r) Reply(HttpStatusCode.Found))}
        For Each handler As FakeHandler In handlers
            Using target As UpdateClient = Client(handler)
                Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() target.DownloadAsync(Asset("p.zip", bytes), file, Nothing, CancellationToken.None).Wait())
                Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdateDownloadException))
            End Using
            Assert.IsFalse(IO.File.Exists(file))
            Assert.IsFalse(IO.File.Exists(file & UpdateClient.PartialSuffix))
        Next
        Assert.AreEqual(6, handlers(0).Requests.Count, "最初 + 転送 5 回で止める")
    End Sub

    ''' <summary>管理者として実行しているとき（S-21）と、保存データが exe のフォルダと重なる配置（B-UP-01）は、準備の最初で断る（何もダウンロードしない）。</summary>
    <TestMethod>
    Public Sub RefusesElevatedAndOverlappingPlacement()
        Dim release As ReleaseInfo = ReleaseInfo.Parse("{ ""tag_name"": ""v0.9.1"", ""assets"": [ { ""name"": """ & UpdateCheck.PackageName(New Version(0, 9, 1)) & """, ""size"": 3, ""digest"": ""sha256:" &
                                                       New String("0"c, 64) & """, ""browser_download_url"": ""https://github.com/o/r/releases/download/v0.9.1/x.zip"" } ] }")
        Dim appFolder As String = Path.Combine(_folder, "app")
        Directory.CreateDirectory(appFolder)
        Dim handler As New FakeHandler(Function(r) Reply(HttpStatusCode.OK, New Byte() {1, 2, 3}))
        Using target As UpdateClient = Client(handler)
            Dim elevated As New UpdatePreparer(target, Path.Combine(_folder, "data", "update"), appFolder, elevated:=True)
            Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() elevated.PrepareAsync(release, Nothing, CancellationToken.None).Wait())
            StringAssert.Contains(thrown.InnerException.Message, "管理者として実行している")
            Dim overlapping As New UpdatePreparer(target, Path.Combine(appFolder, "data", "update"), appFolder)
            thrown = Assert.ThrowsExactly(Of AggregateException)(Sub() overlapping.PrepareAsync(release, Nothing, CancellationToken.None).Wait())
            StringAssert.Contains(thrown.InnerException.Message, "重なっている")
        End Using
        Assert.AreEqual(0, handler.Requests.Count, "ダウンロードを始めない")
    End Sub

    ''' <summary>書き込めるかの確かめ（試しのファイルは残さない）。ないフォルダは書き込めない。</summary>
    <TestMethod>
    Public Sub ChecksWritableFolder()
        Assert.IsTrue(UpdatePreparer.CanWrite(_folder))
        Assert.AreEqual(0, Directory.GetFiles(_folder).Length, "試しのファイルを残さない")
        Assert.IsFalse(UpdatePreparer.CanWrite(Path.Combine(_folder, "none")))
    End Sub

    ''' <summary>release.ps1 の形の zip（根のフォルダの中に本体の exe〔Core のアセンブリの写し〕と更新用の exe）を作る。</summary>
    Private Function MakeReleaseZip(rootFolder As String) As Byte()
        Dim staging As String = Path.Combine(_folder, "staging-" & Guid.NewGuid().ToString("N"), rootFolder)
        Directory.CreateDirectory(staging)
        IO.File.Copy(GetType(UpdateCheck).Assembly.Location, Path.Combine(staging, "MarkdownExplorer.exe"))
        IO.File.WriteAllText(Path.Combine(staging, "MarkdownExplorer.Updater.exe"), "updater")
        Dim zip As String = Path.Combine(_folder, Guid.NewGuid().ToString("N") & ".zip")
        ZipFile.CreateFromDirectory(staging, zip, CompressionLevel.Optimal, True, Text.Encoding.UTF8)
        Return IO.File.ReadAllBytes(zip)
    End Function

    ''' <summary>知らせをその場で集める進み具合（Progress(Of T) は別のスレッドへ回すので、テストでは使わない）。</summary>
    Private NotInheritable Class SyncProgress
        Implements IProgress(Of Long)

        Private ReadOnly _reports As List(Of Long)

        Friend Sub New(reports As List(Of Long))
            _reports = reports
        End Sub

        Public Sub Report(value As Long) Implements IProgress(Of Long).Report
            _reports.Add(value)
        End Sub

    End Class

End Class
