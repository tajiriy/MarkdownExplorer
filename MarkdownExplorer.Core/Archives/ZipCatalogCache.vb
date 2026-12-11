Namespace Archives

    ''' <summary>
    ''' 読んだ zip の目録を覚えておく（02 §5.6。04 §15。M4-106）。鍵は zip のパス（大文字小文字は区別しない）で、覚えたときの zip の大きさ・更新日時と
    ''' 違えば読み直す（zip の中のフォルダを移るたびに読み直さない）。覚えるのは <see cref="Capacity"/> 個まで（使っていないものから捨てる）。ウィンドウを
    ''' またいで 1 つを使う（ほかのスレッドから呼んでよい。読むのは鍵の外で行う）。
    ''' </summary>
    Public NotInheritable Class ZipCatalogCache

        ''' <summary>既定の覚える数（04 §15）。</summary>
        Public Const DefaultCapacity As Integer = 8

        Private ReadOnly _read As Func(Of String, ZipCatalog)
        ''' <summary>覚えた目録（先頭が最後に使ったもの）。</summary>
        Private ReadOnly _items As New LinkedList(Of Item)()
        Private ReadOnly _lock As New Object()

        ''' <summary>覚えた目録 1 つ。</summary>
        Private NotInheritable Class Item
            Public Sub New(zipPath As String, length As Long, lastWriteTimeUtc As DateTime, catalog As ZipCatalog)
                Me.ZipPath = zipPath
                Me.Length = length
                Me.LastWriteTimeUtc = lastWriteTimeUtc
                Me.Catalog = catalog
            End Sub
            Public ReadOnly Property ZipPath As String
            Public ReadOnly Property Length As Long
            Public ReadOnly Property LastWriteTimeUtc As DateTime
            Public ReadOnly Property Catalog As ZipCatalog
        End Class

        ''' <param name="read">zip のパスから目録を読む（本体は OS の OEM コードページを渡して <see cref="ZipCatalog.Read(String, Text.Encoding)"/> を呼ぶ）。</param>
        ''' <param name="capacity">覚える数（1 以上）。</param>
        Public Sub New(read As Func(Of String, ZipCatalog), Optional capacity As Integer = DefaultCapacity)
            If read Is Nothing Then Throw New ArgumentNullException(NameOf(read))
            If capacity < 1 Then Throw New ArgumentOutOfRangeException(NameOf(capacity))
            _read = read
            Me.Capacity = capacity
        End Sub

        ''' <summary>覚える数。</summary>
        Public ReadOnly Property Capacity As Integer

        ''' <summary>覚えている目録の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                SyncLock _lock
                    Return _items.Count
                End SyncLock
            End Get
        End Property

        ''' <summary>
        ''' zipPath の目録のうち、覚えたときの大きさ・更新日時が length・lastWriteTimeUtc と同じもの（なければ Nothing）。見つかれば、最後に使ったものにする。
        ''' </summary>
        Public Function TryGet(zipPath As String, length As Long, lastWriteTimeUtc As DateTime) As ZipCatalog
            If String.IsNullOrEmpty(zipPath) Then Throw New ArgumentException("zip のパスが空です。", NameOf(zipPath))
            SyncLock _lock
                Dim node As LinkedListNode(Of Item) = Find(zipPath)
                If node Is Nothing OrElse node.Value.Length <> length OrElse node.Value.LastWriteTimeUtc <> lastWriteTimeUtc Then Return Nothing
                _items.Remove(node)
                _items.AddFirst(node)
                Return node.Value.Catalog
            End SyncLock
        End Function

        ''' <summary>
        ''' zipPath の目録（<see cref="TryGet"/> で見つからなければ読んで覚える。length・lastWriteTimeUtc は、読む前に見た zip の大きさ・更新日時）。
        ''' 読めなければ、読む処理の例外をそのまま投げる（覚えない）。
        ''' </summary>
        Public Function GetOrRead(zipPath As String, length As Long, lastWriteTimeUtc As DateTime) As ZipCatalog
            Dim catalog As ZipCatalog = TryGet(zipPath, length, lastWriteTimeUtc)
            If catalog IsNot Nothing Then Return catalog
            catalog = _read(zipPath)
            If catalog Is Nothing Then Throw New InvalidOperationException("目録を読む処理が Nothing を返しました。")
            SyncLock _lock
                Dim node As LinkedListNode(Of Item) = Find(zipPath)
                If node IsNot Nothing Then _items.Remove(node)
                _items.AddFirst(New Item(zipPath, length, lastWriteTimeUtc, catalog))
                While _items.Count > Capacity
                    _items.RemoveLast()
                End While
            End SyncLock
            Return catalog
        End Function

        ''' <summary>zipPath の目録を忘れる（F5 で読み直す。覚えていなければ何もしない）。</summary>
        Public Sub Forget(zipPath As String)
            If String.IsNullOrEmpty(zipPath) Then Return
            SyncLock _lock
                Dim node As LinkedListNode(Of Item) = Find(zipPath)
                If node IsNot Nothing Then _items.Remove(node)
            End SyncLock
        End Sub

        ''' <summary>zipPath の項目（鍵の中で呼ぶ）。</summary>
        Private Function Find(zipPath As String) As LinkedListNode(Of Item)
            Dim node As LinkedListNode(Of Item) = _items.First
            While node IsNot Nothing
                If String.Equals(node.Value.ZipPath, zipPath, StringComparison.OrdinalIgnoreCase) Then Return node
                node = node.Next
            End While
            Return Nothing
        End Function

    End Class

End Namespace
