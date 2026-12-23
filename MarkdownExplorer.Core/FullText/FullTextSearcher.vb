Imports System.Threading
Imports MarkdownExplorer.Core.Search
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
    ''' 本文検索（02 §3.9、04 §6。M3-04・M3-05）。一致したすべての文書の番号・パス・関連度を返す（並べ替え・上位の選び方・抜粋は M3-07）。
    '''
    ''' - 3 文字以上の語だけのまとまりは FTS5 の <c>MATCH</c>（trigram の索引）で探す。
    ''' - 1〜2 文字の語を含むまとまりは、title か本文に <c>LIKE '%語%'</c>（全件の走査）。<c>MATCH</c> もあれば、<c>MATCH</c> で絞ってから照合する
    '''   （T4 の M0-18）。<c>LIKE</c> は ASCII の英字だけ大文字小文字を区別しない（全角は NFKC で半角になっている）。
    ''' - 除外の語は、3 文字以上なら <c>MATCH</c> の <c>NOT</c>（<c>MATCH</c> がなければ <c>rowid NOT IN (… MATCH …)</c>）、1〜2 文字なら <c>NOT LIKE</c>。
    '''   区切り文字を含む除外の語は、パスに当てる（照合用のキーに、語を大文字にそろえて含まないもの）。
    ''' - 関連度は <c>MATCH</c> があるときだけ（<c>LIKE</c> だけなら 0）。
    '''
    ''' 読むだけなので、UI スレッドの外で呼ぶ。
    ''' </summary>
    Public NotInheritable Class FullTextSearcher

        Private Sub New()
        End Sub

        ''' <summary>title（ファイルの名前と最初の見出し）を、本文の何倍に重く見るか（04 §6）。</summary>
        Public Const TitleWeight As Double = 10.0

        ''' <summary>
        ''' query で探す（除外でない語がなければ空）。scope を渡すと、そのフォルダの中の文書だけ（範囲「このフォルダ以下」。名前索引の表記のパス。
        ''' 照合用のキーの範囲 <c>path_key &gt;= P\ AND path_key &lt; P]</c> で比べるので、<c>D:\a</c> は <c>D:\ab</c> に当たらない。M3-07）。
        ''' scopeChildrenOnly なら、scope の直下の文書だけ（範囲「このフォルダ直下」。範囲の後ろに区切りのない path_key。M4-02）。
        ''' cancellation で取り消せる（取り消したら OperationCanceledException）。
        ''' 実行中の SQL は <c>sqlite3_interrupt</c> で止める（<c>SqliteCommand.Cancel</c> は何もしないため）。
        ''' </summary>
        Public Shared Function Search(connection As SqliteConnection, query As FullTextQuery, Optional scope As String = Nothing,
                                      Optional cancellation As CancellationToken = Nothing, Optional scopeChildrenOnly As Boolean = False) As List(Of FullTextHit)
            If connection Is Nothing Then Throw New ArgumentNullException(NameOf(connection))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            cancellation.ThrowIfCancellationRequested()
            Dim result As New List(Of FullTextHit)()
            If query.IsVacuous Then Return result
            Using command As SqliteCommand = connection.CreateCommand()
                Dim conditions As New List(Of String)()
                Dim expression As String = query.MatchExpression()
                If expression IsNot Nothing Then
                    conditions.Add("md_fts MATCH $match")
                    command.Parameters.AddWithValue("$match", expression)
                Else
                    Dim exclusion As String = query.ExclusionExpression()
                    If exclusion IsNot Nothing Then
                        conditions.Add("md_fts.rowid NOT IN (SELECT rowid FROM md_fts WHERE md_fts MATCH $exclude)")
                        command.Parameters.AddWithValue("$exclude", exclusion)
                    End If
                End If
                Dim number As Integer = 0
                Dim nextName As Func(Of String, String) = Function(prefix)
                                                             number += 1
                                                             Return prefix & number.ToString(Globalization.CultureInfo.InvariantCulture)
                                                         End Function
                For Each group As List(Of String) In query.LikeGroups
                    Dim alternatives As New List(Of String)()
                    For Each term As String In group
                        Dim name As String = nextName("$like")
                        alternatives.Add(LikeCondition(name))
                        command.Parameters.AddWithValue(name, FullTextQuery.LikePattern(term))
                    Next
                    conditions.Add("(" & String.Join(" OR ", alternatives) & ")")
                Next
                For Each term As String In query.LikeExclusions
                    Dim name As String = nextName("$like")
                    conditions.Add("NOT " & LikeCondition(name))
                    command.Parameters.AddWithValue(name, FullTextQuery.LikePattern(term))
                Next
                If Not String.IsNullOrEmpty(scope) Then
                    Dim range As Tuple(Of String, String) = FullTextDocuments.RangeOf(FullTextDatabase.PathKey(scope))
                    conditions.Add("d.path_key >= $scopeLow AND d.path_key < $scopeHigh")
                    command.Parameters.AddWithValue("$scopeLow", range.Item1)
                    command.Parameters.AddWithValue("$scopeHigh", range.Item2)
                    ' 直下だけ: 範囲の後ろに区切りがない（文字数は SQLite の length で数える。substr と同じ数え方）
                    If scopeChildrenOnly Then conditions.Add("instr(substr(d.path_key, length($scopeLow) + 1), '\') = 0")
                End If
                ' パスの除外（<c>!docs\</c>）は、SQL の後に Core で落とす。語は NFKC 済みなので、パスにも同じ NFKC をかけて比べる
                ' （SQL の path_key は元の表記の大文字なので、全角の数字・半角カナ・NFD のフォルダ名では当たらない。名前検索と同じ当たり方にする。B-FT-06）
                Dim pathExclusions As List(Of String) = query.PathExclusions.Select(AddressOf PathTerm).ToList()
                Dim rank As String = If(expression IsNot Nothing,
                                        "bm25(md_fts, " & TitleWeight.ToString("0.0", Globalization.CultureInfo.InvariantCulture) & ", 1.0)", "0.0")
                command.CommandText = "SELECT d.id, d.path, d.size, d.mtime, " & rank & " FROM md_fts JOIN md_doc d ON d.id = md_fts.rowid WHERE " &
                    String.Join(" AND ", conditions) & ";"
                ' 止めたあとに始めた SQL は止まらない（実行中の SQL がないときの sqlite3_interrupt は何もしない）。登録の解除は、呼び出し中の止める処理の
                ' 終わりを待つので、接続を閉じたあとに止めることはない。
                Using registration As CancellationTokenRegistration = cancellation.Register(Sub() SQLitePCL.raw.sqlite3_interrupt(connection.Handle))
                    Try
                        Using reader As SqliteDataReader = command.ExecuteReader()
                            While reader.Read()
                                cancellation.ThrowIfCancellationRequested()
                                If pathExclusions.Count > 0 AndAlso IsPathExcluded(reader.GetString(1), pathExclusions) Then Continue While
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

        ''' <summary>name の型（<see cref="FullTextQuery.LikePattern"/>）が、title か本文に当たる条件。</summary>
        Private Shared Function LikeCondition(name As String) As String
            Return "(md_fts.title LIKE " & name & " ESCAPE '\' OR md_fts.body LIKE " & name & " ESCAPE '\')"
        End Function

        ''' <summary>パスに当てる語を、照合用のキーと同じ形にする（NFKC・<c>/</c> を <c>\</c> に・大文字に）。</summary>
        Private Shared Function PathTerm(term As String) As String
            Return FullTextDatabase.PathKey(TextNormalizer.NormalizeNfkc(term).Replace("/"c, "\"c))
        End Function

        ''' <summary>path（NFKC をかけ、<c>/</c> を <c>\</c> にして大文字にしたもの）が、除外の語のどれかを含むか。</summary>
        Private Shared Function IsPathExcluded(path As String, terms As List(Of String)) As Boolean
            Dim key As String = FullTextDatabase.PathKey(TextNormalizer.NormalizeNfkc(path).Replace("/"c, "\"c))
            For Each term As String In terms
                If key.IndexOf(term, StringComparison.Ordinal) >= 0 Then Return True
            Next
            Return False
        End Function

    End Class

End Namespace
