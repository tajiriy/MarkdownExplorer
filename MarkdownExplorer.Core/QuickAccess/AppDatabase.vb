Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>
    ''' クイックアクセスのデータベース <c>app.db</c>（04 §11、M1-73）: ピン・グループ（<c>pin_group</c>・<c>pin</c>）、よく使う（<c>usage</c>）、
    ''' 最近使った（<c>recent</c>）。SQLite を WAL モードで使う（読み手と書き手が待ち合わずに済み、書き込みの途中で落ちても壊れにくい）。
    '''
    ''' - スキーマの版は <c>PRAGMA user_version</c> に持つ。<see cref="Initialize"/> が、版が 0（新しいファイル）なら今の版の表を作り、古い版なら
    '''   版ごとの移行（<see cref="Migrations"/>）を順に当てる。この版より新しい版で作られたファイルは、何も書き換えずに例外にする
    '''   （古い版で書き換えて壊さないため）。
    ''' - 接続は使うたびに開いて閉じる（接続のプールは使わない。閉じたらファイルを放すので、壊れたファイルを退避する〔M1-73a〕ときや、
    '''   テストで一時フォルダを消すときに困らない）。外部キーの制約は接続ごとに有効にする。
    ''' - UI スレッドから呼ばない（ファイルの I/O。CLAUDE.md）。
    ''' </summary>
    Public NotInheritable Class AppDatabase

        ''' <summary>この版が使うスキーマの版。</summary>
        Public Const SchemaVersion As Integer = 3

        Private ReadOnly _connectionString As String
        Private ReadOnly _clock As Func(Of DateTime)

        ''' <param name="path">app.db のパス（<see cref="Storage.AppDataPaths.AppDatabaseFile"/>）。</param>
        ''' <param name="clock">壊れたファイルを退避するときの名前の日時（テストで差し替える。既定は今の日時）。</param>
        Public Sub New(path As String, Optional clock As Func(Of DateTime) = Nothing)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            _clock = If(clock, Function() DateTime.Now)
            _connectionString = New SqliteConnectionStringBuilder With {
                .DataSource = path,
                .Mode = SqliteOpenMode.ReadWriteCreate,
                .Pooling = False
            }.ToString()
        End Sub

        ''' <summary>app.db のパス。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>
        ''' 起動時に使う（04 §11、M1-73a）。ファイルがなければ作る。あれば整合性を確かめ（<c>PRAGMA quick_check</c>）、壊れていれば
        ''' <c>app.db.broken-&lt;日時&gt;</c> として退避して（<c>-wal</c>・<c>-shm</c> も同じ名前の後ろに付けて退避する）、空で作り直す。
        ''' 壊れているとみなすのは、整合性の確認で問題が見つかったときと、SQLite が「壊れている」「データベースでない」と返したときだけ。
        ''' 使用中・権限がない・この版より新しい版で作られた、などのときは、ファイルに触らずに例外にする（呼び出し側は、その起動ではクイックアクセスを
        ''' 使わない）。バックアップから復元するかを利用者に確かめるのは、呼び出し側（M1-77a）。
        ''' </summary>
        ''' <exception cref="NotSupportedException">この版より新しい版で作られたファイル。</exception>
        ''' <exception cref="SqliteException">開けない（使用中など。壊れている場合を除く）。</exception>
        ''' <exception cref="IO.IOException">壊れたファイルを退避できない。</exception>
        ''' <exception cref="UnauthorizedAccessException">壊れたファイルを退避する権限がない。</exception>
        Public Function InitializeOrRecover() As AppDatabaseOpenResult
            If Not IO.File.Exists(Path) Then
                ' app.db がないのに -wal・-shm だけが残っている（前の退避が途中で失敗したなど）なら、先に退避する（SQLite は WAL がどの
                ' データベースのものかを確かめないので、古い WAL を新しい app.db に読ませない）
                Dim orphan As String = If(JournalExists(), MoveAside(), Nothing)
                Initialize()
                Return New AppDatabaseOpenResult(AppDatabaseOpenStatus.Created, orphan, Nothing)
            End If
            Dim problem As String = Nothing
            Dim [error] As SqliteException = Nothing
            Try
                problem = QuickCheck()
                If problem Is Nothing Then
                    Initialize()
                    Return New AppDatabaseOpenResult(AppDatabaseOpenStatus.Opened, Nothing, Nothing)
                End If
            Catch ex As SqliteException When IsCorruption(ex)
                problem = ex.Message
                [error] = ex
            End Try
            Dim brokenCopy As String = MoveAside()
            Try
                Initialize()
            Catch ex As Exception When TypeOf ex Is SqliteException OrElse TypeOf ex Is IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 退避した後で作り直せなかった（ディスクが満杯など）。退避した先が分かるようにする
                Throw New AppDatabaseRecoveryException(brokenCopy, ex)
            End Try
            Return New AppDatabaseOpenResult(AppDatabaseOpenStatus.Recovered, brokenCopy, If(CType([error], Exception), New AppDatabaseCorruptException(problem)))
        End Function

        ''' <summary>app.db の -wal か -shm が残っているか。</summary>
        Private Function JournalExists() As Boolean
            Return IO.File.Exists(Path & "-wal") OrElse IO.File.Exists(Path & "-shm")
        End Function

        ''' <summary>整合性を確かめる。問題がなければ Nothing、あれば見つかった問題（<c>PRAGMA quick_check</c> の結果）。</summary>
        Private Function QuickCheck() As String
            Using connection As SqliteConnection = OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "PRAGMA quick_check;"
                Dim lines As New List(Of String)()
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        lines.Add(reader.GetString(0))
                    End While
                End Using
                If lines.Count = 1 AndAlso lines(0) = "ok" Then Return Nothing
                Return If(lines.Count = 0, "quick_check の結果がない", String.Join(" / ", lines))
            End Using
        End Function

        ''' <summary>SQLite が「壊れている」（SQLITE_CORRUPT）か「データベースでない」（SQLITE_NOTADB）と返した。</summary>
        Private Shared Function IsCorruption(ex As SqliteException) As Boolean
            Const SqliteCorrupt As Integer = 11
            Const SqliteNotADatabase As Integer = 26
            Return ex.SqliteErrorCode = SqliteCorrupt OrElse ex.SqliteErrorCode = SqliteNotADatabase
        End Function

        ''' <summary>
        ''' 残っている <c>-wal</c>・<c>-shm</c> と app.db を、<c>app.db.broken-yyyyMMdd-HHmmss</c>（同じ名前があれば末尾に -1、-2 …）とその後ろに
        ''' <c>-wal</c>・<c>-shm</c> を付けた名前に移し、移した先を返す。-wal・-shm を先に、app.db を最後に移す（途中で失敗しても app.db が残り、
        ''' 次の起動で同じ手順をやり直せる。app.db だけが先に消えて、古い WAL が新しい app.db に読まれることがないように）。
        ''' 単一インスタンスで動く前提（同時に 2 つが退避しない）。
        ''' </summary>
        Private Function MoveAside() As String
            Dim basePath As String = Path & ".broken-" & _clock().ToString("yyyyMMdd-HHmmss", Globalization.CultureInfo.InvariantCulture)
            Dim brokenCopy As String = basePath
            Dim suffix As Integer = 1
            While IO.File.Exists(brokenCopy) OrElse IO.Directory.Exists(brokenCopy) OrElse
                  IO.File.Exists(brokenCopy & "-wal") OrElse IO.File.Exists(brokenCopy & "-shm")
                brokenCopy = basePath & "-" & suffix.ToString(Globalization.CultureInfo.InvariantCulture)
                suffix += 1
            End While
            For Each journal As String In {"-wal", "-shm"}
                If IO.File.Exists(Path & journal) Then IO.File.Move(Path & journal, brokenCopy & journal)
            Next
            If IO.File.Exists(Path) Then IO.File.Move(Path, brokenCopy)
            Return brokenCopy
        End Function

        ''' <summary>
        ''' ファイルがなければ作り、WAL モードにして、表を作る（版が 0 のとき）。何度呼んでもよい。フォルダはあること。
        ''' </summary>
        ''' <exception cref="NotSupportedException">この版より新しい版で作られたファイル。</exception>
        ''' <exception cref="SqliteException">開けない、壊れているなど。</exception>
        Public Sub Initialize()
            Using connection As SqliteConnection = OpenConnection()
                ' 版を先に確かめる（新しい版のファイルは、WAL への切り替えも含めて何も書き換えない）
                Dim version As Integer = GetUserVersion(connection)
                If version > SchemaVersion Then
                    Throw New NotSupportedException("app.db は、この版より新しい版（スキーマの版 " & version.ToString(Globalization.CultureInfo.InvariantCulture) &
                                                    "）で作られています: " & Path)
                End If
                Execute(connection, "PRAGMA journal_mode = WAL;")
                If version = SchemaVersion Then Return
                Using transaction As SqliteTransaction = connection.BeginTransaction()
                    If version = 0 Then
                        ' 新しいファイル: 今の版の表を作る
                        For Each statement As String In SchemaStatements
                            Execute(connection, statement, transaction)
                        Next
                    Else
                        ' 古い版: 版ごとの移行を順に当てる
                        For target As Integer = version + 1 To SchemaVersion
                            For Each statement As String In Migrations(target)
                                Execute(connection, statement, transaction)
                            Next
                        Next
                    End If
                    Execute(connection, "PRAGMA user_version = " & SchemaVersion.ToString(Globalization.CultureInfo.InvariantCulture) & ";", transaction)
                    transaction.Commit()
                End Using
            End Using
        End Sub

        ''' <summary>
        ''' 版ごとの移行（キーは移行した後の版）。版 2: 最近使ったに照合用のキーを足し、同じパスを 1 行にする（M1-75。版 1 は開発中にだけ使った形なので、
        ''' 最近使ったの中身は捨てて作り直す）。版 3: ピンに照合用のキーを足し、同じパスは 1 つだけにする（M1-76。版 2 まではピンを書くコードが
        ''' なかったので、作り直す）。
        ''' </summary>
        Private Shared ReadOnly Migrations As New Dictionary(Of Integer, String()) From {
            {2, {"DROP TABLE IF EXISTS recent;", RecentTable, RecentIndex}},
            {3, {"DROP TABLE IF EXISTS pin;", PinTable, PinIndex}}
        }

        ''' <summary>接続を開く（外部キーの制約を有効にして）。呼び出し側で閉じる。</summary>
        Public Function OpenConnection() As SqliteConnection
            Dim connection As New SqliteConnection(_connectionString)
            Try
                connection.Open()
                Execute(connection, "PRAGMA foreign_keys = ON;")
                Return connection
            Catch
                connection.Dispose()
                Throw
            End Try
        End Function

        ''' <summary>
        ''' パスの照合用のキー（よく使うの主キー。07 §1 #53）: 大文字小文字だけが違うパスを同じにする（Windows のパスと同じ。<see cref="String.ToUpperInvariant"/>
        ''' でそろえ、序数で大文字小文字を区別しない比較と同じにする。SQLite の <c>NOCASE</c> は ASCII の英字しかそろえないので使わない）。
        ''' パスの形（区切り、末尾の区切り）は、呼び出し側でそろえてから渡す。
        ''' </summary>
        Public Shared Function PathKey(path As String) As String
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            Return path.ToUpperInvariant()
        End Function

        ''' <summary>スキーマの版（<c>PRAGMA user_version</c>）。</summary>
        Friend Shared Function GetUserVersion(connection As SqliteConnection) As Integer
            Using command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "PRAGMA user_version;"
                Return Convert.ToInt32(command.ExecuteScalar(), Globalization.CultureInfo.InvariantCulture)
            End Using
        End Function

        Private Shared Sub Execute(connection As SqliteConnection, sql As String, Optional transaction As SqliteTransaction = Nothing)
            Using command As SqliteCommand = connection.CreateCommand()
                command.CommandText = sql
                command.Transaction = transaction
                command.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>ピンの表（版 3。同じパスは 1 つだけピン留めする）。</summary>
        Private Const PinTable As String =
            "CREATE TABLE IF NOT EXISTS pin (
                id          INTEGER PRIMARY KEY,
                group_id    INTEGER NOT NULL REFERENCES pin_group(id),
                path_key    TEXT    NOT NULL UNIQUE,
                path        TEXT    NOT NULL,
                alias       TEXT,
                is_folder   INTEGER NOT NULL,
                sort_order  INTEGER NOT NULL,
                created_at  INTEGER NOT NULL
            );"

        Private Const PinIndex As String = "CREATE INDEX IF NOT EXISTS pin_group_id ON pin(group_id);"

        ''' <summary>最近使ったの表（版 2）。</summary>
        Private Const RecentTable As String =
            "CREATE TABLE IF NOT EXISTS recent (
                id         INTEGER PRIMARY KEY,
                path_key   TEXT    NOT NULL UNIQUE,
                path       TEXT    NOT NULL,
                is_folder  INTEGER NOT NULL,
                used_at    INTEGER NOT NULL
            );"

        Private Const RecentIndex As String = "CREATE INDEX IF NOT EXISTS recent_used_at ON recent(used_at);"

        ''' <summary>
        ''' 今の版の表（新しいファイルに作る。04 §11、07 §1 #53・#57）。時刻は UTC の Unix 時間（ミリ秒）。よく使う・最近使ったは、パスの照合用のキー
        ''' （<see cref="PathKey"/>）で 1 つのパスを 1 行にし、表示用のパス（元の表記）を別に持つ。
        ''' ピンのあるグループは消せない（グループを消すときにピンをどうするかは、呼び出し側で決めてから消す。M1-76）。
        ''' </summary>
        Private Shared ReadOnly SchemaStatements As String() = {
            "CREATE TABLE IF NOT EXISTS pin_group (
                id          INTEGER PRIMARY KEY,
                name        TEXT    NOT NULL,
                sort_order  INTEGER NOT NULL,
                collapsed   INTEGER NOT NULL DEFAULT 0
            );",
            PinTable,
            PinIndex,
            "CREATE TABLE IF NOT EXISTS usage (
                path_key      TEXT    PRIMARY KEY,
                path          TEXT    NOT NULL,
                is_folder     INTEGER NOT NULL,
                score         REAL    NOT NULL,
                use_count     INTEGER NOT NULL,
                last_used_at  INTEGER NOT NULL,
                hidden        INTEGER NOT NULL DEFAULT 0
            );",
            RecentTable,
            RecentIndex
        }

    End Class

End Namespace
