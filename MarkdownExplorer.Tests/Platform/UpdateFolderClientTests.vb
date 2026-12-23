Imports System.IO
Imports System.IO.Compression
Imports System.Security.Cryptography
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 配布フォルダの確かめと読み書き（02 §11.5。04 §10.1。M4-91・M4-92）。一時フォルダを配布フォルダにし、止まる読み書き・クラウドのみの属性は偽物で作る。
''' </summary>
<TestClass>
Public Class UpdateFolderClientTests

    Private Shared ReadOnly Current As New Version(0, 9, 6, 0)

    Private _folder As String
    Private _dist As String
    Private _work As String

    <TestInitialize>
    Public Sub CreateFolders()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        _dist = Path.Combine(_folder, "dist")
        _work = Path.Combine(_folder, "work")
        Directory.CreateDirectory(_dist)
        Directory.CreateDirectory(_work)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        ' 長いパスのフォルダも消せるように、\\?\ を付けて消す（裏で消している書きかけと競ったら、少し待ってやり直す）
        For attempt As Integer = 1 To 5
            Try
                If Directory.Exists(LongPath.ToExtended(_folder)) Then Directory.Delete(LongPath.ToExtended(_folder), True)
                Return
            Catch ex As IOException When attempt < 5
                Thread.Sleep(200)
            End Try
        Next
    End Sub

    Private Shared Function Client(Optional checkTimeout As TimeSpan = Nothing, Optional idleTimeout As TimeSpan = Nothing,
                                   Optional openRead As Func(Of String, Stream) = Nothing, Optional openWrite As Func(Of String, Stream) = Nothing,
                                   Optional enumerator As IDirectoryEnumerator = Nothing) As UpdateFolderClient
        Return New UpdateFolderClient(If(enumerator, New Platform.Win32DirectoryEnumerator()), checkTimeout, idleTimeout, openRead, openWrite)
    End Function

    Private Shared Function Sha256Of(bytes As Byte()) As String
        Using hash As SHA256 = SHA256.Create()
            Return String.Concat(hash.ComputeHash(bytes).Select(Function(b) b.ToString("x2", Globalization.CultureInfo.InvariantCulture)))
        End Using
    End Function

    Private Shared Function Bytes(count As Integer, Optional seed As Integer = 1) As Byte()
        Dim data(count - 1) As Byte
        Dim random As New Random(seed)
        random.NextBytes(data)
        Return data
    End Function

    ''' <summary>確かめて、配布フォルダのリリースを返す（見つからなければ失敗）。</summary>
    Private Function Check(target As UpdateFolderClient, folder As String, Optional version As Version = Nothing) As ReleaseInfo
        Dim result As UpdateCheckResult = target.CheckAsync(folder, If(version, Current)).Result
        Assert.AreEqual(UpdateCheckStatus.Found, result.Status, result.Detail)
        Return result.Release
    End Function

    ' ---- 確かめる ----

    ''' <summary>いちばん新しい版の zip を選び、今の版より新しければリリースノートを読む（BOM に従う）。新しくなければ読まない。</summary>
    <TestMethod>
    Public Sub ChecksLatestPackageAndNotes()
        File.WriteAllBytes(Path.Combine(_dist, "MarkdownExplorer-v0.9.5-win-x64.zip"), Bytes(10))
        File.WriteAllBytes(Path.Combine(_dist, "MarkdownExplorer-v0.9.7-win-x64.zip"), Bytes(30))
        File.WriteAllBytes(Path.Combine(_dist, "MarkdownExplorer-v0.9.8-win-x64.zip.partial"), Bytes(5))
        File.WriteAllText(Path.Combine(_dist, "MarkdownExplorer-v0.9.7-win-x64.md"), "## 0.9.7" & vbCrLf & "- 配布フォルダ", New Text.UTF8Encoding(True))
        Dim release As ReleaseInfo = Check(Client(), _dist & "\")
        Assert.AreEqual(New Version(0, 9, 7), release.Version)
        Assert.AreEqual(_dist, release.PackageFolder, "欄の値をそろえた形")
        Assert.AreEqual(30L, release.PackageSize)
        Assert.AreEqual("## 0.9.7" & vbCrLf & "- 配布フォルダ", release.Notes)
        Assert.AreEqual("", Check(Client(), _dist, New Version(0, 9, 7)).Notes, "今の版より新しくなければ読まない")
        ' 1MB を超えるリリースノートは読まない
        File.WriteAllBytes(Path.Combine(_dist, "MarkdownExplorer-v0.9.7-win-x64.md"), New Byte(CInt(UpdateFolderPackages.MaxNotesBytes)) {})
        StringAssert.Contains(Check(Client(), _dist).Notes, "リリースノートを読めませんでした: 1MB を超えています")
    End Sub

    ''' <summary>確かめられないときの種類と、画面に出すわけ（配布フォルダのパスを含む）。</summary>
    <TestMethod>
    Public Sub ClassifiesFolderProblems()
        Dim target As UpdateFolderClient = Client()
        Assert.AreEqual(UpdateCheckStatus.FolderNotSet, target.CheckAsync("  ", Current).Result.Status)
        Assert.AreEqual(UpdateCheckStatus.FolderNotSet, target.CheckAsync(Nothing, Current).Result.Status)
        Dim invalid As UpdateCheckResult = target.CheckAsync("relative\dist", Current).Result
        Assert.AreEqual(UpdateCheckStatus.FolderInvalid, invalid.Status)
        StringAssert.Contains(invalid.Message, "relative\dist")
        Dim missing As UpdateCheckResult = target.CheckAsync(Path.Combine(_folder, "none"), Current).Result
        Assert.AreEqual(UpdateCheckStatus.FolderUnreachable, missing.Status)
        StringAssert.Contains(missing.Message, Path.Combine(_folder, "none"))
        File.WriteAllText(Path.Combine(_dist, "readme.txt"), "x")
        Directory.CreateDirectory(Path.Combine(_dist, "MarkdownExplorer-v1.0.0-win-x64.zip"))
        Dim empty As UpdateCheckResult = target.CheckAsync(_dist, Current).Result
        Assert.AreEqual(UpdateCheckStatus.FolderEmpty, empty.Status)
        StringAssert.Contains(empty.Message, "zip がありません")
    End Sub

    ''' <summary>列挙で読んだ属性がクラウドのみのリリースノートは、開かない。</summary>
    <TestMethod>
    Public Sub DoesNotReadCloudOnlyNotes()
        Dim recall As FileAttributes = CType(&H400000, FileAttributes)
        Dim entries As New List(Of FileEntry) From {
            New FileEntry("MarkdownExplorer-v0.9.7-win-x64.zip", FileAttributes.Normal, 100, DateTime.UtcNow),
            New FileEntry("MarkdownExplorer-v0.9.7-win-x64.md", FileAttributes.Normal Or recall, 100, DateTime.UtcNow)}
        Dim opened As New List(Of String)()
        Dim target As UpdateFolderClient = Client(enumerator:=New ListEnumerator(Function(path) entries),
                                                  openRead:=Function(path)
                                                                SyncLock opened
                                                                    opened.Add(path)
                                                                End SyncLock
                                                                Throw New FileNotFoundException(path)
                                                            End Function)
        Dim release As ReleaseInfo = Check(target, "\\server\share\dist")
        StringAssert.Contains(release.Notes, "クラウドのみ")
        Assert.AreEqual(0, opened.Count, "中身を読まない（ダウンロードを始めさせない）")
    End Sub

    ''' <summary>
    ''' 列挙が止まったら時間切れで返し、終わるまでの同じ配布フォルダの確かめは、新しく列挙を始めずにそれを待つ（終わっていない列挙はプロセスで共有するので、
    ''' テストごとに別の配布フォルダの名前を使う）。
    ''' </summary>
    <TestMethod>
    Public Sub TimesOutStalledListingWithoutPilingUp()
        Using release As New ManualResetEventSlim(False)
            Dim calls As Integer = 0
            Dim folder As String = "\\stalled-" & Guid.NewGuid().ToString("N") & "\share"
            Dim enumerator As New ListEnumerator(Function(path)
                                                     Interlocked.Increment(calls)
                                                     release.Wait(TimeSpan.FromSeconds(20))
                                                     Return New List(Of FileEntry)()
                                                 End Function)
            Try
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Dim first As UpdateCheckResult = Client(checkTimeout:=TimeSpan.FromMilliseconds(200), enumerator:=enumerator).CheckAsync(folder, Current).Result
                Assert.AreEqual(UpdateCheckStatus.FolderUnreachable, first.Status)
                StringAssert.Contains(first.Detail, "時間切れ")
                Dim second As UpdateCheckResult = Client(checkTimeout:=TimeSpan.FromMilliseconds(200), enumerator:=enumerator).CheckAsync(folder & "\", Current).Result
                Assert.AreEqual(UpdateCheckStatus.FolderUnreachable, second.Status)
                Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(5), "待ち続けない: " & watch.Elapsed.ToString())
                Assert.AreEqual(1, Volatile.Read(calls), "止まった列挙を積み上げない")
            Finally
                release.Set()
            End Try
        End Using
    End Sub

    ''' <summary>260 文字を超える配布フォルダでも、確かめて読み込める（\\?\ を付けて読む）。</summary>
    <TestMethod>
    Public Sub HandlesLongFolderPaths()
        Dim deep As String = _dist
        While deep.Length < 300
            deep = Path.Combine(deep, New String("d"c, 40))
        End While
        Directory.CreateDirectory(LongPath.ToExtended(deep))
        Dim zip As Byte() = Bytes(1000)
        File.WriteAllBytes(LongPath.ToExtended(Path.Combine(deep, "MarkdownExplorer-v0.9.7-win-x64.zip")), zip)
        Dim release As ReleaseInfo = Check(Client(), deep)
        Dim copied As String = Path.Combine(_work, release.PackageName)
        Client().CopyInAsync(release, copied, Nothing, CancellationToken.None).Wait()
        CollectionAssert.AreEqual(zip, File.ReadAllBytes(copied))
    End Sub

    ''' <summary>写す元の zip・写し先が 260 文字を超えるパスでも、写せる（配布フォルダへ写す・配布フォルダから写す。M4-376c）。</summary>
    <TestMethod>
    Public Sub CopiesWithLongPaths()
        Dim name As String = "MarkdownExplorer-v0.9.7-win-x64.zip"
        Dim zip As Byte() = Bytes(5000)
        Dim sourceDir As String = LongFolder(_work)
        Dim distDir As String = LongFolder(_dist)
        Dim localDir As String = LongFolder(Path.Combine(_folder, "local"))
        Dim source As String = Path.Combine(sourceDir, name)
        File.WriteAllBytes(LongPath.ToExtended(source), zip)
        Client().CopyOutAsync(source, Sha256Of(zip), "", New Version(0, 9, 7), distDir, Nothing, CancellationToken.None).Wait()
        Dim release As ReleaseInfo = Check(Client(), distDir)
        Dim copied As String = Path.Combine(localDir, name)
        Client().CopyInAsync(release, copied, Nothing, CancellationToken.None).Wait()
        CollectionAssert.AreEqual(zip, File.ReadAllBytes(LongPath.ToExtended(copied)))
        Assert.AreEqual(0, Directory.GetFiles(LongPath.ToExtended(localDir), "*" & UpdateFolderPackages.PartialSuffix).Length, "書きかけを残さない")
    End Sub

    ''' <summary>baseFolder の下に、全体で 300 文字を超えるフォルダを作って返す。</summary>
    Private Shared Function LongFolder(baseFolder As String) As String
        Dim deep As String = baseFolder
        While deep.Length < 300
            deep = Path.Combine(deep, New String("e"c, 40))
        End While
        Directory.CreateDirectory(LongPath.ToExtended(deep))
        Return deep
    End Function
    ' ---- 配布フォルダから写す ----

    ''' <summary>写して、大きさと（あれば）.sha256 を確かめる。.sha256 は UTF-16 の BOM 付きでも読む。合わない・形が違う・大きさが変わったら止め、何も残さない。</summary>
    <TestMethod>
    Public Sub CopiesInAndVerifiesSha256()
        Dim zip As Byte() = Bytes(200000)
        Dim name As String = "MarkdownExplorer-v0.9.7-win-x64.zip"
        File.WriteAllBytes(Path.Combine(_dist, name), zip)
        Dim side As String = Path.Combine(_dist, name & ".sha256")
        Dim copied As String = Path.Combine(_work, name)
        ' .sha256 がなければ照合せずに写す
        Dim reports As New List(Of Long)()
        Client().CopyInAsync(Check(Client(), _dist), copied, New SyncProgress(reports), CancellationToken.None).Wait()
        CollectionAssert.AreEqual(zip, File.ReadAllBytes(copied))
        Assert.AreEqual(CLng(zip.Length), reports.Last())
        ' UTF-16（BOM 付き。Windows PowerShell 5.1 の > の形）の sha256sum の形
        File.WriteAllText(side, Sha256Of(zip).ToUpperInvariant() & " *" & name & vbCrLf, Text.Encoding.Unicode)
        File.Delete(copied)
        Client().CopyInAsync(Check(Client(), _dist), copied, Nothing, CancellationToken.None).Wait()
        Assert.IsTrue(File.Exists(copied))
        ' 合わない
        File.Delete(copied)
        File.WriteAllText(side, New String("0"c, 64))
        AssertCopyInFails(Check(Client(), _dist), copied, "SHA-256 が合いません")
        ' 形が違う（65 文字の 16 進）
        File.WriteAllText(side, Sha256Of(zip) & "0")
        AssertCopyInFails(Check(Client(), _dist), copied, "形が違います")
        ' 確かめた後に大きくなった
        File.Delete(side)
        Dim checkedRelease As ReleaseInfo = Check(Client(), _dist)
        File.WriteAllBytes(Path.Combine(_dist, name), Bytes(200001))
        AssertCopyInFails(checkedRelease, copied, "確かめた後に変わりました")
        ' 大きさが 0 の zip も候補にし、写すときに止める
        File.WriteAllBytes(Path.Combine(_dist, name), New Byte() {})
        AssertCopyInFails(Check(Client(), _dist), copied, "大きさが想定と違います")
    End Sub

    Private Sub AssertCopyInFails(release As ReleaseInfo, copied As String, message As String)
        Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(Sub() Client().CopyInAsync(release, copied, Nothing, CancellationToken.None).Wait())
        Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdateFolderException))
        StringAssert.Contains(thrown.InnerException.Message, message)
        Assert.IsFalse(File.Exists(copied), "写した zip を残さない")
        WaitUntil(Function() Not File.Exists(copied & UpdateFolderPackages.PartialSuffix), "書きかけを消す")
    End Sub

    ''' <summary>
    ''' 配布フォルダの読みが止まったら、時間切れで止める。取り消しは、読みの終わりを待たずにすぐ戻る。書きかけは後で消える（時間切れの試しの書きかけが消えて
    ''' から〔流れを閉じ終えてから〕、取り消しの試しをする。閉じ終える前に同じ書きかけを開くと「使用中」で読めず、取り消しより先に失敗することがあった。M4-178）。
    ''' </summary>
    <TestMethod>
    Public Sub StopsStalledCopyIn()
        File.WriteAllBytes(Path.Combine(_dist, "MarkdownExplorer-v0.9.7-win-x64.zip"), Bytes(1000))
        Dim release As ReleaseInfo = Check(Client(), _dist)
        Dim stalled As Func(Of String, Stream) = Function(path)
                                                     If path.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) Then Throw New FileNotFoundException(path)
                                                     Return New StalledStream()
                                                 End Function
        Dim copied As String = Path.Combine(_work, release.PackageName)
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(
            Sub() Client(idleTimeout:=TimeSpan.FromMilliseconds(200), openRead:=stalled).CopyInAsync(release, copied, Nothing, CancellationToken.None).Wait())
        Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdateFolderException))
        StringAssert.Contains(thrown.InnerException.Message, "止まりました")
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "時間切れで止める: " & watch.Elapsed.ToString())
        WaitUntil(Function() Not File.Exists(copied & UpdateFolderPackages.PartialSuffix), "書きかけを消す")
        watch.Restart()
        Using cancellation As New CancellationTokenSource(TimeSpan.FromMilliseconds(200))
            thrown = Assert.ThrowsExactly(Of AggregateException)(
                Sub() Client(idleTimeout:=TimeSpan.FromSeconds(30), openRead:=stalled).CopyInAsync(release, copied, Nothing, cancellation.Token).Wait())
        End Using
        Assert.IsInstanceOfType(thrown.InnerException, GetType(OperationCanceledException))
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "読みの終わりを待たない: " & watch.Elapsed.ToString())
        WaitUntil(Function() Not File.Exists(copied & UpdateFolderPackages.PartialSuffix), "書きかけを消す")
    End Sub

    ''' <summary>準備（02 §11.5 の「更新する」）: 配布フォルダの zip を写して展開し、exe の版を確かめる。写した zip は残さない。</summary>
    <TestMethod>
    Public Sub PreparesFromFolder()
        Dim coreVersion As Version = Reflection.AssemblyName.GetAssemblyName(GetType(UpdateCheck).Assembly.Location).Version
        Dim zip As Byte() = MakeReleaseZip(UpdateCheck.PackageFolderName(coreVersion))
        File.WriteAllBytes(Path.Combine(_dist, UpdateCheck.PackageName(coreVersion)), zip)
        File.WriteAllText(Path.Combine(_dist, UpdateCheck.PackageName(coreVersion) & ".sha256"), Sha256Of(zip) & "  " & UpdateCheck.PackageName(coreVersion))
        Dim release As ReleaseInfo = Check(Client(), _dist, New Version(0, 0, 0))
        Dim updateFolder As String = Path.Combine(_folder, "data", "update")
        Dim appFolder As String = Path.Combine(_folder, "app")
        Directory.CreateDirectory(appFolder)
        Using http As UpdateClient = UpdateClient.Create(New Version(0, 0, 0))
            Dim prepared As PreparedUpdate = New UpdatePreparer(http, updateFolder, appFolder, Client(), keepPackage:=True).PrepareAsync(release, Nothing, CancellationToken.None).Result
            Assert.IsTrue(File.Exists(Path.Combine(prepared.PackageRoot, "MarkdownExplorer.Updater.exe")))
            Assert.IsNull(prepared.PackageFile, "配布フォルダのリリースは写し戻さない")
        End Using
        Assert.IsFalse(File.Exists(Path.Combine(updateFolder, UpdateCheck.PackageName(coreVersion))), "写した zip は消す")
        StringAssert.Contains(UpdatePreparer.ManualInstallText(_dist), _dist)
        StringAssert.Contains(UpdatePreparer.ManualInstallText(Nothing), "リリースのページ")
    End Sub

    ' ---- 配布フォルダへ写す ----

    ''' <summary>
    ''' .sha256・リリースノート・zip がそろい（書きかけは残らない）、同じ名前を置き換える。リリースノートが空なら .md を作らない。フォルダがなければ作らずに止める。
    ''' </summary>
    <TestMethod>
    Public Sub CopiesOutAllFiles()
        Dim name As String = "MarkdownExplorer-v0.9.7-win-x64.zip"
        Dim zip As Byte() = Bytes(300000)
        Dim source As String = Path.Combine(_work, name)
        File.WriteAllBytes(source, zip)
        Dim sha As String = Sha256Of(zip)
        File.WriteAllBytes(Path.Combine(_dist, name), Bytes(10, seed:=2))
        File.WriteAllText(Path.Combine(_dist, name & ".sha256"), "old")
        Dim reports As New List(Of Long)()
        Client().CopyOutAsync(source, sha, "## 0.9.7" & vbLf & "- 変更" & vbLf, New Version(0, 9, 7), _dist, New SyncProgress(reports), CancellationToken.None).Wait()
        CollectionAssert.AreEqual(zip, File.ReadAllBytes(Path.Combine(_dist, name)), "同じ名前を置き換える")
        Assert.AreEqual(sha & "  " & name & vbCrLf, File.ReadAllText(Path.Combine(_dist, name & ".sha256")))
        Dim notes As Byte() = File.ReadAllBytes(Path.Combine(_dist, "MarkdownExplorer-v0.9.7-win-x64.md"))
        Assert.AreNotEqual(&HEF, CInt(notes(0)), "BOM を付けない")
        Assert.AreEqual("## 0.9.7" & vbCrLf & "- 変更" & vbCrLf, Text.Encoding.UTF8.GetString(notes), "改行は CRLF")
        Assert.AreEqual(CLng(zip.Length), reports.Last())
        Assert.AreEqual(0, Directory.GetFiles(_dist, "*" & UpdateFolderPackages.PartialSuffix).Length, "書きかけを残さない")
        ' 写したものは、配布フォルダから更新する PC で照合できる
        Dim release As ReleaseInfo = Check(Client(), _dist)
        Client().CopyInAsync(release, Path.Combine(_work, "in", name), Nothing, CancellationToken.None).Wait()
        ' リリースノートが空なら .md を作らない
        Dim other As String = Path.Combine(_folder, "dist2")
        Directory.CreateDirectory(other)
        Client().CopyOutAsync(source, sha, "  ", New Version(0, 9, 7), other, Nothing, CancellationToken.None).Wait()
        CollectionAssert.AreEquivalent({name, name & ".sha256"}, Directory.GetFiles(other).Select(Function(file) Path.GetFileName(file)).ToArray())
        ' フォルダがなければ作らない
        Dim missing As String = Path.Combine(_folder, "none")
        Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(
            Sub() Client().CopyOutAsync(source, sha, "x", New Version(0, 9, 7), missing, Nothing, CancellationToken.None).Wait())
        StringAssert.Contains(thrown.InnerException.Message, "見つかりません")
        Assert.IsFalse(Directory.Exists(missing))
    End Sub

    ''' <summary>
    ''' zip の書き込みが止まったら時間切れで止め、どれも名前を替えない（古い zip の隣に新しい .sha256 を残さない）。取り消しはすぐ戻る。書きかけは後で消える。
    ''' </summary>
    <TestMethod>
    Public Sub StopsStalledCopyOutWithoutRenaming()
        Dim name As String = "MarkdownExplorer-v0.9.7-win-x64.zip"
        Dim zip As Byte() = Bytes(1000)
        Dim source As String = Path.Combine(_work, name)
        File.WriteAllBytes(source, zip)
        Dim stalled As Func(Of String, Stream) = Function(path)
                                                     If path.EndsWith(".zip" & UpdateFolderPackages.PartialSuffix, StringComparison.OrdinalIgnoreCase) Then Return New StalledStream()
                                                     Return New FileStream(LongPath.ToExtended(path), FileMode.Create, FileAccess.Write, FileShare.None)
                                                 End Function
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(
            Sub() Client(idleTimeout:=TimeSpan.FromMilliseconds(200), openWrite:=stalled).CopyOutAsync(source, Sha256Of(zip), "notes", New Version(0, 9, 7), _dist, Nothing, CancellationToken.None).Wait())
        Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdateFolderException))
        Using cancellation As New CancellationTokenSource(TimeSpan.FromMilliseconds(200))
            thrown = Assert.ThrowsExactly(Of AggregateException)(
                Sub() Client(idleTimeout:=TimeSpan.FromSeconds(30), openWrite:=stalled).CopyOutAsync(source, Sha256Of(zip), "notes", New Version(0, 9, 7), _dist, Nothing, cancellation.Token).Wait())
        End Using
        Assert.IsInstanceOfType(thrown.InnerException, GetType(OperationCanceledException))
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "書き込みの終わりを待たない: " & watch.Elapsed.ToString())
        Assert.IsFalse(File.Exists(Path.Combine(_dist, name & ".sha256")), "zip を写し終えるまで名前を替えない")
        Assert.IsFalse(File.Exists(Path.Combine(_dist, "MarkdownExplorer-v0.9.7-win-x64.md")))
        WaitUntil(Function() Directory.GetFiles(_dist).Length = 0, "書きかけを消す")
    End Sub

    ''' <summary>
    ''' 同じ名前の zip を置き換えられない（ほかの PC が読んでいる）ときは止め、先に替えた .sha256 を消す（古い zip と合わない .sha256 を残さない）。
    ''' </summary>
    <TestMethod>
    Public Sub RemovesSha256WhenZipCannotBeReplaced()
        Dim name As String = "MarkdownExplorer-v0.9.7-win-x64.zip"
        Dim zip As Byte() = Bytes(1000)
        Dim source As String = Path.Combine(_work, name)
        File.WriteAllBytes(source, zip)
        Dim old As Byte() = Bytes(500, seed:=3)
        File.WriteAllBytes(Path.Combine(_dist, name), old)
        Using reader As New FileStream(Path.Combine(_dist, name), FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim thrown As AggregateException = Assert.ThrowsExactly(Of AggregateException)(
                Sub() Client().CopyOutAsync(source, Sha256Of(zip), "", New Version(0, 9, 7), _dist, Nothing, CancellationToken.None).Wait())
            Assert.IsInstanceOfType(thrown.InnerException, GetType(UpdateFolderException))
            StringAssert.Contains(thrown.InnerException.Message, ".sha256 を消しました")
        End Using
        CollectionAssert.AreEqual(old, File.ReadAllBytes(Path.Combine(_dist, name)), "古い zip のまま")
        WaitUntil(Function() Not File.Exists(Path.Combine(_dist, name & ".sha256")), "合わない .sha256 を残さない")
        WaitUntil(Function() Directory.GetFiles(_dist, "*" & UpdateFolderPackages.PartialSuffix).Length = 0, "書きかけを消す")
    End Sub

    ''' <summary>写す先（UpdateSource.CopyFolder）は、取得元が GitHub で配布フォルダが使える形のときだけ、そろえた形で出る。</summary>
    <TestMethod>
    Public Sub CopyFolderOnlyForGitHubSource()
        Assert.AreEqual("\\server\share\dist", New UpdateSource(False, " ""\\server\share\dist\"" ").CopyFolder)
        Assert.IsNull(New UpdateSource(True, "\\server\share\dist").CopyFolder, "配布フォルダから更新するときは写さない")
        Assert.IsNull(New UpdateSource(False, Nothing).CopyFolder)
        Assert.IsNull(New UpdateSource(False, "  ").CopyFolder)
        Assert.IsNull(New UpdateSource(False, "relative\dist").CopyFolder, "使えない形")
    End Sub

    ' ---- 補助 ----

    Private Shared Sub WaitUntil(condition As Func(Of Boolean), message As String)
        If Not WaitFor.Until(condition, TimeSpan.FromSeconds(5)) Then Assert.Fail(message)
    End Sub

    ''' <summary>release.ps1 の形の zip（根のフォルダの中に本体の exe〔Core のアセンブリの写し〕と更新用の exe）を作る。</summary>
    Private Function MakeReleaseZip(rootFolder As String) As Byte()
        Dim staging As String = Path.Combine(_folder, "staging-" & Guid.NewGuid().ToString("N"), rootFolder)
        Directory.CreateDirectory(staging)
        File.Copy(GetType(UpdateCheck).Assembly.Location, Path.Combine(staging, "MarkdownExplorer.exe"))
        File.WriteAllText(Path.Combine(staging, "MarkdownExplorer.Updater.exe"), "updater")
        Dim zip As String = Path.Combine(_folder, Guid.NewGuid().ToString("N") & ".zip")
        ZipFile.CreateFromDirectory(staging, zip, CompressionLevel.Optimal, True, Text.Encoding.UTF8)
        Return File.ReadAllBytes(zip)
    End Function

    ''' <summary>決めた項目を返す偽の列挙。</summary>
    Private NotInheritable Class ListEnumerator
        Implements IDirectoryEnumerator

        Private ReadOnly _list As Func(Of String, List(Of FileEntry))

        Friend Sub New(list As Func(Of String, List(Of FileEntry)))
            _list = list
        End Sub

        Public Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry) Implements IDirectoryEnumerator.Enumerate
            Return _list(path)
        End Function

    End Class

    ''' <summary>読み書きが終わらない流れ（応えない NAS の代わり）。</summary>
    Private NotInheritable Class StalledStream
        Inherits Stream

        Private ReadOnly _never As New TaskCompletionSource(Of Integer)()

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property

        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
            Return _never.Task
        End Function

        Public Overrides Function WriteAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task
            Return _never.Task
        End Function

        Public Overrides Sub Flush()
        End Sub

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Throw New NotSupportedException()
        End Function

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub

    End Class

    ''' <summary>知らせをその場で集める進み具合。</summary>
    Private NotInheritable Class SyncProgress
        Implements IProgress(Of Long)

        Private ReadOnly _reports As List(Of Long)

        Friend Sub New(reports As List(Of Long))
            _reports = reports
        End Sub

        Public Sub Report(value As Long) Implements IProgress(Of Long).Report
            SyncLock _reports
                _reports.Add(value)
            End SyncLock
        End Sub

    End Class

End Class
