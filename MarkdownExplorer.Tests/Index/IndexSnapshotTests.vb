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

    Private Shared Iterator Function FailingRoots() As IEnumerable(Of SnapshotRoot)
        Yield New SnapshotRoot(0US, "C:\", "h", DateTime.UtcNow, TimeSpan.Zero, 1)
        Throw New InvalidOperationException("ルートの情報を作れなかった")
    End Function

    <TestMethod>
    Public Sub RejectsBadArguments()
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() IndexSnapshot.Write(Nothing, Roots(), SnapshotPath))
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() IndexSnapshot.Write(CreateIndex(), Nothing, SnapshotPath))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() IndexSnapshot.Write(CreateIndex(), Roots(), ""))
    End Sub

End Class
