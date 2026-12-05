Namespace FileSystem

    ''' <summary>
    ''' ウィンドウごとの移動の履歴（戻る／進む。02 §5.2、M1-16）。ブラウザと同じく、項目の並びと今の位置で持つ。
    ''' 戻った後で別の場所へ移ると、先（進む側）の項目は捨てる。古い項目は maxCount を超えたら捨てる。
    ''' </summary>
    Public NotInheritable Class NavigationHistory(Of T)

        Private ReadOnly _entries As New List(Of T)()
        Private ReadOnly _maxCount As Integer
        Private _index As Integer = -1

        Public Sub New(Optional maxCount As Integer = 100)
            If maxCount < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxCount))
            _maxCount = maxCount
        End Sub

        ''' <summary>項目の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _entries.Count
            End Get
        End Property

        ''' <summary>今の位置（空なら -1）。</summary>
        Public ReadOnly Property Index As Integer
            Get
                Return _index
            End Get
        End Property

        Default Public ReadOnly Property Item(position As Integer) As T
            Get
                Return _entries(position)
            End Get
        End Property

        ''' <summary>今の項目。空なら例外。</summary>
        Public ReadOnly Property Current As T
            Get
                If _index < 0 Then Throw New InvalidOperationException("履歴が空です。")
                Return _entries(_index)
            End Get
        End Property

        Public ReadOnly Property CanGoBack As Boolean
            Get
                Return _index > 0
            End Get
        End Property

        Public ReadOnly Property CanGoForward As Boolean
            Get
                Return _index >= 0 AndAlso _index < _entries.Count - 1
            End Get
        End Property

        ''' <summary>新しい場所へ移った。今より先の項目を捨てて、後ろに足す。</summary>
        Public Sub Visit(entry As T)
            If _index < _entries.Count - 1 Then _entries.RemoveRange(_index + 1, _entries.Count - _index - 1)
            _entries.Add(entry)
            If _entries.Count > _maxCount Then _entries.RemoveRange(0, _entries.Count - _maxCount)
            _index = _entries.Count - 1
        End Sub

        ''' <summary>
        ''' 今の項目のすぐ後ろに入れて、そこへ移る（今より先の項目は捨てない。エクスプローラのタブを切り替えるときに、フォルダの上に出していた検索結果を
        ''' 履歴に残す。M4-19）。上限を超えたら古いものから捨てる。
        ''' </summary>
        Public Sub InsertAfterCurrent(entry As T)
            _entries.Insert(_index + 1, entry)
            _index += 1
            If _entries.Count > _maxCount Then
                Dim excess As Integer = _entries.Count - _maxCount
                _entries.RemoveRange(0, excess)
                _index = Math.Max(0, _index - excess)
            End If
        End Sub

        ''' <summary>履歴の中の位置へ移った（戻る・進む）。</summary>
        Public Sub MoveTo(position As Integer)
            If position < 0 OrElse position >= _entries.Count Then Throw New ArgumentOutOfRangeException(NameOf(position))
            _index = position
        End Sub

        ''' <summary>今の項目を置き換える（離れるときに、選んでいた項目を覚えるなど）。</summary>
        Public Sub ReplaceCurrent(entry As T)
            If _index < 0 Then Throw New InvalidOperationException("履歴が空です。")
            _entries(_index) = entry
        End Sub

    End Class

End Namespace
