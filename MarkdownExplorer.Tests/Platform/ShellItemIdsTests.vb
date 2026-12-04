Imports System.IO
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>シェルの項目の ID リスト（M3-20・M3-22）を、一時フォルダの中で確かめる（画面は出さない）。</summary>
<TestClass>
Public Class ShellItemIdsTests

    ''' <summary>ある項目の PIDL を作れる（<c>\\?\</c> 付きでも、ふだんの形にして渡す）。最後の項目は PIDL の中を指す。ない項目は例外。</summary>
    <TestMethod>
    Public Sub ParsesExistingItems()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim file As String = Path.Combine(folder, "a.md")
            IO.File.WriteAllText(file, "a")
            Dim pidl As IntPtr = ShellItemIds.Parse("\\?\" & file)
            Try
                Assert.AreNotEqual(IntPtr.Zero, pidl)
                Dim last As IntPtr = ShellItemIds.LastId(pidl)
                Assert.IsTrue(last.ToInt64() >= pidl.ToInt64(), "最後の項目は PIDL の中を指す")
            Finally
                ShellItemIds.Free(pidl)
            End Try
            ShellItemIds.Free(IntPtr.Zero)
            Assert.ThrowsExactly(Of FileNotFoundException)(Function() ShellItemIds.Parse(Path.Combine(folder, "missing.md")))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

End Class
