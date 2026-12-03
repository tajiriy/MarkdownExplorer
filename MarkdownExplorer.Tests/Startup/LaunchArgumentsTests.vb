Imports MarkdownExplorer.Core.Startup
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>起動の引数の解釈（02 §1・§9。M2-56）。</summary>
<TestClass>
Public Class LaunchArgumentsTests

    Private Shared ReadOnly Extensions As String() = {".md", ".markdown"}

    Private Shared Function Parse(currentFolder As String, ParamArray arguments As String()) As LaunchRequest
        Return LaunchArguments.Parse(arguments, currentFolder, Extensions)
    End Function

    ''' <summary>Markdown はビューワ、ほかはエクスプローラ。フルパスにそろえる（..・末尾の区切り・引用符）。--new-window を受ける。</summary>
    <TestMethod>
    Public Sub ParsesTargets()
        Dim none As LaunchRequest = Parse("C:\work")
        Assert.AreEqual(LaunchTargetKind.None, none.Kind)
        Assert.IsFalse(none.NewWindow)
        Assert.IsTrue(Parse(Nothing, "--new-window").NewWindow)
        Assert.AreEqual(LaunchTargetKind.None, Parse(Nothing, "--NEW-WINDOW").Kind)
        Dim markdown As LaunchRequest = Parse(Nothing, "C:\docs\a.md")
        Assert.AreEqual(LaunchTargetKind.Markdown, markdown.Kind)
        Assert.AreEqual("C:\docs\a.md", markdown.Path)
        Assert.AreEqual(LaunchTargetKind.Markdown, Parse(Nothing, """C:\docs\B.MARKDOWN""").Kind)
        Assert.AreEqual("C:\docs\b.md", Parse(Nothing, "C:\docs\sub\..\b.md").Path)
        Dim folder As LaunchRequest = Parse(Nothing, "C:\docs\", "--new-window")
        Assert.AreEqual(LaunchTargetKind.Location, folder.Kind)
        Assert.AreEqual("C:\docs", folder.Path)
        Assert.IsTrue(folder.NewWindow)
        Assert.AreEqual("C:\", Parse(Nothing, "C:\").Path)
        Assert.AreEqual(LaunchTargetKind.Location, Parse(Nothing, "C:\docs\data.txt").Kind)
        Dim unc As LaunchRequest = Parse(Nothing, "\\server\share\notes\x.md")
        Assert.AreEqual(LaunchTargetKind.Markdown, unc.Kind)
        Assert.AreEqual("\\server\share\notes\x.md", unc.Path)
    End Sub

    ''' <summary>相対パスは、基準のフォルダ（1 つ目の起動）があれば解き、なければ（2 つ目の起動）開かない。今のドライブに依る形も同じ。</summary>
    <TestMethod>
    Public Sub ResolvesRelativePathsOnlyWithBase()
        Dim resolved As LaunchRequest = Parse("C:\work", "notes\a.md")
        Assert.AreEqual(LaunchTargetKind.Markdown, resolved.Kind)
        Assert.AreEqual("C:\work\notes\a.md", resolved.Path)
        For Each relative As String In {"a.md", "notes\a.md", "C:a.md", "\a.md"}
            Dim rejected As LaunchRequest = Parse(Nothing, relative)
            Assert.AreEqual(LaunchTargetKind.Rejected, rejected.Kind, relative)
            StringAssert.StartsWith(rejected.Problem, "相対パスは開けません", relative)
        Next
        Dim invalid As LaunchRequest = Parse(Nothing, "C:\bad|name.md")
        Assert.AreEqual(LaunchTargetKind.Rejected, invalid.Kind)
        StringAssert.StartsWith(invalid.Problem, "開けないパスです")
    End Sub

    ''' <summary>長いパスの形（\\?\）は通常の形に戻す。デバイスのパス・ボリュームの GUID の形・共有名のない UNC は開かない。</summary>
    <TestMethod>
    Public Sub NormalizesExtendedPathsAndRejectsDevicePaths()
        Dim local As LaunchRequest = Parse(Nothing, "\\?\C:\docs\a.md")
        Assert.AreEqual(LaunchTargetKind.Markdown, local.Kind)
        Assert.AreEqual("C:\docs\a.md", local.Path)
        Dim unc As LaunchRequest = Parse("C:\work", "\\?\UNC\server\share\notes")
        Assert.AreEqual(LaunchTargetKind.Location, unc.Kind)
        Assert.AreEqual("\\server\share\notes", unc.Path)
        For Each device As String In {"\\.\C:\a.md", "\\?\Volume{12345678-0000-0000-0000-000000000000}\a.md", "\\?\GLOBALROOT\Device\x.md", "\\server"}
            Dim rejected As LaunchRequest = Parse("C:\work", device)
            Assert.AreEqual(LaunchTargetKind.Rejected, rejected.Kind, device)
            StringAssert.StartsWith(rejected.Problem, "開けないパスです", device)
        Next
    End Sub

    ''' <summary>知らないオプション・2 つ目以降のパスは使わずに残す。--diag- があれば、パスも含めて何も開かない。</summary>
    <TestMethod>
    Public Sub IgnoresExtraAndDiagnosticArguments()
        Dim extra As LaunchRequest = Parse(Nothing, "--unknown", "C:\a.md", "C:\b.md")
        Assert.AreEqual("C:\a.md", extra.Path)
        CollectionAssert.AreEqual({"--unknown", "C:\b.md"}, extra.IgnoredArguments.ToArray())
        Dim diagnostics As LaunchRequest = Parse(Nothing, "--diag-scan", "C:\")
        Assert.AreEqual(LaunchTargetKind.None, diagnostics.Kind)
        Assert.IsTrue(diagnostics.IsDiagnostics)
        CollectionAssert.AreEqual({"--diag-scan", "C:\"}, diagnostics.IgnoredArguments.ToArray())
        CollectionAssert.AreEqual({"--x", "C:\a", "--diag-y"}, Parse(Nothing, "--x", "C:\a", "--diag-y").IgnoredArguments.ToArray())
        Assert.IsFalse(Parse(Nothing, "C:\a.md").IsDiagnostics)
    End Sub

End Class
