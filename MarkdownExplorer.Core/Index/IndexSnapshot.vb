Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Search

Namespace Index

    ''' <summary>スナップショットに書くルートの情報（04 §4.5。設定のハッシュの作り方と比べ方は M1-42）。</summary>
    Public NotInheritable Class SnapshotRoot

        Public Sub New(rootId As UShort, path As String, configHash As String, lastScanUtc As DateTime, scanDuration As TimeSpan, entryCount As Integer)
            Me.RootId = rootId
            Me.Path = If(path, String.Empty)
            Me.ConfigHash = If(configHash, String.Empty)
            Me.LastScanUtc = lastScanUtc
            Me.ScanDuration = scanDuration
            Me.EntryCount = entryCount
        End Sub

        ''' <summary>エントリの <see cref="NameIndex.GetRootId"/> と同じ番号。</summary>
        Public ReadOnly Property RootId As UShort
        Public ReadOnly Property Path As String

        ''' <summary>ルートごとの設定のハッシュ（ルートの設定・適用される除外ルール・サブルートのパスから作る。M1-42）。</summary>
        Public ReadOnly Property ConfigHash As String

        ''' <summary>最終スキャン日時（UTC。変換せずに Ticks を書く）。</summary>
        Public ReadOnly Property LastScanUtc As DateTime

        ''' <summary>スキャンの所要時間。</summary>
        Public ReadOnly Property ScanDuration As TimeSpan

        ''' <summary>件数（スキャンしたときの参考の値。書いたエントリの数とは照らし合わせない）。</summary>
        Public ReadOnly Property EntryCount As Integer

    End Class

    ''' <summary>スナップショットを読んだ結果の種類（M1-41）。</summary>
    Public Enum SnapshotLoadStatus
        ''' <summary>ファイルがない（初めての起動など）。</summary>
        NotFound
        ''' <summary>読めた。</summary>
        Loaded
        ''' <summary>形・版・チェックサム・中身が合わないので捨てた（空の索引から作り直す。ファイルは次に書くときに置き換わる）。</summary>
        Discarded
        ''' <summary>読めなかった（使用中・権限など）。</summary>
        Failed
    End Enum

    ''' <summary>スナップショットを読んだ結果。</summary>
    Public NotInheritable Class SnapshotLoadResult

        Friend Sub New(status As SnapshotLoadStatus, index As NameIndex, roots As IReadOnlyList(Of SnapshotRoot), createdUtc As DateTime, reason As String, exception As Exception)
            Me.Status = status
            Me.Index = index
            Me.Roots = If(roots, New List(Of SnapshotRoot)())
            Me.CreatedUtc = createdUtc
            Me.Reason = reason
            Me.Exception = exception
        End Sub

        Public ReadOnly Property Status As SnapshotLoadStatus

        ''' <summary>前の世代（<c>.bak</c>）から読んだ（本体を捨てたとき。B-IX-15）。</summary>
        Public Property FromBackup As Boolean

        ''' <summary>読んだ索引（<see cref="SnapshotLoadStatus.Loaded"/> のときだけ。ほかは Nothing）。</summary>
        Public ReadOnly Property Index As NameIndex

        ''' <summary>ルートの情報（読めたときだけ。ほかは空）。</summary>
        Public ReadOnly Property Roots As IReadOnlyList(Of SnapshotRoot)

        ''' <summary>スナップショットを作った日時（UTC。読めたときだけ）。</summary>
        Public ReadOnly Property CreatedUtc As DateTime

        ''' <summary>捨てた・読めなかった理由（記録用）。</summary>
        Public ReadOnly Property Reason As String

        ''' <summary>捨てた・読めなかった原因の例外（あれば）。</summary>
        Public ReadOnly Property Exception As Exception

    End Class

    ''' <summary>
    ''' 名前索引のスナップショット（<c>index.bin</c>。04 §4.5、M1-40）。起動時に読み込んで、すぐに検索できるようにするため。
    '''
    ''' 形（数値はリトルエンディアン、文字列は「文字数（Int32）+ UTF-16 のまま」）:
    ''' <list type="number">
    ''' <item>見出し: マジック「MXIX」（4 バイト）、形式の版（Int32）、作成日時（UTC の Ticks、Int64）</item>
    ''' <item>ルートの情報: 数（Int32）、ルートごとに 番号（UInt16）・パス・設定のハッシュ・最終スキャン日時（Ticks）・所要時間（Ticks）・件数（Int32）</item>
    ''' <item>エントリ: 数（Int32）、エントリごとに 親の番号（Int32）・属性（UInt16）・ルートの番号（UInt16）・サイズ（Int64）・更新日時（FILETIME、Int64）・
    '''   表示用の名前（文字数 Int16 + UTF-16 のまま）。削除済みは書かず、番号を詰める（親は子より前のまま）</item>
    ''' <item>チェックサム: ここまでのバイトの SHA-256（32 バイト）</item>
    ''' </list>
    ''' 検索用の名前・引き当てのハッシュ・フォルダのパスのキャッシュは書かず、読み込むときに作り直す（07 §1 の 3）。
    ''' 名前は UTF-16 のまま書く（対になっていないサロゲートを含む名前も、そのまま戻せるように）。
    ''' </summary>
    Public NotInheritable Class IndexSnapshot

        Private Sub New()
        End Sub

        ''' <summary>ファイルの先頭のマジック（ASCII の 4 文字）。</summary>
        Public Const MagicText As String = "MXIX"

        ''' <summary>形式の版。形を変えたら上げる（読み込むときに合わなければ捨てて作り直す。M1-41）。</summary>
        Public Const FormatVersion As Integer = 1

        ''' <summary>チェックサムのバイト数（SHA-256）。</summary>
        Public Const ChecksumLength As Integer = 32

        ''' <summary>
        ''' スナップショットを書く。一時ファイル（<c>path</c> + <c>.tmp</c>）に書いてから置き換える（途中で落ちても元のファイルが残る。04 §4.5）。
        ''' 失敗したら一時ファイルを消して、例外をそのまま投げる。index は書き込みのスレッドが変えないこと（<see cref="IndexStore.Read"/> の中で呼ぶ）。
        ''' UI スレッドからは呼ばない（大きな索引では数百 ms かかる）。
        ''' </summary>
        ''' <param name="createdUtc">作成日時（UTC。既定は今。テストで差し替える）。</param>
        Public Shared Sub Write(index As NameIndex, roots As IEnumerable(Of SnapshotRoot), path As String, Optional createdUtc As DateTime? = Nothing)
            WriteTemporary(index, roots, path, createdUtc)
            Commit(path)
        End Sub

        ''' <summary>
        ''' スナップショットを一時ファイル（<c>path</c> + <c>.tmp</c>）に書く（OS のキャッシュまで。ディスクへの書き出しと置き換えは <see cref="Commit"/>）。
        ''' 索引の読み取りのロックの中で呼び、ディスクへの書き出しはロックの外で行う（定期の保存で、スキャンの書き込みを長く待たせないため。04 §4.5、M1-58）。
        ''' 失敗したら一時ファイルを消して、例外をそのまま投げる。
        ''' </summary>
        Public Shared Sub WriteTemporary(index As NameIndex, roots As IEnumerable(Of SnapshotRoot), path As String, Optional createdUtc As DateTime? = Nothing)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If roots Is Nothing Then Throw New ArgumentNullException(NameOf(roots))
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("保存先がありません。", NameOf(path))
            Dim folder As String = IO.Path.GetDirectoryName(path)
            If Not String.IsNullOrEmpty(folder) Then Directory.CreateDirectory(folder)
            Dim temporary As String = TemporaryPathOf(path)
            Try
                Using file As New FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16)
                    Using hashing As New HashingStream(file)
                        Using writer As New BinaryWriter(hashing, Encoding.UTF8, leaveOpen:=True)
                            WriteBody(writer, index, roots.ToList(), If(createdUtc, DateTime.UtcNow))
                            writer.Flush()
                        End Using
                        Dim checksum As Byte() = hashing.GetHashAndReset()
                        file.Write(checksum, 0, checksum.Length)
                    End Using
                End Using
            Catch
                DeleteTemporary(temporary)
                Throw
            End Try
        End Sub

        ''' <summary>
        ''' <see cref="WriteTemporary"/> で書いた一時ファイルをディスクへ書き出し（fsync）、元のファイルと置き換える（途中で落ちても元のファイルが残る）。
        ''' 索引のロックの外で呼んでよい。失敗したら一時ファイルを消して、例外をそのまま投げる。
        ''' </summary>
        Public Shared Sub Commit(path As String, Optional keepPreviousGeneration As Boolean = True)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("保存先がありません。", NameOf(path))
            Dim temporary As String = TemporaryPathOf(path)
            Try
                Using file As New FileStream(temporary, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                    file.Flush(True)
                End Using
                If File.Exists(path) Then
                    ' 置き換える前のファイルを 1 世代だけ .bak に残す（本体が読めないとき、前の世代から始められるように。B-IX-15）
                    ' 今の本体が壊れている（捨てた）ときは、良い世代の .bak を壊れた本体で上書きしない（keepPreviousGeneration が False）
                    File.Replace(temporary, path, If(keepPreviousGeneration, BackupPathOf(path), Nothing), True)
                Else
                    File.Move(temporary, path)
                End If
            Catch
                DeleteTemporary(temporary)
                Throw
            End Try
        End Sub

        ''' <summary>前の世代の置き場（<c>path</c> + <c>.bak</c>）。</summary>
        Friend Shared Function BackupPathOf(path As String) As String
            Return path & ".bak"
        End Function

        Private Shared Function TemporaryPathOf(path As String) As String
            Return path & ".tmp"
        End Function

        Private Shared Sub DeleteTemporary(temporary As String)
            Try
                If File.Exists(temporary) Then File.Delete(temporary)
            Catch cleanupFailure As Exception When TypeOf cleanupFailure Is IOException OrElse TypeOf cleanupFailure Is UnauthorizedAccessException
                ' 一時ファイルを消せなくても、元の失敗のほうを投げる（一時ファイルは次に書くときに上書きする）
            End Try
        End Sub

        ''' <summary>
        ''' <see cref="Read"/> に、2 つの備えを足したもの（B-IX-15）。読めなかった理由が一時的かもしれない（別のプロセスが開いている・ウイルス対策ソフトなど）ので、
        ''' 読めなかったとき（<see cref="SnapshotLoadStatus.Failed"/>）は、短い間隔で最大 attempts 回まで読み直す。本体を捨てるとき
        ''' （<see cref="SnapshotLoadStatus.Discarded"/>）は、前の世代（<c>.bak</c>）を読み、読めたらそれを返す（<see cref="SnapshotLoadResult.FromBackup"/>）。
        ''' </summary>
        Public Shared Function ReadWithRecovery(path As String, normalizer As TextNormalizer, Optional attempts As Integer = 3, Optional retryDelay As TimeSpan? = Nothing) As SnapshotLoadResult
            Dim delay As TimeSpan = If(retryDelay, TimeSpan.FromMilliseconds(300))
            Dim result As SnapshotLoadResult = Read(path, normalizer)
            Dim attempt As Integer = 1
            While result.Status = SnapshotLoadStatus.Failed AndAlso attempt < attempts
                Threading.Thread.Sleep(delay)
                result = Read(path, normalizer)
                attempt += 1
            End While
            ' 本体を捨てるときだけ、前の世代を使う（読めなかっただけなら、本体は残っている。古い世代で始めて上書きしない）
            If result.Status = SnapshotLoadStatus.Discarded Then
                Dim backup As SnapshotLoadResult = Read(BackupPathOf(path), normalizer)
                If backup.Status = SnapshotLoadStatus.Loaded Then
                    backup.FromBackup = True
                    Return backup
                End If
            End If
            Return result
        End Function

        ''' <summary>
        ''' スナップショットを読み、索引を作り直す（M1-41）。先にファイル全体のチェックサムを確かめてから解釈し（壊れたファイルの値を信じない）、
        ''' 件数・文字数はファイルの残りのバイト数で確かめる（巨大な配列を確保しない）。検索用の名前・引き当て・フォルダのパスのキャッシュは
        ''' normalizer で作り直す（07 §1 の 3）。形・版・チェックサム・中身が合わなければ捨てる（<see cref="SnapshotLoadStatus.Discarded"/>。
        ''' ファイルは消さない）。ない・読めない（使用中・権限など）ときは、それぞれ <see cref="SnapshotLoadStatus.NotFound"/>・<see cref="SnapshotLoadStatus.Failed"/>。
        ''' UI スレッドからは呼ばない（大きな索引では 1 秒ほどかかる）。
        ''' </summary>
        Public Shared Function Read(path As String, normalizer As TextNormalizer) As SnapshotLoadResult
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("読む先がありません。", NameOf(path))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            Try
                Using file As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan)
                    Dim bodyLength As Long = file.Length - ChecksumLength
                    If bodyLength < MinimumHeaderLength Then Return Discard("短すぎる（" & file.Length.ToString(Globalization.CultureInfo.InvariantCulture) & " バイト）", Nothing)
                    If Not ChecksumMatches(file, bodyLength) Then Return Discard("チェックサムが合わない", Nothing)
                    file.Position = 0
                    Using reader As New BinaryReader(file, Encoding.UTF8, leaveOpen:=True)
                        Return ReadBody(reader, bodyLength, normalizer)
                    End Using
                End Using
            Catch ex As SnapshotFormatException
                Return Discard(ex.Message, ex.InnerException)
            Catch ex As EndOfStreamException
                Return Discard("途中で終わっている", ex)
            Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
                Return New SnapshotLoadResult(SnapshotLoadStatus.NotFound, Nothing, Nothing, Nothing, Nothing, Nothing)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Return New SnapshotLoadResult(SnapshotLoadStatus.Failed, Nothing, Nothing, Nothing, "読めなかった", ex)
            End Try
        End Function

        ''' <summary>見出し（マジック 4・版 4・作成日時 8）と、ルートの数・エントリの数（4 + 4）の最小のバイト数。</summary>
        Private Const MinimumHeaderLength As Integer = 24

        ''' <summary>ルート 1 つの最小のバイト数（番号 2・パス 4・ハッシュ 4・日時 8・所要時間 8・件数 4）。</summary>
        Private Const MinimumRootLength As Integer = 30

        ''' <summary>エントリ 1 つの最小のバイト数（親 4・属性 2・ルート 2・サイズ 8・日時 8・名前の文字数 2 + 1 文字 2）。</summary>
        Private Const MinimumEntryLength As Integer = 28

        Private Shared Function Discard(reason As String, exception As Exception) As SnapshotLoadResult
            Return New SnapshotLoadResult(SnapshotLoadStatus.Discarded, Nothing, Nothing, Nothing, reason, exception)
        End Function

        ''' <summary>先頭から bodyLength バイトの SHA-256 が、その後ろの 32 バイトと同じか。</summary>
        Private Shared Function ChecksumMatches(file As FileStream, bodyLength As Long) As Boolean
            Dim computed As Byte()
            Using hashing As New HashingStream(file)
                Dim chunk As Byte() = New Byte((1 << 16) - 1) {}
                Dim remainingBytes As Long = bodyLength
                While remainingBytes > 0
                    Dim readCount As Integer = hashing.Read(chunk, 0, CInt(Math.Min(chunk.Length, remainingBytes)))
                    If readCount <= 0 Then Throw New EndOfStreamException()
                    remainingBytes -= readCount
                End While
                computed = hashing.GetHashAndReset()
            End Using
            Dim stored As Byte() = New Byte(ChecksumLength - 1) {}
            Dim offset As Integer = 0
            While offset < ChecksumLength
                Dim readCount As Integer = file.Read(stored, offset, ChecksumLength - offset)
                If readCount <= 0 Then Throw New EndOfStreamException()
                offset += readCount
            End While
            Return computed.SequenceEqual(stored)
        End Function

        ''' <summary>
        ''' 本体を解釈する。形の誤り（件数・長さ・日時の範囲、索引の決まりに合わない項目、ルートの情報とエントリの食い違い）は
        ''' <see cref="SnapshotFormatException"/> にする（呼び出し側のほかの失敗と混ぜないため）。
        ''' </summary>
        Private Shared Function ReadBody(reader As BinaryReader, bodyLength As Long, normalizer As TextNormalizer) As SnapshotLoadResult
            Dim magic As String = Encoding.ASCII.GetString(reader.ReadBytes(4))
            If magic <> MagicText Then Throw New SnapshotFormatException("スナップショットのファイルではない")
            Dim version As Integer = reader.ReadInt32()
            If version <> FormatVersion Then Throw New SnapshotFormatException("形式の版が違う（" & version.ToString(Globalization.CultureInfo.InvariantCulture) & "）")
            Dim createdUtc As DateTime = ReadUtc(reader)

            Dim rootCount As Integer = reader.ReadInt32()
            If rootCount < 0 OrElse rootCount > Remaining(reader, bodyLength) \ MinimumRootLength Then Throw New SnapshotFormatException("ルートの数が正しくない")
            Dim roots As New List(Of SnapshotRoot)(rootCount)
            Dim rootIds As New HashSet(Of UShort)()
            For i As Integer = 0 To rootCount - 1
                Dim rootId As UShort = reader.ReadUInt16()
                If Not rootIds.Add(rootId) Then Throw New SnapshotFormatException("ルートの番号が重なっている")
                Dim rootPath As String = ReadText(reader, bodyLength)
                Dim configHash As String = ReadText(reader, bodyLength)
                Dim lastScanUtc As DateTime = ReadUtc(reader)
                Dim duration As New TimeSpan(reader.ReadInt64())
                Dim entryCount As Integer = reader.ReadInt32()
                roots.Add(New SnapshotRoot(rootId, rootPath, configHash, lastScanUtc, duration, entryCount))
            Next

            Dim count As Integer = reader.ReadInt32()
            If count < 0 OrElse count > Remaining(reader, bodyLength) \ MinimumEntryLength Then Throw New SnapshotFormatException("エントリの数が正しくない")
            Dim index As New NameIndex(normalizer)
            Dim nameBytes As Byte() = New Byte(Short.MaxValue * 2 - 1) {}
            Dim nameChars As Char() = New Char(Short.MaxValue - 1) {}
            For i As Integer = 0 To count - 1
                Dim parent As Integer = reader.ReadInt32()
                Dim flags As EntryFlags = CType(reader.ReadUInt16(), EntryFlags)
                Dim rootId As UShort = reader.ReadUInt16()
                Dim size As Long = reader.ReadInt64()
                Dim lastWriteTime As Long = reader.ReadInt64()
                Dim length As Integer = reader.ReadInt16()
                If length <= 0 OrElse length * 2L > Remaining(reader, bodyLength) Then Throw New SnapshotFormatException("名前の長さが正しくない")
                If Not rootIds.Contains(rootId) Then Throw New SnapshotFormatException("ルートの情報とエントリが合わない（ルートの番号 " & rootId.ToString(Globalization.CultureInfo.InvariantCulture) & "）")
                ReadExactly(reader, nameBytes, length * 2)
                Buffer.BlockCopy(nameBytes, 0, nameChars, 0, length * 2)
                Try
                    index.Add(parent, New String(nameChars, 0, length), flags, rootId, size, lastWriteTime)
                Catch ex As ArgumentException
                    ' 索引の決まりに合わない（親が後ろ、ルートの名前の形、長さなど）
                    Throw New SnapshotFormatException("中身が正しくない（" & ex.Message & "）", ex)
                End Try
            Next
            If reader.BaseStream.Position <> bodyLength Then Throw New SnapshotFormatException("エントリの後ろに余分なデータがある")
            Return New SnapshotLoadResult(SnapshotLoadStatus.Loaded, index, roots, createdUtc, Nothing, Nothing)
        End Function

        Private Shared Function Remaining(reader As BinaryReader, bodyLength As Long) As Long
            Return bodyLength - reader.BaseStream.Position
        End Function

        ''' <summary>UTC の Ticks を読む。DateTime の範囲を外れていれば形の誤り。</summary>
        Private Shared Function ReadUtc(reader As BinaryReader) As DateTime
            Dim ticks As Long = reader.ReadInt64()
            If ticks < DateTime.MinValue.Ticks OrElse ticks > DateTime.MaxValue.Ticks Then Throw New SnapshotFormatException("日時が正しくない")
            Return New DateTime(ticks, DateTimeKind.Utc)
        End Function

        ''' <summary>「文字数（Int32）+ UTF-16 のまま」の文字列を読む。文字数は残りのバイト数で確かめる。</summary>
        Private Shared Function ReadText(reader As BinaryReader, bodyLength As Long) As String
            Dim length As Integer = reader.ReadInt32()
            If length < 0 OrElse length * 2L > Remaining(reader, bodyLength) Then Throw New SnapshotFormatException("文字列の長さが正しくない")
            If length = 0 Then Return String.Empty
            Dim bytes As Byte() = New Byte(length * 2 - 1) {}
            ReadExactly(reader, bytes, bytes.Length)
            Dim chars As Char() = New Char(length - 1) {}
            Buffer.BlockCopy(bytes, 0, chars, 0, bytes.Length)
            Return New String(chars)
        End Function

        Private Shared Sub ReadExactly(reader As BinaryReader, bytes As Byte(), count As Integer)
            Dim offset As Integer = 0
            While offset < count
                Dim readCount As Integer = reader.Read(bytes, offset, count - offset)
                If readCount <= 0 Then Throw New EndOfStreamException()
                offset += readCount
            End While
        End Sub

        ''' <summary>スナップショットの形の誤り（読み込みの中だけで使い、<see cref="SnapshotLoadStatus.Discarded"/> にする）。</summary>
        Private NotInheritable Class SnapshotFormatException
            Inherits Exception

            Public Sub New(message As String, Optional inner As Exception = Nothing)
                MyBase.New(message, inner)
            End Sub

        End Class

        Private Shared Sub WriteBody(writer As BinaryWriter, index As NameIndex, roots As List(Of SnapshotRoot), createdUtc As DateTime)
            writer.Write(Encoding.ASCII.GetBytes(MagicText))
            writer.Write(FormatVersion)
            writer.Write(createdUtc.Ticks)

            writer.Write(roots.Count)
            For Each root As SnapshotRoot In roots
                writer.Write(root.RootId)
                WriteText(writer, root.Path)
                WriteText(writer, root.ConfigHash)
                writer.Write(root.LastScanUtc.Ticks)
                writer.Write(root.ScanDuration.Ticks)
                writer.Write(root.EntryCount)
            Next

            ' 削除済みを除いて番号を詰める（親は子より前なので、前から順に決められる）
            Dim count As Integer = index.Count
            Dim map As Integer() = New Integer(count - 1) {}
            Dim live As Integer = 0
            For i As Integer = 0 To count - 1
                If (index.GetFlags(i) And EntryFlags.Deleted) <> 0 Then
                    map(i) = -1
                Else
                    map(i) = live
                    live += 1
                End If
            Next
            writer.Write(live)
            Dim names As NamePool = index.Names
            Dim nameBytes As Byte() = New Byte(NamePool.ChunkSize * 2 - 1) {}
            For i As Integer = 0 To count - 1
                If map(i) < 0 Then Continue For
                Dim parent As Integer = index.GetParent(i)
                If parent >= 0 AndAlso map(parent) < 0 Then Throw New InvalidOperationException("削除済みの親の下に、削除済みでない項目があります: " & index.GetFullPath(i))
                writer.Write(If(parent < 0, -1, map(parent)))
                writer.Write(CUShort(index.GetFlags(i)))
                writer.Write(index.GetRootId(i))
                writer.Write(index.GetSize(i))
                writer.Write(index.GetLastWriteTime(i))
                Dim offset As Integer = index.GetNameOffset(i)
                Dim length As Integer = index.GetNameLength(i)
                writer.Write(CShort(length))
                Buffer.BlockCopy(names.GetChunk(offset >> NamePool.ChunkShift), (offset And (NamePool.ChunkSize - 1)) * 2, nameBytes, 0, length * 2)
                writer.Write(nameBytes, 0, length * 2)
            Next
        End Sub

        ''' <summary>文字列を「文字数（Int32）+ UTF-16 のまま」で書く。</summary>
        Private Shared Sub WriteText(writer As BinaryWriter, text As String)
            writer.Write(text.Length)
            Dim bytes As Byte() = New Byte(text.Length * 2 - 1) {}
            Buffer.BlockCopy(text.ToCharArray(), 0, bytes, 0, bytes.Length)
            writer.Write(bytes)
        End Sub

    End Class

End Namespace
