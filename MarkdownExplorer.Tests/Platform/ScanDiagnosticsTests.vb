Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>診断用のコマンド（初回フルスキャンの測定。M1-83a）。一時フォルダの小さな木を、本体と同じ流れでスキャンする。</summary>
<TestClass>
Public Class ScanDiagnosticsTests

    Private _isolation As TempIsolation
    Private _folder As String

    ''' <summary>一時フォルダ（TMP）を専用のものに差し替える。本体の固定の名前（mdexplorer-diag-*）が、並べて走らせるほかのテストと取り合わず、数え間違えないように（T-09）。</summary>
    <TestInitialize>
    Public Sub CreateFolder()
        _isolation = New TempIsolation()
        _folder = IO.Path.Combine(_isolation.Path, "work")
        IO.Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        _isolation.Dispose()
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
        ' 結果は新規作成だけなので、呼び出しごとに新しいファイルにする（S-20）
        Dim second As String = IO.Path.Combine(_folder, "result2.txt")
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", root, "--no-presets", "--include-hidden", "--out", second}))
        StringAssert.Contains(IO.File.ReadAllText(second, System.Text.Encoding.UTF8), "推奨の除外ルール: OFF、隠し・システムの項目: 含める")
        Dim third As String = IO.Path.Combine(_folder, "result3.txt")
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", "--out", third}))
        StringAssert.Contains(IO.File.ReadAllText(third, System.Text.Encoding.UTF8), "エラー: ルートを指定してください")
        ' 結果のファイルのフォルダがなければ、測らずに既定の場所に書く
        Dim fallback As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-diag-scan.txt")
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", root, "--out", IO.Path.Combine(_folder, "missing", "result.txt")}))
        StringAssert.Contains(IO.File.ReadAllText(fallback, System.Text.Encoding.UTF8), "エラー: 結果のファイルのフォルダがありません")
        IO.File.Delete(fallback)
    End Sub

    ''' <summary>結果のファイルがすでにあれば、測らずに断り、既存の中身を変えない（既定の場所に書く）。先頭の引数のときだけ受ける（S-20）。</summary>
    <TestMethod>
    Public Sub DoesNotOverwriteExistingResultOrAcceptMisplacedCommand()
        Dim root As String = IO.Path.Combine(_folder, "root")
        IO.Directory.CreateDirectory(root)
        Dim existing As String = IO.Path.Combine(_folder, "precious.txt")
        IO.File.WriteAllText(existing, "大事な中身")
        Dim fallback As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-diag-scan.txt")
        Dim before As Integer = WorkFolders()
        Assert.IsTrue(ScanDiagnostics.TryRun({"--diag-scan", root, "--out", existing}))
        Assert.AreEqual("大事な中身", IO.File.ReadAllText(existing))
        StringAssert.Contains(IO.File.ReadAllText(fallback, System.Text.Encoding.UTF8), "すでにあります")
        Assert.AreEqual(before, WorkFolders(), "測っていない")
        IO.File.Delete(fallback)
        ' 先頭でない位置の診断の引数は受けない（ほかの引数に紛れても動かない）
        Assert.IsFalse(ScanDiagnostics.TryRun({"D:\notes\a.md", "--diag-scan", root, "--out", IO.Path.Combine(_folder, "never.txt")}))
        Assert.IsFalse(IO.File.Exists(IO.Path.Combine(_folder, "never.txt")))
        Assert.IsFalse(MemoryDiagnostics.TryRun({"x", "--diag-memory", "c"}))
    End Sub

    ''' <summary>メモリの診断: 結果のファイルがすでにあれば上書きせず、件数に上限がある（測る前に断る）。</summary>
    <TestMethod>
    Public Sub MemoryDiagnosticsRefusesExistingResultAndHugeCount()
        Dim existing As String = IO.Path.Combine(_folder, "precious.txt")
        IO.File.WriteAllText(existing, "大事な中身")
        Dim fallback As String = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-diag-memory.txt")
        Assert.IsTrue(MemoryDiagnostics.TryRun({"--diag-memory", "c", "--out", existing}))
        Assert.AreEqual("大事な中身", IO.File.ReadAllText(existing))
        StringAssert.Contains(IO.File.ReadAllText(fallback, System.Text.Encoding.UTF8), "すでにあります")
        Dim output As String = IO.Path.Combine(_folder, "memory.txt")
        Assert.IsTrue(MemoryDiagnostics.TryRun({"--diag-memory", "c", "--count", "2000000000", "--out", output}))
        StringAssert.Contains(IO.File.ReadAllText(output, System.Text.Encoding.UTF8), "件数が大きすぎます")
        Dim snapshot As String = IO.Path.Combine(_folder, "snap.bin")
        IO.File.WriteAllText(snapshot, "x")
        Dim third As String = IO.Path.Combine(_folder, "memory3.txt")
        Assert.IsTrue(MemoryDiagnostics.TryRun({"--diag-memory", "c", "--snapshot-out", snapshot, "--out", third}))
        StringAssert.Contains(IO.File.ReadAllText(third, System.Text.Encoding.UTF8), "スナップショットのファイルがすでにあります")
        Assert.AreEqual("x", IO.File.ReadAllText(snapshot))
        If IO.File.Exists(fallback) Then IO.File.Delete(fallback)
    End Sub

End Class
