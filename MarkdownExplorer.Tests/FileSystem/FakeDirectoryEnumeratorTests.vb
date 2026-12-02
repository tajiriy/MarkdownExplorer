Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>Core の列挙のインターフェイスが、偽の実装で差し替えられることを確かめる（M1-10 の完了条件。後のタスクのテストもこの偽物を使う）。</summary>
<TestClass>
Public Class FakeDirectoryEnumeratorTests

    Private Shared Function CreateTree() As IDirectoryEnumerator
        Return New FakeDirectoryEnumerator().
            AddFile("C:\root\README.md", 100).
            AddFile("C:\root\docs\spec.md", 200).
            AddFolder("C:\root\empty")
    End Function

    <TestMethod>
    Public Sub ListsEntriesThroughInterface()
        Dim names As String() = CreateTree().Enumerate("C:\root", CancellationToken.None).Select(Function(entry) entry.Name).OrderBy(Function(name) name, StringComparer.Ordinal).ToArray()
        CollectionAssert.AreEqual({"README.md", "docs", "empty"}, names)
        Assert.IsTrue(CreateTree().Enumerate("C:\root", CancellationToken.None).Single(Function(entry) entry.Name = "docs").IsDirectory)
        Assert.AreEqual(0, CreateTree().Enumerate("C:\root\empty", CancellationToken.None).Count())
    End Sub

    ''' <summary>途中でアクセス拒否・切断が起きる場合を再現できる（呼び出し側は、それまでの項目を受け取ったうえで例外を受ける）。</summary>
    <TestMethod>
    Public Sub CanFailPartway()
        Dim enumerator As IDirectoryEnumerator = New FakeDirectoryEnumerator().
            AddFile("C:\nas\a.md", 1).AddFile("C:\nas\b.md", 1).
            FailAt("C:\nas", 1, New IOException("ネットワークが切断された"))
        Dim received As New List(Of String)()
        Assert.ThrowsExactly(Of IOException)(
            Sub()
                For Each entry As FileEntry In enumerator.Enumerate("C:\nas", CancellationToken.None)
                    received.Add(entry.Name)
                Next
            End Sub)
        CollectionAssert.AreEqual({"a.md"}, received)
    End Sub

    <TestMethod>
    Public Sub HonorsCancellationAndMissingFolder()
        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(
                Sub()
                    CreateTree().Enumerate("C:\root", source.Token).ToList()
                End Sub)
        End Using
        Assert.ThrowsExactly(Of DirectoryNotFoundException)(
            Sub()
                CreateTree().Enumerate("C:\none", CancellationToken.None).ToList()
            End Sub)
    End Sub

End Class
