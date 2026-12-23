Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.Archives
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' zip の目録の読み取りのファジング（T-05。M4-339）。正しい zip のバイトを、種を固定した乱数で壊し（1 バイトの書き換え・切り詰め・長さや件数の欄の水増し）、
''' <see cref="ZipCatalog"/> が「正しく読む」か「想定内の例外（<see cref="InvalidDataException"/>。アプリが握る型）で断る」のどちらかで終わることを見る。
''' 想定外の例外（IndexOutOfRange・Overflow・OutOfMemory など）や、終わらない読み取りは、種・手順・入力を失敗の文に出す。
''' </summary>
<TestClass>
Public Class ZipCatalogFuzzTests

    Private Const CasesPerBase As Integer = 4000
    Private Shared ReadOnly ShiftJis As Encoding = Encoding.GetEncoding(932)

    ''' <summary>.NET の ZipArchive で作った、フォルダ・日本語の名前・圧縮した項目を含む zip。</summary>
    Private Shared Function DotNetZip() As Byte()
        Using memory As New MemoryStream()
            Using archive As New ZipArchive(memory, ZipArchiveMode.Create, True)
                archive.CreateEntry("docs/")
                For Each name As String In {"README.md", "docs/guide.md", "docs/深い/メモ.md", "a/b/c/d.txt"}
                    Dim entry As ZipArchiveEntry = archive.CreateEntry(name)
                    Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                        writer.Write(String.Join(vbLf, Enumerable.Repeat("行 " & name, 50)))
                    End Using
                Next
            End Using
            Return memory.ToArray()
        End Using
    End Function

    ''' <summary>zip64・コメント・データ記述子・拡張を含む、手で組んだ zip。</summary>
    Private Shared Function RawVariant(zip64 As Boolean) As Byte()
        Dim raw As New RawZip() With {.Zip64 = zip64, .Comment = Encoding.ASCII.GetBytes("comment")}
        raw.Add("a.md", "# a")
        raw.Add("dir/")
        raw.Add("dir/b.md", "bb", dosTime:=&H1234, dosDate:=&H4C21)
        raw.AddRaw(ShiftJis.GetBytes("日本語.txt"), Encoding.ASCII.GetBytes("legacy"), 0, ZipEntryInfo.MethodStored, dataDescriptor:=True)
        raw.AddRaw(Encoding.UTF8.GetBytes("ext.md"), Encoding.ASCII.GetBytes("x"), ZipEntryInfo.FlagUtf8, ZipEntryInfo.MethodStored,
                   localExtra:=RawZip.Extra(&H5455, New Byte() {1, 2, 3, 4, 5}), centralExtra:=RawZip.Extra(&H5455, New Byte() {1, 2, 3, 4, 5}))
        Return raw.Build()
    End Function

    ''' <summary>目録（中央ディレクトリ・終わりの印）のあたり。ここを重く壊す。</summary>
    Private Shared Function TailStart(bytes As Byte()) As Integer
        Return Math.Max(0, bytes.Length - 600)
    End Function

    ''' <summary>種ごとに壊したバイト列と、壊し方の説明。</summary>
    Private Shared Function Mutate(source As Byte(), seed As Integer, ByRef description As String) As Byte()
        Dim random As New Random(seed)
        Dim bytes As Byte() = CType(source.Clone(), Byte())
        Select Case random.Next(5)
            Case 0
                ' 1 バイトの書き換え（目録のあたりを重く）
                Dim position As Integer = If(random.Next(4) > 0, random.Next(TailStart(bytes), bytes.Length), random.Next(bytes.Length))
                bytes(position) = CByte(random.Next(256))
                description = "1 バイトの書き換え 位置 " & position & " → " & bytes(position)
            Case 1
                ' 切り詰め
                Dim length As Integer = random.Next(0, bytes.Length)
                Array.Resize(bytes, length)
                description = "切り詰め 長さ " & length
            Case 2
                ' 長さ・件数・位置の欄を水増し（2 バイトか 4 バイトを、大きな値に）
                Dim position As Integer = random.Next(TailStart(bytes), bytes.Length - 4)
                Dim big As Byte() = {&HFF, &HFF, &HFF, &H7F}
                Dim value As Byte() = If(random.Next(2) = 0, New Byte() {&HFF, &HFF, &HFF, &HFF}, big)
                Dim width As Integer = If(random.Next(2) = 0, 2, 4)
                Buffer.BlockCopy(value, 0, bytes, position, width)
                description = "欄の水増し 位置 " & position & " 幅 " & width & " 値 " & BitConverter.ToString(value, 0, width)
            Case 3
                ' 数バイトをまとめて書き換え
                Dim count As Integer = random.Next(2, 9)
                Dim position As Integer = random.Next(TailStart(bytes), bytes.Length - count)
                For i As Integer = 0 To count - 1
                    bytes(position + i) = CByte(random.Next(256))
                Next
                description = count & " バイトの書き換え 位置 " & position
            Case Else
                ' 終わりに余計なバイトを足す（コメントの長さとずれる）
                Dim extra As Integer = random.Next(1, 40)
                Dim longer(bytes.Length + extra - 1) As Byte
                Buffer.BlockCopy(bytes, 0, longer, 0, bytes.Length)
                For i As Integer = 0 To extra - 1
                    longer(bytes.Length + i) = CByte(random.Next(256))
                Next
                bytes = longer
                description = "終わりに " & extra & " バイト足す"
        End Select
        Return bytes
    End Function

    ''' <summary>読めた目録を使う（一覧・探索）。ここで想定外の例外が出ないことも見る。</summary>
    Private Shared Sub UseCatalog(catalog As ZipCatalog)
        Dim unused As IReadOnlyList(Of ZipEntryInfo) = catalog.EntriesUnder("")
        catalog.FolderExists("docs")
        catalog.FindFile("README.md")
        Dim fingerprint As String = catalog.Fingerprint
        If fingerprint Is Nothing Then Throw New InvalidOperationException("指紋がない")
    End Sub

    Private Shared Sub RunFuzz(name As String, source As Byte(), firstSeed As Integer)
        Dim failures As New List(Of String)()
        Dim current As String = "(開始前)"
        Dim finished As Boolean = False
        Dim worker As Task = Task.Run(
            Sub()
                For i As Integer = 0 To CasesPerBase - 1
                    Dim seed As Integer = firstSeed + i
                    Dim description As String = Nothing
                    Dim bytes As Byte() = Mutate(source, seed, description)
                    current = name & " 種 " & seed & "（" & description & "）"
                    Try
                        Using stream As New MemoryStream(bytes)
                            UseCatalog(ZipCatalog.Read(stream, ShiftJis))
                        End Using
                    Catch ex As InvalidDataException
                        ' 想定内（壊れた zip は断る）
                    Catch ex As Exception
                        If failures.Count < 10 Then failures.Add(current & ": " & ex.GetType().FullName & ": " & ex.Message & vbLf & ex.StackTrace)
                    End Try
                Next
                finished = True
            End Sub)
        If Not worker.Wait(TimeSpan.FromSeconds(120)) Then Assert.Fail("終わらない読み取り（無限ループか極端な遅さ）: " & current)
        Assert.IsTrue(finished)
        Assert.AreEqual(0, failures.Count, name & ": 想定外の例外が出た入力（最初の " & failures.Count & " 件）:" & vbLf & String.Join(vbLf & "-----" & vbLf, failures))
    End Sub

    ''' <summary>壊し方が働いていること: 読めるものも断られるものもある（どちらか一方だけなら、確かめていない）。</summary>
    <TestMethod>
    Public Sub MutationsProduceBothReadableAndRejectedZips()
        Dim source As Byte() = DotNetZip()
        Dim read As Integer = 0
        Dim rejected As Integer = 0
        For seed As Integer = 1 To 500
            Dim description As String = Nothing
            Try
                Using stream As New MemoryStream(Mutate(source, seed, description))
                    ZipCatalog.Read(stream, ShiftJis)
                End Using
                read += 1
            Catch ex As InvalidDataException
                rejected += 1
            End Try
        Next
        Assert.IsTrue(read > 20, "読めた: " & read)
        Assert.IsTrue(rejected > 20, "断られた: " & rejected)
    End Sub

    ''' <summary>基準: 壊さない zip は、どれも正しく読める。</summary>
    <TestMethod>
    Public Sub UnmutatedBaseZipsAreReadable()
        For Each bytes As Byte() In {DotNetZip(), RawVariant(False), RawVariant(True)}
            Using stream As New MemoryStream(bytes)
                Assert.IsTrue(ZipCatalog.Read(stream, ShiftJis).Entries.Count > 0)
            End Using
        Next
    End Sub

    <TestMethod>
    Public Sub FuzzDotNetZipCatalog()
        RunFuzz("dotnet", DotNetZip(), 1000)
    End Sub

    <TestMethod>
    Public Sub FuzzRawZipCatalog()
        RunFuzz("raw", RawVariant(False), 100000)
    End Sub

    <TestMethod>
    Public Sub FuzzRawZip64Catalog()
        RunFuzz("raw64", RawVariant(True), 200000)
    End Sub

End Class
