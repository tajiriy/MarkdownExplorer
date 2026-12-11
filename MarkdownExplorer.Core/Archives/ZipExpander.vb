Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Archives

    ''' <summary>すべて展開・コピーで取り出さない項目のわけ（02 §5.6 の「取り出しの決まり」）。並びは知らせに出す順。</summary>
    Public Enum ZipSkipReason
        ''' <summary>zip の外を指すパス（<c>..</c>・絶対パス・ドライブ名）。</summary>
        OutsidePath
        ''' <summary>Windows で使えない名前（使えない文字・Windows が使う名前・末尾のピリオドや空白）。</summary>
        InvalidName
        ''' <summary>Windows のパスとして、前の項目と重なる（大文字小文字だけが違う・同じ名前のフォルダがある）。</summary>
        Overlapping
        ''' <summary>パスワード付き（暗号化）。</summary>
        Encrypted
        ''' <summary>対応していない圧縮方式。</summary>
        UnsupportedMethod
    End Enum

    ''' <summary>取り出すファイル 1 つ（目録の項目と、取り出す先のフォルダからの相対パス）。</summary>
    Public NotInheritable Class ZipExpansionFile

        Friend Sub New(entry As ZipEntryInfo, relativePath As String)
            Me.Entry = entry
            Me.RelativePath = relativePath
        End Sub

        ''' <summary>目録の項目。</summary>
        Public ReadOnly Property Entry As ZipEntryInfo

        ''' <summary>取り出す先のフォルダからの相対パス（区切りは <c>\</c>）。</summary>
        Public ReadOnly Property RelativePath As String

    End Class

    ''' <summary>すべて展開・コピーで取り出すものの計画（<see cref="ZipExpander.PlanAll"/>・<see cref="ZipExpander.PlanItems"/>）。</summary>
    Public NotInheritable Class ZipExpansionPlan

        Private ReadOnly _skipped As Dictionary(Of ZipSkipReason, Integer)

        Friend Sub New(folders As List(Of String), files As List(Of ZipExpansionFile), skipped As Dictionary(Of ZipSkipReason, Integer), topLevel As List(Of String))
            Me.Folders = folders
            Me.Files = files
            _skipped = skipped
            Me.TopLevel = topLevel
            TotalBytes = files.Sum(Function(file) file.Entry.UncompressedSize)
            SkippedTotal = skipped.Values.Sum()
        End Sub

        ''' <summary>作るフォルダ（相対パス。区切りは <c>\</c>。浅い順。空のフォルダと、ファイルを置くフォルダのすべて）。</summary>
        Public ReadOnly Property Folders As IReadOnlyList(Of String)

        ''' <summary>取り出すファイル（目録の順）。</summary>
        Public ReadOnly Property Files As IReadOnlyList(Of ZipExpansionFile)

        ''' <summary>
        ''' 選んだ項目のうち、取り出すもの（<see cref="ZipExpander.PlanItems"/>・<see cref="ZipExpander.PlanPaths"/> で渡した項目の名前のうち、フォルダか
        ''' 取り出すファイルになったもの。渡した順）。<see cref="ZipExpander.PlanAll"/> では空。
        ''' </summary>
        Public ReadOnly Property TopLevel As IReadOnlyList(Of String)

        ''' <summary>取り出すファイルの展開後の大きさの合計（バイト）。</summary>
        Public ReadOnly Property TotalBytes As Long

        ''' <summary>取り出さない項目の数（わけのすべて）。</summary>
        Public ReadOnly Property SkippedTotal As Integer

        ''' <summary>reason で取り出さない項目の数。</summary>
        Public Function SkippedCount(reason As ZipSkipReason) As Integer
            Dim count As Integer
            Return If(_skipped.TryGetValue(reason, count), count, 0)
        End Function

    End Class

    ''' <summary>
    ''' zip の中の項目をまとめて取り出す（すべて展開・zip の中の項目のコピー。02 §5.6。04 §15。M4-109）。目録から計画を作り（取り出せない項目・重なる項目の
    ''' 2 つ目を除く）、1 つずつ <see cref="ZipExtractor"/> で取り出す。取り消し・失敗では、取り出す先のフォルダを消す。ファイルに触れるので、UI スレッドから
    ''' 呼ばない。
    ''' </summary>
    Public NotInheritable Class ZipExpander

        ''' <summary>zip の名前から展開するフォルダの名前を決められないとき（名前が「.zip」だけなど）の名前。</summary>
        Public Const FallbackFolderName As String = "展開"

        ''' <summary>展開するフォルダの名前に「 (2)」…を付けて試す回数の上限。</summary>
        Private Const MaxFolderNumber As Integer = 1000

        ''' <summary>進み具合を知らせる間隔（ミリ秒）。</summary>
        Private Const ReportIntervalMilliseconds As Long = 100

        Private ReadOnly _log As ILog

        Public Sub New(log As ILog)
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            _log = log
        End Sub

        ''' <summary>
        ''' zip の名前（<c>a.zip</c>）から、すべて展開で作るフォルダの名前（<c>a</c>）を決める。末尾のピリオド・空白は除き、Windows で使えない名前になるとき
        ''' （空・Windows が使う名前）は <see cref="FallbackFolderName"/>。
        ''' </summary>
        Public Shared Function FolderNameFor(zipName As String) As String
            If zipName Is Nothing Then Throw New ArgumentNullException(NameOf(zipName))
            Dim name As String = zipName
            If name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then name = name.Substring(0, name.Length - 4)
            name = name.TrimEnd("."c, " "c)
            If name.Length = 0 OrElse FileNameRules.Check(name) <> FileNameProblem.None Then Return FallbackFolderName
            Return name
        End Function

        ''' <summary>catalog のすべての項目を取り出す計画（すべて展開）。相対パスは zip の根から。</summary>
        Public Shared Function PlanAll(catalog As ZipCatalog) As ZipExpansionPlan
            If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
            Return Plan(catalog, Function(innerPath) RelativeTo(innerPath, ""), Nothing, New Dictionary(Of ZipSkipReason, Integer)())
        End Function

        ''' <summary>
        ''' catalog の中のフォルダ parentInner（中のパス。根は空）の直下の、名前が names の項目（フォルダならその配下も）を取り出す計画（zip の中の項目の
        ''' コピー）。相対パスは parentInner から（<c>docs\a.md</c> なら、parentInner の直下の <c>docs</c> の中の <c>a.md</c>）。
        ''' </summary>
        Public Shared Function PlanItems(catalog As ZipCatalog, parentInner As String, names As IEnumerable(Of String)) As ZipExpansionPlan
            If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
            If names Is Nothing Then Throw New ArgumentNullException(NameOf(names))
            Dim basePrefix As String = ArchivePath.NormalizeInner(parentInner)
            Dim selected As List(Of String) = names.ToList()
            Dim selectedSet As New HashSet(Of String)(selected, StringComparer.OrdinalIgnoreCase)
            Return Plan(catalog,
                        Function(innerPath)
                            Dim relative As String = RelativeTo(innerPath, basePrefix)
                            If relative Is Nothing OrElse Not selectedSet.Contains(relative.Split("/"c)(0)) Then Return Nothing
                            Return relative
                        End Function,
                        selected.Select(Function(name) Tuple.Create(InnerOf(basePrefix, name), name)).ToList(), New Dictionary(Of ZipSkipReason, Integer)())
        End Function

        ''' <summary>
        ''' catalog の中の項目 innerPaths（中のパス。別々のフォルダにあってもよい。フォルダならその配下も）を、それぞれの名前で取り出す計画（検索結果の行からの
        ''' zip の中の項目のコピー。02 §5.6。M4-112）。相対パスは項目の名前から（<c>docs/sub</c> を選べば <c>sub\b.md</c>）。名前が前の項目と同じ（大文字小文字は
        ''' 区別しない）項目は、取り出す先で重なるので、重なる項目として除く（1 つと数える）。選んだ項目の中の項目を一緒に選んだときは、外側の項目として取り出す
        ''' （中の項目の名前は押さえないので、渡した順によらず、ほかのフォルダの同じ名前の項目と重ならない）。根（空のパス）と、同じパスの 2 つ目は無視する。
        ''' </summary>
        Public Shared Function PlanPaths(catalog As ZipCatalog, innerPaths As IEnumerable(Of String)) As ZipExpansionPlan
            If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
            If innerPaths Is Nothing Then Throw New ArgumentNullException(NameOf(innerPaths))
            Dim skipped As New Dictionary(Of ZipSkipReason, Integer)()
            Dim names As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim taken As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim selected As New List(Of Tuple(Of String, String))()
            Dim given As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim ordered As New List(Of String)()
            For Each path As String In innerPaths
                Dim inner As String = ArchivePath.NormalizeInner(path)
                If inner.Length > 0 AndAlso given.Add(inner) Then ordered.Add(inner)
            Next
            For Each inner As String In ordered
                ' 選んだ項目の中の項目は、外側の項目として取り出す（名前を押さえない）
                If HasGivenAncestor(inner, given) Then Continue For
                Dim name As String = inner.Substring(inner.LastIndexOf("/"c) + 1)
                If Not taken.Add(name) Then
                    ' 別のフォルダの同じ名前の項目（取り出す先で重なる）
                    AddSkip(skipped, ZipSkipReason.Overlapping)
                    Continue For
                End If
                names.Add(inner, name)
                selected.Add(Tuple.Create(inner, name))
            Next
            Return Plan(catalog, Function(innerPath) RelativeToSelected(innerPath, names), selected, skipped)
        End Function

        ''' <summary>中のパス innerPath の上のフォルダ（自身は除く）が given にあるか（大文字小文字は given の比べ方）。</summary>
        Private Shared Function HasGivenAncestor(innerPath As String, given As HashSet(Of String)) As Boolean
            Dim cut As Integer = innerPath.IndexOf("/"c)
            While cut >= 0
                If given.Contains(innerPath.Substring(0, cut)) Then Return True
                cut = innerPath.IndexOf("/"c, cut + 1)
            End While
            Return False
        End Function

        ''' <summary>
        ''' 計画を作る。目録の項目を relativeOf（中のパスから、取り出す先の相対パス。取り出さない項目は Nothing）で絞り、取り出せない項目を数えて skipped に
        ''' 足して除く。selected（選んだ項目の中のパスと名前。Nothing ならすべて）のフォルダは、中に取り出すものがなくても作る。同じ相対パス（大文字小文字は
        ''' 区別しない）の 2 つ目のファイルと、フォルダと同じパスのファイルは、重なる項目として除く（目録の一覧と同じく、フォルダを先にする）。
        ''' </summary>
        Private Shared Function Plan(catalog As ZipCatalog, relativeOf As Func(Of String, String), selected As List(Of Tuple(Of String, String)),
                                     skipped As Dictionary(Of ZipSkipReason, Integer)) As ZipExpansionPlan
            Dim candidates As New List(Of Tuple(Of ZipEntryInfo, String))()
            For Each entry As ZipEntryInfo In catalog.Entries
                Dim relative As String = relativeOf(entry.InnerPath)
                If relative Is Nothing Then Continue For
                Dim problem As ZipExtractProblem = ZipExtractor.CheckEntry(entry)
                If problem <> ZipExtractProblem.None Then
                    AddSkip(skipped, ReasonOf(problem))
                    Continue For
                End If
                candidates.Add(Tuple.Create(entry, relative))
            Next
            ' 作るフォルダ: フォルダの項目と、ファイルの途中のフォルダ。選んだフォルダは、中に取り出すものがなくても作る
            Dim folders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each candidate As Tuple(Of ZipEntryInfo, String) In candidates
                Dim parts As String() = candidate.Item2.Split("/"c)
                Dim depth As Integer = If(candidate.Item1.IsDirectory, parts.Length, parts.Length - 1)
                For length As Integer = 1 To depth
                    folders.Add(String.Join("/", parts, 0, length))
                Next
            Next
            If selected IsNot Nothing Then
                For Each item As Tuple(Of String, String) In selected
                    If ArchivePath.CheckExtractable(item.Item2) = ArchiveNameProblem.None AndAlso catalog.FolderExists(item.Item1) Then folders.Add(item.Item2)
                Next
            End If
            Dim files As New List(Of ZipExpansionFile)()
            Dim placed As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each candidate As Tuple(Of ZipEntryInfo, String) In candidates
                If candidate.Item1.IsDirectory Then Continue For
                If folders.Contains(candidate.Item2) OrElse Not placed.Add(candidate.Item2) Then
                    AddSkip(skipped, ZipSkipReason.Overlapping)
                    Continue For
                End If
                files.Add(New ZipExpansionFile(candidate.Item1, candidate.Item2.Replace("/"c, "\"c)))
            Next
            Dim folderList As List(Of String) = folders.OrderBy(Function(folder) folder.Count(Function(c) c = "/"c)).
                                                        ThenBy(Function(folder) folder, StringComparer.OrdinalIgnoreCase).
                                                        Select(Function(folder) folder.Replace("/"c, "\"c)).ToList()
            Dim topLevel As New List(Of String)()
            If selected IsNot Nothing Then
                For Each item As Tuple(Of String, String) In selected
                    Dim name As String = item.Item2
                    If (folders.Contains(name) OrElse placed.Contains(name)) AndAlso
                       Not topLevel.Contains(name, StringComparer.OrdinalIgnoreCase) Then topLevel.Add(name)
                Next
            End If
            Return New ZipExpansionPlan(folderList, files, skipped, topLevel)
        End Function

        ''' <summary>innerPath の、basePrefix（空なら根）からの相対パス。basePrefix の配下でなければ（basePrefix そのものも）Nothing。</summary>
        Private Shared Function RelativeTo(innerPath As String, basePrefix As String) As String
            If basePrefix.Length = 0 Then Return If(innerPath.Length = 0, Nothing, innerPath)
            If innerPath.Length <= basePrefix.Length + 1 OrElse innerPath(basePrefix.Length) <> "/"c OrElse
               Not innerPath.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase) Then Return Nothing
            Return innerPath.Substring(basePrefix.Length + 1)
        End Function

        ''' <summary>
        ''' innerPath が、選んだ項目 names（中のパスから名前）そのものかその配下なら、取り出す先の相対パス（選んだ項目の名前から）。浅い方の選んだ項目を先に見る。
        ''' どれの配下でもなければ Nothing。
        ''' </summary>
        Private Shared Function RelativeToSelected(innerPath As String, names As Dictionary(Of String, String)) As String
            If innerPath.Length = 0 Then Return Nothing
            Dim name As String = Nothing
            Dim cut As Integer = innerPath.IndexOf("/"c)
            While cut >= 0
                If names.TryGetValue(innerPath.Substring(0, cut), name) Then Return name & innerPath.Substring(cut)
                cut = innerPath.IndexOf("/"c, cut + 1)
            End While
            Return If(names.TryGetValue(innerPath, name), name, Nothing)
        End Function

        Private Shared Function InnerOf(basePrefix As String, name As String) As String
            Return If(basePrefix.Length = 0, name, basePrefix & "/" & name)
        End Function

        Private Shared Sub AddSkip(skipped As Dictionary(Of ZipSkipReason, Integer), reason As ZipSkipReason)
            Dim count As Integer
            skipped.TryGetValue(reason, count)
            skipped(reason) = count + 1
        End Sub

        Private Shared Function ReasonOf(problem As ZipExtractProblem) As ZipSkipReason
            Select Case problem
                Case ZipExtractProblem.OutsidePath
                    Return ZipSkipReason.OutsidePath
                Case ZipExtractProblem.InvalidName
                    Return ZipSkipReason.InvalidName
                Case ZipExtractProblem.Encrypted
                    Return ZipSkipReason.Encrypted
                Case ZipExtractProblem.UnsupportedMethod
                    Return ZipSkipReason.UnsupportedMethod
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(problem))
            End Select
        End Function

        ''' <summary>わけの短い言い方。</summary>
        Public Shared Function ReasonText(reason As ZipSkipReason) As String
            Select Case reason
                Case ZipSkipReason.OutsidePath
                    Return ZipExtractor.ReasonOf(ZipExtractProblem.OutsidePath)
                Case ZipSkipReason.InvalidName
                    Return ZipExtractor.ReasonOf(ZipExtractProblem.InvalidName)
                Case ZipSkipReason.Overlapping
                    Return "Windows のパスとして重なる項目"
                Case ZipSkipReason.Encrypted
                    Return ZipExtractor.ReasonOf(ZipExtractProblem.Encrypted)
                Case Else
                    Return ZipExtractor.ReasonOf(ZipExtractProblem.UnsupportedMethod)
            End Select
        End Function

        ''' <summary>
        ''' 取り出さなかった項目の知らせ（「3 個の項目は取り出せませんでした（パスワード付き 2・Windows で使えない名前 1）」。02 §5.6）。なければ Nothing。
        ''' </summary>
        Public Shared Function SkipNotice(plan As ZipExpansionPlan) As String
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            If plan.SkippedTotal = 0 Then Return Nothing
            Dim reasons As New List(Of String)()
            For Each reason As ZipSkipReason In [Enum].GetValues(GetType(ZipSkipReason))
                Dim count As Integer = plan.SkippedCount(reason)
                If count > 0 Then reasons.Add(ReasonText(reason) & " " & count.ToString("#,0", CultureInfo.InvariantCulture))
            Next
            Return plan.SkippedTotal.ToString("#,0", CultureInfo.InvariantCulture) & " 個の項目は取り出せませんでした（" & String.Join("・", reasons) & "）"
        End Function

        ''' <summary>
        ''' 空き容量の知らせ（02 §5.6。取り出すファイルの合計 totalBytes が空き容量 freeBytes を超えれば「空き容量が足りません（…）」）。足りる・空き容量が
        ''' 分からない（Nothing）なら Nothing。
        ''' </summary>
        Public Shared Function SpaceNotice(totalBytes As Long, freeBytes As Long?) As String
            If Not freeBytes.HasValue OrElse totalBytes <= freeBytes.Value Then Return Nothing
            Return "空き容量が足りません（展開後 " & SizeText.FormatTotal(totalBytes) & "・空き " & SizeText.FormatTotal(Math.Max(0L, freeBytes.Value)) & "）"
        End Function

        ''' <summary>
        ''' parent の中に、名前 name（使われていれば「 (2)」「 (3)」…を付けた名前）のフォルダを作り、そのパスを返す（すべて展開。02 §5.6）。名前を決められ
        ''' なければ <see cref="IOException"/>。乱数の名前で作ってから名前を替える（同じ名前のフォルダがあれば替えられない）ので、確かめてから作るまでの
        ''' 間にほかで同じ名前のフォルダができても、それを自分が作ったものとして受け取らない（取り消し・失敗の片付けで、ほかのフォルダを消さない）。
        ''' </summary>
        Public Function CreateFolder(parent As String, name As String) As String
            If String.IsNullOrEmpty(parent) Then Throw New ArgumentException("フォルダが空です。", NameOf(parent))
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("名前が空です。", NameOf(name))
            Dim staging As String = LongPath.ToExtended(IO.Path.Combine(parent, "." & Guid.NewGuid().ToString("N") & ".partial"))
            Directory.CreateDirectory(staging)
            Try
                For number As Integer = 1 To MaxFolderNumber
                    Dim candidate As String = If(number = 1, name, name & " (" & number.ToString(CultureInfo.InvariantCulture) & ")")
                    Dim path As String = IO.Path.Combine(parent, candidate)
                    Dim extended As String = LongPath.ToExtended(path)
                    If File.Exists(extended) OrElse Directory.Exists(extended) Then Continue For
                    Try
                        Directory.Move(staging, extended)
                        Return path
                    Catch ex As IOException When File.Exists(extended) OrElse Directory.Exists(extended)
                        ' 確かめた後に、同じ名前の項目がほかでできた。次の名前を試す
                    End Try
                Next
                Throw New IOException("展開するフォルダの名前を決められませんでした（同じ名前の項目が多すぎます）。")
            Finally
                ' 名前を替えられなかったとき（空のまま。消せなくても、元のわけを伝える）
                Try
                    If Directory.Exists(staging) Then Directory.Delete(staging)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    _log.Write(LogLevel.Warning, "展開するフォルダの仮のフォルダを消せなかった: " & LongPath.ToNormal(staging), ex)
                End Try
            End Try
        End Function

        ''' <summary>
        ''' plan のとおりに、zipPath の zip から destination（作ったばかりのフォルダ。なければ作る）へ取り出す。afterExtract は、取り出したファイルごとに
        ''' 呼ぶ（本体は「インターネットから来た」印を写す。投げたら失敗として扱う）。進み具合は、今の項目（中のパス）と書いたバイト数で知らせる。
        ''' 取り消し・失敗では destination をまるごと消してから、例外をそのまま投げる（消せなかったら記録する）。
        ''' </summary>
        Public Sub Expand(zipPath As String, plan As ZipExpansionPlan, destination As String, progress As IProgress(Of ZipProgress), token As CancellationToken,
                          Optional afterExtract As Action(Of String) = Nothing)
            If String.IsNullOrEmpty(zipPath) Then Throw New ArgumentException("zip のパスが空です。", NameOf(zipPath))
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            If String.IsNullOrEmpty(destination) Then Throw New ArgumentException("取り出す先が空です。", NameOf(destination))
            Dim completed As Boolean = False
            Try
                Directory.CreateDirectory(LongPath.ToExtended(destination))
                For Each folder As String In plan.Folders
                    token.ThrowIfCancellationRequested()
                    Directory.CreateDirectory(LongPath.ToExtended(IO.Path.Combine(destination, folder)))
                Next
                Dim total As Long = plan.TotalBytes
                Dim done As Long = 0
                Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
                Dim last As Long = -ReportIntervalMilliseconds
                Using zip As FileStream = ZipExtractor.OpenZip(zipPath)
                    For Each file As ZipExpansionFile In plan.Files
                        token.ThrowIfCancellationRequested()
                        Dim name As String = file.Entry.InnerPath
                        Dim target As String = IO.Path.Combine(destination, file.RelativePath)
                        ZipExtractor.Extract(zip, file.Entry, target, token,
                                             Sub(count)
                                                 done += count
                                                 If progress Is Nothing OrElse watch.ElapsedMilliseconds - last < ReportIntervalMilliseconds Then Return
                                                 last = watch.ElapsedMilliseconds
                                                 progress.Report(New ZipProgress(name, done, total))
                                             End Sub)
                        If afterExtract IsNot Nothing Then afterExtract(target)
                    Next
                End Using
                If progress IsNot Nothing Then progress.Report(New ZipProgress("", total, total))
                completed = True
            Finally
                If Not completed Then DeleteFolder(destination)
            End Try
        End Sub

        ''' <summary>取り消し・失敗で、取り出す先のフォルダをまるごと消す（消せなければ記録する。元の例外を優先する）。</summary>
        Private Sub DeleteFolder(destination As String)
            Dim extended As String = LongPath.ToExtended(destination)
            Try
                If Not Directory.Exists(extended) Then Return
                For Each file As String In Directory.GetFiles(extended, "*", SearchOption.AllDirectories)
                    ' 読み取り専用は付けないが、ほかのアプリが付けていても消せるように
                    IO.File.SetAttributes(file, FileAttributes.Normal)
                Next
                Directory.Delete(extended, True)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "取り出しをやめたフォルダを消せなかった: " & destination, ex)
            End Try
        End Sub

    End Class

End Namespace
