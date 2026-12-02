Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>診断用のコマンド（初回フルスキャンの測定。M1-83a）。一時フォルダの小さな木を、本体と同じ流れでスキャンする。</summary>
<TestClass>
Public Class ScanDiagnosticsTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Shared Function WorkFolders() As Integer
        Return IO.Directory.GetDirectories(IO.Path.GetTempPath(), "mdexplorer-diag-*").Length
    End Function

    <TestMethod>
    Public Sub IgnoresOrdinaryArguments()
        Assert.IsFalse(ScanDiagnostics.TryRun(Array.Empty(Of String)()))
        Assert.IsFalse(ScanDiagnostics.TryRun({"D:\notes\a.md"}))
    End Sub

    ''' <summary>ルートをスキャンして、結果をファイルに書く。作業用の一時フォルダは残さない。ルートがなければ、そのことを書く。</summary>
    <TestMethod>
    Public Sub ScansRootAndWritesResult()
        Dim root As String = IO.Path.Combine(_folder, "root")
        For Each name As String In {"a", "b", "b\c"}
            IO.Directory.CreateDirectory(IO.Path.Combine(root, name))
            IO.File.WriteAllText(IO.Path.Combine(root, name, "x.md"), "x")
        Next
        Dim output As String = IO.Path.Combine(_folder, "result.txt")
        Dim before As Integer = WorkFolders()
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", root, "--out", output}))
        Dim result As String = IO.File.ReadAllText(output, System.Text.Encoding.UTF8)
        StringAssert.Contains(result, "結果: 成功")
        ' ルート自身 + フォルダ 3 + ファイル 3
        StringAssert.Contains(result, "件数: 索引 7、")
        StringAssert.Contains(result, "推奨の除外ルール: ON")
        Assert.AreEqual(before, WorkFolders(), "作業用の一時フォルダを消した")
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", root, "--no-presets", "--include-hidden", "--out", output}))
        StringAssert.Contains(IO.File.ReadAllText(output, System.Text.Encoding.UTF8), "推奨の除外ルール: OFF、隠し・システムの項目: 含める")
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", "--out", output}))
        StringAssert.Contains(IO.File.ReadAllText(output, System.Text.Encoding.UTF8), "エラー: ルートを指定してください")
        ' 結果のファイルのフォルダがなければ、測らずに既定の場所に書く
        Dim fallback As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-diag-scan.txt")
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", root, "--out", IO.Path.Combine(_folder, "missing", "result.txt")}))
        StringAssert.Contains(IO.File.ReadAllText(fallback, System.Text.Encoding.UTF8), "エラー: 結果のファイルのフォルダがありません")
        IO.File.Delete(fallback)
    End Sub

End Class
