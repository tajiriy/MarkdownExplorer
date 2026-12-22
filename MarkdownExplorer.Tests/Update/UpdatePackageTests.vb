Imports System.IO
Imports System.IO.Compression
Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>配布 zip の確かめと展開（02 §11.3 の 5。04 §10.1。M4-62）。zip は release.ps1 と同じ作り方（根のフォルダ付き・名前は UTF-8）で作る。</summary>
<TestClass>
Public Class UpdatePackageTests

    Private Const Root As String = "MarkdownExplorer-v0.9.1-win-x64"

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

    ''' <summary>release.ps1 と同じ形の zip を作る（staging\Root の中に files を置き、根のフォルダごと入れる）。</summary>
    Private Function MakeReleaseZip(ParamArray files As String()) As String
        Dim staging As String = Path.Combine(_folder, "staging")
        Dim baseFolder As String = Path.Combine(staging, Root)
        For Each file As String In files
            Dim target As String = Path.Combine(baseFolder, file)
            Directory.CreateDirectory(Path.GetDirectoryName(target))
            IO.File.WriteAllText(target, file)
        Next
        Dim zip As String = Path.Combine(_folder, Root & ".zip")
        ZipFile.CreateFromDirectory(baseFolder, zip, CompressionLevel.Optimal, True, Text.Encoding.UTF8)
        Return zip
    End Function

    ''' <summary>項目の名前を並べた zip を作る（細工した名前を入れるため）。</summary>
    Private Function MakeRawZip(ParamArray names As String()) As String
        Dim zip As String = Path.Combine(_folder, "raw-" & Guid.NewGuid().ToString("N") & ".zip")
        Using stream As New FileStream(zip, FileMode.CreateNew), archive As New ZipArchive(stream, ZipArchiveMode.Create)
            For Each name As String In names
                Dim entry As ZipArchiveEntry = archive.CreateEntry(name)
                If Not name.EndsWith("/", StringComparison.Ordinal) Then
                    Using writer As New StreamWriter(entry.Open())
                        writer.Write(name)
                    End Using
                End If
            Next
        End Using
        Return zip
    End Function

    ''' <summary>release.ps1 の形の zip を受け入れ、根のフォルダの中身を展開して、その場所を返す。日本語の名前・下のフォルダも展開する。</summary>
    <TestMethod>
    Public Sub ExtractsReleaseShapedZip()
        Dim zip As String = MakeReleaseZip(UpdatePackage.MainExeName, UpdatePackage.UpdaterExeName, "Assets\web\template.html", "runtimes\win-x64\native\e_sqlite3.dll", "説明.txt")
        Dim destination As String = Path.Combine(_folder, "update", "v0.9.1")
        Dim packageRoot As String = UpdatePackage.Extract(zip, destination, Root)
        Assert.AreEqual(Path.Combine(destination, Root), packageRoot)
        Assert.AreEqual("Assets\web\template.html", IO.File.ReadAllText(Path.Combine(packageRoot, "Assets\web\template.html")))
        Assert.IsTrue(IO.File.Exists(Path.Combine(packageRoot, "説明.txt")))
        Assert.IsTrue(IO.File.Exists(Path.Combine(packageRoot, UpdatePackage.UpdaterExeName)))
    End Sub

    ''' <summary>根のフォルダの外の項目・別の名前の根・外へ出るパス・絶対パス・必要なファイルがないものは、わけを返す。</summary>
    <TestMethod>
    Public Sub ValidatesEntryNames()
        Dim good As String() = {Root & "/", Root & "/" & UpdatePackage.MainExeName, Root & "/" & UpdatePackage.UpdaterExeName, Root & "/Assets/web/a.css"}
        Assert.IsNull(UpdatePackage.Validate(good, Root))
        Assert.IsNull(UpdatePackage.Validate(good.Select(Function(name) name.Replace("/"c, "\"c)), Root), "区切りが \ でも同じ")
        Dim bad As New Dictionary(Of String, String()) From {
            {"根にほかのファイル", good.Concat({"readme.txt"}).ToArray()},
            {"根にほかのフォルダ", good.Concat({"other/x.dll"}).ToArray()},
            {"根の名前が違う", {"MarkdownExplorer-v0.9.0-win-x64/" & UpdatePackage.MainExeName, "MarkdownExplorer-v0.9.0-win-x64/" & UpdatePackage.UpdaterExeName}},
            {"外へ出るパス", good.Concat({Root & "/../evil.dll"}).ToArray()},
            {"途中の ..", good.Concat({Root & "/a/../../evil.dll"}).ToArray()},
            {"絶対パス", good.Concat({"/" & Root & "/x.dll"}).ToArray()},
            {"ドライブ名", good.Concat({"C:/x.dll"}).ToArray()},
            {"空の区切り", good.Concat({Root & "//x.dll"}).ToArray()},
            {"更新用の exe がない", {Root & "/" & UpdatePackage.MainExeName}},
            {"本体の exe がない", {Root & "/" & UpdatePackage.UpdaterExeName}},
            {"根のフォルダと同じ名前のファイル", {Root}},
            {"空", New String() {}}}
        For Each pair As KeyValuePair(Of String, String()) In bad
            Assert.IsNotNull(UpdatePackage.Validate(pair.Value, Root), pair.Key)
        Next
    End Sub

    ''' <summary>細工した zip は展開しない（展開先に何も書かない）。展開先が空でなければ IOException。</summary>
    <TestMethod>
    Public Sub RefusesBadZipsWithoutWriting()
        Dim evil As String = MakeRawZip(Root & "/" & UpdatePackage.MainExeName, Root & "/" & UpdatePackage.UpdaterExeName, Root & "/../../evil.txt")
        Dim destination As String = Path.Combine(_folder, "out")
        Assert.ThrowsExactly(Of InvalidDataException)(Function() UpdatePackage.Extract(evil, destination, Root))
        Assert.IsFalse(Directory.Exists(destination) AndAlso Directory.EnumerateFileSystemEntries(destination).Any(), "何も書かない")
        Assert.IsFalse(IO.File.Exists(Path.Combine(_folder, "evil.txt")))
        Dim good As String = MakeReleaseZip(UpdatePackage.MainExeName, UpdatePackage.UpdaterExeName)
        Directory.CreateDirectory(destination)
        IO.File.WriteAllText(Path.Combine(destination, "left.txt"), "x")
        Assert.ThrowsExactly(Of IOException)(Function() UpdatePackage.Extract(good, destination, Root), "前の残りと混ぜない")
    End Sub

    ''' <summary>展開の途中で上限を超えたら止め、展開先を消してから例外を返す（途中の中身を残さない）。</summary>
    <TestMethod>
    Public Sub CleansUpWhenExtractionExceedsLimit()
        Dim zip As String = MakeReleaseZip(UpdatePackage.MainExeName, UpdatePackage.UpdaterExeName, "big.txt")
        Dim destination As String = Path.Combine(_folder, "limited")
        Assert.ThrowsExactly(Of InvalidDataException)(Function() UpdatePackage.Extract(zip, destination, Root, 10))
        Assert.IsFalse(Directory.Exists(destination), "展開先を消す")
    End Sub

    ''' <summary>展開した exe の版を読む（.NET のアセンブリでなければ Nothing）。</summary>
    <TestMethod>
    Public Sub ReadsMainExeVersion()
        Dim assemblyPath As String = GetType(UpdateCheck).Assembly.Location
        IO.File.Copy(assemblyPath, Path.Combine(_folder, UpdatePackage.MainExeName))
        Assert.AreEqual(Reflection.AssemblyName.GetAssemblyName(assemblyPath).Version, UpdatePackage.ReadMainExeVersion(_folder))
        Dim other As String = Path.Combine(_folder, "text")
        Directory.CreateDirectory(other)
        IO.File.WriteAllText(Path.Combine(other, UpdatePackage.MainExeName), "not an assembly")
        Assert.IsNull(UpdatePackage.ReadMainExeVersion(other))
        Assert.IsNull(UpdatePackage.ReadMainExeVersion(Path.Combine(_folder, "none")))
    End Sub

    ''' <summary>
    ''' 細工した名前（T-06）: 名前の中のコロン（代替データストリーム）・装置の名前（CON・拡張子つき・COM1・NUL）・末尾の . と空白・
    ''' 大文字小文字だけ違う同じ名前は、わけを返す。普通の名前（con を含む名前・COM10・COM）は通す。
    ''' </summary>
    <TestMethod>
    Public Sub RefusesDangerousEntryNames()
        Dim good As String() = {Root & "/" & UpdatePackage.MainExeName, Root & "/" & UpdatePackage.UpdaterExeName}
        Dim bad As New Dictionary(Of String, String) From {
            {"代替データストリーム", Root & "/a.dll:evil"}, {"CON", Root & "/CON"}, {"拡張子つきの CON", Root & "/con.txt"}, {"フォルダの中の NUL", Root & "/sub/NUL"},
            {"COM1", Root & "/COM1"}, {"LPT9", Root & "/lpt9.log"}, {"末尾のドット", Root & "/a."}, {"末尾の空白", Root & "/a "}, {"装置の名前のフォルダ", Root & "/AUX/x.dll"}}
        For Each pair As KeyValuePair(Of String, String) In bad
            Assert.IsNotNull(UpdatePackage.Validate(good.Concat({pair.Value}), Root), pair.Key)
        Next
        Assert.IsNull(UpdatePackage.Validate(good.Concat({Root & "/console.dll", Root & "/COM10", Root & "/COM", Root & "/a.b.c", Root & "/conx.txt"}), Root), "装置の名前でないものは通す")
        Assert.IsNotNull(UpdatePackage.Validate(good.Concat({Root & "/Assets/A.css", Root & "/assets/a.CSS"}), Root), "大文字小文字だけ違う 2 つ")
        Assert.IsNotNull(UpdatePackage.Validate(good.Concat({Root & "/" & UpdatePackage.MainExeName.ToUpperInvariant()}), Root), "本体の exe と大文字小文字だけ違う")
    End Sub

    ''' <summary>
    ''' 中央ディレクトリの申告より大きく展開される項目（T-06）は、書き途中で止めて展開先を消す。申告の大きさを小さく書き換えた zip で確かめる。
    ''' </summary>
    <TestMethod>
    Public Sub StopsEntryLargerThanDeclared()
        Dim zip As String = Path.Combine(_folder, "lying.zip")
        Using stream As New FileStream(zip, FileMode.CreateNew), archive As New ZipArchive(stream, ZipArchiveMode.Create)
            For Each name As String In {Root & "/" & UpdatePackage.MainExeName, Root & "/" & UpdatePackage.UpdaterExeName, Root & "/big.bin"}
                Using writer As New StreamWriter(archive.CreateEntry(name, CompressionLevel.Optimal).Open())
                    writer.Write(If(name.EndsWith("big.bin", StringComparison.Ordinal), New String("a"c, 5000), name))
                End Using
            Next
        End Using
        ' 中央ディレクトリの big.bin の「展開後の大きさ」（見出しの先頭から 24 バイト目）を 10 に書き換える
        Dim bytes As Byte() = IO.File.ReadAllBytes(zip)
        Dim marker As Byte() = Text.Encoding.ASCII.GetBytes(Root & "/big.bin")
        Dim patched As Boolean = False
        For index As Integer = 0 To bytes.Length - 4
            If bytes(index) = &H50 AndAlso bytes(index + 1) = &H4B AndAlso bytes(index + 2) = 1 AndAlso bytes(index + 3) = 2 Then
                Dim nameStart As Integer = index + 46
                If nameStart + marker.Length <= bytes.Length AndAlso marker.Select(Function(b, i) bytes(nameStart + i) = b).All(Function(same) same) Then
                    BitConverter.GetBytes(10).CopyTo(bytes, index + 24)
                    patched = True
                End If
            End If
        Next
        Assert.IsTrue(patched)
        IO.File.WriteAllBytes(zip, bytes)
        Dim destination As String = Path.Combine(_folder, "lying-out")
        Assert.ThrowsExactly(Of InvalidDataException)(Function() UpdatePackage.Extract(zip, destination, Root))
        Assert.IsFalse(Directory.Exists(destination), "途中の中身を残さない")
    End Sub

End Class
