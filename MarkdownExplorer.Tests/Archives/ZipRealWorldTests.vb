Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Logging
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 実物のツールが作った形の zip を、目録の読み取り・取り出し・書き直しに通す（04 §13。T-05。M4-339）。手で組んだバイト列だけでなく、
''' <c>System.IO.Compression</c>（.NET）、Windows PowerShell の <c>Compress-Archive</c>（本物を起動する。区切りが <c>\</c> の古い形）、7-Zip などが書く形
''' （UTF-8 の印・データ記述子）で、テストの中で作る。バイナリはリポジトリに足さない。
''' </summary>
<TestClass>
Public Class ZipRealWorldTests

    Private Shared ReadOnly ShiftJis As Encoding = Encoding.GetEncoding(932)
    Private _folder As TestFolder

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = New TestFolder()
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        _folder.Dispose()
    End Sub

    Private Shared ReadOnly Files As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
        {"README.md", "# 見出し" & vbLf & "本文" & vbLf},
        {"docs/guide.md", "ガイド " & "x" & vbLf},
        {"docs/sub/深い.md", String.Join(vbLf, Enumerable.Repeat("繰り返しの行 0123456789", 200))},
        {"notes.txt", ""}}

    ''' <summary>name → 中身の辞書の zip を、.NET の ZipArchive（Deflate）で作る。</summary>
    Private Function MakeDotNetZip() As String
        Dim zip As String = _folder.Combine("dotnet.zip")
        Using stream As New FileStream(zip, FileMode.CreateNew), archive As New ZipArchive(stream, ZipArchiveMode.Create)
            archive.CreateEntry("docs/")
            For Each pair As KeyValuePair(Of String, String) In Files
                Dim entry As ZipArchiveEntry = archive.CreateEntry(pair.Key)
                Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                    writer.Write(pair.Value)
                End Using
            Next
        End Using
        Return zip
    End Function

    ''' <summary>本物の Windows PowerShell（Compress-Archive）で、Files と同じ木を圧縮する。</summary>
    Private Function MakePowerShellZip() As String
        Dim source As String = _folder.Combine("src")
        For Each pair As KeyValuePair(Of String, String) In Files
            _folder.WriteFile("src\" & pair.Key.Replace("/"c, "\"c), pair.Value)
        Next
        Dim zip As String = _folder.Combine("powershell.zip")
        Dim start As New ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command ""Compress-Archive -Path '" & source & "\*' -DestinationPath '" & zip & "'""") With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True}
        Using process As Process = Process.Start(start)
            Dim errors As String = process.StandardError.ReadToEnd()
            process.StandardOutput.ReadToEnd()
            Assert.IsTrue(process.WaitForExit(120000), "Compress-Archive が終わらなかった")
            Assert.AreEqual(0, process.ExitCode, "Compress-Archive が失敗した: " & errors)
        End Using
        Assert.IsTrue(File.Exists(zip))
        Return zip
    End Function

    ''' <summary>7-Zip などが書く形: UTF-8 の印・Deflate・ローカルヘッダーの大きさが 0 でデータ記述子が後ろにある（ビット 3）。</summary>
    Private Function MakeDescriptorZip() As String
        Dim raw As New RawZip()
        For Each pair As KeyValuePair(Of String, String) In Files
            raw.AddRaw(Encoding.UTF8.GetBytes(pair.Key), Encoding.UTF8.GetBytes(pair.Value), ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodStored, dataDescriptor:=True)
        Next
        Dim zip As String = _folder.Combine("descriptor.zip")
        File.WriteAllBytes(zip, raw.Build())
        Return zip
    End Function

    Private Shared Function Normalized(name As String) As String
        Return name.Replace("\"c, "/"c).TrimEnd("/"c)
    End Function

    ''' <summary>目録の項目（ファイル）が Files と一致し、取り出した中身も一致する。</summary>
    Private Sub AssertContents(zip As String)
        Dim catalog As ZipCatalog = ZipCatalog.Read(zip, ShiftJis)
        Dim fileEntries As ZipEntryInfo() = catalog.Entries.Where(Function(entry) Not entry.IsDirectory).ToArray()
        CollectionAssert.AreEquivalent(Files.Keys.ToArray(), fileEntries.Select(Function(entry) Normalized(entry.Name)).ToArray(), "ファイルの一覧")
        For Each entry As ZipEntryInfo In fileEntries
            Directory.CreateDirectory(_folder.Combine("out"))
            Dim target As String = _folder.Combine("out", Guid.NewGuid().ToString("N"))
            ZipExtractor.Extract(zip, entry, target, CancellationToken.None)
            Assert.AreEqual(Files(Normalized(entry.Name)), File.ReadAllText(target, Encoding.UTF8), entry.Name)
        Next
        ' 深い所の項目は、途中のフォルダが目録に補われる（zip にフォルダの項目がなくてもよい）
        Assert.IsTrue(catalog.FolderExists("docs"))
        Assert.IsTrue(catalog.FolderExists("docs/sub"))
        Assert.IsNotNull(catalog.FindFile("docs/sub/深い.md"))
    End Sub

    ''' <summary>中を書き直す（消す・足す・名前を替える）と、残りの項目の中身はそのままで、実物の ZipArchive が読める。</summary>
    Private Sub AssertRewrite(zip As String)
        Dim added As String = _folder.WriteFile("added.md", "# 足した")
        Dim changes As New ZipChanges()
        changes.Delete("notes.txt")
        changes.Rename("docs", "manual")
        changes.AddFile("added.md", added)
        Dim fingerprint As String = ZipCatalog.Read(zip, ShiftJis).Fingerprint
        Call New ZipRewriter(NullLog.Instance, ShiftJis).Rewrite(zip, fingerprint, changes, Nothing, CancellationToken.None)
        Dim found As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Using stream As New FileStream(zip, FileMode.Open, FileAccess.Read), archive As New ZipArchive(stream, ZipArchiveMode.Read)
            For Each entry As ZipArchiveEntry In archive.Entries
                If entry.FullName.EndsWith("/", StringComparison.Ordinal) Then Continue For
                Using reader As New StreamReader(entry.Open(), Encoding.UTF8)
                    found(entry.FullName) = reader.ReadToEnd()
                End Using
            Next
        End Using
        CollectionAssert.AreEquivalent({"README.md", "manual/guide.md", "manual/sub/深い.md", "added.md"}, found.Keys.ToArray())
        Assert.AreEqual(Files("docs/guide.md"), found("manual/guide.md"))
        Assert.AreEqual(Files("docs/sub/深い.md"), found("manual/sub/深い.md"))
        Assert.AreEqual("# 足した", found("added.md"))
        ' 書き直した後の目録も読める
        Assert.IsNotNull(ZipCatalog.Read(zip, ShiftJis).FindFile("manual/sub/深い.md"))
    End Sub

    <TestMethod>
    Public Sub DotNetZipReadsExtractsAndRewrites()
        Dim zip As String = MakeDotNetZip()
        AssertContents(zip)
        AssertRewrite(zip)
    End Sub

    <TestMethod>
    Public Sub PowerShellCompressArchiveZipReadsExtractsAndRewrites()
        Dim zip As String = MakePowerShellZip()
        AssertContents(zip)
        AssertRewrite(zip)
    End Sub

    <TestMethod>
    Public Sub DataDescriptorZipReadsAndExtracts()
        Dim zip As String = MakeDescriptorZip()
        AssertContents(zip)
    End Sub

End Class
