Imports System.IO
Imports System.Text
Imports Microsoft.Data.Sqlite

''' <summary>
''' 本文索引（04 §6 のスキーマ）への取り込みと検索の時間を測る（M0-17〜M0-19）。
''' データベースは一時フォルダに作る（ユーザーのデータに触れない）。
''' </summary>
Friend NotInheritable Class FullTextBench

    Private Sub New()
    End Sub

    ''' <summary>04 §6 のスキーマ。kanaColumn が True なら、かなの同一視用に正規化した本文の列（body_kana）も持つ（M0-19）。</summary>
    Friend Shared Function SchemaSql(kanaColumn As Boolean) As String
        Return "CREATE TABLE md_doc (id INTEGER PRIMARY KEY, path TEXT NOT NULL UNIQUE, size INTEGER NOT NULL, mtime INTEGER NOT NULL, encoding TEXT, indexed_at INTEGER NOT NULL);" &
               "CREATE VIRTUAL TABLE md_fts USING fts5(title, body" & If(kanaColumn, ", body_kana", "") & ", tokenize = 'trigram');"
    End Function

    ''' <summary>
    ''' 合成の Markdown を count 件作って取り込む。500 件ずつ 1 トランザクションにまとめ、WAL モードを使う（04 §6）。
    ''' 本文は NFKC 正規化だけをかける。所要時間（ms）を返す。
    ''' </summary>
    Friend Shared Function Ingest(databasePath As String, count As Integer, averageBytes As Integer, kanaColumn As Boolean, ByRef totalBytes As Long) As Long
        ' 前回の実行が途中で止まったときの WAL・共有メモリのファイルも消す（古い WAL が新しいデータベースに混ざらないように）
        For Each suffix As String In {"", "-wal", "-shm"}
            If File.Exists(databasePath & suffix) Then File.Delete(databasePath & suffix)
        Next
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath))
        Dim generator As New SyntheticMarkdown(20261202)
        Dim watch As Stopwatch = Stopwatch.StartNew()
        totalBytes = 0
        Using connection As New SqliteConnection("Data Source=" & databasePath)
            connection.Open()
            Execute(connection, "PRAGMA journal_mode=WAL;")
            Execute(connection, SchemaSql(kanaColumn))
            Dim number As Integer = 0
            While number < count
                Using transaction As SqliteTransaction = connection.BeginTransaction()
                    Using insertDoc As SqliteCommand = connection.CreateCommand(), insertFts As SqliteCommand = connection.CreateCommand()
                        insertDoc.Transaction = transaction
                        insertDoc.CommandText = "INSERT INTO md_doc(id, path, size, mtime, encoding, indexed_at) VALUES ($id, $path, $size, 0, 'utf-8', 0)"
                        insertFts.Transaction = transaction
                        insertFts.CommandText = "INSERT INTO md_fts(rowid, title, body" & If(kanaColumn, ", body_kana", "") & ") VALUES ($id, $title, $body" & If(kanaColumn, ", $kana", "") & ")"
                        For i As Integer = 1 To Math.Min(500, count - number)
                            number += 1
                            Dim body As String = generator.NextDocument(number, averageBytes).Normalize(NormalizationForm.FormKC)
                            Dim bodyBytes As Integer = Encoding.UTF8.GetByteCount(body)
                            totalBytes += bodyBytes
                            Dim title As String = "doc" & number.ToString(Globalization.CultureInfo.InvariantCulture) & ".md " & FirstHeading(body)
                            insertDoc.Parameters.Clear()
                            insertDoc.Parameters.AddWithValue("$id", number)
                            insertDoc.Parameters.AddWithValue("$path", "C:\docs\doc" & number.ToString(Globalization.CultureInfo.InvariantCulture) & ".md")
                            insertDoc.Parameters.AddWithValue("$size", bodyBytes)
                            insertDoc.ExecuteNonQuery()
                            insertFts.Parameters.Clear()
                            insertFts.Parameters.AddWithValue("$id", number)
                            insertFts.Parameters.AddWithValue("$title", title)
                            insertFts.Parameters.AddWithValue("$body", body)
                            If kanaColumn Then insertFts.Parameters.AddWithValue("$kana", KatakanaToHiragana(body))
                            insertFts.ExecuteNonQuery()
                        Next
                    End Using
                    transaction.Commit()
                End Using
            End While
            ' WAL の内容をデータベースのファイルに書き戻してから、大きさを測れるようにする
            Execute(connection, "PRAGMA wal_checkpoint(TRUNCATE);")
        End Using
        SqliteConnection.ClearAllPools()
        Return watch.ElapsedMilliseconds
    End Function

    ''' <summary>
    ''' 3 文字以上の語の検索（MATCH）。上位 100 件を bm25 の順に、抜粋（snippet）付きで読み終えるまでの時間を測る。一致の総数も返す。
    ''' 対象の列は title と body に絞る（かなの列〔M0-19〕があっても、比べる条件をそろえるため）。
    ''' </summary>
    Friend Shared Function SearchMatch(connection As SqliteConnection, ftsQuery As String, ByRef total As Integer) As Integer
        ftsQuery = "{title body} : (" & ftsQuery & ")"
        Using command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT count(*) FROM md_fts WHERE md_fts MATCH $q"
            command.Parameters.AddWithValue("$q", ftsQuery)
            total = Convert.ToInt32(command.ExecuteScalar(), Globalization.CultureInfo.InvariantCulture)
        End Using
        Using command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT d.path, snippet(md_fts, 1, '[', ']', '…', 12) FROM md_fts JOIN md_doc d ON d.id = md_fts.rowid " &
                                  "WHERE md_fts MATCH $q ORDER BY bm25(md_fts) LIMIT 100"
            command.Parameters.AddWithValue("$q", ftsQuery)
            Return ReadAll(command)
        End Using
    End Function

    ''' <summary>
    ''' 1〜2 文字の語の検索（M0-18。02 §3.9）。trigram の索引が使えないので、本文に LIKE '%語%' をかける（全件の走査）。
    ''' matchQuery を渡したときは、3 文字以上の語の MATCH で候補を絞ってから、残りの語を LIKE で照合する（語が混ざるとき）。
    ''' 上位 100 件（MATCH があれば bm25 の順、なければ取り込みの順）を、語の前後の抜粋付きで読む。一致の総数は countMs に分けて測る。
    ''' </summary>
    Friend Shared Function SearchShort(connection As SqliteConnection, shortTerms As String(), matchQuery As String,
                                       ByRef total As Integer, ByRef countMs As Double) As Integer
        Dim where As New StringBuilder()
        If matchQuery IsNot Nothing Then where.Append("md_fts MATCH $q AND ")
        For i As Integer = 0 To shortTerms.Length - 1
            If i > 0 Then where.Append(" AND ")
            where.Append("md_fts.body LIKE $l").Append(i)
        Next
        Dim countWatch As Stopwatch = Stopwatch.StartNew()
        Using command As SqliteCommand = connection.CreateCommand()
            command.CommandText = "SELECT count(*) FROM md_fts WHERE " & where.ToString()
            AddShortParameters(command, shortTerms, matchQuery)
            total = Convert.ToInt32(command.ExecuteScalar(), Globalization.CultureInfo.InvariantCulture)
        End Using
        countMs = countWatch.Elapsed.TotalMilliseconds
        Using command As SqliteCommand = connection.CreateCommand()
            ' 抜粋: 最初の語が現れる位置の前後（snippet は MATCH でしか使えないため）
            command.CommandText = "SELECT d.path, substr(md_fts.body, max(instr(md_fts.body, $raw0) - 20, 1), 60) FROM md_fts JOIN md_doc d ON d.id = md_fts.rowid WHERE " &
                                  where.ToString() &
                                  If(matchQuery IsNot Nothing, " ORDER BY bm25(md_fts)", "") & " LIMIT 100"
            AddShortParameters(command, shortTerms, matchQuery)
            command.Parameters.AddWithValue("$raw0", shortTerms(0))
            Return ReadAll(command)
        End Using
    End Function

    Private Shared Sub AddShortParameters(command As SqliteCommand, shortTerms As String(), matchQuery As String)
        If matchQuery IsNot Nothing Then command.Parameters.AddWithValue("$q", "{title body} : (" & matchQuery & ")")
        For i As Integer = 0 To shortTerms.Length - 1
            command.Parameters.AddWithValue("$l" & i.ToString(Globalization.CultureInfo.InvariantCulture), "%" & shortTerms(i) & "%")
        Next
    End Sub

    Friend Shared Function ReadAll(command As SqliteCommand) As Integer
        Dim rows As Integer = 0
        Using reader As SqliteDataReader = command.ExecuteReader()
            While reader.Read()
                Dim path As String = reader.GetString(0)
                Dim excerpt As String = reader.GetString(1)
                If path.Length + excerpt.Length > 0 Then rows += 1
            End While
        End Using
        Return rows
    End Function

    Friend Shared Function KatakanaToHiragana(text As String) As String
        Dim chars As Char() = text.ToCharArray()
        For i As Integer = 0 To chars.Length - 1
            If chars(i) >= ChrW(&H30A1) AndAlso chars(i) <= ChrW(&H30F6) Then chars(i) = ChrW(AscW(chars(i)) - &H60)
        Next
        Return New String(chars)
    End Function

    Private Shared Function FirstHeading(body As String) As String
        Dim lineEnd As Integer = body.IndexOf(ControlChars.Lf)
        Dim line As String = If(lineEnd < 0, body, body.Substring(0, lineEnd))
        Return line.TrimStart("#"c, " "c).Trim()
    End Function

    Friend Shared Sub Execute(connection As SqliteConnection, sql As String)
        Using command As SqliteCommand = connection.CreateCommand()
            command.CommandText = sql
            command.ExecuteNonQuery()
        End Using
    End Sub

End Class
