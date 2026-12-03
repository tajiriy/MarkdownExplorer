Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Viewer
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>Markdown クイックオープンの候補（M2-52）。</summary>
<TestClass>
Public Class QuickOpenCandidatesTests

    Private Shared ReadOnly Extensions As String() = {".md", ".markdown"}

    ''' <summary>よく使う → 最近使った の順に、Markdown だけを、同じパスは 1 回だけ、上限まで。</summary>
    <TestMethod>
    Public Sub SelectsMarkdownWithoutDuplicates()
        Dim frequent As String() = {"C:\docs\a.md", "C:\docs\data.txt", "c:\DOCS\A.MD", "C:\docs\b.markdown"}
        Dim recent As String() = {"C:\docs\c.md", "C:\docs\a.md", "C:\docs\notes.log"}
        Dim selected As List(Of CandidatePath) = QuickOpenCandidates.Select(frequent, recent, Extensions, 10)
        CollectionAssert.AreEqual({"C:\docs\a.md", "C:\docs\b.markdown", "C:\docs\c.md"}, selected.Select(Function(candidate) candidate.Path).ToArray())
        CollectionAssert.AreEqual({CandidateSection.Frequent, CandidateSection.Frequent, CandidateSection.Recent}, selected.Select(Function(candidate) candidate.Section).ToArray())
        Assert.IsTrue(selected.All(Function(candidate) Not candidate.IsFolder))
        ' 上限
        Assert.AreEqual(2, QuickOpenCandidates.Select(frequent, recent, Extensions, 2).Count)
        ' 空・Nothing
        Assert.AreEqual(0, QuickOpenCandidates.Select(Nothing, Nothing, Extensions, 10).Count)
        Assert.AreEqual(0, QuickOpenCandidates.Select(frequent, recent, Nothing, 10).Count)
        Assert.AreEqual(0, QuickOpenCandidates.Select(frequent, recent, Extensions, 0).Count, "上限 0")
    End Sub

    ''' <summary>拡張子の一覧の空の要素は使わない（すべてのファイルが Markdown にならない）。</summary>
    <TestMethod>
    Public Sub IgnoresEmptyExtensions()
        Dim selected As List(Of CandidatePath) = QuickOpenCandidates.Select({"C:\docs\a.txt", "C:\docs\a.md"}, Nothing, {"", ".md"}, 10)
        CollectionAssert.AreEqual({"C:\docs\a.md"}, selected.Select(Function(candidate) candidate.Path).ToArray())
    End Sub

End Class
