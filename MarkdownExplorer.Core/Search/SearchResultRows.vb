Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports System.Text.RegularExpressions

Namespace Search

    ''' <summary>一覧の行の種類（M1-86）。</summary>
    Public Enum SearchRowKind
        ''' <summary>項目（開ける行）。</summary>
        Item
        ''' <summary>欄の見出し（候補表示の「よく使う」「最近使った」など。開けない）。</summary>
        Header
    End Enum

    ''' <summary>行の場所の状態（M1-86。候補表示では、索引にない場所の有無を UI スレッドの外で確かめる）。</summary>
    Public Enum SearchRowStatus
        ''' <summary>ある（索引にある、または確かめてあった）。</summary>
        Normal
        ''' <summary>索引になく、まだ確かめていない。</summary>
        NotIndexed
        ''' <summary>見つからない（移動・削除された。リンク切れ）。</summary>
        Missing
        ''' <summary>つながらない（ネットワークの切断・時間切れ・アクセス拒否など）。</summary>
        Unavailable
        ''' <summary>索引にあるが、そのルートが未接続（グレー表示する。大きさ・更新日時は索引のもの。02 §2.7、M1-90）。</summary>
        RootUnavailable
    End Enum

    ''' <summary>
    ''' 検索結果の 1 行（表示用。02 §3.8、M1-85）。索引の読み取りのロックの中で作り、ロックの外では索引の番号を使わずにこれだけで表示する。
    ''' </summary>
    Public NotInheritable Class SearchResultRow

        Friend Sub New(fullPath As String, name As String, location As String, flags As EntryFlags, rootId As UShort, size As Long, lastWriteTimeUtc As DateTime,
                       quality As MatchQuality, nameHighlights As IReadOnlyList(Of TextRange), [alias] As String, aliasHighlights As IReadOnlyList(Of TextRange),
                       Optional kind As SearchRowKind = SearchRowKind.Item, Optional status As SearchRowStatus = SearchRowStatus.Normal,
                       Optional displayPath As String = Nothing)
            Me.Kind = kind
            Me.Status = status
            Me.FullPath = fullPath
            Me.Name = name
            Me.Location = location
            If String.IsNullOrEmpty(displayPath) OrElse String.Equals(displayPath, fullPath, StringComparison.Ordinal) Then
                Me.DisplayLocation = location
            Else
                Me.DisplayPath = displayPath
                Dim displayName As String = Nothing
                Dim parent As String = Nothing
                SplitPath(displayPath, displayName, parent)
                Me.DisplayLocation = parent
            End If
            Me.Flags = flags
            Me.RootId = rootId
            Me.Size = size
            Me.LastWriteTimeUtc = lastWriteTimeUtc
            Me.Quality = quality
            Me.NameHighlights = nameHighlights
            Me.Alias = [alias]
            Me.AliasHighlights = aliasHighlights
        End Sub

        ''' <summary>欄の見出し（name に見出しの文字。開けない）。</summary>
        Public Shared Function Header(title As String) As SearchResultRow
            If title Is Nothing Then Throw New ArgumentNullException(NameOf(title))
            Return New SearchResultRow("", title, "", EntryFlags.None, 0US, 0, DateTime.MinValue, MatchQuality.None,
                                       Array.Empty(Of TextRange)(), Nothing, Array.Empty(Of TextRange)(), SearchRowKind.Header)
        End Function

        ''' <summary>あいまい一致の区切りの見出しの文字（02 §3.6）。</summary>
        Public Const FuzzyDividerTitle As String = "あいまい一致"

        ''' <summary>
        ''' あいまい一致の項目の上に置く区切りの見出し（02 §3.6 の「区切り線で区別する」。M3-31）。見出しの行（開けない）で、一致の質をあいまい一致にして、
        ''' ほかの見出しと見分ける（<see cref="IsFuzzyDivider"/>。画面は文字の後ろに線を引く）。
        ''' </summary>
        Public Shared Function FuzzyDivider() As SearchResultRow
            Return New SearchResultRow("", FuzzyDividerTitle, "", EntryFlags.None, 0US, 0, DateTime.MinValue, MatchQuality.Fuzzy,
                                       Array.Empty(Of TextRange)(), Nothing, Array.Empty(Of TextRange)(), SearchRowKind.Header)
        End Function

        ''' <summary>あいまい一致の区切りの見出しか（<see cref="FuzzyDivider"/>）。</summary>
        Public ReadOnly Property IsFuzzyDivider As Boolean
            Get
                Return Kind = SearchRowKind.Header AndAlso Quality = MatchQuality.Fuzzy
            End Get
        End Property

        ''' <summary>
        ''' 索引にない場所の行（候補表示で、索引の外の場所や、索引から消えた場所。M1-86）。名前と場所はパスから作る。大きさ・更新日時は、
        ''' 確かめたときに分かったもの（分からなければ 0・<see cref="DateTime.MinValue"/>）。
        ''' </summary>
        Public Shared Function ForPath(fullPath As String, isFolder As Boolean, status As SearchRowStatus, Optional size As Long = 0,
                                       Optional lastWriteTimeUtc As DateTime = Nothing) As SearchResultRow
            If String.IsNullOrEmpty(fullPath) Then Throw New ArgumentException("パスが空です。", NameOf(fullPath))
            Dim name As String = Nothing
            Dim location As String = Nothing
            SplitPath(fullPath, name, location)
            Return New SearchResultRow(fullPath, name, location, If(isFolder, EntryFlags.Directory, EntryFlags.None), 0US, size,
                                       If(lastWriteTimeUtc = Nothing, DateTime.MinValue, lastWriteTimeUtc), MatchQuality.None,
                                       Array.Empty(Of TextRange)(), Nothing, Array.Empty(Of TextRange)(), SearchRowKind.Item, status)
        End Function

        ''' <summary>パスの名前と場所（親のフォルダ）。ドライブの直下（<c>C:\</c>）と共有（<c>\\server\share</c>）は、それ自体が名前で、場所は空。</summary>
        Private Shared Sub SplitPath(fullPath As String, ByRef name As String, ByRef location As String)
            Dim trimmed As String = If(fullPath.Length > 3, fullPath.TrimEnd("\"c), fullPath)
            Dim cut As Integer = trimmed.LastIndexOf("\"c)
            name = trimmed
            location = ""
            If cut > 0 AndAlso Not (trimmed.StartsWith("\\", StringComparison.Ordinal) AndAlso trimmed.IndexOf("\"c, 2) = cut) AndAlso cut < trimmed.Length - 1 Then
                name = trimmed.Substring(cut + 1)
                location = trimmed.Substring(0, cut)
                If location.Length = 2 AndAlso location(1) = ":"c Then location &= "\"
            End If
        End Sub

        ''' <summary>
        ''' 確かめて見つかった場所の行（候補表示で、索引にない場所の有無を確かめたとき。M1 のレビュー）。属性（クラウドのみ・隠しなど）・大きさ・
        ''' 更新日時は、読んだ項目のもの。名前と場所はパスから作る（<see cref="ForPath"/> と同じ）。
        ''' </summary>
        Public Shared Function ForEntry(fullPath As String, entry As FileEntry) As SearchResultRow
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            Dim row As SearchResultRow = ForPath(fullPath, entry.IsDirectory, SearchRowStatus.Normal, entry.Size, entry.LastWriteTimeUtc)
            Return New SearchResultRow(row.FullPath, row.Name, row.Location, RootScanner.FlagsOf(entry), 0US, row.Size, row.LastWriteTimeUtc, MatchQuality.None,
                                       Array.Empty(Of TextRange)(), Nothing, Array.Empty(Of TextRange)(), SearchRowKind.Item, SearchRowStatus.Normal)
        End Function

        ''' <summary>
        ''' アイコンのキー（<see cref="IconKey.ForName"/>。Nothing なら、ファイルごとのアイコンを取る）。ファイルごとのアイコンは、ファイルに触れるので、
        ''' 状態を確かめた行（<see cref="SearchRowStatus.Normal"/>）で、クラウドのみでないものに限る（04 §9。確かめていない・見つからない・
        ''' つながらない場所は拡張子のアイコンにする。止まった NAS でアイコンのスレッドを待たせず、クラウドのみかの判定を通らない場所に触れない）。
        ''' </summary>
        Public ReadOnly Property ShellIconKey As String
            Get
                Dim avoidFile As Boolean = (Flags And EntryFlags.CloudOnly) <> 0 OrElse Status <> SearchRowStatus.Normal
                Return IconKey.ForName(Name, IsFolder, avoidFile)
            End Get
        End Property

        ''' <summary>行の種類（項目か、欄の見出しか）。</summary>
        Public ReadOnly Property Kind As SearchRowKind

        ''' <summary>場所の状態（索引にある・ない、見つからない、つながらない）。</summary>
        Public ReadOnly Property Status As SearchRowStatus

        ''' <summary>表示用のフルパス（開くときに使う）。</summary>
        Public ReadOnly Property FullPath As String

        ''' <summary>
        ''' 名前。ルートのフォルダは、ルートのパスの最後の部分（ドライブの直下・共有はパス全体。<see cref="RootName"/>。07 §1 #47）。
        ''' </summary>
        Public ReadOnly Property Name As String

        ''' <summary>場所（親のフォルダの表示用のフルパス。ルートのフォルダは、ルートのパスの名前より前の部分。ドライブの直下・共有は空）。</summary>
        Public ReadOnly Property Location As String

        ''' <summary>
        ''' 表示用の表記（候補表示の行で、利用の記録に覚えた表示用の表記〔<see cref="CandidatePath.DisplayPath"/>〕が <see cref="FullPath"/> と違うとき。
        ''' 02 §4.2、07 §1 #315）。場所の列の文字（<see cref="DisplayLocation"/>）と、開く先（呼び出し側が、今も同じ場所を指すかを確かめてから）に使う。
        ''' ほかの操作（ファイル操作・パスのコピー・ドラッグ・索引への反映・開けなかったときの索引からの削除）は <see cref="FullPath"/>。なければ Nothing。
        ''' </summary>
        Public ReadOnly Property DisplayPath As String

        ''' <summary>場所の列に出す文字（<see cref="DisplayPath"/> があれば、その親のフォルダ。なければ <see cref="Location"/>）。</summary>
        Public ReadOnly Property DisplayLocation As String

        Public ReadOnly Property Flags As EntryFlags
        Public ReadOnly Property RootId As UShort

        ''' <summary>フォルダか。</summary>
        Public ReadOnly Property IsFolder As Boolean
            Get
                Return (Flags And EntryFlags.Directory) <> 0
            End Get
        End Property

        ''' <summary>大きさ（バイト。フォルダは 0）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>更新日時（UTC。分からなければ <see cref="DateTime.MinValue"/>）。</summary>
        Public ReadOnly Property LastWriteTimeUtc As DateTime

        ''' <summary>一致の質。</summary>
        Public ReadOnly Property Quality As MatchQuality

        ''' <summary>名前の中の、強調する範囲（<see cref="Name"/> の中の位置。始まりの順で、重ならない）。</summary>
        Public ReadOnly Property NameHighlights As IReadOnlyList(Of TextRange)

        ''' <summary>本文検索の結果の文書の番号（<c>md_doc.id</c>。抜粋を作るのに使う。名前検索・候補の行は 0。M3-08）。</summary>
        Public Property DocumentId As Long

        ''' <summary>本文検索の結果の抜粋（後から作る。まだなければ Nothing。UI スレッドで書き、読む。M3-08）。</summary>
        Public ReadOnly Property SnippetText As String
            Get
                Return _snippetText
            End Get
        End Property

        ''' <summary>抜粋の中の、強調する範囲（抜粋がなければ空）。</summary>
        Public ReadOnly Property SnippetHighlights As IReadOnlyList(Of TextRange)
            Get
                Return If(_snippetHighlights, CType(Array.Empty(Of TextRange)(), IReadOnlyList(Of TextRange)))
            End Get
        End Property

        Private _snippetText As String
        Private _snippetHighlights As IReadOnlyList(Of TextRange)

        ''' <summary>抜粋を付ける（本文検索の結果の行。一覧に見えている行の分だけ、後から作って付ける。M3-08）。</summary>
        Public Sub SetSnippet(text As String, highlights As IReadOnlyList(Of TextRange))
            _snippetText = If(text, "")
            _snippetHighlights = highlights
        End Sub

        ''' <summary>ピンの別名に一致した語があれば、その別名（名前の後ろに添える。02 §3.8。なければ Nothing）。</summary>
        Public ReadOnly Property [Alias] As String

        ''' <summary>別名の中の、強調する範囲（別名がなければ空）。</summary>
        Public ReadOnly Property AliasHighlights As IReadOnlyList(Of TextRange)

        ''' <summary>
        ''' 名前を変えた後の行（M3-16）。パス・名前・場所を newFullPath のものにし、属性・大きさ・更新日時・状態・一致の質・文書の番号は引き継ぐ（強調・別名・
        ''' 抜粋は、新しい名前・場所に合わないので外す）。見出しの行なら InvalidOperationException。
        ''' </summary>
        Public Function WithPath(newFullPath As String) As SearchResultRow
            If Kind <> SearchRowKind.Item Then Throw New InvalidOperationException("見出しの行にはパスがない")
            Dim placed As SearchResultRow = ForPath(newFullPath, IsFolder, Status)
            Return New SearchResultRow(newFullPath, placed.Name, placed.Location, Flags, RootId, Size, LastWriteTimeUtc, Quality,
                                       Array.Empty(Of TextRange)(), Nothing, Array.Empty(Of TextRange)(), SearchRowKind.Item, Status) With {.DocumentId = DocumentId}
        End Function

        ''' <summary>
        ''' 表示用の表記を添えた行（<see cref="DisplayPath"/>。候補表示の行を、場所を確かめた行に替えるときに引き継ぐ。07 §1 #315）。ほかはそのまま
        ''' （抜粋も）。displayPath が空か <see cref="FullPath"/> と同じなら、表示用の表記のない行。見出しの行なら InvalidOperationException。
        ''' </summary>
        Public Function WithDisplayPath(displayPath As String) As SearchResultRow
            If Kind <> SearchRowKind.Item Then Throw New InvalidOperationException("見出しの行にはパスがない")
            Dim row As New SearchResultRow(FullPath, Name, Location, Flags, RootId, Size, LastWriteTimeUtc, Quality, NameHighlights, [Alias], AliasHighlights,
                                           Kind, Status, displayPath) With {.DocumentId = DocumentId}
            If _snippetText IsNot Nothing Then row.SetSnippet(_snippetText, _snippetHighlights)
            Return row
        End Function

    End Class

    ''' <summary>検索結果を表示用の行にする（02 §3.8、M1-85）。</summary>
    Public NotInheritable Class SearchResultRows

        Private Sub New()
        End Sub

        ''' <summary>DateTime で表せる最後の FILETIME（これより後の値は、壊れた更新日時として「分からない」にする）。</summary>
        Private Shared ReadOnly MaxFileTime As Long = DateTime.MaxValue.ToFileTimeUtc()

        ''' <summary>
        ''' rows のうち、oldPath の行と（フォルダなら）その配下の行を、newPath の下へ付け替えた新しい一覧（名前の変更の後。M3-16）。ほかの行・見出しはそのまま
        ''' （同じものを使う）。当てはまる行がなければ Nothing。比べるときは、末尾の区切りと大文字小文字を区別しない。
        ''' </summary>
        Public Shared Function Relocate(rows As IEnumerable(Of SearchResultRow), oldPath As String, newPath As String) As List(Of SearchResultRow)
            If rows Is Nothing Then Throw New ArgumentNullException(NameOf(rows))
            If String.IsNullOrEmpty(oldPath) Then Throw New ArgumentException("元のパスが空です。", NameOf(oldPath))
            If String.IsNullOrEmpty(newPath) Then Throw New ArgumentException("新しいパスが空です。", NameOf(newPath))
            Dim source As String = TrimSeparator(oldPath)
            Dim prefix As String = If(source.EndsWith("\", StringComparison.Ordinal), source, source & "\")
            Dim target As String = TrimSeparator(newPath)
            Dim result As New List(Of SearchResultRow)()
            Dim changed As Boolean = False
            For Each row As SearchResultRow In rows
                If row.Kind = SearchRowKind.Item Then
                    Dim fullPath As String = TrimSeparator(row.FullPath)
                    If String.Equals(fullPath, source, StringComparison.OrdinalIgnoreCase) Then
                        result.Add(row.WithPath(target))
                        changed = True
                        Continue For
                    End If
                    If fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                        result.Add(row.WithPath(If(target.EndsWith("\", StringComparison.Ordinal), target, target & "\") & fullPath.Substring(prefix.Length)))
                        changed = True
                        Continue For
                    End If
                End If
                result.Add(row)
            Next
            Return If(changed, result, Nothing)
        End Function

        ''' <summary>末尾の区切りを除く（ドライブの直下 <c>C:\</c> はそのまま）。</summary>
        Private Shared Function TrimSeparator(path As String) As String
            Return If(path.Length > 3, path.TrimEnd("\"c), path)
        End Function

        ''' <summary>
        ''' result の上位（<see cref="NameSearchResult.Top"/>。並べた順）を、表示用の行にする。検索したのと同じ読み取りのロックの中で呼ぶ。
        ''' 一致箇所の強調は <see cref="MatchHighlighter"/>（あいまい一致の項目は、一致した文字も）。quickAccess（検索に使った利用実績・ピンの写し）があれば、
        ''' ピンの別名に語が一致した行に別名を添える。あいまい一致の項目（並びの最後にまとまる）の上には、区切りの見出し（<see cref="SearchResultRow.FuzzyDivider"/>）を置く。
        ''' unavailableRoots（未接続のルートの番号。<see cref="IndexService.GetUnavailableRootIds"/>）のルートの項目は <see cref="SearchRowStatus.RootUnavailable"/>（M1-90）。
        ''' fullPathMode（フルパス照合で検索した。M3-33a）なら、ピンの別名は照合に使っていないので、別名を添えない。
        ''' </summary>
        Public Shared Function Create(index As NameIndex, result As NameSearchResult, query As SearchQuery, Optional quickAccess As QuickAccessSnapshot = Nothing,
                                      Optional cancellationToken As CancellationToken = Nothing,
                                      Optional unavailableRoots As ICollection(Of UShort) = Nothing,
                                      Optional fullPathMode As Boolean = False) As List(Of SearchResultRow)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If result Is Nothing Then Throw New ArgumentNullException(NameOf(result))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            Dim highlighter As New MatchHighlighter(query, index.Normalizer)
            Dim aliases As Dictionary(Of Integer, List(Of String)) = If(highlighter.HasNameTerms AndAlso Not fullPathMode, AliasesOf(index, quickAccess), Nothing)
            Dim rows As New List(Of SearchResultRow)(result.Top.Count)
            For i As Integer = 0 To result.Top.Count - 1
                If (i And 255) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim hit As SearchHit = result.Top(i)
                If hit.Quality = MatchQuality.Fuzzy AndAlso (i = 0 OrElse result.Top(i - 1).Quality <> MatchQuality.Fuzzy) Then rows.Add(SearchResultRow.FuzzyDivider())
                Dim entry As Integer = hit.EntryIndex
                Dim fullPath As String = index.GetFullPath(entry)
                Dim name As String = Nothing
                Dim location As String = Nothing
                ' ルートは、索引の名前（ルートのパス）の最後の部分を名前、その前を場所にする。ほかは、フルパスから名前（と区切り）を除いたものが場所
                SplitName(index, entry, fullPath, name, location)
                Dim flags As EntryFlags = index.GetFlags(entry)
                Dim isFile As Boolean = (flags And EntryFlags.Directory) = 0
                Dim lastWrite As Long = index.GetLastWriteTime(entry)
                Dim [alias] As String = Nothing
                Dim aliasHighlights As IReadOnlyList(Of TextRange) = Array.Empty(Of TextRange)()
                Dim candidates As List(Of String) = Nothing
                If aliases IsNot Nothing AndAlso aliases.TryGetValue(entry, candidates) Then
                    For Each candidate As String In candidates
                        Dim found As IReadOnlyList(Of TextRange) = highlighter.HighlightTerms(candidate)
                        If found.Count > 0 Then
                            [alias] = candidate
                            aliasHighlights = found
                            Exit For
                        End If
                    Next
                End If
                Dim rootId As UShort = index.GetRootId(entry)
                rows.Add(New SearchResultRow(fullPath, name, location, flags, rootId, index.GetSize(entry),
                                             If(lastWrite > 0 AndAlso lastWrite <= MaxFileTime, DateTime.FromFileTimeUtc(lastWrite), DateTime.MinValue), hit.Quality,
                                             If(hit.Quality = MatchQuality.Fuzzy, highlighter.HighlightFuzzy(name, isFile, [alias]), highlighter.Highlight(name, isFile)),
                                             [alias], aliasHighlights, SearchRowKind.Item, StatusOf(rootId, unavailableRoots)))
            Next
            Return rows
        End Function

        ''' <summary>
        ''' 候補表示の場所（M1-86）を、表示用の行にする（読み取りのロックの中で呼ぶ）。索引にある場所は索引の大きさ・更新日時で、ない場所は
        ''' <see cref="SearchRowStatus.NotIndexed"/> の行にする（有無は、呼び出し側が UI スレッドの外で確かめる）。並びは candidates のまま。
        ''' unavailableRoots のルートの項目は <see cref="SearchRowStatus.RootUnavailable"/>（M1-90）。索引は照合用の表記（<see cref="CandidatePath.Path"/>）で
        ''' 引き、表示用の表記（<see cref="CandidatePath.DisplayPath"/>）が照合用と違えば、行に添える（<see cref="SearchResultRow.DisplayPath"/>。07 §1 #315）。
        ''' </summary>
        Public Shared Function FromCandidates(index As NameIndex, candidates As IEnumerable(Of CandidatePath),
                                              Optional unavailableRoots As ICollection(Of UShort) = Nothing) As List(Of SearchResultRow)
            If candidates Is Nothing Then Throw New ArgumentNullException(NameOf(candidates))
            Dim rows As New List(Of SearchResultRow)()
            For Each candidate As CandidatePath In candidates
                Dim found As Integer = If(index Is Nothing, -1, index.FindPath(candidate.Path))
                Dim row As SearchResultRow = If(found < 0 OrElse index.IsDeleted(found),
                                                SearchResultRow.ForPath(candidate.Path, candidate.IsFolder, SearchRowStatus.NotIndexed),
                                                ForEntry(index, found, unavailableRoots))
                rows.Add(If(String.Equals(candidate.DisplayPath, candidate.Path, StringComparison.Ordinal), row, row.WithDisplayPath(candidate.DisplayPath)))
            Next
            Return rows
        End Function

        ''' <summary>
        ''' 索引の項目 entry の行（名前・場所・属性・大きさ・更新日時は索引のもの。強調なし）。読み取りのロックの中で呼ぶ。unavailableRoots のルートの項目は
        ''' <see cref="SearchRowStatus.RootUnavailable"/>。候補表示と本文検索の結果（M3-08）で使う。
        ''' </summary>
        Friend Shared Function ForEntry(index As NameIndex, entry As Integer, unavailableRoots As ICollection(Of UShort)) As SearchResultRow
            Dim fullPath As String = index.GetFullPath(entry)
            Dim name As String = Nothing
            Dim location As String = Nothing
            SplitName(index, entry, fullPath, name, location)
            Dim lastWrite As Long = index.GetLastWriteTime(entry)
            Dim rootId As UShort = index.GetRootId(entry)
            Return New SearchResultRow(fullPath, name, location, index.GetFlags(entry), rootId, index.GetSize(entry),
                                       If(lastWrite > 0 AndAlso lastWrite <= MaxFileTime, DateTime.FromFileTimeUtc(lastWrite), DateTime.MinValue),
                                       MatchQuality.None, Array.Empty(Of TextRange)(), Nothing, Array.Empty(Of TextRange)(), SearchRowKind.Item,
                                       StatusOf(rootId, unavailableRoots))
        End Function

        ''' <summary>索引にある項目の状態（ルートが未接続なら RootUnavailable）。</summary>
        Private Shared Function StatusOf(rootId As UShort, unavailableRoots As ICollection(Of UShort)) As SearchRowStatus
            Return If(unavailableRoots IsNot Nothing AndAlso unavailableRoots.Contains(rootId), SearchRowStatus.RootUnavailable, SearchRowStatus.Normal)
        End Function

        ''' <summary>項目の名前と場所（ルートのフォルダは、ルートのパスの最後の部分と、その前。表示と同じ規則）。</summary>
        Private Shared Sub SplitName(index As NameIndex, entry As Integer, fullPath As String, ByRef name As String, ByRef location As String)
            Dim parent As Integer = index.GetParent(entry)
            If parent < 0 Then
                Dim chars As Char() = fullPath.ToCharArray()
                Dim nameStart As Integer = RootName.NameStart(chars, 0, chars.Length)
                name = fullPath.Substring(nameStart)
                location = If(nameStart = 0, "", fullPath.Substring(0, nameStart).TrimEnd("\"c))
                If location.Length = 2 AndAlso location(1) = ":"c Then location &= "\"
            Else
                name = index.GetName(entry)
                Dim cut As Integer = fullPath.Length - name.Length - If(index.EndsWithSeparator(parent), 0, 1)
                location = If(cut > 0, fullPath.Substring(0, cut), index.GetFullPath(parent))
            End If
        End Sub

        ''' <summary>ピンの別名（表示用の元の表記）を、項目の番号ごとに引く（別名つきのピンだけ。索引にない・削除済みは除く）。</summary>
        Private Shared Function AliasesOf(index As NameIndex, quickAccess As QuickAccessSnapshot) As Dictionary(Of Integer, List(Of String))
            Dim aliases As New Dictionary(Of Integer, List(Of String))()
            If quickAccess Is Nothing Then Return aliases
            For Each pin As QuickAccessEntry In quickAccess.Entries.Values
                If Not pin.IsPinned OrElse String.IsNullOrWhiteSpace(pin.Alias) Then Continue For
                Dim found As Integer = index.FindPath(pin.Path)
                If found < 0 OrElse index.IsDeleted(found) Then Continue For
                Dim list As List(Of String) = Nothing
                If Not aliases.TryGetValue(found, list) Then
                    list = New List(Of String)()
                    aliases(found) = list
                End If
                list.Add(pin.Alias)
            Next
            Return aliases
        End Function

    End Class

    ''' <summary>
    ''' 一致箇所の強調（02 §3.8、03 §1.2、M1-85。07 §1 #73）。名前に当てる語（除外でない名前の語。OR の中のものも）の現れる所をすべてと、
    ''' <c>ext:</c> の拡張子（ファイルの名前の末尾の「. + 拡張子」）と、正規表現の語（除外でないもの）が名前に一致した所を強調する。パスを含む語・
    ''' ワイルドカード・除外の語は強調しない（一致した場所が名前の中にあるとは限らないため）。名前の語は、照合と同じ正規化をかけて探し、元の表記の位置に戻す
    ''' （<see cref="TextNormalizer.NormalizeWithMap"/>）。正規表現は、照合と同じく元の表記に当てる（M3-32）。
    ''' 作った後は状態を変えないので、複数のスレッドから使ってよい。
    ''' </summary>
    Public NotInheritable Class MatchHighlighter

        Private ReadOnly _normalizer As TextNormalizer
        Private ReadOnly _terms As String()
        Private ReadOnly _extensions As String()

        ''' <summary>名前の語ごとの、あいまい一致（<see cref="_terms"/> と同じ並び。短い語は Nothing）。</summary>
        Private ReadOnly _fuzzy As FuzzyMatcher()

        ''' <summary>正規表現の語（除外でないもの。正しくないパターンは除く）。</summary>
        Private ReadOnly _regexes As Regex()

        Public Sub New(query As SearchQuery, normalizer As TextNormalizer)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            _normalizer = normalizer
            Dim terms As New List(Of String)()
            Dim extensions As New List(Of String)()
            Dim regexes As New List(Of Regex)()
            For Each term As QueryTerm In query.Terms
                If term.Negated Then Continue For
                Select Case term.Kind
                    Case TermKind.Name
                        Dim normalized As String = normalizer.Normalize(term.Argument)
                        If normalized.Length > 0 AndAlso Not terms.Contains(normalized) Then terms.Add(normalized)
                    Case TermKind.Regex
                        Try
                            regexes.Add(RegexPattern.Create(term.Argument))
                        Catch ex As SearchPatternException
                            ' 検索で知らせている（強調しないだけ）
                        End Try
                    Case TermKind.Extension
                        For Each extension As String In term.Extensions
                            Dim normalized As String = normalizer.Normalize(extension).TrimStart("."c)
                            If normalized.Length > 0 AndAlso Not extensions.Contains(normalized) Then extensions.Add(normalized)
                        Next
                End Select
            Next
            _terms = terms.ToArray()
            _extensions = extensions.ToArray()
            _regexes = regexes.ToArray()
            _fuzzy = _terms.Select(Function(term) If(term.Length >= FuzzyMatcher.MinimumLength, New FuzzyMatcher(term), Nothing)).ToArray()
        End Sub

        ''' <summary>名前に当てる語があるか（なければ、別名を添えることもない）。</summary>
        Public ReadOnly Property HasNameTerms As Boolean
            Get
                Return _terms.Length > 0
            End Get
        End Property

        ''' <summary>名前の中の強調する範囲（名前の語と、ファイルなら <c>ext:</c> の拡張子）。</summary>
        Public Function Highlight(name As String, isFile As Boolean) As IReadOnlyList(Of TextRange)
            Dim ranges As IReadOnlyList(Of TextRange) = Find(name, If(isFile, _extensions, Array.Empty(Of String)()))
            If _regexes.Length = 0 OrElse String.IsNullOrEmpty(name) Then Return ranges
            ' 正規表現が名前に一致した所（M3-32。空の一致は強調しない。時間の上限を超えたら、その正規表現は強調しない）
            Dim all As New List(Of TextRange)(ranges)
            For Each regex As Regex In _regexes
                Try
                    For Each found As Match In regex.Matches(name)
                        If found.Length > 0 Then all.Add(New TextRange(found.Index, found.Length))
                    Next
                Catch ex As RegexMatchTimeoutException
                    ' 強調しないだけ
                End Try
            Next
            Return Merge(all)
        End Function

        ''' <summary>
        ''' あいまい一致の項目の名前の強調する範囲（M3-31）。ふつうの強調（<see cref="Highlight"/>）に、名前に部分一致しない名前の語（3 文字以上）の、あいまい一致した
        ''' 文字を加える（02 §3.6 の例: <c>mdexp</c> → <b>M</b>ark<b>d</b>own<b>Exp</b>lorer）。alias（行に添えるピンの別名）に部分一致する語は、別名で満たしたので加えない。
        ''' </summary>
        Public Function HighlightFuzzy(name As String, isFile As Boolean, Optional [alias] As String = Nothing) As IReadOnlyList(Of TextRange)
            Dim ranges As New List(Of TextRange)(Highlight(name, isFile))
            If String.IsNullOrEmpty(name) Then Return ranges
            Dim normalized As NormalizedText = _normalizer.NormalizeWithMap(name)
            Dim chars As Char() = normalized.Text.ToCharArray()
            ' 別名に部分一致した語は、別名で満たしたので、名前のあいまい一致は強調しない
            Dim aliasText As String = If(String.IsNullOrEmpty([alias]), Nothing, _normalizer.Normalize([alias]))
            For i As Integer = 0 To _terms.Length - 1
                If _fuzzy(i) Is Nothing OrElse normalized.Text.IndexOf(_terms(i), StringComparison.Ordinal) >= 0 Then Continue For
                If aliasText IsNot Nothing AndAlso aliasText.IndexOf(_terms(i), StringComparison.Ordinal) >= 0 Then Continue For
                Dim positions As Integer() = _fuzzy(i).Positions(chars, 0, chars.Length)
                If positions Is Nothing Then Continue For
                For Each position As Integer In positions
                    ranges.Add(normalized.ToOriginalRange(position, 1))
                Next
            Next
            Return Merge(ranges)
        End Function

        ''' <summary>text（ピンの別名など）の中の、名前の語の現れる範囲。</summary>
        Public Function HighlightTerms(text As String) As IReadOnlyList(Of TextRange)
            Return Find(text, Array.Empty(Of String)())
        End Function

        Private Function Find(text As String, extensions As String()) As IReadOnlyList(Of TextRange)
            If String.IsNullOrEmpty(text) OrElse (_terms.Length = 0 AndAlso extensions.Length = 0) Then Return Array.Empty(Of TextRange)()
            Dim normalized As NormalizedText = _normalizer.NormalizeWithMap(text)
            Dim ranges As New List(Of TextRange)()
            For Each term As String In _terms
                Dim position As Integer = normalized.Text.IndexOf(term, StringComparison.Ordinal)
                While position >= 0
                    ranges.Add(normalized.ToOriginalRange(position, term.Length))
                    position = normalized.Text.IndexOf(term, position + term.Length, StringComparison.Ordinal)
                End While
            Next
            For Each extension As String In extensions
                Dim suffix As String = "." & extension
                If normalized.Text.Length > suffix.Length AndAlso normalized.Text.EndsWith(suffix, StringComparison.Ordinal) Then
                    ranges.Add(normalized.ToOriginalRange(normalized.Text.Length - suffix.Length, suffix.Length))
                End If
            Next
            Return Merge(ranges)
        End Function

        ''' <summary>範囲を始まりの順に並べ、重なる・接するものをつなぐ。</summary>
        Private Shared Function Merge(ranges As List(Of TextRange)) As IReadOnlyList(Of TextRange)
            If ranges.Count = 0 Then Return Array.Empty(Of TextRange)()
            ranges.Sort(Function(x, y) x.Start.CompareTo(y.Start))
            Dim merged As New List(Of TextRange)()
            Dim start As Integer = ranges(0).Start
            Dim [end] As Integer = ranges(0).Start + ranges(0).Length
            For i As Integer = 1 To ranges.Count - 1
                If ranges(i).Start <= [end] Then
                    [end] = Math.Max([end], ranges(i).Start + ranges(i).Length)
                Else
                    merged.Add(New TextRange(start, [end] - start))
                    start = ranges(i).Start
                    [end] = ranges(i).Start + ranges(i).Length
                End If
            Next
            merged.Add(New TextRange(start, [end] - start))
            Return merged
        End Function

    End Class

End Namespace
