Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports MarkdownExplorer.Core.Search

Namespace FullText

    ''' <summary>
    ''' 本文検索の結果の並びと、上位の選び方（02 §3.9、04 §6。M3-07）。すべての一致（<see cref="FullTextSearcher.Search"/>）から、並びの先頭の N 件を
    ''' 選ぶ（全件は並べず、N 件のヒープで選んでから並べる。名前検索と同じ <see cref="TopSelector"/>）。
    '''
    ''' - 関連度の順: 名前検索（02 §3.7）のグループ 1・2 を使う。グループ 1（利用実績のスコアが <see cref="HitRanker.UsageThreshold"/> 以上か、ピン留めした
    '''   文書。パスは大文字小文字を区別せずに突き合わせる）はスコアの高い順、同点は関連度の順。グループ 2 は関連度（<c>bm25()</c>。小さいほど関連が高い）の
    '''   順。それでも同じなら、パスの浅い順・名前順（数を数として比べる）・取り込んだ順（<c>md_doc.id</c>）。1〜2 文字の語だけのクエリは関連度が 0 なので、
    '''   グループ 2 はパスの浅い順・名前順になる。
    ''' - パスの深さは、名前検索と同じく、いちばん外側のルートから数える（ルートの直下は 1）。どのルートの中にもないパスは、ドライブ・共有の直下から数える。
    ''' - 列の順（名前・場所・更新日時・大きさ）: その列の順で、同じなら名前順、それでも同じなら取り込んだ順。場所は、親フォルダを名前索引で引いた木の順
    '''   （名前検索の場所の順と同じ）。名前索引で引けないものは、昇順でも降順でも最後。更新日時・大きさは、取り込んだときの値。
    ''' </summary>
    Public NotInheritable Class FullTextRanker

        Private ReadOnly _quickAccess As QuickAccessSnapshot
        Private ReadOnly _roots As List(Of String)

        ''' <param name="quickAccess">利用実績・ピン（Nothing ならグループ 1 はない）。</param>
        ''' <param name="rootPaths">名前索引のルートのパス（パスの深さを数えるのに使う）。</param>
        Public Sub New(quickAccess As QuickAccessSnapshot, rootPaths As IEnumerable(Of String))
            _quickAccess = quickAccess
            _roots = If(rootPaths, Enumerable.Empty(Of String)()).Where(Function(root) Not String.IsNullOrEmpty(root)).ToList()
        End Sub

        ''' <summary>関連度の順で、先頭の limit 件を選んで並べる。</summary>
        Public Function SelectTop(hits As IReadOnlyList(Of FullTextHit), limit As Integer, cancellation As CancellationToken) As List(Of FullTextHit)
            Return SelectTop(hits, limit, SearchSortColumn.Relevance, False, Nothing, cancellation)
        End Function

        ''' <summary>
        ''' column の順（<see cref="SearchSortColumn.Relevance"/> なら関連度の順。descending は使わない）で、先頭の limit 件を選んで並べる。
        ''' index は、場所の順のときに親フォルダを引く名前索引（読み取りのロックの中で呼ぶ。Nothing なら、すべて引けないものとして扱う）。
        ''' </summary>
        Public Function SelectTop(hits As IReadOnlyList(Of FullTextHit), limit As Integer, column As SearchSortColumn, descending As Boolean, index As NameIndex,
                                  cancellation As CancellationToken) As List(Of FullTextHit)
            If hits Is Nothing Then Throw New ArgumentNullException(NameOf(hits))
            Dim keys As New List(Of RankKey)(hits.Count)
            Dim folderRanks As ChunkedArray(Of Integer) = Nothing
            Dim locations As Dictionary(Of String, Integer) = Nothing
            If column = SearchSortColumn.Location AndAlso index IsNot Nothing Then
                folderRanks = ColumnRanker.FolderRanksOf(index, cancellation)
                locations = New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            End If
            For i As Integer = 0 To hits.Count - 1
                If (i And 1023) = 0 Then cancellation.ThrowIfCancellationRequested()
                Dim hit As FullTextHit = hits(i)
                Dim boost As QuickAccessEntry = If(_quickAccess Is Nothing, Nothing, _quickAccess.Find(hit.Path))
                Dim boosted As Boolean = boost IsNot Nothing AndAlso (boost.IsPinned OrElse boost.Score >= HitRanker.UsageThreshold)
                Dim separator As Integer = hit.Path.LastIndexOf("\"c)
                Dim location As Integer = Integer.MaxValue
                If locations IsNot Nothing Then location = LocationOf(index, folderRanks, locations, ParentOf(hit.Path, separator))
                keys.Add(New RankKey(hit, boosted, If(boosted, boost.Score, 0), DepthOf(hit.Path), hit.Path.Substring(separator + 1), location))
            Next
            Dim comparer As IComparer(Of RankKey) = If(column = SearchSortColumn.Relevance, CType(New RelevanceComparer(), IComparer(Of RankKey)),
                                                       New ColumnComparer(column, descending))
            Return TopSelector.SelectTop(keys, limit, comparer, cancellation).Select(Function(key) key.Hit).ToList()
        End Function

        ''' <summary>親フォルダのパス（ドライブの直下なら <c>D:\</c>。区切りがなければ Nothing）。</summary>
        Private Shared Function ParentOf(path As String, separator As Integer) As String
            If separator < 0 Then Return Nothing
            Dim parent As String = path.Substring(0, separator)
            Return If(parent.Length = 2 AndAlso parent(1) = ":"c, parent & "\", parent)
        End Function

        ''' <summary>親フォルダの、名前索引の木の順の順位（引けなければ <see cref="Integer.MaxValue"/>。フォルダごとに 1 回だけ引く）。</summary>
        Private Shared Function LocationOf(index As NameIndex, ranks As ChunkedArray(Of Integer), cache As Dictionary(Of String, Integer), parent As String) As Integer
            If parent Is Nothing Then Return Integer.MaxValue
            Dim rank As Integer
            If cache.TryGetValue(parent, rank) Then Return rank
            Dim entry As Integer = index.FindPath(parent)
            rank = If(entry >= 0 AndAlso Not index.IsDeleted(entry) AndAlso index.IsDirectory(entry), ranks(entry), Integer.MaxValue)
            cache(parent) = rank
            Return rank
        End Function

        ''' <summary>パスの深さ（いちばん外側のルートから。ルートの直下は 1。どのルートの中にもなければ、ドライブ・共有の直下から）。</summary>
        Friend Function DepthOf(path As String) As Integer
            Dim depth As Integer = HitRanker.RootDepth(path)
            Dim outer As String = Nothing
            For Each root As String In _roots
                If RootPath.IsSameOrInside(path, root) AndAlso (outer Is Nothing OrElse root.Length < outer.Length) Then outer = root
            Next
            If outer Is Nothing Then Return depth
            Return Math.Max(0, depth - HitRanker.RootDepth(outer))
        End Function

        ''' <summary>並べるための値（一致ごとに 1 回だけ求める）。</summary>
        Private Structure RankKey

            Public Sub New(hit As FullTextHit, boosted As Boolean, score As Double, depth As Integer, name As String, location As Integer)
                Me.Hit = hit
                Me.Boosted = boosted
                Me.Score = score
                Me.Depth = depth
                Me.Name = name
                Me.Location = location
            End Sub

            Public ReadOnly Property Hit As FullTextHit
            Public ReadOnly Property Boosted As Boolean
            Public ReadOnly Property Score As Double
            Public ReadOnly Property Depth As Integer
            Public ReadOnly Property Name As String
            Public ReadOnly Property Location As Integer

        End Structure

        ''' <summary>関連度の順（グループ 1 → グループ 2。同じ文書でなければ 0 にならない）。</summary>
        Private NotInheritable Class RelevanceComparer
            Implements IComparer(Of RankKey)

            Public Function Compare(x As RankKey, y As RankKey) As Integer Implements IComparer(Of RankKey).Compare
                If x.Hit.Id = y.Hit.Id Then Return 0
                If x.Boosted <> y.Boosted Then Return If(x.Boosted, -1, 1)
                If x.Boosted AndAlso x.Score <> y.Score Then Return If(x.Score > y.Score, -1, 1)
                If x.Hit.Rank <> y.Hit.Rank Then Return x.Hit.Rank.CompareTo(y.Hit.Rank)
                If x.Depth <> y.Depth Then Return x.Depth.CompareTo(y.Depth)
                Dim result As Integer = NaturalStringComparer.Instance.Compare(x.Name, y.Name)
                If result <> 0 Then Return result
                Return x.Hit.Id.CompareTo(y.Hit.Id)
            End Function

        End Class

        ''' <summary>列の順（同じ値なら名前順、それでも同じなら取り込んだ順。場所を引けないものは最後）。</summary>
        Private NotInheritable Class ColumnComparer
            Implements IComparer(Of RankKey)

            Private ReadOnly _column As SearchSortColumn
            Private ReadOnly _descending As Boolean

            Public Sub New(column As SearchSortColumn, descending As Boolean)
                _column = column
                _descending = descending
            End Sub

            Public Function Compare(x As RankKey, y As RankKey) As Integer Implements IComparer(Of RankKey).Compare
                If x.Hit.Id = y.Hit.Id Then Return 0
                Dim result As Integer
                Select Case _column
                    Case SearchSortColumn.Name
                        result = NaturalStringComparer.Instance.Compare(x.Name, y.Name)
                    Case SearchSortColumn.Location
                        Dim missingX As Boolean = x.Location = Integer.MaxValue
                        Dim missingY As Boolean = y.Location = Integer.MaxValue
                        If missingX <> missingY Then Return If(missingX, 1, -1)
                        result = x.Location.CompareTo(y.Location)
                    Case SearchSortColumn.Modified
                        result = x.Hit.LastWriteTime.CompareTo(y.Hit.LastWriteTime)
                    Case SearchSortColumn.Size
                        result = x.Hit.Size.CompareTo(y.Hit.Size)
                End Select
                If _descending Then result = -result
                If result <> 0 Then Return result
                If _column <> SearchSortColumn.Name Then
                    result = NaturalStringComparer.Instance.Compare(x.Name, y.Name)
                    If result <> 0 Then Return result
                End If
                Return x.Hit.Id.CompareTo(y.Hit.Id)
            End Function

        End Class

    End Class

End Namespace
