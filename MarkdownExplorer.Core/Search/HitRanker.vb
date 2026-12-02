Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess

Namespace Search

    ''' <summary>
    ''' 検索結果の並び（02 §3.7、M1-72・M1-79）。あいまい一致（グループ 3）は M3 で足す。
    ''' - グループ 1: 利用実績がある（現在のスコアが <see cref="UsageThreshold"/> 以上）か、ピン留めした項目。スコアの高い順、同点は一致の質の順。
    ''' - グループ 2: そのほかの項目。一致の質（完全一致 &gt; 前方一致 &gt; 単語の先頭 &gt; 部分一致）の順。
    ''' - どちらも、それでも同じならパスが浅い順、次に名前順（フォルダの一覧と同じ、数を数として比べる順。<see cref="NaturalStringComparer"/>）、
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
            _folderDepths = depths
        End Sub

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
            Dim offset As Integer = _index.GetNameOffset(entry)
            chars = _index.Names.GetChunk(offset >> NamePool.ChunkShift)
            start = offset And (NamePool.ChunkSize - 1)
            length = _index.GetNameLength(entry)
            If _index.GetParent(entry) < 0 AndAlso _index.IsDirectory(entry) Then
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
            If limit <= 0 OrElse hits.Count = 0 Then Return New List(Of SearchHit)()
            If hits.Count <= limit Then
                Dim all As New List(Of SearchHit)(hits)
                all.Sort(Me)
                Return all
            End If
            ' 並びの後ろのものが根に来るヒープ（limit 件）。根より前のものが来たら入れ替える
            Dim heap As SearchHit() = New SearchHit(limit - 1) {}
            Dim count As Integer = 0
            For i As Integer = 0 To hits.Count - 1
                If (i And &HFFFF) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim hit As SearchHit = hits(i)
                If count < limit Then
                    heap(count) = hit
                    SiftUp(heap, count)
                    count += 1
                ElseIf Compare(hit, heap(0)) < 0 Then
                    heap(0) = hit
                    SiftDown(heap, count)
                End If
            Next
            Dim top As New List(Of SearchHit)(heap)
            top.Sort(Me)
            Return top
        End Function

        Private Sub SiftUp(heap As SearchHit(), position As Integer)
            Dim item As SearchHit = heap(position)
            While position > 0
                Dim parent As Integer = (position - 1) \ 2
                If Compare(heap(parent), item) >= 0 Then Exit While
                heap(position) = heap(parent)
                position = parent
            End While
            heap(position) = item
        End Sub

        Private Sub SiftDown(heap As SearchHit(), count As Integer)
            Dim item As SearchHit = heap(0)
            Dim position As Integer = 0
            While True
                Dim child As Integer = position * 2 + 1
                If child >= count Then Exit While
                If child + 1 < count AndAlso Compare(heap(child + 1), heap(child)) > 0 Then child += 1
                If Compare(item, heap(child)) >= 0 Then Exit While
                heap(position) = heap(child)
                position = child
            End While
            heap(position) = item
        End Sub

    End Class

End Namespace
