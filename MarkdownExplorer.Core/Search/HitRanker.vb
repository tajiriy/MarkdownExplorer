Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess

Namespace Search

    ''' <summary>
    ''' 検索結果の並び（02 §3.7、M1-72・M1-79・M3-30）。
    ''' - グループ 1: 利用実績がある（現在のスコアが <see cref="UsageThreshold"/> 以上）か、ピン留めした項目。スコアの高い順、同点は一致の質の順。
    ''' - グループ 2: そのほかの項目。一致の質（完全一致 &gt; 前方一致 &gt; 単語の先頭 &gt; 部分一致）の順。
    ''' - グループ 3: あいまい一致（<see cref="MatchQuality.Fuzzy"/>。利用実績・ピンがあっても）。あいまい一致のスコアの高い順。
    ''' - どれも、それでも同じならパスが浅い順、次に名前順（フォルダの一覧と同じ、数を数として比べる順。<see cref="NaturalStringComparer"/>）、
    '''   最後に番号の順（並びを 1 つに決めるため）。
    '''
    ''' パスの深さは、いちばん外側のルートからの深さ（07 §1 #52）。ルートの項目自身は 0、その直下は 1。サブルート（外側のルートの中にあるルート）は、
    ''' 外側のルートからの深さ（<c>D:\</c> の中の <c>D:\proj\docs</c> は 2）にして、外側のルートの中の項目と並びをそろえる。ほかのルートの中にない
    ''' ルートどうしは、登録した場所の深さに左右されないよう、どれも 0 から数える。フォルダごとに番号の順（親が先）に 1 回だけ求める。
    ''' 名前順では、ルートのフォルダは最後の部分を名前にする（<see cref="RootName"/>）。
    ''' 読み取りのロックの中で作り、同じロックの中で使う。作った後は状態を変えないので、複数のスレッドから同時に比べてよい。
    ''' </summary>
    Friend NotInheritable Class HitRanker
        Implements IComparer(Of SearchHit)

        Private ReadOnly _index As NameIndex

        ''' <summary>フォルダの項目の番号ごとの、パスの深さ（255 で頭打ち）。</summary>
        Private ReadOnly _folderDepths As Byte()

        ''' <summary>グループ 1 に入れる利用実績の下限（02 §3.7。2 か月近く前に 1 回開いただけの項目〔約 0.06〕を、使ったことのない完全一致より先にしない）。</summary>
        Public Const UsageThreshold As Double = 0.5

        ''' <summary>グループ 1 の項目の番号 → 利用実績・ピン（なければ空）。</summary>
        Private ReadOnly _boosts As Dictionary(Of Integer, QuickAccessEntry)

        ''' <summary>
        ''' グループ 1 の項目の印（項目の番号のビット。グループ 1 がなければ Nothing）。比べるたびに辞書を引かず、ビットを見るだけで済ませる
        ''' （辞書を引くのは、両方がグループ 1 のときだけ。100 万件で約 125KB）。
        ''' </summary>
        Private ReadOnly _boostBits As Long()

        ''' <param name="quickAccess">利用実績・ピン（M1-78。Nothing ならグループ 1 はない）。パスから項目の番号を、この索引で引く。</param>
        Public Sub New(index As NameIndex, cancellationToken As CancellationToken, Optional quickAccess As QuickAccessSnapshot = Nothing)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            _index = index
            _boosts = ResolveBoosts(index, quickAccess)
            If _boosts.Count > 0 Then
                _boostBits = New Long((index.Count + 63) \ 64 - 1) {}
                For Each entry As Integer In _boosts.Keys
                    _boostBits(entry >> 6) = _boostBits(entry >> 6) Or (1L << (entry And 63))
                Next
            End If
            _folderDepths = FolderDepthsOf(index, cancellationToken)
        End Sub

        ''' <summary>索引ごとの、フォルダの深さの表と、それを求めたときの木の形の版（入力のたびに求め直さない。索引がなくなれば一緒に消える。RF-19）。</summary>
        Private Shared ReadOnly DepthCache As New Runtime.CompilerServices.ConditionalWeakTable(Of NameIndex, Tuple(Of Integer, Byte()))()
        Private Shared ReadOnly DepthCacheGate As New Object()

        ''' <summary>
        ''' フォルダの項目の番号ごとの、パスの深さ（255 で頭打ち）。木の形が変わっていなければ（<see cref="NameIndex.StructureVersion"/>）前に求めたものを使う。
        ''' 読み取りのロックの中で呼ぶので、その間に木の形は変わらない。返した表は読むだけにする。
        ''' </summary>
        Friend Shared Function FolderDepthsOf(index As NameIndex, cancellationToken As CancellationToken) As Byte()
            Dim version As Integer = index.StructureVersion
            Dim cached As Tuple(Of Integer, Byte()) = Nothing
            SyncLock DepthCacheGate
                If DepthCache.TryGetValue(index, cached) AndAlso cached.Item1 = version Then Return cached.Item2
            End SyncLock
            Dim depths As Byte() = ComputeFolderDepths(index, cancellationToken)
            SyncLock DepthCacheGate
                DepthCache.Remove(index)
                DepthCache.Add(index, Tuple.Create(version, depths))
            End SyncLock
            Return depths
        End Function

        Private Shared Function ComputeFolderDepths(index As NameIndex, cancellationToken As CancellationToken) As Byte()
            Dim depths As Byte() = New Byte(index.Count - 1) {}
            ' ルートの深さ: いちばん外側のルート（自分を含む、自分を内側に持つルートのうち、パスがいちばん浅いもの）からの深さ
            Dim roots As List(Of Integer) = index.Roots.Where(Function(root) Not index.IsDeleted(root)).ToList()
            Dim rootPaths As Dictionary(Of Integer, String) = roots.ToDictionary(Function(root) root, Function(root) index.GetName(root))
            For Each root As Integer In roots
                Dim own As Integer = RootDepth(rootPaths(root))
                Dim outermost As Integer = own
                For Each other As Integer In roots
                    If RootPath.IsSameOrInside(rootPaths(root), rootPaths(other)) Then outermost = Math.Min(outermost, RootDepth(rootPaths(other)))
                Next
                depths(root) = Clamp(own - outermost)
            Next
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            For slot As Integer = 0 To index.FolderCount - 1
                If (slot And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = index.GetFolderPath(slot, chars, start, length)
                If index.IsDeleted(entry) Then Continue For
                Dim parent As Integer = index.GetParent(entry)
                If parent >= 0 Then depths(entry) = Clamp(depths(parent) + 1)
            Next
            Return depths
        End Function

        ''' <summary>
        ''' グループ 1 に入る項目（利用実績が下限以上か、ピン留めしたもの）を、パスから項目の番号に引く（辞書の件数〔数百から数千〕だけ引くので、
        ''' 項目ごとにパスを作らない。04 §5）。索引にない・削除済みのものは除く。
        ''' </summary>
        Private Shared Function ResolveBoosts(index As NameIndex, quickAccess As QuickAccessSnapshot) As Dictionary(Of Integer, QuickAccessEntry)
            Dim boosts As New Dictionary(Of Integer, QuickAccessEntry)()
            If quickAccess Is Nothing Then Return boosts
            For Each entry As QuickAccessEntry In quickAccess.Entries.Values
                If Not entry.IsPinned AndAlso entry.Score < UsageThreshold Then Continue For
                Dim found As Integer = index.FindPath(entry.Path)
                If found < 0 OrElse index.IsDeleted(found) Then Continue For
                ' 別の表記のパスが同じ項目に当たったら（大文字小文字だけが違う、など）、スコアの高いほうを取り、どちらかがピンならピンとする
                Dim existing As QuickAccessEntry = Nothing
                If boosts.TryGetValue(found, existing) Then
                    Dim pinned As QuickAccessEntry = If(entry.IsPinned, entry, existing)
                    entry = New QuickAccessEntry(pinned.PathKey, pinned.Path, Math.Max(entry.Score, existing.Score), entry.IsPinned OrElse existing.IsPinned, pinned.Alias)
                End If
                boosts(found) = entry
            Next
            Return boosts
        End Function

        ''' <summary>項目がグループ 1 に入るなら、その利用実績・ピン（入らなければ Nothing）。</summary>
        Public Function BoostOf(entry As Integer) As QuickAccessEntry
            If Not IsBoosted(entry) Then Return Nothing
            Dim boost As QuickAccessEntry = Nothing
            _boosts.TryGetValue(entry, boost)
            Return boost
        End Function

        Private Function IsBoosted(entry As Integer) As Boolean
            Return _boostBits IsNot Nothing AndAlso entry >= 0 AndAlso (entry >> 6) < _boostBits.Length AndAlso (_boostBits(entry >> 6) And (1L << (entry And 63))) <> 0
        End Function

        ''' <summary>ルートのパスの深さ（ドライブの直下・共有の直下は 0。その下の階層ごとに 1）。</summary>
        Friend Shared Function RootDepth(rootPath As String) As Integer
            Dim body As String
            If rootPath.StartsWith("\\", StringComparison.Ordinal) Then
                ' \\server\share の後ろ（共有名のない \\server は 0）
                Dim serverEnd As Integer = rootPath.IndexOf("\"c, 2)
                If serverEnd < 0 Then Return 0
                Dim shareEnd As Integer = rootPath.IndexOf("\"c, serverEnd + 1)
                body = If(shareEnd < 0, "", rootPath.Substring(shareEnd + 1))
            Else
                body = If(rootPath.Length > 3, rootPath.Substring(3), "")
            End If
            body = body.Trim("\"c)
            If body.Length = 0 Then Return 0
            Return body.Split("\"c).Length
        End Function

        Private Shared Function Clamp(depth As Integer) As Byte
            Return CByte(Math.Min(depth, 255))
        End Function

        ''' <summary>項目のパスの深さ。</summary>
        Public Function DepthOf(entry As Integer) As Integer
            If _index.IsDirectory(entry) Then Return _folderDepths(entry)
            Dim parent As Integer = _index.GetParent(entry)
            ' 親のないファイルはない（ルートはフォルダ）が、あれば最も浅いものとして扱う
            If parent < 0 Then Return 0
            Return Math.Min(_folderDepths(parent) + 1, 255)
        End Function

        ''' <summary>x が y より前なら負、後なら正（同じ項目でなければ 0 にならない）。</summary>
        Public Function Compare(x As SearchHit, y As SearchHit) As Integer Implements IComparer(Of SearchHit).Compare
            If x.EntryIndex = y.EntryIndex Then Return 0
            ' あいまい一致（グループ 3）は、利用実績・ピンによらず最後。あいまい一致どうしはスコアの高い順（02 §3.7。M3-30）
            Dim fuzzyX As Boolean = x.Quality = MatchQuality.Fuzzy
            Dim fuzzyY As Boolean = y.Quality = MatchQuality.Fuzzy
            If fuzzyX <> fuzzyY Then Return If(fuzzyX, 1, -1)
            If fuzzyX Then
                If x.FuzzyScore <> y.FuzzyScore Then Return If(x.FuzzyScore > y.FuzzyScore, -1, 1)
                Return CompareTail(x, y)
            End If
            If _boostBits IsNot Nothing Then
                Dim boostedX As Boolean = IsBoosted(x.EntryIndex)
                Dim boostedY As Boolean = IsBoosted(y.EntryIndex)
                ' グループ 1（利用実績・ピン）が先。グループ 1 どうしはスコアの高い順
                If boostedX <> boostedY Then Return If(boostedX, -1, 1)
                If boostedX Then
                    Dim scoreX As Double = _boosts(x.EntryIndex).Score
                    Dim scoreY As Double = _boosts(y.EntryIndex).Score
                    If scoreX <> scoreY Then Return If(scoreX > scoreY, -1, 1)
                End If
            End If
            If x.Quality <> y.Quality Then Return If(x.Quality > y.Quality, -1, 1)
            Return CompareTail(x, y)
        End Function

        ''' <summary>グループと質（あいまい一致ならスコア）が同じ項目どうしの並び: パスが浅い順、名前順、番号の順。</summary>
        Private Function CompareTail(x As SearchHit, y As SearchHit) As Integer
            Dim depthX As Integer = DepthOf(x.EntryIndex)
            Dim depthY As Integer = DepthOf(y.EntryIndex)
            If depthX <> depthY Then Return depthX.CompareTo(depthY)
            Dim charsX As Char() = Nothing
            Dim startX As Integer
            Dim lengthX As Integer
            Dim charsY As Char() = Nothing
            Dim startY As Integer
            Dim lengthY As Integer
            LoadName(x.EntryIndex, charsX, startX, lengthX)
            LoadName(y.EntryIndex, charsY, startY, lengthY)
            Dim result As Integer = NaturalStringComparer.Compare(charsX, startX, lengthX, charsY, startY, lengthY)
            If result <> 0 Then Return result
            Return x.EntryIndex.CompareTo(y.EntryIndex)
        End Function

        ''' <summary>名前順に使う表示用の名前（ルートのフォルダは、ルートのパスの最後の部分）の場所。</summary>
        Private Sub LoadName(entry As Integer, ByRef chars As Char(), ByRef start As Integer, ByRef length As Integer)
            LoadDisplayName(_index, entry, chars, start, length)
        End Sub

        ''' <summary>
        ''' 項目の表示用の名前（ルートのフォルダは、ルートのパスの最後の部分。<see cref="RootName"/>）の、名前プールの中の場所（文字列を作らない）。
        ''' </summary>
        Friend Shared Sub LoadDisplayName(index As NameIndex, entry As Integer, ByRef chars As Char(), ByRef start As Integer, ByRef length As Integer)
            Dim offset As Integer = index.GetNameOffset(entry)
            chars = index.Names.GetChunk(offset >> NamePool.ChunkShift)
            start = offset And (NamePool.ChunkSize - 1)
            length = index.GetNameLength(entry)
            If index.GetParent(entry) < 0 AndAlso index.IsDirectory(entry) Then
                Dim nameEnd As Integer = start + length
                start = RootName.NameStart(chars, start, length)
                length = nameEnd - start
            End If
        End Sub

        ''' <summary>
        ''' hits のうち、並びの先頭から limit 件を並べて返す（02 §3.1 の表示の上限。04 §5: 全件は並べず、limit 件のヒープで選んでから並べる）。
        ''' hits は書き換えない。
        ''' </summary>
        Public Function SelectTop(hits As IReadOnlyList(Of SearchHit), limit As Integer, cancellationToken As CancellationToken) As List(Of SearchHit)
            Return TopSelector.SelectTop(hits, limit, Me, cancellationToken)
        End Function

    End Class

    ''' <summary>
    ''' 一致した項目から、並びの先頭の limit 件を選んで並べる（04 §5: 全件は並べず、limit 件のヒープで選んでから並べる。M1-72・M1-85a。本文検索〔M3-07〕も使う）。
    ''' hits は書き換えない。比べ方（comparer）は、同じ項目でなければ 0 を返さないこと（並びを 1 つに決める）。
    ''' </summary>
    Friend NotInheritable Class TopSelector

        Private Sub New()
        End Sub

        Public Shared Function SelectTop(Of T)(hits As IReadOnlyList(Of T), limit As Integer, comparer As IComparer(Of T),
                                               cancellationToken As CancellationToken) As List(Of T)
            If limit <= 0 OrElse hits.Count = 0 Then Return New List(Of T)()
            If hits.Count <= limit Then
                Dim all As New List(Of T)(hits)
                all.Sort(comparer)
                Return all
            End If
            ' 並びの後ろのものが根に来るヒープ（limit 件）。根より前のものが来たら入れ替える
            Dim heap As T() = New T(limit - 1) {}
            Dim count As Integer = 0
            For i As Integer = 0 To hits.Count - 1
                If (i And &HFFFF) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim hit As T = hits(i)
                If count < limit Then
                    heap(count) = hit
                    SiftUp(heap, count, comparer)
                    count += 1
                ElseIf comparer.Compare(hit, heap(0)) < 0 Then
                    heap(0) = hit
                    SiftDown(heap, count, comparer)
                End If
            Next
            Dim top As New List(Of T)(heap)
            top.Sort(comparer)
            Return top
        End Function

        Private Shared Sub SiftUp(Of T)(heap As T(), position As Integer, comparer As IComparer(Of T))
            Dim item As T = heap(position)
            While position > 0
                Dim parent As Integer = (position - 1) \ 2
                If comparer.Compare(heap(parent), item) >= 0 Then Exit While
                heap(position) = heap(parent)
                position = parent
            End While
            heap(position) = item
        End Sub

        Private Shared Sub SiftDown(Of T)(heap As T(), count As Integer, comparer As IComparer(Of T))
            Dim item As T = heap(0)
            Dim position As Integer = 0
            While True
                Dim child As Integer = position * 2 + 1
                If child >= count Then Exit While
                If child + 1 < count AndAlso comparer.Compare(heap(child + 1), heap(child)) > 0 Then child += 1
                If comparer.Compare(item, heap(child)) >= 0 Then Exit While
                heap(position) = heap(child)
                position = child
            End While
            heap(position) = item
        End Sub

    End Class

    ''' <summary>
    ''' 列の順の並び（02 §3.7 の「列見出しのクリックで、名前・場所・更新日時・サイズの順にも並べ替えられる」。M1-85a）。すべての一致から、その列の順で
    ''' 上位を選ぶ（<see cref="TopSelector"/>）。あいまい一致（02 §3.6）は、区切り線の下に出すので、どの順でもほかの一致の後ろに置く（M3-30）。
    ''' フォルダの一覧と同じく、フォルダはどの順でもファイルより前に置く。同じ値なら名前順（昇順）、
    ''' それでも同じなら番号の順（並びを 1 つに決める）。名前は、数を数として比べる順（<see cref="NaturalStringComparer"/>）。
    ''' 場所（親のフォルダ）は、フォルダの木の順（ルートはパスの順、同じ親の中は名前順で、深さ優先の行きがけ順）で比べる。並べる前にフォルダごとの順位を
    ''' 1 回だけ求め、比べるときは親の順位の数を比べるだけにする（長いパスどうしを比べると、数十万件の一致で目標の時間を超えるため。07 §1 #74）。
    ''' ルートのフォルダは、自分の順位を場所の順位とする（ルートの親は索引にないため）。読み取りのロックの中で作り、同じロックの中で使う。
    ''' </summary>
    Friend NotInheritable Class ColumnRanker
        Implements IComparer(Of SearchHit)

        Private ReadOnly _index As NameIndex
        Private ReadOnly _column As SearchSortColumn
        Private ReadOnly _descending As Boolean

        ''' <summary>フォルダの項目の番号ごとの、木の順の順位（場所の順のときだけ作る。塊に分けた配列なので、大きなオブジェクトのヒープに入らない）。</summary>
        Private ReadOnly _folderRanks As ChunkedArray(Of Integer)

        Public Sub New(index As NameIndex, column As SearchSortColumn, descending As Boolean, Optional cancellationToken As CancellationToken = Nothing)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If column = SearchSortColumn.Relevance Then Throw New ArgumentOutOfRangeException(NameOf(column), "関連度順は HitRanker で並べます。")
            _index = index
            _column = column
            _descending = descending
            If column = SearchSortColumn.Location Then _folderRanks = FolderRanksOf(index, cancellationToken)
        End Sub

        ''' <summary>索引ごとの、場所の順の順位と、それを求めたときの木の形の版（打ち進めるたびに求め直さない）。索引がなくなれば一緒に消える。</summary>
        Private Shared ReadOnly RankCache As New Runtime.CompilerServices.ConditionalWeakTable(Of NameIndex, Tuple(Of Integer, ChunkedArray(Of Integer)))()
        Private Shared ReadOnly RankCacheGate As New Object()

        ''' <summary>
        ''' 場所の順の順位（木の形が変わっていなければ、前に求めたものを使う。<see cref="NameIndex.StructureVersion"/>）。読み取りのロックの中で呼ぶので、
        ''' その間に木の形は変わらない。複数の検索が同時に求めても、どれも同じ結果になる。
        ''' </summary>
        Friend Shared Function FolderRanksOf(index As NameIndex, cancellationToken As CancellationToken) As ChunkedArray(Of Integer)
            Dim version As Integer = index.StructureVersion
            Dim cached As Tuple(Of Integer, ChunkedArray(Of Integer)) = Nothing
            SyncLock RankCacheGate
                If RankCache.TryGetValue(index, cached) AndAlso cached.Item1 = version Then Return cached.Item2
            End SyncLock
            Dim ranks As ChunkedArray(Of Integer) = ComputeFolderRanks(index, cancellationToken)
            SyncLock RankCacheGate
                RankCache.Remove(index)
                RankCache.Add(index, Tuple.Create(version, ranks))
            End SyncLock
            Return ranks
        End Function

        ''' <summary>
        ''' フォルダごとの、木の順（深さ優先の行きがけ順。ルートはパスの順、同じ親の中は名前順）の順位を、項目の番号で引ける形で求める
        ''' （比べるときにフォルダの番号を 2 分探索で引かない）。
        ''' </summary>
        Private Shared Function ComputeFolderRanks(index As NameIndex, cancellationToken As CancellationToken) As ChunkedArray(Of Integer)
            Dim total As Integer = index.Count
            Dim folders As Integer = index.FolderCount
            ' 親ごとの子のフォルダのつながり（フォルダの番号で持つ。項目の番号 + 1 を入れ、0 はなし）。フォルダの番号から項目の番号への表も作る
            Dim slotEntries As Integer() = New Integer(folders - 1) {}
            Dim firstChild As Integer() = New Integer(folders - 1) {}
            Dim nextSibling As Integer() = New Integer(folders - 1) {}
            Dim roots As New List(Of Integer)()
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            For slot As Integer = 0 To folders - 1
                slotEntries(slot) = index.GetFolderPath(slot, chars, start, length)
            Next
            Dim slotOf As Func(Of Integer, Integer) = Function(entry) Array.BinarySearch(slotEntries, entry)
            For slot As Integer = folders - 1 To 0 Step -1
                If (slot And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = slotEntries(slot)
                If index.IsDeleted(entry) Then Continue For
                Dim parent As Integer = index.GetParent(entry)
                If parent < 0 Then
                    roots.Add(entry)
                Else
                    Dim parentSlot As Integer = slotOf(parent)
                    nextSibling(slot) = firstChild(parentSlot)
                    firstChild(parentSlot) = entry + 1
                End If
            Next
            ' ルートどうしはパス（ルートの名前はパス全体）で、同じ親の中は表示用の名前で比べる（数を数として比べる順）
            Dim byName As Comparison(Of Integer) =
                Function(x, y)
                    Dim charsX As Char() = Nothing
                    Dim startX As Integer
                    Dim lengthX As Integer
                    Dim charsY As Char() = Nothing
                    Dim startY As Integer
                    Dim lengthY As Integer
                    If index.GetParent(x) < 0 Then
                        Dim offsetX As Integer = index.GetNameOffset(x)
                        charsX = index.Names.GetChunk(offsetX >> NamePool.ChunkShift)
                        startX = offsetX And (NamePool.ChunkSize - 1)
                        lengthX = index.GetNameLength(x)
                        Dim offsetY As Integer = index.GetNameOffset(y)
                        charsY = index.Names.GetChunk(offsetY >> NamePool.ChunkShift)
                        startY = offsetY And (NamePool.ChunkSize - 1)
                        lengthY = index.GetNameLength(y)
                    Else
                        HitRanker.LoadDisplayName(index, x, charsX, startX, lengthX)
                        HitRanker.LoadDisplayName(index, y, charsY, startY, lengthY)
                    End If
                    Dim result As Integer = NaturalStringComparer.Compare(charsX, startX, lengthX, charsY, startY, lengthY)
                    Return If(result <> 0, result, x.CompareTo(y))
                End Function
            Dim ranks As New ChunkedArray(Of Integer)()
            ranks.EnsureCapacity(total)
            Dim rank As Integer = 0
            Dim stack As New Stack(Of Integer)()
            roots.Sort(byName)
            For i As Integer = roots.Count - 1 To 0 Step -1
                stack.Push(roots(i))
            Next
            Dim siblings As New List(Of Integer)()
            While stack.Count > 0
                If (rank And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = stack.Pop()
                ranks(entry) = rank
                rank += 1
                Dim child As Integer = firstChild(slotOf(entry))
                If child = 0 Then Continue While
                siblings.Clear()
                While child <> 0
                    siblings.Add(child - 1)
                    child = nextSibling(slotOf(child - 1))
                End While
                siblings.Sort(byName)
                For i As Integer = siblings.Count - 1 To 0 Step -1
                    stack.Push(siblings(i))
                Next
            End While
            Return ranks
        End Function

        Public Function Compare(x As SearchHit, y As SearchHit) As Integer Implements IComparer(Of SearchHit).Compare
            If x.EntryIndex = y.EntryIndex Then Return 0
            Dim fuzzyX As Boolean = x.Quality = MatchQuality.Fuzzy
            Dim fuzzyY As Boolean = y.Quality = MatchQuality.Fuzzy
            If fuzzyX <> fuzzyY Then Return If(fuzzyX, 1, -1)
            Dim folderX As Boolean = _index.IsDirectory(x.EntryIndex)
            Dim folderY As Boolean = _index.IsDirectory(y.EntryIndex)
            If folderX <> folderY Then Return If(folderX, -1, 1)
            Dim result As Integer
            Select Case _column
                Case SearchSortColumn.Name
                    result = CompareNames(x.EntryIndex, y.EntryIndex)
                Case SearchSortColumn.Location
                    result = CompareLocations(x.EntryIndex, y.EntryIndex)
                Case SearchSortColumn.Modified
                    result = _index.GetLastWriteTime(x.EntryIndex).CompareTo(_index.GetLastWriteTime(y.EntryIndex))
                Case SearchSortColumn.Size
                    result = _index.GetSize(x.EntryIndex).CompareTo(_index.GetSize(y.EntryIndex))
            End Select
            If _descending Then result = -result
            If result <> 0 Then Return result
            If _column <> SearchSortColumn.Name Then
                result = CompareNames(x.EntryIndex, y.EntryIndex)
                If result <> 0 Then Return result
            End If
            Return x.EntryIndex.CompareTo(y.EntryIndex)
        End Function

        Private Function CompareNames(x As Integer, y As Integer) As Integer
            Dim charsX As Char() = Nothing
            Dim startX As Integer
            Dim lengthX As Integer
            Dim charsY As Char() = Nothing
            Dim startY As Integer
            Dim lengthY As Integer
            HitRanker.LoadDisplayName(_index, x, charsX, startX, lengthX)
            HitRanker.LoadDisplayName(_index, y, charsY, startY, lengthY)
            Return NaturalStringComparer.Compare(charsX, startX, lengthX, charsY, startY, lengthY)
        End Function

        Private Function CompareLocations(x As Integer, y As Integer) As Integer
            Return LocationRank(x).CompareTo(LocationRank(y))
        End Function

        ''' <summary>場所の順位（親のフォルダの、木の順の順位。ルートのフォルダは自分の順位）。</summary>
        Private Function LocationRank(entry As Integer) As Integer
            Dim parent As Integer = _index.GetParent(entry)
            Return _folderRanks(If(parent >= 0, parent, entry))
        End Function

    End Class

End Namespace
