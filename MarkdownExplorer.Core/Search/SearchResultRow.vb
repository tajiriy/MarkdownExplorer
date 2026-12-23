Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports System.Text.RegularExpressions

Namespace Search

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

End Namespace
