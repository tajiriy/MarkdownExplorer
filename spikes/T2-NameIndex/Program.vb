Imports System.Globalization

''' <summary>
''' T2・T3 のスパイク（名前索引）のエントリポイント。
''' 使い方: T2-NameIndex.exe enum &lt;フォルダ&gt; [スレッド数]
''' </summary>
Friend Module Program

    Friend Function Main(args As String()) As Integer
        Console.WriteLine("T2-NameIndex / {0} / CLR {1}", If(Environment.Is64BitProcess, "64bit", "32bit"), Environment.Version)

        If args.Length < 2 OrElse args(0) <> "enum" Then
            Console.WriteLine("使い方: T2-NameIndex.exe enum <フォルダ> [スレッド数（既定 1）]")
            Return 2
        End If

        Dim root As String = args(1)
        Dim threads As Integer = 1
        If args.Length >= 3 Then threads = Integer.Parse(args(2), CultureInfo.InvariantCulture)
        If threads < 1 Then
            Console.WriteLine("スレッド数は 1 以上にしてください。")
            Return 2
        End If

        Dim enumerator As New TreeEnumerator()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        enumerator.Run(root, threads)
        watch.Stop()

        Console.WriteLine("対象:         {0}", root)
        Console.WriteLine("スレッド数:   {0}", threads)
        Console.WriteLine("所要時間:     {0:N0} ms", watch.ElapsedMilliseconds)
        Console.WriteLine("ファイル:     {0:N0}", enumerator.Files)
        Console.WriteLine("フォルダ:     {0:N0}（うち再解析ポイントで降りなかったもの {1:N0}）", enumerator.Directories, enumerator.ReparsePoints)
        Console.WriteLine("合計:         {0:N0}", enumerator.Files + enumerator.Directories)
        Console.WriteLine("長いパス:     {0:N0}（{1} 文字以上。最長 {2} 文字）", enumerator.LongPaths, 260, enumerator.MaxPathLength)
        For Each pair As KeyValuePair(Of Integer, Integer) In enumerator.Errors
            Console.WriteLine("列挙できなかったフォルダ: エラー {0} が {1:N0} 件", pair.Key, pair.Value)
        Next
        Return 0
    End Function

End Module
