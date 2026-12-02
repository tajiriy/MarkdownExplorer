Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>場所の有無（ピンのリンク切れ・未接続。02 §4.2・§2.7、M1-92）。</summary>
<TestClass>
Public Class LocationCheckerTests

    ''' <summary>パスごとに属性か例外を返す読み手（登録のないパスは DirectoryNotFoundException）。</summary>
    Private NotInheritable Class FakeReader
        Implements IFileAttributesReader

        Public ReadOnly Answers As New Dictionary(Of String, Func(Of FileAttributes))(StringComparer.OrdinalIgnoreCase)

        Public Function GetAttributes(path As String) As FileAttributes Implements IFileAttributesReader.GetAttributes
            Dim answer As Func(Of FileAttributes) = Nothing
            If Not Answers.TryGetValue(path, answer) Then Throw New DirectoryNotFoundException(path)
            Return answer()
        End Function

    End Class

    Private Shared Function Fails(failure As Exception) As Func(Of FileAttributes)
        Return Function()
                   Throw failure
               End Function
    End Function

    <TestMethod>
    Public Sub TellsAvailableMissingAndUnavailable()
        Dim reader As New FakeReader()
        reader.Answers("C:\") = Function() FileAttributes.Directory
        reader.Answers("C:\docs") = Function() FileAttributes.Directory
        reader.Answers("C:\secret") = Fails(New UnauthorizedAccessException())
        reader.Answers("\\nas\share") = Function() FileAttributes.Directory
        reader.Answers("\\down\share") = Fails(New IOException("ネットワーク パスが見つかりません"))
        reader.Answers("\\down\share\x") = Fails(New IOException("ネットワーク パスが見つかりません"))
        reader.Answers("D:\locked") = Fails(New FileNotFoundException())
        reader.Answers("D:\") = Fails(New UnauthorizedAccessException())
        reader.Answers("C:\bad|name") = Fails(New ArgumentException("パスに使えない文字"))

        Assert.AreEqual(LocationStatus.Available, LocationChecker.Check(reader, "C:\docs"))
        Assert.AreEqual(LocationStatus.Available, LocationChecker.Check(reader, "C:\secret"), "アクセス拒否は、あるので含める")
        Assert.AreEqual(LocationStatus.Missing, LocationChecker.Check(reader, "C:\gone\a.md"), "ドライブはあるので、リンク切れ")
        Assert.AreEqual(LocationStatus.Missing, LocationChecker.Check(reader, "\\nas\share\gone"), "共有はあるので、リンク切れ")
        Assert.AreEqual(LocationStatus.Missing, LocationChecker.Check(reader, "D:\locked"), "ドライブの直下にアクセスできなくても、あるのでリンク切れ")
        Assert.AreEqual(LocationStatus.Unavailable, LocationChecker.Check(reader, "E:\usb\a.md"), "ドライブがない")
        Assert.AreEqual(LocationStatus.Unavailable, LocationChecker.Check(reader, "E:\"), "ドライブの直下そのものがない")
        Assert.AreEqual(LocationStatus.Unavailable, LocationChecker.Check(reader, "\\down\share\x"), "ネットワークの失敗")
        Assert.AreEqual(LocationStatus.Unavailable, LocationChecker.Check(reader, "\\gone\share\y"), "共有がない")
        Assert.AreEqual(LocationStatus.Missing, LocationChecker.Check(reader, "C:\bad|name"), "パスの形が正しくない")
        Assert.ThrowsExactly(Of ArgumentException)(Sub() LocationChecker.Check(reader, ""))
    End Sub

End Class
