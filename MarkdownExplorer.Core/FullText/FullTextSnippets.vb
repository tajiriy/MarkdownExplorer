Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>本文検索の結果の 1 件の抜粋（<see cref="FullTextSnippets.Create"/>）。</summary>
    Public NotInheritable Class FullTextSnippet

        Public Sub New(id As Long, text As String, highlights As IReadOnlyList(Of TextRange))
            Me.Id = id
            Me.Text = text
            Me.Highlights = highlights
        End Sub

        ''' <summary>文書の番号（<c>md_doc.id</c>）。</summary>
        Public ReadOnly Property Id As Long
        ''' <summary>抜粋の文字（改行・タブの並びは空白 1 つに。前後を切ったところには <c>…</c>）。</summary>
        Public ReadOnly Property Text As String
        ''' <summary>強調する範囲（<see cref="Text"/> の中の位置。位置の順で、重ならない）。</summary>
        Public ReadOnly Property Highlights As IReadOnlyList(Of TextRange)

    End Class

    ''' <summary>
    ''' 本文検索の結果の抜粋（02 §3.9、04 §6。M3-07）。一覧に見えている行（とその前後）の分だけ、後から作る。
    '''
    ''' - 範囲: 除外でない語（かなを展開した表記も）のどれかが本文に最初に現れる位置の、<see cref="ContextBefore"/> 文字前から <see cref="MaxLength"/> 文字。
    '''   位置は SQL の <c>instr</c> で探し（本文を読み出さない）、大文字小文字は ASCII の英字だけ <c>lower</c> でそろえる（SQLite の <c>lower</c> は ASCII だけ）。
    '''   本文に見つからなければ（title だけで一致した、ASCII 以外の大文字小文字が違う）、本文の先頭から。<c>snippet()</c> は使わない（<c>MATCH</c> がない
    '''   1〜2 文字の語だけの検索でも同じ作り方にするため）。
    ''' - 強調: 抜粋の中で、除外でない語（展開する前の形）を名前検索と同じ正規化で探す（<see cref="TermHighlighter"/>。1〜2 文字の語も。設定が ON なら
    '''   かなもそろえる）。
    ''' - 本文索引に格納した本文から作るので、ファイルは読まない（未接続のルートの文書も作れる）。
    ''' </summary>
    Public NotInheritable Class FullTextSnippets

        ''' <summary>最初の一致の前に含める文字の数（日本語では 1 文字の幅が広いので、語が列の右端で切れないよう短くする。M3-08）。</summary>
        Public Const ContextBefore As Integer = 12

        ''' <summary>抜粋の長さ（文字。前後の <c>…</c> を除く）。</summary>
        Public Const MaxLength As Integer = 160

        ''' <summary>語が見つからなかったときの位置（instr の値より大きい）。</summary>
        Private Const NotFound As String = "2147483647"

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ids の文書の抜粋（文書の番号 → 抜粋。本文索引にない番号は入らない）。読むだけなので、UI スレッドの外で呼ぶ。cancellation で取り消せる
        ''' （取り消したら OperationCanceledException）。
        ''' </summary>
        Public Shared Function Create(connection As SqliteConnection, query As FullTextQuery, ids As IEnumerable(Of Long),
                                      Optional cancellation As CancellationToken = Nothing) As Dictionary(Of Long, FullTextSnippet)
            If connection Is Nothing Then Throw New ArgumentNullException(NameOf(connection))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If ids Is Nothing Then Throw New ArgumentNullException(NameOf(ids))
            cancellation.ThrowIfCancellationRequested()
            Dim result As New Dictionary(Of Long, FullTextSnippet)()
            Dim anchors As List(Of String) = query.Groups.SelectMany(Function(group) group).SelectMany(AddressOf query.Forms).
                Select(AddressOf AsciiLower).Distinct(StringComparer.Ordinal).ToList()
            Dim normalizer As New TextNormalizer(query.UnifyKana)
            Dim highlightTerms As List(Of String) = query.HighlightTerms.ToList()
            For Each raw As RawSnippet In ReadAll(connection, anchors, ids.Distinct().ToList(), cancellation)
                Dim text As String = Compose(raw)
                result(raw.Id) = New FullTextSnippet(raw.Id, text, TermHighlighter.FindAll(text, highlightTerms, normalizer))
            Next
            Return result
        End Function

        ''' <summary>本文から切り出した部分（位置は 1 から数えた文字の位置）。</summary>
        Private Structure RawSnippet
            Public Id As Long
            Public Text As String
            Public Start As Long
            Public BodyLength As Long
        End Structure

        ''' <summary>文書ごとに、最初に現れる位置の前後を切り出す（文書ごとに <c>rowid = $id</c> で、全文索引の行を番号で引く）。</summary>
        Private Shared Function ReadAll(connection As SqliteConnection, anchors As List(Of String), ids As List(Of Long), cancellation As CancellationToken) As List(Of RawSnippet)
            Dim rows As New List(Of RawSnippet)()
            If ids.Count = 0 Then Return rows
            Dim inv As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture
            Using command As SqliteCommand = connection.CreateCommand()
                ' 最初に現れる位置: 語ごとの instr の最小（見つからない語は大きな値にする。min は引数が 2 つ以上のときに行ごとの最小になる）
                Dim positions As New List(Of String) From {NotFound}
                For i As Integer = 0 To anchors.Count - 1
                    Dim name As String = "$term" & i.ToString(inv)
                    positions.Add("coalesce(nullif(instr(lower(body), " & name & "), 0), " & NotFound & ")")
                    command.Parameters.AddWithValue(name, anchors(i))
                Next
                positions.Add(NotFound)
                Dim id As SqliteParameter = command.Parameters.Add("$id", SqliteType.Integer)
                command.CommandText =
                    "SELECT substr(body, start, " & MaxLength.ToString(inv) & "), start, length(body) FROM (" &
                    "SELECT body, CASE WHEN found = " & NotFound & " THEN 1 ELSE max(1, found - " & ContextBefore.ToString(inv) & ") END AS start FROM (" &
                    "SELECT body, min(" & String.Join(", ", positions) & ") AS found FROM md_fts WHERE rowid = $id));"
                Using registration As CancellationTokenRegistration = cancellation.Register(Sub() SQLitePCL.raw.sqlite3_interrupt(connection.Handle))
                    Try
                        For Each value As Long In ids
                            cancellation.ThrowIfCancellationRequested()
                            id.Value = value
                            Using reader As SqliteDataReader = command.ExecuteReader()
                                If reader.Read() Then
                                    rows.Add(New RawSnippet With {.Id = value, .Text = If(reader.IsDBNull(0), "", reader.GetString(0)),
                                                                  .Start = reader.GetInt64(1), .BodyLength = reader.GetInt64(2)})
                                End If
                            End Using
                        Next
                    Catch ex As SqliteException When cancellation.IsCancellationRequested
                        Throw New OperationCanceledException("抜粋の作成を取り消した。", ex, cancellation)
                    End Try
                End Using
            End Using
            cancellation.ThrowIfCancellationRequested()
            Return rows
        End Function

        ''' <summary>切り出した部分を、表示する抜粋にする（改行・タブの並びは空白 1 つ。前後を切ったところに …）。</summary>
        Private Shared Function Compose(raw As RawSnippet) As String
            Dim builder As New StringBuilder(raw.Text.Length + 2)
            Dim lastWasSpace As Boolean = False
            For Each c As Char In raw.Text
                Dim isSpace As Boolean = c = ChrW(10) OrElse c = ChrW(13) OrElse c = ChrW(9)
                If isSpace Then
                    If Not lastWasSpace Then builder.Append(" "c)
                Else
                    builder.Append(c)
                End If
                lastWasSpace = isSpace
            Next
            Dim text As String = builder.ToString().Trim(" "c)
            If raw.Start > 1 Then text = "…" & text
            ' 切り出しの文字数は Unicode の文字で数える（サロゲートペアは 1 文字）。本文の終わりまで入っていなければ …
            If raw.Start + FullTextQuery.CharCount(raw.Text) - 1 < raw.BodyLength Then text &= "…"
            Return text
        End Function

        ''' <summary>ASCII の英字だけを小文字にする（SQLite の <c>lower</c> と同じ）。</summary>
        Friend Shared Function AsciiLower(text As String) As String
            Dim chars As Char() = Nothing
            For i As Integer = 0 To text.Length - 1
                Dim c As Char = text(i)
                If c >= "A"c AndAlso c <= "Z"c Then
                    If chars Is Nothing Then chars = text.ToCharArray()
                    chars(i) = ChrW(AscW(c) + 32)
                End If
            Next
            Return If(chars Is Nothing, text, New String(chars))
        End Function

    End Class

End Namespace
