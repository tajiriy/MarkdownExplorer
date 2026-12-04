Imports MarkdownExplorer.Core.FullText
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FullTextDatabaseTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = IO.Path.Combine(IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If IO.Directory.Exists(_folder) Then IO.Directory.Delete(_folder, True)
    End Sub

    Private Shared Function Scalar(connection As SqliteConnection, sql As String) As Object
        Using command As SqliteCommand = connection.CreateCommand()
            command.CommandText = sql
            Return command.ExecuteScalar()
        End Using
    End Function

    Private Shared Sub Execute(connection As SqliteConnection, sql As String)
        Using command As SqliteCommand = connection.CreateCommand()
            command.CommandText = sql
            command.ExecuteNonQuery()
        End Using
    End Sub

    Private Function DatabasePath() As String
        Return IO.Path.Combine(_folder, "fulltext.db")
    End Function

    ''' <summary>
    ''' fulltext.db を作る（04 §6、M3-01）: 表（md_doc・md_fts）、WAL モード、スキーマの版。trigram で 3 文字以上の語を探せる（日本語も）。
    ''' 何度初期化してもよく、書いたものは残る。
    ''' </summary>
    <TestMethod>
    Public Sub CreatesSchemaWithTrigramIndex()
        Dim database As New FullTextDatabase(DatabasePath())
        Dim result As FullTextOpenResult = database.OpenOrRecreate()
        Assert.AreEqual(FullTextOpenStatus.Created, result.Status)
        Assert.IsNull(result.Reason)
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual("wal", CStr(Scalar(connection, "PRAGMA journal_mode;")))
            Assert.AreEqual(CLng(FullTextDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")))
            Execute(connection, "INSERT INTO md_doc (id, path_key, path, size, mtime, encoding, indexed_at) VALUES (1, 'D:\DOCS\仕様.MD', 'D:\docs\仕様.md', 10, 0, 'UTF-8', 0);")
            Execute(connection, "INSERT INTO md_fts (rowid, title, body) VALUES (1, '仕様.md 仕様書', '検索の仕様書を書く。Markdown のプレビュー。');")
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM md_fts WHERE md_fts MATCH '仕様書';")), "日本語の 3 文字の語")
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM md_fts WHERE md_fts MATCH 'markdown';")), "英字は大文字小文字を区別しない")
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM md_fts WHERE md_fts MATCH 'ないもの';")))
            Assert.ThrowsExactly(Of SqliteException)(Sub() Execute(connection, "INSERT INTO md_doc (path_key, path, size, mtime, indexed_at) VALUES ('D:\DOCS\仕様.MD', 'd:\Docs\仕様.md', 1, 0, 0);"),
                                                     "大文字小文字だけが違うパスは同じ行（照合用のキー）")
        End Using
        database.Initialize()
        Dim reopened As FullTextOpenResult = New FullTextDatabase(DatabasePath()).OpenOrRecreate()
        Assert.AreEqual(FullTextOpenStatus.Opened, reopened.Status)
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM md_doc;")), "開き直しても残る")
        End Using
    End Sub

    ''' <summary>データベースでないファイル（壊れている）は、消して空で作り直す（キャッシュなので退避しない。04 §11）。</summary>
    <TestMethod>
    Public Sub RecreatesBrokenFile()
        IO.File.WriteAllBytes(DatabasePath(), Text.Encoding.ASCII.GetBytes(New String("x"c, 4096)))
        Dim database As New FullTextDatabase(DatabasePath())
        Dim result As FullTextOpenResult = database.OpenOrRecreate()
        Assert.AreEqual(FullTextOpenStatus.Recreated, result.Status)
        Assert.IsFalse(String.IsNullOrEmpty(result.Reason))
        Assert.AreEqual(1, IO.Directory.GetFiles(_folder, "fulltext.db*").Count(Function(path) Not path.EndsWith("-wal", StringComparison.Ordinal) AndAlso
                                                                                                  Not path.EndsWith("-shm", StringComparison.Ordinal)),
                        "退避したファイルは残さない")
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM md_doc;")))
            Assert.AreEqual(CLng(FullTextDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")))
        End Using
    End Sub

    ''' <summary>版の違うファイル（古い版も、新しい版も）は、移行せずに消して作り直す。</summary>
    <TestMethod>
    Public Sub RecreatesOtherSchemaVersions()
        For Each version As Integer In {FullTextDatabase.SchemaVersion + 1, 99}
            Dim database As New FullTextDatabase(DatabasePath())
            database.OpenOrRecreate()
            Using connection As SqliteConnection = database.OpenConnection()
                Execute(connection, "INSERT INTO md_doc (path_key, path, size, mtime, indexed_at) VALUES ('D:\A.MD', 'D:\a.md', 1, 0, 0);")
                Execute(connection, "PRAGMA user_version = " & version.ToString(Globalization.CultureInfo.InvariantCulture) & ";")
            End Using
            Dim result As FullTextOpenResult = database.OpenOrRecreate()
            Assert.AreEqual(FullTextOpenStatus.Recreated, result.Status, "版 " & version.ToString(Globalization.CultureInfo.InvariantCulture))
            StringAssert.Contains(result.Reason, "版")
            Using connection As SqliteConnection = database.OpenConnection()
                Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM md_doc;")))
                Assert.AreEqual(CLng(FullTextDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")))
            End Using
        Next
    End Sub

    ''' <summary>版は合っているのに表がそろっていないファイルも作り直す。空のファイル（作りかけ）は、そのまま表を作る。</summary>
    <TestMethod>
    Public Sub HandlesMissingTablesAndEmptyFile()
        Dim database As New FullTextDatabase(DatabasePath())
        database.OpenOrRecreate()
        Using connection As SqliteConnection = database.OpenConnection()
            Execute(connection, "DROP TABLE md_fts;")
        End Using
        Dim result As FullTextOpenResult = database.OpenOrRecreate()
        Assert.AreEqual(FullTextOpenStatus.Recreated, result.Status)
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM md_fts;")))
        End Using

        database.DeleteFiles()
        IO.File.WriteAllBytes(DatabasePath(), New Byte() {})
        Dim empty As FullTextOpenResult = database.OpenOrRecreate()
        Assert.AreEqual(FullTextOpenStatus.Opened, empty.Status, "空のファイルは SQLite が新しいデータベースとして扱う")
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM md_doc;")))
        End Using
    End Sub

    ''' <summary>fulltext.db がないのに -wal・-shm だけが残っていれば、先に消してから作る（古い WAL を新しいファイルに読ませない）。</summary>
    <TestMethod>
    Public Sub RemovesOrphanJournalsBeforeCreating()
        IO.File.WriteAllText(DatabasePath() & "-wal", "old")
        IO.File.WriteAllText(DatabasePath() & "-shm", "old")
        Dim database As New FullTextDatabase(DatabasePath())
        Assert.AreEqual(FullTextOpenStatus.Created, database.OpenOrRecreate().Status)
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM md_doc;")))
        End Using
    End Sub

    ''' <summary>
    ''' 壊れている以外の理由（ほかのプロセスが使っている）で開けないときは、ファイルを消さずに例外にする（呼び出し側は、その起動では本文索引を使わない）。
    ''' 版が違うファイルに、直接 Initialize を呼ぶと例外（作り直すのは OpenOrRecreate だけ）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsFileWhenItCannotBeOpened()
        Dim database As New FullTextDatabase(DatabasePath())
        database.OpenOrRecreate()
        Using connection As SqliteConnection = database.OpenConnection()
            Execute(connection, "INSERT INTO md_doc (path_key, path, size, mtime, indexed_at) VALUES ('D:\A.MD', 'D:\a.md', 1, 0, 0);")
            Execute(connection, "PRAGMA wal_checkpoint(TRUNCATE);")
        End Using
        Using lockHolder As New IO.FileStream(DatabasePath(), IO.FileMode.Open, IO.FileAccess.ReadWrite, IO.FileShare.None)
            Assert.ThrowsExactly(Of SqliteException)(Function() database.OpenOrRecreate())
        End Using
        Assert.IsTrue(IO.File.Exists(DatabasePath()))
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM md_doc;")), "使用中のファイルは消さない")
            Execute(connection, "PRAGMA user_version = 99;")
        End Using
        Assert.ThrowsExactly(Of NotSupportedException)(Sub() database.Initialize())
    End Sub

    ''' <summary>作り直し（M3-11）のために、ファイルと -wal・-shm を消せる。</summary>
    <TestMethod>
    Public Sub DeletesFiles()
        Dim database As New FullTextDatabase(DatabasePath())
        database.OpenOrRecreate()
        database.DeleteFiles()
        Assert.AreEqual(0, IO.Directory.GetFiles(_folder, "fulltext.db*").Length)
        Assert.ThrowsExactly(Of ArgumentException)(Function() New FullTextDatabase(""))
    End Sub

    ''' <summary>
    ''' 検索で読むための接続（M3-10）: メモリマップで読み、閉じると使い回す。書く接続で書いた内容が見え、手放せば（作り直しの前など）ファイルを消せる。
    ''' </summary>
    <TestMethod>
    Public Sub OpensPooledReadConnectionsWithMemoryMap()
        Dim database As New FullTextDatabase(IO.Path.Combine(_folder, "fulltext.db"))
        database.OpenOrRecreate()
        Using writer As SqliteConnection = database.OpenConnection()
            FullTextIngester.Write(writer, {New FullTextContent("D:\a.md", 1, 1, "UTF-8", "a.md", "本文")}, Nothing, 0)
        End Using
        Using reader As SqliteConnection = database.OpenReadConnection()
            Assert.IsTrue(Convert.ToInt64(Scalar(reader, "PRAGMA mmap_size;"), Globalization.CultureInfo.InvariantCulture) > 0, "メモリマップで読む")
            Assert.AreEqual(1L, Convert.ToInt64(Scalar(reader, "SELECT count(*) FROM md_doc;"), Globalization.CultureInfo.InvariantCulture))
        End Using
        database.ReleaseReadConnections()
        database.DeleteFiles()
        Assert.IsFalse(IO.File.Exists(database.Path), "使い回していた接続を手放したので消せる")
    End Sub

End Class
