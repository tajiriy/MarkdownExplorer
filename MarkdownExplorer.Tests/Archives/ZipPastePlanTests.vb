Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Archives
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>zip の中への貼り付けの計画（同じ名前のファイル・ぶつかる項目・付けられない名前・表示中の zip そのもの。02 §5.6。07 §1 の 357。M4-111）。</summary>
<TestClass>
Public Class ZipPastePlanTests

    Private Const ZipPath As String = "C:\work\a.zip"

    Private Shared Function CatalogOf(raw As RawZip) As ZipCatalog
        Using stream As New MemoryStream(raw.Build())
            Return ZipCatalog.Read(stream, Encoding.UTF8)
        End Using
    End Function

    Private Shared Function Sample() As ZipCatalog
        Return CatalogOf(New RawZip().Add("a.txt", "a").Add("docs/b.txt", "b").Add("docs/sub/").Add("file", "f").Add("Folder/x.txt", "x"))
    End Function

    Private Shared Function FileItem(entryName As String) As ZipSourceItem
        Return New ZipSourceItem("C:\src\" & entryName.Replace("/"c, "\"c), entryName, False, 1, New DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc), False)
    End Function

    Private Shared Function FolderItem(entryName As String) As ZipSourceItem
        Return New ZipSourceItem("C:\src\" & entryName.TrimEnd("/"c).Replace("/"c, "\"c), entryName, True, 0, New DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc), False)
    End Function

    Private Shared Function PlanOf(ParamArray items As ZipSourceItem()) As ZipCreationPlan
        Return New ZipCreationPlan(items.ToList())
    End Function

    Private Shared Function Describe(changes As ZipChanges) As String()
        Return changes.Items.Select(Function(change) change.Kind.ToString() & " " & change.InnerPath & If(change.SourcePath Is Nothing, "", " < " & change.SourcePath)).ToArray()
    End Function

    ''' <summary>同じ名前のファイル（大文字小文字は区別しない）を数え、置き換えるなら足し、とばすなら除く。あるフォルダは足さない。表示中の zip は入れない。</summary>
    <TestMethod>
    Public Sub CountsConflictsAndBuildsChanges()
        Dim self As New ZipSourceItem(ZipPath, "a.zip", False, 10, DateTime.UtcNow, False)
        Dim plan As New ZipPastePlan(Sample(), ArchivePath.Create(ZipPath, ""),
                                     PlanOf(FileItem("A.TXT"), FolderItem("docs/"), FileItem("docs/b.txt"), FileItem("docs/c.txt"), FolderItem("new/"), self))
        Assert.AreEqual(5, plan.Count)
        Assert.IsTrue(plan.ExcludesZipItself)
        Assert.AreEqual(2, plan.ConflictCount)
        Assert.IsNull(plan.BlockedPath)
        Assert.IsNull(plan.InvalidName)
        CollectionAssert.AreEqual({"AddFile A.TXT < C:\src\A.TXT", "AddFile docs/b.txt < C:\src\docs\b.txt", "AddFile docs/c.txt < C:\src\docs\c.txt", "AddFolder new"},
                                  Describe(plan.Changes(ZipPasteMode.Replace)))
        CollectionAssert.AreEqual({"AddFile docs/c.txt < C:\src\docs\c.txt", "AddFolder new"}, Describe(plan.Changes(ZipPasteMode.Skip)))
    End Sub

    ''' <summary>貼り付け先が zip の中のフォルダなら、その下のパスで照らす。</summary>
    <TestMethod>
    Public Sub UsesTargetFolder()
        Dim plan As New ZipPastePlan(Sample(), ArchivePath.Create(ZipPath, "DOCS"), PlanOf(FileItem("b.txt"), FolderItem("sub/"), FileItem("sub/d.txt")))
        Assert.AreEqual(1, plan.ConflictCount)
        Assert.IsFalse(plan.ExcludesZipItself)
        CollectionAssert.AreEqual({"AddFile DOCS/sub/d.txt < C:\src\sub\d.txt"}, Describe(plan.Changes(ZipPasteMode.Skip)))
        CollectionAssert.AreEqual({"AddFile DOCS/b.txt < C:\src\b.txt", "AddFile DOCS/sub/d.txt < C:\src\sub\d.txt"}, Describe(plan.Changes(ZipPasteMode.Replace)))
    End Sub

    ''' <summary>ファイルとフォルダの名前が同じ・zip ではファイルの所へ入るものはぶつかる（貼り付けない）。付けられない名前も貼り付けない。</summary>
    <TestMethod>
    Public Sub FindsBlockedItemsAndInvalidNames()
        Dim root As ArchivePath = ArchivePath.Create(ZipPath, "")
        Assert.AreEqual("docs", New ZipPastePlan(Sample(), root, PlanOf(FileItem("docs"))).BlockedPath)
        Assert.AreEqual("file", New ZipPastePlan(Sample(), root, PlanOf(FolderItem("file/"))).BlockedPath)
        Assert.AreEqual("FILE", New ZipPastePlan(Sample(), root, PlanOf(FolderItem("FILE/"), FileItem("FILE/inner.txt"))).BlockedPath)
        Assert.AreEqual("file/inner.txt", New ZipPastePlan(Sample(), root, PlanOf(FileItem("file/inner.txt"))).BlockedPath)
        Assert.AreEqual("folder/x.txt/y.txt", New ZipPastePlan(Sample(), root, PlanOf(FileItem("folder/x.txt/y.txt"))).BlockedPath)
        Dim blocked As New ZipPastePlan(Sample(), root, PlanOf(FileItem("docs")))
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() blocked.Changes(ZipPasteMode.Replace))

        Dim invalid As New ZipPastePlan(Sample(), root, PlanOf(FolderItem("bad./"), FileItem("bad./x.txt"), FileItem("ok.txt")))
        Assert.AreEqual("C:\src\bad.", invalid.InvalidName)
        Assert.IsNull(invalid.BlockedPath)
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() invalid.Changes(ZipPasteMode.Skip))
        Assert.AreEqual("C:\src\x ", New ZipPastePlan(Sample(), root, PlanOf(FileItem("x "))).InvalidName)
    End Sub

    ''' <summary>表示中の zip そのものだけなら、入れる項目はない（zip と同じ名前のフォルダは入れる）。</summary>
    <TestMethod>
    Public Sub ExcludesOnlyTheZipFile()
        Dim plan As New ZipPastePlan(Sample(), ArchivePath.Create(ZipPath, ""), PlanOf(New ZipSourceItem(ZipPath.ToUpperInvariant(), "A.ZIP", False, 10, DateTime.UtcNow, False)))
        Assert.AreEqual(0, plan.Count)
        Assert.IsTrue(plan.ExcludesZipItself)
        Assert.AreEqual(0, plan.Changes(ZipPasteMode.Replace).Count)
        Dim folder As New ZipPastePlan(Sample(), ArchivePath.Create(ZipPath, ""), PlanOf(New ZipSourceItem(ZipPath, "a.zip/", True, 0, DateTime.UtcNow, False)))
        Assert.AreEqual(1, folder.Count)
        Assert.IsFalse(folder.ExcludesZipItself)
    End Sub

End Class
