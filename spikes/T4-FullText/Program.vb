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
        Console.WriteLine("使い方: T4-FullText.exe probe")
        Return 2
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
