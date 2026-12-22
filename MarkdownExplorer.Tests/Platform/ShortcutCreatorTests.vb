Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ファイルを作る <c>ShortcutCreator.Create</c>（T-12。M4-323）を、一時フォルダの中で確かめる（ウィザードは起こさない）。</summary>
<TestClass>
Public Class ShortcutCreatorTests

    Private Shared Function NewFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    ''' <summary>ファイルとフォルダのショートカットを作る。名前は「&lt;名前&gt; - ショートカット.lnk」で、重なれば番号を付ける。リンク先は作った .lnk から読める。</summary>
    <TestMethod>
    Public Sub CreatesShortcutsToFilesAndFolders()
        Dim folder As String = NewFolder()
        Try
            Dim filePath As String = Path.Combine(folder, "a.txt")
            File.WriteAllText(filePath, "a")
            Dim sub1 As String = Path.Combine(folder, "docs")
            Directory.CreateDirectory(sub1)
            Dim out As String = Path.Combine(folder, "links")
            Directory.CreateDirectory(out)
            Dim sources As New List(Of ShortcutSource) From {New ShortcutSource(filePath, False), New ShortcutSource(sub1, True), New ShortcutSource(filePath, False)}
            Dim creation As ShortcutCreation = ShortcutCreator.CreateAsync(sources, out, longPathsEnabled:=False, NullLog.Instance, CancellationToken.None).GetAwaiter().GetResult()
            Assert.IsNull(creation.Failure)
            Assert.AreEqual(3, creation.Created.Count)
            Assert.AreEqual(Path.Combine(out, "a.txt - ショートカット.lnk"), creation.Created(0))
            Assert.AreEqual(Path.Combine(out, "docs - ショートカット.lnk"), creation.Created(1))
            Assert.AreNotEqual(creation.Created(0), creation.Created(2), "同じ名前は番号を付ける")
            For Each created As String In creation.Created
                Assert.IsTrue(File.Exists(created), created)
            Next
            Dim inspection As ShortcutInspection = ShellLinkResolver.Inspect(creation.Created(0))
            Assert.IsFalse(inspection.IsMarked)
            Assert.AreEqual(filePath, inspection.TargetPath, True)
            Assert.AreEqual(sub1, ShellLinkResolver.Inspect(creation.Created(1)).TargetPath, True)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>リンク先がない項目は、押さえたファイルを残さずに失敗する（それまでに作ったものは残る）。</summary>
    <TestMethod>
    Public Sub FailsWithoutLeavingReservedFile()
        Dim folder As String = NewFolder()
        Try
            Dim filePath As String = Path.Combine(folder, "a.txt")
            File.WriteAllText(filePath, "a")
            Dim out As String = Path.Combine(folder, "links")
            Directory.CreateDirectory(out)
            Dim missing As String = Path.Combine(folder, "none.txt")
            Dim sources As New List(Of ShortcutSource) From {New ShortcutSource(filePath, False), New ShortcutSource(missing, False)}
            Dim creation As ShortcutCreation = ShortcutCreator.CreateAsync(sources, out, False, NullLog.Instance, CancellationToken.None).GetAwaiter().GetResult()
            Assert.IsNotNull(creation.Failure)
            Assert.AreSame(sources(1), creation.FailedSource)
            Assert.AreEqual(1, creation.Created.Count)
            Assert.AreEqual(1, Directory.GetFiles(out).Length, "失敗した項目のファイルを残さない")
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>ショートカットの種類（.lnk）の項目は、リンク先を作らず複製する。取り消されたら、何も作らずにやめる。</summary>
    <TestMethod>
    Public Sub CopiesShortcutFilesAndHonorsCancel()
        Dim folder As String = NewFolder()
        Try
            Dim filePath As String = Path.Combine(folder, "a.txt")
            File.WriteAllText(filePath, "a")
            Dim out As String = Path.Combine(folder, "links")
            Directory.CreateDirectory(out)
            Dim first As ShortcutCreation = ShortcutCreator.CreateAsync(New List(Of ShortcutSource) From {New ShortcutSource(filePath, False)}, out, False, NullLog.Instance,
                                                                       CancellationToken.None).GetAwaiter().GetResult()
            Dim link As String = first.Created(0)
            Dim copy As ShortcutCreation = ShortcutCreator.CreateAsync(New List(Of ShortcutSource) From {New ShortcutSource(link, False)}, out, False, NullLog.Instance,
                                                                      CancellationToken.None).GetAwaiter().GetResult()
            Assert.IsNull(copy.Failure)
            Assert.AreEqual(2, Directory.GetFiles(out, "*.lnk").Length)
            Assert.AreEqual(filePath, ShellLinkResolver.Inspect(copy.Created(0)).TargetPath, True)
            Using canceled As New CancellationTokenSource()
                canceled.Cancel()
                Dim none As ShortcutCreation = ShortcutCreator.CreateAsync(New List(Of ShortcutSource) From {New ShortcutSource(filePath, False)}, out, False, NullLog.Instance,
                                                                          canceled.Token).GetAwaiter().GetResult()
                Assert.IsTrue(none.Canceled)
                Assert.AreEqual(0, none.Created.Count)
            End Using
            Assert.AreEqual(2, Directory.GetFiles(out, "*.lnk").Length)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

End Class
