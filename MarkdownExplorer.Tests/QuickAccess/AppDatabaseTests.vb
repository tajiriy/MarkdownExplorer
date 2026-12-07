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
            Assert.AreEqual(4, AppDatabase.SchemaVersion, "版 4（表示用の表記。M4-69）")
            Assert.AreEqual(CLng(AppDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")))
            Assert.AreEqual(1L, CLng(Scalar(connection, "PRAGMA foreign_keys;")), "外部キーの制約は接続ごとに有効")
            For Each table As String In {"pin", "usage", "recent"}
                Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM pragma_table_info('" & table & "') WHERE name = 'display_path';")), table & " に表示用の表記")
            Next
            Execute(connection, "INSERT INTO pin_group (id, name, sort_order) VALUES (1, 'よく見る', 0);")
            Execute(connection, "INSERT INTO pin (group_id, path_key, path, is_folder, sort_order, created_at) VALUES (1, 'D:\DOCS', 'D:\docs', 1, 0, 0);")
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
            Assert.ThrowsExactly(Of SqliteException)(Sub() Execute(connection, "INSERT INTO pin (group_id, path_key, path, is_folder, sort_order, created_at) VALUES (9, 'X', 'x', 0, 0, 0);"),
                                                     "ないグループのピンは入らない")
            Assert.ThrowsExactly(Of SqliteException)(Sub() Execute(connection, "DELETE FROM pin_group WHERE id = 1;"), "ピンのあるグループは消せない")
            Execute(connection, "DELETE FROM pin;")
            Execute(connection, "DELETE FROM pin_group WHERE id = 1;")
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM pin_group;")))
        End Using
    End Sub

    Private Shared ReadOnly FixedTime As New DateTime(2026, 12, 3, 10, 15, 0)

    ''' <summary>起動時（M1-73a）: なければ作る。あれば整合性を確かめて開く。</summary>
    <TestMethod>
    Public Sub CreatesOrOpensOnStartup()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Dim database As New AppDatabase(path, Function() FixedTime)
        Dim created As AppDatabaseOpenResult = database.InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Created, created.Status)
        Assert.IsNull(created.BrokenCopyPath)
        Using connection As SqliteConnection = database.OpenConnection()
            Execute(connection, "INSERT INTO pin_group (name, sort_order) VALUES ('a', 0);")
        End Using
        Dim opened As AppDatabaseOpenResult = database.InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Opened, opened.Status)
        Assert.IsNull(opened.Error)
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM pin_group;")))
        End Using
        Assert.AreEqual(1, IO.Directory.GetFiles(_folder).Length, "閉じた後は app.db だけ（WAL は書き戻して消える）")
    End Sub

    ''' <summary>
    ''' データベースでないファイルは、app.db.broken-&lt;日時&gt; に退避して空で作り直す（04 §11、M1-73a）。残っている -wal・-shm も一緒に退避する
    ''' （壊れた -wal は SQLite が開いたときに消すこともある）。
    ''' 同じ名前があれば -1 を付ける。
    ''' </summary>
    <TestMethod>
    Public Sub RecoversFromNonDatabaseFile()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        IO.File.WriteAllText(path, "これはデータベースではない。これはデータベースではない。これはデータベースではない。")
        IO.File.WriteAllText(path & "-wal", "古い WAL")
        IO.File.WriteAllText(path & ".broken-20261203-101500", "前に退避したもの")
        Dim result As AppDatabaseOpenResult = New AppDatabase(path, Function() FixedTime).InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Recovered, result.Status)
        Assert.AreEqual(path & ".broken-20261203-101500-1", result.BrokenCopyPath)
        Assert.IsInstanceOfType(Of SqliteException)(result.Error)
        StringAssert.StartsWith(IO.File.ReadAllText(result.BrokenCopyPath), "これはデータベースではない")
        ' 壊れた -wal は、開いたときに SQLite が消すこともある。残っていれば退避し、新しい app.db の横には残さない
        If IO.File.Exists(result.BrokenCopyPath & "-wal") Then Assert.AreEqual("古い WAL", IO.File.ReadAllText(result.BrokenCopyPath & "-wal"))
        Assert.IsFalse(IO.File.Exists(path & "-wal"), "古い WAL を新しい app.db に読ませない")
        Assert.AreEqual("前に退避したもの", IO.File.ReadAllText(path & ".broken-20261203-101500"), "前に退避したものは上書きしない")
        Using connection As SqliteConnection = New AppDatabase(path).OpenConnection()
            Assert.AreEqual(CLng(AppDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")), "空で作り直した")
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM usage;")))
        End Using
    End Sub

    ''' <summary>
    ''' app.db がないのに -wal・-shm だけが残っている（前の退避が途中で失敗したなど）ときは、先にそれらを退避してから作る（古い WAL を新しい app.db に
    ''' 読ませない。M1-73a）。退避の名前は、-shm も含めて同じ名前がないものにする。
    ''' </summary>
    <TestMethod>
    Public Sub MovesOrphanJournalsBeforeCreating()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        IO.File.WriteAllText(path & "-wal", "残っていた WAL")
        IO.File.WriteAllText(path & "-shm", "残っていた SHM")
        IO.File.WriteAllText(path & ".broken-20261203-101500-shm", "前の退避の -shm")
        Dim result As AppDatabaseOpenResult = New AppDatabase(path, Function() FixedTime).InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Created, result.Status)
        Assert.AreEqual(path & ".broken-20261203-101500-1", result.BrokenCopyPath)
        Assert.AreEqual("残っていた WAL", IO.File.ReadAllText(result.BrokenCopyPath & "-wal"))
        Assert.AreEqual("残っていた SHM", IO.File.ReadAllText(result.BrokenCopyPath & "-shm"))
        Assert.IsFalse(IO.File.Exists(result.BrokenCopyPath), "app.db はなかったので、-wal・-shm だけを退避した")
        Assert.IsFalse(IO.File.Exists(path & "-wal"))
        Using connection As SqliteConnection = New AppDatabase(path).OpenConnection()
            Assert.AreEqual(CLng(AppDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")))
        End Using
    End Sub

    ''' <summary>退避の途中で失敗しても（-shm を移せない）、app.db は元の場所に残り（-wal・-shm を先に、app.db を最後に移す）、次の起動でやり直せる。</summary>
    <TestMethod>
    Public Sub KeepsDatabaseWhenMovingAsideFails()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        IO.File.WriteAllText(path, "これはデータベースではない。これはデータベースではない。")
        IO.File.WriteAllText(path & "-shm", "使用中の SHM")
        Using locked As New IO.FileStream(path & "-shm", IO.FileMode.Open, IO.FileAccess.ReadWrite, IO.FileShare.None)
            Dim failed As Boolean = False
            Try
                Dim unexpected As AppDatabaseOpenResult = New AppDatabase(path, Function() FixedTime).InitializeOrRecover()
                Assert.Fail("例外にならなかった: " & unexpected.Status.ToString())
            Catch ex As Exception When TypeOf ex Is IO.IOException OrElse TypeOf ex Is SqliteException
                failed = True
            End Try
            Assert.IsTrue(failed, "退避できない（または開けない）ので例外")
            StringAssert.StartsWith(IO.File.ReadAllText(path), "これはデータベースではない", "app.db は元の場所に残る")
        End Using
        Dim retried As AppDatabaseOpenResult = New AppDatabase(path, Function() FixedTime).InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Recovered, retried.Status, "次の起動でやり直せる")
    End Sub

    ''' <summary>中身の一部が壊れたファイル（整合性の確認で問題が見つかる、または SQLite が壊れていると返す）も、退避して作り直す。</summary>
    <TestMethod>
    Public Sub RecoversFromCorruptedPages()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Dim database As New AppDatabase(path, Function() FixedTime)
        database.Initialize()
        Using connection As SqliteConnection = database.OpenConnection()
            Using transaction As SqliteTransaction = connection.BeginTransaction()
                For i As Integer = 1 To 3000
                    Using command As SqliteCommand = connection.CreateCommand()
                        command.Transaction = transaction
                        command.CommandText = "INSERT INTO usage (path_key, path, is_folder, score, use_count, last_used_at) VALUES ($key, $path, 0, 1.0, 1, 0);"
                        command.Parameters.AddWithValue("$key", "D:\DOCS\FILE" & i.ToString(Globalization.CultureInfo.InvariantCulture))
                        command.Parameters.AddWithValue("$path", "D:\docs\file" & i.ToString(Globalization.CultureInfo.InvariantCulture))
                        command.ExecuteNonQuery()
                    End Using
                Next
                transaction.Commit()
            End Using
        End Using
        Dim bytes As Byte() = IO.File.ReadAllBytes(path)
        Assert.IsTrue(bytes.Length > 4096 * 8, "複数のページがある")
        ' 先頭のページ（ヘッダと表の定義）は残し、途中のページを壊す
        For i As Integer = 4096 * 3 To 4096 * 6 - 1
            bytes(i) = &HA5
        Next
        IO.File.WriteAllBytes(path, bytes)
        Dim result As AppDatabaseOpenResult = database.InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Recovered, result.Status)
        Assert.IsNotNull(result.Error)
        Assert.IsTrue(IO.File.Exists(result.BrokenCopyPath))
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM usage;")), "空で作り直した")
        End Using
    End Sub

    ''' <summary>使用中で開けない、この版より新しい版で作られた、などのときは、ファイルに触らずに例外にする（壊れているとはみなさない）。</summary>
    <TestMethod>
    Public Sub LeavesUnreadableFilesAlone()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Dim database As New AppDatabase(path, Function() FixedTime)
        database.Initialize()
        Using connection As SqliteConnection = database.OpenConnection()
            Execute(connection, "PRAGMA user_version = " & (AppDatabase.SchemaVersion + 1).ToString(Globalization.CultureInfo.InvariantCulture) & ";")
        End Using
        Assert.ThrowsExactly(Of NotSupportedException)(Function() database.InitializeOrRecover())
        Using locked As New IO.FileStream(path, IO.FileMode.Open, IO.FileAccess.ReadWrite, IO.FileShare.None)
            Assert.ThrowsExactly(Of SqliteException)(Function() database.InitializeOrRecover(), "使用中")
        End Using
        CollectionAssert.AreEqual({path}, IO.Directory.GetFiles(_folder), "退避していない")
    End Sub

    ''' <summary>
    ''' 古い版のファイルは、版ごとの移行を当てる。版 1 → 2: 最近使ったに照合用のキーを足す（開発中だけの形なので、最近使ったの中身は捨てる）。
    ''' ほかの表の中身は残す。
    ''' </summary>
    <TestMethod>
    Public Sub MigratesFromVersion1()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Using connection As New SqliteConnection("Data Source=" & path & ";Pooling=False")
            connection.Open()
            For Each sql As String In {
                    "CREATE TABLE pin_group (id INTEGER PRIMARY KEY, name TEXT NOT NULL, sort_order INTEGER NOT NULL, collapsed INTEGER NOT NULL DEFAULT 0);",
                    "CREATE TABLE pin (id INTEGER PRIMARY KEY, group_id INTEGER NOT NULL REFERENCES pin_group(id), path TEXT NOT NULL, alias TEXT, is_folder INTEGER NOT NULL, sort_order INTEGER NOT NULL, created_at INTEGER NOT NULL);",
                    "CREATE TABLE usage (path_key TEXT PRIMARY KEY, path TEXT NOT NULL, is_folder INTEGER NOT NULL, score REAL NOT NULL, use_count INTEGER NOT NULL, last_used_at INTEGER NOT NULL, hidden INTEGER NOT NULL DEFAULT 0);",
                    "CREATE TABLE recent (id INTEGER PRIMARY KEY, path TEXT NOT NULL, is_folder INTEGER NOT NULL, used_at INTEGER NOT NULL);",
                    "INSERT INTO usage (path_key, path, is_folder, score, use_count, last_used_at) VALUES ('D:\X', 'D:\x', 1, 2.0, 2, 0);",
                    "INSERT INTO recent (path, is_folder, used_at) VALUES ('D:\x', 1, 0);",
                    "PRAGMA user_version = 1;"}
                Execute(connection, sql)
            Next
        End Using
        Dim result As AppDatabaseOpenResult = New AppDatabase(path).InitializeOrRecover()
        Assert.AreEqual(AppDatabaseOpenStatus.Opened, result.Status)
        Using connection As SqliteConnection = New AppDatabase(path).OpenConnection()
            Assert.AreEqual(CLng(AppDatabase.SchemaVersion), CLng(Scalar(connection, "PRAGMA user_version;")))
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM pragma_table_info('recent') WHERE name = 'path_key';")), "最近使ったに照合用のキー")
            Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM pragma_table_info('pin') WHERE name = 'path_key';")), "ピンに照合用のキー（版 3）")
            For Each table As String In {"pin", "usage", "recent"}
                Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM pragma_table_info('" & table & "') WHERE name = 'display_path';")), table & " に表示用の表記（版 4）")
            Next
            Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM recent;")), "最近使ったの中身は捨てる")
            Assert.AreEqual(2L, CLng(Scalar(connection, "SELECT use_count FROM usage WHERE path_key = 'D:\X';")), "よく使うの中身は残す")
        End Using
        Dim recent As New RecentStore(New AppDatabase(path))
        recent.RecordUse("D:\x", True)
        Assert.AreEqual("D:\x", recent.GetLatest(1).Single().Path)
    End Sub

    ''' <summary>
    ''' 版 3 のファイル（0.9.1 が作ったもの）は、版 4 の移行で表示用の表記の列を足すだけで、中身（グループ・ピン・別名・よく使う・外した印・最近使った）は
    ''' 残す（07 §1 #315、M4-69）。足した列は NULL（表示には照合用の表記を使う）。移行した後は、表示用の表記を書ける。
    ''' </summary>
    <TestMethod>
    Public Sub MigratesFromVersion3KeepingData()
        Dim path As String = IO.Path.Combine(_folder, "app.db")
        Using connection As New SqliteConnection("Data Source=" & path & ";Pooling=False")
            connection.Open()
            ' 0.9.1（版 3）の表の形
            For Each sql As String In {
                    "PRAGMA journal_mode = WAL;",
                    "CREATE TABLE pin_group (id INTEGER PRIMARY KEY, name TEXT NOT NULL, sort_order INTEGER NOT NULL, collapsed INTEGER NOT NULL DEFAULT 0);",
                    "CREATE TABLE pin (id INTEGER PRIMARY KEY, group_id INTEGER NOT NULL REFERENCES pin_group(id), path_key TEXT NOT NULL UNIQUE, path TEXT NOT NULL, alias TEXT, is_folder INTEGER NOT NULL, sort_order INTEGER NOT NULL, created_at INTEGER NOT NULL);",
                    "CREATE INDEX pin_group_id ON pin(group_id);",
                    "CREATE TABLE usage (path_key TEXT PRIMARY KEY, path TEXT NOT NULL, is_folder INTEGER NOT NULL, score REAL NOT NULL, use_count INTEGER NOT NULL, last_used_at INTEGER NOT NULL, hidden INTEGER NOT NULL DEFAULT 0);",
                    "CREATE TABLE recent (id INTEGER PRIMARY KEY, path_key TEXT NOT NULL UNIQUE, path TEXT NOT NULL, is_folder INTEGER NOT NULL, used_at INTEGER NOT NULL);",
                    "CREATE INDEX recent_used_at ON recent(used_at);",
                    "INSERT INTO pin_group (id, name, sort_order, collapsed) VALUES (1, '仕事', 0, 1);",
                    "INSERT INTO pin (group_id, path_key, path, alias, is_folder, sort_order, created_at) VALUES (1, '\\NAS\SHARE\DOCS', '\\nas\share\docs', '資料', 1, 0, 0);",
                    "INSERT INTO usage (path_key, path, is_folder, score, use_count, last_used_at, hidden) VALUES ('\\NAS\SHARE\A.MD', '\\nas\share\a.md', 0, 2.0, 2, 0, 0);",
                    "INSERT INTO usage (path_key, path, is_folder, score, use_count, last_used_at, hidden) VALUES ('D:\HIDDEN', 'D:\hidden', 1, 1.0, 1, 0, 1);",
                    "INSERT INTO recent (path_key, path, is_folder, used_at) VALUES ('\\NAS\SHARE\A.MD', '\\nas\share\a.md', 0, 0);",
                    "PRAGMA user_version = 3;"}
                Execute(connection, sql)
            Next
        End Using
        Dim database As New AppDatabase(path)
        Assert.AreEqual(AppDatabaseOpenStatus.Opened, database.InitializeOrRecover().Status, "0.9.1 の版 3 のファイルを開ける")
        Using connection As SqliteConnection = database.OpenConnection()
            Assert.AreEqual(4L, CLng(Scalar(connection, "PRAGMA user_version;")), "版 4 を書く")
            For Each table As String In {"pin", "usage", "recent"}
                Assert.AreEqual(1L, CLng(Scalar(connection, "SELECT count(*) FROM pragma_table_info('" & table & "') WHERE name = 'display_path';")), table & " に列を足した")
                Assert.AreEqual(0L, CLng(Scalar(connection, "SELECT count(*) FROM " & table & " WHERE display_path IS NOT NULL;")), table & " の足した列は NULL")
            Next
            Assert.AreEqual("ok", CStr(Scalar(connection, "PRAGMA quick_check;")))
        End Using
        Dim pins As New PinStore(database)
        Dim group As PinGroup = pins.GetGroups().Single()
        Assert.AreEqual("仕事", group.Name)
        Assert.IsTrue(group.Collapsed)
        Dim pin As Pin = group.Pins.Single()
        Assert.AreEqual("\\nas\share\docs", pin.Path)
        Assert.AreEqual("\\nas\share\docs", pin.DisplayPath, "表示用の表記がなければ照合用の表記")
        Assert.IsFalse(pin.HasDisplayPath)
        Assert.AreEqual("資料", pin.Alias)
        Dim usage As New UsageStore(database)
        CollectionAssert.AreEquivalent({"\\nas\share\a.md", "D:\hidden"}, usage.GetAll().Select(Function(entry) entry.DisplayPath).ToArray())
        Assert.AreEqual("D:\hidden", usage.GetHidden().Single().Path, "外した印も残す")
        Dim recent As New RecentStore(database)
        Assert.AreEqual("\\nas\share\a.md", recent.GetLatest(10).Single().DisplayPath)

        ' 移行した後は表示用の表記を書ける
        usage.RecordUse("\\nas\share\a.md", False, "J:\a.md")
        recent.RecordUse("\\nas\share\a.md", False, "J:\a.md")
        Assert.IsTrue(pins.SetDisplayPathIfMissing("\\nas\share\docs", "J:\docs"))
        Assert.AreEqual("J:\a.md", usage.GetAll().Single(Function(entry) entry.PathKey = AppDatabase.PathKey("\\nas\share\a.md")).DisplayPath)
        Assert.AreEqual(3, usage.GetAll().Single(Function(entry) entry.PathKey = AppDatabase.PathKey("\\nas\share\a.md")).UseCount)
        Assert.AreEqual("J:\a.md", recent.GetLatest(10).Single().DisplayPath)
        Assert.AreEqual("J:\docs", pins.FindPin("\\nas\share\docs").DisplayPath)
        Assert.AreEqual(AppDatabaseOpenStatus.Opened, New AppDatabase(path).InitializeOrRecover().Status, "版 4 のファイルは、そのまま開ける")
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
