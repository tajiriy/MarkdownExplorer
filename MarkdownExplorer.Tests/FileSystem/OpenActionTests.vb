Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class OpenActionTests

    ''' <summary>フォルダは移動、それ以外（Markdown・ショートカット・クラウドのみを含む）は関連付けアプリで開く（M1-14 の時点）。</summary>
    <TestMethod>
    Public Sub FoldersNavigateOthersOpenWithShell()
        Dim now As DateTime = DateTime.UtcNow
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("docs", FileAttributes.Directory, 0, now)))
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("link", FileAttributes.Directory Or FileAttributes.ReparsePoint, 0, now)))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("README.md", FileAttributes.Archive, 10, now)))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("tool.lnk", FileAttributes.Archive, 10, now)))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("cloud.docx", CType(&H400000, FileAttributes), 10, now)))
    End Sub

    <TestMethod>
    Public Sub RejectsNothing()
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                OpenAction.For(Nothing)
            End Sub)
    End Sub

End Class
