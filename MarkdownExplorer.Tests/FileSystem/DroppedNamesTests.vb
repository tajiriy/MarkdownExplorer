Imports System.Text
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>アプリへのドロップ・貼り付けで作るファイルの名前（02 §5.4。M4-154）。</summary>
<TestClass>
Public Class DroppedNamesTests

    ''' <summary>名前のない画像は、日時の名前の .png（同じ名前があれば「 (2)」）。</summary>
    <TestMethod>
    Public Sub NamesImageByTime()
        Dim time As New DateTime(2026, 12, 12, 9, 5, 7)
        Assert.AreEqual("20261212-090507.png", DroppedNames.ImageName(time))
        Dim existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"20261212-090507.png"}
        Assert.AreEqual("20261212-090507 (2).png", FileNameRules.UniqueFileName(DroppedNames.ImageName(time), AddressOf existing.Contains))
    End Sub

    ''' <summary>ふつうの名前・フォルダを含む名前はそのまま（区切りは「\」）。</summary>
    <TestMethod>
    Public Sub KeepsPlainNames()
        Assert.AreEqual("件名.msg", DroppedNames.ToRelativePath("件名.msg"))
        Assert.AreEqual("folder\sub\a.txt", DroppedNames.ToRelativePath("folder/sub\a.txt"))
        Assert.AreEqual("a\b.txt", DroppedNames.ToRelativePath(".\a\\b.txt"), "「.」と空の部分は除く")
    End Sub

    ''' <summary>使えない文字・制御文字は「_」、前後の空白と末尾のピリオドは除き、Windows が使う名前は前に「_」。</summary>
    <TestMethod>
    Public Sub CleansNames()
        Assert.AreEqual("RE_ 打ち合わせ_ 12_00.msg", DroppedNames.ToRelativePath("RE: 打ち合わせ? 12:00.msg"))
        Assert.AreEqual("a_b_c_d_e_f.txt", DroppedNames.ToRelativePath("a*b""c<d>e|f.txt"))
        Assert.AreEqual("a_b.txt", DroppedNames.ToRelativePath("a" & ChrW(9) & "b.txt"))
        Assert.AreEqual("名前", DroppedNames.ToRelativePath("  名前. "))
        Assert.AreEqual("_CON.txt", DroppedNames.ToRelativePath("CON.txt"))
        Assert.AreEqual("sub\_nul", DroppedNames.ToRelativePath("sub\nul"))
        Assert.AreEqual("_COM1.txt", DroppedNames.ToRelativePath("COM1.txt"))
        Assert.AreEqual("_lpt9", DroppedNames.ToRelativePath("lpt9"))
    End Sub

    ''' <summary>英字 1 文字と「:」で始まる名前（件名の「R: 」など）は、「:」を「_」にして通す（「:」を残さないので、ドライブを指せない）。</summary>
    <TestMethod>
    Public Sub KeepsNamesStartingWithLetterAndColon()
        Assert.AreEqual("R_ 件名.msg", DroppedNames.ToRelativePath("R: 件名.msg"))
        Assert.AreEqual("C_evil.txt", DroppedNames.ToRelativePath("C:evil.txt"))
        Assert.AreEqual("C_", DroppedNames.ToRelativePath("C:"))
        Assert.AreEqual("A_ x\b.txt", DroppedNames.ToRelativePath("A: x\b.txt"))
    End Sub

    ''' <summary>入る先の外を指す名前・空の名前は落とさない。</summary>
    <TestMethod>
    Public Sub RejectsEscapingNames()
        Assert.IsNull(DroppedNames.ToRelativePath("..\evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("a\..\..\evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("a/ .. /evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("C:\Windows\evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("C:/Windows/evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("\evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("\\server\share\evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("\\?\C:\evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath("/evil.txt"))
        Assert.IsNull(DroppedNames.ToRelativePath(Nothing))
        Assert.IsNull(DroppedNames.ToRelativePath(".\."))
    End Sub

    ''' <summary>整えると空になる名前・部分は「無題」（件名のないメールなど）。</summary>
    <TestMethod>
    Public Sub NamesEmptyAsUntitled()
        Assert.AreEqual("無題", DroppedNames.ToRelativePath("  "))
        Assert.AreEqual("無題", DroppedNames.ToRelativePath("..."))
        Assert.AreEqual("a\無題", DroppedNames.ToRelativePath("a\ . "))
        Assert.AreEqual(".msg", DroppedNames.ToRelativePath(".msg"), "「.」で始まるだけの名前はそのまま")
    End Sub

    ''' <summary>「<名前>:Zone.Identifier」の項目は、その名前の印。</summary>
    <TestMethod>
    Public Sub FindsZoneIdentifierOwner()
        Assert.AreEqual("image.png", DroppedNames.ZoneIdentifierOwner("image.png:Zone.Identifier"))
        Assert.AreEqual("a\b.url", DroppedNames.ZoneIdentifierOwner("a\b.url:zone.identifier"))
        Assert.IsNull(DroppedNames.ZoneIdentifierOwner("image.png"))
        Assert.IsNull(DroppedNames.ZoneIdentifierOwner(":Zone.Identifier"))
        Assert.IsNull(DroppedNames.ZoneIdentifierOwner(Nothing))
    End Sub

    ''' <summary>フルパスが長すぎる名前は、拡張子を残して縮める。</summary>
    <TestMethod>
    Public Sub FitsNameIntoPathLimit()
        Dim folder As String = "C:\" & New String("f"c, 40)
        Assert.AreEqual("short.msg", DroppedNames.FitName(folder, "short.msg", 260))
        Dim fitted As String = DroppedNames.FitName(folder & "\", New String("あ"c, 300) & ".msg", 260)
        Assert.AreEqual(260, (folder & "\" & fitted).Length)
        StringAssert.EndsWith(fitted, ".msg")
        Assert.AreEqual("ab.txt", DroppedNames.FitName("C:\x", "ab cd.txt", 12), "縮めた末尾の空白は除く")
        Assert.IsNull(DroppedNames.FitName("C:\x", "abc.txt", 9), "拡張子も入らない")
        Assert.AreEqual("_CO.msg", DroppedNames.FitName("C:\x", "CONSOLE.msg", 12), "縮めて Windows が使う名前になれば、前に「_」")
        Assert.AreEqual("a.txt", DroppedNames.FitName("C:\x", "a" & Surrogates(3) & ".txt", 11), "代理ペアの途中で切らない")
    End Sub

    ''' <summary>長すぎる名前は、拡張子を残して 255 文字に縮める（代理ペアの途中で切らない）。</summary>
    <TestMethod>
    Public Sub ShortensLongNames()
        Dim name As String = DroppedNames.ToRelativePath(New String("あ"c, 300) & ".msg")
        Assert.AreEqual(FileNameRules.MaxLength, name.Length)
        StringAssert.EndsWith(name, ".msg")
        ' 代理ペアだけの名前で、切る位置（255 − 4 = 251 文字目）が代理ペアの間に来る
        Dim paired As String = DroppedNames.ToRelativePath(Surrogates(200) & ".msg")
        Assert.AreEqual(FileNameRules.MaxLength - 1, paired.Length)
        Assert.IsFalse(Char.IsHighSurrogate(paired(paired.Length - 5)), "上位の代理だけを残さない")
        StringAssert.EndsWith(paired, ".msg")
    End Sub

    ''' <summary>代理ペアの文字（𠮷）を count 個並べた文字列。</summary>
    Private Shared Function Surrogates(count As Integer) As String
        Return String.Concat(Enumerable.Repeat(Char.ConvertFromUtf32(&H20BB7), count))
    End Function

    ''' <summary>FILEGROUPDESCRIPTORW を読む（名前・フォルダ・大きさ。名前の空な項目は除き、番号は元のまま）。</summary>
    <TestMethod>
    Public Sub ParsesUnicodeDescriptor()
        Dim bytes As Byte() = Descriptor(Nothing,
            Entry("メール.msg", &H40UI, 0, 12345L),
            Entry("", 0UI, 0, 0L),
            Entry("folder", &H4UI, &H10, 0L),
            Entry("big.bin", &H44UI, &H20, 5L * 1024 * 1024 * 1024))
        Dim entries As List(Of DroppedEntry) = DroppedNames.ParseDescriptor(bytes, Nothing)
        Assert.AreEqual(3, entries.Count)
        Assert.AreEqual("メール.msg", entries(0).Name)
        Assert.AreEqual(0, entries(0).Index)
        Assert.AreEqual(12345L, entries(0).Size)
        Assert.IsFalse(entries(0).IsFolder)
        Assert.AreEqual("folder", entries(1).Name)
        Assert.AreEqual(2, entries(1).Index)
        Assert.IsTrue(entries(1).IsFolder)
        Assert.IsNull(entries(1).Size)
        Assert.AreEqual(5L * 1024 * 1024 * 1024, entries(2).Size)
        Assert.IsFalse(entries(2).IsFolder, "ふつうのファイルの属性")
    End Sub

    ''' <summary>FILEGROUPDESCRIPTORA は、渡した文字コードで名前を読む。</summary>
    <TestMethod>
    Public Sub ParsesAnsiDescriptor()
        Dim shiftJis As Encoding = CodePagesEncoding(932)
        Dim bytes As Byte() = Descriptor(shiftJis, Entry("添付.txt", &H40UI, 0, 3L))
        Dim entries As List(Of DroppedEntry) = DroppedNames.ParseDescriptor(bytes, shiftJis)
        Assert.AreEqual(1, entries.Count)
        Assert.AreEqual("添付.txt", entries(0).Name)
        Assert.AreEqual(3L, entries(0).Size)
    End Sub

    ''' <summary>数より短いデータは、読めた所まで。4 バイトに満たなければ空。</summary>
    <TestMethod>
    Public Sub ToleratesShortDescriptor()
        Dim bytes As Byte() = Descriptor(Nothing, Entry("a.txt", 0UI, 0, 0L), Entry("b.txt", 0UI, 0, 0L))
        Array.Resize(bytes, bytes.Length - 10)
        Dim entries As List(Of DroppedEntry) = DroppedNames.ParseDescriptor(bytes, Nothing)
        Assert.AreEqual(1, entries.Count)
        Assert.AreEqual("a.txt", entries(0).Name)
        Assert.AreEqual(0, DroppedNames.ParseDescriptor(New Byte() {1, 0}, Nothing).Count)
        BitConverter.GetBytes(Integer.MaxValue).CopyTo(bytes, 0)
        Assert.AreEqual(1, DroppedNames.ParseDescriptor(bytes, Nothing).Count, "数が大きすぎても、読めた所まで")
    End Sub

    ''' <summary>上の 32 ビットの最上位が立つ大きさは、負にせず大きさ不明。</summary>
    <TestMethod>
    Public Sub TreatsHugeSizeAsUnknown()
        Dim bytes As Byte() = Descriptor(Nothing, Entry("a.bin", &H40UI, 0, 1L))
        BitConverter.GetBytes(&H80000000UI).CopyTo(bytes, 4 + 64)
        Dim entries As List(Of DroppedEntry) = DroppedNames.ParseDescriptor(bytes, Nothing)
        Assert.AreEqual(1, entries.Count)
        Assert.IsNull(entries(0).Size)
    End Sub

    Private Structure TestEntry
        Public Name As String
        Public Flags As UInteger
        Public Attributes As Integer
        Public Size As Long
    End Structure

    Private Shared Function Entry(name As String, flags As UInteger, attributes As Integer, size As Long) As TestEntry
        Return New TestEntry With {.Name = name, .Flags = flags, .Attributes = attributes, .Size = size}
    End Function

    ''' <summary>FILEGROUPDESCRIPTOR の形のバイト列（ansi が Nothing なら W）。</summary>
    Private Shared Function Descriptor(ansi As Encoding, ParamArray entries As TestEntry()) As Byte()
        Dim size As Integer = If(ansi Is Nothing, DroppedNames.DescriptorSizeUnicode, DroppedNames.DescriptorSizeAnsi)
        Dim bytes(4 + size * entries.Length - 1) As Byte
        BitConverter.GetBytes(entries.Length).CopyTo(bytes, 0)
        For index As Integer = 0 To entries.Length - 1
            Dim offset As Integer = 4 + size * index
            Dim item As TestEntry = entries(index)
            BitConverter.GetBytes(item.Flags).CopyTo(bytes, offset)
            BitConverter.GetBytes(item.Attributes).CopyTo(bytes, offset + 36)
            BitConverter.GetBytes(CUInt(item.Size >> 32)).CopyTo(bytes, offset + 64)
            BitConverter.GetBytes(CUInt(item.Size And &HFFFFFFFFL)).CopyTo(bytes, offset + 68)
            Dim name As Byte() = If(ansi Is Nothing, Encoding.Unicode.GetBytes(item.Name), ansi.GetBytes(item.Name))
            name.CopyTo(bytes, offset + 72)
        Next
        Return bytes
    End Function

    ''' <summary>コードページの文字コード（net48 はそのまま使える）。</summary>
    Private Shared Function CodePagesEncoding(codePage As Integer) As Encoding
        Return Encoding.GetEncoding(codePage)
    End Function

End Class
