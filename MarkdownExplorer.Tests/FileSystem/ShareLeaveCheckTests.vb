Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>自動の読み込みが、リンクを通ってほかの共有（SMB）へ出る前に止まること（04 §7.1。M4-288。S-11）。リンクの先は開かずに判定する。</summary>
<TestClass>
Public Class ShareLeaveCheckTests

    ''' <summary>決めた対応表で要素を調べる偽の実装（表にないパスは「ふつう」）。呼ばれたパスを記録する。</summary>
    Private NotInheritable Class FakeProbe
        Implements ILinkProbe

        Public ReadOnly Map As New Dictionary(Of String, LinkProbeResult)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Asked As New List(Of String)

        Public Function Probe(path As String) As LinkProbeResult Implements ILinkProbe.Probe
            Asked.Add(path)
            Dim value As LinkProbeResult = Nothing
            If Map.TryGetValue(path, value) Then Return value
            Return LinkProbeResult.Plain
        End Function

    End Class

    Private Shared Function NewCheck(probe As FakeProbe) As ShareLeaveCheck
        Return New ShareLeaveCheck(probe, Function(p) p.StartsWith("\\", StringComparison.Ordinal) OrElse p.StartsWith("Z:", StringComparison.OrdinalIgnoreCase))
    End Function

    <TestMethod>
    Public Sub ReadsWhenNoLinks()
        Dim probe As New FakeProbe()
        Assert.IsFalse(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\images\a.png"))
        CollectionAssert.AreEqual({"C:\docs\images", "C:\docs\images\a.png"}, probe.Asked, "共通の祖先（文書のフォルダ）から下だけを上から調べる")
    End Sub

    ''' <summary>途中のフォルダが UNC へのシンボリックリンクなら、そこで止め、その先の要素は調べない（先を開くと接続が出るため）。</summary>
    <TestMethod>
    Public Sub StopsAtFolderLinkToUncWithoutOpeningBeyond()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\images") = LinkProbeResult.ToLink("\\nas\share\images", False)
        Assert.IsTrue(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\images\sub\a.png"))
        CollectionAssert.AreEqual({"C:\docs\images"}, probe.Asked)
    End Sub

    <TestMethod>
    Public Sub StopsAtFileLinkToUnc()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\a.png") = LinkProbeResult.ToLink("\\nas\share\a.png", False)
        Assert.IsTrue(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\a.png"))
    End Sub

    ''' <summary>ローカルへのジャンクション・リンクは読む（先のパスに残りをつないで、続きも調べる）。</summary>
    <TestMethod>
    Public Sub ReadsJunctionToLocal()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\images") = LinkProbeResult.ToLink("D:\pics", False)
        Assert.IsFalse(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\images\a.png"))
        CollectionAssert.AreEqual({"C:\docs\images", "D:\pics", "D:\pics\a.png"}, probe.Asked)
    End Sub

    ''' <summary>ローカルへのリンクの先に、さらに UNC へのリンクがあれば止める。</summary>
    <TestMethod>
    Public Sub StopsAtChainedLinkToUnc()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\images") = LinkProbeResult.ToLink("D:\pics", False)
        probe.Map("D:\pics") = LinkProbeResult.ToLink("\\nas\share", False)
        Assert.IsTrue(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\images\a.png"))
    End Sub

    ''' <summary>相対のシンボリックリンクは、リンクのあるフォルダからの相対で読む。</summary>
    <TestMethod>
    Public Sub ResolvesRelativeLinks()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\images") = LinkProbeResult.ToLink("..\other", True)
        Assert.IsFalse(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\images\a.png"))
        CollectionAssert.AreEqual({"C:\docs\images", "C:\other", "C:\other\a.png"}, probe.Asked)
    End Sub

    ''' <summary>連なりが上限（16 回）を超えたら、出るとみなす。</summary>
    <TestMethod>
    Public Sub StopsWhenLinksChainTooLong()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\images") = LinkProbeResult.ToLink("C:\docs\images", False)
        Assert.IsTrue(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\images\a.png"))
    End Sub

    ''' <summary>要素を調べられないときは出ないとし、その先は調べない（あとの読み取りが同じわけで失敗する）。</summary>
    <TestMethod>
    Public Sub TreatsUnavailableAsNotLeaving()
        Dim probe As New FakeProbe()
        probe.Map("C:\docs\images") = LinkProbeResult.Unavailable
        Assert.IsFalse(NewCheck(probe).LeavesToAnotherShare("C:\docs", "C:\docs\images\a.png"))
        CollectionAssert.AreEqual({"C:\docs\images"}, probe.Asked)
    End Sub

    ''' <summary>文書がネットワークの場所にあるときは、何も調べない（OS の既定に任せる）。</summary>
    <TestMethod>
    Public Sub DoesNothingForNetworkDocuments()
        Dim probe As New FakeProbe()
        probe.Map("Z:\docs\images") = LinkProbeResult.ToLink("\\nas\other\images", False)
        Dim check As ShareLeaveCheck = NewCheck(probe)
        Assert.IsFalse(check.LeavesToAnotherShare("Z:\docs", "Z:\docs\images\a.png"))
        Assert.IsFalse(check.LeavesToAnotherShare("\\nas\share\docs", "\\nas\share\docs\images\a.png"))
        Assert.AreEqual(0, probe.Asked.Count)
    End Sub

    ''' <summary>「..」で上がってから下がる相対パスは、共通の祖先（C:\docs）から調べる。</summary>
    <TestMethod>
    Public Sub StartsFromCommonAncestor()
        Dim probe As New FakeProbe()
        Assert.IsFalse(NewCheck(probe).LeavesToAnotherShare("C:\docs\sub", "C:\docs\sub\..\images\a.png"))
        CollectionAssert.AreEqual({"C:\docs\images", "C:\docs\images\a.png"}, probe.Asked)
        ' 別のドライブの絶対パスは、対象の根から調べる
        Dim other As New FakeProbe()
        other.Map("D:\pics") = LinkProbeResult.ToLink("\\nas\share\pics", False)
        Assert.IsTrue(NewCheck(other).LeavesToAnotherShare("C:\docs", "D:\pics\a.png"))
        CollectionAssert.AreEqual({"D:\pics"}, other.Asked)
    End Sub

    ''' <summary>フォルダの確かめは文書ごとに覚え（同じフォルダの画像で 1 回）、Reset で捨てる。</summary>
    <TestMethod>
    Public Sub RemembersClearFoldersUntilReset()
        Dim probe As New FakeProbe()
        Dim check As ShareLeaveCheck = NewCheck(probe)
        check.LeavesToAnotherShare("C:\docs", "C:\docs\images\a.png")
        check.LeavesToAnotherShare("C:\docs", "C:\docs\images\b.png")
        CollectionAssert.AreEqual({"C:\docs\images", "C:\docs\images\a.png", "C:\docs\images\b.png"}, probe.Asked)
        check.Reset()
        probe.Asked.Clear()
        check.LeavesToAnotherShare("C:\docs", "C:\docs\images\c.png")
        CollectionAssert.AreEqual({"C:\docs\images", "C:\docs\images\c.png"}, probe.Asked)
    End Sub

    <TestMethod>
    Public Sub IgnoresEmptyAndRelativeInputs()
        Dim probe As New FakeProbe()
        Dim check As ShareLeaveCheck = NewCheck(probe)
        Assert.IsFalse(check.LeavesToAnotherShare(Nothing, "C:\a.png"))
        Assert.IsFalse(check.LeavesToAnotherShare("C:\docs", ""))
        Assert.IsFalse(check.LeavesToAnotherShare("docs", "images\a.png"))
        Assert.AreEqual(0, probe.Asked.Count)
    End Sub

    ' ---- ServedFileReader ----

    Private NotInheritable Class ThrowingEntries
        Implements IFileEntryReader

        Public Calls As Integer

        Public Function GetEntry(path As String) As FileEntry Implements IFileEntryReader.GetEntry
            Calls += 1
            Throw New FileNotFoundException("呼ばれてはいけない", path)
        End Function

    End Class

    ''' <summary>出ると分かったら、属性を読む（GetEntry）前に止める。</summary>
    <TestMethod>
    Public Sub ServedFileReaderChecksBeforeReadingAttributes()
        Dim entries As New ThrowingEntries()
        Assert.AreEqual(ServedFileKind.ToAnotherShare, ServedFileReader.Read("C:\docs\a.png", entries, 1024, False, Function(p) True).Kind)
        Assert.AreEqual(0, entries.Calls)
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim file As String = Path.Combine(folder, "a.png")
            IO.File.WriteAllBytes(file, New Byte() {1, 2, 3})
            Dim real As New MarkdownExplorer.Platform.FileAttributesReader()
            Assert.AreEqual(ServedFileKind.Read, ServedFileReader.Read(file, real, 1024, False, Function(p) False).Kind)
            Assert.AreEqual(ServedFileKind.Read, ServedFileReader.Read(file, real, 1024, False).Kind, "確かめなければ今までどおり")
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ' ---- 再解析ポイントのデータ ----

    Private Shared Function Buffer(tag As UInteger, substitute As String, flags As UInteger, isSymlink As Boolean) As Byte()
        Dim name As Byte() = Encoding.Unicode.GetBytes(substitute)
        Dim header As Integer = If(isSymlink, 20, 16)
        Dim bytes(header + name.Length - 1) As Byte
        BitConverter.GetBytes(tag).CopyTo(bytes, 0)
        BitConverter.GetBytes(CUShort(bytes.Length - 8)).CopyTo(bytes, 4)
        BitConverter.GetBytes(CUShort(0)).CopyTo(bytes, 8)
        BitConverter.GetBytes(CUShort(name.Length)).CopyTo(bytes, 10)
        BitConverter.GetBytes(CUShort(name.Length)).CopyTo(bytes, 12)
        BitConverter.GetBytes(CUShort(0)).CopyTo(bytes, 14)
        If isSymlink Then BitConverter.GetBytes(flags).CopyTo(bytes, 16)
        name.CopyTo(bytes, header)
        Return bytes
    End Function

    <TestMethod>
    Public Sub ParsesReparseBuffers()
        Dim unc As Byte() = Buffer(ReparseBuffer.SymbolicLinkTag, "\??\UNC\server\share\x", 0UI, True)
        Dim parsed As LinkProbeResult = ReparseBuffer.Parse(unc, unc.Length)
        Assert.AreEqual(LinkProbeKind.Link, parsed.Kind)
        Assert.AreEqual("\\server\share\x", parsed.Target)
        Assert.IsFalse(parsed.IsRelative)
        Dim relative As Byte() = Buffer(ReparseBuffer.SymbolicLinkTag, "..\other", 1UI, True)
        parsed = ReparseBuffer.Parse(relative, relative.Length)
        Assert.AreEqual("..\other", parsed.Target)
        Assert.IsTrue(parsed.IsRelative)
        Dim junction As Byte() = Buffer(ReparseBuffer.MountPointTag, "\??\C:\a\b", 0UI, False)
        parsed = ReparseBuffer.Parse(junction, junction.Length)
        Assert.AreEqual("C:\a\b", parsed.Target)
        ' ほかのタグ（クラウドの再解析ポイントなど）はリンクではない
        Dim cloud As Byte() = Buffer(&H9000601AUI, "x", 0UI, False)
        Assert.AreEqual(LinkProbeKind.Plain, ReparseBuffer.Parse(cloud, cloud.Length).Kind)
        ' 壊れたもの
        Assert.AreEqual(LinkProbeKind.Unavailable, ReparseBuffer.Parse(unc, 10).Kind)
        Assert.AreEqual(LinkProbeKind.Unavailable, ReparseBuffer.Parse(New Byte() {1, 2}, 2).Kind)
    End Sub

    ' ---- Platform の実装（一時フォルダの中のリンク。UNC を指すリンクは作らない） ----

    Private Shared Function TryMake(arguments As String, link As String) As Boolean
        Using mklink As Diagnostics.Process = Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink " & arguments) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True})
            mklink.StandardOutput.ReadToEnd()
            mklink.StandardError.ReadToEnd()
            mklink.WaitForExit()
        End Using
        Return Directory.Exists(link)
    End Function

    ''' <summary>実際のジャンクションを読めて、ふつうのフォルダ・ファイルはふつう、ないものは調べられない。</summary>
    <TestMethod>
    Public Sub ProbeReadsJunction()
        Dim root As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Dim docs As String = Path.Combine(root, "docs")
        Dim outside As String = Path.Combine(root, "outside")
        Directory.CreateDirectory(docs)
        Directory.CreateDirectory(outside)
        Dim link As String = Path.Combine(docs, "images")
        Try
            IO.File.WriteAllBytes(Path.Combine(outside, "a.png"), New Byte() {1})
            If Not TryMake("/J """ & link & """ """ & outside & """", link) Then Assert.Inconclusive("ジャンクションを作れなかった")
            Dim probe As New ReparseLinkProbe()
            Dim result As LinkProbeResult = probe.Probe(link)
            Assert.AreEqual(LinkProbeKind.Link, result.Kind)
            Assert.AreEqual(outside, result.Target, ignoreCase:=True)
            Assert.AreEqual(LinkProbeKind.Plain, probe.Probe(docs).Kind)
            Assert.AreEqual(LinkProbeKind.Plain, probe.Probe(Path.Combine(outside, "a.png")).Kind)
            Assert.AreEqual(LinkProbeKind.Unavailable, probe.Probe(Path.Combine(docs, "none")).Kind)
            ' ローカルへのジャンクションを通る画像は読む
            Dim check As New ShareLeaveCheck(probe, AddressOf ReparseLinkProbe.IsNetworkLocation)
            Assert.IsFalse(check.LeavesToAnotherShare(docs, Path.Combine(link, "a.png")))
        Finally
            If Directory.Exists(link) Then Directory.Delete(link, False)
            Directory.Delete(root, True)
        End Try
    End Sub

    ''' <summary>シンボリックリンク（作るには権限が要る。作れなければ結論なし）の指す先を、先を開かずに読める。</summary>
    <TestMethod>
    Public Sub ProbeReadsSymbolicLink()
        Dim root As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Dim outside As String = Path.Combine(root, "outside")
        Directory.CreateDirectory(outside)
        Dim link As String = Path.Combine(root, "link")
        Dim relativeLink As String = Path.Combine(root, "rel")
        Try
            If Not TryMake("/D """ & link & """ """ & outside & """", link) Then Assert.Inconclusive("シンボリックリンクを作れなかった（権限がない）")
            Dim probe As New ReparseLinkProbe()
            Dim result As LinkProbeResult = probe.Probe(link)
            Assert.AreEqual(LinkProbeKind.Link, result.Kind)
            Assert.AreEqual(outside, result.Target, ignoreCase:=True)
            Assert.IsFalse(result.IsRelative)
            If TryMake("/D """ & relativeLink & """ ""outside""", relativeLink) Then
                result = probe.Probe(relativeLink)
                Assert.IsTrue(result.IsRelative)
                Assert.AreEqual("outside", result.Target)
            End If
        Finally
            If Directory.Exists(link) Then Directory.Delete(link, False)
            If Directory.Exists(relativeLink) Then Directory.Delete(relativeLink, False)
            Directory.Delete(root, True)
        End Try
    End Sub

    <TestMethod>
    Public Sub RecognizesNetworkLocationsWithoutIo()
        Assert.IsTrue(ReparseLinkProbe.IsNetworkLocation("\\nas\share\docs"))
        Assert.IsFalse(ReparseLinkProbe.IsNetworkLocation("C:\docs"))
        Assert.IsFalse(ReparseLinkProbe.IsNetworkLocation(Nothing))
    End Sub

End Class
