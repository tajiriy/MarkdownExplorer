Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 検索結果の並び（02 §3.7 のグループ 2、M1-72）: 一致の質（完全一致 &gt; 前方一致 &gt; 単語の先頭 &gt; 部分一致）の順、同じ質の中ではパスが浅い順、
    ''' 次に名前順（フォルダの一覧と同じ、数を数として比べる順。<see cref="NaturalStringComparer"/>）、最後に番号の順（並びを 1 つに決めるため）。
    ''' 利用実績・ピン（グループ 1）は M1-79、あいまい一致（グループ 3）は M3 で足す。
    '''
    ''' パスの深さは、フォルダごとに番号の順（親が先）に 1 回だけ求める（ルートは、ルートのパスの深さ。<c>D:\</c> と <c>\\server\share</c> は 0、
    ''' サブルート <c>D:\proj\docs</c> は 2）。読み取りのロックの中で作り、同じロックの中で使う。作った後は状態を変えないので、複数のスレッドから
    ''' 同時に比べてよい。
    ''' </summary>
    Friend NotInheritable Class HitRanker
        Implements IComparer(Of SearchHit)

        Private ReadOnly _index As NameIndex

        ''' <summary>フォルダの項目の番号ごとの、パスの深さ（255 で頭打ち）。</summary>
        Private ReadOnly _folderDepths As Byte()

        Public Sub New(index As NameIndex, cancellationToken As CancellationToken)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            _index = index
            Dim depths As Byte() = New Byte(index.Count - 1) {}
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            For slot As Integer = 0 To index.FolderCount - 1
                If (slot And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = index.GetFolderPath(slot, chars, start, length)
                If index.IsDeleted(entry) Then Continue For
                Dim parent As Integer = index.GetParent(entry)
                depths(entry) = If(parent < 0, Clamp(RootDepth(index.GetName(entry))), Clamp(depths(parent) + 1))
            Next
            _folderDepths = depths
        End Sub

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
            If x.Quality <> y.Quality Then Return If(x.Quality > y.Quality, -1, 1)
            If x.EntryIndex = y.EntryIndex Then Return 0
            Dim depthX As Integer = DepthOf(x.EntryIndex)
            Dim depthY As Integer = DepthOf(y.EntryIndex)
            If depthX <> depthY Then Return depthX.CompareTo(depthY)
            Dim offsetX As Integer = _index.GetNameOffset(x.EntryIndex)
            Dim offsetY As Integer = _index.GetNameOffset(y.EntryIndex)
            Dim names As NamePool = _index.Names
            Dim result As Integer = NaturalStringComparer.Compare(
                names.GetChunk(offsetX >> NamePool.ChunkShift), offsetX And (NamePool.ChunkSize - 1), _index.GetNameLength(x.EntryIndex),
                names.GetChunk(offsetY >> NamePool.ChunkShift), offsetY And (NamePool.ChunkSize - 1), _index.GetNameLength(y.EntryIndex))
            If result <> 0 Then Return result
            Return x.EntryIndex.CompareTo(y.EntryIndex)
        End Function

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
