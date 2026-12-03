Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class IconKeyTests

    Private Shared Function Entry(name As String, Optional attributes As FileAttributes = FileAttributes.Archive) As FileEntry
        Return New FileEntry(name, attributes, 1, DateTime.UtcNow)
    End Function

    <TestMethod>
    Public Sub ExtensionKeyForOrdinaryFiles()
        Assert.AreEqual(".md", IconKey.ForEntry(Entry("README.MD")))
        Assert.AreEqual("", IconKey.ForEntry(Entry("Makefile")))
        Assert.AreEqual(IconKey.Folder, IconKey.ForEntry(Entry("docs", FileAttributes.Directory)))
    End Sub

    ''' <summary>実行ファイル・ショートカットなどは、ファイルから個別に取る。</summary>
    <TestMethod>
    Public Sub PerFileForExecutablesAndShortcuts()
        For Each name As String In {"setup.exe", "Tool.LNK", "app.ico", "site.url"}
            Assert.IsNull(IconKey.ForEntry(Entry(name)), name)
        Next
    End Sub

    ''' <summary>クラウドのみなら、個別の種類でも拡張子のアイコンにする（ファイルに触れない。04 §9）。</summary>
    <TestMethod>
    Public Sub CloudOnlyNeverTouchesFile()
        Dim cloudOnly As FileAttributes = CType(&H400000 Or FileAttributes.Archive, FileAttributes)
        Assert.AreEqual(".exe", IconKey.ForEntry(Entry("setup.exe", cloudOnly)))
    End Sub

End Class
