Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>最近使った（recent）の 1 行。</summary>
    Public NotInheritable Class RecentEntry

        Friend Sub New(path As String, isFolder As Boolean, usedAt As DateTime)
            Me.Path = path
            Me.IsFolder = isFolder
            Me.UsedAt = usedAt
        End Sub

        ''' <summary>パス（最後に使ったときの表記）。</summary>
        Public ReadOnly Property Path As String
        Public ReadOnly Property IsFolder As Boolean
        ''' <summary>最後に使った日時（UTC）。</summary>
        Public ReadOnly Property UsedAt As DateTime

        Public Overrides Function ToString() As String
            Return Path
        End Function

    End Class

    ''' <summary>
    ''' 最近使った（02 §4.4、04 §11、M1-75）。利用した順に並べる。同じパス（大文字小文字だけが違うものも）は 1 行にし、使うたびに先頭へ上げる。
    ''' 表に残すのは新しいものから <see cref="MaxEntries"/> 件まで（表示は最新 20 件。表示の件数は設定で変えられるので、多めに残す）。
    ''' ファイルの I/O なので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class RecentStore

        ''' <summary>表に残す件数の上限。</summary>
        Public Const MaxEntries As Integer = 200

        Private ReadOnly _database As AppDatabase
        Private ReadOnly _clock As Func(Of DateTime)

        ''' <summary>最近使ったが変わった（書き込みをコミットした後に、書いたスレッドで起きる。サイドバーを読み直す合図。M1-96a）。</summary>
        Public Event Changed As EventHandler

        ''' <param name="clock">今の日時（テストで差し替える。既定は <see cref="DateTime.UtcNow"/>）。</param>
        Public Sub New(database As AppDatabase, Optional clock As Func(Of DateTime) = Nothing)
            If database Is Nothing Then Throw New ArgumentNullException(NameOf(database))
            _database = database
            _clock = If(clock, Function() DateTime.UtcNow)
        End Sub

        ''' <summary>
        ''' 利用を記録する（「よく使う」と同じ操作のときに、呼び出し側が呼ぶ。02 §4.3。「この場所の履歴を記録しない」〔02 §4.5〕の判定も呼び出し側）。
        ''' 同じパスがあれば、消してから足し直して先頭へ上げる（表記と日時を新しくし、番号も最も新しくする。同じ日時に記録し直しても先頭に来るように）。
        ''' 時刻が戻っていても、記録した日時は表の中で最も新しい日時より前にしない（先頭に来るように）。
        ''' </summary>
        Public Sub RecordUse(path As String, isFolder As Boolean)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim key As String = AppDatabase.PathKey(path)
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim usedAt As Long = UsageStore.ToUnixMilliseconds(_clock())
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "SELECT max(used_at) FROM recent;"
                    Dim latest As Object = command.ExecuteScalar()
                    If latest IsNot Nothing AndAlso Not TypeOf latest Is DBNull Then usedAt = Math.Max(usedAt, Convert.ToInt64(latest, Globalization.CultureInfo.InvariantCulture))
                End Using
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "DELETE FROM recent WHERE path_key = $key;"
                    command.Parameters.AddWithValue("$key", key)
                    command.ExecuteNonQuery()
                End Using
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "INSERT INTO recent (path_key, path, is_folder, used_at) VALUES ($key, $path, $folder, $usedAt);"
                    command.Parameters.AddWithValue("$key", key)
                    command.Parameters.AddWithValue("$path", path)
                    command.Parameters.AddWithValue("$folder", If(isFolder, 1, 0))
                    command.Parameters.AddWithValue("$usedAt", usedAt)
                    command.ExecuteNonQuery()
                End Using
                ' 古いものを消して、上限の件数に収める
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "DELETE FROM recent WHERE id NOT IN (SELECT id FROM recent ORDER BY used_at DESC, id DESC LIMIT $max);"
                    command.Parameters.AddWithValue("$max", MaxEntries)
                    command.ExecuteNonQuery()
                End Using
                transaction.Commit()
            End Using
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        ''' <summary>新しい順に count 件（02 §4.4。同じ日時なら後に記録したものが先）。</summary>
        Public Function GetLatest(count As Integer) As List(Of RecentEntry)
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            Dim entries As New List(Of RecentEntry)()
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "SELECT path, is_folder, used_at FROM recent ORDER BY used_at DESC, id DESC LIMIT $count;"
                command.Parameters.AddWithValue("$count", count)
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        entries.Add(New RecentEntry(reader.GetString(0), reader.GetInt64(1) <> 0, DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(2)).UtcDateTime))
                    End While
                End Using
            End Using
            Return entries
        End Function

        ''' <summary>1 件を消す（一覧の「履歴から削除」など）。なければ False。</summary>
        Public Function Remove(path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "DELETE FROM recent WHERE path_key = $key;"
                command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
                Dim removed As Boolean = command.ExecuteNonQuery() > 0
                If removed Then RaiseEvent Changed(Me, EventArgs.Empty)
                Return removed
            End Using
        End Function

        ''' <summary>
        ''' 記録しない場所（02 §4.5。M3-37）を足したときに、その場所と配下の行を消す。locations は <see cref="UsageExclusion.Locations"/> の形。
        ''' 消した数を返す。
        ''' </summary>
        Public Function RemoveUnder(locations As IEnumerable(Of String)) As Integer
            If locations Is Nothing Then Throw New ArgumentNullException(NameOf(locations))
            Dim removed As Integer = 0
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                For Each location As String In locations
                    Using command As SqliteCommand = connection.CreateCommand()
                        command.Transaction = transaction
                        command.CommandText = "DELETE FROM recent WHERE " & UsageExclusion.UnderCondition & ";"
                        UsageExclusion.AddUnderParameters(command, location)
                        removed += command.ExecuteNonQuery()
                    End Using
                Next
                transaction.Commit()
            End Using
            If removed > 0 Then RaiseEvent Changed(Me, EventArgs.Empty)
            Return removed
        End Function

        ''' <summary>すべて消す（02 §4.4 の「履歴を消去」）。</summary>
        Public Sub Clear()
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "DELETE FROM recent;"
                command.ExecuteNonQuery()
            End Using
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

    End Class

End Namespace
