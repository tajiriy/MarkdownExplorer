Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>検索で一致した項目（M1-65）。</summary>
    Public Structure SearchHit

        Public Sub New(entryIndex As Integer, quality As MatchQuality)
            Me.EntryIndex = entryIndex
            Me.Quality = quality
        End Sub

        ''' <summary>
        ''' 項目の番号（<see cref="NameIndex"/> の中）。詰め直しで変わるので、検索したのと同じ読み取りのロックの中で使い、ロックの外へ持ち越さない。
        ''' </summary>
        Public ReadOnly Property EntryIndex As Integer

        ''' <summary>一致の質。</summary>
        Public ReadOnly Property Quality As MatchQuality

        Public Overrides Function ToString() As String
            Return EntryIndex.ToString(Globalization.CultureInfo.InvariantCulture) & ":" & Quality.ToString()
        End Function

    End Structure

    ''' <summary>
    ''' 名前索引の検索（04 §5、M1-65・M1-70）。エントリの列を塊ごとに読み（<see cref="NameIndex.GetEntryChunk"/>）、削除済みの項目を飛ばして、
    ''' モード・範囲（<see cref="SearchOptions"/>）で絞り、クエリを満たす項目を集める。読み取りのロックの中で呼ぶ（<see cref="IndexStore.Read"/>）。
    ''' </summary>
    Public NotInheritable Class NameSearcher

        Private Sub New()
        End Sub

        ''' <summary>
        ''' query を満たす項目を、番号の小さい順に返す。空のクエリ（<see cref="SearchQuery.IsEmpty"/>）なら空。options が Nothing なら、モードは
        ''' 「すべて」で範囲は全体。cancellationToken は塊ごとに見る。
        ''' </summary>
        ''' <exception cref="NotSupportedException">まだ扱えない種類の語がある。</exception>
        ''' <exception cref="OperationCanceledException">取り消された。</exception>
        Public Shared Function Search(index As NameIndex, query As SearchQuery, Optional options As SearchOptions = Nothing,
                                      Optional cancellationToken As CancellationToken = Nothing) As NameSearchResult
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If options Is Nothing Then options = New SearchOptions()
            Dim hits As New List(Of SearchHit)()
            If query.IsEmpty Then Return New NameSearchResult(hits, False)
            Dim matcher As New QueryMatcher(query, index.Normalizer)
            Dim scope As Integer = -1
            If options.ScopePath IsNot Nothing Then
                scope = index.FindPath(options.ScopePath)
                If scope < 0 OrElse Not index.IsDirectory(scope) Then Return New NameSearchResult(hits, True)
            End If
            Dim filter As New EntryFilter(options, scope, index.Normalizer)
            filter.Prepare(index, cancellationToken)
            matcher.Prepare(index, cancellationToken)
            Dim cursor As New EntryCursor(index)
            ' 範囲の配下は、範囲のフォルダより後の番号（親は子より前）と、範囲の中のサブルート以降にしかない
            Dim first As Integer = filter.FirstEntry
            For chunk As Integer = first >> ChunkedArray(Of Integer).ChunkShift To index.EntryChunkCount - 1
                cancellationToken.ThrowIfCancellationRequested()
                Dim entries As EntryChunk = index.GetEntryChunk(chunk)
                cursor.SetChunk(entries)
                Dim flags As EntryFlags() = entries.Flags
                For position As Integer = Math.Max(0, first - entries.Start) To entries.Count - 1
                    If (flags(position) And EntryFlags.Deleted) <> 0 Then Continue For
                    cursor.MoveTo(position)
                    If Not filter.Accepts(cursor) Then Continue For
                    Dim quality As MatchQuality = matcher.Match(cursor)
                    If quality <> MatchQuality.None Then hits.Add(New SearchHit(entries.Start + position, quality))
                Next
            Next
            Return New NameSearchResult(hits, False)
        End Function

    End Class

    ''' <summary>
    ''' モードと範囲での絞り込み（02 §3.2・§3.3、M1-70）。<see cref="Prepare"/> の後は状態を変えないので、走査は複数のスレッドから同時に行ってよい。
    ''' </summary>
    Friend NotInheritable Class EntryFilter

        Private ReadOnly _mode As SearchMode

        ''' <summary>Markdown の拡張子（モードが Markdown のときだけ）。<c>ext:</c> と同じ当て方（07 §1 #50）。</summary>
        Private ReadOnly _markdown As ExtensionTermMatcher

        ''' <summary>範囲のフォルダの番号（範囲がなければ -1）。</summary>
        Private ReadOnly _scope As Integer

        ''' <summary>フォルダの項目の番号ごとの、範囲の配下か（<see cref="Prepare"/> で作る。範囲がなければ Nothing）。</summary>
        Private _inside As Boolean()

        ''' <summary>範囲の配下がありうる最初の番号（<see cref="Prepare"/> で決める。範囲がなければ 0）。</summary>
        Public ReadOnly Property FirstEntry As Integer
            Get
                Return _first
            End Get
        End Property

        Private _first As Integer

        Public Sub New(options As SearchOptions, scope As Integer, normalizer As TextNormalizer)
            _mode = options.Mode
            _scope = scope
            If _mode = SearchMode.Markdown Then
                Dim extensions As IEnumerable(Of String) = If(options.MarkdownExtensions, CType(Array.Empty(Of String)(), IReadOnlyList(Of String)))
                _markdown = New ExtensionTermMatcher(extensions.Where(Function(extension) extension IsNot Nothing).
                    Select(Function(extension) normalizer.Normalize(extension.Trim()).TrimStart("."c)))
            End If
        End Sub

        ''' <summary>
        ''' 範囲があれば、フォルダごとに範囲の配下かを求める。
        ''' - 範囲の中にある別のルート（サブルート。外側のルートの走査はそこで止まり、親が -1 の別の木になる）は、パスで範囲の配下と決める。
        ''' - ほかのフォルダは、親が範囲か範囲の配下なら配下。フォルダのパスのキャッシュの順（番号の小さい順で、親が先）に求める。
        ''' 配下は、範囲より後の番号と、範囲の中のサブルート（範囲より前に足したこともある）以降にしかないので、走査はその最小の番号から始められる。
        ''' </summary>
        Public Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            If _scope < 0 Then Return
            Dim inside As Boolean() = New Boolean(index.Count - 1) {}
            _first = _scope + 1
            Dim scopePath As String = index.GetFullPath(_scope)
            For Each root As Integer In index.Roots
                If root = _scope OrElse index.IsDeleted(root) Then Continue For
                Dim rootName As String = index.GetName(root)
                If RootPath.IsSameOrInside(rootName, scopePath) AndAlso Not String.Equals(rootName, scopePath, StringComparison.OrdinalIgnoreCase) Then
                    inside(root) = True
                    If root < _first Then _first = root
                End If
            Next
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            For slot As Integer = 0 To index.FolderCount - 1
                If (slot And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = index.GetFolderPath(slot, chars, start, length)
                If index.IsDeleted(entry) Then Continue For
                Dim parent As Integer = index.GetParent(entry)
                If parent < 0 Then Continue For
                inside(entry) = parent = _scope OrElse inside(parent)
            Next
            _inside = inside
        End Sub

        ''' <summary>カーソルの項目が、モードと範囲に当てはまるか。</summary>
        Public Function Accepts(entry As EntryCursor) As Boolean
            Dim isFolder As Boolean = (entry.Flags And EntryFlags.Directory) <> 0
            Select Case _mode
                Case SearchMode.Folders
                    If Not isFolder Then Return False
                Case SearchMode.Files
                    If isFolder Then Return False
                Case SearchMode.Markdown
                    If isFolder OrElse _markdown.Match(entry) = MatchQuality.None Then Return False
            End Select
            If _scope >= 0 Then
                Dim parent As Integer = entry.Parent
                If parent < 0 Then
                    ' ルート: 範囲の中のサブルートなら配下
                    If Not _inside(entry.EntryIndex) Then Return False
                ElseIf Not (parent = _scope OrElse _inside(parent)) Then
                    Return False
                End If
            End If
            Return True
        End Function

    End Class

End Namespace
