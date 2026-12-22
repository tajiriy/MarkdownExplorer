Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>ピン 1 つ（02 §4.2）。</summary>
    Public NotInheritable Class Pin

        Friend Sub New(id As Long, groupId As Long, path As String, [alias] As String, isFolder As Boolean, createdAt As DateTime, Optional displayPath As String = Nothing)
            Me.Id = id
            Me.GroupId = groupId
            Me.Path = path
            PathKey = AppDatabase.PathKey(path)
            Me.DisplayPath = If(AppDatabase.StoredDisplayPath(path, displayPath), path)
            Me.Alias = [alias]
            Me.IsFolder = isFolder
            Me.CreatedAt = createdAt
        End Sub

        Public ReadOnly Property Id As Long
        Public ReadOnly Property GroupId As Long
        ''' <summary>
        ''' 照合用の表記（索引のルートの表記。どちらもルートの外なら共有の表記。07 §1 #71・#83）。ピン留め済みかの判定・外す・付け替えの候補・並びのキー・
        ''' 索引の情報・場所の状態に使う（02 §4.2）。
        ''' </summary>
        Public ReadOnly Property Path As String
        ''' <summary>
        ''' 表示用の表記（ピン留めしたときの表記。07 §1 #315）。出す文字・ヒント・移る先・パスのコピー・ドラッグに使う（02 §4.2）。照合用と同じ表記なら
        ''' <see cref="Path"/> と同じ。
        ''' </summary>
        Public ReadOnly Property DisplayPath As String
        ''' <summary>表示用の表記が照合用の表記と違う（<see cref="DisplayPath"/> を別に覚えている）。</summary>
        Public ReadOnly Property HasDisplayPath As Boolean
            Get
                Return Not String.Equals(DisplayPath, Path, StringComparison.Ordinal)
            End Get
        End Property
        ''' <summary>パスの照合用のキー（<see cref="AppDatabase.PathKey"/>）。</summary>
        Public ReadOnly Property PathKey As String
        ''' <summary>別名（なければ Nothing。02 §4.2。検索の対象にもなる）。</summary>
        Public ReadOnly Property [Alias] As String
        Public ReadOnly Property IsFolder As Boolean
        ''' <summary>ピン留めした日時（UTC）。</summary>
        Public ReadOnly Property CreatedAt As DateTime

        Public Overrides Function ToString() As String
            Return If([Alias], DisplayPath)
        End Function

    End Class

    ''' <summary>そのパスは、もうほかのピンになっている（同じ場所は 1 つだけピン留めできる。02 §4.2。ピンの付け替え。M1-95）。</summary>
    Public NotInheritable Class PinAlreadyExistsException
        Inherits InvalidOperationException

        Public Sub New(path As String)
            MyBase.New("そのパスは、もうピン留めしています: " & path)
            Me.Path = path
        End Sub

        ''' <summary>もうピンになっているパス。</summary>
        Public ReadOnly Property Path As String

    End Class

    ''' <summary>ピンのグループ（02 §4.2）と、その中のピン（並べた順）。</summary>
    Public NotInheritable Class PinGroup

        Friend Sub New(id As Long, name As String, collapsed As Boolean, pins As IReadOnlyList(Of Pin))
            Me.Id = id
            Me.Name = name
            Me.Collapsed = collapsed
            Me.Pins = pins
        End Sub

        Public ReadOnly Property Id As Long
        Public ReadOnly Property Name As String
        ''' <summary>サイドバーで折りたたんでいる。</summary>
        Public ReadOnly Property Collapsed As Boolean
        Public ReadOnly Property Pins As IReadOnlyList(Of Pin)

        Public Overrides Function ToString() As String
            Return Name
        End Function

    End Class

    ''' <summary>
    ''' ピンとグループ（02 §4.2、04 §11、M1-76）: グループの作成・名前の変更・削除・並べ替え・折りたたみ、ピンの追加・削除・移動・並べ替え・別名。
    '''
    ''' - 同じパス（大文字小文字だけが違うものも）は 1 つだけピン留めする（もう一度ピン留めしても、今のピンを返すだけ）。
    ''' - グループを指定せずにピン留めすると「未分類」に入れる（なければ作る）。「未分類」はアプリが使う名前なので、ほかのグループには付けない
    '''   （作る・名前を変える・インポートで拒む。02 §4.2、M1-98b・M3-46）。
    ''' - グループを消すときは、ピンを「未分類」へ移すか、一緒に消すかを呼び出し側が選ぶ（07 §1 #58。「未分類」自体を、ピンを残したまま消すことはできない）。
    ''' - 並びは、グループ・ピンとも 0 からの連番（並べ替えのたびに振り直す）。
    ''' - パスは照合用の表記（呼び出し側で索引のルートの表記にそろえる）で照らし合わせ、それとは別に表示用の表記（ピン留めしたときの表記）を覚える
    '''   （02 §4.2、07 §1 #315）。同じ場所を別の表記でもう一度ピン留めしても、最初の表記のまま。表示用の表記のないピンは、その場所をほかの表記で
    '''   使ったときに <see cref="SetDisplayPathIfMissing"/> で覚える。付け替えると表示用の表記を消す。
    ''' - ファイルの I/O なので、UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class PinStore

        ''' <summary>グループを指定せずにピン留めしたときに入れるグループの名前（02 §4.2）。</summary>
        Public Const UncategorizedName As String = "未分類"

        Private ReadOnly _database As AppDatabase
        Private ReadOnly _clock As Func(Of DateTime)

        ''' <summary>
        ''' ピン・グループが変わった（書き込みをコミットした後に、書いたスレッドで起きる）。自動バックアップ（04 §11、M1-77）に使う。
        ''' 何も変わらなかった操作（ない番号を指定した、ピン留め済みのパスをもう一度ピン留めした）では起きない。
        ''' </summary>
        Public Event Changed As EventHandler

        Private Sub OnChanged()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        ''' <param name="clock">今の日時（ピン留めした日時。テストで差し替える。既定は <see cref="DateTime.UtcNow"/>）。</param>
        Public Sub New(database As AppDatabase, Optional clock As Func(Of DateTime) = Nothing)
            If database Is Nothing Then Throw New ArgumentNullException(NameOf(database))
            _database = database
            _clock = If(clock, Function() DateTime.UtcNow)
        End Sub

        ''' <summary>すべてのグループと、その中のピンを、並べた順に返す。</summary>
        Public Function GetGroups() As List(Of PinGroup)
            Using connection As SqliteConnection = _database.OpenConnection()
                Return ReadGroups(connection, Nothing)
            End Using
        End Function

        Private Shared Function ReadGroups(connection As SqliteConnection, transaction As SqliteTransaction) As List(Of PinGroup)
            Dim pins As New Dictionary(Of Long, List(Of Pin))()
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT " & PinColumns & " FROM pin ORDER BY group_id, sort_order, id;"
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        Dim pin As Pin = ReadPin(reader)
                        Dim list As List(Of Pin) = Nothing
                        If Not pins.TryGetValue(pin.GroupId, list) Then
                            list = New List(Of Pin)()
                            pins.Add(pin.GroupId, list)
                        End If
                        list.Add(pin)
                    End While
                End Using
            End Using
            Dim groups As New List(Of PinGroup)()
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT id, name, collapsed FROM pin_group ORDER BY sort_order, id;"
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        Dim id As Long = reader.GetInt64(0)
                        Dim list As List(Of Pin) = Nothing
                        If Not pins.TryGetValue(id, list) Then list = New List(Of Pin)()
                        groups.Add(New PinGroup(id, reader.GetString(1), reader.GetInt64(2) <> 0, list))
                    End While
                End Using
            End Using
            Return groups
        End Function

        ''' <summary>すべてのピン（グループの順、グループの中の順）。</summary>
        Public Function GetPins() As List(Of Pin)
            Return GetGroups().SelectMany(Function(group) group.Pins).ToList()
        End Function

        ''' <summary>パスのピン（大文字小文字は区別しない）。なければ Nothing。</summary>
        Public Function FindPin(path As String) As Pin
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Using connection As SqliteConnection = _database.OpenConnection()
                Return FindPin(connection, Nothing, path)
            End Using
        End Function

        Private Shared Function FindPin(connection As SqliteConnection, transaction As SqliteTransaction, path As String) As Pin
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT " & PinColumns & " FROM pin WHERE path_key = $key;"
                command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
                Using reader As SqliteDataReader = command.ExecuteReader()
                    If reader.Read() Then Return ReadPin(reader)
                End Using
            End Using
            Return Nothing
        End Function

        ''' <summary>グループを最後に足し、その番号を返す。</summary>
        ''' <exception cref="ArgumentException">名前が空か、「未分類」（アプリが使う名前。「未分類」は <see cref="EnsureUncategorized"/> で作る）。</exception>
        Public Function AddGroup(name As String) As Long
            Dim trimmed As String = CheckName(name)
            If trimmed = UncategorizedName Then Throw ReservedNameException(NameOf(name))
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim id As Long = InsertGroup(connection, transaction, trimmed)
                transaction.Commit()
                OnChanged()
                Return id
            End Using
        End Function

        ''' <summary>
        ''' 「未分類」のグループ（並びの最初のもの）の番号を返す。なければ最後に作る（確かめると作るを、書き込みのロックを取った 1 つのトランザクションで行う）。
        ''' </summary>
        Public Function EnsureUncategorized() As Long
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim found As Long? = FindUncategorized(connection, transaction, Nothing)
                If found.HasValue Then Return found.Value
                Dim id As Long = InsertGroup(connection, transaction, UncategorizedName)
                transaction.Commit()
                OnChanged()
                Return id
            End Using
        End Function

        ''' <summary>グループの名前を変える。グループがなければ False。</summary>
        ''' <exception cref="ArgumentException">名前が空か、ほかのグループを「未分類」（アプリが使う名前。02 §4.2、M1-98b・M3-46）にしようとした。</exception>
        Public Function RenameGroup(groupId As Long, name As String) As Boolean
            Dim trimmed As String = CheckName(name)
            If trimmed = UncategorizedName Then
                ' 「未分類」を「未分類」にするのは、何も変えない
                Using connection As SqliteConnection = _database.OpenConnection()
                    Dim current As String = GroupName(connection, Nothing, groupId)
                    If current Is Nothing Then Return False
                    If current <> UncategorizedName Then Throw ReservedNameException(NameOf(name))
                    Return True
                End Using
            End If
            Return ExecuteUpdate("UPDATE pin_group SET name = $value WHERE id = $id;", groupId, trimmed)
        End Function

        Private Shared Function ReservedNameException(paramName As String) As ArgumentException
            Return New ArgumentException("「" & UncategorizedName & "」はアプリが使う名前なので、グループの名前にできません。", paramName)
        End Function

        ''' <summary>グループを折りたたむ・開く（サイドバーの表示。02 §4.2）。グループがなければ False。</summary>
        Public Function SetGroupCollapsed(groupId As Long, collapsed As Boolean) As Boolean
            Return ExecuteUpdate("UPDATE pin_group SET collapsed = $value WHERE id = $id;", groupId, If(collapsed, 1, 0))
        End Function

        ''' <summary>グループを index 番目（0 から。範囲の外なら端）へ動かす。</summary>
        ''' <exception cref="ArgumentException">グループがない。</exception>
        Public Sub MoveGroup(groupId As Long, index As Integer)
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim order As List(Of Long) = ReadIds(connection, transaction, "SELECT id FROM pin_group ORDER BY sort_order, id;", Nothing)
                If Not order.Remove(groupId) Then Throw New ArgumentException("グループがありません: " & groupId.ToString(Globalization.CultureInfo.InvariantCulture), NameOf(groupId))
                order.Insert(Math.Max(0, Math.Min(index, order.Count)), groupId)
                Renumber(connection, transaction, "pin_group", order)
                transaction.Commit()
                OnChanged()
            End Using
        End Sub

        ''' <summary>
        ''' グループを消す。deletePins が True ならピンも一緒に消し、False ならピンを「未分類」の最後へ移す（なければ作る）。グループがなければ False。
        ''' </summary>
        ''' <exception cref="InvalidOperationException">ピンのある「未分類」を、ピンを残したまま消そうとした。</exception>
        Public Function DeleteGroup(groupId As Long, deletePins As Boolean) As Boolean
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim name As String = GroupName(connection, transaction, groupId)
                If name Is Nothing Then Return False
                Dim pins As List(Of Long) = ReadIds(connection, transaction, "SELECT id FROM pin WHERE group_id = $group ORDER BY sort_order, id;", groupId)
                If pins.Count > 0 Then
                    If deletePins Then
                        ExecuteNonQuery(connection, transaction, "DELETE FROM pin WHERE group_id = $group;", groupId)
                    Else
                        ' 移す先の「未分類」（消すグループ自身は除く）。消すのが「未分類」で、ほかに「未分類」がなければ、移す先がない
                        Dim found As Long? = FindUncategorized(connection, transaction, groupId)
                        If Not found.HasValue AndAlso name = UncategorizedName Then
                            Throw New InvalidOperationException("「未分類」のグループは、ピンを残したままでは消せません。")
                        End If
                        Dim target As Long = If(found.HasValue, found.Value, InsertGroup(connection, transaction, UncategorizedName))
                        Dim order As List(Of Long) = ReadIds(connection, transaction, "SELECT id FROM pin WHERE group_id = $group ORDER BY sort_order, id;", target)
                        order.AddRange(pins)
                        ExecuteNonQuery(connection, transaction, "UPDATE pin SET group_id = $group WHERE group_id = " & groupId.ToString(Globalization.CultureInfo.InvariantCulture) & ";", target)
                        Renumber(connection, transaction, "pin", order)
                    End If
                End If
                ExecuteNonQuery(connection, transaction, "DELETE FROM pin_group WHERE id = $group;", groupId)
                Renumber(connection, transaction, "pin_group", ReadIds(connection, transaction, "SELECT id FROM pin_group ORDER BY sort_order, id;", Nothing))
                transaction.Commit()
                OnChanged()
                Return True
            End Using
        End Function

        ''' <summary>
        ''' ピン留めする。groupId が Nothing なら「未分類」の最後へ（なければ作る）、指定すればそのグループの最後へ入れる。同じパスのピンがあれば、
        ''' 何も変えずにそれを返す（表示用の表記も最初のまま。07 §1 #315）。
        ''' </summary>
        ''' <param name="path">照合用の表記（索引のルートの表記にそろえたもの。07 §1 #71）。</param>
        ''' <param name="displayPath">表示用の表記（ピン留めに使った、そろえる前の表記。07 §1 #315）。Nothing か path と同じなら覚えない
        ''' （path を表示に使う）。</param>
        ''' <exception cref="ArgumentException">パスが空、またはグループがない。</exception>
        Public Function AddPin(path As String, isFolder As Boolean, Optional groupId As Long? = Nothing, Optional displayPath As String = Nothing) As Pin
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            ' 確かめる・足す・読み直すを、書き込みのロックを取った 1 つのトランザクションで行う（ほかの接続と競り合っても、1 つにして必ず返す）
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim isNew As Boolean
                Dim added As Pin = InsertPinIfMissing(connection, transaction, path, isFolder, ResolveTargetGroup(connection, transaction, groupId), displayPath, isNew)
                transaction.Commit()
                If isNew Then OnChanged()
                Return added
            End Using
        End Function

        ''' <summary>
        ''' まとめてピン留めする（B-QA-03）。1 つのトランザクションで足し、変更の知らせは 1 回（バックアップの世代も 1 つ）。足す先は groupId（Nothing なら
        ''' 「未分類」。なければ作る）。ピン留め済みの場所は足さない。items は（照合用の表記、フォルダか、表示用の表記）。新しく足した数を返す。
        ''' </summary>
        ''' <exception cref="ArgumentException">パスが空、またはグループがない。</exception>
        Public Function AddPins(items As IEnumerable(Of Tuple(Of String, Boolean, String)), Optional groupId As Long? = Nothing) As Integer
            If items Is Nothing Then Throw New ArgumentNullException(NameOf(items))
            Dim list As List(Of Tuple(Of String, Boolean, String)) = items.ToList()
            If list.Any(Function(item) String.IsNullOrEmpty(item.Item1)) Then Throw New ArgumentException("パスが空です。", NameOf(items))
            If list.Count = 0 Then Return 0
            Dim added As Integer = 0
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim target As Long = ResolveTargetGroup(connection, transaction, groupId)
                For Each item As Tuple(Of String, Boolean, String) In list
                    Dim isNew As Boolean = False
                    InsertPinIfMissing(connection, transaction, item.Item1, item.Item2, target, item.Item3, isNew)
                    If isNew Then added += 1
                Next
                transaction.Commit()
            End Using
            If added > 0 Then OnChanged()
            Return added
        End Function

        ''' <summary>まとめてピンを外す（B-QA-03）。1 つのトランザクションで消し、変更の知らせは 1 回。外した数を返す。</summary>
        Public Function RemovePins(pinIds As IEnumerable(Of Long)) As Integer
            If pinIds Is Nothing Then Throw New ArgumentNullException(NameOf(pinIds))
            Dim removed As Integer = 0
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "DELETE FROM pin WHERE id = $id;"
                    Dim parameter As SqliteParameter = command.Parameters.Add("$id", SqliteType.Integer)
                    For Each id As Long In pinIds.Distinct()
                        parameter.Value = id
                        If command.ExecuteNonQuery() > 0 Then removed += 1
                    Next
                End Using
                transaction.Commit()
            End Using
            If removed > 0 Then OnChanged()
            Return removed
        End Function

        ''' <summary>足す先のグループ（指定がなければ「未分類」。なければ作る。指定のグループがなければ例外）。</summary>
        Private Function ResolveTargetGroup(connection As SqliteConnection, transaction As SqliteTransaction, groupId As Long?) As Long
            If groupId.HasValue Then
                If GroupName(connection, transaction, groupId.Value) Is Nothing Then
                    Throw New ArgumentException("グループがありません: " & groupId.Value.ToString(Globalization.CultureInfo.InvariantCulture), NameOf(groupId))
                End If
                Return groupId.Value
            End If
            Dim found As Long? = FindUncategorized(connection, transaction, Nothing)
            Return If(found.HasValue, found.Value, InsertGroup(connection, transaction, UncategorizedName))
        End Function

        ''' <summary>
        ''' 同じ場所のピンがなければ、グループ target の最後に足す（あればそれを返す。isNew は足したか）。トランザクションの中で呼ぶ。
        ''' </summary>
        Private Function InsertPinIfMissing(connection As SqliteConnection, transaction As SqliteTransaction, path As String, isFolder As Boolean, target As Long,
                                            displayPath As String, ByRef isNew As Boolean) As Pin
            Dim existing As Pin = FindPin(connection, transaction, path)
            If existing IsNot Nothing Then
                isNew = False
                Return existing
            End If
            Dim createdAt As Long = UsageStore.ToUnixMilliseconds(_clock())
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText =
                    "INSERT INTO pin (group_id, path_key, path, display_path, alias, is_folder, sort_order, created_at) " &
                    "VALUES ($group, $key, $path, $display, NULL, $folder, (SELECT coalesce(max(sort_order), -1) + 1 FROM pin WHERE group_id = $group), $created);"
                command.Parameters.AddWithValue("$group", target)
                command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
                command.Parameters.AddWithValue("$path", path)
                command.Parameters.AddWithValue("$display", AppDatabase.NullableValue(AppDatabase.StoredDisplayPath(path, displayPath)))
                command.Parameters.AddWithValue("$folder", If(isFolder, 1, 0))
                command.Parameters.AddWithValue("$created", createdAt)
                command.ExecuteNonQuery()
            End Using
            isNew = True
            Return FindPin(connection, transaction, path)
        End Function

        ''' <summary>
        ''' 表示用の表記のないピン（照合用と同じ表記でピン留めした・版 4 より前のピン）に、表示用の表記を覚えさせる（その場所をほかの表記で使ったとき。
        ''' 02 §4.2、07 §1 #315）。path（照合用の表記。大文字小文字は区別しない）のピンがない、もう表示用の表記がある、displayPath が空かピンの
        ''' 照合用の表記と同じなら、何もせずに False。
        ''' </summary>
        Public Function SetDisplayPathIfMissing(path As String, displayPath As String) As Boolean
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If String.IsNullOrEmpty(displayPath) Then Return False
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "UPDATE pin SET display_path = $display WHERE path_key = $key AND display_path IS NULL AND path <> $display;"
                command.Parameters.AddWithValue("$display", displayPath)
                command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
                Dim updated As Boolean = command.ExecuteNonQuery() > 0
                If updated Then OnChanged()
                Return updated
            End Using
        End Function

        ''' <summary>ピンを外す。なければ False。</summary>
        Public Function RemovePin(pinId As Long) As Boolean
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = "DELETE FROM pin WHERE id = $id;"
                command.Parameters.AddWithValue("$id", pinId)
                Dim removed As Boolean = command.ExecuteNonQuery() > 0
                If removed Then OnChanged()
                Return removed
            End Using
        End Function

        ''' <summary>別名を付ける（空・空白だけなら外す。前後の空白は除く）。ピンがなければ False。</summary>
        Public Function SetAlias(pinId As Long, [alias] As String) As Boolean
            Dim trimmed As String = If([alias], "").Trim()
            Return ExecuteUpdate("UPDATE pin SET alias = $value WHERE id = $id;", pinId, If(trimmed.Length = 0, CObj(DBNull.Value), trimmed))
        End Function

        ''' <summary>ピンを、グループ groupId の index 番目（0 から。範囲の外なら端）へ動かす（同じグループの中での並べ替えも）。</summary>
        ''' <exception cref="ArgumentException">ピンかグループがない。</exception>
        Public Sub MovePin(pinId As Long, groupId As Long, index As Integer)
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                If GroupName(connection, transaction, groupId) Is Nothing Then
                    Throw New ArgumentException("グループがありません: " & groupId.ToString(Globalization.CultureInfo.InvariantCulture), NameOf(groupId))
                End If
                Dim source As Long
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "SELECT group_id FROM pin WHERE id = $id;"
                    command.Parameters.AddWithValue("$id", pinId)
                    Dim value As Object = command.ExecuteScalar()
                    If value Is Nothing Then Throw New ArgumentException("ピンがありません: " & pinId.ToString(Globalization.CultureInfo.InvariantCulture), NameOf(pinId))
                    source = Convert.ToInt64(value, Globalization.CultureInfo.InvariantCulture)
                End Using
                Dim order As List(Of Long) = ReadIds(connection, transaction, "SELECT id FROM pin WHERE group_id = $group ORDER BY sort_order, id;", groupId)
                order.Remove(pinId)
                order.Insert(Math.Max(0, Math.Min(index, order.Count)), pinId)
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "UPDATE pin SET group_id = $group WHERE id = $id;"
                    command.Parameters.AddWithValue("$group", groupId)
                    command.Parameters.AddWithValue("$id", pinId)
                    command.ExecuteNonQuery()
                End Using
                Renumber(connection, transaction, "pin", order)
                If source <> groupId Then
                    Renumber(connection, transaction, "pin", ReadIds(connection, transaction, "SELECT id FROM pin WHERE group_id = $group ORDER BY sort_order, id;", source))
                End If
                transaction.Commit()
                OnChanged()
            End Using
        End Sub

        ''' <summary>
        ''' ピンのパスを付け替える（リンク切れのピンを、索引の同じ名前の項目に付け替える。02 §4.2、M1-95）。表示用の表記は消す（付け替え先〔索引の表記〕で
        ''' 出す。07 §1 #315）。ピンがなければ False。
        ''' </summary>
        ''' <exception cref="PinAlreadyExistsException">付け替える先のパスは、もうほかのピンになっている。</exception>
        Public Function ChangePinPath(pinId As Long, path As String, isFolder As Boolean) As Boolean
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            ' 確かめると付け替えるを、書き込みのロックを取った 1 つのトランザクションで行う
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                Dim other As Pin = FindPin(connection, transaction, path)
                If other IsNot Nothing AndAlso other.Id <> pinId Then Throw New PinAlreadyExistsException(path)
                Dim changed As Boolean
                Using command As SqliteCommand = connection.CreateCommand()
                    command.Transaction = transaction
                    command.CommandText = "UPDATE pin SET path = $path, path_key = $key, display_path = NULL, is_folder = $folder WHERE id = $id;"
                    command.Parameters.AddWithValue("$path", path)
                    command.Parameters.AddWithValue("$key", AppDatabase.PathKey(path))
                    command.Parameters.AddWithValue("$folder", If(isFolder, 1, 0))
                    command.Parameters.AddWithValue("$id", pinId)
                    changed = command.ExecuteNonQuery() > 0
                End Using
                transaction.Commit()
                If changed Then OnChanged()
                Return changed
            End Using
        End Function

        ''' <summary>すべてのグループとピンを、書き出しの形にする（02 §4.2 のエクスポート、自動バックアップ）。</summary>
        Public Function Export() As PinExport
            Return PinExport.FromGroups(GetGroups(), _clock())
        End Function

        ''' <summary>
        ''' 書き出したものを入れる（02 §4.2 のインポート、バックアップからの復元。M1-77・M3-46）。1 つのトランザクションで行い、途中で失敗したら何も変えない。
        ''' replace が True なら、今のグループとピンをすべて消してから入れる。どちらも、足し方は <see cref="PinImportPlan"/> の決まりに従う（同じ名前の
        ''' グループ〔大文字小文字を区別しない〕へ足し、ないグループは最後に作る。ファイルの「未分類」は今の「未分類」へ。もうピン留めしてある場所は飛ばす）。
        ''' パスはそのまま入れるので、表記は呼び出し側でそろえておく（<see cref="PinTransfer.Prepare"/>）。ピンの <c>path</c> は照合用の表記、
        ''' <c>displayPath</c> は表示用の表記として入れる（照合用と同じなら覚えない。07 §1 #315。バックアップからの復元は読み替えずにそのまま入れる）。
        ''' 書き込みのロックを取った後の状態で決めた、実際に足したものを返す。
        ''' </summary>
        ''' <exception cref="ArgumentException">名前のないグループがある。</exception>
        Public Function Import(export As PinExport, replace As Boolean) As PinImportPlan
            If export Is Nothing Then Throw New ArgumentNullException(NameOf(export))
            Dim plan As PinImportPlan
            Using connection As SqliteConnection = _database.OpenConnection(), transaction As SqliteTransaction = connection.BeginTransaction(deferred:=False)
                If replace Then
                    Using command As SqliteCommand = connection.CreateCommand()
                        command.Transaction = transaction
                        command.CommandText = "DELETE FROM pin; DELETE FROM pin_group;"
                        command.ExecuteNonQuery()
                    End Using
                End If
                plan = PinImportPlan.Create(ReadGroups(connection, transaction), export)
                Dim now As DateTime = _clock()
                For Each group As PinImportGroupPlan In plan.Groups
                    Dim groupId As Long
                    If group.ExistingGroupId.HasValue Then
                        groupId = group.ExistingGroupId.Value
                    Else
                        groupId = InsertGroup(connection, transaction, group.Name)
                        Using command As SqliteCommand = connection.CreateCommand()
                            command.Transaction = transaction
                            command.CommandText = "UPDATE pin_group SET collapsed = $collapsed WHERE id = $id;"
                            command.Parameters.AddWithValue("$collapsed", If(group.Collapsed, 1, 0))
                            command.Parameters.AddWithValue("$id", groupId)
                            command.ExecuteNonQuery()
                        End Using
                    End If
                    For Each item As PinExportItem In group.Pins
                        Dim [alias] As String = If(item.Alias, "").Trim()
                        ' ピン留めした日時がない（手で書いたファイルなど）なら、今
                        Dim createdAt As DateTime = If(item.CreatedAt = Nothing, now, item.CreatedAt)
                        Using command As SqliteCommand = connection.CreateCommand()
                            command.Transaction = transaction
                            command.CommandText =
                                "INSERT INTO pin (group_id, path_key, path, display_path, alias, is_folder, sort_order, created_at) " &
                                "VALUES ($group, $key, $path, $display, $alias, $folder, (SELECT coalesce(max(sort_order), -1) + 1 FROM pin WHERE group_id = $group), $created);"
                            command.Parameters.AddWithValue("$group", groupId)
                            command.Parameters.AddWithValue("$key", AppDatabase.PathKey(item.Path))
                            command.Parameters.AddWithValue("$path", item.Path)
                            command.Parameters.AddWithValue("$display", AppDatabase.NullableValue(AppDatabase.StoredDisplayPath(item.Path, item.DisplayPath)))
                            command.Parameters.AddWithValue("$alias", If([alias].Length = 0, CObj(DBNull.Value), [alias]))
                            command.Parameters.AddWithValue("$folder", If(item.IsFolder, 1, 0))
                            command.Parameters.AddWithValue("$created", UsageStore.ToUnixMilliseconds(createdAt))
                            command.ExecuteNonQuery()
                        End Using
                    Next
                Next
                transaction.Commit()
            End Using
            If replace OrElse Not plan.IsEmpty Then OnChanged()
            Return plan
        End Function

        Private Shared Function CheckName(name As String) As String
            Dim trimmed As String = If(name, "").Trim()
            If trimmed.Length = 0 Then Throw New ArgumentException("グループの名前が空です。", NameOf(name))
            Return trimmed
        End Function

        ''' <summary>ピンを読む列（<see cref="ReadPin"/> の順）。</summary>
        Private Const PinColumns As String = "id, group_id, path, alias, is_folder, created_at, display_path"

        Private Shared Function ReadPin(reader As SqliteDataReader) As Pin
            Return New Pin(reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), If(reader.IsDBNull(3), Nothing, reader.GetString(3)),
                           reader.GetInt64(4) <> 0, DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(5)).UtcDateTime,
                           If(reader.IsDBNull(6), Nothing, reader.GetString(6)))
        End Function

        Private Function ExecuteUpdate(sql As String, id As Long, value As Object) As Boolean
            Using connection As SqliteConnection = _database.OpenConnection(), command As SqliteCommand = connection.CreateCommand()
                command.CommandText = sql
                command.Parameters.AddWithValue("$value", value)
                command.Parameters.AddWithValue("$id", id)
                Dim updated As Boolean = command.ExecuteNonQuery() > 0
                If updated Then OnChanged()
                Return updated
            End Using
        End Function

        Private Shared Sub ExecuteNonQuery(connection As SqliteConnection, transaction As SqliteTransaction, sql As String, group As Long)
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = sql
                command.Parameters.AddWithValue("$group", group)
                command.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>sql の 1 列目の番号を、並びの順に読む（group が Nothing でなければ <c>$group</c> に入れる）。</summary>
        Private Shared Function ReadIds(connection As SqliteConnection, transaction As SqliteTransaction, sql As String, group As Long?) As List(Of Long)
            Dim ids As New List(Of Long)()
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = sql
                If group.HasValue Then command.Parameters.AddWithValue("$group", group.Value)
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        ids.Add(reader.GetInt64(0))
                    End While
                End Using
            End Using
            Return ids
        End Function

        ''' <summary>表 table（pin か pin_group）の sort_order を、ids の順に 0 から振り直す。</summary>
        Private Shared Sub Renumber(connection As SqliteConnection, transaction As SqliteTransaction, table As String, ids As List(Of Long))
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "UPDATE " & table & " SET sort_order = $order WHERE id = $id;"
                Dim order As SqliteParameter = command.Parameters.Add("$order", SqliteType.Integer)
                Dim id As SqliteParameter = command.Parameters.Add("$id", SqliteType.Integer)
                For i As Integer = 0 To ids.Count - 1
                    order.Value = i
                    id.Value = ids(i)
                    command.ExecuteNonQuery()
                Next
            End Using
        End Sub

        ''' <summary>グループの名前（なければ Nothing）。</summary>
        Private Shared Function GroupName(connection As SqliteConnection, transaction As SqliteTransaction, groupId As Long) As String
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT name FROM pin_group WHERE id = $id;"
                command.Parameters.AddWithValue("$id", groupId)
                Return TryCast(command.ExecuteScalar(), String)
            End Using
        End Function

        Private Shared Function InsertGroup(connection As SqliteConnection, transaction As SqliteTransaction, name As String) As Long
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "INSERT INTO pin_group (name, sort_order) VALUES ($name, (SELECT coalesce(max(sort_order), -1) + 1 FROM pin_group)); SELECT last_insert_rowid();"
                command.Parameters.AddWithValue("$name", name)
                Return Convert.ToInt64(command.ExecuteScalar(), Globalization.CultureInfo.InvariantCulture)
            End Using
        End Function

        ''' <summary>「未分類」のグループ（名前で探す。並びの最初のもの。excluding のグループは除く）。なければ Nothing。</summary>
        Private Shared Function FindUncategorized(connection As SqliteConnection, transaction As SqliteTransaction, excluding As Long?) As Long?
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT id FROM pin_group WHERE name = $name AND id <> $excluding ORDER BY sort_order, id LIMIT 1;"
                command.Parameters.AddWithValue("$name", UncategorizedName)
                command.Parameters.AddWithValue("$excluding", If(excluding, -1L))
                Dim value As Object = command.ExecuteScalar()
                If value Is Nothing Then Return Nothing
                Return Convert.ToInt64(value, Globalization.CultureInfo.InvariantCulture)
            End Using
        End Function

    End Class

End Namespace
