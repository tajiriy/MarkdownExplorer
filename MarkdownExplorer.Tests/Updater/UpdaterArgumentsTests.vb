Imports System.IO
Imports MarkdownExplorer.Updater
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>更新用の exe の引数（04 §10.1 の引数の約束。M4-63）と、更新中に残った起動の引数の読み取り。</summary>
<TestClass>
Public Class UpdaterArgumentsTests

    Private _folder As String
    Private _source As String
    Private _target As String
    Private _self As String

    <TestInitialize>
    Public Sub CreateFolders()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        _source = Path.Combine(_folder, "data", "update", "v0.9.1", "MarkdownExplorer-v0.9.1-win-x64")
        _target = Path.Combine(_folder, "app folder")
        Directory.CreateDirectory(_source)
        Directory.CreateDirectory(_target)
        File.WriteAllText(Path.Combine(_source, "MarkdownExplorer.exe"), "x")
        ' 置き換え先は、本体の exe があるフォルダ（S-19）
        File.WriteAllText(Path.Combine(_target, "MarkdownExplorer.exe"), "old")
        _self = Path.Combine(_source, "MarkdownExplorer.Updater.exe")
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    Private Function Arguments(Optional skip As String = Nothing, Optional override As String = Nothing) As List(Of String)
        Dim items As New List(Of String) From {
            "--pid=1234", "--started=638700000000000000", "--data-mutex=Local\MarkdownExplorer.Data.abc", "--update-mutex=Local\MarkdownExplorer.Update.def",
            "--args-file=" & Path.Combine(_folder, "MarkdownExplorer.Update.0123456789abcdef.args"), "--source=" & _source, "--target=" & _target & "\", "--data=" & Path.Combine(_folder, "data"),
            "--from=0.9.0", "--to=0.9.1", "--open=C:\docs\a b.md", "--future-option=1"}
        If skip IsNot Nothing Then items.RemoveAll(Function(item) item.StartsWith("--" & skip & "=", StringComparison.Ordinal))
        If override IsNot Nothing Then
            Dim name As String = override.Substring(0, override.IndexOf("="c) + 1)
            items.RemoveAll(Function(item) item.StartsWith(name, StringComparison.Ordinal))
            items.Add(override)
        End If
        Return items
    End Function

    ''' <summary>名前付きの 1 語の形を読む。末尾の区切りを除いたフルパスにし、知らない引数は無視する。開くものはなくてもよい。</summary>
    <TestMethod>
    Public Sub ParsesNamedArguments()
        Dim options As UpdaterArguments = UpdaterArguments.Parse(Arguments(), _self)
        Assert.IsNotNull(options)
        Assert.AreEqual(1234, options.ProcessId)
        Assert.AreEqual(638700000000000000L, options.ProcessStartedTicks)
        Assert.AreEqual("Local\MarkdownExplorer.Update.def", options.UpdateMutex)
        Assert.AreEqual(_target, options.Target, "末尾の区切りを除く")
        Assert.AreEqual(_source, options.Source)
        Assert.AreEqual("0.9.0", options.FromVersion)
        Assert.AreEqual("C:\docs\a b.md", options.OpenPath)
        Assert.IsNull(UpdaterArguments.Parse(Arguments(skip:="open"), _self).OpenPath)
    End Sub

    ''' <summary>
    ''' 配布フォルダ（--package-from。02 §11.5）は任意: なければ Nothing（0.9.5 までの本体は渡さない）、形が違っても無視して、ほかの引数は受け付ける。
    ''' 戻せなかったときの案内は、配布フォルダがあればそれを、なければリリースのページを出す。
    ''' </summary>
    <TestMethod>
    Public Sub ParsesOptionalPackageFolder()
        Dim none As UpdaterArguments = UpdaterArguments.Parse(Arguments(), _self)
        Assert.IsNull(none.PackageFrom)
        StringAssert.Contains(Program.ManualInstallText(none), "https://github.com/tajiriy/MarkdownExplorer/releases")
        Dim given As UpdaterArguments = UpdaterArguments.Parse(Arguments(override:="--package-from=\\server\share\dist\"), _self)
        Assert.AreEqual("\\server\share\dist", given.PackageFrom)
        StringAssert.Contains(Program.ManualInstallText(given), "\\server\share\dist")
        Assert.IsFalse(Program.ManualInstallText(given).Contains("github.com"))
        For Each bad As String In {"--package-from=relative\dist", "--package-from=", "--package-from=\\?\C:\dist"}
            Dim options As UpdaterArguments = UpdaterArguments.Parse(Arguments(override:=bad), _self)
            Assert.IsNotNull(options, "形が違っても、置き換えは進める: " & bad)
            Assert.IsNull(options.PackageFrom, bad)
        Next
    End Sub

    ''' <summary>必須の引数がない・形が違う・入れ子・自分が置き換え先の中・本体の exe がない、のどれかなら Nothing（何もしない）。</summary>
    <TestMethod>
    Public Sub RejectsMissingOrUnsafeArguments()
        Assert.IsNull(UpdaterArguments.Parse(New String() {}, _self), "引数なし（ダブルクリック）")
        For Each name As String In {"pid", "started", "data-mutex", "update-mutex", "args-file", "source", "target", "data", "from", "to"}
            Assert.IsNull(UpdaterArguments.Parse(Arguments(skip:=name), _self), name & " がない")
        Next
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--pid=abc"), _self))
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--pid=-1"), _self))
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--target=relative\path"), _self), "相対パス")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--target=\app"), _self), "今のドライブに依る形")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--target=C:app"), _self), "今のフォルダに依る形")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--from=0.9.0 x"), _self), "版の形でない")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--to=latest"), _self), "版の形でない")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--update-mutex=" & New String("x"c, 201)), _self), "長すぎる名前")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--target=" & Path.Combine(_source, "sub")), _self), "置き換え先が置き換え元の中")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--source=" & _target), _self), "同じフォルダ")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(), Path.Combine(_target, "MarkdownExplorer.Updater.exe")), "自分が置き換え先の中から動いている")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--target=" & Path.Combine(_folder, "none")), _self), "置き換え先がない")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--args-file=" & Path.Combine(_folder, "important.docx")), _self), "起動の引数のファイルの名前の形でない（S-19）")
        Assert.IsNull(UpdaterArguments.Parse(Arguments(), Path.Combine(_folder, "elsewhere", "MarkdownExplorer.Updater.exe")), "自分が置き換え元のフォルダから動いていない（S-19）")
        Dim empty As String = Path.Combine(_folder, "empty target")
        Directory.CreateDirectory(empty)
        Assert.IsNull(UpdaterArguments.Parse(Arguments(override:="--target=" & empty), _self), "置き換え先に本体の exe がない（S-19）")
        File.Delete(Path.Combine(_target, "MarkdownExplorer.exe"))
        Assert.IsNull(UpdaterArguments.Parse(Arguments(), _self), "置き換え先に本体の exe がない")
        File.WriteAllText(Path.Combine(_target, "MarkdownExplorer.exe"), "old")
        File.Delete(Path.Combine(_source, "MarkdownExplorer.exe"))
        Assert.IsNull(UpdaterArguments.Parse(Arguments(), _self), "展開したフォルダに本体の exe がない")
    End Sub

    ''' <summary>更新中に残った起動の引数は、最後の 1 回分を返し、ファイルを消す。なければ Nothing。</summary>
    <TestMethod>
    Public Sub ReadsLastPendingArguments()
        Dim argsFile As String = Path.Combine(_folder, "pending.args")
        Dim log As New UpdateLog(Path.Combine(_folder, "data"))
        Assert.IsNull(Program.ReadPendingArguments(argsFile, log))
        File.WriteAllLines(argsFile, {"""C:\docs\first.md""", "", """C:\docs\last one.md"" --new-window"})
        Assert.AreEqual("""C:\docs\last one.md"" --new-window", Program.ReadPendingArguments(argsFile, log))
        Assert.IsFalse(File.Exists(argsFile))
        Assert.IsFalse(File.Exists(argsFile & ".reading"))
        ' 前の読みの残り（.reading）があっても、今のファイルを読む
        File.WriteAllText(argsFile & ".reading", "stale")
        File.WriteAllLines(argsFile, {"""C:\docs\now.md"""})
        Assert.AreEqual("""C:\docs\now.md""", Program.ReadPendingArguments(argsFile, log))
        Assert.IsFalse(File.Exists(argsFile & ".reading"))
        StringAssert.Contains(String.Join("", Directory.GetFiles(Path.Combine(_folder, "data", "logs")).Select(AddressOf File.ReadAllText)), "first.md", "使わない分は記録する")
    End Sub

End Class
