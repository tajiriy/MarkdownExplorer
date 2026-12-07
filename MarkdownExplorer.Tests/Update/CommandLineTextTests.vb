Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Update
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>引数の文字列の組み立て（04 §10.1。M4-62）。Windows の分け方（CommandLineToArgvW）で、元の値に戻ることを確かめる。</summary>
<TestClass>
Public Class CommandLineTextTests

    <DllImport("shell32.dll", SetLastError:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function CommandLineToArgvW(commandLine As String, ByRef count As Integer) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function LocalFree(memory As IntPtr) As IntPtr
    End Function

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

    ''' <summary>ドライブの直下・UNC の共有の根・空白・引用符・末尾の \・空の値・オプションの形が、分け直すと元に戻る。</summary>
    <TestMethod>
    Public Sub RoundTripsThroughWindowsParsing()
        Dim values As String() = {"--pid=1234", "--source=C:\Users\me\AppData\Local\MarkdownExplorer\update\v0.9.1\MarkdownExplorer-v0.9.1-win-x64",
                                  "--target=C:\", "--open=\\server\share\", "C:\My Documents\", "D:\a b\c d.md", "say ""hi""", "a\""b", "a\\b", "\\server\share",
                                  "", "末尾\", "--args-file=C:\Temp\x y\a.args", "x" & vbTab & "y"}
        CollectionAssert.AreEqual(values, Split(CommandLineText.Join(values)))
    End Sub

    ''' <summary>空白・引用符のない値は、そのまま（読みやすさのため）。</summary>
    <TestMethod>
    Public Sub LeavesPlainValuesAsIs()
        Assert.AreEqual("--from=0.9.0", CommandLineText.Quote("--from=0.9.0"))
        Assert.AreEqual("C:\docs\a.md", CommandLineText.Quote("C:\docs\a.md"))
        Assert.AreEqual("""C:\My Docs\\""", CommandLineText.Quote("C:\My Docs\"))
        Assert.AreEqual("""""", CommandLineText.Quote(""))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() CommandLineText.Quote(Nothing))
    End Sub

End Class
