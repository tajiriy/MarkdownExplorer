Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>本文索引のデータベースを開いた結果（<see cref="FullTextDatabase.OpenOrRecreate"/>）。</summary>
    Public Enum FullTextOpenStatus
        ''' <summary>なかったので作った。</summary>
        Created
        ''' <summary>あったものを開いた。</summary>
        Opened
        ''' <summary>使えなかった（壊れている・版が違う）ので、消して作り直した。</summary>
        Recreated
    End Enum

    ''' <summary>本文索引のデータベースを開いた結果と、作り直したときの理由。</summary>
    Public NotInheritable Class FullTextOpenResult

        Public Sub New(status As FullTextOpenStatus, reason As String)
            Me.Status = status
            Me.Reason = reason
        End Sub

        Public ReadOnly Property Status As FullTextOpenStatus

        ''' <summary>作り直した理由（記録に書く。作り直していなければ Nothing）。</summary>
        Public ReadOnly Property Reason As String

    End Class

    ''' <summary>
    ''' 本文索引のデータベース <c>fulltext.db</c>（02 §3.9、04 §6・§11。M3-01）: 取り込んだ文書（<c>md_doc</c>）と、全文索引（<c>md_fts</c>。FTS5 の
    ''' trigram）。ピンや履歴（<c>app.db</c>）とは別のファイルにし、消して作り直せるようにする（中身は名前索引とファイルから作り直せるキャッシュ）。
    '''
    ''' - SQLite を WAL モードで使う（取り込みの書き込みと検索の読み取りが待ち合わずに済む）。スキーマの版は <c>PRAGMA user_version</c> に持つ。
    ''' - 起動時（<see cref="OpenOrRecreate"/>）に、壊れている・版が違う（古い版も新しい版も）・表がそろっていないときは、移行せずに消して作り直す
    '''   （キャッシュなので。作り直した後は、名前索引との突き合わせ〔M3-03a〕で取り込み直す）。
    ''' - 書く接続は使うたびに開いて閉じる（接続のプールは使わない。閉じたらファイルを放すので、作り直す〔M3-11〕ときに消せる）。検索で読む接続
    '''   （<see cref="OpenReadConnection"/>）だけはプールして使い回し、作り直す前に <see cref="ReleaseReadConnections"/> で手放す。
    ''' - UI スレッドから呼ばない（ファイルの I/O。CLAUDE.md）。
    ''' </summary>
    Public NotInheritable Class FullTextDatabase

        ''' <summary>この版が使うスキーマの版。</summary>
        Public Const SchemaVersion As Integer = 1

        Private ReadOnly _connectionString As String

        ''' <summary>検索で読むための接続の文字列（プールして使い回す。<see cref="OpenReadConnection"/>）。</summary>
        Private ReadOnly _readConnectionString As String

        ''' <summary>
        ''' 検索で読む接続のメモリマップの大きさ（バイト）。本文を全件の照合で読むとき（1〜2 文字の語の <c>LIKE</c>）、ページの写しをせずに OS のキャッシュを直接読むので、
        ''' 1 万件（本文 80MB）で約 4 倍速くなる（M3-10。接続を使い回すときに効く）。64bit の仮想アドレスを使うだけで、その分のメモリを取るわけではない。
        ''' </summary>
        Public Const ReadMapSize As Long = 512L * 1024 * 1024

        ''' <param name="path">fulltext.db のパス（<see cref="Storage.AppDataPaths.FullTextDatabaseFile"/>）。</param>
        Public Sub New(path As String)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            _connectionString = New SqliteConnectionStringBuilder With {
                .DataSource = path,
                .Mode = SqliteOpenMode.ReadWriteCreate,
                .Pooling = False
            }.ToString()
            _readConnectionString = New SqliteConnectionStringBuilder With {
                .DataSource = path,
                .Mode = SqliteOpenMode.ReadWrite,
                .Pooling = True
            }.ToString()
        End Sub

        ''' <summary>fulltext.db のパス。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>
        ''' 起動時に使う。なければ作る。あれば、整合性（<c>PRAGMA quick_check</c>）・スキーマの版・表を確かめて開き、使えなければ（壊れている、
        ''' 「データベースでない」、版が違う、表がそろっていない）消して作り直す。使用中・権限がないなどで開けない・消せないときは、例外にする
        ''' （呼び出し側は、その起動では本文索引を使わない）。
        ''' </summary>
        ''' <exception cref="SqliteException">開けない（壊れている場合を除く）。</exception>
        ''' <exception cref="IO.IOException">使えないファイルを消せない。</exception>
        ''' <exception cref="UnauthorizedAccessException">使えないファイルを消す権限がない。</exception>
        Public Function OpenOrRecreate() As FullTextOpenResult
            If Not IO.File.Exists(Path) Then
                ' fulltext.db がないのに -wal・-shm だけが残っていれば、先に消す（SQLite は WAL がどのデータベースのものかを確かめないので、古い WAL を
                ' 新しいファイルに読ませない）
                DeleteFiles()
                Initialize()
                Return New FullTextOpenResult(FullTextOpenStatus.Created, Nothing)
            End If
            Dim problem As String
            Try
                problem = FindProblem()
            Catch ex As SqliteException When IsCorruption(ex)
                problem = ex.Message
            End Try
            If problem Is Nothing Then
                Initialize()
                Return New FullTextOpenResult(FullTextOpenStatus.Opened, Nothing)
            End If
            DeleteFiles()
            Initialize()
            Return New FullTextOpenResult(FullTextOpenStatus.Recreated, problem)
        End Function

        ''' <summary>使えない理由（整合性・版・表）。使えれば Nothing。</summary>
        Private Function FindProblem() As String
            Using connection As SqliteConnection = OpenConnection()
                Dim lines As New List(Of String)()
                Using command As SqliteCommand = connection.CreateCommand()
                    command.CommandText = "PRAGMA quick_check;"
                    Using reader As SqliteDataReader = command.ExecuteReader()
                        While reader.Read()
                            lines.Add(reader.GetString(0))
                        End While
                    End Using
                End Using
                If Not (lines.Count = 1 AndAlso lines(0) = "ok") Then Return If(lines.Count = 0, "quick_check の結果がない", String.Join(" / ", lines))
                Dim version As Integer = GetUserVersion(connection)
                ' 版が 0 で表がない（作りかけ・空のファイル）は、そのまま表を作れば使える
                If version = 0 AndAlso CountTables(connection) = 0 Then Return Nothing
                If version <> SchemaVersion Then
                    Return "スキーマの版が違う（" & version.ToString(Globalization.CultureInfo.InvariantCulture) & "。この版は " &
                           SchemaVersion.ToString(Globalization.CultureInfo.InvariantCulture) & "）"
                End If
                If CountTables(connection) < 2 Then Return "表がそろっていない"
                Return Nothing
            End Using
        End Function

        ''' <summary>このデータベースの表（md_doc・md_fts）のうち、あるものの数。</summary>
        Private Shared Function CountTables(connection As SqliteConnection) As Integer
            Using command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('md_doc', 'md_fts');"
                Return Convert.ToInt32(command.ExecuteScalar(), Globalization.CultureInfo.InvariantCulture)
            End Using
        End Function

        ''' <summary>
        ''' SQLite が「壊れている」（SQLITE_CORRUPT。拡張コードの SQLITE_CORRUPT_VTAB なども、主のコードは同じ）か「データベースでない」（SQLITE_NOTADB）と返した
        ''' （ex か、その内側の例外が。M3-51）。
        ''' </summary>
        Public Shared Function IsCorruption(ex As Exception) As Boolean
            Const SqliteCorrupt As Integer = 11
            Const SqliteNotADatabase As Integer = 26
            Dim current As Exception = ex
            While current IsNot Nothing
                Dim sqlite As SqliteException = TryCast(current, SqliteException)
                If sqlite IsNot Nothing AndAlso (sqlite.SqliteErrorCode = SqliteCorrupt OrElse sqlite.SqliteErrorCode = SqliteNotADatabase) Then Return True
                current = current.InnerException
            End While
            Return False
        End Function

        ''' <summary>
        ''' fulltext.db と、その -wal・-shm を消す（作り直すとき。M3-11 の再構築も使う）。-wal・-shm を先に、fulltext.db を最後に消す（途中で失敗しても、
        ''' 古い WAL が新しいファイルに読まれないように）。接続はすべて閉じておくこと。
        ''' </summary>
        Public Sub DeleteFiles()
            ' 使い回している読む接続がファイルを開いたままにしないよう、先に閉じる
            ReleaseReadConnections()
            For Each journal As String In {"-wal", "-shm"}
                If IO.File.Exists(Path & journal) Then IO.File.Delete(Path & journal)
            Next
            If IO.File.Exists(Path) Then IO.File.Delete(Path)
        End Sub

        ''' <summary>
        ''' ファイルがなければ作り、WAL モードにして、表を作る（版が 0 のとき）。何度呼んでもよい。フォルダはあること。
        ''' </summary>
        ''' <exception cref="NotSupportedException">この版と違う版のファイル（<see cref="OpenOrRecreate"/> は作り直す）。</exception>
        Public Sub Initialize()
            Using connection As SqliteConnection = OpenConnection()
                Dim version As Integer = GetUserVersion(connection)
                If version <> 0 AndAlso version <> SchemaVersion Then
                    Throw New NotSupportedException("fulltext.db のスキーマの版が違います（" & version.ToString(Globalization.CultureInfo.InvariantCulture) & "）: " & Path)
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

        ''' <summary>
        ''' 表を空にして作り直す（<c>DROP</c> して作る。1 行ずつ <c>DELETE</c> しない。大量の文書では、ファイルを消せないときの再構築が、長いトランザクションになるため。
        ''' スキーマの版はそのまま。B-FT-07）。接続を開いている検索は、次の実行で作り直した表を読む。
        ''' </summary>
        Public Sub ResetTables()
            Using connection As SqliteConnection = OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction()
                Execute(connection, "DROP TABLE IF EXISTS md_fts;", transaction)
                Execute(connection, "DROP TABLE IF EXISTS md_doc;", transaction)
                For Each statement As String In SchemaStatements
                    Execute(connection, statement, transaction)
                Next
                transaction.Commit()
            End Using
        End Sub

        ''' <summary>接続を開く。呼び出し側で閉じる。</summary>
        Public Function OpenConnection() As SqliteConnection
            Dim connection As New SqliteConnection(_connectionString)
            Try
                connection.Open()
                ' WAL では NORMAL でもデータベースは壊れない（電源が切れたとき、直前の書き込みが戻るだけ。中身は名前索引とファイルから作り直せる）。
                ' 書き込みのたびのディスクへの書き出しを減らす（B-FT-13）
                Execute(connection, "PRAGMA synchronous = NORMAL;")
                Return connection
            Catch
                connection.Dispose()
                Throw
            End Try
        End Function

        ''' <summary>
        ''' 検索で読むための接続を開く（本文検索・抜粋。M3-10）。閉じると使い回すためにプールへ戻し、メモリマップ（<see cref="ReadMapSize"/>）で読む。書き込みには
        ''' 使わない（書くのは <see cref="OpenConnection"/>）。ファイルを作らないので、<see cref="OpenOrRecreate"/> の後に使う。ファイルを消す・作り直す前、終わるときは
        ''' <see cref="ReleaseReadConnections"/> で手放す（使っている最中の接続は閉じられないので、検索と抜粋の作成を止めてから）。
        ''' </summary>
        Public Function OpenReadConnection() As SqliteConnection
            Dim connection As New SqliteConnection(_readConnectionString)
            Try
                connection.Open()
                Execute(connection, "PRAGMA mmap_size = " & ReadMapSize.ToString(Globalization.CultureInfo.InvariantCulture) & ";")
                Return connection
            Catch
                connection.Dispose()
                Throw
            End Try
        End Function

        ''' <summary>プールに戻した読むための接続を閉じる（ファイルを開いたままにしない）。</summary>
        Public Sub ReleaseReadConnections()
            Using connection As New SqliteConnection(_readConnectionString)
                SqliteConnection.ClearPool(connection)
            End Using
        End Sub

        ''' <summary>
        ''' パスの照合用のキー（<c>md_doc.path_key</c>）: 大文字小文字だけが違うパスを同じにする（Windows のパスと同じ。<see cref="String.ToUpperInvariant"/>。
        ''' app.db の <see cref="QuickAccess.AppDatabase.PathKey"/> と同じ）。<c>\</c> と <c>]</c> は変わらないので、フォルダの配下の範囲もキーで引ける。
        ''' </summary>
        Public Shared Function PathKey(path As String) As String
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            Return path.ToUpperInvariant()
        End Function

        ''' <summary>スキーマの版（<c>PRAGMA user_version</c>）。</summary>
        Private Shared Function GetUserVersion(connection As SqliteConnection) As Integer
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
        ''' 今の版の表（04 §6）。<c>md_doc</c> は取り込んだ文書（<c>path</c> は名前索引の表記。<c>path_key</c> は照合用のキーで、大文字小文字だけが違う
        ''' パスを同じにする〔<see cref="PathKey"/>〕。大きさと更新日時〔FILETIME〕は、取り込み直すかの判定に使う）、<c>md_fts</c> は全文索引（rowid は
        ''' <c>md_doc.id</c>。title はファイル名と最初の見出し、body は NFKC 正規化だけをかけた本文。抜粋を作るので本文を持つ表にする）。
        ''' </summary>
        Private Shared ReadOnly SchemaStatements As String() = {
            "CREATE TABLE IF NOT EXISTS md_doc (
                id          INTEGER PRIMARY KEY,
                path_key    TEXT    NOT NULL UNIQUE,
                path        TEXT    NOT NULL,
                size        INTEGER NOT NULL,
                mtime       INTEGER NOT NULL,
                encoding    TEXT,
                indexed_at  INTEGER NOT NULL
            );",
            "CREATE VIRTUAL TABLE IF NOT EXISTS md_fts USING fts5(title, body, tokenize = 'trigram');"
        }

    End Class

End Namespace
