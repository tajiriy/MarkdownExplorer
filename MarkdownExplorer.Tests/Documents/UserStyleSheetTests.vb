Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>独自 CSS のファイルの読み込み（02 §7.4。M2-46）。一時フォルダの中のファイルだけを使う。</summary>
<TestClass>
Public Class UserStyleSheetTests

    Private _folder As String
    Private _testFolder As TestFolder

    <TestInitialize>
    Public Sub Initialize()
        _testFolder = New TestFolder()
        _folder = _testFolder.Path
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        If _testFolder IsNot Nothing Then _testFolder.Dispose()
    End Sub

    ''' <summary>文字コードを判定して読む。前後の空白は無視する。</summary>
    <TestMethod>
    Public Sub ReadsStyleSheet()
        Dim path As String = IO.Path.Combine(_folder, "user.css")
        File.WriteAllBytes(path, Encoding.GetEncoding(932).GetBytes("h1 { color: red; } /* 見出し */"))
        Dim read As UserStyleRead = UserStyleSheet.Read("  " & path & " ", New DiskEntryReader())
        Assert.AreEqual("h1 { color: red; } /* 見出し */", read.Css)
        Assert.IsNull(read.Problem)
        ' 区切りが / の絶対パスも使える
        Assert.AreEqual("h1 { color: red; } /* 見出し */", UserStyleSheet.Read(path.Replace("\", "/"), New DiskEntryReader()).Css)
    End Sub

    ''' <summary>絶対パスでない・大きすぎる・文字でない・フォルダは、理由を返す。見つからなければ例外。</summary>
    <TestMethod>
    Public Sub ReportsProblems()
        Dim entries As New DiskEntryReader()
        For Each relative As String In {"user.css", "styles\user.css", "\user.css", "C:user.css"}
            StringAssert.StartsWith(UserStyleSheet.Read(relative, entries).Problem, "絶対パスで指定してください", relative)
        Next
        Dim large As String = Path.Combine(_folder, "large.css")
        File.WriteAllText(large, New String("a"c, 200))
        Dim tooLarge As UserStyleRead = UserStyleSheet.Read(large, entries, maxBytes:=100)
        Assert.IsNull(tooLarge.Css)
        StringAssert.StartsWith(tooLarge.Problem, "大きすぎます")
        Dim binary As String = Path.Combine(_folder, "binary.css")
        File.WriteAllBytes(binary, New Byte() {&H68, 0, &H31, 0, 0, 0})
        Assert.AreEqual("文字のファイルではありません", UserStyleSheet.Read(binary, entries).Problem)
        Assert.AreEqual("ファイルではありません", UserStyleSheet.Read(_folder, entries).Problem)
        Assert.ThrowsExactly(Of FileNotFoundException)(Function() UserStyleSheet.Read(Path.Combine(_folder, "none.css"), entries))
        Assert.ThrowsExactly(Of ArgumentException)(Function() UserStyleSheet.Read(" ", entries))
    End Sub

    ''' <summary>設定の画面の独自 CSS のパス（M3-39）: 前後の空白と引用符を除く。空は使わない。絶対パスでない・\\?\ の形は使えない。</summary>
    <TestMethod>
    Public Sub NormalizesSettingPath()
        Assert.AreEqual("", UserStyleSheet.NormalizeSettingPath(Nothing))
        Assert.AreEqual("", UserStyleSheet.NormalizeSettingPath("  "))
        Assert.AreEqual("C:\styles\my.css", UserStyleSheet.NormalizeSettingPath(" ""C:\styles\my.css"" "))
        Assert.AreEqual("\\nas\share\a.css", UserStyleSheet.NormalizeSettingPath("\\nas\share\a.css"))
        Assert.IsNull(UserStyleSheet.NormalizeSettingPath("my.css"))
        Assert.IsNull(UserStyleSheet.NormalizeSettingPath("\\?\C:\a.css"))
        Assert.IsNull(UserStyleSheet.NormalizeSettingPath("\\.\pipe\x"))
    End Sub

End Class
