Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>
    ''' クイックアクセスのデータベース <c>app.db</c>（04 §11、M1-73）: ピン・グループ（<c>pin_group</c>・<c>pin</c>）、よく使う（<c>usage</c>）、
    ''' 最近使った（<c>recent</c>）。SQLite を WAL モードで使う（読み手と書き手が待ち合わずに済み、書き込みの途中で落ちても壊れにくい）。
    '''
    ''' - スキーマの版は <c>PRAGMA user_version</c> に持つ。<see cref="Initialize"/> が、版が 0（新しいファイル）なら表を作る（版 1 だけなので、
    '''   移行はまだない。版を上げるときに、版ごとの移行を足す）。この版より新しい版で作られたファイルは、何も書き換えずに例外にする
    '''   （古い版で書き換えて壊さないため）。
    ''' - 接続は使うたびに開いて閉じる（接続のプールは使わない。閉じたらファイルを放すので、壊れたファイルを退避する〔M1-73a〕ときや、
    '''   テストで一時フォルダを消すときに困らない）。外部キーの制約は接続ごとに有効にする。
    ''' - UI スレッドから呼ばない（ファイルの I/O。CLAUDE.md）。
    ''' </summary>
    Public NotInheritable Class AppDatabase

        ''' <summary>この版が使うスキーマの版。</summary>
        Public Const SchemaVersion As Integer = 1

        Private ReadOnly _connectionString As String

        ''' <param name="path">app.db のパス（<see cref="Storage.AppDataPaths.AppDatabaseFile"/>）。</param>
        Public Sub New(path As String)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            _connectionString = New SqliteConnectionStringBuilder With {
                .DataSource = path,
                .Mode = SqliteOpenMode.ReadWriteCreate,
                .Pooling = False
            }.ToString()
        End Sub

        ''' <summary>app.db のパス。</summary>
        Public ReadOnly Property Path As String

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
                    For Each statement As String In SchemaStatements
                        Execute(connection, statement, transaction)
                    Next
                    Execute(connection, "PRAGMA user_version = " & SchemaVersion.ToString(Globalization.CultureInfo.InvariantCulture) & ";", transaction)
                    transaction.Commit()
                End Using
            End Using
        End Sub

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

        ''' <summary>
        ''' 版 1 の表（04 §11、07 §1 #53）。時刻は UTC の Unix 時間（ミリ秒）。よく使うは、パスの照合用のキー（<see cref="PathKey"/>）を主キーにし、
        ''' 表示用のパス（元の表記）を別に持つ。
        ''' ピンのあるグループは消せない（グループを消すときにピンをどうするかは、呼び出し側で決めてから消す。M1-76）。
        ''' </summary>
        Private Shared ReadOnly SchemaStatements As String() = {
            "CREATE TABLE IF NOT EXISTS pin_group (
                id          INTEGER PRIMARY KEY,
                name        TEXT    NOT NULL,
                sort_order  INTEGER NOT NULL,
                collapsed   INTEGER NOT NULL DEFAULT 0
            );",
            "CREATE TABLE IF NOT EXISTS pin (
                id          INTEGER PRIMARY KEY,
                group_id    INTEGER NOT NULL REFERENCES pin_group(id),
                path        TEXT    NOT NULL,
                alias       TEXT,
                is_folder   INTEGER NOT NULL,
                sort_order  INTEGER NOT NULL,
                created_at  INTEGER NOT NULL
            );",
            "CREATE INDEX IF NOT EXISTS pin_group_id ON pin(group_id);",
            "CREATE TABLE IF NOT EXISTS usage (
                path_key      TEXT    PRIMARY KEY,
                path          TEXT    NOT NULL,
                is_folder     INTEGER NOT NULL,
                score         REAL    NOT NULL,
                use_count     INTEGER NOT NULL,
                last_used_at  INTEGER NOT NULL,
                hidden        INTEGER NOT NULL DEFAULT 0
            );",
            "CREATE TABLE IF NOT EXISTS recent (
                id         INTEGER PRIMARY KEY,
                path       TEXT    NOT NULL,
                is_folder  INTEGER NOT NULL,
                used_at    INTEGER NOT NULL
            );",
            "CREATE INDEX IF NOT EXISTS recent_used_at ON recent(used_at);"
        }

    End Class

End Namespace
