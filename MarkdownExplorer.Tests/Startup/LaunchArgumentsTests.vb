Imports MarkdownExplorer.Core.Startup
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>起動の引数の解釈（02 §1・§9。M2-56）。</summary>
<TestClass>
Public Class LaunchArgumentsTests

    Private Shared ReadOnly Extensions As String() = {".md", ".markdown"}

    Private Shared Function Parse(currentFolder As String, ParamArray arguments As String()) As LaunchRequest
        Return LaunchArguments.Parse(arguments, currentFolder, Extensions)
    End Function

    ''' <summary>長いパスの形（<c>\\?\</c>・<c>\\?\UNC\</c>）の引数は、通常の形に戻して開く（M4-283 のレビュー）。</summary>
    <TestMethod>
    Public Sub ParsesExtendedPaths()
        Dim local As LaunchRequest = Parse(Nothing, "\\?\C:\docs\sub\..\b.md")
        Assert.AreEqual(LaunchTargetKind.Markdown, local.Kind)
        Assert.AreEqual("C:\docs\b.md", local.Path)
        Dim share As LaunchRequest = Parse(Nothing, "\\?\UNC\server\share\d\a.md")
        Assert.AreEqual(LaunchTargetKind.Markdown, share.Kind)
        Assert.AreEqual("\\server\share\d\a.md", share.Path)
    End Sub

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

    ''' <summary>
    ''' 更新の結果のオプション（02 §9・§11.3。M4-62）: 1 語の形の --updated-from=X.Y.Z と --update-failed を受け、ほかの引数（開くパス）と一緒に使える。
    ''' 値のない --updated-from= と 2 語の形は、知らないオプション・パスとして扱う。
    ''' </summary>
    <TestMethod>
    Public Sub ParsesUpdateResultOptions()
        Dim updated As LaunchRequest = Parse(Nothing, "--updated-from=0.9.0", "C:\docs\a.md")
        Assert.AreEqual("0.9.0", updated.UpdatedFrom)
        Assert.IsFalse(updated.UpdateFailed)
        Assert.AreEqual(LaunchTargetKind.Markdown, updated.Kind)
        Assert.AreEqual("C:\docs\a.md", updated.Path)
        Assert.AreEqual(0, updated.IgnoredArguments.Count)
        Dim failed As LaunchRequest = Parse(Nothing, "C:\docs", "--UPDATE-FAILED")
        Assert.IsTrue(failed.UpdateFailed)
        Assert.IsNull(failed.UpdatedFrom)
        Assert.AreEqual(LaunchTargetKind.Location, failed.Kind)
        Dim bare As LaunchRequest = Parse(Nothing, "--updated-from=0.9.0")
        Assert.AreEqual(LaunchTargetKind.None, bare.Kind, "開くものがなければ、ふつうの起動")
        Assert.AreEqual("0.9.0", bare.UpdatedFrom)
        Dim empty As LaunchRequest = Parse(Nothing, "--updated-from=")
        Assert.IsNull(empty.UpdatedFrom)
        CollectionAssert.AreEqual({"--updated-from="}, empty.IgnoredArguments.ToArray())
        Dim twoWords As LaunchRequest = Parse(Nothing, "--updated-from", "C:\docs\a.md")
        Assert.IsNull(twoWords.UpdatedFrom)
        Assert.AreEqual("C:\docs\a.md", twoWords.Path)
        Assert.AreEqual("0.9.0", Parse(Nothing, "--updated-from=""0.9.0""").UpdatedFrom, "引用符は外す")
        For Each bad As String In {"--updated-from=<b>x</b>", "--updated-from=0.9", "--updated-from=0.9.0.1"}
            Dim request As LaunchRequest = Parse(Nothing, bad)
            Assert.IsNull(request.UpdatedFrom, bad)
            CollectionAssert.AreEqual({bad}, request.IgnoredArguments.ToArray(), "形の違う版は、知らないオプションとして記録だけ")
        Next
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

    ''' <summary>引用符で囲んだドライブの直下は、C:" で届くので、ドライブの直下として開く（B-QA-04）。</summary>
    <TestMethod>
    Public Sub QuotedDriveRootArrivesWithTrailingQuote()
        Dim request As LaunchRequest = Parse(Nothing, "C:""")
        Assert.AreEqual(LaunchTargetKind.Location, request.Kind)
        Assert.AreEqual("C:\", request.Path)
    End Sub

End Class
