Imports System.Threading
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>本文索引の大量の変更の当て方（M4-305。B-FT-04・B-FT-07）。</summary>
<TestClass>
Public Class FullTextBulkTests

    Private _folder As String
    Private _database As FullTextDatabase

    <TestInitialize>
    Public Sub CreateDatabase()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        _database = New FullTextDatabase(IO.Path.Combine(_folder, "fulltext.db"))
        _database.OpenOrRecreate()
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        _database.ReleaseReadConnections()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Sub AddDocuments(count As Integer)
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim contents As New List(Of FullTextContent)()
            For n As Integer = 1 To count
                contents.Add(New FullTextContent("D:\docs\f" & (n Mod 50).ToString(Globalization.CultureInfo.InvariantCulture) & "\d" & n.ToString(Globalization.CultureInfo.InvariantCulture) & ".md", 1, 1, "UTF-8", "t", "本文"))
            Next
            FullTextIngester.Write(connection, contents, Nothing, 0)
        End Using
    End Sub

    Private Function DocCount() As Long
        Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT (SELECT count(*) FROM md_doc) * 1000000 + (SELECT count(*) FROM md_fts);"
            Return CLng(command.ExecuteScalar())
        End Using
    End Function

    ''' <summary>祖先のフォルダを引く（ドライブの直下・大文字小文字・兄弟の名前の前置きだけが同じものを含む）。</summary>
    <TestMethod>
    Public Sub FindsAncestorFolders()
        Dim folders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"D:\docs\a", "E:\"}
        Assert.IsTrue(FullTextPaths.HasAncestorIn("D:\docs\a\b\c.md", folders))
        Assert.IsTrue(FullTextPaths.HasAncestorIn("d:\DOCS\A\c.md", folders), "大文字小文字は区別しない")
        Assert.IsTrue(FullTextPaths.HasAncestorIn("E:\x.md", folders), "ドライブの直下")
        Assert.IsFalse(FullTextPaths.HasAncestorIn("D:\docs\ab\c.md", folders), "名前の前置きだけが同じ兄弟は祖先でない")
        Assert.IsFalse(FullTextPaths.HasAncestorIn("D:\docs\a", folders), "自分自身は含まない")
        Assert.IsFalse(FullTextPaths.HasAncestorIn("F:\a.md", folders))
    End Sub

    ''' <summary>フォルダの配下をまとめて外す（1 回のなめ）。待ち行列の外のフォルダ・兄弟は外さない。</summary>
    <TestMethod>
    Public Sub QueueRemovesUnderManyFoldersAtOnce()
        Dim queue As New FullTextIngestQueue()
        queue.AddRange({New FullTextIngestRequest("D:\a\1.md", 1, 1), New FullTextIngestRequest("D:\b\sub\2.md", 1, 1),
                        New FullTextIngestRequest("D:\ab\3.md", 1, 1), New FullTextIngestRequest("D:\c\4.md", 1, 1)})
        Assert.AreEqual(2, queue.RemoveUnderAny({"D:\a", "D:\b"}))
        Assert.AreEqual(2, queue.Count)
    End Sub

    ''' <summary>大量の削除は何度かに分けてコミットし、結果は同じ。取り消しは間で効き、残りは次に拾い直す。</summary>
    <TestMethod>
    Public Sub AppliesLargeDeletionsInChunks()
        Dim total As Integer = FullTextChangePlanner.DeleteChunkSize * 2 + 37
        AddDocuments(total)
        Dim plan As New FullTextPlan()
        Using connection As SqliteConnection = _database.OpenConnection()
            plan.Deletions.AddRange(FullTextDocuments.FindAll(connection))
            Using cancel As New CancellationTokenSource()
                cancel.Cancel()
                Assert.ThrowsExactly(Of OperationCanceledException)(Sub() FullTextChangePlanner.Apply(connection, plan, cancel.Token))
            End Using
            Assert.AreEqual(CLng(total) * 1000001L, DocCount(), "取り消すと、始める前に止まる")
            FullTextChangePlanner.Apply(connection, plan)
        End Using
        Assert.AreEqual(0L, DocCount())
    End Sub

    ''' <summary>表を作り直して空にする。文書は入れ直せる。</summary>
    <TestMethod>
    Public Sub ResetsTables()
        AddDocuments(30)
        _database.ResetTables()
        Assert.AreEqual(0L, DocCount())
        AddDocuments(3)
        Assert.AreEqual(3000003L, DocCount())
    End Sub

End Class
