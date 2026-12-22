Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class IndexSnapshotTests

    Private _folder As String

    <TestInitialize>
    Public Sub Initialize()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    Private ReadOnly Property SnapshotPath As String
        Get
            Return Path.Combine(_folder, "index", "index.bin")
        End Get
    End Property

    ''' <summary>
    ''' 一時ファイルへの書き出し（ロックの中）と、ディスクへの書き出し・置き換え（ロックの外）に分けても、まとめて書いたときと同じファイルになる
    ''' （04 §4.5、M1-58）。一時ファイルがなければ置き換えない。
    ''' </summary>
    <TestMethod>
    Public Sub WritesInTwoSteps()
        Dim created As New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath, created)
        Dim whole As Byte() = File.ReadAllBytes(SnapshotPath)
        File.Delete(SnapshotPath)
        IndexSnapshot.WriteTemporary(CreateIndex(), Roots(), SnapshotPath, created)
        Assert.IsFalse(File.Exists(SnapshotPath), "置き換えるまでは、元のファイルのまま")
        Assert.IsTrue(File.Exists(SnapshotPath & ".tmp"))
        IndexSnapshot.Commit(SnapshotPath)
        CollectionAssert.AreEqual(whole, File.ReadAllBytes(SnapshotPath))
        Assert.IsFalse(File.Exists(SnapshotPath & ".tmp"))
        Assert.ThrowsExactly(Of FileNotFoundException)(Sub() IndexSnapshot.Commit(SnapshotPath))
        CollectionAssert.AreEqual(whole, File.ReadAllBytes(SnapshotPath), "一時ファイルがなければ、元のファイルはそのまま")
    End Sub

    Private Shared Function CreateIndex() As NameIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "C:\", EntryFlags.Directory, 0US, 0, 0)
        Dim docs As Integer = index.Add(root, "Docs", EntryFlags.Directory Or EntryFlags.Hidden, 0US, 0, 132000000000000000L)
        index.Add(docs, "README.md", EntryFlags.None, 0US, 1234L, 133000000000000000L)
        Dim gone As Integer = index.Add(root, "Gone", EntryFlags.Directory, 0US, 0, 0)
        index.Add(gone, "x.md", EntryFlags.None, 0US, 1L, 0)
        index.Add(root, "テスト" & ChrW(&HD800) & ".md", EntryFlags.CloudOnly, 0US, 99L, 5L)
        index.Delete(gone)
        Dim share As Integer = index.Add(-1, "\\nas\share", EntryFlags.Directory, 1US, 0, 0)
        index.Add(share, "a.txt", EntryFlags.None, 1US, 7L, 8L)
        Return index
    End Function

    Private Shared Function Roots() As SnapshotRoot()
        Return {New SnapshotRoot(0US, "C:\", "hash-c", New DateTime(2026, 12, 2, 1, 2, 3, DateTimeKind.Utc), TimeSpan.FromSeconds(8.5), 5),
                New SnapshotRoot(1US, "\\nas\share", "hash-nas", New DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), TimeSpan.FromMinutes(3), 2)}
    End Function

    Private Shared Function ReadText(reader As BinaryReader) As String
        Dim length As Integer = reader.ReadInt32()
        Dim bytes As Byte() = reader.ReadBytes(length * 2)
        Dim chars As Char() = New Char(length - 1) {}
        Buffer.BlockCopy(bytes, 0, chars, 0, bytes.Length)
        Return New String(chars)
    End Function

    ''' <summary>04 §4.5 の形で書く（見出し・ルートの情報・削除済みを除いたエントリ・チェックサム）。一時ファイルは残らない（M1-40）。</summary>
    <TestMethod>
    Public Sub WritesHeaderRootsEntriesAndChecksum()
        Dim index As NameIndex = CreateIndex()
        IndexSnapshot.Write(index, Roots(), SnapshotPath, New DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc))
        Assert.IsTrue(File.Exists(SnapshotPath))
        Assert.IsFalse(File.Exists(SnapshotPath & ".tmp"))

        Dim bytes As Byte() = File.ReadAllBytes(SnapshotPath)
        Using sha As SHA256 = SHA256.Create()
            CollectionAssert.AreEqual(sha.ComputeHash(bytes, 0, bytes.Length - IndexSnapshot.ChecksumLength),
                                      bytes.Skip(bytes.Length - IndexSnapshot.ChecksumLength).ToArray(), "最後の 32 バイトは、それより前の SHA-256")
        End Using
        Using reader As New BinaryReader(New MemoryStream(bytes, 0, bytes.Length - IndexSnapshot.ChecksumLength))
            Assert.AreEqual(IndexSnapshot.MagicText, Encoding.ASCII.GetString(reader.ReadBytes(4)))
            Assert.AreEqual(IndexSnapshot.FormatVersion, reader.ReadInt32())
            Assert.AreEqual(New DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc).Ticks, reader.ReadInt64())
            Assert.AreEqual(2, reader.ReadInt32())
            Assert.AreEqual(0US, reader.ReadUInt16())
            Assert.AreEqual("C:\", ReadText(reader))
            Assert.AreEqual("hash-c", ReadText(reader))
            Assert.AreEqual(New DateTime(2026, 12, 2, 1, 2, 3, DateTimeKind.Utc).Ticks, reader.ReadInt64())
            Assert.AreEqual(TimeSpan.FromSeconds(8.5).Ticks, reader.ReadInt64())
            Assert.AreEqual(5, reader.ReadInt32())
            Assert.AreEqual(1US, reader.ReadUInt16())
            Assert.AreEqual("\\nas\share", ReadText(reader))
            Assert.AreEqual("hash-nas", ReadText(reader))
            reader.ReadInt64()
            reader.ReadInt64()
            Assert.AreEqual(2, reader.ReadInt32())

            ' 削除済み（Gone と x.md）を除き、番号を詰める
            Assert.AreEqual(6, reader.ReadInt32())
            Dim names As New List(Of String)()
            Dim parents As New List(Of Integer)()
            Dim flags As New List(Of EntryFlags)()
            Dim sizes As New List(Of Long)()
            Dim times As New List(Of Long)()
            Dim rootIds As New List(Of UShort)()
            For i As Integer = 0 To 5
                parents.Add(reader.ReadInt32())
                flags.Add(CType(reader.ReadUInt16(), EntryFlags))
                rootIds.Add(reader.ReadUInt16())
                sizes.Add(reader.ReadInt64())
                times.Add(reader.ReadInt64())
                Dim length As Integer = reader.ReadInt16()
                Dim chars As Char() = New Char(length - 1) {}
                Buffer.BlockCopy(reader.ReadBytes(length * 2), 0, chars, 0, length * 2)
                names.Add(New String(chars))
            Next
            Assert.AreEqual(reader.BaseStream.Length, reader.BaseStream.Position, "チェックサムの前で終わる")
            CollectionAssert.AreEqual({"C:\", "Docs", "README.md", "テスト" & ChrW(&HD800) & ".md", "\\nas\share", "a.txt"}, names, "対になっていないサロゲートもそのまま")
            CollectionAssert.AreEqual({-1, 0, 1, 0, -1, 4}, parents)
            Assert.AreEqual(EntryFlags.Directory Or EntryFlags.Hidden, flags(1))
            Assert.AreEqual(EntryFlags.CloudOnly, flags(3))
            CollectionAssert.AreEqual({0US, 0US, 0US, 0US, 1US, 1US}, rootIds)
            Assert.AreEqual(1234L, sizes(2))
            Assert.AreEqual(133000000000000000L, times(2))
        End Using
    End Sub

    ''' <summary>前のスナップショットを置き換える。書く途中で失敗したら、元のファイルは変わらず、一時ファイルも残らない。</summary>
    <TestMethod>
    Public Sub ReplacesAndKeepsOriginalOnFailure()
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath)
        Dim small As New NameIndex(New TextNormalizer(True))
        small.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        IndexSnapshot.Write(small, {New SnapshotRoot(0US, "D:\", "h", DateTime.UtcNow, TimeSpan.Zero, 1)}, SnapshotPath)
        Dim original As Byte() = File.ReadAllBytes(SnapshotPath)
        Assert.IsTrue(original.Length < 200, "小さい索引で置き換わった")

        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() IndexSnapshot.Write(CreateIndex(), FailingRoots(), SnapshotPath))
        CollectionAssert.AreEqual(original, File.ReadAllBytes(SnapshotPath))
        Assert.IsFalse(File.Exists(SnapshotPath & ".tmp"))
    End Sub

    ''' <summary>置き換えるときに前の世代を .bak に残し、本体が壊れていれば前の世代から読む。本体が読めるなら本体を読む（B-IX-15）。</summary>
    <TestMethod>
    Public Sub KeepsPreviousGenerationAndReadsItWhenMainIsBroken()
        Dim normalizer As New TextNormalizer(True)
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath)
        Dim first As Byte() = File.ReadAllBytes(SnapshotPath)
        Assert.IsFalse(File.Exists(SnapshotPath & ".bak"), "初めての書き込みでは前の世代がない")
        Dim small As New NameIndex(normalizer)
        small.Add(-1, "D:\", EntryFlags.Directory, 0US, 0, 0)
        IndexSnapshot.Write(small, {New SnapshotRoot(0US, "D:\", "h", DateTime.UtcNow, TimeSpan.Zero, 1)}, SnapshotPath)
        CollectionAssert.AreEqual(first, File.ReadAllBytes(SnapshotPath & ".bak"), "前の世代が残る")

        Dim normal As SnapshotLoadResult = IndexSnapshot.ReadWithRecovery(SnapshotPath, normalizer)
        Assert.AreEqual(SnapshotLoadStatus.Loaded, normal.Status)
        Assert.IsFalse(normal.FromBackup)
        Assert.AreEqual(1, normal.Index.Count)

        ' 本体を壊す: 前の世代から始める
        File.WriteAllBytes(SnapshotPath, New Byte() {1, 2, 3})
        Dim recovered As SnapshotLoadResult = IndexSnapshot.ReadWithRecovery(SnapshotPath, normalizer)
        Assert.AreEqual(SnapshotLoadStatus.Loaded, recovered.Status)
        Assert.IsTrue(recovered.FromBackup)
        Assert.IsTrue(recovered.Index.Count > 1)

        ' 前の世代もなければ、捨てたまま
        File.Delete(SnapshotPath & ".bak")
        Dim lost As SnapshotLoadResult = IndexSnapshot.ReadWithRecovery(SnapshotPath, normalizer)
        Assert.AreEqual(SnapshotLoadStatus.Discarded, lost.Status)
    End Sub

    ''' <summary>本体が壊れているときの保存は、壊れた本体を .bak に写さない（良い世代を失わない）。その次の保存からは、前の世代を残す（B-IX-15）。</summary>
    <TestMethod>
    Public Sub DoesNotCopyBrokenMainOverGoodBackup()
        Dim created As New DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath, created)
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath, created)
        Dim good As Byte() = File.ReadAllBytes(SnapshotPath & ".bak")
        File.WriteAllBytes(SnapshotPath, New Byte() {9, 9, 9})
        IndexSnapshot.WriteTemporary(CreateIndex(), Roots(), SnapshotPath, created)
        IndexSnapshot.Commit(SnapshotPath, keepPreviousGeneration:=False)
        CollectionAssert.AreEqual(good, File.ReadAllBytes(SnapshotPath & ".bak"), "良い世代は、壊れた本体で上書きしない")
        Assert.AreEqual(SnapshotLoadStatus.Loaded, IndexSnapshot.Read(SnapshotPath, New TextNormalizer(True)).Status)
        Dim mainNow As Byte() = File.ReadAllBytes(SnapshotPath)
        IndexSnapshot.WriteTemporary(CreateIndex(), Roots(), SnapshotPath, created)
        IndexSnapshot.Commit(SnapshotPath)
        CollectionAssert.AreEqual(mainNow, File.ReadAllBytes(SnapshotPath & ".bak"), "次からは、前の本体を残す")
    End Sub

    ''' <summary>別のプロセスが開いているなど、一時的に読めないときは、読み直す。ずっと読めなければ Failed のまま（B-IX-15）。</summary>
    <TestMethod>
    Public Sub RetriesWhenSnapshotIsTemporarilyLocked()
        Dim normalizer As New TextNormalizer(True)
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath)
        Dim locked As New FileStream(SnapshotPath, FileMode.Open, FileAccess.Read, FileShare.None)
        Try
            Dim release As Threading.Tasks.Task = Threading.Tasks.Task.Run(Sub()
                                               Threading.Thread.Sleep(150)
                                               locked.Dispose()
                                           End Sub)
            Dim result As SnapshotLoadResult = IndexSnapshot.ReadWithRecovery(SnapshotPath, normalizer, 5, TimeSpan.FromMilliseconds(100))
            release.Wait()
            Assert.AreEqual(SnapshotLoadStatus.Loaded, result.Status)
        Finally
            locked.Dispose()
        End Try
        Dim held As New FileStream(SnapshotPath, FileMode.Open, FileAccess.Read, FileShare.None)
        Try
            Dim stuck As SnapshotLoadResult = IndexSnapshot.ReadWithRecovery(SnapshotPath, normalizer, 2, TimeSpan.FromMilliseconds(10))
            Assert.AreEqual(SnapshotLoadStatus.Failed, stuck.Status)
        Finally
            held.Dispose()
        End Try
    End Sub

    Private Shared Iterator Function FailingRoots() As IEnumerable(Of SnapshotRoot)
        Yield New SnapshotRoot(0US, "C:\", "h", DateTime.UtcNow, TimeSpan.Zero, 1)
        Throw New InvalidOperationException("ルートの情報を作れなかった")
    End Function

    ''' <summary>書いたものを読むと、削除済みを除いた同じ木に戻る。検索用の名前・引き当て・パスのキャッシュは、渡した正規化で作り直す（M1-41）。</summary>
    <TestMethod>
    Public Sub ReadsBackWhatWasWritten()
        Dim original As NameIndex = CreateIndex()
        IndexSnapshot.Write(original, Roots(), SnapshotPath, New DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc))
        Dim result As SnapshotLoadResult = IndexSnapshot.Read(SnapshotPath, New TextNormalizer(False))
        Assert.AreEqual(SnapshotLoadStatus.Loaded, result.Status, result.Reason)
        Assert.AreEqual(New DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc), result.CreatedUtc)
        Dim index As NameIndex = result.Index
        Assert.AreEqual(6, index.Count)
        Dim expected As New List(Of String)()
        For i As Integer = 0 To original.Count - 1
            If original.IsDeleted(i) Then Continue For
            expected.Add(original.GetFullPath(i) & "|" & original.GetFlags(i).ToString() & "|" & original.GetRootId(i).ToString(Globalization.CultureInfo.InvariantCulture) & "|" &
                         original.GetSize(i).ToString(Globalization.CultureInfo.InvariantCulture) & "|" & original.GetLastWriteTime(i).ToString(Globalization.CultureInfo.InvariantCulture))
        Next
        For i As Integer = 0 To index.Count - 1
            Assert.AreEqual(expected(i), index.GetFullPath(i) & "|" & index.GetFlags(i).ToString() & "|" & index.GetRootId(i).ToString(Globalization.CultureInfo.InvariantCulture) & "|" &
                            index.GetSize(i).ToString(Globalization.CultureInfo.InvariantCulture) & "|" & index.GetLastWriteTime(i).ToString(Globalization.CultureInfo.InvariantCulture))
            Assert.AreEqual(i, index.FindPath(index.GetFullPath(i)))
        Next
        Assert.AreEqual("テスト" & ChrW(&HD800) & ".md", index.GetName(3), "対になっていないサロゲートもそのまま")
        Assert.AreEqual("テスト" & ChrW(&HD800) & ".md", index.GetNormalizedName(3), "かなの同一視が OFF の正規化で作り直す")
        Assert.AreEqual("c:\docs", index.GetFolderNormalizedPath(1))
        Assert.AreEqual(2, result.Roots.Count)
        Assert.AreEqual(1US, result.Roots(1).RootId)
        Assert.AreEqual("\\nas\share", result.Roots(1).Path)
        Assert.AreEqual("hash-nas", result.Roots(1).ConfigHash)
        Assert.AreEqual(New DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), result.Roots(1).LastScanUtc)
        Assert.AreEqual(TimeSpan.FromMinutes(3), result.Roots(1).ScanDuration)
        Assert.AreEqual(2, result.Roots(1).EntryCount)
        ' 空の索引も読める
        IndexSnapshot.Write(New NameIndex(New TextNormalizer(True)), {}, SnapshotPath)
        Dim empty As SnapshotLoadResult = IndexSnapshot.Read(SnapshotPath, New TextNormalizer(True))
        Assert.AreEqual(SnapshotLoadStatus.Loaded, empty.Status)
        Assert.AreEqual(0, empty.Index.Count)
    End Sub

    <TestMethod>
    Public Sub MissingFileIsNotFound()
        Assert.AreEqual(SnapshotLoadStatus.NotFound, IndexSnapshot.Read(SnapshotPath, New TextNormalizer(True)).Status)
    End Sub

    ''' <summary>チェックサムが合わない・途中で切れている・マジックや形式の版が違うファイルは捨てる。</summary>
    <TestMethod>
    Public Sub DiscardsBrokenFiles()
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath)
        Dim good As Byte() = File.ReadAllBytes(SnapshotPath)

        Dim flipped As Byte() = DirectCast(good.Clone(), Byte())
        flipped(flipped.Length \ 2) = CByte(flipped(flipped.Length \ 2) Xor &HFF)
        AssertDiscarded(flipped, "チェックサム")

        AssertDiscarded(good.Take(good.Length - 10).ToArray(), "チェックサム")
        AssertDiscarded(good.Take(20).ToArray(), "短すぎる")

        ' チェックサムは合っているが、マジック・版が違う
        Dim body As Byte() = good.Take(good.Length - IndexSnapshot.ChecksumLength).ToArray()
        Dim badMagic As Byte() = DirectCast(body.Clone(), Byte())
        badMagic(0) = AscW("Z"c)
        AssertDiscarded(WithChecksum(badMagic), "スナップショットのファイルではない")
        Dim newer As Byte() = DirectCast(body.Clone(), Byte())
        Array.Copy(BitConverter.GetBytes(IndexSnapshot.FormatVersion + 1), 0, newer, 4, 4)
        AssertDiscarded(WithChecksum(newer), "形式の版")
    End Sub

    ''' <summary>チェックサムが合っていても、件数・長さ・親の番号が正しくなければ捨てる（巨大な配列は確保しない）。</summary>
    <TestMethod>
    Public Sub DiscardsInconsistentContent()
        AssertDiscarded(WithChecksum(Body({}, Integer.MaxValue, Nothing)), "エントリの数")
        AssertDiscarded(WithChecksum(Body(Nothing, 0, Nothing, rootCountOverride:=Integer.MaxValue)), "ルートの数")
        AssertDiscarded(WithChecksum(Body({0US, 0US}, 0, Nothing)), "ルートの番号が重なっている")
        AssertDiscarded(WithChecksum(Body({0US}, 1,
            Sub(writer)
                WriteEntry(writer, 5, "C:\")
            End Sub)), "中身が正しくない")
        AssertDiscarded(WithChecksum(Body({0US}, 2,
            Sub(writer)
                WriteEntry(writer, -1, "C:\")
                WriteEntry(writer, 0, "")
            End Sub)), "名前の長さ")
        AssertDiscarded(WithChecksum(Body({0US}, 1,
            Sub(writer)
                WriteEntry(writer, -1, "C:\", nameLengthOverride:=-3)
            End Sub)), "名前の長さ")
        AssertDiscarded(WithChecksum(Body({0US}, 1,
            Sub(writer)
                WriteEntry(writer, -1, "C:\", nameLengthOverride:=Short.MaxValue)
            End Sub)), "名前の長さ")
        AssertDiscarded(WithChecksum(Body({0US}, 1,
            Sub(writer)
                WriteEntry(writer, -1, "c:/not-normalized/")
            End Sub)), "中身が正しくない")
        AssertDiscarded(WithChecksum(Body({0US}, 1,
            Sub(writer)
                WriteEntry(writer, -1, "C:\", rootId:=7US)
            End Sub)), "ルートの情報とエントリが合わない")
        AssertDiscarded(WithChecksum(Body({0US}, 1,
            Sub(writer)
                WriteEntry(writer, -1, "C:\")
                writer.Write(CByte(0))
            End Sub)), "余分なデータ")
        AssertDiscarded(WithChecksum(Body({}, 0, Nothing, createdTicks:=Long.MaxValue)), "日時が正しくない")
    End Sub

    ''' <summary>ほかのプロセスが開いていて読めないときは、捨てずに「読めなかった」にする。</summary>
    <TestMethod>
    Public Sub LockedFileFails()
        IndexSnapshot.Write(CreateIndex(), Roots(), SnapshotPath)
        Using locked As New FileStream(SnapshotPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
            Dim result As SnapshotLoadResult = IndexSnapshot.Read(SnapshotPath, New TextNormalizer(True))
            Assert.AreEqual(SnapshotLoadStatus.Failed, result.Status)
            Assert.IsInstanceOfType(Of IOException)(result.Exception)
        End Using
    End Sub

    Private Sub AssertDiscarded(bytes As Byte(), reason As String)
        Directory.CreateDirectory(Path.GetDirectoryName(SnapshotPath))
        File.WriteAllBytes(SnapshotPath, bytes)
        Dim result As SnapshotLoadResult = IndexSnapshot.Read(SnapshotPath, New TextNormalizer(True))
        Assert.AreEqual(SnapshotLoadStatus.Discarded, result.Status, reason)
        StringAssert.Contains(result.Reason, reason)
        Assert.IsNull(result.Index)
    End Sub

    Private Shared Function WithChecksum(body As Byte()) As Byte()
        Using sha As SHA256 = SHA256.Create()
            Return body.Concat(sha.ComputeHash(body)).ToArray()
        End Using
    End Function

    ''' <summary>
    ''' 見出し・ルートの情報（rootIds の番号で 1 つずつ）・エントリの数を書き、続きを writeEntries で書いた本体（チェックサムなし）。
    ''' rootCountOverride を渡すと、ルートの情報は書かずに、その数だけを書く。
    ''' </summary>
    Private Shared Function Body(rootIds As UShort(), entryCount As Integer, writeEntries As Action(Of BinaryWriter),
                                 Optional rootCountOverride As Integer? = Nothing, Optional createdTicks As Long? = Nothing) As Byte()
        Using stream As New MemoryStream()
            Using writer As New BinaryWriter(stream)
                writer.Write(Encoding.ASCII.GetBytes(IndexSnapshot.MagicText))
                writer.Write(IndexSnapshot.FormatVersion)
                writer.Write(If(createdTicks, DateTime.UtcNow.Ticks))
                If rootCountOverride.HasValue Then
                    writer.Write(rootCountOverride.Value)
                Else
                    writer.Write(rootIds.Length)
                    For Each rootId As UShort In rootIds
                        writer.Write(rootId)
                        writer.Write(0)
                        writer.Write(0)
                        writer.Write(DateTime.UtcNow.Ticks)
                        writer.Write(0L)
                        writer.Write(0)
                    Next
                End If
                writer.Write(entryCount)
                If writeEntries IsNot Nothing Then writeEntries(writer)
                ' 件数の確かめ（残りのバイト数）に引っかからないよう、末尾に余白は足さない
                writer.Flush()
                Return stream.ToArray()
            End Using
        End Using
    End Function

    Private Shared Sub WriteEntry(writer As BinaryWriter, parent As Integer, name As String,
                                  Optional rootId As UShort = 0US, Optional nameLengthOverride As Short? = Nothing)
        writer.Write(parent)
        writer.Write(CUShort(EntryFlags.Directory))
        writer.Write(rootId)
        writer.Write(0L)
        writer.Write(0L)
        writer.Write(If(nameLengthOverride, CShort(name.Length)))
        For Each c As Char In name
            writer.Write(CUShort(AscW(c)))
        Next
    End Sub

    <TestMethod>
    Public Sub RejectsBadArguments()
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() IndexSnapshot.Write(Nothing, Roots(), SnapshotPath))
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() IndexSnapshot.Write(CreateIndex(), Nothing, SnapshotPath))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() IndexSnapshot.Write(CreateIndex(), Roots(), ""))
    End Sub

End Class
