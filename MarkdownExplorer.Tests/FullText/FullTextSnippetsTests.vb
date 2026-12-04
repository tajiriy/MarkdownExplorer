Imports System.Threading
Imports MarkdownExplorer.Core.FullText
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>本文検索の結果の抜粋（02 §3.9、04 §6。M3-07）。</summary>
<TestClass>
Public Class FullTextSnippetsTests

    Private _folder As String
    Private _database As FullTextDatabase
    Private ReadOnly _ids As New Dictionary(Of String, Long)(StringComparer.Ordinal)

    Private Shared ReadOnly Filler As String = New String("あ"c, 100)

    <TestInitialize>
    Public Sub CreateDatabase()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
        _database = New FullTextDatabase(IO.Path.Combine(_folder, "fulltext.db"))
        _database.OpenOrRecreate()
        Dim documents As New List(Of FullTextContent) From {
            Content("D:\docs\long.md", "long.md", Filler & "仕様書の本文。" & Filler & Filler),
            Content("D:\docs\short.md", "short.md", "最初に仕様書。" & vbLf & vbLf & "次の行" & vbTab & "も。"),
            Content("D:\docs\title.md", "title.md 仕様書", "本文には語がない。"),
            Content("D:\docs\kana.md", "kana.md", Filler & "スケジュールの確認と MarkDown の話。"),
            Content("D:\docs\end.md", "end.md", Filler & "末尾の仕様書")}
        Using connection As SqliteConnection = _database.OpenConnection()
            FullTextIngester.Write(connection, documents, Nothing, 0)
            For Each document As FullTextDocument In FullTextDocuments.FindAll(connection)
                _ids(IO.Path.GetFileName(document.Path)) = document.Id
            Next
        End Using
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Shared Function Content(path As String, title As String, body As String) As FullTextContent
        Return New FullTextContent(path, body.Length, 0, "UTF-8", title, body)
    End Function

    Private Function Snippet(text As String, name As String, Optional unifyKana As Boolean = False) As FullTextSnippet
        Using connection As SqliteConnection = _database.OpenConnection()
            Return FullTextSnippets.Create(connection, FullTextQuery.Parse(text, unifyKana), {_ids(name)})(_ids(name))
        End Using
    End Function

    Private Shared Function Marked(snippet As FullTextSnippet) As String()
        Return snippet.Highlights.Select(Function(range) snippet.Text.Substring(range.Start, range.Length)).ToArray()
    End Function

    ''' <summary>最初の一致の 30 文字前から 160 文字。前後を切ったところに …。一致した語を強調する。</summary>
    <TestMethod>
    Public Sub CutsAroundFirstMatch()
        Dim result As FullTextSnippet = Snippet("仕様書", "long.md")
        Assert.IsTrue(result.Text.StartsWith("…" & New String("あ"c, FullTextSnippets.ContextBefore) & "仕様書の本文。", StringComparison.Ordinal), result.Text)
        Assert.IsTrue(result.Text.EndsWith("あ…", StringComparison.Ordinal))
        Assert.AreEqual(FullTextSnippets.MaxLength + 2, result.Text.Length)
        CollectionAssert.AreEqual({"仕様書"}, Marked(result))
        Dim atEnd As FullTextSnippet = Snippet("仕様書", "end.md")
        Assert.IsTrue(atEnd.Text.StartsWith("…", StringComparison.Ordinal) AndAlso atEnd.Text.EndsWith("末尾の仕様書", StringComparison.Ordinal), "本文の終わりまで入れば、後ろに … を付けない")
    End Sub

    ''' <summary>本文の先頭近くなら先頭から（前に … を付けない）。改行・タブの並びは空白 1 つ。除外でない語をすべて強調し、重なる語はまとめる。</summary>
    <TestMethod>
    Public Sub CollapsesWhitespaceAndHighlightsAllTerms()
        Dim result As FullTextSnippet = Snippet("仕様 仕様書 次|ない !本文", "short.md")
        Assert.AreEqual("最初に仕様書。 次の行 も。", result.Text)
        CollectionAssert.AreEqual({"仕様書", "次"}, Marked(result), "1〜2 文字の語も強調し、仕様 と 仕様書 は 1 つにまとめる")
    End Sub

    ''' <summary>title だけで一致したときは、本文の先頭から。</summary>
    <TestMethod>
    Public Sub StartsAtBodyWhenOnlyTitleMatches()
        Dim result As FullTextSnippet = Snippet("仕様書", "title.md")
        Assert.AreEqual("本文には語がない。", result.Text)
        Assert.AreEqual(0, result.Highlights.Count)
    End Sub

    ''' <summary>かなの展開した表記・ASCII の大文字小文字の違いでも位置を探し、強調する（設定が ON ならかなもそろえる）。</summary>
    <TestMethod>
    Public Sub FindsKanaFormsAndAsciiCase()
        Dim kana As FullTextSnippet = Snippet("すけじゅーる markdown", "kana.md", unifyKana:=True)
        Assert.IsTrue(kana.Text.StartsWith("…" & New String("あ"c, FullTextSnippets.ContextBefore) & "スケジュール", StringComparison.Ordinal), kana.Text)
        CollectionAssert.AreEqual({"スケジュール", "MarkDown"}, Marked(kana))
        Dim ascii As FullTextSnippet = Snippet("MARKDOWN", "kana.md")
        Assert.IsTrue(ascii.Text.Contains("の話。"), ascii.Text)
        CollectionAssert.AreEqual({"MarkDown"}, Marked(ascii))
    End Sub

    ''' <summary>本文索引にない番号は入らない。取り消したら OperationCanceledException。</summary>
    <TestMethod>
    Public Sub SkipsMissingAndCancels()
        Using connection As SqliteConnection = _database.OpenConnection()
            Dim result As Dictionary(Of Long, FullTextSnippet) = FullTextSnippets.Create(connection, FullTextQuery.Parse("仕様書", False), {_ids("short.md"), 9999L, _ids("short.md")})
            CollectionAssert.AreEquivalent({_ids("short.md")}, result.Keys.ToArray())
            Using source As New CancellationTokenSource()
                source.Cancel()
                Assert.ThrowsExactly(Of OperationCanceledException)(Function() FullTextSnippets.Create(connection, FullTextQuery.Parse("仕様書", False), {_ids("short.md")}, source.Token))
            End Using
        End Using
    End Sub

End Class
