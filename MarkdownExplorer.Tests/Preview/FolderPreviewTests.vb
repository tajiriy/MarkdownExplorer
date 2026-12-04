Imports System.Globalization
Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>フォルダのプレビュー（02 §6.1。M2-36）。</summary>
<TestClass>
Public Class FolderPreviewTests

    Private Shared ReadOnly Modified As New DateTime(2026, 12, 4, 1, 2, 0, DateTimeKind.Utc)

    Private Shared Function File(name As String, Optional size As Long = 100) As FileEntry
        Return New FileEntry(name, FileAttributes.Archive, size, Modified)
    End Function

    Private Shared Function Folder(name As String) As FileEntry
        Return New FileEntry(name, FileAttributes.Directory, 0, Modified)
    End Function

    ''' <summary>README.md を探す（大文字小文字は区別しない。フォルダ・ほかの名前〔README.txt など〕は選ばない）。</summary>
    <TestMethod>
    Public Sub FindsReadme()
        Assert.AreEqual("readme.MD", FolderPreview.FindReadme({Folder("docs"), File("a.md"), File("readme.MD")}).Name)
        Assert.IsNull(FolderPreview.FindReadme({Folder("README.md"), File("README.txt"), File("README"), File("README.markdown")}))
        Assert.IsNull(FolderPreview.FindReadme(New FileEntry() {}))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() FolderPreview.FindReadme(Nothing))
    End Sub

    ''' <summary>空・空白だけの README は出さない（中身の一覧にする）。</summary>
    <TestMethod>
    Public Sub SkipsEmptyReadme()
        Assert.IsTrue(FolderPreview.ShowsReadme("# 見出し"))
        Assert.IsFalse(FolderPreview.ShowsReadme(""))
        Assert.IsFalse(FolderPreview.ShowsReadme(" " & vbCrLf & vbTab))
        Assert.IsFalse(FolderPreview.ShowsReadme(Nothing))
    End Sub

    ''' <summary>中身の一覧は先頭 100 件。見出しにフォルダとファイルの数、出さなかった数を出す。フォルダは大きさを出さない。</summary>
    <TestMethod>
    Public Sub ListsFirstItems()
        Dim entries As New List(Of FileEntry)()
        For i As Integer = 1 To 10
            entries.Add(Folder("folder" & i.ToString("000", CultureInfo.InvariantCulture)))
        Next
        For i As Integer = 1 To 1140
            entries.Add(File("file" & i.ToString("0000", CultureInfo.InvariantCulture) & ".txt", 2048))
        Next
        Dim view As FolderPreview = FolderPreview.ListFor("C:\data\logs", entries)
        Assert.AreEqual("logs", view.Name)
        Assert.AreEqual("1,150 個の項目（フォルダ 10、ファイル 1,140）", view.Info)
        Assert.AreEqual(FolderPreview.MaxItems, view.Items.Count)
        Assert.AreEqual("ほか 1,050 個の項目", view.More)
        Assert.AreEqual("folder001", view.Items(0).Name)
        Assert.IsTrue(view.Items(0).IsFolder)
        Assert.AreEqual("", view.Items(0).SizeLabel)
        Assert.AreEqual("file0001.txt", view.Items(10).Name)
        Assert.IsFalse(view.Items(10).IsFolder)
        Assert.AreEqual(FolderContents.FormatSize(entries(10)), view.Items(10).SizeLabel)
        Assert.AreEqual(Modified.ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture), view.Items(10).Modified)
    End Sub

    ''' <summary>空のフォルダはその旨。すべて出したら、出さなかった数は空。更新日時がわからない項目は空。</summary>
    <TestMethod>
    Public Sub ListsEmptyAndSmallFolders()
        Dim empty As FolderPreview = FolderPreview.ListFor("\\nas\share\empty", New FileEntry() {})
        Assert.AreEqual("空のフォルダです。", empty.Info)
        Assert.AreEqual(0, empty.Items.Count)
        Assert.AreEqual("", empty.More)
        Dim small As FolderPreview = FolderPreview.ListFor("C:\a", {New FileEntry("x.md", FileAttributes.Archive, 1, DateTime.MinValue)})
        Assert.AreEqual("1 個の項目（フォルダ 0、ファイル 1）", small.Info)
        Assert.AreEqual("", small.More)
        Assert.AreEqual("", small.Items(0).Modified)
        Assert.AreEqual("C:\", FolderPreview.ListFor("C:\", New FileEntry() {}).Name, "名前のないルートはパスを出す")
        Assert.ThrowsExactly(Of ArgumentException)(Function() FolderPreview.ListFor("", New FileEntry() {}))
    End Sub

End Class
