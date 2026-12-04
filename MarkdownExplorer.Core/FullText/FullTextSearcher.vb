Imports System.Threading
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>本文検索で一致した文書（<see cref="FullTextSearcher.Search"/>）。</summary>
    Public NotInheritable Class FullTextHit

        Public Sub New(id As Long, path As String, size As Long, lastWriteTime As Long, rank As Double)
            Me.Id = id
            Me.Path = path
            Me.Size = size
            Me.LastWriteTime = lastWriteTime
            Me.Rank = rank
        End Sub

        ''' <summary>文書の番号（<c>md_doc.id</c>。同点の最後の並びにも使う）。</summary>
        Public ReadOnly Property Id As Long
        ''' <summary>パス（名前索引の表記）。</summary>
        Public ReadOnly Property Path As String
        Public ReadOnly Property Size As Long
        ''' <summary>更新日時（FILETIME）。</summary>
        Public ReadOnly Property LastWriteTime As Long
        ''' <summary>関連度（<c>bm25(md_fts, 10.0, 1.0)</c>。小さいほど関連が高い。関連度を求められない検索では 0）。</summary>
        Public ReadOnly Property Rank As Double

    End Class

    ''' <summary>
    ''' 本文検索（02 §3.9、04 §6。M3-04）。3 文字以上の語を FTS5 の <c>MATCH</c> で探し、一致したすべての文書の番号・パス・関連度を返す（並べ替え・上位の
    ''' 選び方・抜粋は M3-07）。区切り文字を含む除外の語は、パスに当てる（照合用のキーに、語を大文字にそろえて含まないもの）。読むだけなので、UI スレッドの
    ''' 外で呼ぶ。
    ''' </summary>
    Public NotInheritable Class FullTextSearcher

        Private Sub New()
        End Sub

        ''' <summary>title（ファイルの名前と最初の見出し）を、本文の何倍に重く見るか（04 §6）。</summary>
        Public Const TitleWeight As Double = 10.0

        ''' <summary>
        ''' query で探す（3 文字以上の語がなければ空。1〜2 文字の語は M3-05）。cancellation で取り消せる（取り消したら OperationCanceledException）。
        ''' 実行中の SQL は <c>sqlite3_interrupt</c> で止める（<c>SqliteCommand.Cancel</c> は何もしないため）。
        ''' </summary>
        Public Shared Function Search(connection As SqliteConnection, query As FullTextQuery, Optional cancellation As CancellationToken = Nothing) As List(Of FullTextHit)
            If connection Is Nothing Then Throw New ArgumentNullException(NameOf(connection))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            cancellation.ThrowIfCancellationRequested()
            Dim result As New List(Of FullTextHit)()
            Dim expression As String = query.MatchExpression()
            If expression Is Nothing Then Return result
            Using command As SqliteCommand = connection.CreateCommand()
                Dim sql As New Text.StringBuilder(
                    "SELECT d.id, d.path, d.size, d.mtime, bm25(md_fts, " & TitleWeight.ToString("0.0", Globalization.CultureInfo.InvariantCulture) & ", 1.0) " &
                    "FROM md_fts JOIN md_doc d ON d.id = md_fts.rowid WHERE md_fts MATCH $match")
                command.Parameters.AddWithValue("$match", expression)
                Dim number As Integer = 0
                For Each excluded As String In query.ExcludedPaths
                    number += 1
                    Dim name As String = "$path" & number.ToString(Globalization.CultureInfo.InvariantCulture)
                    sql.Append(" AND instr(d.path_key, ").Append(name).Append(") = 0")
                    command.Parameters.AddWithValue(name, PathTerm(excluded))
                Next
                sql.Append(";")
                command.CommandText = sql.ToString()
                ' 止めたあとに始めた SQL は止まらない（実行中の SQL がないときの sqlite3_interrupt は何もしない）。登録の解除は、呼び出し中の止める処理の
                ' 終わりを待つので、接続を閉じたあとに止めることはない。
                Using registration As CancellationTokenRegistration = cancellation.Register(Sub() SQLitePCL.raw.sqlite3_interrupt(connection.Handle))
                    Try
                        Using reader As SqliteDataReader = command.ExecuteReader()
                            While reader.Read()
                                cancellation.ThrowIfCancellationRequested()
                                result.Add(New FullTextHit(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetDouble(4)))
                            End While
                        End Using
                    Catch ex As SqliteException When cancellation.IsCancellationRequested
                        Throw New OperationCanceledException("本文検索を取り消した。", ex, cancellation)
                    End Try
                End Using
            End Using
            cancellation.ThrowIfCancellationRequested()
            Return result
        End Function

        ''' <summary>パスに当てる語を、照合用のキーと同じ形にする（<c>/</c> を <c>\</c> に、大文字に）。</summary>
        Private Shared Function PathTerm(term As String) As String
            Return FullTextDatabase.PathKey(term.Replace("/"c, "\"c))
        End Function

    End Class

End Namespace
