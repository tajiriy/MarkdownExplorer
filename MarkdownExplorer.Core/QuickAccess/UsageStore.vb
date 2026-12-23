Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>「よく使う」に出す項目の種類（02 §4.3 の表示の切り替え）。</summary>
    Public Enum UsageKind
        All
        Folders
        Files
    End Enum

    ''' <summary>よく使う（usage）の 1 行。<see cref="Score"/> は読んだときの「現在のスコア」（減衰させた後）。</summary>
    Public NotInheritable Class UsageEntry

        Friend Sub New(path As String, isFolder As Boolean, score As Double, useCount As Integer, lastUsedAt As DateTime, hidden As Boolean,
                       Optional displayPath As String = Nothing)
            Me.Path = path
            PathKey = AppDatabase.PathKey(path)
            Me.DisplayPath = If(AppDatabase.StoredDisplayPath(path, displayPath), path)
            Me.IsFolder = isFolder
            Me.Score = score
            Me.UseCount = useCount
            Me.LastUsedAt = lastUsedAt
            Me.Hidden = hidden
        End Sub

        ''' <summary>
        ''' 照合用の表記（索引のルートの表記。大文字小文字は最後に使ったときのまま。07 §1 #71・#83）。よく使うから外す・並びのキー・索引の情報・場所の状態に
        ''' 使う（02 §4.2）。
        ''' </summary>
        Public ReadOnly Property Path As String
        ''' <summary>
        ''' 表示用の表記（照合用と違う表記で最後に使ったときの表記。照合用の表記で使っても消さない。07 §1 #315）。出す文字・ヒント・移る先・パスのコピー・
        ''' ドラッグに使う（02 §4.2）。照合用と違う表記で使ったことがなければ <see cref="Path"/> と同じ。
        ''' </summary>
        Public ReadOnly Property DisplayPath As String
        ''' <summary>パスの照合用のキー（<see cref="AppDatabase.PathKey"/>。検索の並びで、パスからスコアを引く辞書のキーに使う）。</summary>
        Public ReadOnly Property PathKey As String
        Public ReadOnly Property IsFolder As Boolean
        ''' <summary>現在のスコア（読んだ時刻まで減衰させたもの）。</summary>
        Public ReadOnly Property Score As Double
        Public ReadOnly Property UseCount As Integer
        ''' <summary>最後に使った日時（UTC）。</summary>
        Public ReadOnly Property LastUsedAt As DateTime
        ''' <summary>「よく使うから外す」とした（02 §4.3）。</summary>
        Public ReadOnly Property Hidden As Boolean

        Public Overrides Function ToString() As String
            Return Path & " " & Score.ToString("0.###", Globalization.CultureInfo.InvariantCulture)
        End Function

    End Class

    ''' <summary>
    ''' よく使う（frecency。02 §4.3、04 §11、M1-74）。利用のたびにスコアを +1 し、時間とともに指数的に減衰させる。
    '''
    ''' - 現在のスコア = score × 0.5 ^ ((現在時刻 − last_used_at) ÷ 半減期)。利用したとき: score ← 現在のスコア + 1、last_used_at ← 現在時刻。
    ''' - 現在のスコアが 0.05 未満になった行は <see cref="Prune"/> で消す（1 回だけ使った項目は、半減期 14 日なら約 2 か月で消える）。ただし
    '''   「よく使うから外す」とした行（hidden）は消さない（印が消えて、1 回使っただけでまた表示されるのを防ぐ）。
    ''' - パスは、大文字小文字だけが違うものを同じ行にする（<see cref="AppDatabase.PathKey"/>）。パスの形は呼び出し側でそろえる。照合用の表記とは別に、
    '''   照合用と違う表記で使ったときの表記を表示用に覚える（07 §1 #315）。
    ''' - ファイルの I/O なので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class UsageStore

        ''' <summary>半減期の既定値（02 §4.3）。</summary>
        Public Shared ReadOnly DefaultHalfLife As TimeSpan = TimeSpan.FromDays(Settings.QuickAccessSettings.DefaultHalfLifeDays)

        ''' <summary>これより現在のスコアが小さい行を消す（04 §11）。</summary>
        Public Const PruneThreshold As Double = 0.05

        Private ReadOnly _database As AppDatabase
        ''' <summary>半減期（タイマーの刻み。設定の画面で変えられるので、どのスレッドからも読めるよう Interlocked で読み書きする）。</summary>
        Private _halfLifeTicks As Long
        Private ReadOnly _clock As Func(Of DateTime)

        ''' <summary>
        ''' よく使うが変わった（書き込みをコミットした後に、書いたスレッドで起きる。半減期を変えたときは、変えたスレッドで起きる。検索の並びの辞書〔M1-78〕を
        ''' 作り直す合図）。
        ''' </summary>
        Public Event Changed As EventHandler

        ''' <param name="halfLife">半減期（設定。既定は 14 日）。</param>
        ''' <param name="clock">今の日時（テストで差し替える。既定は <see cref="DateTime.UtcNow"/>）。</param>
        Public Sub New(database As AppDatabase, Optional halfLife As TimeSpan? = Nothing, Optional clock As Func(Of DateTime) = Nothing)
            If database Is Nothing Then Throw New ArgumentNullException(NameOf(database))
            Dim life As TimeSpan = If(halfLife, DefaultHalfLife)
            If life <= TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(halfLife), "半減期は正の長さにします。")
            _database = database
            _halfLifeTicks = life.Ticks
            _clock = If(clock, Function() DateTime.UtcNow)
        End Sub

        ''' <summary>
        ''' 半減期（02 §4.3・§10。M3-36）。変えると、それまでのスコアも新しい半減期で減っていく（記録しているのは最後に使ったときのスコアと日時なので、
        ''' 読むときに新しい半減期で減衰させる）。値が変わったら <see cref="Changed"/> を起こす（検索の並びの写しとサイドバーを作り直す）。
        ''' 短くして現在のスコアが <see cref="PruneThreshold"/> を下回った行は、次に <see cref="Prune"/> を呼んだとき（次の起動）に消える。
        ''' </summary>
        Public Property HalfLife As TimeSpan
            Get
                Return TimeSpan.FromTicks(Threading.Interlocked.Read(_halfLifeTicks))
            End Get
            Set(value As TimeSpan)
                If value <= TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(value), "半減期は正の長さにします。")
                If Threading.Interlocked.Exchange(_halfLifeTicks, value.Ticks) = value.Ticks Then Return
                RaiseEvent Changed(Me, EventArgs.Empty)
            End Set
        End Property

        ''' <summary>今よりこれだけ先の日時は、時計が進んでいた間の記録とみなす（ミリ秒。1 日）。</summary>
        Friend Const FutureToleranceMilliseconds As Long = 24L * 60 * 60 * 1000

        ''' <summary>消す行がこの数以上あるときだけ、「大半を消すなら消さない」の確かめをする。</summary>
        Friend Const PruneSafetyMinimumRows As Integer = 10

        ''' <summary>直前の <see cref="Prune"/> が、消す行が大半になるので何も消さなかった。</summary>
        Public Property PrunedBySafety As Boolean

        ''' <summary>score を、lastUsedAt から now まで（どちらも Unix 時間のミリ秒）減衰させる。時刻が戻っていたら（now が前）減衰させない。</summary>
        Public Shared Function Decay(score As Double, lastUsedAt As Long, now As Long, halfLife As TimeSpan) As Double
            Dim elapsed As Long = Math.Max(0L, now - lastUsedAt)
            Return score * Math.Pow(0.5, elapsed / halfLife.TotalMilliseconds)
        End Function

        ''' <summary>UTC の日時を Unix 時間のミリ秒に（種類が Local なら UTC に直す。Unspecified は UTC とみなす）。</summary>
        Friend Shared Function ToUnixMilliseconds(value As DateTime) As Long
            Dim utc As DateTime = If(value.Kind = DateTimeKind.Local, value.ToUniversalTime(), DateTime.SpecifyKind(value, DateTimeKind.Utc))
            Return New DateTimeOffset(utc).ToUnixTimeMilliseconds()
        End Function

        Private Function Now() As Long
            Return ToUnixMilliseconds(_clock())
        End Function

        ''' <summary>
        ''' 利用を記録する（02 §4.3 の「利用として数える操作」のとき、呼び出し側が呼ぶ）。スコアを減衰させてから +1 し、使った日時と回数を更新する。
        ''' 照合用のパスは今回の表記にする（大文字小文字）。「よく使うから外す」の印はそのまま（スコアは検索の並びにも使うので、外していても数える）。
        ''' 表示用の表記（07 §1 #315）は、displayPath が path と違えばそれにし、同じか Nothing（照合用の表記で使った）なら今の表示用の表記を残す。
        ''' </summary>
        ''' <param name="path">照合用の表記（索引のルートの表記にそろえたもの。07 §1 #71）。</param>
        ''' <param name="displayPath">使った表記（そろえる前の表記）。</param>
        Public Sub RecordUse(path As String, isFolder As Boolean, Optional displayPath As String = Nothing)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim key As String = AppDatabase.PathKey(path)
            Dim nowMilliseconds As Long = Now()
            Dim life As TimeSpan = HalfLife
            ' BeginTransaction の既定は BEGIN IMMEDIATE（書き込みのロックを先に取る）なので、読んでから書く間にほかの接続が書くことはない
            ' （ほかの接続が書いている間は、接続の既定の待ち時間まで待つ）
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim score As Double = 0
                Dim useCount As Integer = 0
                Dim lastUsedAt As Long = nowMilliseconds
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "SELECT score, last_used_at, use_count FROM usage WHERE path_key = $key;"
                    command.Parameters.AddWithValue("$key", key)
                    Using reader As SqliteDataReader = command.ExecuteReader()
                        If reader.Read() Then
                            score = Decay(reader.GetDouble(0), reader.GetInt64(1), nowMilliseconds, life)
                            useCount = reader.GetInt32(2)
                            ' 時刻が戻っていたら、最後に使った日時は戻さない（時計が直った後に、余分に減衰させないため）。ただし、今より 1 日以上先の日時は
                            ' 時計が進んでいた間の記録なので、今として扱う（いつまでも「いちばん新しい」まま居座らないように。B-QA-02）
                            Dim recorded As Long = reader.GetInt64(1)
                            lastUsedAt = If(recorded > nowMilliseconds + FutureToleranceMilliseconds, nowMilliseconds, Math.Max(recorded, nowMilliseconds))
                        End If
                    End Using
                End Using
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    ' 表示用の表記は、今回のものがなければ今のものを残す（照合用の表記と同じになったら NULL にする）
                    command.CommandText =
                        "INSERT INTO usage (path_key, path, display_path, is_folder, score, use_count, last_used_at) VALUES ($key, $path, $display, $folder, $score, $count, $now) " &
                        "ON CONFLICT(path_key) DO UPDATE SET path = excluded.path, " &
                        "display_path = nullif(coalesce(excluded.display_path, usage.display_path), excluded.path), is_folder = excluded.is_folder, " &
                        "score = excluded.score, use_count = excluded.use_count, last_used_at = excluded.last_used_at;"
                    command.Parameters.AddWithValue("$key", key)
                    command.Parameters.AddWithValue("$path", path)
                    command.Parameters.AddWithValue("$display", AppDatabase.NullableValue(AppDatabase.StoredDisplayPath(path, displayPath)))
                    command.Parameters.AddWithValue("$folder", If(isFolder, 1, 0))
                    command.Parameters.AddWithValue("$score", score + 1)
                    command.Parameters.AddWithValue("$count", useCount + 1)
                    command.Parameters.AddWithValue("$now", lastUsedAt)
                    command.ExecuteNonQuery()
                End Using
                transaction.Commit()
            End Using
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        ''' <summary>
        ''' すべての行（「よく使うから外す」とした行も）を、現在のスコアの高い順に返す（同点は最後に使ったのが新しい順、次にパスの順）。
        ''' 減衰の係数は行ごとに違う（最後に使った日時による）ので、全行を読んで並べる。行は 0.05 未満で消えるので、使い方にもよるが数百から数千行の見込み。
        ''' </summary>
        Public Function GetAll() As List(Of UsageEntry)
            Dim nowMilliseconds As Long = Now()
            Dim life As TimeSpan = HalfLife
            Dim entries As New List(Of UsageEntry)()
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "SELECT path, is_folder, score, use_count, last_used_at, hidden, display_path FROM usage;"
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        Dim lastUsedAt As Long = reader.GetInt64(4)
                        entries.Add(New UsageEntry(reader.GetString(0), reader.GetInt64(1) <> 0, Decay(reader.GetDouble(2), lastUsedAt, nowMilliseconds, life),
                                                   reader.GetInt32(3), DateTimeOffset.FromUnixTimeMilliseconds(lastUsedAt).UtcDateTime, reader.GetInt64(5) <> 0,
                                                   If(reader.IsDBNull(6), Nothing, reader.GetString(6))))
                    End While
                End Using
            End Using
            entries.Sort(Function(x, y)
                             Dim result As Integer = y.Score.CompareTo(x.Score)
                             If result <> 0 Then Return result
                             result = y.LastUsedAt.CompareTo(x.LastUsedAt)
                             If result <> 0 Then Return result
                             Return String.CompareOrdinal(x.PathKey, y.PathKey)
                         End Function)
            Return entries
        End Function

        ''' <summary>
        ''' 「よく使う」に出す上位 count 件（02 §4.3。「よく使うから外す」とした行を除き、kind で絞る）。ピン留め済みのものを除くのは呼び出し側。
        ''' </summary>
        Public Function GetTop(count As Integer, Optional kind As UsageKind = UsageKind.All) As List(Of UsageEntry)
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            Return GetAll().Where(Function(entry) Not entry.Hidden AndAlso
                                      (kind = UsageKind.All OrElse (kind = UsageKind.Folders) = entry.IsFolder)).Take(count).ToList()
        End Function

        ''' <summary>
        ''' 「よく使うから外す」とした行（設定のクイックアクセスのページの一覧。02 §4.5、M3-36）。一覧に出す表示用の表記の順（大文字小文字は区別しない。
        ''' 07 §1 #315）。
        ''' </summary>
        Public Function GetHidden() As List(Of UsageEntry)
            Return GetAll().Where(Function(entry) entry.Hidden).OrderBy(Function(entry) entry.DisplayPath, StringComparer.OrdinalIgnoreCase).ToList()
        End Function

        ''' <summary>
        ''' 「よく使うから外す」の印を付ける・外す（02 §4.3）。path は照合用の表記（<see cref="UsageEntry.Path"/>。大文字小文字は区別しない）。
        ''' 行がなければ False（何もしない）。
        ''' </summary>
        Public Function SetHidden(path As String, hidden As Boolean) As Boolean
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "UPDATE usage SET hidden = $hidden WHERE path_key = $key;"
                command.Parameters.AddWithValue("$hidden", If(hidden, 1, 0))
                command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
                Dim updated As Boolean = command.ExecuteNonQuery() > 0
                If updated Then RaiseEvent Changed(Me, EventArgs.Empty)
                Return updated
            End Using
        End Function

        ''' <summary>
        ''' 現在のスコアが <see cref="PruneThreshold"/> 未満の行を消し、消した数を返す（「よく使うから外す」とした行は残す）。起動時などに呼ぶ。
        ''' 今より 1 日以上先の最後に使った日時（時計が進んでいた間の記録）は、今にそろえる。消す行が大半（10 行以上のとき過半）になるときは、時計が大きく
        ''' 進んでいることと、長く使わなかったことを区別できないので、2 回に分ける: 最初の起動では消さずに「消す予定の印」（今の日時）を付け
        ''' （<see cref="PrunedBySafety"/>）、印から 1 日以上たった起動で、まだ大半が古ければ消す。印が今より先なら（時計が戻った）付け直す。
        ''' 大半でなければ、ふつうに消して印を外す（B-QA-02）。
        ''' </summary>
        Public Function Prune() As Integer
            PrunedBySafety = False
            Dim nowMilliseconds As Long = Now()
            Dim life As TimeSpan = HalfLife
            Dim stale As New List(Of String)()
            Dim total As Integer = 0
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "CREATE TABLE IF NOT EXISTS usage_meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL);" &
                                          "UPDATE usage SET last_used_at = $now WHERE last_used_at > $limit;"
                    command.Parameters.AddWithValue("$now", nowMilliseconds)
                    command.Parameters.AddWithValue("$limit", nowMilliseconds + FutureToleranceMilliseconds)
                    command.ExecuteNonQuery()
                End Using
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "SELECT path_key, score, last_used_at FROM usage WHERE hidden = 0;"
                    Using reader As SqliteDataReader = command.ExecuteReader()
                        While reader.Read()
                            total += 1
                            If Decay(reader.GetDouble(1), reader.GetInt64(2), nowMilliseconds, life) < PruneThreshold Then stale.Add(reader.GetString(0))
                        End While
                    End Using
                End Using
                Dim mark As Long? = ReadPruneMark(connection, transaction)
                If total >= PruneSafetyMinimumRows AndAlso stale.Count * 2 > total Then
                    ' 大半を消す。印がない・印が今より先（時計が戻った）なら印を付け直し、印から 1 日たつまでは消さない
                    If Not mark.HasValue OrElse mark.Value > nowMilliseconds OrElse nowMilliseconds - mark.Value < FutureToleranceMilliseconds Then
                        If Not mark.HasValue OrElse mark.Value > nowMilliseconds Then WritePruneMark(connection, transaction, nowMilliseconds)
                        transaction.Commit()
                        PrunedBySafety = True
                        Return 0
                    End If
                End If
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "DELETE FROM usage WHERE path_key = $key;"
                    Dim parameter As SqliteParameter = command.Parameters.Add("$key", SqliteType.Text)
                    For Each key As String In stale
                        parameter.Value = key
                        command.ExecuteNonQuery()
                    Next
                End Using
                If mark.HasValue Then
                    Using command As SqliteCommand = connection.CreateCommand()
                        command.Transaction = transaction
                        command.CommandText = "DELETE FROM usage_meta WHERE key = 'prune_mark';"
                        command.ExecuteNonQuery()
                    End Using
                End If
                transaction.Commit()
            End Using
            If stale.Count > 0 Then RaiseEvent Changed(Me, EventArgs.Empty)
            Return stale.Count
        End Function

        ''' <summary>「消す予定の印」（Unix 時間のミリ秒）。なければ Nothing。</summary>
        Private Shared Function ReadPruneMark(connection As SqliteConnection, transaction As SqliteTransaction) As Long?
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT value FROM usage_meta WHERE key = 'prune_mark';"
                Dim value As Object = command.ExecuteScalar()
                If value Is Nothing OrElse TypeOf value Is DBNull Then Return Nothing
                Return Convert.ToInt64(value, Globalization.CultureInfo.InvariantCulture)
            End Using
        End Function

        Private Shared Sub WritePruneMark(connection As SqliteConnection, transaction As SqliteTransaction, value As Long)
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "INSERT INTO usage_meta (key, value) VALUES ('prune_mark', $value) ON CONFLICT(key) DO UPDATE SET value = excluded.value;"
                command.Parameters.AddWithValue("$value", value)
                command.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>
        ''' 記録しない場所（02 §4.5。M3-37）を足したときに、その場所と配下の行を消す（「よく使うから外す」とした行も）。locations は
        ''' <see cref="UsageExclusion.Locations"/> の形（ほかの表記も並べたもの）。消した数を返す。
        ''' </summary>
        Public Function RemoveUnder(locations As IEnumerable(Of String)) As Integer
            If locations Is Nothing Then Throw New ArgumentNullException(NameOf(locations))
            Dim removed As Integer = 0
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                For Each location As String In locations
                    Using command As SqliteCommand = connection.CreateCommand()
                        command.Transaction = transaction
                        command.CommandText = "DELETE FROM usage WHERE " & UsageExclusion.UnderCondition & ";"
                        UsageExclusion.AddUnderParameters(command, location)
                        removed += command.ExecuteNonQuery()
                    End Using
                Next
                transaction.Commit()
            End Using
            If removed > 0 Then RaiseEvent Changed(Me, EventArgs.Empty)
            Return removed
        End Function

        ''' <summary>すべての行を消す（履歴の全消去。02 §4.5。「よく使うから外す」の印も消える）。</summary>
        Public Sub Clear()
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "DELETE FROM usage;"
                command.ExecuteNonQuery()
            End Using
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

    End Class

End Namespace
