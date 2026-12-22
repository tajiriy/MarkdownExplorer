Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 更新用の exe に渡す引数の往復（04 §10.1。M4-331。T-01）: 本体が組み立て（<see cref="UpdaterCommandLine.Build"/>）→ 1 本の文字列にし（<c>CommandLineText.Join</c>）→
''' Windows の決まりで分け → 更新用の exe が読む（<c>UpdaterArguments.Parse</c>）。書く側と読む側がずれると、アプリを閉じたきり更新が始まらない。
''' </summary>
<TestClass>
Public Class UpdaterCommandLineTests

    <DllImport("shell32.dll", SetLastError:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function CommandLineToArgvW(commandLine As String, ByRef count As Integer) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function LocalFree(memory As IntPtr) As IntPtr
    End Function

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

    ''' <summary>Windows の決まりで引数の文字列を分ける（最初の語は実行ファイルとして除く）。</summary>
    Private Shared Function Split(arguments As String) As String()
        Dim count As Integer
        Dim pointer As IntPtr = CommandLineToArgvW("x.exe " & arguments, count)
        If pointer = IntPtr.Zero Then Throw New ComponentModel.Win32Exception()
        Try
            Dim result As New List(Of String)()
            For index As Integer = 1 To count - 1
                result.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, index * IntPtr.Size)))
            Next
            Return result.ToArray()
        Finally
            LocalFree(pointer)
        End Try
    End Function

    Private Shared Function RoundTrip(target As String, source As String, dataFolder As String, openPath As String, packageFrom As String) As String()
        Dim built As List(Of String) = UpdaterCommandLine.Build(1234, 638700000000000000L, "Local\MarkdownExplorer.Data.abc", "Local\MarkdownExplorer.Update.def",
                                                                Path.Combine(Path.GetTempPath(), "MarkdownExplorer.Update.0123456789abcdef.args"), source, target, dataFolder,
                                                                "0.9.22", "0.9.23", openPath, packageFrom)
        Dim split As String() = UpdaterCommandLineTests.Split(MarkdownExplorer.Core.Update.CommandLineText.Join(built))
        CollectionAssert.AreEqual(built, split, "分け直すと、組み立てた値に戻る")
        Return split
    End Function

    ''' <summary>空白を含むパス（exe のフォルダ・保存データ・開く文書）と、末尾の区切りがあるパスが、読むと元のパスに戻る。置き換えまで進められる。</summary>
    <TestMethod>
    Public Sub RoundTripsPathsWithSpaces()
        Dim source As String = Path.Combine(_folder, "my data", "update", "v0.9.23", "MarkdownExplorer-v0.9.23-win-x64")
        Dim target As String = Path.Combine(_folder, "Program Files", "Markdown Explorer")
        Directory.CreateDirectory(source)
        Directory.CreateDirectory(target)
        File.WriteAllText(Path.Combine(source, "MarkdownExplorer.exe"), "new")
        File.WriteAllText(Path.Combine(target, "MarkdownExplorer.exe"), "old")
        Dim self As String = Path.Combine(source, "MarkdownExplorer.Updater.exe")
        Dim items As String() = RoundTrip(target, source, Path.Combine(_folder, "my data"), "C:\My Documents\a ""b"".md", "\\server\share\dist folder\")
        Dim options As MarkdownExplorer.Updater.UpdaterArguments = MarkdownExplorer.Updater.UpdaterArguments.Parse(items, self)
        Assert.IsNotNull(options)
        Assert.AreEqual(target, options.Target)
        Assert.AreEqual(source, options.Source)
        Assert.AreEqual(Path.Combine(_folder, "my data"), options.DataFolder)
        Assert.AreEqual("C:\My Documents\a ""b"".md", options.OpenPath)
        Assert.AreEqual("\\server\share\dist folder", options.PackageFrom)
        Assert.AreEqual(1234, options.ProcessId)
        Assert.AreEqual("0.9.22", options.FromVersion)
        Assert.AreEqual("0.9.23", options.ToVersion)
    End Sub

    ''' <summary>exe のフォルダがドライブの直下（<c>D:\</c>）でも、UNC の共有の根（<c>\\server\share\</c>）でも、読むと同じパス（根の形）に戻る。</summary>
    <TestMethod>
    Public Sub RoundTripsRootFolders()
        For Each root As String In {"D:\", "\\server\share\"}
            Dim source As String = Path.Combine(_folder, "update", "root")
            Dim items As String() = RoundTrip(MarkdownExplorer.UpdateMark.TrimFolder(root), source, _folder, Nothing, Nothing)
            Dim problem As String = Nothing
            Dim options As MarkdownExplorer.Updater.UpdaterArguments = MarkdownExplorer.Updater.UpdaterArguments.ParseFields(items, problem)
            Assert.IsNotNull(options, root & ": " & problem)
            Assert.AreEqual(MarkdownExplorer.UpdateMark.TrimFolder(root), options.Target)
            Assert.IsNull(options.OpenPath)
            Assert.IsNull(options.PackageFrom)
        Next
    End Sub

    ''' <summary>本体の exe のフォルダを求める関数は、ドライブの根を <c>D:\</c> のまま返し（<c>D:</c> にしない）、Core の同名の関数と同じ結果になる。</summary>
    <TestMethod>
    Public Sub TrimFolderKeepsRoots()
        Assert.AreEqual("D:\", MarkdownExplorer.UpdateMark.TrimFolder("D:\"))
        Assert.AreEqual("D:\app", MarkdownExplorer.UpdateMark.TrimFolder("D:\app\"))
        Assert.AreEqual("\\server\share\", MarkdownExplorer.UpdateMark.TrimFolder("\\server\share\"))
        Assert.AreEqual("\\server\share\app", MarkdownExplorer.UpdateMark.TrimFolder("\\server\share\app\"))
        For Each path As String In {"D:\", "D:\app\", "\\server\share\", "\\server\share\app\", "C:\Program Files\x"}
            Assert.AreEqual(MarkdownExplorer.UpdateMark.TrimFolder(path), UpdaterCommandLine.TrimFolder(path), path)
        Next
        Assert.AreEqual(MarkdownExplorer.UpdateMark.Key("D:\"), MarkdownExplorer.UpdateMark.Key("d:\"), "キーは大文字小文字によらない")
        Assert.AreNotEqual(MarkdownExplorer.UpdateMark.Key("D:\"), MarkdownExplorer.UpdateMark.Key("D:\app"))
    End Sub

    ''' <summary>保存データが exe のフォルダの中（zip を解いた置き場が置き換え先の中）なら、準備の最初で断る。外・兄弟のフォルダは断らない。更新用の exe も読まない。</summary>
    <TestMethod>
    Public Sub RefusesPlacementWhereUpdateFolderOverlapsAppFolder()
        Dim app As String = Path.Combine(_folder, "app")
        Dim inside As String = Path.Combine(app, "data", "update")
        StringAssert.Contains(UpdaterCommandLine.CheckPlacement(app, inside), "自動では更新できません")
        StringAssert.Contains(UpdaterCommandLine.CheckPlacement(app & "\", app & "\"), "自動では更新できません")
        StringAssert.Contains(UpdaterCommandLine.CheckPlacement(Path.Combine(_folder, "data", "app"), Path.Combine(_folder, "data")), "自動では更新できません")
        Assert.IsNull(UpdaterCommandLine.CheckPlacement(app, Path.Combine(_folder, "data", "update")))
        Assert.IsNull(UpdaterCommandLine.CheckPlacement(app, Path.Combine(_folder, "app2", "update")), "名前の先頭が同じだけの兄弟")
        ' 更新用の exe の側も、同じ配置なら読まない
        Dim source As String = Path.Combine(inside, "v0.9.23", "MarkdownExplorer-v0.9.23-win-x64")
        Directory.CreateDirectory(source)
        File.WriteAllText(Path.Combine(source, "MarkdownExplorer.exe"), "new")
        File.WriteAllText(Path.Combine(app, "MarkdownExplorer.exe"), "old")
        Dim items As String() = RoundTrip(app, source, Path.Combine(app, "data"), Nothing, Nothing)
        Assert.IsNull(MarkdownExplorer.Updater.UpdaterArguments.Parse(items, Path.Combine(source, "MarkdownExplorer.Updater.exe")))
    End Sub

    ''' <summary>読めなかったとき、本体が渡した形（--pid と、本体の exe のある --target）なら、元の版を起動するための置き換え先を返す。ダブルクリックでは返さない。</summary>
    <TestMethod>
    Public Sub FindsFallbackTargetOnlyForAppArguments()
        Dim target As String = Path.Combine(_folder, "app")
        Directory.CreateDirectory(target)
        Dim dataFolder As String = Nothing
        Assert.IsNull(MarkdownExplorer.Updater.UpdaterArguments.FindFallbackTarget(New String() {}, dataFolder))
        Assert.IsNull(MarkdownExplorer.Updater.UpdaterArguments.FindFallbackTarget({"--pid=1", "--target=" & target}, dataFolder), "本体の exe がない")
        File.WriteAllText(Path.Combine(target, "MarkdownExplorer.exe"), "old")
        Assert.IsNull(MarkdownExplorer.Updater.UpdaterArguments.FindFallbackTarget({"--target=" & target}, dataFolder), "--pid がない")
        Assert.AreEqual(target, MarkdownExplorer.Updater.UpdaterArguments.FindFallbackTarget({"--pid=1", "--target=" & target, "--data=" & _folder}, dataFolder))
        Assert.AreEqual(_folder, dataFolder)
    End Sub

End Class
