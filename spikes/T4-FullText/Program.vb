Imports System.Data.Common
Imports System.IO

''' <summary>
''' T4 のスパイク（本文索引。SQLite FTS5 trigram）のエントリポイント。
''' 使い方:
'''   T4-FullText.exe probe     Microsoft.Data.Sqlite で、SQLite の版、FTS5 trigram の可否、ネイティブ DLL の配置を確かめる（M0-16。
'''                             System.Data.SQLite 2.0.4 との比較の結果は RESULTS.md。採用しなかったので参照から外した）
''' </summary>
Friend Module Program

    Friend Function Main(args As String()) As Integer
        Console.WriteLine("T4-FullText / {0} / CLR {1}", If(Environment.Is64BitProcess, "64bit", "32bit"), Environment.Version)
        If args.Length >= 1 AndAlso args(0) = "probe" Then Return RunProbe()
        If args.Length >= 1 AndAlso args(0) = "ingest" Then Return RunIngest(args)
        If args.Length >= 1 AndAlso args(0) = "search" Then Return RunSearch(args)
        If args.Length >= 1 AndAlso args(0) = "search-short" Then Return RunSearchShort()
        If args.Length >= 1 AndAlso args(0) = "search-kana" Then Return RunSearchKana()
        If args.Length >= 1 AndAlso args(0) = "search-instr" Then Return RunSearchInstr()
        Console.WriteLine("使い方: T4-FullText.exe probe")
        Console.WriteLine("        T4-FullText.exe ingest [件数（既定 10000）] [平均バイト数（既定 8192）] [kana]   一時フォルダの fulltext.db に取り込む")
        Console.WriteLine("        T4-FullText.exe search                                                  3 文字以上の語の検索時間を測る")
        Console.WriteLine("        T4-FullText.exe search-short                                            1〜2 文字の語の検索時間を測る")
        Console.WriteLine("        T4-FullText.exe search-kana                                             かなを展開した検索の時間を測る（M3-06）")
        Console.WriteLine("        T4-FullText.exe search-instr                                            1〜2 文字の語の LIKE と instr を比べる（M3-08）")
        Return 2
    End Function

    ''' <summary>測定用のデータベース。一時フォルダに置く（06 §1。ユーザーのデータに触れない）。</summary>
    Private ReadOnly DatabasePath As String = Path.Combine(Path.GetTempPath(), "mdexplorer-t4", "fulltext.db")

    ''' <summary>合成の Markdown を取り込み、時間とデータベースの大きさを出す（M0-17・M0-19）。</summary>
    Private Function RunIngest(args As String()) As Integer
        Dim inv As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture
        Dim count As Integer = If(args.Length > 1, Integer.Parse(args(1), inv), 10000)
        Dim averageBytes As Integer = If(args.Length > 2, Integer.Parse(args(2), inv), 8192)
        Dim kanaColumn As Boolean = args.Length > 3 AndAlso args(3) = "kana"
        Dim totalBytes As Long = 0
        Dim ms As Long = FullTextBench.Ingest(DatabasePath, count, averageBytes, kanaColumn, totalBytes)
        Dim dbBytes As Long = New FileInfo(DatabasePath).Length
        Console.WriteLine("取り込み: {0:N0} 件、本文の合計 {1:F1} MB（UTF-8）、{2:N0} ms、かなの列 {3}", count, totalBytes / 1048576.0, ms, If(kanaColumn, "あり", "なし"))
        Console.WriteLine("データベース: {0:F1} MB（本文の {1:F1} 倍）  {2}", dbBytes / 1048576.0, dbBytes / CDbl(totalBytes), DatabasePath)
        Return 0
    End Function

    ''' <summary>
    ''' 3 文字以上の語の検索時間を測る（M0-17）。各クエリを 1 回空打ちしてから 5 回測り、最小と中央値を出す。
    ''' 01 §7.1 の「本文検索」のうち、検索の実行と、上位 100 件を抜粋付きで読むところまで（一覧の描画は含まない）。
    ''' </summary>
    Private Function RunSearch(args As String()) As Integer
        If Not File.Exists(DatabasePath) Then
            Console.WriteLine("データベースがありません。先に ingest を実行してください: {0}", DatabasePath)
            Return 2
        End If
        Using connection As New Microsoft.Data.Sqlite.SqliteConnection("Data Source=" & DatabasePath & ";Mode=ReadOnly")
            connection.Open()
            Dim firstQuery As Boolean = True
            For Each query As String In {"""仕様書""", """スケジュール""", """markdown""", """performance""", """仕様書"" ""議事録""", """かきくけ""", """xyzzyq"""}
                Dim total As Integer = 0
                ' 空打ち。接続を開いてから最初の検索（データベースのページがまだ読まれていない）の時間も出す
                Dim warmup As Stopwatch = Stopwatch.StartNew()
                FullTextBench.SearchMatch(connection, query, total)
                If firstQuery Then
                    Console.WriteLine("接続を開いて最初の検索（空打ち）: {0:F1} ms", warmup.Elapsed.TotalMilliseconds)
                    firstQuery = False
                End If
                Dim times As New List(Of Double)()
                Dim rows As Integer = 0
                For i As Integer = 1 To 5
                    Dim watch As Stopwatch = Stopwatch.StartNew()
                    rows = FullTextBench.SearchMatch(connection, query, total)
                    times.Add(watch.Elapsed.TotalMilliseconds)
                Next
                times.Sort()
                Console.WriteLine("MATCH {0,-22} 一致 {1,6:N0} 件（読んだ行 {2}）  最小 {3,7:F1} ms  中央値 {4,7:F1} ms", query, total, rows, times(0), times(2))
            Next
        End Using
        Return 0
    End Function

    ''' <summary>
    ''' 1〜2 文字の語だけの検索と、3 文字以上の語と混ざったときの絞り込みの時間を測る（M0-18）。
    ''' 上位 100 件を読む時間と、一致の総数を数える時間を分けて出す。
    ''' </summary>
    Private Function RunSearchShort() As Integer
        If Not File.Exists(DatabasePath) Then
            Console.WriteLine("データベースがありません。先に ingest を実行してください: {0}", DatabasePath)
            Return 2
        End If
        Dim cases As New List(Of Tuple(Of String(), String)) From {
            Tuple.Create(New String() {"仕様"}, CStr(Nothing)),
            Tuple.Create(New String() {"設計"}, CStr(Nothing)),
            Tuple.Create(New String() {"仕"}, CStr(Nothing)),
            Tuple.Create(New String() {"仕様", "設計"}, CStr(Nothing)),
            Tuple.Create(New String() {"ぬね"}, CStr(Nothing)),
            Tuple.Create(New String() {"仕様"}, """スケジュール"""),
            Tuple.Create(New String() {"仕"}, """performance"""),
            Tuple.Create(New String() {"仕様"}, """かきく""")}
        Using connection As New Microsoft.Data.Sqlite.SqliteConnection("Data Source=" & DatabasePath & ";Mode=ReadOnly")
            connection.Open()
            For Each item As Tuple(Of String(), String) In cases
                Dim total As Integer = 0
                Dim countMs As Double = 0
                FullTextBench.SearchShort(connection, item.Item1, item.Item2, total, countMs)
                Dim readTimes As New List(Of Double)()
                Dim countTimes As New List(Of Double)()
                Dim rows As Integer = 0
                For i As Integer = 1 To 5
                    Dim watch As Stopwatch = Stopwatch.StartNew()
                    rows = FullTextBench.SearchShort(connection, item.Item1, item.Item2, total, countMs)
                    Dim all As Double = watch.Elapsed.TotalMilliseconds
                    countTimes.Add(countMs)
                    readTimes.Add(all - countMs)
                Next
                readTimes.Sort()
                countTimes.Sort()
                Console.WriteLine("LIKE {0,-12} MATCH {1,-16} 一致 {2,6:N0} 件（読んだ行 {3}）  上位 100 件 {4,7:F1} ms  総数 {5,7:F1} ms（中央値）",
                                  String.Join(" ", item.Item1), If(item.Item2, "（なし）"), total, rows, readTimes(2), countTimes(2))
            Next
        End Using
        Return 0
    End Function

    ''' <summary>
    ''' ひらがな／カタカナの同一視（M3-06）で、クエリ側で両方の表記を OR に展開したときの検索の時間を、展開しないときと比べる（07 §1 の 6）。
    ''' 本体と同じ形の SQL で、一致したすべての文書を読む（上位の選び方・抜粋は含まない）。各クエリを 1 回空打ちしてから 5 回測り、中央値を出す。
    ''' </summary>
    Private Function RunSearchKana() As Integer
        If Not File.Exists(DatabasePath) Then
            Console.WriteLine("データベースがありません。先に ingest を実行してください: {0}", DatabasePath)
            Return 2
        End If
        Dim none As String()() = Array.Empty(Of String())()
        ' 名前・展開しない MATCH・展開しない LIKE・展開した MATCH・展開した LIKE
        Dim cases As New List(Of Tuple(Of String, String, String()(), String, String()())) From {
            Tuple.Create("スケジュール", """スケジュール""", none, "(""スケジュール"" OR ""すけじゅーる"")", none),
            Tuple.Create("テスト", """テスト""", none, "(""テスト"" OR ""てすと"")", none),
            Tuple.Create("マニュアル", """マニュアル""", none, "(""マニュアル"" OR ""まにゅある"")", none),
            Tuple.Create("打ち合わせ", """打ち合わせ""", none, "(""打ち合わせ"" OR ""打チ合ワセ"")", none),
            Tuple.Create("かきくけ（無作為）", """かきくけ""", none, "(""かきくけ"" OR ""カキクケ"")", none),
            Tuple.Create("仕様書 スケジュール", """仕様書"" AND ""スケジュール""", none, """仕様書"" AND (""スケジュール"" OR ""すけじゅーる"")", none),
            Tuple.Create("仕様 スケジュール", """スケジュール""", New String()() {New String() {"仕様"}}, "(""スケジュール"" OR ""すけじゅーる"")", New String()() {New String() {"仕様"}}),
            Tuple.Create("メモ", CStr(Nothing), New String()() {New String() {"メモ"}}, CStr(Nothing), New String()() {New String() {"メモ", "めも"}}),
            Tuple.Create("ぬね（一致が少ない）", CStr(Nothing), New String()() {New String() {"ぬね"}}, CStr(Nothing), New String()() {New String() {"ぬね", "ヌネ"}}),
            Tuple.Create("仕様 メモ", CStr(Nothing), New String()() {New String() {"仕様"}, New String() {"メモ"}}, CStr(Nothing), New String()() {New String() {"仕様"}, New String() {"メモ", "めも"}})}
        Using connection As New Microsoft.Data.Sqlite.SqliteConnection("Data Source=" & DatabasePath & ";Mode=ReadOnly")
            connection.Open()
            For Each item As Tuple(Of String, String, String()(), String, String()()) In cases
                Dim plain As Double = Median(Function() FullTextBench.SearchAllHits(connection, item.Item2, item.Item3))
                Dim plainRows As Integer = FullTextBench.SearchAllHits(connection, item.Item2, item.Item3)
                Dim expanded As Double = Median(Function() FullTextBench.SearchAllHits(connection, item.Item4, item.Item5))
                Dim expandedRows As Integer = FullTextBench.SearchAllHits(connection, item.Item4, item.Item5)
                Console.WriteLine("{0,-20} 展開しない {1,6:N0} 件 {2,7:F1} ms   展開する {3,6:N0} 件 {4,7:F1} ms（中央値）",
                                  item.Item1, plainRows, plain, expandedRows, expanded)
            Next
        End Using
        Return 0
    End Function

    ''' <summary>
    ''' 1〜2 文字の語の照合を、LIKE と instr で比べる（M3-08）。英字を含まない語は大文字小文字を気にしなくてよいので、instr（バイトの照合）で同じ結果になる。
    ''' </summary>
    Private Function RunSearchInstr() As Integer
        If Not File.Exists(DatabasePath) Then
            Console.WriteLine("データベースがありません。先に ingest を実行してください: {0}", DatabasePath)
            Return 2
        End If
        Dim cases As New List(Of Tuple(Of String, String, String()())) From {
            Tuple.Create("仕様", CStr(Nothing), New String()() {New String() {"仕様"}}),
            Tuple.Create("ぬね（一致が少ない）", CStr(Nothing), New String()() {New String() {"ぬね", "ヌネ"}}),
            Tuple.Create("仕様 スケジュール", "(""スケジュール"" OR ""すけじゅーる"")", New String()() {New String() {"仕様"}}),
            Tuple.Create("仕様 メモ", CStr(Nothing), New String()() {New String() {"仕様"}, New String() {"メモ", "めも"}})}
        Using connection As New Microsoft.Data.Sqlite.SqliteConnection("Data Source=" & DatabasePath & ";Mode=ReadOnly")
            connection.Open()
            For Each item As Tuple(Of String, String, String()()) In cases
                Dim likeTime As Double = Median(Function() FullTextBench.SearchAllHits(connection, item.Item2, item.Item3))
                Dim likeRows As Integer = FullTextBench.SearchAllHits(connection, item.Item2, item.Item3)
                Dim instrTime As Double = Median(Function() FullTextBench.SearchAllHits(connection, item.Item2, item.Item3, True))
                Dim instrRows As Integer = FullTextBench.SearchAllHits(connection, item.Item2, item.Item3, True)
                Console.WriteLine("{0,-20} LIKE {1,6:N0} 件 {2,7:F1} ms   instr {3,6:N0} 件 {4,7:F1} ms（中央値）", item.Item1, likeRows, likeTime, instrRows, instrTime)
            Next
        End Using
        Return 0
    End Function

    ''' <summary>1 回空打ちしてから 5 回測り、中央値（ms）を返す。</summary>
    Private Function Median(run As Func(Of Integer)) As Double
        run()
        Dim times As New List(Of Double)()
        For i As Integer = 1 To 5
            Dim watch As Stopwatch = Stopwatch.StartNew()
            run()
            times.Add(watch.Elapsed.TotalMilliseconds)
        Next
        times.Sort()
        Return times(2)
    End Function

    ''' <summary>採用したパッケージで確認する。</summary>
    Private Function RunProbe() As Integer
        Probe("Microsoft.Data.Sqlite", Function() New Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"))
        Console.WriteLine()
        Console.WriteLine("出力フォルダのネイティブ DLL:")
        Dim baseDirectory As String = AppDomain.CurrentDomain.BaseDirectory
        For Each file As String In Directory.GetFiles(baseDirectory, "*.dll", SearchOption.AllDirectories)
            Dim name As String = Path.GetFileName(file).ToLowerInvariant()
            If name.Contains("sqlite") OrElse name.Contains("e_sqlite3") OrElse name.Contains("interop") Then
                Console.WriteLine("  {0}（{1:N0} バイト）", file.Substring(baseDirectory.Length), New FileInfo(file).Length)
            End If
        Next
        Return 0
    End Function

    Private Sub Probe(providerName As String, createConnection As Func(Of DbConnection))
        Console.WriteLine()
        Console.WriteLine("=== {0} ===", providerName)
        Try
            Using connection As DbConnection = createConnection()
                connection.Open()
                Console.WriteLine("SQLite の版:       {0}", Scalar(connection, "SELECT sqlite_version()"))
                Console.WriteLine("FTS5 が有効か:     {0}", Scalar(connection, "SELECT sqlite_compileoption_used('ENABLE_FTS5')"))

                Execute(connection, "CREATE VIRTUAL TABLE docs USING fts5(body, tokenize='trigram')")
                For Each body As String In {"仕様書の検索について。名前索引と本文索引を使う。",
                                            "Markdown のプレビューはビューワで表示する。",
                                            "議事録: 仕様の確認、索引の設計。"}
                    Using command As DbCommand = connection.CreateCommand()
                        command.CommandText = "INSERT INTO docs(body) VALUES (@body)"
                        Dim parameter As DbParameter = command.CreateParameter()
                        parameter.ParameterName = "@body"
                        parameter.Value = body
                        command.Parameters.Add(parameter)
                        command.ExecuteNonQuery()
                    End Using
                Next
                Console.WriteLine("trigram で MATCH:  '仕様書' → {0} 件、'markdown' → {1} 件（大文字小文字を区別しない）",
                                  Scalar(connection, "SELECT count(*) FROM docs WHERE docs MATCH '""仕様書""'"),
                                  Scalar(connection, "SELECT count(*) FROM docs WHERE docs MATCH '""markdown""'"))
                Console.WriteLine("2 文字の語は LIKE: '仕様' → {0} 件（trigram の索引は 3 文字以上で働く）",
                                  Scalar(connection, "SELECT count(*) FROM docs WHERE body LIKE '%仕様%'"))
            End Using
        Catch ex As Exception
            Console.WriteLine("失敗: {0}", ex.ToString())
        End Try
    End Sub

    Private Function Scalar(connection As DbConnection, sql As String) As Object
        Using command As DbCommand = connection.CreateCommand()
            command.CommandText = sql
            Return command.ExecuteScalar()
        End Using
    End Function

    Private Sub Execute(connection As DbConnection, sql As String)
        Using command As DbCommand = connection.CreateCommand()
            command.CommandText = sql
            command.ExecuteNonQuery()
        End Using
    End Sub

End Module
