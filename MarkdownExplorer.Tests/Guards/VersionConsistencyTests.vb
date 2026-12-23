Imports System.IO
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 見張りのテスト（M4-362a。09 の RF-18）。版を持つ 3 つのファイル・7 つの値（AssemblyInfo.vb の 2 つ、Core と更新用の exe の vbproj の各 3 つ）が
''' 同じ版を指していること。リリースの前でなく、ふだんのビルドで気づけるようにする（版を上げるスクリプトは <c>tools/set-version.ps1</c>）。
''' </summary>
<TestClass>
Public Class VersionConsistencyTests

    ''' <summary>正は AssemblyInfo.vb の AssemblyVersion（X.Y.Z.0）。残りの 6 つがそれと同じ版を指す（vbproj の Version は X.Y.Z）。</summary>
    <TestMethod>
    Public Sub AllVersionValuesAgree()
        Dim root As String = RepositoryLocator.Root()
        Dim assemblyInfo As String = Path.Combine("MarkdownExplorer", "My Project", "AssemblyInfo.vb")
        Dim core As String = Path.Combine("MarkdownExplorer.Core", "MarkdownExplorer.Core.vbproj")
        Dim updater As String = Path.Combine("MarkdownExplorer.Updater", "MarkdownExplorer.Updater.vbproj")

        Dim full As String = ReadOne(root, assemblyInfo, "(?m)^\s*<Assembly:\s*AssemblyVersion\(""([^""]*)""\)>")
        Assert.IsTrue(Regex.IsMatch(full, "^\d+\.\d+\.\d+\.0$"), "AssemblyInfo.vb の AssemblyVersion は X.Y.Z.0 の形: " & full)
        Dim threePart As String = full.Substring(0, full.Length - 2)

        Assert.AreEqual(full, ReadOne(root, assemblyInfo, "(?m)^\s*<Assembly:\s*AssemblyFileVersion\(""([^""]*)""\)>"), "AssemblyInfo.vb の AssemblyFileVersion")
        For Each project As String In {core, updater}
            Assert.AreEqual(threePart, ReadOne(root, project, "<Version>([^<]*)</Version>"), project & " の Version")
            Assert.AreEqual(full, ReadOne(root, project, "<AssemblyVersion>([^<]*)</AssemblyVersion>"), project & " の AssemblyVersion")
            Assert.AreEqual(full, ReadOne(root, project, "<FileVersion>([^<]*)</FileVersion>"), project & " の FileVersion")
        Next
    End Sub

    ''' <summary>ファイルから、パターンの 1 つ目の群を 1 つだけ取り出す（0 個や複数なら失敗にする。黙って飛ばすと見張りが効かなくなる）。</summary>
    Private Shared Function ReadOne(root As String, relativePath As String, pattern As String) As String
        Dim text As String = File.ReadAllText(Path.Combine(root, relativePath))
        Dim matches As MatchCollection = Regex.Matches(text, pattern)
        Assert.AreEqual(1, matches.Count, relativePath & " に次の行が 1 つではない: " & pattern)
        Return matches(0).Groups(1).Value
    End Function

End Class
