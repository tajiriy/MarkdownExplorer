Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>検索で一致した項目（M1-65）。8 バイトに収める（前回のヒットとして索引の件数だけ持つことがあるため。04 §5）。</summary>
    Public Structure SearchHit

        Public Sub New(entryIndex As Integer, quality As MatchQuality, Optional fuzzyScore As Integer = 0)
            Me.EntryIndex = entryIndex
            Me.Quality = quality
            Me.FuzzyScore = CShort(Math.Max(Short.MinValue, Math.Min(Short.MaxValue, fuzzyScore)))
        End Sub

        ''' <summary>
        ''' 項目の番号（<see cref="NameIndex"/> の中）。詰め直しで変わるので、検索したのと同じ読み取りのロックの中で使い、ロックの外へ持ち越さない。
        ''' </summary>
        Public ReadOnly Property EntryIndex As Integer

        ''' <summary>一致の質。</summary>
        Public ReadOnly Property Quality As MatchQuality

        ''' <summary>あいまい一致のスコア（<see cref="MatchQuality.Fuzzy"/> のときだけ。大きいほど良い。16 ビットに収めたもの）。</summary>
        Public ReadOnly Property FuzzyScore As Short

        Public Overrides Function ToString() As String
            Return EntryIndex.ToString(Globalization.CultureInfo.InvariantCulture) & ":" & Quality.ToString()
        End Function

    End Structure

    ''' <summary>
    ''' 名前索引の検索（04 §5、M1-65・M1-70・M1-71）。エントリの列を塊ごとに並列に読み（<see cref="NameIndex.GetEntryChunk"/>）、削除済みの項目を
    ''' 飛ばして、モード・範囲（<see cref="SearchOptions"/>）で絞り、クエリを満たす項目を集める。読み取りのロックの中で呼ぶ
    ''' （<see cref="IndexStore.Read"/>。並列の走査の間も、呼んだスレッドがロックを持ち続ける）。入力のたびに前の検索を取り消すには
    ''' <see cref="NameSearchRunner"/> を使う。
    ''' </summary>
    Public NotInheritable Class NameSearcher

        Private Sub New()
        End Sub

        ''' <summary>
        ''' query を満たす項目を探す。すべての項目（番号の小さい順）と、並びの先頭から上限までの項目（02 §3.7 の順）と総数を返す。
        ''' 空のクエリ（<see cref="SearchQuery.IsEmpty"/>）なら空。options が Nothing なら、モードは「すべて」、範囲は全体、上限は 1,000 件。
        ''' cancellationToken は塊ごとに見る。
        ''' </summary>
        ''' <exception cref="SearchPatternException">正規表現の語のパターンが正しくない。</exception>
        ''' <exception cref="System.Text.RegularExpressions.RegexMatchTimeoutException">正規表現の照合が時間の上限を超えた。</exception>
        ''' <exception cref="OperationCanceledException">取り消された。</exception>
        Public Shared Function Search(index As NameIndex, query As SearchQuery, Optional options As SearchOptions = Nothing,
                                      Optional cancellationToken As CancellationToken = Nothing) As NameSearchResult
            Return Run(index, query, options, Nothing, cancellationToken)
        End Function

        ''' <summary>
        ''' 前回の検索のヒット（candidates。番号の小さい順）だけを照合し直す（インクリメンタル最適化。04 §5、M1-81）。結果は <see cref="Search"/> と
        ''' 同じ形。ヒットが前回のヒットに含まれることは、呼び出し側が確かめておく（<see cref="PreviousSearch.CanRefine"/>）。
        ''' </summary>
        Friend Shared Function Refine(index As NameIndex, query As SearchQuery, options As SearchOptions, candidates As IReadOnlyList(Of SearchHit),
                                      cancellationToken As CancellationToken) As NameSearchResult
            If candidates Is Nothing Then Throw New ArgumentNullException(NameOf(candidates))
            Return Run(index, query, options, candidates, cancellationToken)
        End Function

        ''' <summary>検索の本体。candidates が Nothing なら全件を、あればその項目だけを照合する。</summary>
        Private Shared Function Run(index As NameIndex, query As SearchQuery, options As SearchOptions, candidates As IReadOnlyList(Of SearchHit),
                                    cancellationToken As CancellationToken) As NameSearchResult
            ' 正規表現の語があれば、検索全体に時間の上限を付ける（照合 1 回ごとの上限だけでは、100 万件で足し合わせて長くなる。B-FT-05）
            If query Is Nothing OrElse Not query.Terms.Any(Function(term) term.Kind = TermKind.Regex) Then Return RunCore(index, query, options, candidates, cancellationToken)
            Dim budgetTime As TimeSpan = If(options Is Nothing, New SearchOptions().RegexBudget, options.RegexBudget)
            Using budget As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                budget.CancelAfter(budgetTime)
                Try
                    Return RunCore(index, query, options, candidates, budget.Token)
                Catch ex As OperationCanceledException When Not cancellationToken.IsCancellationRequested AndAlso budget.IsCancellationRequested
                    Throw New System.Text.RegularExpressions.RegexMatchTimeoutException("正規表現の検索が全体の時間の上限を超えました。")
                End Try
            End Using
        End Function

        ''' <summary>検索の本体（時間の上限の外側は <see cref="Run"/>）。</summary>
        Private Shared Function RunCore(index As NameIndex, query As SearchQuery, options As SearchOptions, candidates As IReadOnlyList(Of SearchHit),
                                        cancellationToken As CancellationToken) As NameSearchResult
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If options Is Nothing Then options = New SearchOptions()
            If options.MaxDegreeOfParallelism = 0 OrElse options.MaxDegreeOfParallelism < -1 Then
                Throw New ArgumentOutOfRangeException(NameOf(options), "MaxDegreeOfParallelism は -1 か 1 以上にします。")
            End If
            If options.Limit < 0 Then Throw New ArgumentOutOfRangeException(NameOf(options), "Limit は 0 以上にします。")
            Dim hits As New List(Of SearchHit)()
            If query.IsEmpty Then Return New NameSearchResult(hits, New List(Of SearchHit)(), False)
            Dim matcher As New QueryMatcher(query, index.Normalizer, PinAliases.Resolve(index, options.QuickAccess), options.Fuzzy, options.FullPath)
            ' 範囲のフォルダが索引になくても、その中にある別のルートの木は探す（「一部だけが索引の対象」。07 §1 #77）
            Dim scope As Integer = -1
            Dim scopePath As String = Nothing
            Dim scopeNotIndexed As Boolean = False
            If options.ScopePath IsNot Nothing Then
                scope = index.FindPath(options.ScopePath)
                If scope >= 0 AndAlso Not index.IsDirectory(scope) Then scope = -1
                scopeNotIndexed = scope < 0
                scopePath = If(scope >= 0, index.GetFullPath(scope), FolderPath.Normalize(options.ScopePath))
                If scopePath Is Nothing Then Return New NameSearchResult(hits, New List(Of SearchHit)(), True)
            End If
            Dim filter As New EntryFilter(options, scope, scopePath, index.Normalizer)
            Dim parallelOptions As New ParallelOptions With {.CancellationToken = cancellationToken, .MaxDegreeOfParallelism = options.MaxDegreeOfParallelism}
            ' 下ごしらえ（範囲と、語ごとのフォルダごとの表）は互いに独立なので、並列に行う（それぞれの中は、親を先に求めるので 1 スレッド。M1-82）
            Dim preparations As List(Of Action) = matcher.GetPreparations(index, cancellationToken)
            preparations.Add(Sub() filter.Prepare(index, cancellationToken))
            Try
                Parallel.Invoke(parallelOptions, preparations.ToArray())
            Catch ex As AggregateException When IsUniform(ex)
                Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.Flatten().InnerExceptions(0)).Throw()
                Throw
            End Try
            ' 塊ごとに並列に走査する（04 §5）。カーソルはスレッドごとに持ち、結果は塊ごとに分けて、最後に塊の順につなぐ（番号の小さい順を保つ）
            Dim parts As List(Of SearchHit)()
            If candidates Is Nothing Then
                ' 範囲の配下は、範囲のフォルダより後の番号（親は子より前）と、範囲の中のサブルート以降にしかない
                Dim first As Integer = filter.FirstEntry
                Dim firstChunk As Integer = first >> ChunkedArray(Of Integer).ChunkShift
                Dim chunkCount As Integer = index.EntryChunkCount - firstChunk
                If chunkCount <= 0 Then Return New NameSearchResult(hits, New List(Of SearchHit)(), scopeNotIndexed)
                parts = ScanInParallel(index, chunkCount, parallelOptions,
                                       Function(i As Integer, cursor As EntryCursor) ScanChunk(index, firstChunk + i, first, cursor, filter, matcher, cancellationToken))
            Else
                ' 前回のヒットを、塊ごとの区間に分ける（番号の小さい順に並んでいるので、塊が変わるところで切る）
                Dim starts As New List(Of Integer)()
                Dim previousChunk As Integer = -1
                For i As Integer = 0 To candidates.Count - 1
                    Dim chunk As Integer = candidates(i).EntryIndex >> ChunkedArray(Of Integer).ChunkShift
                    If chunk <> previousChunk Then
                        starts.Add(i)
                        previousChunk = chunk
                    End If
                Next
                If starts.Count = 0 Then Return New NameSearchResult(hits, New List(Of SearchHit)(), scopeNotIndexed)
                starts.Add(candidates.Count)
                parts = ScanInParallel(index, starts.Count - 1, parallelOptions,
                                       Function(i As Integer, cursor As EntryCursor) ScanCandidates(index, candidates, starts(i), starts(i + 1), cursor, filter, matcher, cancellationToken))
            End If
            cancellationToken.ThrowIfCancellationRequested()
            For Each partHits As List(Of SearchHit) In parts
                If partHits IsNot Nothing Then hits.AddRange(partHits)
            Next
            ' 上位の件数だけを部分ソートで選ぶ（04 §5。全件は並べない）。並べるものがなければ、深さの表も作らない（打ち間違いなど、一致のない入力で）
            Dim top As List(Of SearchHit)
            If hits.Count = 0 OrElse options.Limit = 0 Then
                top = New List(Of SearchHit)()
            ElseIf options.SortColumn = SearchSortColumn.Relevance Then
                top = New HitRanker(index, cancellationToken, options.QuickAccess).SelectTop(hits, options.Limit, cancellationToken)
            Else
                ' 列の順（M1-85a）。すべての一致から、その列の順で上位を選び直す（02 §3.7）
                top = TopSelector.SelectTop(hits, options.Limit, New ColumnRanker(index, options.SortColumn, options.SortDescending, cancellationToken), cancellationToken)
            End If
            Return New NameSearchResult(hits, top, scopeNotIndexed)
        End Function

        ''' <summary>
        ''' 並列の処理の例外が、すべて同じ型か（1 つだけのときも。複数のスレッドが同じ理由〔正規表現の時間の上限など。M3-32〕で同時に失敗したときも、
        ''' 包まずに 1 つとして投げ直すため）。
        ''' </summary>
        Private Shared Function IsUniform(ex As AggregateException) As Boolean
            Dim inner As IReadOnlyList(Of Exception) = ex.Flatten().InnerExceptions
            Return inner.Count > 0 AndAlso inner.All(Function(item) item.GetType() Is inner(0).GetType())
        End Function

        ''' <summary>
        ''' 0 から count - 1 までの区間を並列に scan し、区間ごとの結果を返す。カーソルはスレッドごとに作る。取り消されたら残りの区間は見ない
        ''' （呼び出し側が取り消しを確かめる）。走査の中の例外は、包まずにそのまま投げる。
        ''' </summary>
        Private Shared Function ScanInParallel(index As NameIndex, count As Integer, parallelOptions As ParallelOptions,
                                               scan As Func(Of Integer, EntryCursor, List(Of SearchHit))) As List(Of SearchHit)()
            Dim parts As List(Of SearchHit)() = New List(Of SearchHit)(count - 1) {}
            Dim cancellationToken As CancellationToken = parallelOptions.CancellationToken
            Try
                Parallel.For(0, count, parallelOptions,
                             Function() New EntryCursor(index),
                             Function(i As Integer, state As ParallelLoopState, cursor As EntryCursor) As EntryCursor
                                 If cancellationToken.IsCancellationRequested Then
                                     state.Stop()
                                     Return cursor
                                 End If
                                 parts(i) = scan(i, cursor)
                                 Return cursor
                             End Function,
                             Sub(cursor As EntryCursor)
                             End Sub)
            Catch ex As AggregateException When IsUniform(ex)
                Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.Flatten().InnerExceptions(0)).Throw()
                Throw
            End Try
            Return parts
        End Function

        ''' <summary>
        ''' 前回のヒットのうち candidates の first から last - 1 番目（同じ塊の項目）を照合し直し、一致した項目を返す（なければ Nothing）。
        ''' </summary>
        Private Shared Function ScanCandidates(index As NameIndex, candidates As IReadOnlyList(Of SearchHit), first As Integer, last As Integer,
                                               cursor As EntryCursor, filter As EntryFilter, matcher As QueryMatcher, cancellationToken As CancellationToken) As List(Of SearchHit)
            Dim entries As EntryChunk = index.GetEntryChunk(candidates(first).EntryIndex >> ChunkedArray(Of Integer).ChunkShift)
            cursor.SetChunk(entries)
            Dim flags As EntryFlags() = entries.Flags
            Dim hits As List(Of SearchHit) = Nothing
            ' 正規表現の語があるときだけ、256 件ごとに取り消し・時間の上限を見る（遅い正規表現が塊の終わりまで止まらないように。ふつうの検索は遅くしない。B-FT-05）
            Dim watchToken As Boolean = matcher.HasRegex
            For i As Integer = first To last - 1
                If watchToken AndAlso (i And 255) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim position As Integer = candidates(i).EntryIndex - entries.Start
                If (flags(position) And EntryFlags.Deleted) <> 0 Then Continue For
                cursor.MoveTo(position)
                If Not filter.Accepts(cursor) Then Continue For
                Dim fuzzyScore As Integer
                Dim quality As MatchQuality = matcher.Match(cursor, fuzzyScore)
                If quality = MatchQuality.None Then Continue For
                If hits Is Nothing Then hits = New List(Of SearchHit)()
                hits.Add(New SearchHit(entries.Start + position, quality, fuzzyScore))
            Next
            Return hits
        End Function

        ''' <summary>塊 1 つを走査し、一致した項目を返す（なければ Nothing）。番号が first より前の項目は見ない。</summary>
        Private Shared Function ScanChunk(index As NameIndex, chunk As Integer, first As Integer, cursor As EntryCursor,
                                          filter As EntryFilter, matcher As QueryMatcher, cancellationToken As CancellationToken) As List(Of SearchHit)
            Dim entries As EntryChunk = index.GetEntryChunk(chunk)
            cursor.SetChunk(entries)
            Dim flags As EntryFlags() = entries.Flags
            Dim hits As List(Of SearchHit) = Nothing
            Dim watchToken As Boolean = matcher.HasRegex
            For position As Integer = Math.Max(0, first - entries.Start) To entries.Count - 1
                If watchToken AndAlso (position And 255) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                If (flags(position) And EntryFlags.Deleted) <> 0 Then Continue For
                cursor.MoveTo(position)
                If Not filter.Accepts(cursor) Then Continue For
                Dim fuzzyScore As Integer
                Dim quality As MatchQuality = matcher.Match(cursor, fuzzyScore)
                If quality = MatchQuality.None Then Continue For
                If hits Is Nothing Then hits = New List(Of SearchHit)()
                hits.Add(New SearchHit(entries.Start + position, quality, fuzzyScore))
            Next
            Return hits
        End Function

    End Class

    ''' <summary>
    ''' モードと範囲での絞り込み（02 §3.2・§3.3、M1-70）。<see cref="Prepare"/> の後は状態を変えないので、走査は複数のスレッドから同時に行ってよい。
    ''' </summary>
    Friend NotInheritable Class EntryFilter

        Private ReadOnly _mode As SearchMode

        ''' <summary>Markdown の拡張子（モードが Markdown のときだけ）。<c>ext:</c> と同じ当て方（07 §1 #50）。</summary>
        Private ReadOnly _markdown As ExtensionTermMatcher

        ''' <summary>範囲のフォルダの番号（範囲がない、または範囲のフォルダが索引になければ -1）。</summary>
        Private ReadOnly _scope As Integer

        ''' <summary>範囲のフォルダのパス（範囲がなければ Nothing）。</summary>
        Private ReadOnly _scopePath As String

        ''' <summary>範囲が「このフォルダ直下」か（M4-02）。</summary>
        Private ReadOnly _childrenOnly As Boolean

        ''' <summary>フォルダの項目の番号ごとの、範囲の配下か（<see cref="Prepare"/> で作る。範囲がなければ Nothing）。</summary>
        Private _inside As Boolean()

        ''' <summary>範囲の配下がありうる最初の番号（<see cref="Prepare"/> で決める。範囲がなければ 0）。</summary>
        Public ReadOnly Property FirstEntry As Integer
            Get
                Return _first
            End Get
        End Property

        Private _first As Integer

        ''' <summary>scope は範囲のフォルダの番号（索引になければ -1）、scopePath はそのパス（範囲がなければ Nothing）。</summary>
        Public Sub New(options As SearchOptions, scope As Integer, scopePath As String, normalizer As TextNormalizer)
            _mode = options.Mode
            _scope = scope
            _scopePath = scopePath
            _childrenOnly = options.ScopeChildrenOnly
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
        ''' 範囲のフォルダが索引にないときは、範囲の中のサブルートの木だけが配下（なければ走査しない）。
        ''' 「このフォルダ直下」（M4-02）では、直下にあるサブルート（ルートのパスの親が範囲のフォルダ）だけを印にし、フォルダの配下は求めない
        ''' （<see cref="Accepts"/> は、親が範囲のフォルダかだけを見る）。
        ''' </summary>
        Public Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            If _scopePath Is Nothing Then Return
            Dim inside As Boolean() = New Boolean(index.Count - 1) {}
            _first = If(_scope >= 0, _scope + 1, Integer.MaxValue)
            Dim scopePath As String = _scopePath
            For Each root As Integer In index.Roots
                If root = _scope OrElse index.IsDeleted(root) Then Continue For
                Dim rootName As String = index.GetName(root)
                Dim included As Boolean = If(_childrenOnly,
                                             String.Equals(FolderPath.GetParent(rootName), scopePath, StringComparison.OrdinalIgnoreCase),
                                             RootPath.IsSameOrInside(rootName, scopePath) AndAlso Not String.Equals(rootName, scopePath, StringComparison.OrdinalIgnoreCase))
                If included Then
                    inside(root) = True
                    If root < _first Then _first = root
                End If
            Next
            If _childrenOnly Then
                _inside = inside
                Return
            End If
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
            If _scopePath IsNot Nothing Then
                Dim parent As Integer = entry.Parent
                If parent < 0 Then
                    ' ルート: 範囲の中のサブルート（直下だけなら、直下のサブルート）なら配下
                    If Not _inside(entry.EntryIndex) Then Return False
                ElseIf _childrenOnly Then
                    If parent <> _scope Then Return False
                ElseIf Not (parent = _scope OrElse _inside(parent)) Then
                    Return False
                End If
            End If
            Return True
        End Function

    End Class

End Namespace
