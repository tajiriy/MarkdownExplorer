Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class OpenActionTests

    ''' <summary>フォルダは移動、ショートカットはリンク先を見て決める、それ以外（Markdown・クラウドのみを含む）は関連付けアプリで開く。</summary>
    <TestMethod>
    Public Sub ChoosesActionByKind()
        Dim now As DateTime = DateTime.UtcNow
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("docs", FileAttributes.Directory, 0, now)))
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("link", FileAttributes.Directory Or FileAttributes.ReparsePoint, 0, now)))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("README.md", FileAttributes.Archive, 10, now)))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("cloud.docx", CType(&H400000, FileAttributes), 10, now)))
        Assert.AreEqual(OpenActionKind.OpenShortcut, OpenAction.For(New FileEntry("tool.lnk", FileAttributes.Archive, 10, now)))
        Assert.AreEqual(OpenActionKind.OpenShortcut, OpenAction.For(New FileEntry("Docs.LNK", FileAttributes.Archive, 10, now)))
        ' 名前が .lnk で終わるフォルダはフォルダとして扱う
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("odd.lnk", FileAttributes.Directory, 0, now)))
        ' インターネットのショートカット（.url）はリンク先を解決せず、OS に開かせる
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("site.url", FileAttributes.Archive, 10, now)))
    End Sub

    <TestMethod>
    Public Sub RejectsNothing()
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                OpenAction.For(Nothing)
            End Sub)
    End Sub

End Class
