Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Runtime.InteropServices
Imports System.Text

    ''' <summary>
    ''' T11: zip の圧縮と、zip の中を見る・変えるの作りを決める前の確かめ。一時フォルダ（%TEMP%\mdexplorer-t11）の中だけで作って消す。
    ''' 結果は標準出力に出す（RESULTS.md にまとめる）。
    ''' </summary>
    Friend Module Program

        Private _root As String

        ''' <summary>操作の印（引数 1 つ目の 16 進。既定は FOF_NO_UI）。</summary>
        Private _flags As UInteger = Shell.FOF_NO_UI

        <STAThread>
        Public Function Main(args As String()) As Integer
            Console.OutputEncoding = Encoding.UTF8
            If args.Length > 0 Then _flags = Convert.ToUInt32(args(0), 16)
            Console.WriteLine("flags: 0x" & _flags.ToString("X"))
            Console.WriteLine("64bit: " & Environment.Is64BitProcess.ToString() & "  OEM code page: " & Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage.ToString() &
                              "  ANSI code page: " & Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage.ToString())
            _root = Path.Combine(Path.GetTempPath(), "mdexplorer-t11")
            DeleteTree(_root)
            Directory.CreateDirectory(_root)
            Try
                Dim src As String = MakeSources()
                Dim outDir As String = Path.Combine(_root, "out")
                Directory.CreateDirectory(outDir)

                Section("A. シェルで圧縮（空の zip を作って、フォルダ docs をコピー）")
                Dim docsZip As String = Path.Combine(outDir, "docs.zip")
                CreateEmptyZip(docsZip)
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Console.WriteLine("  " & CopyInto({Path.Combine(src, "docs")}, docsZip))
                Console.WriteLine("  時間: " & watch.ElapsedMilliseconds.ToString() & " ms")
                DumpCentralDirectory(docsZip)

                Section("A2. シェルで圧縮（ファイル 2 つ）")
                Dim multiZip As String = Path.Combine(outDir, "multi.zip")
                CreateEmptyZip(multiZip)
                Console.WriteLine("  " & CopyInto({Path.Combine(src, "single.txt"), Path.Combine(src, "データ.txt")}, multiZip))
                DumpCentralDirectory(multiZip)

                Section("B. zip の中の項目をシェルの項目にする")
                For Each inner As String In {"docs", "docs\README.md", "docs\sub\画像.txt", "docs\empty", "docs\.hidden.txt", "docs\nothing.txt"}
                    Dim hr As Integer
                    Dim item As IShellItem = Shell.TryCreateItem(Path.Combine(docsZip, inner), hr)
                    If item Is Nothing Then
                        Console.WriteLine(String.Format("  {0}: hr=0x{1:X8}", inner, hr))
                    Else
                        Console.WriteLine(String.Format("  {0}: ok 属性=0x{1:X8} 解析名={2} ファイルシステムのパス={3}", inner, Shell.Attributes(item),
                                                        Shell.DisplayName(item, Shell.SIGDN_DESKTOPABSOLUTEPARSING), Shell.DisplayName(item, Shell.SIGDN_FILESYSPATH)))
                        Marshal.ReleaseComObject(item)
                    End If
                Next

                Section("C. zip の中を変える（シェル）")
                Console.WriteLine("  削除 docs\README.md: " & ShellOne(Function(op, items) op.DeleteItem(items(0), IntPtr.Zero), Path.Combine(docsZip, "docs\README.md")))
                Console.WriteLine("  名前の変更 docs\sub\画像.txt → 画像2.txt: " & ShellOne(Function(op, items) op.RenameItem(items(0), "画像2.txt", IntPtr.Zero), Path.Combine(docsZip, "docs\sub\画像.txt")))
                Console.WriteLine("  名前の変更 docs\sub（フォルダ）→ sub2: " & ShellOne(Function(op, items) op.RenameItem(items(0), "sub2", IntPtr.Zero), Path.Combine(docsZip, "docs\sub")))
                Console.WriteLine("  中へコピー single.txt → docs\sub2: " & ShellOne(Function(op, items) op.CopyItem(items(0), items(1), Nothing, IntPtr.Zero), Path.Combine(src, "single.txt"), Path.Combine(docsZip, "docs\sub2")))
                Console.WriteLine("  中へコピー（同じ名前。FOF_NO_UI）single.txt → docs\sub2: " & ShellOne(Function(op, items) op.CopyItem(items(0), items(1), Nothing, IntPtr.Zero), Path.Combine(src, "single.txt"), Path.Combine(docsZip, "docs\sub2")))
                Console.WriteLine("  新しいフォルダ docs\新しいフォルダー: " & ShellOne(Function(op, items) op.NewItem(items(0), CUInt(FileAttributes.Directory), "新しいフォルダー", Nothing, IntPtr.Zero), Path.Combine(docsZip, "docs")))
                Console.WriteLine("  新しいファイル docs\新しい.md: " & ShellOne(Function(op, items) op.NewItem(items(0), CUInt(FileAttributes.Normal), "新しい.md", Nothing, IntPtr.Zero), Path.Combine(docsZip, "docs")))
                Console.WriteLine("  中で移す docs\データ? → なし。docs\sub2\single.txt → docs: " & ShellOne(Function(op, items) op.MoveItem(items(0), items(1), Nothing, IntPtr.Zero), Path.Combine(docsZip, "docs\sub2\single.txt"), Path.Combine(docsZip, "docs")))
                DumpCentralDirectory(docsZip)

                Section("D. 取り出す（シェル。zip の中のフォルダを外のフォルダへコピー）")
                Dim extractDir As String = Path.Combine(outDir, "extract")
                Directory.CreateDirectory(extractDir)
                Console.WriteLine("  " & ShellOne(Function(op, items) op.CopyItem(items(0), items(1), Nothing, IntPtr.Zero), Path.Combine(docsZip, "docs"), extractDir))
                For Each entryPath As String In Directory.GetFileSystemEntries(extractDir, "*", SearchOption.AllDirectories)
                    Console.WriteLine("    " & entryPath.Substring(extractDir.Length) & "  " & File.GetAttributes(entryPath).ToString())
                Next

                Section("E. Shift_JIS の名前の zip（UTF-8 の印なし）")
                Dim sjisZip As String = Path.Combine(outDir, "sjis.zip")
                Using archive As ZipArchive = ZipFile.Open(sjisZip, ZipArchiveMode.Create, Encoding.GetEncoding(932))
                    WriteEntry(archive, "日本語.txt", "sjis")
                    WriteEntry(archive, "フォルダ/中.txt", "sjis")
                End Using
                DumpCentralDirectory(sjisZip)
                ListWithEncoding(sjisZip, Nothing, "既定（エンコーディングを渡さない）")
                ListWithEncoding(sjisZip, Encoding.GetEncoding(932), "932")
                ListWithEncoding(docsZip, Encoding.GetEncoding(932), "932 を渡して UTF-8 の印のある zip を読む")
                For Each inner As String In {"日本語.txt", "フォルダ\中.txt", "フォルダ"}
                    Dim hr As Integer
                    Dim item As IShellItem = Shell.TryCreateItem(Path.Combine(sjisZip, inner), hr)
                    Console.WriteLine(String.Format("  シェルの項目 {0}: {1}", inner, If(item Is Nothing, String.Format("hr=0x{0:X8}", hr), "ok")))
                    If item IsNot Nothing Then Marshal.ReleaseComObject(item)
                Next
                Console.WriteLine("  シェルで名前の変更 日本語.txt → 日本語2.txt: " & ShellOne(Function(op, items) op.RenameItem(items(0), "日本語2.txt", IntPtr.Zero), Path.Combine(sjisZip, "日本語.txt")))
                DumpCentralDirectory(sjisZip)

                Section("F. 読んでいる間にシェルで変える")
                Using stream As New FileStream(docsZip, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                    Using archive As New ZipArchive(stream, ZipArchiveMode.Read, leaveOpen:=False)
                        Console.WriteLine("  開いている（FileShare.ReadWrite|Delete）: " & archive.Entries.Count.ToString() & " 項目")
                        Console.WriteLine("  その間にシェルで削除 docs\新しい.md: " & ShellOne(Function(op, items) op.DeleteItem(items(0), IntPtr.Zero), Path.Combine(docsZip, "docs\新しい.md")))
                    End Using
                End Using
                Using archive As ZipArchive = ZipFile.OpenRead(docsZip)
                    Console.WriteLine("  ZipFile.OpenRead（FileShare.Read）で開いている: " & archive.Entries.Count.ToString() & " 項目")
                    Console.WriteLine("  その間にシェルで削除 docs\.hidden.txt: " & ShellOne(Function(op, items) op.DeleteItem(items(0), IntPtr.Zero), Path.Combine(docsZip, "docs\.hidden.txt")))
                End Using
                DumpCentralDirectory(docsZip)

                Section("G. 長いパスの zip（260 文字を超える）")
                Dim longDir As String = Path.Combine(_root, New String("a"c, 100), New String("b"c, 100), New String("c"c, 60))
                Directory.CreateDirectory("\\?\" & longDir)
                Dim longZip As String = Path.Combine(longDir, "long.zip")
                Using stream As New FileStream("\\?\" & longZip, FileMode.CreateNew)
                    Using archive As New ZipArchive(stream, ZipArchiveMode.Create)
                        WriteEntry(archive, "in.txt", "long")
                    End Using
                End Using
                Console.WriteLine("  zip のパスの長さ: " & longZip.Length.ToString())
                For Each candidate As String In {longZip, Path.Combine(longZip, "in.txt"), "\\?\" & Path.Combine(longZip, "in.txt")}
                    Dim hr As Integer
                    Dim item As IShellItem = Shell.TryCreateItem(candidate, hr)
                    Console.WriteLine(String.Format("  シェルの項目（{0} 文字{1}）: {2}", candidate.Length, If(candidate.StartsWith("\\?\"), "・\\?\ 付き", ""), If(item Is Nothing, String.Format("hr=0x{0:X8}", hr), "ok")))
                    If item IsNot Nothing Then Marshal.ReleaseComObject(item)
                Next
                Using stream As New FileStream("\\?\" & longZip, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                    Using archive As New ZipArchive(stream, ZipArchiveMode.Read)
                        Console.WriteLine("  System.IO.Compression で \\?\ 付きで読める: " & archive.Entries.Count.ToString() & " 項目")
                    End Using
                End Using

                Section("H. 速さ（ファイル 2,000 個・各 10KB の文章）")
                Dim many As String = Path.Combine(_root, "many")
                Directory.CreateDirectory(many)
                Dim text As New String("x"c, 10000)
                For i As Integer = 0 To 1999
                    File.WriteAllText(Path.Combine(many, "f" & i.ToString("0000") & ".txt"), i.ToString() & text)
                Next
                Dim shellZip As String = Path.Combine(outDir, "many-shell.zip")
                CreateEmptyZip(shellZip)
                watch.Restart()
                Console.WriteLine("  シェル: " & CopyInto({many}, shellZip) & "  " & watch.ElapsedMilliseconds.ToString() & " ms  " & New FileInfo(shellZip).Length.ToString("N0") & " バイト")
                Dim netZip As String = Path.Combine(outDir, "many-net.zip")
                watch.Restart()
                ZipFile.CreateFromDirectory(many, netZip, CompressionLevel.Optimal, includeBaseDirectory:=True)
                Console.WriteLine("  System.IO.Compression: " & watch.ElapsedMilliseconds.ToString() & " ms  " & New FileInfo(netZip).Length.ToString("N0") & " バイト")
                watch.Restart()
                Using archive As ZipArchive = ZipFile.OpenRead(shellZip)
                    Console.WriteLine("  中を読む（2,000 項目）: " & archive.Entries.Count.ToString() & " 項目  " & watch.ElapsedMilliseconds.ToString() & " ms")
                End Using
                watch.Restart()
                Console.WriteLine("  シェルで 1 つ消す（2,000 項目の zip）: " & ShellOne(Function(op, items) op.DeleteItem(items(0), IntPtr.Zero), Path.Combine(shellZip, "many\f0000.txt")) & "  " & watch.ElapsedMilliseconds.ToString() & " ms")
                Return 0
            Finally
                Console.WriteLine()
                Console.WriteLine("後片付け: " & _root)
                DeleteTree(_root)
            End Try
        End Function

        Private Sub Section(title As String)
            Console.WriteLine()
            Console.WriteLine("== " & title)
        End Sub

        Private Function MakeSources() As String
            Dim src As String = Path.Combine(_root, "src")
            Directory.CreateDirectory(Path.Combine(src, "docs", "sub"))
            Directory.CreateDirectory(Path.Combine(src, "docs", "empty"))
            File.WriteAllText(Path.Combine(src, "docs", "README.md"), "# hello")
            File.WriteAllText(Path.Combine(src, "docs", "日本語の文書.md"), "# 日本語")
            File.WriteAllText(Path.Combine(src, "docs", "sub", "画像.txt"), "画像")
            Dim hidden As String = Path.Combine(src, "docs", ".hidden.txt")
            File.WriteAllText(hidden, "hidden")
            File.SetAttributes(hidden, FileAttributes.Hidden)
            File.WriteAllText(Path.Combine(src, "single.txt"), "single")
            File.WriteAllText(Path.Combine(src, "データ.txt"), "データ")
            Return src
        End Function

        ''' <summary>空の zip（終わりの印だけの 22 バイト。「送る」の圧縮フォルダーと同じ始め方）。</summary>
        Private Sub CreateEmptyZip(path As String)
            Dim bytes(21) As Byte
            bytes(0) = &H50 : bytes(1) = &H4B : bytes(2) = &H5 : bytes(3) = &H6
            File.WriteAllBytes(path, bytes)
        End Sub

        Private Function CopyInto(sources As IEnumerable(Of String), zip As String) As String
            Dim paths As New List(Of String)(sources)
            paths.Add(zip)
            Return ShellRun(Function(op, items)
                                For i As Integer = 0 To items.Count - 2
                                    Dim hr As Integer = op.CopyItem(items(i), items(items.Count - 1), Nothing, IntPtr.Zero)
                                    If hr < 0 Then Return hr
                                Next
                                Return 0
                            End Function, paths)
        End Function

        Private Function ShellOne(build As Func(Of IFileOperation, List(Of IShellItem), Integer), ParamArray paths As String()) As String
            Return ShellRun(build, paths)
        End Function

        Private Function ShellRun(build As Func(Of IFileOperation, List(Of IShellItem), Integer), paths As IEnumerable(Of String)) As String
            Dim items As New List(Of IShellItem)()
            Try
                For Each path As String In paths
                    Dim hr As Integer
                    Dim item As IShellItem = Shell.TryCreateItem(path, hr)
                    If item Is Nothing Then Return String.Format("項目を作れない {0}: hr=0x{1:X8}", path, hr)
                    items.Add(item)
                Next
                Return Shell.Run(_flags, Function(op) build(op, items))
            Finally
                For Each item As IShellItem In items
                    Marshal.ReleaseComObject(item)
                Next
            End Try
        End Function

        Private Sub WriteEntry(archive As ZipArchive, name As String, content As String)
            Dim entry As ZipArchiveEntry = archive.CreateEntry(name)
            Using writer As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                writer.Write(content)
            End Using
        End Sub

        Private Sub ListWithEncoding(zip As String, encoding As Encoding, label As String)
            Using stream As New FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Using archive As New ZipArchive(stream, ZipArchiveMode.Read, False, encoding)
                    Console.WriteLine("  .NET で読む（" & label & "）: " & String.Join(" / ", archive.Entries.Select(Function(entry) entry.FullName)))
                End Using
            End Using
        End Sub

        ''' <summary>中央ディレクトリを読んで、項目ごとの印（UTF-8 の印 = ビット 11）・名前・大きさ・外部属性を出す。</summary>
        Private Sub DumpCentralDirectory(zip As String)
            Dim bytes As Byte() = File.ReadAllBytes(zip)
            Dim eocd As Integer = -1
            For i As Integer = bytes.Length - 22 To 0 Step -1
                If bytes(i) = &H50 AndAlso bytes(i + 1) = &H4B AndAlso bytes(i + 2) = &H5 AndAlso bytes(i + 3) = &H6 Then
                    eocd = i
                    Exit For
                End If
            Next
            If eocd < 0 Then
                Console.WriteLine("  （終わりの印がない）")
                Return
            End If
            Dim count As Integer = BitConverter.ToUInt16(bytes, eocd + 10)
            Dim offset As Integer = CInt(BitConverter.ToUInt32(bytes, eocd + 16))
            Console.WriteLine(String.Format("  {0}: {1:N0} バイト、{2} 項目", IO.Path.GetFileName(zip), bytes.Length, count))
            For n As Integer = 1 To count
                If BitConverter.ToUInt32(bytes, offset) <> &H2014B50UI Then
                    Console.WriteLine("  （中央ディレクトリが壊れている）")
                    Return
                End If
                Dim flags As Integer = BitConverter.ToUInt16(bytes, offset + 8)
                Dim method As Integer = BitConverter.ToUInt16(bytes, offset + 10)
                Dim size As UInteger = BitConverter.ToUInt32(bytes, offset + 24)
                Dim nameLength As Integer = BitConverter.ToUInt16(bytes, offset + 28)
                Dim extraLength As Integer = BitConverter.ToUInt16(bytes, offset + 30)
                Dim commentLength As Integer = BitConverter.ToUInt16(bytes, offset + 32)
                Dim external As UInteger = BitConverter.ToUInt32(bytes, offset + 38)
                Dim utf8 As Boolean = (flags And &H800) <> 0
                Dim name As String = If(utf8, Encoding.UTF8, Encoding.GetEncoding(932)).GetString(bytes, offset + 46, nameLength)
                Console.WriteLine(String.Format("    {0}  UTF-8の印={1} 方式={2} 大きさ={3} 外部属性=0x{4:X8}", name, utf8, method, size, external))
                offset += 46 + nameLength + extraLength + commentLength
            Next
        End Sub

        Private Sub DeleteTree(path As String)
            If Directory.Exists("\\?\" & path) Then Directory.Delete("\\?\" & path, recursive:=True)
        End Sub

    End Module

