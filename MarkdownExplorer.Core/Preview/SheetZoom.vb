Imports System.Collections.Concurrent
Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Xml
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Preview

    ''' <summary>Excel のブックの倍率を変えられなかったわけ（02 §6.2・04 §8。M4-248）。</summary>
    Public Enum SheetZoomProblem
        ''' <summary>変えた。</summary>
        None
        ''' <summary>一部のシートだけ変えられなかった（写しは使う）。</summary>
        SomeSheets
        ''' <summary>ファイルか、シートの中身（展開後）の合計が上限を超える。</summary>
        TooLarge
        ''' <summary>時間内に写せなかった（画面が決める）。</summary>
        TimedOut
        ''' <summary>zip の形でない（パスワードで暗号化したブックなど）。</summary>
        NotZip
        ''' <summary>壊れている（目録・<c>[Content_Types].xml</c> を読めない、中身が目録と合わないなど）。</summary>
        Broken
        ''' <summary>zip64 の形。</summary>
        Zip64
        ''' <summary>シートの中身がパスワード付き・ほかの圧縮方式。</summary>
        Encrypted
        ''' <summary>写しを作れなかった（一時フォルダに書けない・読み書きの失敗）。</summary>
        CopyFailed
        ''' <summary>どのシートの表示の設定も読み取れなかった。</summary>
        NoSheetViews
    End Enum

    ''' <summary>写しを作った結果（<see cref="SheetZoom.MakeCopy"/>）。</summary>
    Public NotInheritable Class SheetZoomResult

        Friend Sub New(copyPath As String, problem As SheetZoomProblem)
            Me.CopyPath = copyPath
            Me.Problem = problem
        End Sub

        ''' <summary>ハンドラに渡す写しのパス（写さなかったら Nothing。元のファイルを渡す）。</summary>
        Public ReadOnly Property CopyPath As String

        ''' <summary>変えられなかったわけ（変えたら <see cref="SheetZoomProblem.None"/>）。</summary>
        Public ReadOnly Property Problem As SheetZoomProblem

    End Class

    ''' <summary>
    ''' Excel のプレビューの倍率（02 §6.2・04 §8。M4-248）: 対象のブックと倍率の選び方、シートの倍率を書き換えたブックの写しの作り方、写せなかったわけの
    ''' 覚え方。Excel のハンドラには倍率を変える呼び出しがないので、シートの <c>sheetView</c> の <c>zoomScale</c> を書き換えた写しを渡す。写しを作るのは
    ''' UI スレッドの外で（プレビューの関所の中で）。覚えたわけは、スレッドをまたいで引ける。
    ''' </summary>
    Public NotInheritable Class SheetZoom

        ''' <summary>「ファイルのまま」（写さずにファイルをそのまま渡す）。</summary>
        Public Const AsSaved As Integer = 0

        ''' <summary>写すブックの上限（ファイルの大きさと、シートの中身〔展開後〕の合計。これを超えたら写さない）。</summary>
        Public Const DefaultMaxBytes As Long = 256L * 1024 * 1024

        ''' <summary>シートの部品の先頭（表示の設定まで）を探す長さ（これまでに見つからなければ、そのシートは変えない）。</summary>
        Friend Const HeadLimit As Integer = 64 * 1024

        ''' <summary><c>[Content_Types].xml</c> の展開後の大きさの上限（超えたら壊れている扱い）。</summary>
        Private Const MaxContentTypesBytes As Long = 16L * 1024 * 1024

        Private Const BufferSize As Integer = 81920

        ''' <summary>Excel のプレビューハンドラ（Microsoft Excel previewer）の CLSID。</summary>
        Public Shared ReadOnly ExcelHandler As New Guid("00020827-0000-0000-C000-000000000046")

        ''' <summary>選べる倍率（<see cref="AsSaved"/> と百分率）。</summary>
        Public Shared ReadOnly Property Choices As ReadOnlyCollection(Of Integer) = Array.AsReadOnly({AsSaved, 50, 75, 100, 125, 150, 200})

        ''' <summary>倍率を書き換えられるブックの拡張子（OOXML のブックとテンプレート）。</summary>
        Private Shared ReadOnly TargetExtensions As String() = {".xlsx", ".xlsm", ".xltx", ".xltm"}

        ''' <summary>シートの部品の種類（ワークシート・グラフシート・ダイアログシート・マクロシート）。</summary>
        Private Shared ReadOnly SheetContentTypes As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.chartsheet+xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.dialogsheet+xml",
            "application/vnd.ms-excel.macrosheet+xml",
            "application/vnd.ms-excel.intlmacrosheet+xml"}

        Private Shared ReadOnly EncodingDeclaration As New Regex("\bencoding\s*=\s*([""'])([^""']*)\1", RegexOptions.CultureInvariant)

        Private ReadOnly _log As ILog
        Private ReadOnly _legacyEncoding As Encoding
        Private ReadOnly _maxBytes As Long
        Private ReadOnly _remembered As New ConcurrentDictionary(Of String, SheetZoomProblem)(StringComparer.Ordinal)

        ''' <param name="log">写せなかったわけを記録する。</param>
        ''' <param name="legacyEncoding">zip の UTF-8 の印のない名前を読むエンコーディング（一覧と同じもの）。</param>
        Public Sub New(log As ILog, legacyEncoding As Encoding)
            Me.New(log, legacyEncoding, DefaultMaxBytes)
        End Sub

        ''' <summary>テスト用: 上限を替える。</summary>
        Friend Sub New(log As ILog, legacyEncoding As Encoding, maxBytes As Long)
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            If legacyEncoding Is Nothing Then Throw New ArgumentNullException(NameOf(legacyEncoding))
            If maxBytes <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(maxBytes))
            _log = log
            _legacyEncoding = legacyEncoding
            _maxBytes = maxBytes
        End Sub

        ''' <summary>path のファイルを clsid のハンドラで出すとき、倍率の帯を出すか（OOXML のブックを Excel のハンドラで出すとき）。</summary>
        Public Shared Function IsTarget(path As String, clsid As Guid) As Boolean
            If String.IsNullOrEmpty(path) OrElse clsid <> ExcelHandler Then Return False
            Dim extension As String = IO.Path.GetExtension(path)
            Return TargetExtensions.Any(Function(target) String.Equals(target, extension, StringComparison.OrdinalIgnoreCase))
        End Function

        ''' <summary>設定から読んだ倍率を、選べる値にそろえる（選べる値以外は <see cref="AsSaved"/>）。</summary>
        Public Shared Function Normalize(percent As Integer) As Integer
            Return If(Choices.Contains(percent), percent, AsSaved)
        End Function

        ''' <summary>倍率の表示（「ファイルのまま」・「150%」）。</summary>
        Public Shared Function Label(percent As Integer) As String
            If percent = AsSaved Then Return "ファイルのまま"
            Return percent.ToString(CultureInfo.InvariantCulture) & "%"
        End Function

        ''' <summary>帯に出すわけ（変えたなら空）。</summary>
        Public Shared Function ProblemText(problem As SheetZoomProblem) As String
            Select Case problem
                Case SheetZoomProblem.None
                    Return ""
                Case SheetZoomProblem.SomeSheets
                    Return "一部のシートは倍率を変えられませんでした。"
                Case SheetZoomProblem.TooLarge
                    Return "倍率を変えられませんでした（ブックが大きいため）。"
                Case SheetZoomProblem.TimedOut
                    Return "倍率を変えられませんでした（時間内に写せなかったため）。"
                Case SheetZoomProblem.NotZip
                    Return "倍率を変えられませんでした（パスワードで保護されたブックなど、zip の形でないため）。"
                Case SheetZoomProblem.Zip64
                    Return "倍率を変えられませんでした（zip64 の形のため）。"
                Case SheetZoomProblem.Encrypted
                    Return "倍率を変えられませんでした（シートの中身がパスワード付きのため）。"
                Case SheetZoomProblem.CopyFailed
                    Return "倍率を変えられませんでした（一時フォルダに写しを作れなかったため）。"
                Case SheetZoomProblem.NoSheetViews
                    Return "倍率を変えられませんでした（シートの表示の設定を読み取れないため）。"
            End Select
            Return "倍率を変えられませんでした（ブックが壊れているため）。"
        End Function

        ''' <summary>写しの置き場のフォルダの名前（起動ごとの一時フォルダの下。04 §11）。消すのは、この名前のフォルダの下の乱数のフォルダだけ。</summary>
        Public Const FolderName As String = "sheetzoom"

        Private Shared ReadOnly CopyFolderName As New Regex("^[0-9a-f]{8}$", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

        ''' <summary>
        ''' folder（写しの置き場。名前は <see cref="FolderName"/>）の下の、新しい写しのパス（<c>&lt;folder&gt;\&lt;乱数 8 文字&gt;\&lt;元の名前&gt;</c>。<see cref="HandlerPreview.LongPathLength"/> を超えるなら
        ''' 名前を <c>book&lt;拡張子&gt;</c> にする。Excel が開けるパスの長さ）。乱数のフォルダは、写しを消すときにフォルダごと消す。
        ''' </summary>
        Public Shared Function CopyPathOf(folder As String, sourcePath As String) As String
            If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("写しを置くフォルダが空です。", NameOf(folder))
            If String.IsNullOrEmpty(sourcePath) Then Throw New ArgumentException("ブックのパスが空です。", NameOf(sourcePath))
            Dim copyFolder As String = Path.Combine(folder, Guid.NewGuid().ToString("N").Substring(0, 8))
            Dim copyPath As String = Path.Combine(copyFolder, Path.GetFileName(sourcePath))
            If copyPath.Length > HandlerPreview.LongPathLength Then copyPath = Path.Combine(copyFolder, "book" & Path.GetExtension(sourcePath))
            Return copyPath
        End Function

        ''' <summary>
        ''' 写せなかったわけ（大きい・時間切れ）を、その起動の間、ファイル（パス・大きさ・更新日時）と倍率ごとに覚える（次からは写しに行かない）。
        ''' ほかのわけは覚えない。
        ''' </summary>
        Public Sub Remember(path As String, size As Long, lastWriteTimeUtc As DateTime, percent As Integer, problem As SheetZoomProblem)
            If problem <> SheetZoomProblem.TooLarge AndAlso problem <> SheetZoomProblem.TimedOut Then Return
            _remembered(KeyOf(path, size, lastWriteTimeUtc, percent)) = problem
        End Sub

        ''' <summary>覚えたわけ（覚えていなければ <see cref="SheetZoomProblem.None"/>）。</summary>
        Public Function RememberedProblem(path As String, size As Long, lastWriteTimeUtc As DateTime, percent As Integer) As SheetZoomProblem
            Dim problem As SheetZoomProblem
            If _remembered.TryGetValue(KeyOf(path, size, lastWriteTimeUtc, percent), problem) Then Return problem
            Return SheetZoomProblem.None
        End Function

        Private Shared Function KeyOf(path As String, size As Long, lastWriteTimeUtc As DateTime, percent As Integer) As String
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("ブックのパスが空です。", NameOf(path))
            Return path.ToUpperInvariant() & "|" & size.ToString(CultureInfo.InvariantCulture) & "|" &
                   lastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture) & "|" & percent.ToString(CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' sourcePath のブックの、すべてのシートの倍率を percent にした写しを destinationPath（<see cref="CopyPathOf"/>）に作る（元のファイルは読むだけ。
        ''' ほかのアプリの書き込み・削除を妨げない）。写せないとき・どのシートも変えられないときは、写しを残さず、わけを返す（<see cref="SheetZoomResult.CopyPath"/>
        ''' は Nothing）。元のファイルを開けない・読めないときは例外（見つからない・アクセス拒否・切断など。ハンドラも読めない）。取り消しは
        ''' <see cref="OperationCanceledException"/>（書きかけは消す）。UI スレッドの外で呼ぶ。
        ''' </summary>
        Public Function MakeCopy(sourcePath As String, destinationPath As String, percent As Integer, token As CancellationToken) As SheetZoomResult
            If String.IsNullOrEmpty(sourcePath) Then Throw New ArgumentException("ブックのパスが空です。", NameOf(sourcePath))
            If String.IsNullOrEmpty(destinationPath) Then Throw New ArgumentException("写しのパスが空です。", NameOf(destinationPath))
            If percent = AsSaved OrElse Not Choices.Contains(percent) Then Throw New ArgumentOutOfRangeException(NameOf(percent))
            token.ThrowIfCancellationRequested()
            Dim started As Long = Stopwatch.GetTimestamp()
            Using source As New FileStream(LongPath.ToExtended(sourcePath), FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, BufferSize,
                                           FileOptions.RandomAccess)
                Dim result As SheetZoomResult = WriteZoomedCopy(source, destinationPath, percent, token)
                If result.CopyPath IsNot Nothing Then
                    ' 写しの時間は、ハンドラの表示の時間（「プレビューハンドラで表示した」）に入らないので、ここに残す
                    Dim elapsed As Long = (Stopwatch.GetTimestamp() - started) * 1000 \ Stopwatch.Frequency
                    _log.Write(LogLevel.Info, String.Format(CultureInfo.InvariantCulture, "Excel のプレビューの倍率（{0}）の写しを作った（{1} ms・{2:N0} バイトのブック）: {3}",
                                                            Label(percent), elapsed, source.Length, sourcePath))
                End If
                If result.Problem <> SheetZoomProblem.None Then
                    _log.Write(LogLevel.Info, "Excel のプレビューの倍率を変えられなかった（" & result.Problem.ToString() & "）: " & sourcePath)
                End If
                Return result
            End Using
        End Function

        ''' <summary>
        ''' 画面から呼ぶ写しの作り方: 覚えたわけ（<see cref="Remember"/>）があれば写さずに返し、なければ folder の下の新しいパス（<see cref="CopyPathOf"/>）に
        ''' <see cref="MakeCopy"/> で写す（大きいブックは覚える）。size・lastWriteTimeUtc は、ハンドラに渡す前の確かめで読み直した値。写しを残さなかったとき・
        ''' 例外（取り消し・元のファイルを読めない）のときは、乱数のフォルダも消す。写しを渡したら、乱数のフォルダ（<see cref="CopyFolderOf"/>）を
        ''' <see cref="DeleteCopyFolders"/> で消す。
        ''' </summary>
        Public Function Prepare(sourcePath As String, size As Long, lastWriteTimeUtc As DateTime, folder As String, percent As Integer,
                                token As CancellationToken) As SheetZoomResult
            Dim remembered As SheetZoomProblem = RememberedProblem(sourcePath, size, lastWriteTimeUtc, percent)
            If remembered <> SheetZoomProblem.None Then Return Failed(remembered)
            Dim destinationPath As String = CopyPathOf(folder, sourcePath)
            Dim result As SheetZoomResult = Nothing
            Try
                result = MakeCopy(sourcePath, destinationPath, percent, token)
                Remember(sourcePath, size, lastWriteTimeUtc, percent, result.Problem)
                Return result
            Finally
                If result Is Nothing OrElse result.CopyPath Is Nothing Then DeleteCopyFolders({CopyFolderOf(destinationPath)}, _log)
            End Try
        End Function

        ''' <summary>写しを置いた乱数のフォルダ（写しのパスの親）。</summary>
        Public Shared Function CopyFolderOf(copyPath As String) As String
            If String.IsNullOrEmpty(copyPath) Then Throw New ArgumentException("写しのパスが空です。", NameOf(copyPath))
            Return Path.GetDirectoryName(copyPath)
        End Function

        ''' <summary>
        ''' 写しを置いた乱数のフォルダを、中身ごと消す（ないものは消したことにする）。消せなかったもの（ハンドラがまだ開いている・使用中など。記録する）を返す。
        ''' 写しの乱数のフォルダの形（<see cref="IsCopyFolder"/>）でないものは、消さずに記録する（返さない。ほかのフォルダを中身ごと消さないための守り）。
        ''' UI スレッドの外で呼ぶ。
        ''' </summary>
        Public Shared Function DeleteCopyFolders(folders As IEnumerable(Of String), log As ILog) As List(Of String)
            If folders Is Nothing Then Throw New ArgumentNullException(NameOf(folders))
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            Dim failed As New List(Of String)()
            For Each folder As String In folders
                If Not IsCopyFolder(folder) Then
                    log.Write(LogLevel.Warning, "Excel のプレビューの倍率の写しのフォルダでないので、消さない: " & folder)
                    Continue For
                End If
                Try
                    Dim extended As String = LongPath.ToExtended(folder)
                    If Directory.Exists(extended) Then Directory.Delete(extended, True)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    log.Write(LogLevel.Info, "Excel のプレビューの倍率の写しを、まだ消せなかった（後で試す）: " & folder & "（" & ex.GetType().Name & "）")
                    failed.Add(folder)
                End Try
            Next
            Return failed
        End Function

        ''' <summary>
        ''' 写しを置いた乱数のフォルダの形か（<c>&lt;…&gt;\sheetzoom\&lt;16 進 8 文字&gt;</c>。<see cref="CopyPathOf"/> が作るもの。根からのパスで、<c>..</c> を含まない）。
        ''' </summary>
        Public Shared Function IsCopyFolder(folder As String) As Boolean
            If String.IsNullOrEmpty(folder) Then Return False
            Dim trimmed As String = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            If Not Path.IsPathRooted(trimmed) Then Return False
            If trimmed.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(Function(part) part = "..") Then Return False
            If Not CopyFolderName.IsMatch(Path.GetFileName(trimmed)) Then Return False
            Dim parent As String = Path.GetDirectoryName(trimmed)
            Return parent IsNot Nothing AndAlso String.Equals(Path.GetFileName(parent), FolderName, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>長いパスのブックを表示できなかったときに、わけに添える文（04 §8。07 §1 の 451）。</summary>
        Public Const LongPathHint As String = "上の帯で倍率を選ぶと、短いパスの写しで表示できるかもしれません。"

        Private Function WriteZoomedCopy(source As FileStream, destinationPath As String, percent As Integer, token As CancellationToken) As SheetZoomResult
            If source.Length > _maxBytes Then Return Failed(SheetZoomProblem.TooLarge)
            If Not StartsWithZipSignature(source) Then Return Failed(SheetZoomProblem.NotZip)
            Dim catalog As ZipCatalog
            Try
                catalog = ZipCatalog.Read(source, _legacyEncoding)
            Catch ex As InvalidDataException
                Return Failed(SheetZoomProblem.Broken)
            End Try
            If catalog.IsZip64 OrElse catalog.Entries.Any(Function(entry) entry.UsesZip64) Then Return Failed(SheetZoomProblem.Zip64)
            Dim sheets As List(Of ZipEntryInfo)
            Try
                sheets = SheetsOf(source, catalog)
            Catch ex As Exception When TypeOf ex Is InvalidDataException OrElse TypeOf ex Is XmlException OrElse TypeOf ex Is ZipExtractException
                Return Failed(SheetZoomProblem.Broken)
            End Try
            If sheets Is Nothing Then Return Failed(SheetZoomProblem.Broken)
            If sheets.Count = 0 Then Return Failed(SheetZoomProblem.NoSheetViews)
            If sheets.Sum(Function(entry) entry.UncompressedSize) > _maxBytes Then Return Failed(SheetZoomProblem.TooLarge)
            If sheets.Any(Function(entry) entry.IsEncrypted OrElse Not entry.IsSupportedMethod) Then Return Failed(SheetZoomProblem.Encrypted)
            Dim changed As Integer = 0
            Dim transforms As New Dictionary(Of ZipEntryInfo, Action(Of Stream, Stream))()
            For Each sheet As ZipEntryInfo In sheets
                transforms.Add(sheet, Sub(input, output)
                                          If RewriteSheet(input, output, percent) Then changed += 1
                                      End Sub)
            Next
            Try
                Call New ZipRewriter(_log, _legacyEncoding).WriteCopy(source, catalog, destinationPath, transforms, token)
            Catch ex As ZipRewriteException
                Return Failed(If(ex.Problem = ZipRewriteProblem.Zip64, SheetZoomProblem.Zip64,
                                 If(ex.Problem = ZipRewriteProblem.NeedsZip64, SheetZoomProblem.TooLarge, SheetZoomProblem.Broken)))
            Catch ex As ZipExtractException
                Return Failed(SheetZoomProblem.Encrypted)
            Catch ex As InvalidDataException
                Return Failed(SheetZoomProblem.Broken)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' 一時フォルダに書けない・読み書きの失敗（想定内。元のファイルを渡す）
                _log.Write(LogLevel.Warning, "Excel のプレビューの倍率を変えた写しを作れなかった: " & destinationPath, ex)
                Return Failed(SheetZoomProblem.CopyFailed)
            End Try
            If changed = 0 Then
                DeleteCopy(destinationPath)
                Return Failed(SheetZoomProblem.NoSheetViews)
            End If
            Return New SheetZoomResult(destinationPath, If(changed < sheets.Count, SheetZoomProblem.SomeSheets, SheetZoomProblem.None))
        End Function

        Private Shared Function Failed(problem As SheetZoomProblem) As SheetZoomResult
            Return New SheetZoomResult(Nothing, problem)
        End Function

        ''' <summary>どのシートも変えられなかった写しを消す（消せなければ記録する。乱数のフォルダは、呼び出し側が後で消す）。</summary>
        Private Sub DeleteCopy(copyPath As String)
            Try
                File.Delete(LongPath.ToExtended(copyPath))
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _log.Write(LogLevel.Warning, "使わない写しを消せなかった: " & copyPath, ex)
            End Try
        End Sub

        ''' <summary>ファイルが zip のローカルヘッダーの印（<c>PK\x03\x04</c>）で始まるか（パスワードで暗号化したブックは、OLE の複合ファイル）。</summary>
        Private Shared Function StartsWithZipSignature(source As Stream) As Boolean
            Dim signature(3) As Byte
            source.Position = 0
            Dim read As Integer = 0
            While read < signature.Length
                Dim count As Integer = source.Read(signature, read, signature.Length - read)
                If count <= 0 Then Exit While
                read += count
            End While
            Return read = signature.Length AndAlso signature(0) = &H50 AndAlso signature(1) = &H4B AndAlso signature(2) = &H3 AndAlso signature(3) = &H4
        End Function

        ''' <summary>
        ''' シートの部品（<c>[Content_Types].xml</c> の種類がシートのもの。<c>Override</c> の部品名と、拡張子の <c>Default</c>。大文字小文字は区別しない）。
        ''' <c>[Content_Types].xml</c> がなければ Nothing。
        ''' </summary>
        Private Shared Function SheetsOf(source As Stream, catalog As ZipCatalog) As List(Of ZipEntryInfo)
            Dim contentTypes As ZipEntryInfo = catalog.FindFile("[Content_Types].xml")
            If contentTypes Is Nothing OrElse contentTypes.UncompressedSize > MaxContentTypesBytes Then Return Nothing
            Dim partTypes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim extensionTypes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Using reader As Stream = ZipExtractor.OpenEntry(source, contentTypes)
                Dim settings As New XmlReaderSettings With {.DtdProcessing = DtdProcessing.Prohibit, .XmlResolver = Nothing, .IgnoreComments = True}
                Using xml As XmlReader = XmlReader.Create(reader, settings)
                    While xml.Read()
                        If xml.NodeType <> XmlNodeType.Element Then Continue While
                        Dim contentType As String = xml.GetAttribute("ContentType")
                        If contentType Is Nothing Then Continue While
                        If xml.LocalName = "Override" Then
                            Dim partName As String = xml.GetAttribute("PartName")
                            If partName IsNot Nothing Then partTypes(partName) = contentType.Trim()
                        ElseIf xml.LocalName = "Default" Then
                            Dim extension As String = xml.GetAttribute("Extension")
                            If extension IsNot Nothing Then extensionTypes(extension) = contentType.Trim()
                        End If
                    End While
                End Using
            End Using
            Dim sheets As New List(Of ZipEntryInfo)()
            For Each entry As ZipEntryInfo In catalog.Entries
                If entry.IsDirectory Then Continue For
                Dim contentType As String = Nothing
                If Not partTypes.TryGetValue("/" & entry.Name.TrimStart("/"c), contentType) Then
                    Dim name As String = entry.Name.Substring(entry.Name.LastIndexOf("/"c) + 1)
                    Dim dot As Integer = name.LastIndexOf("."c)
                    If dot >= 0 Then extensionTypes.TryGetValue(name.Substring(dot + 1), contentType)
                End If
                If contentType IsNot Nothing AndAlso SheetContentTypes.Contains(contentType) Then sheets.Add(entry)
            Next
            Return sheets
        End Function

        ''' <summary>
        ''' シートの部品の中身（input）の倍率を percent にして output に書く。先頭（表示の設定まで）だけを書き換え、残りはバイト列のまま流す。書き換えたら True。
        ''' 先頭が <see cref="HeadLimit"/> までに見つからない・UTF-8 でない部品は、変えずに流して False。
        ''' </summary>
        Friend Shared Function RewriteSheet(input As Stream, output As Stream, percent As Integer) As Boolean
            If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
            If output Is Nothing Then Throw New ArgumentNullException(NameOf(output))
            Dim head(HeadLimit - 1) As Byte
            Dim length As Integer = 0
            While length < head.Length
                Dim read As Integer = input.Read(head, length, head.Length - length)
                If read <= 0 Then Exit While
                length += read
            End While
            Dim edits As List(Of HeadEdit) = New SheetHeadScanner(head, length, percent).FindEdits()
            If edits Is Nothing Then
                output.Write(head, 0, length)
            Else
                Dim position As Integer = 0
                For Each edit As HeadEdit In edits.OrderBy(Function(item) item.Offset)
                    output.Write(head, position, edit.Offset - position)
                    output.Write(edit.Insert, 0, edit.Insert.Length)
                    position = edit.Offset + edit.RemoveLength
                Next
                output.Write(head, position, length - position)
            End If
            Dim buffer(BufferSize - 1) As Byte
            Do
                Dim read As Integer = input.Read(buffer, 0, buffer.Length)
                If read <= 0 Then Exit Do
                output.Write(buffer, 0, read)
            Loop
            Return edits IsNot Nothing
        End Function

        ''' <summary>先頭の書き換え 1 つ（Offset から RemoveLength バイトを Insert に替える）。</summary>
        Private NotInheritable Class HeadEdit

            Public Sub New(offset As Integer, removeLength As Integer, insert As String)
                Me.Offset = offset
                Me.RemoveLength = removeLength
                Me.Insert = Encoding.ASCII.GetBytes(insert)
            End Sub

            Public ReadOnly Property Offset As Integer
            Public ReadOnly Property RemoveLength As Integer
            Public ReadOnly Property Insert As Byte()

        End Class

        ''' <summary>読んだ開始タグ（位置はバイトの位置）。</summary>
        Private NotInheritable Class StartTag
            Public Property Start As Integer
            Public Property NameEnd As Integer
            Public Property Finish As Integer
            Public Property Name As String
            Public Property IsEmpty As Boolean
            ''' <summary>属性 zoomScale の値の始まりと終わり（なければ -1）。</summary>
            Public Property ZoomValueStart As Integer = -1
            Public Property ZoomValueEnd As Integer = -1

            Public ReadOnly Property Prefix As String
                Get
                    Dim colon As Integer = Name.IndexOf(":"c)
                    Return If(colon < 0, "", Name.Substring(0, colon + 1))
                End Get
            End Property

            Public ReadOnly Property LocalName As String
                Get
                    Return Name.Substring(Name.IndexOf(":"c) + 1)
                End Get
            End Property
        End Class

        ''' <summary>
        ''' シートの部品の先頭を、バイトを 1 文字ずつ（Latin-1 として）読んで、倍率の書き換えを探す（04 §8）。UTF-8 の多バイトの文字は 0x80 以上のバイトなので、
        ''' 区切り（<c>&lt;</c>・<c>&gt;</c>・引用符・空白）と取り違えない。コメント・処理命令・CDATA・属性の値の中の <c>&gt;</c> は飛ばす。
        ''' </summary>
        Private NotInheritable Class SheetHeadScanner

            Private ReadOnly _bytes As Byte()
            Private ReadOnly _length As Integer
            Private ReadOnly _zoom As String
            Private _position As Integer

            Public Sub New(bytes As Byte(), length As Integer, percent As Integer)
                _bytes = bytes
                _length = length
                _zoom = percent.ToString(CultureInfo.InvariantCulture)
            End Sub

            ''' <summary>書き換え（見つからない・UTF-8 でないなら Nothing）。</summary>
            Public Function FindEdits() As List(Of HeadEdit)
                If Not SkipPrologue() Then Return Nothing
                Dim root As StartTag = ReadStartTag()
                If root Is Nothing OrElse root.IsEmpty Then Return Nothing
                Dim before As StartTag = Nothing
                Do
                    If Not SkipToMarkup() Then Return Nothing
                    If At("</") Then
                        ' 根の終わり（子に sheetViews も、その後ろの要素もない）
                        Return New List(Of HeadEdit) From {New HeadEdit(_position, 0, NewSheetViews(If(before, root).Prefix))}
                    End If
                    Dim child As StartTag = ReadStartTag()
                    If child Is Nothing Then Return Nothing
                    Select Case child.LocalName
                        Case "sheetPr", "dimension"
                            before = child
                            If Not child.IsEmpty AndAlso Not SkipElementContent() Then Return Nothing
                        Case "sheetViews"
                            Return SheetViewEdits(child)
                        Case Else
                            ' sheetViews がない: sheetPr・dimension の後（この要素の前）に足す
                            Return New List(Of HeadEdit) From {New HeadEdit(child.Start, 0, NewSheetViews(If(before, child).Prefix))}
                    End Select
                Loop
            End Function

            ''' <summary>sheetViews の子のすべての sheetView の zoomScale を替える（sheetView がなければ足す）。</summary>
            Private Function SheetViewEdits(sheetViews As StartTag) As List(Of HeadEdit)
                Dim prefix As String = sheetViews.Prefix
                If sheetViews.IsEmpty Then
                    Return New List(Of HeadEdit) From {New HeadEdit(sheetViews.Start, sheetViews.Finish - sheetViews.Start, NewSheetViews(prefix))}
                End If
                Dim edits As New List(Of HeadEdit)()
                Do
                    If Not SkipToMarkup() Then Return Nothing
                    If At("</") Then
                        If edits.Count = 0 Then edits.Add(New HeadEdit(_position, 0, NewSheetView(prefix)))
                        Return If(SkipEndTag(), edits, Nothing)
                    End If
                    Dim child As StartTag = ReadStartTag()
                    If child Is Nothing Then Return Nothing
                    If child.LocalName = "sheetView" Then
                        If child.ZoomValueStart >= 0 Then
                            edits.Add(New HeadEdit(child.ZoomValueStart, child.ZoomValueEnd - child.ZoomValueStart, _zoom))
                        Else
                            edits.Add(New HeadEdit(child.NameEnd, 0, " zoomScale=""" & _zoom & """"))
                        End If
                    End If
                    If Not child.IsEmpty AndAlso Not SkipElementContent() Then Return Nothing
                Loop
            End Function

            Private Function NewSheetViews(prefix As String) As String
                Return "<" & prefix & "sheetViews>" & NewSheetView(prefix) & "</" & prefix & "sheetViews>"
            End Function

            Private Function NewSheetView(prefix As String) As String
                Return "<" & prefix & "sheetView workbookViewId=""0"" zoomScale=""" & _zoom & """/>"
            End Function

            ''' <summary>
            ''' 根の開始タグの前（BOM・XML 宣言・コメント・処理命令・空白）を飛ばす。UTF-16（BOM・0 のバイト）・UTF-8 でない <c>encoding</c> の宣言・DOCTYPE なら False。
            ''' </summary>
            Private Function SkipPrologue() As Boolean
                If _length >= 2 AndAlso ((_bytes(0) = &HFF AndAlso _bytes(1) = &HFE) OrElse (_bytes(0) = &HFE AndAlso _bytes(1) = &HFF)) Then Return False
                If _length >= 3 AndAlso _bytes(0) = &HEF AndAlso _bytes(1) = &HBB AndAlso _bytes(2) = &HBF Then _position = 3
                If _length >= _position + 2 AndAlso (_bytes(_position) = 0 OrElse _bytes(_position + 1) = 0) Then Return False
                Do
                    SkipWhitespace()
                    If _position >= _length Then Return False
                    If At("<?") Then
                        Dim start As Integer = _position
                        If Not SkipPast("?>") Then Return False
                        Dim instruction As String = TextOf(start, _position)
                        If instruction.StartsWith("<?xml", StringComparison.Ordinal) AndAlso instruction.Length > 5 AndAlso (IsWhitespace(AscW(instruction(5))) OrElse instruction(5) = "?"c) Then
                            Dim declared As Match = EncodingDeclaration.Match(instruction)
                            If declared.Success AndAlso Not IsUtf8(declared.Groups(2).Value) Then Return False
                        End If
                    ElseIf At("<!--") Then
                        If Not SkipPast("-->") Then Return False
                    ElseIf At("<") AndAlso Not At("<!") Then
                        Return True
                    Else
                        Return False
                    End If
                Loop
            End Function

            Private Shared Function IsUtf8(name As String) As Boolean
                Dim trimmed As String = name.Trim()
                Return String.Equals(trimmed, "utf-8", StringComparison.OrdinalIgnoreCase) OrElse String.Equals(trimmed, "utf8", StringComparison.OrdinalIgnoreCase)
            End Function

            ''' <summary>次のタグ（コメント・処理命令・CDATA は飛ばす）の <c>&lt;</c> まで進む。見つからなければ False。</summary>
            Private Function SkipToMarkup() As Boolean
                Do
                    While _position < _length AndAlso _bytes(_position) <> AscW("<"c)
                        _position += 1
                    End While
                    If _position >= _length Then Return False
                    If At("<!--") Then
                        If Not SkipPast("-->") Then Return False
                    ElseIf At("<![CDATA[") Then
                        If Not SkipPast("]]>") Then Return False
                    ElseIf At("<?") Then
                        If Not SkipPast("?>") Then Return False
                    ElseIf At("<!") Then
                        Return False
                    Else
                        Return True
                    End If
                Loop
            End Function

            ''' <summary>
            ''' 開始タグを読む（<c>&lt;</c> から <c>&gt;</c> の後まで進む）。属性 zoomScale の値の位置も覚える。途中で終わる・形が違うなら Nothing。
            ''' </summary>
            Private Function ReadStartTag() As StartTag
                Dim tag As New StartTag With {.Start = _position}
                _position += 1
                Dim nameStart As Integer = _position
                While _position < _length AndAlso Not IsWhitespace(_bytes(_position)) AndAlso _bytes(_position) <> AscW("/"c) AndAlso _bytes(_position) <> AscW(">"c)
                    _position += 1
                End While
                If _position >= _length OrElse _position = nameStart Then Return Nothing
                tag.NameEnd = _position
                tag.Name = TextOf(nameStart, _position)
                Do
                    SkipWhitespace()
                    If _position >= _length Then Return Nothing
                    If At("/>") Then
                        tag.IsEmpty = True
                        _position += 2
                        tag.Finish = _position
                        Return tag
                    End If
                    If At(">") Then
                        _position += 1
                        tag.Finish = _position
                        Return tag
                    End If
                    Dim attributeStart As Integer = _position
                    While _position < _length AndAlso Not IsWhitespace(_bytes(_position)) AndAlso _bytes(_position) <> AscW("="c) AndAlso
                          _bytes(_position) <> AscW(">"c) AndAlso _bytes(_position) <> AscW("/"c)
                        _position += 1
                    End While
                    If _position = attributeStart Then Return Nothing
                    Dim attributeName As String = TextOf(attributeStart, _position)
                    SkipWhitespace()
                    If Not At("=") Then Return Nothing
                    _position += 1
                    SkipWhitespace()
                    If _position >= _length Then Return Nothing
                    Dim quote As Byte = _bytes(_position)
                    If quote <> AscW(""""c) AndAlso quote <> AscW("'"c) Then Return Nothing
                    _position += 1
                    Dim valueStart As Integer = _position
                    While _position < _length AndAlso _bytes(_position) <> quote
                        _position += 1
                    End While
                    If _position >= _length Then Return Nothing
                    If attributeName = "zoomScale" Then
                        tag.ZoomValueStart = valueStart
                        tag.ZoomValueEnd = _position
                    End If
                    _position += 1
                Loop
            End Function

            ''' <summary>終了タグを読む（<c>&lt;/</c> から <c>&gt;</c> の後まで進む）。</summary>
            Private Function SkipEndTag() As Boolean
                While _position < _length AndAlso _bytes(_position) <> AscW(">"c)
                    _position += 1
                End While
                If _position >= _length Then Return False
                _position += 1
                Return True
            End Function

            ''' <summary>開始タグを読んだ要素の中身と終了タグを飛ばす（入れ子を数える）。</summary>
            Private Function SkipElementContent() As Boolean
                Dim depth As Integer = 1
                Do
                    If Not SkipToMarkup() Then Return False
                    If At("</") Then
                        If Not SkipEndTag() Then Return False
                        depth -= 1
                        If depth = 0 Then Return True
                    Else
                        Dim tag As StartTag = ReadStartTag()
                        If tag Is Nothing Then Return False
                        If Not tag.IsEmpty Then depth += 1
                    End If
                Loop
            End Function

            Private Function SkipPast(text As String) As Boolean
                While _position < _length
                    If At(text) Then
                        _position += text.Length
                        Return True
                    End If
                    _position += 1
                End While
                Return False
            End Function

            Private Sub SkipWhitespace()
                While _position < _length AndAlso IsWhitespace(_bytes(_position))
                    _position += 1
                End While
            End Sub

            ''' <summary>今の位置が text（ASCII）で始まるか。</summary>
            Private Function At(text As String) As Boolean
                If _position + text.Length > _length Then Return False
                For index As Integer = 0 To text.Length - 1
                    If _bytes(_position + index) <> AscW(text(index)) Then Return False
                Next
                Return True
            End Function

            ''' <summary>start から finish の前までのバイトを、1 バイト 1 文字（Latin-1）の文字列にする。</summary>
            Private Function TextOf(start As Integer, finish As Integer) As String
                Dim chars(finish - start - 1) As Char
                For index As Integer = 0 To chars.Length - 1
                    chars(index) = ChrW(_bytes(start + index))
                Next
                Return New String(chars)
            End Function

            Private Shared Function IsWhitespace(value As Integer) As Boolean
                Return value = &H20 OrElse value = &H9 OrElse value = &HD OrElse value = &HA
            End Function

        End Class

    End Class

End Namespace
