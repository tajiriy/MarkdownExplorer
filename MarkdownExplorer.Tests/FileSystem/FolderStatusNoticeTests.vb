Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>フォルダに届くかの確かめの結果から出す知らせと記録の文（M4-360c）。</summary>
<TestClass>
Public Class FolderStatusNoticeTests

    <TestMethod>
    Public Sub AvailableHasNoNotice()
        Assert.IsNull(FolderStatusNotice.Message(LocationStatus.Available, "C:\a"))
        Assert.IsNull(FolderStatusNotice.LogText(LocationStatus.Available, "VS Code で開く", "C:\a"))
    End Sub

    <TestMethod>
    Public Sub MissingIsLinkBroken()
        Assert.AreEqual("フォルダが見つかりません: C:\a", FolderStatusNotice.Message(LocationStatus.Missing, "C:\a"))
        Assert.AreEqual("ターミナルで開くフォルダが見つからないので開かなかった: C:\a", FolderStatusNotice.LogText(LocationStatus.Missing, "ターミナルで開く", "C:\a"))
    End Sub

    <TestMethod>
    Public Sub UnavailableIsNotConnected()
        Assert.AreEqual("場所にアクセスできません（未接続）: \\nas\x", FolderStatusNotice.Message(LocationStatus.Unavailable, "\\nas\x"))
        Assert.AreEqual("ビューワで開くフォルダにアクセスできないので開かなかった: \\nas\x", FolderStatusNotice.LogText(LocationStatus.Unavailable, "ビューワで開く", "\\nas\x"))
    End Sub

End Class
