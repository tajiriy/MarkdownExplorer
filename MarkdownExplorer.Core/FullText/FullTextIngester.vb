Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Search
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>取り込んだ文書の、全文索引に入れる中身（<see cref="FullTextIngester.Prepare"/>）。</summary>
    Public NotInheritable Class FullTextContent

        Public Sub New(path As String, size As Long, lastWriteTime As Long, encodingName As String, title As String, body As String)
            Me.Path = path
            Me.Size = size
            Me.LastWriteTime = lastWriteTime
            Me.EncodingName = encodingName
            Me.Title = title
            Me.Body = body
        End Sub

        Public ReadOnly Property Path As String
        ''' <summary>読んだときの大きさ（バイト）。</summary>
        Public ReadOnly Property Size As Long
        ''' <summary>読む前に見た更新日時（FILETIME）。</summary>
        Public ReadOnly Property LastWriteTime As Long
        Public ReadOnly Property EncodingName As String
        ''' <summary>ファイルの名前と最初の見出し（NFKC 正規化したもの）。</summary>
        Public ReadOnly Property Title As String
        ''' <summary>本文（NFKC 正規化だけをかけたもの。04 §6）。</summary>
        Public ReadOnly Property Body As String

        ''' <summary>
        ''' 大きさと更新日時を、名前索引の値に置き換えた写し。突き合わせは、文書の値を名前索引の値と比べる。名前索引が実物より古いルート（変更の監視を
        ''' OFF にしたルート）で、実物の値を書くと、突き合わせのたびに「違う」と見て取り込み直し続ける（B-FT-12）。名前索引の値で書けば、実物が変わったとき、
        ''' 名前索引が追いついた時点で違いになって取り込み直す。
        ''' </summary>
        Public Function WithIndexStamp(size As Long, lastWriteTime As Long) As FullTextContent
            Return New FullTextContent(Path, size, lastWriteTime, EncodingName, Title, Body)
        End Function

    End Class

    ''' <summary>読んだ結果の種類。</summary>
    Public Enum FullTextIngestOutcome
        ''' <summary>読んで、入れる中身にした。</summary>
        Ingested
        ''' <summary>取り込む対象でなかった（文字のファイルでない・2MB を超える・クラウドのみ・フォルダ）。あった文書は消す。</summary>
        NotTarget
        ''' <summary>ない（消された・移された）。あった文書は消す。</summary>
        Missing
    End Enum

    ''' <summary>1 つの文書を読んだ結果（<see cref="FullTextIngester.Prepare"/>）。</summary>
    Public NotInheritable Class FullTextPrepared

        Public Sub New(outcome As FullTextIngestOutcome, content As FullTextContent)
            Me.Outcome = outcome
            Me.Content = content
        End Sub

        Public ReadOnly Property Outcome As FullTextIngestOutcome

        ''' <summary>入れる中身（<see cref="FullTextIngestOutcome.Ingested"/> のときだけ）。</summary>
        Public ReadOnly Property Content As FullTextContent

    End Class

    ''' <summary>
    ''' 本文の取り込み（02 §3.9、04 §6。M3-03）。取り込む文書を読み（文字コードの判定は M2 と同じ <see cref="DocumentReader"/>。2MB まで。クラウドのみは
    ''' 読まない）、本文に NFKC 正規化だけをかけ、title をファイルの名前と最初の見出しにして、まとめて 1 つのトランザクションで書く。読むのは呼び出し側の
    ''' スレッド（UI スレッドの外）で、場所ごとの関所（<see cref="ReadGate"/>）を通して呼ぶ（NAS が止まっても、作業のスレッドを塞がない）。
    ''' </summary>
    Public NotInheritable Class FullTextIngester

        Private Sub New()
        End Sub

        ''' <summary>NFKC をかけた後の本文の文字数の上限（400 万文字。これを超える文書は取り込まない。S-31）。</summary>
        Public Const MaxNormalizedChars As Integer = 4000000

        ''' <summary>1 つのトランザクションで書く文書の数の上限。</summary>
        Public Const BatchSize As Integer = 50

        ''' <summary>
        ''' 1 回に書くまでためる本文の文字数の上限（約 16MB。2MB の文書が続いても、書く前にためる中身が大きくなりすぎないように。超えたら、まとまりの途中でも書く）。
        ''' </summary>
        Public Const MaxBatchChars As Integer = 8 * 1024 * 1024

        ''' <summary>
        ''' path を読んで、全文索引に入れる中身にする（ファイルを読むので、UI スレッドから呼ばない）。取り込む対象でない・ないときは、その種類を返す。
        ''' 「ない」とするのは、親のフォルダがあってファイルだけがないときだけ（ドライブ・共有が外れている、親のフォルダごとないときは、消さずに例外を投げる。
        ''' 外れている間に全文索引の文書を消さないため）。読めない（アクセス拒否・使用中・切断など）ときは例外を投げる。
        ''' </summary>
        Public Shared Function Prepare(path As String, entries As IFileEntryReader) As FullTextPrepared
            Dim read As DocumentRead
            Try
                read = DocumentReader.Read(path, entries, FullTextTarget.MaxBytes, allowCloudDownload:=False)
            Catch ex As Exception When (TypeOf ex Is IO.FileNotFoundException OrElse TypeOf ex Is IO.DirectoryNotFoundException) AndAlso ParentExists(path, entries)
                Return New FullTextPrepared(FullTextIngestOutcome.Missing, Nothing)
            End Try
            If read.Kind <> DocumentReadKind.Read Then Return New FullTextPrepared(FullTextIngestOutcome.NotTarget, Nothing)
            Dim name As String = If(FolderPath.GetName(path), path)
            Dim heading As String = FirstHeading(read.Text)
            Dim title As String = TextNormalizer.NormalizeNfkc(If(heading Is Nothing, name, name & " " & heading))
            Dim lastWrite As Long = If(read.LastWriteTimeUtc = DateTime.MinValue, 0L, read.LastWriteTimeUtc.ToFileTimeUtc())
            Dim body As String = TextNormalizer.NormalizeNfkc(read.Text)
            ' 読むバイト数の上限（2MB）だけでは、NFKC で大きく膨らむ文書（U+FDFA の連続など）を防げない。正規化の後の文字数にも上限を付ける（S-31）
            If body.Length > MaxNormalizedChars Then Return New FullTextPrepared(FullTextIngestOutcome.NotTarget, Nothing)
            Return New FullTextPrepared(FullTextIngestOutcome.Ingested, New FullTextContent(path, read.Size, lastWrite, read.EncodingName, title, body))
        End Function

        ''' <summary>path の親のフォルダがあるか（確かめられないときは False）。</summary>
        Private Shared Function ParentExists(path As String, entries As IFileEntryReader) As Boolean
            Dim parent As String = FolderPath.GetParent(path)
            If parent Is Nothing Then Return False
            Try
                Return entries.GetEntry(parent).IsDirectory
            Catch ex As Exception When LocationChecker.IsExpected(ex)
                ' 親もない・読めない（ドライブ・共有が外れているなど）
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Markdown の最初の見出し（ATX の <c>#</c>〜<c>######</c> の行。前の空白は 3 つまで。閉じの <c>#</c> は外す）。front matter（先頭の <c>---</c> から
        ''' 次の <c>---</c>・<c>...</c> まで）とフェンスのコードブロックの中は見ない。なければ Nothing。
        ''' </summary>
        Public Shared Function FirstHeading(text As String) As String
            If String.IsNullOrEmpty(text) Then Return Nothing
            Dim lines As String() = text.Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.None)
            Dim start As Integer = 0
            If lines.Length > 0 AndAlso lines(0).TrimEnd() = "---" Then
                For i As Integer = 1 To lines.Length - 1
                    Dim line As String = lines(i).TrimEnd()
                    If line = "---" OrElse line = "..." Then
                        start = i + 1
                        Exit For
                    End If
                Next
            End If
            Dim fence As String = Nothing
            For i As Integer = start To lines.Length - 1
                Dim line As String = lines(i)
                Dim indent As Integer = 0
                While indent < line.Length AndAlso indent < 4 AndAlso line(indent) = " "c
                    indent += 1
                End While
                If indent >= 4 AndAlso fence Is Nothing Then Continue For
                Dim trimmed As String = line.Substring(indent)
                If fence IsNot Nothing Then
                    ' 閉じのフェンス（開きと同じ文字で、開き以上の長さ。後ろは空白だけ）
                    If trimmed.StartsWith(fence, StringComparison.Ordinal) AndAlso trimmed.TrimEnd().Trim(fence(0)).Length = 0 Then fence = Nothing
                    Continue For
                End If
                If trimmed.StartsWith("```", StringComparison.Ordinal) OrElse trimmed.StartsWith("~~~", StringComparison.Ordinal) Then
                    Dim marker As Char = trimmed(0)
                    Dim count As Integer = 0
                    While count < trimmed.Length AndAlso trimmed(count) = marker
                        count += 1
                    End While
                    fence = New String(marker, count)
                    Continue For
                End If
                Dim level As Integer = 0
                While level < trimmed.Length AndAlso level < 7 AndAlso trimmed(level) = "#"c
                    level += 1
                End While
                If level = 0 OrElse level > 6 Then Continue For
                If level < trimmed.Length AndAlso trimmed(level) <> " "c AndAlso trimmed(level) <> vbTab(0) Then Continue For
                Dim heading As String = trimmed.Substring(level).Trim()
                ' 閉じの #（前に空白のあるもの、または見出しが # だけ）を外す
                Dim closing As Integer = heading.Length
                While closing > 0 AndAlso heading(closing - 1) = "#"c
                    closing -= 1
                End While
                If closing < heading.Length AndAlso (closing = 0 OrElse heading(closing - 1) = " "c OrElse heading(closing - 1) = vbTab(0)) Then
                    heading = heading.Substring(0, closing).TrimEnd()
                End If
                If heading.Length > 0 Then Return heading
            Next
            Return Nothing
        End Function

        ''' <summary>
        ''' 読んだ中身を書き、取り込む対象でない・ない文書を消す（1 つのトランザクション）。同じパス（大文字小文字は区別しない）の文書があれば置き換える
        ''' （番号はそのまま、全文索引の行は入れ直す）。indexedAt は取り込んだ日時（FILETIME）。
        ''' </summary>
        Public Shared Sub Write(connection As SqliteConnection, contents As IEnumerable(Of FullTextContent), removedPaths As IEnumerable(Of String), indexedAt As Long)
            If connection Is Nothing Then Throw New ArgumentNullException(NameOf(connection))
            Using transaction As SqliteTransaction = connection.BeginTransaction()
                For Each path As String In If(removedPaths, Enumerable.Empty(Of String)())
                    Dim existing As FullTextDocument = FullTextDocuments.Find(connection, path, transaction)
                    If existing IsNot Nothing Then FullTextDocuments.Delete(connection, transaction, {existing.Id})
                Next
                For Each content As FullTextContent In If(contents, Enumerable.Empty(Of FullTextContent)())
                    Dim existing As FullTextDocument = FullTextDocuments.Find(connection, content.Path, transaction)
                    Dim id As Long
                    If existing Is Nothing Then
                        id = FullTextDocuments.Insert(connection, transaction, content.Path, content.Size, content.LastWriteTime, content.EncodingName, indexedAt)
                    Else
                        id = existing.Id
                        Using command As SqliteCommand = connection.CreateCommand()
                            command.Transaction = transaction
                            command.CommandText = "UPDATE md_doc SET path = $path, size = $size, mtime = $mtime, encoding = $encoding, indexed_at = $indexed WHERE id = $id;" &
                                                  "DELETE FROM md_fts WHERE rowid = $id;"
                            command.Parameters.AddWithValue("$path", content.Path)
                            command.Parameters.AddWithValue("$size", content.Size)
                            command.Parameters.AddWithValue("$mtime", content.LastWriteTime)
                            command.Parameters.AddWithValue("$encoding", If(CObj(content.EncodingName), DBNull.Value))
                            command.Parameters.AddWithValue("$indexed", indexedAt)
                            command.Parameters.AddWithValue("$id", id)
                            command.ExecuteNonQuery()
                        End Using
                    End If
                    Using command As SqliteCommand = connection.CreateCommand()
                        command.Transaction = transaction
                        command.CommandText = "INSERT INTO md_fts (rowid, title, body) VALUES ($id, $title, $body);"
                        command.Parameters.AddWithValue("$id", id)
                        command.Parameters.AddWithValue("$title", content.Title)
                        command.Parameters.AddWithValue("$body", content.Body)
                        command.ExecuteNonQuery()
                    End Using
                Next
                transaction.Commit()
            End Using
        End Sub

    End Class

End Namespace
