Imports System.ComponentModel
Imports System.IO
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 「開く」が、パスの文字列ではなく PIDL で渡されること（S-02。M4-318）を、OS に渡す中身（<see cref="ShellLauncher.Prepare"/>）で確かめる。
''' <c>ShellExecuteEx</c> そのものは呼ばない: 関連付けのないファイルを渡すと、OS の「アプリを選ぶ」の窓が、テストを走らせるたびに利用者の画面に出る
''' （<c>SEE_MASK_FLAG_NO_UI</c> を付けても出た。2026-12-23）。隣の <c>.cmd</c> が実際に走らないことは、アプリでの確認で確かめる（07 §3 の #110）。
''' </summary>
<TestClass>
Public Class ShellLauncherTests

    ''' <summary>
    ''' 拡張子のないファイル（隣に同名の <c>.cmd</c> がある）は、PIDL で渡し、パスの文字列を渡さない（文字列で渡すと <c>ShellExecuteEx</c> が拡張子を足して探し、
    ''' 隣の <c>.cmd</c> を走らせていた）。
    ''' </summary>
    <TestMethod>
    Public Sub FilesArePassedAsItemIdListNotAsText()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim target As String = Path.Combine(folder, "t")
            File.WriteAllText(target, "")
            File.WriteAllText(Path.Combine(folder, "t.cmd"), "@echo off" & vbCrLf)
            For Each path As String In {target, folder}
                Dim pidl As IntPtr = IntPtr.Zero
                Try
                    Dim info As ShellLauncher.SHELLEXECUTEINFO = ShellLauncher.Prepare(path, folder, IntPtr.Zero, Nothing, pidl)
                    Assert.IsNull(info.lpFile, "パスの文字列を渡している: " & path)
                    Assert.AreNotEqual(IntPtr.Zero, pidl, path)
                    Assert.AreEqual(pidl, info.lpIDList, path)
                    Assert.AreEqual(ShellLauncher.SEE_MASK_INVOKEIDLIST, info.fMask And ShellLauncher.SEE_MASK_INVOKEIDLIST, path)
                Finally
                    ShellItemIds.Free(pidl)
                End Try
            Next
        Finally
            Try
                Directory.Delete(folder, True)
            Catch ex As IOException
            End Try
        End Try
    End Sub

    ''' <summary>URL（http・mailto・ms-settings）は、ファイルではないので文字列で渡す。</summary>
    <TestMethod>
    Public Sub UrlsArePassedAsText()
        For Each url As String In {"https://example.com/a?b=1", "mailto:someone@example.com", "ms-settings:defaultapps"}
            Dim pidl As IntPtr = IntPtr.Zero
            Dim info As ShellLauncher.SHELLEXECUTEINFO = ShellLauncher.Prepare(url, Nothing, IntPtr.Zero, Nothing, pidl)
            Assert.AreEqual(url, info.lpFile)
            Assert.AreEqual(IntPtr.Zero, pidl, url)
            Assert.AreEqual(IntPtr.Zero, info.lpIDList, url)
            Assert.AreEqual(0UI, info.fMask And ShellLauncher.SEE_MASK_INVOKEIDLIST, url)
        Next
    End Sub

    ''' <summary>ないファイルは、Win32Exception（ファイルが見つからない）で終わる（呼び出し側が「想定内」として扱う型）。</summary>
    <TestMethod>
    Public Sub MissingFileThrowsWin32Exception()
        Dim missing As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"), "none.txt")
        Dim ex As Win32Exception = Assert.ThrowsExactly(Of Win32Exception)(Sub() PrepareAndFree(missing))
        Assert.IsTrue(ex.NativeErrorCode = 2 OrElse ex.NativeErrorCode = 3, "ファイル・パスが見つからない: " & ex.NativeErrorCode)
    End Sub

    ''' <summary>PIDL を作れない形のパス（使えない文字・長すぎる・相対）も、型によらず Win32Exception になる（呼び出し側が「想定内」として扱う型）。</summary>
    <TestMethod>
    Public Sub MalformedPathsThrowWin32Exception()
        For Each bad As String In {"C:\a<b>c", "C:\" & New String("a"c, 300) & "\x.txt", "relative\none.txt"}
            Dim path As String = bad
            Assert.ThrowsExactly(Of Win32Exception)(Sub() PrepareAndFree(path), "[" & bad & "]")
        Next
    End Sub

    ''' <summary>OS に渡す中身を作って、すぐ PIDL を解放する（作れなければ例外）。</summary>
    Private Shared Sub PrepareAndFree(path As String)
        Dim pidl As IntPtr = IntPtr.Zero
        Try
            ShellLauncher.Prepare(path, Nothing, IntPtr.Zero, Nothing, pidl)
        Finally
            ShellItemIds.Free(pidl)
        End Try
    End Sub

End Class
