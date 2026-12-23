Namespace FullText

    ''' <summary>
    ''' 本文索引に取り込む文書の待ち行列（02 §3.9。M3-02。取り出して取り込むのは M3-03）。同じパス（大文字小文字は区別しない）は 1 つにまとめ、後から
    ''' 入れた大きさ・更新日時にする（順番は最初に入れたときのまま）。パスごとに並びの節を持ち、外すのは 1 件ごとに定数の時間で済ませる（数万件を
    ''' 待っているときに、まとめて外しても遅くならないように）。どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class FullTextIngestQueue

        Private ReadOnly _gate As New Object()
        Private ReadOnly _order As New LinkedList(Of FullTextIngestRequest)()
        Private ReadOnly _nodes As New Dictionary(Of String, LinkedListNode(Of FullTextIngestRequest))(StringComparer.OrdinalIgnoreCase)

        ''' <summary>取り込む文書が増えた（取り込む側が待っているのを起こす）。入れたスレッドで起きる。</summary>
        Public Event Added As EventHandler

        ''' <summary>待っている文書の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                SyncLock _gate
                    Return _nodes.Count
                End SyncLock
            End Get
        End Property

        ''' <summary>入れる（同じパスがあれば、大きさ・更新日時を新しいものにする）。</summary>
        Public Sub Add(request As FullTextIngestRequest)
            If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
            SyncLock _gate
                AddCore(request)
            End SyncLock
            RaiseEvent Added(Me, EventArgs.Empty)
        End Sub

        ''' <summary>まとめて入れる。</summary>
        Public Sub AddRange(requests As IEnumerable(Of FullTextIngestRequest))
            If requests Is Nothing Then Throw New ArgumentNullException(NameOf(requests))
            Dim any As Boolean = False
            SyncLock _gate
                For Each request As FullTextIngestRequest In requests
                    AddCore(request)
                    any = True
                Next
            End SyncLock
            If any Then RaiseEvent Added(Me, EventArgs.Empty)
        End Sub

        Private Sub AddCore(request As FullTextIngestRequest)
            Dim node As LinkedListNode(Of FullTextIngestRequest) = Nothing
            If _nodes.TryGetValue(request.Path, node) Then
                ' 順番は最初に入れたときのまま、中身だけを新しくする
                node.Value = request
            Else
                _nodes(request.Path) = _order.AddLast(request)
            End If
        End Sub

        ''' <summary>path を待ち行列から外す（消した・取り込む対象でなくなったとき）。あれば True。</summary>
        Public Function Remove(path As String) As Boolean
            If path Is Nothing Then Return False
            SyncLock _gate
                Dim node As LinkedListNode(Of FullTextIngestRequest) = Nothing
                If Not _nodes.TryGetValue(path, node) Then Return False
                _nodes.Remove(path)
                _order.Remove(node)
                Return True
            End SyncLock
        End Function

        ''' <summary>folder の配下（区切り文字まで含めて比べる。大文字小文字は区別しない）を、待ち行列から外す。外した数を返す。</summary>
        Public Function RemoveUnder(folder As String) As Integer
            If String.IsNullOrEmpty(folder) Then Return 0
            Dim prefix As String = If(folder.EndsWith("\", StringComparison.Ordinal), folder, folder & "\")
            Return RemoveWhere(Function(path) path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        End Function

        ''' <summary>
        ''' folders のどれかの配下を、待ち行列から外す（1 回なめるだけ。フォルダごとになめると、フォルダの数 × 待っている数になる。B-FT-04）。外した数を返す。
        ''' </summary>
        Public Function RemoveUnderAny(folders As IEnumerable(Of String)) As Integer
            If folders Is Nothing Then Throw New ArgumentNullException(NameOf(folders))
            Dim folderSet As New HashSet(Of String)(folders.Where(Function(folder) Not String.IsNullOrEmpty(folder)), StringComparer.OrdinalIgnoreCase)
            If folderSet.Count = 0 Then Return 0
            Return RemoveWhere(Function(path) FullTextPaths.HasAncestorIn(path, folderSet))
        End Function

        ''' <summary>
        ''' keep にないパス（大文字小文字は区別しない比べ方の集合を渡す）を、待ち行列からすべて外す（突き合わせで、取り込む対象でなくなったもの〔本文索引を
        ''' OFF にした・ルートを外した〕を、まだ取り込んでいなくても外すため。M3-03a）。外した数を返す。
        ''' </summary>
        Public Function RetainOnly(keep As ISet(Of String)) As Integer
            If keep Is Nothing Then Throw New ArgumentNullException(NameOf(keep))
            Return RemoveWhere(Function(path) Not keep.Contains(path))
        End Function

        Private Function RemoveWhere(predicate As Func(Of String, Boolean)) As Integer
            Dim removed As Integer = 0
            SyncLock _gate
                Dim node As LinkedListNode(Of FullTextIngestRequest) = _order.First
                While node IsNot Nothing
                    Dim nextNode As LinkedListNode(Of FullTextIngestRequest) = node.Next
                    If predicate(node.Value.Path) Then
                        _nodes.Remove(node.Value.Path)
                        _order.Remove(node)
                        removed += 1
                    End If
                    node = nextNode
                End While
            End SyncLock
            Return removed
        End Function

        ''' <summary>先頭から最大 count 件を取り出す（入れた順）。</summary>
        Public Function Take(count As Integer) As List(Of FullTextIngestRequest)
            If count <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            Dim result As New List(Of FullTextIngestRequest)()
            SyncLock _gate
                While result.Count < count AndAlso _order.Count > 0
                    Dim request As FullTextIngestRequest = _order.First.Value
                    _order.RemoveFirst()
                    _nodes.Remove(request.Path)
                    result.Add(request)
                End While
            End SyncLock
            Return result
        End Function

        ''' <summary>すべて捨てる（作り直すとき）。</summary>
        Public Sub Clear()
            SyncLock _gate
                _order.Clear()
                _nodes.Clear()
            End SyncLock
        End Sub

    End Class

End Namespace
