Imports System.IO
Imports System.Text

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
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If roots Is Nothing Then Throw New ArgumentNullException(NameOf(roots))
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("保存先がありません。", NameOf(path))
            Dim folder As String = IO.Path.GetDirectoryName(path)
            If Not String.IsNullOrEmpty(folder) Then Directory.CreateDirectory(folder)
            Dim temporary As String = path & ".tmp"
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
                    file.Flush(True)
                End Using
                If File.Exists(path) Then
                    File.Replace(temporary, path, Nothing)
                Else
                    File.Move(temporary, path)
                End If
            Catch
                Try
                    If File.Exists(temporary) Then File.Delete(temporary)
                Catch cleanupFailure As Exception When TypeOf cleanupFailure Is IOException OrElse TypeOf cleanupFailure Is UnauthorizedAccessException
                    ' 一時ファイルを消せなくても、元の失敗のほうを投げる（一時ファイルは次に書くときに上書きする）
                End Try
                Throw
            End Try
        End Sub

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
