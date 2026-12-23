Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>取り込み済みの文書（<c>md_doc</c> の 1 行）。</summary>
    Public NotInheritable Class FullTextDocument

        Public Sub New(id As Long, path As String, size As Long, lastWriteTime As Long)
            Me.Id = id
            Me.Path = path
            Me.Size = size
            Me.LastWriteTime = lastWriteTime
        End Sub

        Public ReadOnly Property Id As Long

        ''' <summary>パス（名前索引の表記。04 §6）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>取り込んだときの大きさ（バイト）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>取り込んだときの更新日時（FILETIME。名前索引と同じ）。</summary>
        Public ReadOnly Property LastWriteTime As Long

    End Class

    ''' <summary>
    ''' 取り込み済みの文書の表（<c>md_doc</c>）と全文索引（<c>md_fts</c>）の読み書き（04 §6。M3-02）。パスは名前索引の表記で書き、照合用のキー
    ''' （<see cref="FullTextDatabase.PathKey"/>。大文字小文字をそろえたもの）を BINARY で比べる。フォルダの配下は、キーの範囲（<c>path_key &gt;= P AND
    ''' path_key &lt; P'</c>。P はフォルダのキーの後ろに <c>\</c>、P' はその <c>\</c> を <c>]</c> にしたもの）で引く（UNIQUE の索引が効き、<c>D:\a</c> の配下に
    ''' <c>D:\ab</c> が入らない）。接続とトランザクションは呼び出し側が持つ。
    ''' </summary>
    Public NotInheritable Class FullTextDocuments

        Private Sub New()
        End Sub

        ''' <summary>path の文書（大文字小文字は区別しない。なければ Nothing）。</summary>
        Public Shared Function Find(connection As SqliteConnection, path As String, Optional transaction As SqliteTransaction = Nothing) As FullTextDocument
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT id, path, size, mtime FROM md_doc WHERE path_key = $key;"
                command.Parameters.AddWithValue("$key", FullTextDatabase.PathKey(path))
                Using reader As SqliteDataReader = command.ExecuteReader()
                    If Not reader.Read() Then Return Nothing
                    Return Read(reader)
                End Using
            End Using
        End Function

        ''' <summary>すべての文書（突き合わせ。M3-03a）。</summary>
        Public Shared Function FindAll(connection As SqliteConnection, Optional transaction As SqliteTransaction = Nothing) As List(Of FullTextDocument)
            Dim result As New List(Of FullTextDocument)()
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT id, path, size, mtime FROM md_doc ORDER BY path_key;"
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        result.Add(Read(reader))
                    End While
                End Using
            End Using
            Return result
        End Function

        ''' <summary>folder の配下（フォルダ自身は含めない。深さを問わない）の文書。</summary>
        Public Shared Function FindUnder(connection As SqliteConnection, folder As String, Optional transaction As SqliteTransaction = Nothing) As List(Of FullTextDocument)
            Dim range As Tuple(Of String, String) = RangeOf(FullTextDatabase.PathKey(folder))
            Dim result As New List(Of FullTextDocument)()
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "SELECT id, path, size, mtime FROM md_doc WHERE path_key >= $low AND path_key < $high ORDER BY path_key;"
                command.Parameters.AddWithValue("$low", range.Item1)
                command.Parameters.AddWithValue("$high", range.Item2)
                Using reader As SqliteDataReader = command.ExecuteReader()
                    While reader.Read()
                        result.Add(Read(reader))
                    End While
                End Using
            End Using
            Return result
        End Function

        ''' <summary>
        ''' folder（照合用のキー）の配下を引く範囲（下限を含み、上限を含まない）。下限は folder の後ろに <c>\</c> を付けたもの（ドライブの直下など、もう付いて
        ''' いればそのまま）、上限はその最後の <c>\</c> を、次の文字の <c>]</c> にしたもの。
        ''' </summary>
        Public Shared Function RangeOf(folder As String) As Tuple(Of String, String)
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("フォルダが空です。", NameOf(folder))
            Dim low As String = If(folder.EndsWith("\", StringComparison.Ordinal), folder, folder & "\")
            Return Tuple.Create(low, low.Substring(0, low.Length - 1) & "]")
        End Function

        ''' <summary>文書を消す（全文索引の行も）。</summary>
        Public Shared Sub Delete(connection As SqliteConnection, transaction As SqliteTransaction, ids As IEnumerable(Of Long))
            ' 命令は 1 つを使い回す（1 件ごとに作り直さない。B-FT-07）
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "DELETE FROM md_fts WHERE rowid = $id; DELETE FROM md_doc WHERE id = $id;"
                Dim parameter As SqliteParameter = command.Parameters.Add("$id", SqliteType.Integer)
                For Each id As Long In ids
                    parameter.Value = id
                    command.ExecuteNonQuery()
                Next
            End Using
        End Sub

        ''' <summary>文書のパスを書き換える（フォルダの名前の変更・移動で、ファイルの名前と中身が変わらないとき。全文索引はそのまま）。</summary>
        Public Shared Sub Rename(connection As SqliteConnection, transaction As SqliteTransaction, id As Long, newPath As String)
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "UPDATE md_doc SET path = $path, path_key = $key WHERE id = $id;"
                command.Parameters.AddWithValue("$path", newPath)
                command.Parameters.AddWithValue("$key", FullTextDatabase.PathKey(newPath))
                command.Parameters.AddWithValue("$id", id)
                command.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>
        ''' 文書の行を足す（全文索引の行は足さない。取り込み〔M3-03〕が本文と一緒に足す。テストでも使う）。足した行の番号を返す。
        ''' </summary>
        Public Shared Function Insert(connection As SqliteConnection, transaction As SqliteTransaction, path As String, size As Long, lastWriteTime As Long,
                                      encoding As String, indexedAt As Long) As Long
            Using command As SqliteCommand = connection.CreateCommand()
                command.Transaction = transaction
                command.CommandText = "INSERT INTO md_doc (path_key, path, size, mtime, encoding, indexed_at) VALUES ($key, $path, $size, $mtime, $encoding, $indexed);" &
                                      "SELECT last_insert_rowid();"
                command.Parameters.AddWithValue("$key", FullTextDatabase.PathKey(path))
                command.Parameters.AddWithValue("$path", path)
                command.Parameters.AddWithValue("$size", size)
                command.Parameters.AddWithValue("$mtime", lastWriteTime)
                command.Parameters.AddWithValue("$encoding", If(CObj(encoding), DBNull.Value))
                command.Parameters.AddWithValue("$indexed", indexedAt)
                Return Convert.ToInt64(command.ExecuteScalar(), Globalization.CultureInfo.InvariantCulture)
            End Using
        End Function

        Private Shared Function Read(reader As SqliteDataReader) As FullTextDocument
            Return New FullTextDocument(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetInt64(3))
        End Function

    End Class

End Namespace
