Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class OpenActionTests

    ''' <summary>
    ''' フォルダは移動、ショートカットはリンク先を見て決める、それ以外（クラウドのみを含む。Markdown の拡張子を渡さなければ Markdown も）は関連付けアプリで開く。
    ''' </summary>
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

    ''' <summary>
    ''' zip ファイルは中へ移る（02 §5.6。M4-106）。名前が .zip のフォルダはフォルダ。zip の中の項目では、zip にも入らず、ショートカットも解決しない
    ''' （取り出して既定のアプリで開く）。フォルダと Markdown は zip の中でも同じ。
    ''' </summary>
    <TestMethod>
    Public Sub OpensArchivesOutsideArchivesOnly()
        Dim now As DateTime = DateTime.UtcNow
        Dim extensions As String() = {".md"}
        Assert.AreEqual(OpenActionKind.OpenArchive, OpenAction.For(New FileEntry("a.zip", FileAttributes.Archive, 10, now), extensions))
        Assert.AreEqual(OpenActionKind.OpenArchive, OpenAction.For(New FileEntry("B.ZIP", CType(&H400000, FileAttributes), 10, now)))
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("x.zip", FileAttributes.Directory, 0, now)))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("a.zip.txt", FileAttributes.Archive, 10, now)))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("inner.zip", FileAttributes.Normal, 10, now), extensions, insideArchive:=True))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("tool.lnk", FileAttributes.Normal, 10, now), extensions, insideArchive:=True))
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("docs", FileAttributes.Directory, 0, now), extensions, insideArchive:=True))
        Assert.AreEqual(OpenActionKind.OpenInViewer, OpenAction.For(New FileEntry("a.md", FileAttributes.Normal, 10, now), extensions, insideArchive:=True))
    End Sub

    ''' <summary>Markdown の拡張子（設定）のファイルはビューワで開く（M2-39）。フォルダ・ショートカットは、名前が .md でも従来どおり。</summary>
    <TestMethod>
    Public Sub OpensMarkdownInViewer()
        Dim now As DateTime = DateTime.UtcNow
        Dim extensions As String() = {".md", ".markdown"}
        Assert.AreEqual(OpenActionKind.OpenInViewer, OpenAction.For(New FileEntry("README.md", FileAttributes.Archive, 10, now), extensions))
        Assert.AreEqual(OpenActionKind.OpenInViewer, OpenAction.For(New FileEntry("Spec.MARKDOWN", FileAttributes.Archive, 10, now), extensions))
        Assert.AreEqual(OpenActionKind.OpenInViewer, OpenAction.For(New FileEntry("cloud.md", CType(&H400000, FileAttributes), 10, now), extensions), "クラウドのみでも、利用者が開いたのでビューワで開く")
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("notes.txt", FileAttributes.Archive, 10, now), extensions))
        Assert.AreEqual(OpenActionKind.ShellOpen, OpenAction.For(New FileEntry("md", FileAttributes.Archive, 10, now), extensions))
        Assert.AreEqual(OpenActionKind.Navigate, OpenAction.For(New FileEntry("docs.md", FileAttributes.Directory, 0, now), extensions))
        Assert.AreEqual(OpenActionKind.OpenShortcut, OpenAction.For(New FileEntry("a.md.lnk", FileAttributes.Archive, 10, now), extensions))
    End Sub

    <TestMethod>
    Public Sub RejectsNothing()
        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                OpenAction.For(Nothing)
            End Sub)
    End Sub

End Class
