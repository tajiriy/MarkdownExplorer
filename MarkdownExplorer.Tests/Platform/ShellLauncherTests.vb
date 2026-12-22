Imports System.ComponentModel
Imports System.IO
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>「開く」が、パスの文字列ではなく PIDL で渡されること（S-02。M4-318）を、一時フォルダの中で確かめる（確かめの窓は出さない）。</summary>
<TestClass>
Public Class ShellLauncherTests

    ''' <summary>
    ''' 拡張子のないファイル <c>t</c> を開いても、隣の <c>t.cmd</c> は走らない（文字列で渡すと <c>ShellExecuteEx</c> が拡張子を足して探し、走らせていた）。
    ''' 拡張子のないファイルには関連付けがないので、失敗するか取り消しになる（確かめの窓は出さない。<c>SEE_MASK_FLAG_NO_UI</c>）。
    ''' </summary>
    <TestMethod>
    Public Sub FileWithoutExtensionDoesNotRunNeighborCmd()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim target As String = Path.Combine(folder, "t")
            File.WriteAllText(target, "")
            File.WriteAllText(Path.Combine(folder, "t.cmd"), "@echo ran> ""%~dp0ran.txt""" & vbCrLf)
            Dim marker As String = Path.Combine(folder, "ran.txt")
            Try
                StaWorker.RunAsync("ShellLauncherTest",
                                   Function() ShellLauncher.Execute(target, folder, IntPtr.Zero, Nothing, ShellLauncher.SEE_MASK_FLAG_NO_UI)).GetAwaiter().GetResult()
            Catch ex As Win32Exception
                ' 関連付けがない失敗は想定どおり
            End Try
            ' 走っていれば、cmd が起きて印を書くまで少しかかる
            Threading.Thread.Sleep(1500)
            Assert.IsFalse(File.Exists(marker), "隣の t.cmd が走った")
        Finally
            Try
                Directory.Delete(folder, True)
            Catch ex As IOException
            End Try
        End Try
    End Sub

    ''' <summary>ないファイルは、Win32Exception（ファイルが見つからない）で終わる（呼び出し側が「想定内」として扱う型）。</summary>
    <TestMethod>
    Public Sub MissingFileThrowsWin32Exception()
        Dim missing As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"), "none.txt")
        Dim ex As Win32Exception = Assert.ThrowsExactly(Of Win32Exception)(
            Sub() StaWorker.RunAsync("ShellLauncherTest",
                                     Function() ShellLauncher.Execute(missing, Nothing, IntPtr.Zero, Nothing, ShellLauncher.SEE_MASK_FLAG_NO_UI)).GetAwaiter().GetResult())
        Assert.IsTrue(ex.NativeErrorCode = 2 OrElse ex.NativeErrorCode = 3, "ファイル・パスが見つからない: " & ex.NativeErrorCode)
    End Sub

    ''' <summary>PIDL を作れない形のパス（使えない文字・長すぎる・相対）も、型によらず Win32Exception になる（呼び出し側が「想定内」として扱う型）。</summary>
    <TestMethod>
    Public Sub MalformedPathsThrowWin32Exception()
        For Each bad As String In {"C:\a<b>c", "C:\" & New String("a"c, 300) & "\x.txt", "relative\none.txt"}
            Dim path As String = bad
            Assert.ThrowsExactly(Of Win32Exception)(
                Sub() StaWorker.RunAsync("ShellLauncherTest",
                                         Function() ShellLauncher.Execute(path, Nothing, IntPtr.Zero, Nothing, ShellLauncher.SEE_MASK_FLAG_NO_UI)).GetAwaiter().GetResult(), "[" & bad & "]")
        Next
    End Sub

End Class
