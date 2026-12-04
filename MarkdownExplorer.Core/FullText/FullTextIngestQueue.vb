Namespace FullText

    ''' <summary>
    ''' 本文索引に取り込む文書の待ち行列（02 §3.9。M3-02。取り出して取り込むのは M3-03）。同じパス（大文字小文字は区別しない）は 1 つにまとめ、後から
    ''' 入れた大きさ・更新日時にする（順番は最初に入れたときのまま）。どのスレッドから使ってもよい。
    ''' </summary>
    Public NotInheritable Class FullTextIngestQueue

        Private ReadOnly _gate As New Object()
        Private ReadOnly _order As New LinkedList(Of String)()
        Private ReadOnly _requests As New Dictionary(Of String, FullTextIngestRequest)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>取り込む文書が増えた（取り込む側が待っているのを起こす）。入れたスレッドで起きる。</summary>
        Public Event Added As EventHandler

        ''' <summary>待っている文書の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                SyncLock _gate
                    Return _requests.Count
                End SyncLock
            End Get
        End Property

        ''' <summary>入れる（同じパスがあれば、大きさ・更新日時を新しいものにする）。</summary>
        Public Sub Add(request As FullTextIngestRequest)
            If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
            SyncLock _gate
                If Not _requests.ContainsKey(request.Path) Then _order.AddLast(request.Path)
                _requests(request.Path) = request
            End SyncLock
            RaiseEvent Added(Me, EventArgs.Empty)
        End Sub

        ''' <summary>まとめて入れる。</summary>
        Public Sub AddRange(requests As IEnumerable(Of FullTextIngestRequest))
            If requests Is Nothing Then Throw New ArgumentNullException(NameOf(requests))
            Dim any As Boolean = False
            SyncLock _gate
                For Each request As FullTextIngestRequest In requests
                    If Not _requests.ContainsKey(request.Path) Then _order.AddLast(request.Path)
                    _requests(request.Path) = request
                    any = True
                Next
            End SyncLock
            If any Then RaiseEvent Added(Me, EventArgs.Empty)
        End Sub

        ''' <summary>path を待ち行列から外す（消した・取り込む対象でなくなったとき）。あれば True。</summary>
        Public Function Remove(path As String) As Boolean
            SyncLock _gate
                If Not _requests.Remove(path) Then Return False
                Dim node As LinkedListNode(Of String) = _order.First
                While node IsNot Nothing
                    If String.Equals(node.Value, path, StringComparison.OrdinalIgnoreCase) Then
                        _order.Remove(node)
                        Exit While
                    End If
                    node = node.Next
                End While
                Return True
            End SyncLock
        End Function

        ''' <summary>folder の配下（区切り文字まで含めて比べる。大文字小文字は区別しない）を、待ち行列から外す。外した数を返す。</summary>
        Public Function RemoveUnder(folder As String) As Integer
            If String.IsNullOrEmpty(folder) Then Return 0
            Dim prefix As String = If(folder.EndsWith("\", StringComparison.Ordinal), folder, folder & "\")
            Dim removed As Integer = 0
            SyncLock _gate
                Dim node As LinkedListNode(Of String) = _order.First
                While node IsNot Nothing
                    Dim nextNode As LinkedListNode(Of String) = node.Next
                    If node.Value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                        _requests.Remove(node.Value)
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
                    Dim path As String = _order.First.Value
                    _order.RemoveFirst()
                    Dim request As FullTextIngestRequest = Nothing
                    If _requests.TryGetValue(path, request) Then
                        _requests.Remove(path)
                        result.Add(request)
                    End If
                End While
            End SyncLock
            Return result
        End Function

        ''' <summary>すべて捨てる（作り直すとき）。</summary>
        Public Sub Clear()
            SyncLock _gate
                _order.Clear()
                _requests.Clear()
            End SyncLock
        End Sub

    End Class

End Namespace
