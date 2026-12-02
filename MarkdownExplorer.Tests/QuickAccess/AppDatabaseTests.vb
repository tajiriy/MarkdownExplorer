Imports MarkdownExplorer.Core.QuickAccess
Imports Microsoft.Data.Sqlite
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class AppDatabaseTests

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

    ''' <summary>
    ''' app.db を作る（04 §11、M1-73）: 表（pin_group・pin・usage・recent）、WAL モード、スキーマの版。何度初期化してもよく、書いたものは残る。
    ''' </summary>
    <TestMethod>
    Public Sub CreatesSchemaInWalMode()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Dim database As New AppDatabase(path)
        database.Initialize()
        Assert.IsTrue(IO.File.Exists(path))
        Using connection As SqliteConnection = database.OpenConnection()
            CollectionAssert.AreEquivalent({"pin_group", "pin", "usage", "recent"},
                                           CStr(Scalar(connection, "SELECT group_concat(name, '|') FROM sqlite_master WHERE type = 'table';")).Split("|"c))
            Assert.AreEqual("wal", CStr(Scalar(connection, "PRAGMA journal_mode;")))
            Assert.AreEqual(CLng(AppDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")))
            Assert.AreEqual(1L, CLng(Scalar(connection, "PRAGMA foreign_keys;")), "外部キーの制約は接続ごとに有効")
            Execute(connection, "INSERT INTO pin_group (id, name, sort_order) VALUES (1, 'よく見る', 0);")
            Execute(connection, "INSERT INTO pin (group_id, path, is_folder, sort_order, created_at) VALUES (1, 'D:\docs', 1, 0, 0);")
            Execute(connection, "INSERT INTO usage (path_key, path, is_folder, score, use_count, last_used_at) VALUES ('" & AppDatabase.PathKey("D:\ドキュメント\Ａ.md") &
                    "', 'D:\ドキュメント\Ａ.md', 0, 1.0, 1, 0);")
        End Using
        database.Initialize()
        Using connection As SqliteConnection = New AppDatabase(path).OpenConnection()
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM pin;")), "初期化し直しても残る")
            Assert.AreEqual("D:\ドキュメント\Ａ.md", CStr(Scalar(connection, "SELECT path FROM usage WHERE path_key = '" & AppDatabase.PathKey("d:\ドキュメント\ａ.MD") & "';")),
                            "照合用のキーは、全角の英字も含めて大文字小文字を区別しない。表示用のパスは元の表記")
            Assert.ThrowsExactly(Of SqliteException)(Sub() Execute(connection, "INSERT INTO usage (path_key, path, is_folder, score, use_count, last_used_at) VALUES ('" &
                                                                   AppDatabase.PathKey("d:\ドキュメント\ａ.md") & "', 'x', 0, 1.0, 1, 0);"), "大文字小文字だけが違うパスは同じ行")
            Assert.ThrowsExactly(Of SqliteException)(Sub() Execute(connection, "INSERT INTO pin (group_id, path, is_folder, sort_order, created_at) VALUES (9, 'x', 0, 0, 0);"),
                                                     "ないグループのピンは入らない")
            Assert.ThrowsExactly(Of SqliteException)(Sub() Execute(connection, "DELETE FROM pin_group WHERE id = 1;"), "ピンのあるグループは消せない")
            Execute(connection, "DELETE FROM pin;")
            Execute(connection, "DELETE FROM pin_group WHERE id = 1;")
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM pin_group;")))
        End Using
    End Sub

    ''' <summary>この版より新しい版で作られたファイルは、書き換えずに例外にする。閉じたらファイルを放す（消せる）。</summary>
    <TestMethod>
    Public Sub RejectsNewerSchemaAndReleasesFile()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Dim database As New AppDatabase(path)
        database.Initialize()
        Using connection As SqliteConnection = database.OpenConnection()
            Execute(connection, "PRAGMA user_version = " & (AppDatabase.SchemaVersion + 1).ToString(Globalization.CultureInfo.InvariantCulture) & ";")
        End Using
        Using connection As SqliteConnection = database.OpenConnection()
            Execute(connection, "PRAGMA journal_mode = DELETE;")
        End Using
        Assert.ThrowsExactly(Of NotSupportedException)(Sub() database.Initialize())
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(CLng(AppDatabase.SchemaVersion + 1), CLng(Scalar(connection, "PRAGMA user_version;")), "版は書き換えない")
            Assert.AreEqual("delete", CStr(Scalar(connection, "PRAGMA journal_mode;")), "WAL にも切り替えない")
        End Using
        IO.File.Delete(path)
        Assert.IsFalse(IO.File.Exists(path), "接続のプールを使わないので、閉じたらファイルを消せる")
        Assert.ThrowsExactly(Of ArgumentException)(Function() New AppDatabase(""))
    End Sub

End Class
